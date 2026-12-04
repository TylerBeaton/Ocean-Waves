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
    }
}
