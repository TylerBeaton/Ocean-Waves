using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace OceanWaves.Tests
{
    public sealed class SeaStatePresetTests
    {
        [Test]
        public void ApplyPreset_CopiesEntriesWithoutMutatingPreset()
        {
            var layer = SeaStatePresetGenerator.CreateJonswap("Test Jonswap", 1.2f, 4.0f, 3.3f, 20f, 10f, 0.3f, 42);
            var preset = SeaStatePresetGenerator.BuildInMemoryPreset("Test Preset", "Test", (layer, 1.0f));
            var go = new GameObject("PresetSurface");
            try
            {
                var surface = go.AddComponent<OceanSurface>();
                surface.ApplyPreset(preset);

                // Mutate surface entry weight and verify preset stays at 1.0.
                using (var so = new SerializedObject(surface))
                {
                    var entries = so.FindProperty("waveLayers.entries");
                    Assert.That(entries.arraySize, Is.EqualTo(1));
                    entries.GetArrayElementAtIndex(0).FindPropertyRelative("weight").floatValue = 0.25f;
                    so.ApplyModifiedPropertiesWithoutUndo();
                }

                using (var presetSo = new SerializedObject(preset))
                {
                    float presetWeight = presetSo.FindProperty("waveLayers.entries")
                        .GetArrayElementAtIndex(0)
                        .FindPropertyRelative("weight").floatValue;
                    Assert.That(presetWeight, Is.EqualTo(1.0f).Within(1e-5f));
                }
            }
            finally
            {
                Object.DestroyImmediate(go);
                Object.DestroyImmediate(preset);
                Object.DestroyImmediate(layer);
            }
        }

        [Test]
        public void ApplyPreset_UpdatesSampledKinematicsImmediately()
        {
            var layer = SeaStatePresetGenerator.CreatePiersonMoskowitz("Test PM", 10f, 30f, 10f, 0.4f, 77);
            var preset = SeaStatePresetGenerator.BuildInMemoryPreset("Rough PM", "Rough", (layer, 1.0f));
            var go = new GameObject("PresetSurface");
            try
            {
                var surface = go.AddComponent<OceanSurface>();
                WaveSample before = surface.Sample(new Vector3(4f, 0f, -6f), 1.5f);
                Assert.That(before.Height, Is.EqualTo(0f).Within(1e-5f));
                Assert.That(before.Velocity.magnitude, Is.LessThan(1e-5f));

                surface.ApplyPreset(preset);
                WaveSample after = surface.Sample(new Vector3(4f, 0f, -6f), 1.5f);
                Assert.That(Mathf.Abs(after.Height), Is.GreaterThan(0.01f));
                Assert.That(after.Normal.magnitude, Is.EqualTo(1f).Within(1e-5f));
                Assert.That(after.Normal.y, Is.GreaterThan(0f));
                Assert.That(after.Velocity.magnitude, Is.GreaterThan(0.01f));
            }
            finally
            {
                Object.DestroyImmediate(go);
                Object.DestroyImmediate(preset);
                Object.DestroyImmediate(layer);
            }
        }

        [Test]
        public void BimodalPreset_ProducesFiniteKinematicsMatchingFiniteDifferenceNormal()
        {
            var swell = SeaStatePresetGenerator.CreateGerstner("Swell",
                new GerstnerWaveComponent(0.55f, 24f, 0.7f, 20f, 0f),
                new GerstnerWaveComponent(0.25f, 15f, 0.5f, -35f, 1.1f));
            var chop = SeaStatePresetGenerator.CreateJonswap("Chop", 0.9f, 3.8f, 3.3f, 65f, 8f, 0.35f, 404);
            var preset = SeaStatePresetGenerator.BuildInMemoryPreset("Douglas 4", "Bimodal", (swell, 1f), (chop, 1f));
            var go = new GameObject("BimodalSurface");
            try
            {
                var surface = go.AddComponent<OceanSurface>();
                surface.ApplyPreset(preset);

                var p = new Vector3(-5.2f, 0f, 8.4f);
                float t = 2.3f;
                WaveSample s = surface.Sample(p, t);

                const float eps = 0.002f;
                float dydx = (surface.SampleHeight(p + new Vector3(eps, 0f, 0f), t)
                            - surface.SampleHeight(p - new Vector3(eps, 0f, 0f), t)) / (2f * eps);
                float dydz = (surface.SampleHeight(p + new Vector3(0f, 0f, eps), t)
                            - surface.SampleHeight(p - new Vector3(0f, 0f, eps), t)) / (2f * eps);
                Vector3 fdNormal = new Vector3(-dydx, 1f, -dydz).normalized;

                Assert.That(s.Height, Is.EqualTo(surface.SampleHeight(p, t)).Within(1e-5f));
                Assert.That(Vector3.Angle(s.Normal, fdNormal), Is.LessThan(0.2f));
                Assert.That(s.Velocity.magnitude, Is.GreaterThan(0.05f));
            }
            finally
            {
                Object.DestroyImmediate(go);
                Object.DestroyImmediate(preset);
                Object.DestroyImmediate(swell);
                Object.DestroyImmediate(chop);
            }
        }

        [Test]
        public void CoastalBreakingAndRoguePresets_ProduceValidFiniteKinematics()
        {
            var tma = SeaStatePresetGenerator.CreateTma("TMA", 1.6f, 5.5f, 3.3f, 4.5f, 15f, 14f, 0.4f, 707);
            var beachBreaker = SeaStatePresetGenerator.CreateBreaking(
                "Beach", 1.0f, 22f, 0f, 0.7f, BreakingWaveLayer.BreakingTriggerMode.Bathymetry, 0.85f, 2.2f, 0.45f);
            var stormBreaker = SeaStatePresetGenerator.CreateBreaking(
                "Storm", 1.1f, 20f, 10f, 0.7f, BreakingWaveLayer.BreakingTriggerMode.SteepnessGroup, 0.85f, 2.0f, 0.4f);
            var rogue = SeaStatePresetGenerator.CreateRogue(
                "Rogue", 3.5f, Vector2.zero, 4.0f, 12.0f, 5.5f, 0f, 12f, 0.45f, 909);

            var pTma = SeaStatePresetGenerator.BuildInMemoryPreset("TMA", "TMA", (tma, 1f));
            var pBeach = SeaStatePresetGenerator.BuildInMemoryPreset("Beach", "Beach", (beachBreaker, 1f), (tma, 0.25f));
            var pStorm = SeaStatePresetGenerator.BuildInMemoryPreset("Storm", "Storm", (stormBreaker, 1f));
            var pRogue = SeaStatePresetGenerator.BuildInMemoryPreset("Rogue", "Rogue", (rogue, 1f));

            var go = new GameObject("NewPresetsSurface");
            try
            {
                var surface = go.AddComponent<OceanSurface>();
                foreach (var preset in new[] { pTma, pBeach, pStorm, pRogue })
                {
                    surface.ApplyPreset(preset);
                    WaveSample s = surface.Sample(new Vector3(0f, 0f, 0f), 4.0f);
                    Assert.That(float.IsFinite(s.Height), Is.True, $"Non-finite height in {preset.name}");
                    Assert.That(s.Normal.magnitude, Is.EqualTo(1f).Within(1e-4f), $"Invalid normal in {preset.name}");
                    Assert.That(s.Normal.y, Is.GreaterThan(0f), $"Inverted normal in {preset.name}");
                    Assert.That(float.IsFinite(s.Velocity.sqrMagnitude), Is.True, $"Non-finite velocity in {preset.name}");
                }
            }
            finally
            {
                Object.DestroyImmediate(go);
                Object.DestroyImmediate(pTma);
                Object.DestroyImmediate(pBeach);
                Object.DestroyImmediate(pStorm);
                Object.DestroyImmediate(pRogue);
                Object.DestroyImmediate(tma);
                Object.DestroyImmediate(beachBreaker);
                Object.DestroyImmediate(stormBreaker);
                Object.DestroyImmediate(rogue);
            }
        }
    }
}
