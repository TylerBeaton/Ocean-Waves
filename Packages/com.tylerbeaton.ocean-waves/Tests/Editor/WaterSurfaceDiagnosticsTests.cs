using NUnit.Framework;
using UnityEngine;

namespace OceanWaves.Tests
{
    public sealed class WaterSurfaceDiagnosticsTests
    {
        private const int Resolution = 9;

        private static Vector3[] MakeGrid(System.Func<Vector3, Vector3> displace, out Vector3[] displaced)
        {
            var reference = new Vector3[Resolution * Resolution];
            displaced = new Vector3[reference.Length];
            for (int row = 0; row < Resolution; row++)
            {
                for (int column = 0; column < Resolution; column++)
                {
                    int i = row * Resolution + column;
                    reference[i] = new Vector3(column * 0.75f, 0f, row * 0.75f);
                    displaced[i] = reference[i] + displace(reference[i]);
                }
            }
            return reference;
        }

        [Test]
        public void Jacobian_IsOneForVerticalOnlyDisplacement()
        {
            Vector3[] reference = MakeGrid(p => new Vector3(0f, Mathf.Sin(p.x), 0f), out Vector3[] displaced);
            for (int i = 0; i < reference.Length; i++)
            {
                Assert.That(WaveGridDiagnostics.ComputeJacobian(reference, displaced, Resolution, i), Is.EqualTo(1f).Within(1e-4f));
            }
        }

        [Test]
        public void Jacobian_DropsBelowOneWhenSurfaceIsCompressed()
        {
            Vector3[] reference = MakeGrid(p => new Vector3(-0.3f * p.x, 0f, 0f), out Vector3[] displaced);
            float j = WaveGridDiagnostics.ComputeJacobian(reference, displaced, Resolution, 4 * Resolution + 4);
            Assert.That(j, Is.EqualTo(0.7f).Within(1e-4f));
        }

        [Test]
        public void Jacobian_IsNegativeWhenSurfaceFoldsOver()
        {
            Vector3[] reference = MakeGrid(p => new Vector3(-1.5f * p.x, 0f, 0f), out Vector3[] displaced);
            float j = WaveGridDiagnostics.ComputeJacobian(reference, displaced, Resolution, 4 * Resolution + 4);
            Assert.That(j, Is.LessThan(0f));
        }

        [Test]
        public void WaveLayerStack_BreakingProgressIsZeroWithoutBreakingLayer()
        {
            var stack = new WaveLayerStack();
            Assert.That(stack.SampleBreakingProgress(Vector2.zero, 0f, 1000f), Is.EqualTo(0f));
        }

        [Test]
        public void BreakingWaveLayer_ManualProgressMatchesSetting()
        {
            var layer = ScriptableObject.CreateInstance<BreakingWaveLayer>();
            try
            {
                // Default manual breaking progress is 0.85.
                Assert.That(layer.EvaluateBreakingProgress(Vector2.zero, 0f, 1000f), Is.EqualTo(0.85f).Within(1e-5f));
            }
            finally
            {
                Object.DestroyImmediate(layer);
            }
        }

        [Test]
        public void FoamTrail_InjectsFromCompressionAndDecaysOverTime()
        {
            const int res = 5;
            var current = new float[res * res];
            var next = new float[res * res];
            var diag = new Vector2[res * res];
            for (int i = 0; i < diag.Length; i++)
            {
                diag[i] = new Vector2(1f, 0f);
            }

            int center = 2 * res + 2;
            diag[center] = new Vector2(0.1f, 0f); // strongly compressed -> instant foam = 1.0

            WaveGridDiagnostics.StepFoamTrail(current, next, diag, res, 0.1f, 0.48f, 0.24f, 0.6f, 4f, 0f);
            Assert.That(next[center], Is.EqualTo(1f).Within(1e-4f));

            // Remove compression and step forward 2 seconds with decayTime = 4s -> exp(-0.5) ~ 0.6065.
            diag[center] = new Vector2(1f, 0f);
            (current, next) = (next, current);
            WaveGridDiagnostics.StepFoamTrail(current, next, diag, res, 2f, 0.48f, 0.24f, 0.6f, 4f, 0f);
            Assert.That(next[center], Is.EqualTo(Mathf.Exp(-0.5f)).Within(1e-4f));
        }

        [Test]
        public void FoamTrail_DiffusesIntoAdjacentCells()
        {
            const int res = 5;
            var current = new float[res * res];
            var next = new float[res * res];
            var diag = new Vector2[res * res];
            for (int i = 0; i < diag.Length; i++)
            {
                diag[i] = new Vector2(1f, 0f);
            }

            int center = 2 * res + 2;
            int right = 2 * res + 3;
            current[center] = 1f;

            WaveGridDiagnostics.StepFoamTrail(current, next, diag, res, 0.5f, 0.48f, 0.24f, 0.6f, 10f, 1f);
            Assert.That(next[right], Is.GreaterThan(0.05f));
            Assert.That(next[center], Is.LessThan(1f));
        }

        [Test]
        public void FoamTrail_PackBytesClampsToValidRange()
        {
            var trail = new[] { -0.2f, 0f, 0.5f, 1f, 1.5f };
            var bytes = new byte[trail.Length];
            WaveGridDiagnostics.PackFoamTrailBytes(trail, bytes);

            Assert.That(bytes[0], Is.EqualTo(0));
            Assert.That(bytes[1], Is.EqualTo(0));
            Assert.That(bytes[2], Is.EqualTo(128));
            Assert.That(bytes[3], Is.EqualTo(255));
            Assert.That(bytes[4], Is.EqualTo(255));
        }
    }
}
