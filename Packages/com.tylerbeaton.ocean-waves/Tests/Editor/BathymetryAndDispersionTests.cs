using System;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace OceanWaves.Tests
{
    public sealed class BathymetryAndDispersionTests
    {
        [Test]
        public void SolveWaveNumber_SatisfiesDispersionAcrossAllDepthRegimes()
        {
            float[] periods = { 2.5f, 5.0f, 8.0f, 14.0f };
            float[] depths = { 0.5f, 2.0f, 8.0f, 30.0f, 500.0f };

            foreach (float period in periods)
            {
                float omega = 2f * Mathf.PI / period;
                foreach (float depth in depths)
                {
                    float k = WaveDispersion.SolveWaveNumber(omega, depth);
                    Assert.That(k, Is.GreaterThan(0f));

                    float recomputedOmega = WaveDispersion.AngularFrequency(k, depth);
                    Assert.That(recomputedOmega, Is.EqualTo(omega).Within(1e-4f),
                        $"Dispersion mismatch for T={period}s, h={depth}m (k={k})");
                }
            }
        }

        [Test]
        public void Dispersion_MatchesShallowAndDeepWaterAsymptotes()
        {
            // Deep water: kh >> 1 => c = sqrt(g/k), cg = c/2, horizontal orbital scale = 1.
            float kDeep = 2f * Mathf.PI / 10f;
            float hDeep = 200f;
            float expectedCDeep = Mathf.Sqrt(WaveDispersion.Gravity / kDeep);
            Assert.That(WaveDispersion.PhaseSpeed(kDeep, hDeep), Is.EqualTo(expectedCDeep).Within(1e-4f));
            Assert.That(WaveDispersion.GroupVelocity(kDeep, hDeep), Is.EqualTo(0.5f * expectedCDeep).Within(1e-4f));
            Assert.That(WaveDispersion.HorizontalOrbitalScale(kDeep, hDeep), Is.EqualTo(1f).Within(1e-4f));

            // Shallow water: kh << 1 => c ~ sqrt(g*h), cg ~ c, horizontal orbital scale > 1.
            float kShallow = 2f * Mathf.PI / 100f;
            float hShallow = 1.0f;
            float expectedCShallow = Mathf.Sqrt(WaveDispersion.Gravity * hShallow);
            Assert.That(WaveDispersion.PhaseSpeed(kShallow, hShallow), Is.EqualTo(expectedCShallow).Within(0.02f));
            Assert.That(WaveDispersion.GroupVelocity(kShallow, hShallow), Is.EqualTo(expectedCShallow).Within(0.03f));
            Assert.That(WaveDispersion.HorizontalOrbitalScale(kShallow, hShallow), Is.GreaterThan(10f));
        }

        [Test]
        public void TmaDepthFactor_TransitionsSmoothlyFromShallowToDeep()
        {
            double h = 4.0;
            double omegaAt1 = Math.Sqrt(WaveDispersion.Gravity / h);
            double omegaAt2 = 2.0 * omegaAt1;

            Assert.That(WaveDispersion.TmaDepthFactor(0.5 * omegaAt1, h), Is.EqualTo(0.125).Within(1e-6));
            Assert.That(WaveDispersion.TmaDepthFactor(omegaAt1, h), Is.EqualTo(0.5).Within(1e-6));
            Assert.That(WaveDispersion.TmaDepthFactor(1.5 * omegaAt1, h), Is.EqualTo(0.875).Within(1e-6));
            Assert.That(WaveDispersion.TmaDepthFactor(omegaAt2, h), Is.EqualTo(1.0).Within(1e-6));
            Assert.That(WaveDispersion.TmaDepthFactor(3.0 * omegaAt1, h), Is.EqualTo(1.0).Within(1e-6));
        }

        [Test]
        public void SlopedBeachBathymetry_IncreasesLinearlyOffshoreAndClamps()
        {
            var go = new GameObject("BeachBathymetry");
            try
            {
                var beach = go.AddComponent<SlopedBeachBathymetry>();
                using (var so = new SerializedObject(beach))
                {
                    so.FindProperty("offshoreHeading").floatValue = 0f; // +Z is offshore
                    so.FindProperty("shorelineOffset").floatValue = 0f;
                    so.FindProperty("beachSlope").floatValue = 0.1f;
                    so.FindProperty("minimumDepth").floatValue = 0.5f;
                    so.FindProperty("maximumDepth").floatValue = 5.0f;
                    so.ApplyModifiedPropertiesWithoutUndo();
                }

                // Onshore (z < 0) clamps to minimumDepth.
                Assert.That(beach.SampleWaterDepth(new Vector2(0f, -10f)), Is.EqualTo(0.5f).Within(1e-5f));
                // 20m offshore => 0.5 + 20 * 0.1 = 2.5m.
                Assert.That(beach.SampleWaterDepth(new Vector2(0f, 20f)), Is.EqualTo(2.5f).Within(1e-5f));
                // Far offshore (z = 100) clamps to maximumDepth.
                Assert.That(beach.SampleWaterDepth(new Vector2(0f, 100f)), Is.EqualTo(5.0f).Within(1e-5f));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void OceanSurface_SampleWaterDepth_UsesDefaultOrAssignedBathymetry()
        {
            var go = new GameObject("CoastalOceanSurface");
            try
            {
                var surface = go.AddComponent<OceanSurface>();
                using (var so = new SerializedObject(surface))
                {
                    so.FindProperty("defaultWaterDepth").floatValue = 42f;
                    so.ApplyModifiedPropertiesWithoutUndo();
                }

                Assert.That(surface.SampleWaterDepth(new Vector3(5f, 0f, 10f)), Is.EqualTo(42f).Within(1e-5f));

                var beach = go.AddComponent<SlopedBeachBathymetry>();
                using (var so = new SerializedObject(beach))
                {
                    so.FindProperty("offshoreHeading").floatValue = 0f;
                    so.FindProperty("shorelineOffset").floatValue = 0f;
                    so.FindProperty("beachSlope").floatValue = 0.2f;
                    so.FindProperty("minimumDepth").floatValue = 1.0f;
                    so.FindProperty("maximumDepth").floatValue = 20f;
                    so.ApplyModifiedPropertiesWithoutUndo();
                }

                surface.SetBathymetryProvider(beach);
                Assert.That(surface.SampleWaterDepth(new Vector3(0f, 0f, 10f)), Is.EqualTo(3.0f).Within(1e-5f));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(go);
            }
        }
    }
}
