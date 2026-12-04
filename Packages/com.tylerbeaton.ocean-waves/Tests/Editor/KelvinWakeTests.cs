using NUnit.Framework;
using UnityEngine;

namespace OceanWaves.Tests
{
    public sealed class KelvinWakeTests
    {
        [Test]
        public void KelvinWake_ZeroAheadOfBowAndConfinedWithin19Point47DegreeWedge()
        {
            // Vessel at (0, 0) traveling along +Z at 6 m/s.
            var wake = new KelvinWakeDisturbance(
                bowXZ: Vector2.zero,
                forwardDirection: Vector2.up,
                speed: 6.0f,
                amplitude: 0.4f,
                beam: 2.0f,
                wakeLength: 45f,
                cuspScale: 1.4f);

            // 1. Strictly zero ahead of the bow (z > 0).
            Assert.That(wake.SampleDisplacement(new Vector2(0f, 2f), 0f), Is.EqualTo(0f));
            Assert.That(wake.SampleDisplacement(new Vector2(3f, 0.5f), 0f), Is.EqualTo(0f));

            // 2. Clear cusp energy right along the 19.47-degree Kelvin arm at z = -20m (x = 20 * tan(19.47 deg) ~ 7.07m).
            float behind = 20f;
            float cuspX = behind * KelvinWakeDisturbance.KelvinWedgeTanHalfAngle + 1.0f;
            float maxOnCusp = 0f;
            for (float dz = -3.0f; dz <= 3.0f; dz += 0.25f)
            {
                float val = Mathf.Abs(wake.SampleDisplacement(new Vector2(cuspX, -(behind + dz)), 0f));
                if (val > maxOnCusp)
                {
                    maxOnCusp = val;
                }
            }
            Assert.That(maxOnCusp, Is.GreaterThan(0.08f), $"Expected clear cusp wave near Kelvin arm x={cuspX}, got {maxOnCusp}");

            // 3. Negligible far outside the 19.47-degree wedge (e.g. 45 degrees: x = 20m at z = -20m).
            float outsideWedge = Mathf.Abs(wake.SampleDisplacement(new Vector2(20f, -20f), 0f));
            Assert.That(outsideWedge, Is.EqualTo(0f));
        }

