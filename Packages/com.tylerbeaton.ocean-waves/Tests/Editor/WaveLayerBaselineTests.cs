using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace OceanWaves.Tests
{
    public sealed class WaveLayerBaselineTests
    {
        [Test]
        public void SineWaveLayer_MatchesAnalyticSinusoid()
        {
            var layer = ScriptableObject.CreateInstance<SineWaveLayer>();
            try
            {
                // Default wave: A = 0.5m, wavelength = 20m, dir = +Z (Vector2.up), speed = 2m/s, phase = 0.
                float y0 = layer.SampleDisplacement(new Vector2(0f, 5f), 0f);
                Assert.That(y0, Is.EqualTo(0.5f).Within(1e-5f));

                // After t = 2.5s at speed = 2m/s, wave advances +5m along +Z, so z = 10m is at the crest.
                float y1 = layer.SampleDisplacement(new Vector2(0f, 10f), 2.5f);
                Assert.That(y1, Is.EqualTo(0.5f).Within(1e-5f));
                Assert.That(layer.SampleHorizontalDisplacement(Vector2.zero, 0f), Is.EqualTo(Vector2.zero));
            }
            finally
            {
                Object.DestroyImmediate(layer);
            }
        }

        [Test]
        public void GerstnerWaveLayer_ZeroSteepnessHasZeroHorizontalOffset()
        {
            var layer = ScriptableObject.CreateInstance<GerstnerWaveLayer>();
            try
            {
                using (var so = new SerializedObject(layer))
                {
                    var w0 = so.FindProperty("waves").GetArrayElementAtIndex(0);
                    w0.FindPropertyRelative("steepness").floatValue = 0f;
                    so.ApplyModifiedPropertiesWithoutUndo();
                }

                Assert.That(layer.HorizontalSlopeBound, Is.EqualTo(0f).Within(1e-6f));
                Assert.That(layer.SampleHorizontalDisplacement(new Vector2(3f, 7f), 1.2f), Is.EqualTo(Vector2.zero));
            }
            finally
            {
                Object.DestroyImmediate(layer);
            }
        }

        [Test]
        public void GerstnerWaveLayer_DeepWaterDispersionAdvancesCrest()
        {
            var layer = ScriptableObject.CreateInstance<GerstnerWaveLayer>();
            try
            {
                const float wavelength = 16f;
                using (var so = new SerializedObject(layer))
                {
                    var w0 = so.FindProperty("waves").GetArrayElementAtIndex(0);
                    w0.FindPropertyRelative("amplitude").floatValue = 1.0f;
                    w0.FindPropertyRelative("wavelength").floatValue = wavelength;
                    w0.FindPropertyRelative("steepness").floatValue = 0.5f;
                    w0.FindPropertyRelative("travelHeading").floatValue = 0f; // +Z
                    w0.FindPropertyRelative("phaseOffsetRadians").floatValue = 0f;
                    so.ApplyModifiedPropertiesWithoutUndo();
                }

                float k = 2f * Mathf.PI / wavelength;
                float phaseSpeed = Mathf.Sqrt(9.81f / k);
                float t = 1.5f;
                float crestZ = phaseSpeed * t;

                float yAtCrest = layer.SampleDisplacement(new Vector2(0f, crestZ), t);
                Vector2 hAtCrest = layer.SampleHorizontalDisplacement(new Vector2(0f, crestZ), t);

                Assert.That(yAtCrest, Is.EqualTo(1.0f).Within(1e-5f));
                Assert.That(hAtCrest.magnitude, Is.LessThan(1e-5f));
            }
            finally
            {
                Object.DestroyImmediate(layer);
            }
        }

        [Test]
        public void JonswapSpectrum_NormalizesVarianceToSignificantWaveHeight()
        {
            const float hm0 = 2.0f;
            var waves = JonswapSpectrum.CreateWaves(hm0, peakPeriod: 5.0f, headingDegrees: 30f, seed: 42);
            Assert.That(waves.Length, Is.GreaterThan(0));

            double variance = 0.0;
            foreach (var wave in waves)
            {
                variance += 0.5 * wave.amplitude * wave.amplitude;
            }

            double computedHm0 = 4.0 * System.Math.Sqrt(variance);
            Assert.That(computedHm0, Is.EqualTo(hm0).Within(1e-4));
        }

        [Test]
        public void WaveLayerStack_ForwardDisplacementAndInverseSampleHeightAgree()
        {
            var gerstner = ScriptableObject.CreateInstance<GerstnerWaveLayer>();
            var sine = ScriptableObject.CreateInstance<SineWaveLayer>();
            var surfaceGo = new GameObject("TestOceanSurface");
            try
            {
                var surface = surfaceGo.AddComponent<OceanSurface>();
                using (var so = new SerializedObject(surface))
                {
                    var entries = so.FindProperty("waveLayers.entries");
                    entries.arraySize = 2;

                    var e0 = entries.GetArrayElementAtIndex(0);
                    e0.FindPropertyRelative("layer").objectReferenceValue = gerstner;
                    e0.FindPropertyRelative("enabled").boolValue = true;
                    e0.FindPropertyRelative("weight").floatValue = 2.5f; // High weight triggers slope clamp <= 0.75

                    var e1 = entries.GetArrayElementAtIndex(1);
                    e1.FindPropertyRelative("layer").objectReferenceValue = sine;
                    e1.FindPropertyRelative("enabled").boolValue = true;
                    e1.FindPropertyRelative("weight").floatValue = 1.0f;

                    so.ApplyModifiedPropertiesWithoutUndo();
                }

                // Access internal stack via reflection-free test by checking OceanSurface.SampleHeight against
                // a freshly constructed reference vertex from the mesh after Update.
                surface.SendMessage("Update");
                var mesh = surface.GetComponent<MeshFilter>().sharedMesh;
                Assert.That(mesh, Is.Not.Null);

                var vertices = mesh.vertices;
                for (int i = 0; i < vertices.Length; i += 317)
                {
                    Vector3 worldVertex = surface.transform.TransformPoint(vertices[i]);
                    float sampledY = surface.SampleHeight(worldVertex, 0f);
                    Assert.That(sampledY, Is.EqualTo(worldVertex.y).Within(1e-3f),
                        $"Mismatch at vertex {i} ({worldVertex})");
                }
            }
            finally
            {
                Object.DestroyImmediate(surfaceGo);
                Object.DestroyImmediate(gerstner);
                Object.DestroyImmediate(sine);
            }
        }
    }
}
