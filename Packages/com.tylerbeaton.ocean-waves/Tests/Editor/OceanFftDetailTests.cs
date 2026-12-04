using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace OceanWaves.Tests
{
    public sealed class OceanFftDetailTests
    {
        [Test]
        public void OceanFftDetail_GeneratesFiniteNonZeroDisplacementAndUpwardNormals()
        {
            if (!SystemInfo.supportsComputeShaders)
            {
                Assert.Ignore("Compute shaders are not supported on this device.");
            }

            var go = new GameObject("FftDetailTest");
            try
            {
                var fft = go.AddComponent<OceanFftDetail>();
                using (var so = new SerializedObject(fft))
                {
                    so.FindProperty("resolution").enumValueIndex = 0; // Res64 for fast test readback
                    so.FindProperty("tileSize").floatValue = 16f;
                    so.FindProperty("windSpeed").floatValue = 10f;
                    so.FindProperty("amplitudeScale").floatValue = 0.04f;
                    so.ApplyModifiedPropertiesWithoutUndo();
                }

                fft.StepSimulation(1.5f);
                Assert.That(fft.IsReady, Is.True);
                Assert.That(fft.DisplacementMap, Is.Not.Null);
                Assert.That(fft.NormalFoldingMap, Is.Not.Null);

                Color[] dispPixels = ReadPixels(fft.DisplacementMap);
                Color[] normPixels = ReadPixels(fft.NormalFoldingMap);

                float maxAbsY = 0f;
                int upwardCount = 0;
                for (int i = 0; i < dispPixels.Length; i++)
                {
                    Color d = dispPixels[i];
                    Assert.That(float.IsFinite(d.r) && float.IsFinite(d.g) && float.IsFinite(d.b), Is.True,
                        $"Non-finite FFT displacement at pixel {i}: {d}");
                    if (Mathf.Abs(d.g) > maxAbsY)
                    {
                        maxAbsY = Mathf.Abs(d.g);
                    }

                    Color n = normPixels[i];
                    var normalVec = new Vector3(n.r, n.g, n.b);
                    Assert.That(normalVec.magnitude, Is.EqualTo(1f).Within(0.05f),
                        $"Non-unit FFT normal at pixel {i}: {normalVec}");
                    if (normalVec.y > 0.5f)
                    {
                        upwardCount++;
                    }
                    Assert.That(n.a, Is.InRange(0f, 1f));
                }

                Assert.That(maxAbsY, Is.GreaterThan(1e-4f), "Expected non-zero FFT vertical displacement.");
                Assert.That(upwardCount, Is.GreaterThan(dispPixels.Length * 9 / 10), "Expected predominantly upward FFT normals.");
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void OceanFftDetail_DoesNotAlterDeterministicOceanSurfacePhysics()
        {
            var jonswap = ScriptableObject.CreateInstance<JonswapWaveLayer>();
            var go = new GameObject("PhysicsInvarianceOcean");
            try
            {
                var surface = go.AddComponent<OceanSurface>();
                using (var so = new SerializedObject(surface))
                {
                    var entries = so.FindProperty("waveLayers.entries");
                    entries.arraySize = 1;
                    var e0 = entries.GetArrayElementAtIndex(0);
                    e0.FindPropertyRelative("layer").objectReferenceValue = jonswap;
                    e0.FindPropertyRelative("enabled").boolValue = true;
                    e0.FindPropertyRelative("weight").floatValue = 1f;
                    so.ApplyModifiedPropertiesWithoutUndo();
                }

                var probe = new Vector3(5.2f, 0f, -7.8f);
                const float t = 2.3f;
                WaveSample withoutFft = surface.Sample(probe, t);

                var fft = go.AddComponent<OceanFftDetail>();
                fft.StepSimulation(t);
                WaveSample withFft = surface.Sample(probe, t);

                Assert.That(withFft.Height, Is.EqualTo(withoutFft.Height));
                Assert.That(withFft.Normal, Is.EqualTo(withoutFft.Normal));
                Assert.That(withFft.Velocity, Is.EqualTo(withoutFft.Velocity));
            }
            finally
            {
                Object.DestroyImmediate(go);
                Object.DestroyImmediate(jonswap);
            }
        }

        [Test]
        public void OceanFftDetail_BindsAndClearsMaterialPropertyBlockOnRenderer()
        {
            if (!SystemInfo.supportsComputeShaders)
            {
                Assert.Ignore("Compute shaders are not supported on this device.");
            }

            var go = new GameObject("FftRendererBindingTest");
            try
            {
                var renderer = go.AddComponent<MeshRenderer>();
                var fft = go.AddComponent<OceanFftDetail>();
                fft.StepSimulation(0.5f);

                var mpb = new MaterialPropertyBlock();
                renderer.GetPropertyBlock(mpb);
                Assert.That(mpb.GetFloat("_FftEnabled"), Is.EqualTo(1f).Within(1e-5f));
                Assert.That(mpb.GetTexture("_FftDisplacementMap"), Is.EqualTo(fft.DisplacementMap));
                Assert.That(mpb.GetTexture("_FftNormalFoldingMap"), Is.EqualTo(fft.NormalFoldingMap));

                fft.enabled = false;
                renderer.GetPropertyBlock(mpb);
                Assert.That(mpb.GetFloat("_FftEnabled"), Is.EqualTo(0f).Within(1e-5f));
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        private static Color[] ReadPixels(RenderTexture rt)
        {
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGBAFloat, false, true);
            try
            {
                tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
                tex.Apply(false, false);
                return tex.GetPixels();
            }
            finally
            {
                RenderTexture.active = prev;
                Object.DestroyImmediate(tex);
            }
        }
    }
}
