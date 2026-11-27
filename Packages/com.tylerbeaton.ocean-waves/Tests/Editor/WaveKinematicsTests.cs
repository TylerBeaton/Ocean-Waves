using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace OceanWaves.Tests
{
    public sealed class WaveKinematicsTests
    {
        private sealed class MinimalTestWaveLayer : WaveLayer
        {
            public override float SampleDisplacement(Vector2 worldXZ, float simulationTime)
            {
                return 0.4f * Mathf.Sin(0.5f * worldXZ.x + 0.3f * worldXZ.y - 1.2f * simulationTime);
            }
        }

        [Test]
        public void EmptyStack_ReturnsFlatSampleAtNeutralHeight()
        {
            var go = new GameObject("EmptyOceanSurface");
            try
            {
                go.transform.position = new Vector3(0f, 3.25f, 0f);
                var surface = go.AddComponent<OceanSurface>();
                using (var so = new SerializedObject(surface))
                {
                    so.FindProperty("baseHeightOffset").floatValue = 1.5f;
                    so.ApplyModifiedPropertiesWithoutUndo();
                }

                WaveSample sample = surface.Sample(new Vector3(5f, 0f, -8f), 2.1f);
                Assert.That(sample.Height, Is.EqualTo(4.75f).Within(1e-5f));
                Assert.That(Vector3.Distance(sample.Normal, Vector3.up), Is.LessThan(1e-5f));
                Assert.That(sample.Velocity.magnitude, Is.LessThan(1e-5f));
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void SineWaveLayer_NormalAndAiryOrbitalVelocityAreExact()
        {
            var sine = ScriptableObject.CreateInstance<SineWaveLayer>();
            var go = CreateSurfaceWithLayers((sine, 1f));
            try
            {
                var surface = go.GetComponent<OceanSurface>();
                // Default SineWaveLayer: A = 0.5, wavelength = 20, dir = +Z (0, 1), speed = 2, phase = 0.
                float k = 2f * Mathf.PI / 20f;
                float omega = k * 2f;

                // At crest: z = 5, t = 0 => phase = pi/2, sin = 1, cos = 0.
                WaveSample crest = surface.Sample(new Vector3(0f, 0f, 5f), 0f);
                Assert.That(crest.Height, Is.EqualTo(0.5f).Within(1e-5f));
                Assert.That(Vector3.Distance(crest.Normal, Vector3.up), Is.LessThan(1e-5f));
                Assert.That(crest.Velocity.x, Is.EqualTo(0f).Within(1e-5f));
                Assert.That(crest.Velocity.y, Is.EqualTo(0f).Within(1e-5f));
                Assert.That(crest.Velocity.z, Is.EqualTo(0.5f * omega).Within(1e-4f));

                // At trough: z = 15, t = 0 => phase = 3pi/2, sin = -1, cos = 0.
                WaveSample trough = surface.Sample(new Vector3(0f, 0f, 15f), 0f);
                Assert.That(trough.Height, Is.EqualTo(-0.5f).Within(1e-5f));
                Assert.That(trough.Velocity.z, Is.EqualTo(-0.5f * omega).Within(1e-4f));

                // General point: verify normal and vertical velocity against finite differences.
                var p = new Vector3(3.7f, 0f, 8.2f);
                float t = 1.35f;
                WaveSample s = surface.Sample(p, t);
                AssertSampleMatchesFiniteDifferences(surface, p, t, s);
            }
            finally
            {
                Object.DestroyImmediate(go);
                Object.DestroyImmediate(sine);
            }
        }

        [Test]
        public void GerstnerWaveLayer_NormalAndOrbitalVelocityMatchFiniteDifferencesWithSlopeClamp()
        {
            var gerstner = ScriptableObject.CreateInstance<GerstnerWaveLayer>();
            // Weight 2.5 triggers horizontal slope clamping (<= 0.75).
            var go = CreateSurfaceWithLayers((gerstner, 2.5f));
            try
            {
                var surface = go.GetComponent<OceanSurface>();
                var points = new[]
                {
                    new Vector3(0f, 0f, 0f),
                    new Vector3(4.3f, 0f, -6.1f),
                    new Vector3(-9.5f, 0f, 11.2f)
                };
                float t = 2.4f;

                foreach (var p in points)
                {
                    WaveSample s = surface.Sample(p, t);
                    Assert.That(s.Height, Is.EqualTo(surface.SampleHeight(p, t)).Within(1e-5f));
                    Assert.That(s.Normal.magnitude, Is.EqualTo(1f).Within(1e-5f));
                    Assert.That(s.Normal.y, Is.GreaterThan(0f));

                    // Verify analytical normal matches numerical surface height gradient at fixed world XZ.
                    Vector3 fdNormal = ComputeFiniteDifferenceNormal(surface, p, t);
                    Assert.That(Vector3.Angle(s.Normal, fdNormal), Is.LessThan(0.15f),
                        $"Normal mismatch at {p}: analytic={s.Normal}, fd={fdNormal}");
                }

                // Verify Lagrangian particle velocity dP/dt at fixed reference coordinate matches Sample(P(t), t).Velocity.
                var refXZ = new Vector2(5.1f, -3.4f);
                const float dt = 0.001f;
                WaveLayerStack stack = GetStack(surface);
                float hScale = stack.GetHorizontalScale();

                Vector3 pNow = new Vector3(refXZ.x, 0f, refXZ.y) + stack.SampleOffsetAtReference(refXZ, t, hScale);
                Vector3 pPlus = new Vector3(refXZ.x, 0f, refXZ.y) + stack.SampleOffsetAtReference(refXZ, t + dt, hScale);
                Vector3 pMinus = new Vector3(refXZ.x, 0f, refXZ.y) + stack.SampleOffsetAtReference(refXZ, t - dt, hScale);
                Vector3 fdVelocity = (pPlus - pMinus) / (2f * dt);

                WaveSample sampleAtParticle = surface.Sample(pNow, t);
                Assert.That(Vector3.Distance(sampleAtParticle.Velocity, fdVelocity), Is.LessThan(2e-3f),
                    $"Velocity mismatch: analytic={sampleAtParticle.Velocity}, fd={fdVelocity}");
            }
            finally
            {
                Object.DestroyImmediate(go);
                Object.DestroyImmediate(gerstner);
            }
        }

        [Test]
        public void JonswapWaveLayer_NormalAndVerticalVelocityMatchFiniteDifferences()
        {
            var jonswap = ScriptableObject.CreateInstance<JonswapWaveLayer>();
            var go = CreateSurfaceWithLayers((jonswap, 1f));
            try
            {
                var surface = go.GetComponent<OceanSurface>();
                var points = new[]
                {
                    new Vector3(-7.2f, 0f, 3.5f),
                    new Vector3(12.4f, 0f, -9.8f)
                };

                foreach (var p in points)
                {
                    float t = 1.85f;
                    WaveSample s = surface.Sample(p, t);
                    AssertSampleMatchesFiniteDifferences(surface, p, t, s);
                }
            }
            finally
            {
                Object.DestroyImmediate(go);
                Object.DestroyImmediate(jonswap);
            }
        }

        [Test]
        public void MixedStack_NormalMatchesFiniteDifferences()
        {
            var sine = ScriptableObject.CreateInstance<SineWaveLayer>();
            var gerstner = ScriptableObject.CreateInstance<GerstnerWaveLayer>();
            var jonswap = ScriptableObject.CreateInstance<JonswapWaveLayer>();
            var go = CreateSurfaceWithLayers((sine, 0.6f), (gerstner, 1.4f), (jonswap, 0.8f));
            try
            {
                var surface = go.GetComponent<OceanSurface>();
                var p = new Vector3(6.2f, 0f, -4.7f);
                float t = 3.1f;

                WaveSample s = surface.Sample(p, t);
                Vector3 fdNormal = ComputeFiniteDifferenceNormal(surface, p, t);
                Assert.That(s.Height, Is.EqualTo(surface.SampleHeight(p, t)).Within(1e-5f));
                Assert.That(Vector3.Angle(s.Normal, fdNormal), Is.LessThan(0.15f),
                    $"Mixed stack normal mismatch: analytic={s.Normal}, fd={fdNormal}");
            }
            finally
            {
                Object.DestroyImmediate(go);
                Object.DestroyImmediate(sine);
                Object.DestroyImmediate(gerstner);
                Object.DestroyImmediate(jonswap);
            }
        }

        [Test]
        public void CustomWaveLayerFallback_ProducesAccurateNormalAndVerticalVelocity()
        {
            var custom = ScriptableObject.CreateInstance<MinimalTestWaveLayer>();
            var go = CreateSurfaceWithLayers((custom, 1f));
            try
            {
                var surface = go.GetComponent<OceanSurface>();
                var p = new Vector3(2.5f, 0f, -1.7f);
                float t = 0.9f;

                WaveSample s = surface.Sample(p, t);
                AssertSampleMatchesFiniteDifferences(surface, p, t, s);
            }
            finally
            {
                Object.DestroyImmediate(go);
                Object.DestroyImmediate(custom);
            }
        }

        [Test]
        public void GerstnerWaveLayer_MultiTrain_SuperposesDisplacementAndSlopeBound()
        {
            var singleA = ScriptableObject.CreateInstance<GerstnerWaveLayer>();
            var singleB = ScriptableObject.CreateInstance<GerstnerWaveLayer>();
            var multi = ScriptableObject.CreateInstance<GerstnerWaveLayer>();
            try
            {
                SetGerstnerWaves(singleA, new GerstnerWaveComponent(0.7f, 18f, 0.8f, 20f, 0.3f));
                SetGerstnerWaves(singleB, new GerstnerWaveComponent(0.45f, 11f, 0.6f, -55f, 1.1f));
                SetGerstnerWaves(multi,
                    new GerstnerWaveComponent(0.7f, 18f, 0.8f, 20f, 0.3f),
                    new GerstnerWaveComponent(0.45f, 11f, 0.6f, -55f, 1.1f));

                Assert.That(multi.HorizontalSlopeBound,
                    Is.EqualTo(singleA.HorizontalSlopeBound + singleB.HorizontalSlopeBound).Within(1e-5f));

                var xz = new Vector2(4.2f, -7.8f);
                float t = 1.9f;
                Assert.That(multi.SampleDisplacement(xz, t),
                    Is.EqualTo(singleA.SampleDisplacement(xz, t) + singleB.SampleDisplacement(xz, t)).Within(1e-5f));
                Assert.That(
                    Vector2.Distance(
                        multi.SampleHorizontalDisplacement(xz, t),
                        singleA.SampleHorizontalDisplacement(xz, t) + singleB.SampleHorizontalDisplacement(xz, t)),
                    Is.LessThan(1e-5f));
            }
            finally
            {
                Object.DestroyImmediate(singleA);
                Object.DestroyImmediate(singleB);
                Object.DestroyImmediate(multi);
            }
        }

        [Test]
        public void GerstnerWaveLayer_MultiTrain_NormalAndVelocityMatchFiniteDifferences()
        {
            var multi = ScriptableObject.CreateInstance<GerstnerWaveLayer>();
            SetGerstnerWaves(multi,
                new GerstnerWaveComponent(0.8f, 16f, 0.85f, 25f, 0.2f),
                new GerstnerWaveComponent(0.5f, 9f, 0.75f, 110f, 1.4f),
                new GerstnerWaveComponent(0.3f, 6f, 0.6f, -40f, 2.7f));
            var go = CreateSurfaceWithLayers((multi, 1.5f));
            try
            {
                var surface = go.GetComponent<OceanSurface>();
                float t = 2.15f;
                var p = new Vector3(-3.8f, 0f, 6.4f);

                WaveSample s = surface.Sample(p, t);
                Vector3 fdNormal = ComputeFiniteDifferenceNormal(surface, p, t);
                Assert.That(s.Height, Is.EqualTo(surface.SampleHeight(p, t)).Within(1e-5f));
                Assert.That(Vector3.Angle(s.Normal, fdNormal), Is.LessThan(0.15f),
                    $"Multi-train Gerstner normal mismatch: analytic={s.Normal}, fd={fdNormal}");

                var refXZ = new Vector2(2.3f, -5.1f);
                const float dt = 0.001f;
                WaveLayerStack stack = GetStack(surface);
                float hScale = stack.GetHorizontalScale();

                Vector3 pNow = new Vector3(refXZ.x, 0f, refXZ.y) + stack.SampleOffsetAtReference(refXZ, t, hScale);
                Vector3 pPlus = new Vector3(refXZ.x, 0f, refXZ.y) + stack.SampleOffsetAtReference(refXZ, t + dt, hScale);
                Vector3 pMinus = new Vector3(refXZ.x, 0f, refXZ.y) + stack.SampleOffsetAtReference(refXZ, t - dt, hScale);
                Vector3 fdVelocity = (pPlus - pMinus) / (2f * dt);

                WaveSample sampleAtParticle = surface.Sample(pNow, t);
                Assert.That(Vector3.Distance(sampleAtParticle.Velocity, fdVelocity), Is.LessThan(2e-3f),
                    $"Multi-train Gerstner velocity mismatch: analytic={sampleAtParticle.Velocity}, fd={fdVelocity}");
            }
            finally
            {
                Object.DestroyImmediate(go);
                Object.DestroyImmediate(multi);
            }
        }

        [Test]
        public void GerstnerWaveLayer_EmptyWaveArray_ReturnsZero()
        {
            var layer = ScriptableObject.CreateInstance<GerstnerWaveLayer>();
            try
            {
                SetGerstnerWaves(layer);
                Assert.That(layer.HorizontalSlopeBound, Is.EqualTo(0f));
                Assert.That(layer.SampleDisplacement(new Vector2(3f, 4f), 1f), Is.EqualTo(0f));
                Assert.That(layer.SampleHorizontalDisplacement(new Vector2(3f, 4f), 1f), Is.EqualTo(Vector2.zero));
                WaveLayerSample k = layer.SampleKinematics(new Vector2(3f, 4f), 1f);
                Assert.That(k.VerticalDisplacement, Is.EqualTo(0f));
                Assert.That(k.Velocity, Is.EqualTo(Vector3.zero));
            }
            finally
            {
                Object.DestroyImmediate(layer);
            }
        }

        private static void SetGerstnerWaves(GerstnerWaveLayer layer, params GerstnerWaveComponent[] components)
        {
            using var so = new SerializedObject(layer);
            var waves = so.FindProperty("waves");
            waves.arraySize = components.Length;
            for (int i = 0; i < components.Length; i++)
            {
                var elem = waves.GetArrayElementAtIndex(i);
                elem.FindPropertyRelative("amplitude").floatValue = components[i].amplitude;
                elem.FindPropertyRelative("wavelength").floatValue = components[i].wavelength;
                elem.FindPropertyRelative("steepness").floatValue = components[i].steepness;
                elem.FindPropertyRelative("travelHeading").floatValue = components[i].travelHeading;
                elem.FindPropertyRelative("phaseOffsetRadians").floatValue = components[i].phaseOffsetRadians;
            }
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static GameObject CreateSurfaceWithLayers(params (WaveLayer layer, float weight)[] layers)
        {
            var go = new GameObject("TestOceanSurface");
            var surface = go.AddComponent<OceanSurface>();
            using (var so = new SerializedObject(surface))
            {
                var entries = so.FindProperty("waveLayers.entries");
                entries.arraySize = layers.Length;
                for (int i = 0; i < layers.Length; i++)
                {
                    var entry = entries.GetArrayElementAtIndex(i);
                    entry.FindPropertyRelative("layer").objectReferenceValue = layers[i].layer;
                    entry.FindPropertyRelative("enabled").boolValue = true;
                    entry.FindPropertyRelative("weight").floatValue = layers[i].weight;
                }
                so.ApplyModifiedPropertiesWithoutUndo();
            }
            return go;
        }

        private static WaveLayerStack GetStack(OceanSurface surface)
        {
            var field = typeof(OceanSurface).GetField(
                "waveLayers",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            return (WaveLayerStack)field.GetValue(surface);
        }

        private static Vector3 ComputeFiniteDifferenceNormal(OceanSurface surface, Vector3 p, float t)
        {
            const float eps = 0.002f;
            float hxPlus = surface.SampleHeight(p + new Vector3(eps, 0f, 0f), t);
            float hxMinus = surface.SampleHeight(p - new Vector3(eps, 0f, 0f), t);
            float hzPlus = surface.SampleHeight(p + new Vector3(0f, 0f, eps), t);
            float hzMinus = surface.SampleHeight(p - new Vector3(0f, 0f, eps), t);

            float dydx = (hxPlus - hxMinus) / (2f * eps);
            float dydz = (hzPlus - hzMinus) / (2f * eps);
            return new Vector3(-dydx, 1f, -dydz).normalized;
        }

        private static void AssertSampleMatchesFiniteDifferences(OceanSurface surface, Vector3 p, float t, WaveSample s)
        {
            Assert.That(s.Height, Is.EqualTo(surface.SampleHeight(p, t)).Within(1e-5f));
            Assert.That(s.Normal.magnitude, Is.EqualTo(1f).Within(1e-5f));
            Assert.That(s.Normal.y, Is.GreaterThan(0f));

            Vector3 fdNormal = ComputeFiniteDifferenceNormal(surface, p, t);
            Assert.That(Vector3.Angle(s.Normal, fdNormal), Is.LessThan(0.15f),
                $"Normal mismatch at {p}: analytic={s.Normal}, fd={fdNormal}");

            const float dt = 0.001f;
            float fdVy = (surface.SampleHeight(p, t + dt) - surface.SampleHeight(p, t - dt)) / (2f * dt);
            Assert.That(s.Velocity.y, Is.EqualTo(fdVy).Within(2e-3f),
                $"Vertical velocity mismatch at {p}: analytic={s.Velocity.y}, fd={fdVy}");
        }
    }
}
