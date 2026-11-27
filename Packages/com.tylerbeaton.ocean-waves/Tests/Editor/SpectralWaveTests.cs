using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace OceanWaves.Tests
{
    public sealed class SpectralWaveTests
    {
        [Test]
        public void Jonswap_GammaOne_MatchesPiersonMoskowitzSeaStateExactly()
        {
            var jonswap = ScriptableObject.CreateInstance<JonswapWaveLayer>();
            var pm = ScriptableObject.CreateInstance<PiersonMoskowitzWaveLayer>();
            try
            {
                using (var so = new SerializedObject(jonswap))
                {
                    so.FindProperty("significantWaveHeight").floatValue = 1.8f;
                    so.FindProperty("peakPeriod").floatValue = 5.2f;
                    so.FindProperty("peakEnhancement").floatValue = 1.0f;
                    so.FindProperty("travelHeading").floatValue = 40f;
                    so.FindProperty("directionalSpread").floatValue = 12f;
                    so.FindProperty("steepness").floatValue = 0.4f;
                    so.FindProperty("componentCount").intValue = 32;
                    so.FindProperty("seed").intValue = 77;
                    so.ApplyModifiedPropertiesWithoutUndo();
                }

                using (var so = new SerializedObject(pm))
                {
                    so.FindProperty("parameterMode").enumValueIndex = (int)PiersonMoskowitzWaveLayer.ParameterMode.SeaState;
                    so.FindProperty("significantWaveHeight").floatValue = 1.8f;
                    so.FindProperty("peakPeriod").floatValue = 5.2f;
                    so.FindProperty("travelHeading").floatValue = 40f;
                    so.FindProperty("directionalSpread").floatValue = 12f;
                    so.FindProperty("steepness").floatValue = 0.4f;
                    so.FindProperty("componentCount").intValue = 32;
                    so.FindProperty("seed").intValue = 77;
                    so.ApplyModifiedPropertiesWithoutUndo();
                }

                var xz = new Vector2(6.5f, -4.2f);
                float t = 1.75f;
                WaveLayerSample sJ = jonswap.SampleKinematics(xz, t);
                WaveLayerSample sPm = pm.SampleKinematics(xz, t);

                Assert.That(sJ.VerticalDisplacement, Is.EqualTo(sPm.VerticalDisplacement).Within(1e-5f));
                Assert.That(Vector2.Distance(sJ.HorizontalDisplacement, sPm.HorizontalDisplacement), Is.LessThan(1e-5f));
                Assert.That(Vector3.Distance(sJ.Velocity, sPm.Velocity), Is.LessThan(1e-5f));
                Assert.That(jonswap.HorizontalSlopeBound, Is.EqualTo(pm.HorizontalSlopeBound).Within(1e-5f));
            }
            finally
            {
                Object.DestroyImmediate(jonswap);
                Object.DestroyImmediate(pm);
            }
        }

        [Test]
        public void PiersonMoskowitz_WindSpeedMode_DerivesPhysicalSeaStateAndNormalizesVariance()
        {
            var pm = ScriptableObject.CreateInstance<PiersonMoskowitzWaveLayer>();
            try
            {
                using (var so = new SerializedObject(pm))
                {
                    so.FindProperty("parameterMode").enumValueIndex = (int)PiersonMoskowitzWaveLayer.ParameterMode.WindSpeed;
                    so.FindProperty("windSpeed").floatValue = 10f; // Beaufort 5 (~2.24m Hm0, ~7.5s Tp)
                    so.FindProperty("componentCount").intValue = 48;
                    so.FindProperty("seed").intValue = 123;
                    so.ApplyModifiedPropertiesWithoutUndo();
                }

                Assert.That(pm.EffectiveSignificantWaveHeight, Is.InRange(2.1f, 2.4f));
                Assert.That(pm.EffectivePeakPeriod, Is.InRange(7.0f, 8.0f));

                SpectralWaveComponent[] components = pm.GetComponents();
                double variance = 0.0;
                for (int i = 0; i < components.Length; i++)
                {
                    variance += 0.5 * components[i].Amplitude * components[i].Amplitude;
                }
                double computedHm0 = 4.0 * System.Math.Sqrt(variance);
                Assert.That(computedHm0, Is.EqualTo(pm.EffectiveSignificantWaveHeight).Within(1e-3));
            }
            finally
            {
                Object.DestroyImmediate(pm);
            }
        }

        [Test]
        public void CosinePowerSpread_HigherExponentConcentratesDirectionsTighter()
        {
            SpectralWaveComponent[] broad = SpectralWaveSynthesis.CreateDeepWaterSpectrum(
                1.5f, 5f, 3.3f, headingDegrees: 0f, directionalSpread: 2f, steepness: 0f, componentCount: 96, seed: 55);
            SpectralWaveComponent[] narrow = SpectralWaveSynthesis.CreateDeepWaterSpectrum(
                1.5f, 5f, 3.3f, headingDegrees: 0f, directionalSpread: 50f, steepness: 0f, componentCount: 96, seed: 55);

            float broadMeanAbsAngle = MeanAbsAngleFromPlusZ(broad);
            float narrowMeanAbsAngle = MeanAbsAngleFromPlusZ(narrow);

            Assert.That(narrowMeanAbsAngle, Is.LessThan(broadMeanAbsAngle * 0.45f),
                $"Expected s=50 ({narrowMeanAbsAngle:F1} deg) to be much tighter than s=2 ({broadMeanAbsAngle:F1} deg).");
        }

        [Test]
        public void SpectralLayer_WithGerstnerSteepness_NormalAndVelocityMatchFiniteDifferences()
        {
            var jonswap = ScriptableObject.CreateInstance<JonswapWaveLayer>();
            var go = new GameObject("SpectralSteepOcean");
            try
            {
                using (var so = new SerializedObject(jonswap))
                {
                    so.FindProperty("significantWaveHeight").floatValue = 1.6f;
                    so.FindProperty("peakPeriod").floatValue = 4.5f;
                    so.FindProperty("peakEnhancement").floatValue = 3.3f;
                    so.FindProperty("travelHeading").floatValue = 30f;
                    so.FindProperty("directionalSpread").floatValue = 15f;
                    so.FindProperty("steepness").floatValue = 0.65f;
                    so.FindProperty("componentCount").intValue = 32;
                    so.FindProperty("seed").intValue = 21;
                    so.ApplyModifiedPropertiesWithoutUndo();
                }

                Assert.That(jonswap.HorizontalSlopeBound, Is.GreaterThan(0.1f));

                var surface = go.AddComponent<OceanSurface>();
                using (var so = new SerializedObject(surface))
                {
                    var entries = so.FindProperty("waveLayers.entries");
                    entries.arraySize = 1;
                    var e0 = entries.GetArrayElementAtIndex(0);
                    e0.FindPropertyRelative("layer").objectReferenceValue = jonswap;
                    e0.FindPropertyRelative("enabled").boolValue = true;
                    e0.FindPropertyRelative("weight").floatValue = 1.4f;
                    so.ApplyModifiedPropertiesWithoutUndo();
                }

                var p = new Vector3(4.1f, 0f, -5.3f);
                float t = 2.25f;
                WaveSample s = surface.Sample(p, t);

                // Verify analytical normal against finite-difference height gradient at fixed world XZ.
                const float eps = 0.002f;
                float dydx = (surface.SampleHeight(p + new Vector3(eps, 0f, 0f), t)
                            - surface.SampleHeight(p - new Vector3(eps, 0f, 0f), t)) / (2f * eps);
                float dydz = (surface.SampleHeight(p + new Vector3(0f, 0f, eps), t)
                            - surface.SampleHeight(p - new Vector3(0f, 0f, eps), t)) / (2f * eps);
                Vector3 fdNormal = new Vector3(-dydx, 1f, -dydz).normalized;

                Assert.That(s.Height, Is.EqualTo(surface.SampleHeight(p, t)).Within(1e-5f));
                Assert.That(Vector3.Angle(s.Normal, fdNormal), Is.LessThan(0.2f),
                    $"Steep spectral normal mismatch: analytic={s.Normal}, fd={fdNormal}");

                // Verify Lagrangian orbital velocity dP/dt matches Sample(P(t), t).Velocity.
                var stackField = typeof(OceanSurface).GetField(
                    "waveLayers",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                var stack = (WaveLayerStack)stackField.GetValue(surface);
                float hScale = stack.GetHorizontalScale();

                var refXZ = new Vector2(-2.7f, 3.9f);
                const float dt = 0.001f;
                Vector3 pNow = new Vector3(refXZ.x, 0f, refXZ.y) + stack.SampleOffsetAtReference(refXZ, t, hScale);
                Vector3 pPlus = new Vector3(refXZ.x, 0f, refXZ.y) + stack.SampleOffsetAtReference(refXZ, t + dt, hScale);
                Vector3 pMinus = new Vector3(refXZ.x, 0f, refXZ.y) + stack.SampleOffsetAtReference(refXZ, t - dt, hScale);
                Vector3 fdVelocity = (pPlus - pMinus) / (2f * dt);

                WaveSample sampleAtParticle = surface.Sample(pNow, t);
                Assert.That(Vector3.Distance(sampleAtParticle.Velocity, fdVelocity), Is.LessThan(3e-3f),
                    $"Steep spectral velocity mismatch: analytic={sampleAtParticle.Velocity}, fd={fdVelocity}");
            }
            finally
            {
                Object.DestroyImmediate(go);
                Object.DestroyImmediate(jonswap);
            }
        }

        [Test]
        public void SpectralLayer_ZeroSteepness_IsVerticalOnlyWithExactAiryKinematics()
        {
            var pm = ScriptableObject.CreateInstance<PiersonMoskowitzWaveLayer>();
            var go = new GameObject("AiryPmOcean");
            try
            {
                using (var so = new SerializedObject(pm))
                {
                    so.FindProperty("steepness").floatValue = 0f;
                    so.ApplyModifiedPropertiesWithoutUndo();
                }

                Assert.That(pm.HorizontalSlopeBound, Is.EqualTo(0f));
                Assert.That(pm.SampleHorizontalDisplacement(new Vector2(3f, -5f), 1.4f), Is.EqualTo(Vector2.zero));

                var surface = go.AddComponent<OceanSurface>();
                using (var so = new SerializedObject(surface))
                {
                    var entries = so.FindProperty("waveLayers.entries");
                    entries.arraySize = 1;
                    var e0 = entries.GetArrayElementAtIndex(0);
                    e0.FindPropertyRelative("layer").objectReferenceValue = pm;
                    e0.FindPropertyRelative("enabled").boolValue = true;
                    e0.FindPropertyRelative("weight").floatValue = 1f;
                    so.ApplyModifiedPropertiesWithoutUndo();
                }

                var p = new Vector3(-3.4f, 0f, 7.1f);
                float t = 1.6f;
                WaveSample s = surface.Sample(p, t);

                const float dt = 0.001f;
                float fdVy = (surface.SampleHeight(p, t + dt) - surface.SampleHeight(p, t - dt)) / (2f * dt);
                Assert.That(s.Velocity.y, Is.EqualTo(fdVy).Within(2e-3f));
                // Deep-water Airy waves still have non-zero horizontal orbital velocity even when mesh displacement is vertical-only.
                Assert.That(new Vector2(s.Velocity.x, s.Velocity.z).magnitude, Is.GreaterThan(0.01f));
            }
            finally
            {
                Object.DestroyImmediate(go);
                Object.DestroyImmediate(pm);
            }
        }

        private static float MeanAbsAngleFromPlusZ(SpectralWaveComponent[] components)
        {
            float sum = 0f;
            for (int i = 0; i < components.Length; i++)
            {
                float angleDeg = Mathf.Atan2(components[i].Direction.x, components[i].Direction.y) * Mathf.Rad2Deg;
                sum += Mathf.Abs(angleDeg);
            }
            return sum / components.Length;
        }
    }
}
