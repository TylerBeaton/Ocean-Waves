using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace OceanWaves.Tests
{
    public sealed class TmaWaveTests
    {
        [Test]
        public void TmaWaveLayer_DeepWaterLimit_MatchesJonswapExactly()
        {
            var tma = ScriptableObject.CreateInstance<TmaWaveLayer>();
            var jonswap = ScriptableObject.CreateInstance<JonswapWaveLayer>();
            try
            {
                using (var so = new SerializedObject(tma))
                {
                    so.FindProperty("significantWaveHeight").floatValue = 1.6f;
                    so.FindProperty("peakPeriod").floatValue = 4.8f;
                    so.FindProperty("peakEnhancement").floatValue = 3.3f;
                    so.FindProperty("waterDepth").floatValue = 500f; // Deep water limit: Phi = 1, tanh(kh) = 1
                    so.FindProperty("travelHeading").floatValue = 30f;
                    so.FindProperty("directionalSpread").floatValue = 12f;
                    so.FindProperty("steepness").floatValue = 0.35f;
                    so.FindProperty("componentCount").intValue = 32;
                    so.FindProperty("seed").intValue = 88;
                    so.ApplyModifiedPropertiesWithoutUndo();
                }

                using (var so = new SerializedObject(jonswap))
                {
                    so.FindProperty("significantWaveHeight").floatValue = 1.6f;
                    so.FindProperty("peakPeriod").floatValue = 4.8f;
                    so.FindProperty("peakEnhancement").floatValue = 3.3f;
                    so.FindProperty("travelHeading").floatValue = 30f;
                    so.FindProperty("directionalSpread").floatValue = 12f;
                    so.FindProperty("steepness").floatValue = 0.35f;
                    so.FindProperty("componentCount").intValue = 32;
                    so.FindProperty("seed").intValue = 88;
                    so.ApplyModifiedPropertiesWithoutUndo();
                }

                Assert.That(tma.EffectiveSignificantWaveHeight, Is.EqualTo(1.6f).Within(1e-3f));

                var xz = new Vector2(-4.5f, 9.2f);
                float t = 1.7f;
                WaveLayerSample sTma = tma.SampleKinematics(xz, t);
                WaveLayerSample sJon = jonswap.SampleKinematics(xz, t);

                Assert.That(sTma.VerticalDisplacement, Is.EqualTo(sJon.VerticalDisplacement).Within(1e-4f));
                Assert.That(Vector2.Distance(sTma.HorizontalDisplacement, sJon.HorizontalDisplacement), Is.LessThan(1e-4f));
                Assert.That(Vector3.Distance(sTma.Velocity, sJon.Velocity), Is.LessThan(1e-3f));
            }
            finally
            {
                Object.DestroyImmediate(tma);
                Object.DestroyImmediate(jonswap);
            }
        }

        [Test]
        public void TmaWaveLayer_ShallowWater_AttenuatesHeightShortensWavelengthsAndAmplifiesOrbitalSurge()
        {
            var deep = ScriptableObject.CreateInstance<TmaWaveLayer>();
            var shallow = ScriptableObject.CreateInstance<TmaWaveLayer>();
            try
            {
                ConfigureTma(deep, hm0: 2.0f, tp: 6.5f, depth: 500f, steepness: 0f);
                ConfigureTma(shallow, hm0: 2.0f, tp: 6.5f, depth: 2.0f, steepness: 0f);

                // 1. Shallow water attenuates total wave energy (depth-limited Hm0).
                Assert.That(shallow.EffectiveSignificantWaveHeight, Is.LessThan(deep.EffectiveSignificantWaveHeight * 0.7f));
                Assert.That(shallow.EffectiveSignificantWaveHeight, Is.GreaterThan(0.1f));

                // 2. Shallow water shortens wavelengths (larger wave numbers k) and amplifies coth(kh) > 1.
                SpectralWaveComponent[] deepComponents = deep.GetComponents();
                SpectralWaveComponent[] shallowComponents = shallow.GetComponents();
                float meanKDeep = 0f;
                float meanKShallow = 0f;
                float meanOrbitalScaleShallow = 0f;
                for (int i = 0; i < deepComponents.Length; i++)
                {
                    meanKDeep += deepComponents[i].WaveNumber;
                    meanKShallow += shallowComponents[i].WaveNumber;
                    meanOrbitalScaleShallow += shallowComponents[i].HorizontalOrbitalScale;
                }
                meanKDeep /= deepComponents.Length;
                meanKShallow /= shallowComponents.Length;
                meanOrbitalScaleShallow /= shallowComponents.Length;

                Assert.That(meanKShallow, Is.GreaterThan(meanKDeep * 1.3f),
                    $"Expected shallow mean k ({meanKShallow}) > deep mean k ({meanKDeep}).");
                Assert.That(meanOrbitalScaleShallow, Is.GreaterThan(1.5f),
                    $"Expected shallow orbital surge scale > 1.5, got {meanOrbitalScaleShallow}.");
            }
            finally
            {
                Object.DestroyImmediate(deep);
                Object.DestroyImmediate(shallow);
            }
        }

        [Test]
        public void TmaWaveLayer_AiryAndSteepKinematics_MatchFiniteDifferences()
        {
            var tma = ScriptableObject.CreateInstance<TmaWaveLayer>();
            var go = new GameObject("TmaOceanSurface");
            try
            {
                ConfigureTma(tma, hm0: 1.8f, tp: 5.5f, depth: 4.0f, steepness: 0.45f);

                var surface = go.AddComponent<OceanSurface>();
                using (var so = new SerializedObject(surface))
                {
                    var entries = so.FindProperty("waveLayers.entries");
                    entries.arraySize = 1;
                    var e0 = entries.GetArrayElementAtIndex(0);
                    e0.FindPropertyRelative("layer").objectReferenceValue = tma;
                    e0.FindPropertyRelative("enabled").boolValue = true;
                    e0.FindPropertyRelative("weight").floatValue = 1.2f;
                    so.ApplyModifiedPropertiesWithoutUndo();
                }

                var p = new Vector3(3.2f, 0f, -6.7f);
                float t = 1.95f;
                WaveSample s = surface.Sample(p, t);

                const float eps = 0.002f;
                float dydx = (surface.SampleHeight(p + new Vector3(eps, 0f, 0f), t)
                            - surface.SampleHeight(p - new Vector3(eps, 0f, 0f), t)) / (2f * eps);
                float dydz = (surface.SampleHeight(p + new Vector3(0f, 0f, eps), t)
                            - surface.SampleHeight(p - new Vector3(0f, 0f, eps), t)) / (2f * eps);
                Vector3 fdNormal = new Vector3(-dydx, 1f, -dydz).normalized;

                Assert.That(s.Height, Is.EqualTo(surface.SampleHeight(p, t)).Within(1e-5f));
                Assert.That(Vector3.Angle(s.Normal, fdNormal), Is.LessThan(0.2f),
                    $"TMA normal mismatch: analytic={s.Normal}, fd={fdNormal}");
            }
            finally
            {
                Object.DestroyImmediate(go);
                Object.DestroyImmediate(tma);
            }
        }

        private static void ConfigureTma(TmaWaveLayer layer, float hm0, float tp, float depth, float steepness)
        {
            using var so = new SerializedObject(layer);
            so.FindProperty("significantWaveHeight").floatValue = hm0;
            so.FindProperty("peakPeriod").floatValue = tp;
            so.FindProperty("peakEnhancement").floatValue = 3.3f;
            so.FindProperty("waterDepth").floatValue = depth;
            so.FindProperty("travelHeading").floatValue = 20f;
            so.FindProperty("directionalSpread").floatValue = 10f;
            so.FindProperty("steepness").floatValue = steepness;
            so.FindProperty("componentCount").intValue = 32;
            so.FindProperty("seed").intValue = 42;
            so.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