        [Test]
        public void KelvinWake_ZeroWhenStationaryAndIntegratesWithOceanSurfaceKinematics()
        {
            var go = new GameObject("KelvinWakeOcean");
            try
            {
                var surface = go.AddComponent<OceanSurface>();
                var wake = new KelvinWakeDisturbance(
                    bowXZ: new Vector2(0f, 10f),
                    forwardDirection: Vector2.up,
                    speed: 0f,
                    amplitude: 0.4f);
                surface.RegisterDisturbance(wake);

                // Stationary vessel produces zero wake.
                Assert.That(surface.SampleHeight(new Vector3(0f, 0f, 0f), 0f), Is.EqualTo(0f).Within(1e-5f));

                // Accelerate to 6.5 m/s and verify analytical normal matches finite-difference height gradient.
                wake.UpdateVesselState(new Vector2(0f, 10f), Vector2.up, speed: 6.5f, amplitude: 0.4f);

                var probe = new Vector3(3.2f, 0f, -2.5f); // Inside wake behind bow at z=10
                WaveSample s = surface.Sample(probe, 0f);

                const float eps = 0.01f;
                float dydx = (surface.SampleHeight(probe + new Vector3(eps, 0f, 0f), 0f)
                            - surface.SampleHeight(probe - new Vector3(eps, 0f, 0f), 0f)) / (2f * eps);
                float dydz = (surface.SampleHeight(probe + new Vector3(0f, 0f, eps), 0f)
                            - surface.SampleHeight(probe - new Vector3(0f, 0f, eps), 0f)) / (2f * eps);
                Vector3 fdNormal = new Vector3(-dydx, 1f, -dydz).normalized;

                Assert.That(s.Height, Is.EqualTo(surface.SampleHeight(probe, 0f)).Within(1e-5f));
                Assert.That(Vector3.Angle(s.Normal, fdNormal), Is.LessThan(0.25f),
                    $"Kelvin wake normal mismatch: analytic={s.Normal}, fd={fdNormal}");
                Assert.That(s.Normal.y, Is.GreaterThan(0f));
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void KelvinWake_SymmetryAcrossVesselCenterline()
        {
            var wake = new KelvinWakeDisturbance(
                bowXZ: Vector2.zero,
                forwardDirection: Vector2.up,
                speed: 7.0f,
                amplitude: 0.4f);

            float port = wake.SampleDisplacement(new Vector2(-4.5f, -15f), 0f);
            float starboard = wake.SampleDisplacement(new Vector2(4.5f, -15f), 0f);
            Assert.That(port, Is.EqualTo(starboard).Within(1e-5f));
        }

        [Test]
        public void KelvinWakeEmitter_ApplyPreset_UpdatesParametersCleanly()
        {
            var preset = ScriptableObject.CreateInstance<KelvinWakePreset>();
            var go = new GameObject("PresetWakeEmitter");
            try
            {
                using (var so = new UnityEditor.SerializedObject(preset))
                {
                    so.FindProperty("amplitude").floatValue = 0.22f;
                    so.FindProperty("hullBeam").floatValue = 3.2f;
                    so.FindProperty("wakeLength").floatValue = 42f;
                    so.FindProperty("cuspScale").floatValue = 1.2f;
                    so.FindProperty("suggestedSpeed").floatValue = 5.0f;
                    so.ApplyModifiedPropertiesWithoutUndo();
                }

                var emitter = go.AddComponent<KelvinWakeEmitter>();
                emitter.ApplyPreset(preset);

                using var emitterSo = new UnityEditor.SerializedObject(emitter);
                Assert.That(emitterSo.FindProperty("amplitude").floatValue, Is.EqualTo(0.22f).Within(1e-5f));
                Assert.That(emitterSo.FindProperty("hullBeam").floatValue, Is.EqualTo(3.2f).Within(1e-5f));
                Assert.That(emitterSo.FindProperty("wakeLength").floatValue, Is.EqualTo(42f).Within(1e-5f));
                Assert.That(emitterSo.FindProperty("cuspScale").floatValue, Is.EqualTo(1.2f).Within(1e-5f));
                Assert.That(emitterSo.FindProperty("demoSpeed").floatValue, Is.EqualTo(5.0f).Within(1e-5f));
            }
            finally
            {
                Object.DestroyImmediate(go);
                Object.DestroyImmediate(preset);
            }
        }

        [Test]
        public void KelvinWake_DisplacementNeverExceedsConfiguredAmplitudeAcrossSpeeds()
        {
            const float amplitude = 0.2f;
            float[] speeds = { 0.4f, 1.5f, 3.0f, 5.0f, 10.0f };
            foreach (float speed in speeds)
            {
                var wake = new KelvinWakeDisturbance(
                    bowXZ: Vector2.zero,
                    forwardDirection: Vector2.up,
                    speed: speed,
                    amplitude: amplitude,
                    beam: 2.0f,
                    wakeLength: 32f,
                    cuspScale: 1.2f);

                for (float z = -34f; z <= 2f; z += 1.0f)
                {
                    for (float x = -15f; x <= 15f; x += 1.0f)
                    {
                        float y = wake.SampleDisplacement(new Vector2(x, z), 0f);
                        Assert.That(Mathf.Abs(y), Is.LessThanOrEqualTo(amplitude + 1e-4f),
                            $"Wake exceeded configured amplitude at speed={speed}, pos=({x},{z}): y={y}");
                    }
                }
            }
        }

        [Test]
        public void KelvinWake_CurvedTrail_FollowsTurnedPathAndFadesWithAge()
        {
            // Build a 90-degree curved boat trail: came from (-15, -15) -> (0, -15) -> curved to bow at (0, 0) heading +Z.
            var trail = new[]
            {
                new KelvinWakeDisturbance.TrailSample(new Vector2(0f, 0f), 0f, 5.0f, 10.0f),
                new KelvinWakeDisturbance.TrailSample(new Vector2(0f, -8f), 8f, 5.0f, 8.4f),
                new KelvinWakeDisturbance.TrailSample(new Vector2(-4f, -14f), 15.2f, 5.0f, 7.0f),
                new KelvinWakeDisturbance.TrailSample(new Vector2(-12f, -15f), 23.3f, 5.0f, 5.4f)
            };

            var wake = new KelvinWakeDisturbance(Vector2.zero, Vector2.up, 5.0f, amplitude: 0.4f);
            wake.UpdateTrailState(trail, Vector2.up, 5.0f, amplitude: 0.4f, beam: 2.2f, wakeLength: 36f, cuspScale: 1.2f, trailFadeLifetime: 6.0f);

            // Along the curved tail near (-10, -15) at t = 10s, there should be clear wake energy (where a straight +Z ray would be 0!).
            float maxOnCurvedTail = 0f;
            for (float dx = -3f; dx <= 3f; dx += 0.5f)
            {
                float val = Mathf.Abs(wake.SampleDisplacement(new Vector2(-8f + dx, -15f), 10.0f));
                if (val > maxOnCurvedTail)
                {
                    maxOnCurvedTail = val;
                }
            }
            Assert.That(maxOnCurvedTail, Is.GreaterThan(0.05f), "Expected curved wake along turned path.");

            // Far after trailFadeLifetime (t = 20s), the wake has faded cleanly to zero.
            Assert.That(wake.SampleDisplacement(new Vector2(-8f, -15f), 20.0f), Is.EqualTo(0f));
        }
    }
}
