using NUnit.Framework;
using UnityEngine;

namespace OceanWaves.Tests
{
    public sealed class DisturbanceAndRippleTests
    {
        [Test]
        public void CircularRipple_ExpandsOutwardAtGroupVelocityAndDecaysWithRadius()
        {
            var ripple = new CircularRippleDisturbance(
                originXZ: Vector2.zero,
                startTime: 1.0f,
                amplitude: 0.6f,
                wavelength: 4.0f,
                packetWidth: 2.5f,
                lifetime: 12.0f,
                radialDamping: 10.0f);

            // At t = 4.0s (tau = 3.0s), ring peak radius R = groupSpeed * 3.0.
            float t1 = 4.0f;
            float r1 = ripple.GroupSpeed * 3.0f;
            float maxNearRing1 = MaxAbsDisplacementNearRadius(ripple, r1, t1);
            float farFromRing1 = Mathf.Abs(ripple.SampleDisplacement(new Vector2(r1 + 12f, 0f), t1));

            Assert.That(maxNearRing1, Is.GreaterThan(0.15f));
            Assert.That(farFromRing1, Is.LessThan(0.01f));

            // Later at t = 7.0s (tau = 6.0s), ring has expanded to r2 = 2 * r1 and attenuated radially.
            float t2 = 7.0f;
            float r2 = ripple.GroupSpeed * 6.0f;
            float maxNearRing2 = MaxAbsDisplacementNearRadius(ripple, r2, t2);
            Assert.That(maxNearRing2, Is.GreaterThan(0.05f));
            Assert.That(maxNearRing2, Is.LessThan(maxNearRing1));
        }

        [Test]
        public void CircularRipple_ExpiresCleanlyAfterLifetime()
        {
            var ripple = new CircularRippleDisturbance(Vector2.zero, startTime: 2.0f, lifetime: 5.0f);
            Assert.That(ripple.IsExpired(6.9f), Is.False);
            Assert.That(ripple.IsExpired(7.0f), Is.True);
            Assert.That(ripple.SampleDisplacement(new Vector2(3f, 0f), 7.5f), Is.EqualTo(0f));
        }

        [Test]
        public void CircularRipple_NormalAndVerticalVelocityMatchFiniteDifferences()
        {
            var go = new GameObject("RippleOcean");
            try
            {
                var surface = go.AddComponent<OceanSurface>();
                surface.EmitRipple(
                    new Vector3(2f, 0f, -1f),
                    amplitude: 0.55f,
                    wavelength: 4.5f,
                    packetWidth: 3.5f,
                    lifetime: 10.0f,
                    simulationTime: 0.0f);

                float t = 2.4f;
                var p = new Vector3(5.4f, 0f, 1.8f);
                WaveSample s = surface.Sample(p, t);

                const float eps = 0.002f;
                float dydx = (surface.SampleHeight(p + new Vector3(eps, 0f, 0f), t)
                            - surface.SampleHeight(p - new Vector3(eps, 0f, 0f), t)) / (2f * eps);
                float dydz = (surface.SampleHeight(p + new Vector3(0f, 0f, eps), t)
                            - surface.SampleHeight(p - new Vector3(0f, 0f, eps), t)) / (2f * eps);
                Vector3 fdNormal = new Vector3(-dydx, 1f, -dydz).normalized;

                const float dt = 0.001f;
                float fdVy = (surface.SampleHeight(p, t + dt) - surface.SampleHeight(p, t - dt)) / (2f * dt);

                Assert.That(s.Height, Is.EqualTo(surface.SampleHeight(p, t)).Within(1e-5f));
                Assert.That(Vector3.Angle(s.Normal, fdNormal), Is.LessThan(0.2f),
                    $"Ripple normal mismatch: analytic={s.Normal}, fd={fdNormal}");
                Assert.That(s.Velocity.y, Is.EqualTo(fdVy).Within(3e-3f),
                    $"Ripple vertical velocity mismatch: analytic={s.Velocity.y}, fd={fdVy}");
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void OceanSurface_DisturbancesComposeWithBackgroundLayersAndUnregisterCleanly()
        {
            var sine = ScriptableObject.CreateInstance<SineWaveLayer>();
            var go = new GameObject("CombinedRippleOcean");
            try
            {
                var surface = go.AddComponent<OceanSurface>();
                using (var so = new UnityEditor.SerializedObject(surface))
                {
                    var entries = so.FindProperty("waveLayers.entries");
                    entries.arraySize = 1;
                    var e0 = entries.GetArrayElementAtIndex(0);
                    e0.FindPropertyRelative("layer").objectReferenceValue = sine;
                    e0.FindPropertyRelative("enabled").boolValue = true;
                    e0.FindPropertyRelative("weight").floatValue = 1f;
                    so.ApplyModifiedPropertiesWithoutUndo();
                }

                var p = new Vector3(3.0f, 0f, 0f);
                float t = 1.8f;
                float baseHeight = surface.SampleHeight(p, t);

                CircularRippleDisturbance ripple = surface.EmitRipple(
                    Vector3.zero, amplitude: 0.6f, wavelength: 4.0f, packetWidth: 3.5f, lifetime: 8.0f, simulationTime: 0.0f);
                Assert.That(surface.ActiveDisturbanceCount, Is.EqualTo(1));

                float expectedDelta = ripple.SampleDisplacement(new Vector2(p.x, p.z), t);
                Assert.That(surface.SampleHeight(p, t), Is.EqualTo(baseHeight + expectedDelta).Within(1e-5f));

                surface.UnregisterDisturbance(ripple);
                Assert.That(surface.ActiveDisturbanceCount, Is.EqualTo(0));
                Assert.That(surface.SampleHeight(p, t), Is.EqualTo(baseHeight).Within(1e-5f));
            }
            finally
            {
                Object.DestroyImmediate(go);
                Object.DestroyImmediate(sine);
            }
        }

        private static float MaxAbsDisplacementNearRadius(CircularRippleDisturbance ripple, float radius, float t)
        {
            float maxAbs = 0f;
            for (int i = -10; i <= 10; i++)
            {
                float r = Mathf.Max(0f, radius + i * 0.2f);
                float val = Mathf.Abs(ripple.SampleDisplacement(new Vector2(r, 0f), t));
                if (val > maxAbs)
                {
                    maxAbs = val;
                }
            }
            return maxAbs;
        }
    }
}
