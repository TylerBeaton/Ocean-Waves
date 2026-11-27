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
    }
}
