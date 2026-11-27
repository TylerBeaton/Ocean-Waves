using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace OceanWaves
{
    public static class SeaStatePresetGenerator
    {
        private const string DefaultPresetsFolder = "Assets/OceanWaves/Presets";

        [MenuItem("Tools/Ocean Waves/Generate Starter Sea State Presets")]
        public static void GenerateStarterPresets()
        {
            EnsureFolder(DefaultPresetsFolder);

            CreateOrReplacePreset(
                "Douglas 1 - Calm Rippled",
                "Douglas Sea Scale 1 (Calm / Rippled): light air fully developed sea (U10 = 2.8 m/s, Hm0 ~ 0.17 m).",
                CreatePiersonMoskowitz("Calm Rippled PM", windSpeed: 2.8f, heading: 15f, spread: 12f, steepness: 0.15f, seed: 101));

            CreateOrReplacePreset(
                "Douglas 3 - Slight Wind Sea",
                "Douglas Sea Scale 3 (Slight): developing wind sea modeled with JONSWAP (Hm0 = 0.85 m, Tp = 4.2 s, gamma = 3.3).",
                CreateJonswap("Slight Wind Sea JONSWAP", hm0: 0.85f, tp: 4.2f, gamma: 3.3f, heading: 25f, spread: 12f, steepness: 0.35f, seed: 303));

            CreateOrReplacePreset(
                "Douglas 4 - Moderate Swell + Chop",
                "Douglas Sea Scale 4 (Moderate): bimodal sea combining a multi-train Gerstner swell with crossing JONSWAP wind chop.",
                (CreateGerstner("Moderate Swell",
                    new GerstnerWaveComponent(0.55f, 24f, 0.7f, 20f, 0f),
                    new GerstnerWaveComponent(0.25f, 15f, 0.5f, -35f, 1.1f)), 1f),
                (CreateJonswap("Moderate Wind Chop", hm0: 0.9f, tp: 3.8f, gamma: 3.3f, heading: 65f, spread: 8f, steepness: 0.35f, seed: 404), 1f));

            CreateOrReplacePreset(
                "Douglas 5 - Rough Open Ocean",
                "Douglas Sea Scale 5 (Rough): fully developed open-ocean sea (Pierson-Moskowitz, U10 = 11.5 m/s, Hm0 ~ 2.95 m).",
                CreatePiersonMoskowitz("Rough Open Ocean PM", windSpeed: 11.5f, heading: 30f, spread: 8f, steepness: 0.45f, seed: 505));

            CreateOrReplacePreset(
                "Douglas 6 - Very Rough Storm",
                "Douglas Sea Scale 6 (Very Rough): steep developing storm sea (JONSWAP Hm0 = 4.2 m, Tp = 8.0 s, gamma = 4.0) with a crossing Gerstner storm swell.",
                (CreateJonswap("Storm Wind Sea", hm0: 4.2f, tp: 8.0f, gamma: 4.0f, heading: 35f, spread: 6f, steepness: 0.55f, seed: 606), 1f),
                (CreateGerstner("Storm Cross Swell",
                    new GerstnerWaveComponent(0.9f, 28f, 0.75f, -25f, 0.4f)), 0.7f));

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log($"Generated 5 starter Sea State Presets in {DefaultPresetsFolder}.");
        }

        internal static SeaStatePreset BuildInMemoryPreset(string name, string description, params (WaveLayer layer, float weight)[] layers)
        {
            var preset = ScriptableObject.CreateInstance<SeaStatePreset>();
            preset.name = name;
            PopulatePreset(preset, description, layers);
            return preset;
        }

        private static void CreateOrReplacePreset(string presetName, string description, WaveLayer singleLayer)
        {
            CreateOrReplacePreset(presetName, description, (singleLayer, 1f));
        }

        private static void CreateOrReplacePreset(string presetName, string description, params (WaveLayer layer, float weight)[] layers)
        {
            string assetPath = $"{DefaultPresetsFolder}/{presetName}.asset";
            if (AssetDatabase.LoadAssetAtPath<SeaStatePreset>(assetPath) != null)
            {
                AssetDatabase.DeleteAsset(assetPath);
            }

            var preset = ScriptableObject.CreateInstance<SeaStatePreset>();
            preset.name = presetName;
            AssetDatabase.CreateAsset(preset, assetPath);

            foreach (var (layer, _) in layers)
            {
                AssetDatabase.AddObjectToAsset(layer, preset);
            }

            PopulatePreset(preset, description, layers);
            EditorUtility.SetDirty(preset);
        }

        private static void PopulatePreset(SeaStatePreset preset, string description, (WaveLayer layer, float weight)[] layers)
        {
            using var so = new SerializedObject(preset);
            so.FindProperty("description").stringValue = description;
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

        internal static PiersonMoskowitzWaveLayer CreatePiersonMoskowitz(
            string name, float windSpeed, float heading, float spread, float steepness, int seed)
        {
            var layer = ScriptableObject.CreateInstance<PiersonMoskowitzWaveLayer>();
            layer.name = name;
            using var so = new SerializedObject(layer);
            so.FindProperty("parameterMode").enumValueIndex = (int)PiersonMoskowitzWaveLayer.ParameterMode.WindSpeed;
            so.FindProperty("windSpeed").floatValue = windSpeed;
            so.FindProperty("travelHeading").floatValue = heading;
            so.FindProperty("directionalSpread").floatValue = spread;
            so.FindProperty("steepness").floatValue = steepness;
            so.FindProperty("componentCount").intValue = 32;
            so.FindProperty("seed").intValue = seed;
            so.ApplyModifiedPropertiesWithoutUndo();
            return layer;
        }

        internal static JonswapWaveLayer CreateJonswap(
            string name, float hm0, float tp, float gamma, float heading, float spread, float steepness, int seed)
        {
            var layer = ScriptableObject.CreateInstance<JonswapWaveLayer>();
            layer.name = name;
            using var so = new SerializedObject(layer);
            so.FindProperty("significantWaveHeight").floatValue = hm0;
            so.FindProperty("peakPeriod").floatValue = tp;
            so.FindProperty("peakEnhancement").floatValue = gamma;
            so.FindProperty("travelHeading").floatValue = heading;
            so.FindProperty("directionalSpread").floatValue = spread;
            so.FindProperty("steepness").floatValue = steepness;
            so.FindProperty("componentCount").intValue = 32;
            so.FindProperty("seed").intValue = seed;
            so.ApplyModifiedPropertiesWithoutUndo();
            return layer;
        }

        internal static GerstnerWaveLayer CreateGerstner(string name, params GerstnerWaveComponent[] components)
        {
            var layer = ScriptableObject.CreateInstance<GerstnerWaveLayer>();
            layer.name = name;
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
            return layer;
        }

        private static void EnsureFolder(string folderPath)
        {
            if (AssetDatabase.IsValidFolder(folderPath))
            {
                return;
            }

            string[] parts = folderPath.Split('/');
            string current = parts[0];
            for (int i = 1; i < parts.Length; i++)
            {
                string next = $"{current}/{parts[i]}";
                if (!AssetDatabase.IsValidFolder(next))
                {
                    AssetDatabase.CreateFolder(current, parts[i]);
                }
                current = next;
            }
        }
    }
}
