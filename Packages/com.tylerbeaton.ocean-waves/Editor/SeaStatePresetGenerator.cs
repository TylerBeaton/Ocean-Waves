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

            CreateOrReplacePreset(
                "Coastal - Shallow TMA",
                "Finite-depth coastal sea using the TMA spectrum (Hm0_ref = 1.6 m, Tp = 5.5 s, depth = 4.5 m) with shallow-water dispersion and depth-limited energy.",
                CreateTma("Coastal TMA", hm0: 1.6f, tp: 5.5f, gamma: 3.3f, waterDepth: 4.5f, heading: 15f, spread: 14f, steepness: 0.4f, seed: 707));

            CreateOrReplacePreset(
                "Coastal - Plunging Beach Surf",
                "Bathymetry-driven plunging surf (BreakingWaveLayer, TriggerMode = Bathymetry) paired with light shallow TMA chop. Assign SlopedBeachBathymetry (default settings) on OceanSurface to watch waves shoal and arch over the shallow shore.",
                (CreateBreaking("Beach Plunging Surf",
                    amplitude: 1.0f, wavelength: 22f, heading: 0f, steepness: 0.7f,
                    triggerMode: BreakingWaveLayer.BreakingTriggerMode.Bathymetry,
                    breakingProgress: 0.85f, curlThrow: 2.2f, lipDrop: 0.45f), 1f),
                (CreateTma("Surf Zone Chop", hm0: 0.8f, tp: 4.0f, gamma: 3.3f, waterDepth: 3.5f, heading: 10f, spread: 10f, steepness: 0.25f, seed: 708), 0.25f));

            CreateOrReplacePreset(
                "Storm - Deep-Water Breaking Groups",
                "Open-ocean storm wave groups (BreakingWaveLayer, TriggerMode = SteepnessGroup) traveling at group velocity c/2 and breaking when crests exceed steepness threshold, layered with JONSWAP storm chop.",
                (CreateBreaking("Storm Group Breakers",
                    amplitude: 1.1f, wavelength: 20f, heading: 10f, steepness: 0.7f,
                    triggerMode: BreakingWaveLayer.BreakingTriggerMode.SteepnessGroup,
                    breakingProgress: 0.85f, curlThrow: 2.0f, lipDrop: 0.4f), 1f),
                (CreateJonswap("Storm Background Chop", hm0: 1.0f, tp: 4.2f, gamma: 3.3f, heading: 25f, spread: 8f, steepness: 0.35f, seed: 808), 0.35f));

            CreateOrReplacePreset(
                "Extreme - Draupner Rogue Wave",
                "NewWave focused 3D rogue wave (crestHeight = 3.5 m focusing at (0,0) at t = 6 s, looping every 24 s) rising out of a developing JONSWAP background sea.",
                (CreateRogue("Draupner Rogue Packet", crestHeight: 3.5f, focusXZ: Vector2.zero, focusTime: 6.0f, repeatPeriod: 24.0f,
                    peakPeriod: 5.5f, heading: 0f, spread: 12f, steepness: 0.45f, seed: 909), 1f),
                (CreateJonswap("Rogue Background Sea", hm0: 1.1f, tp: 5.0f, gamma: 3.3f, heading: 15f, spread: 10f, steepness: 0.3f, seed: 910), 0.8f));

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log($"Generated 9 starter Sea State Presets in {DefaultPresetsFolder}.");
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

        internal static TmaWaveLayer CreateTma(
            string name, float hm0, float tp, float gamma, float waterDepth, float heading, float spread, float steepness, int seed)
        {
            var layer = ScriptableObject.CreateInstance<TmaWaveLayer>();
            layer.name = name;
            using var so = new SerializedObject(layer);
            so.FindProperty("significantWaveHeight").floatValue = hm0;
            so.FindProperty("peakPeriod").floatValue = tp;
            so.FindProperty("peakEnhancement").floatValue = gamma;
            so.FindProperty("waterDepth").floatValue = waterDepth;
            so.FindProperty("travelHeading").floatValue = heading;
            so.FindProperty("directionalSpread").floatValue = spread;
            so.FindProperty("steepness").floatValue = steepness;
            so.FindProperty("componentCount").intValue = 32;
            so.FindProperty("seed").intValue = seed;
            so.ApplyModifiedPropertiesWithoutUndo();
            return layer;
        }

        internal static BreakingWaveLayer CreateBreaking(
            string name,
            float amplitude,
            float wavelength,
            float heading,
            float steepness,
            BreakingWaveLayer.BreakingTriggerMode triggerMode,
            float breakingProgress,
            float curlThrow,
            float lipDrop)
        {
            var layer = ScriptableObject.CreateInstance<BreakingWaveLayer>();
            layer.name = name;
            using var so = new SerializedObject(layer);
            so.FindProperty("amplitude").floatValue = amplitude;
            so.FindProperty("wavelength").floatValue = wavelength;
            so.FindProperty("travelHeading").floatValue = heading;
            so.FindProperty("steepness").floatValue = steepness;
            so.FindProperty("triggerMode").enumValueIndex = (int)triggerMode;
            so.FindProperty("breakingProgress").floatValue = breakingProgress;
            so.FindProperty("curlThrow").floatValue = curlThrow;
            so.FindProperty("lipDrop").floatValue = lipDrop;
            so.ApplyModifiedPropertiesWithoutUndo();
            return layer;
        }

        internal static RogueWaveLayer CreateRogue(
            string name,
            float crestHeight,
            Vector2 focusXZ,
            float focusTime,
            float repeatPeriod,
            float peakPeriod,
            float heading,
            float spread,
            float steepness,
            int seed)
        {
            var layer = ScriptableObject.CreateInstance<RogueWaveLayer>();
            layer.name = name;
            using var so = new SerializedObject(layer);
            so.FindProperty("crestHeight").floatValue = crestHeight;
            so.FindProperty("focusPositionXZ").vector2Value = focusXZ;
            so.FindProperty("focusTime").floatValue = focusTime;
            so.FindProperty("repeatPeriod").floatValue = repeatPeriod;
            so.FindProperty("peakPeriod").floatValue = peakPeriod;
            so.FindProperty("travelHeading").floatValue = heading;
            so.FindProperty("directionalSpread").floatValue = spread;
            so.FindProperty("steepness").floatValue = steepness;
            so.FindProperty("componentCount").intValue = 24;
            so.FindProperty("seed").intValue = seed;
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
