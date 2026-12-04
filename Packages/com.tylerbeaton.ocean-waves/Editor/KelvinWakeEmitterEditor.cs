using System.Linq;
using UnityEditor;
using UnityEngine;

namespace OceanWaves
{
    [CustomEditor(typeof(KelvinWakeEmitter))]
    internal sealed class KelvinWakeEmitterEditor : UnityEditor.Editor
    {
        private const string DefaultWakePresetsFolder = "Assets/OceanWaves/Presets/Wakes";

        public override void OnInspectorGUI()
        {
            DrawDefaultInspector();
            EditorGUILayout.Space();
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Apply Wake Preset…"))
                {
                    ShowPresetMenu();
                }

                if (GUILayout.Button("Save Preset…", GUILayout.Width(96f)))
                {
                    SaveCurrentAsPreset();
                }
            }
        }

        private void ShowPresetMenu()
        {
            var menu = new GenericMenu();
            string[] guids = AssetDatabase.FindAssets("t:KelvinWakePreset");
            var presets = guids
                .Select(guid => AssetDatabase.LoadAssetAtPath<KelvinWakePreset>(AssetDatabase.GUIDToAssetPath(guid)))
                .Where(preset => preset != null)
                .OrderBy(preset => preset.name)
                .ToArray();

            if (presets.Length == 0)
            {
                menu.AddDisabledItem(new GUIContent("No Kelvin Wake Presets Found"));
            }
            else
            {
                foreach (var preset in presets)
                {
                    var captured = preset;
                    menu.AddItem(new GUIContent(captured.name), false, () => ApplyPreset(captured));
                }
            }

            menu.AddSeparator("");
            menu.AddItem(new GUIContent("Generate Starter Kelvin Wake Presets"), false, GenerateStarterWakePresets);
            menu.ShowAsContext();
        }

        private void ApplyPreset(KelvinWakePreset preset)
        {
            var emitter = (KelvinWakeEmitter)target;
            Undo.RecordObject(emitter, $"Apply Kelvin Wake Preset ({preset.name})");
            emitter.ApplyPreset(preset);
            EditorUtility.SetDirty(emitter);
            serializedObject.Update();
            WaveLayerAssetEditor.RefreshPreview();
        }

        private void SaveCurrentAsPreset()
        {
            string defaultFolder = AssetDatabase.IsValidFolder(DefaultWakePresetsFolder)
                ? DefaultWakePresetsFolder
                : (AssetDatabase.IsValidFolder("Assets/OceanWaves/Presets") ? "Assets/OceanWaves/Presets" : "Assets");
            string path = EditorUtility.SaveFilePanelInProject(
                "Save Kelvin Wake Preset", "Custom Wake Preset", "asset",
                "Choose where to save the Kelvin Wake Preset.", defaultFolder);
            if (string.IsNullOrEmpty(path))
            {
                return;
            }

            var preset = CreateInstance<KelvinWakePreset>();
            using (var presetSo = new SerializedObject(preset))
            {
                presetSo.FindProperty("amplitude").floatValue = serializedObject.FindProperty("amplitude").floatValue;
                presetSo.FindProperty("hullBeam").floatValue = serializedObject.FindProperty("hullBeam").floatValue;
                presetSo.FindProperty("wakeLength").floatValue = serializedObject.FindProperty("wakeLength").floatValue;
                presetSo.FindProperty("cuspScale").floatValue = serializedObject.FindProperty("cuspScale").floatValue;
                presetSo.FindProperty("suggestedSpeed").floatValue = serializedObject.FindProperty("demoSpeed").floatValue;
                presetSo.ApplyModifiedPropertiesWithoutUndo();
            }

            AssetDatabase.CreateAsset(preset, AssetDatabase.GenerateUniqueAssetPath(path));
            AssetDatabase.SaveAssets();
            EditorGUIUtility.PingObject(preset);
        }

        [MenuItem("Tools/Ocean Waves/Generate Starter Kelvin Wake Presets")]
        public static void GenerateStarterWakePresets()
        {
            EnsureFolder(DefaultWakePresetsFolder);

            CreateOrReplaceWakePreset(
                "Wake - Rowboat (Kayak)",
                "Subtle, tight V-ripples from a lightweight rowboat or kayak (~6 knots).",
                amplitude: 0.18f, hullBeam: 1.2f, wakeLength: 22f, cuspScale: 1.0f, suggestedSpeed: 3.0f);

            CreateOrReplaceWakePreset(
                "Wake - Small Motorboat (RIB)",
                "Natural recreational motorboat / RIB wake (~9 knots, ~15 m wavelength, ~0.4 m crest).",
                amplitude: 0.40f, hullBeam: 2.2f, wakeLength: 36f, cuspScale: 1.2f, suggestedSpeed: 4.8f);

            CreateOrReplaceWakePreset(
                "Wake - Cabin Cruiser (Yacht)",
                "Deeper displacement stern rollers (~11 knots, ~21 m wavelength) with pronounced V-arms.",
                amplitude: 0.65f, hullBeam: 3.4f, wakeLength: 46f, cuspScale: 1.3f, suggestedSpeed: 5.8f);

            CreateOrReplaceWakePreset(
                "Wake - Fast Patrol (Planing)",
                "Long, sharp high-speed wake (~15 knots) dominated by energetic 19.47-degree divergent cusp arms.",
                amplitude: 0.55f, hullBeam: 2.8f, wakeLength: 58f, cuspScale: 1.6f, suggestedSpeed: 7.8f);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log($"Generated 4 starter Kelvin Wake Presets in {DefaultWakePresetsFolder}.");
        }

        private static void CreateOrReplaceWakePreset(
            string name, string description, float amplitude, float hullBeam, float wakeLength, float cuspScale, float suggestedSpeed)
        {
            string assetPath = $"{DefaultWakePresetsFolder}/{name}.asset";
            if (AssetDatabase.LoadAssetAtPath<KelvinWakePreset>(assetPath) != null)
            {
                AssetDatabase.DeleteAsset(assetPath);
            }

            var preset = CreateInstance<KelvinWakePreset>();
            preset.name = name;
            using (var so = new SerializedObject(preset))
            {
                so.FindProperty("description").stringValue = description;
                so.FindProperty("amplitude").floatValue = amplitude;
                so.FindProperty("hullBeam").floatValue = hullBeam;
                so.FindProperty("wakeLength").floatValue = wakeLength;
                so.FindProperty("cuspScale").floatValue = cuspScale;
                so.FindProperty("suggestedSpeed").floatValue = suggestedSpeed;
                so.ApplyModifiedPropertiesWithoutUndo();
            }

            AssetDatabase.CreateAsset(preset, assetPath);
            EditorUtility.SetDirty(preset);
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
