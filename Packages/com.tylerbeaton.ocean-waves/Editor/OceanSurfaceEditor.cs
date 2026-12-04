using System;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;

namespace OceanWaves
{
    [CustomEditor(typeof(OceanSurface))]
    internal sealed class OceanSurfaceEditor : UnityEditor.Editor
    {
        private SerializedProperty entries;

        private void OnEnable()
        {
            entries = serializedObject.FindProperty("waveLayers.entries");
            Undo.undoRedoPerformed += WaveLayerAssetEditor.RefreshPreview;
        }

        private void OnDisable() => Undo.undoRedoPerformed -= WaveLayerAssetEditor.RefreshPreview;

        public override void OnInspectorGUI()
        {
            serializedObject.Update();
            EditorGUILayout.PropertyField(serializedObject.FindProperty("baseHeightOffset"));
            EditorGUILayout.PropertyField(serializedObject.FindProperty("defaultWaterDepth"));
            EditorGUILayout.PropertyField(serializedObject.FindProperty("bathymetry"));
            EditorGUILayout.PropertyField(serializedObject.FindProperty("showBathymetryGizmo"));
            EditorGUILayout.PropertyField(serializedObject.FindProperty("debugView"));
            SerializedProperty enableFoamTrailProp = serializedObject.FindProperty("enableFoamTrail");
            EditorGUILayout.PropertyField(enableFoamTrailProp);
            if (enableFoamTrailProp.boolValue)
            {
                using (new EditorGUI.IndentLevelScope())
                {
                    EditorGUILayout.PropertyField(serializedObject.FindProperty("foamTrailDecayTime"));
                    EditorGUILayout.PropertyField(serializedObject.FindProperty("foamTrailDiffusion"));
                }
            }
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Wave Layers", EditorStyles.boldLabel);

            for (int index = 0; index < entries.arraySize; index++)
            {
                DrawEntry(index);
            }

            ApplyChanges();
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Add Layer…"))
                {
                    ShowAddMenu();
                }

                if (GUILayout.Button("Apply Preset…"))
                {
                    ShowPresetMenu();
                }

                if (GUILayout.Button("Save Preset…", GUILayout.Width(96f)))
                {
                    SaveCurrentAsPreset();
                }
            }
        }

        private void DrawEntry(int index)
        {
            var entry = entries.GetArrayElementAtIndex(index);
            var layer = entry.FindPropertyRelative("layer");
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    var arrow = EditorGUILayout.GetControlRect(false, EditorGUIUtility.singleLineHeight, GUILayout.Width(14f));
                    entry.isExpanded = EditorGUI.Foldout(arrow, entry.isExpanded, GUIContent.none);
                    EditorGUILayout.PropertyField(entry.FindPropertyRelative("enabled"),
                        new GUIContent("", "Enable this layer"), GUILayout.Width(18f));
                    EditorGUILayout.PropertyField(layer, GUIContent.none);
                    using (new EditorGUI.DisabledScope(index == 0))
                    {
                        if (GUILayout.Button(new GUIContent("↑", "Move layer up"), GUILayout.Width(24f)))
                        {
                            MoveLayer(index, index - 1);
                            GUIUtility.ExitGUI();
                        }
                    }
                    using (new EditorGUI.DisabledScope(index == entries.arraySize - 1))
                    {
                        if (GUILayout.Button(new GUIContent("↓", "Move layer down"), GUILayout.Width(24f)))
                        {
                            MoveLayer(index, index + 1);
                            GUIUtility.ExitGUI();
                        }
                    }
                    if (GUILayout.Button(new GUIContent("×", "Remove layer from this surface"), GUILayout.Width(24f)))
                    {
                        RemoveLayer(index);
                        GUIUtility.ExitGUI();
                    }
                }

                if (entry.isExpanded)
                {
                    EditorGUILayout.PropertyField(entry.FindPropertyRelative("weight"),
                        new GUIContent("Weight", "Scales this layer's surface displacement."));
                    if (layer.objectReferenceValue is WaveLayer settings)
                    {
                        EditorGUILayout.LabelField("Layer Asset Settings", EditorStyles.miniBoldLabel);
                        using var layerObject = new SerializedObject(settings);
                        DrawPropertiesExcluding(layerObject, "m_Script");
                        if (layerObject.ApplyModifiedProperties())
                        {
                            WaveLayerAssetEditor.RefreshPreview();
                        }
                    }
                }
            }
        }

        private void ShowPresetMenu()
        {
            var menu = new GenericMenu();
            string[] guids = AssetDatabase.FindAssets("t:SeaStatePreset");
            var presets = guids
                .Select(guid => AssetDatabase.LoadAssetAtPath<SeaStatePreset>(AssetDatabase.GUIDToAssetPath(guid)))
                .Where(preset => preset != null)
                .OrderBy(preset => preset.name)
                .ToArray();

            if (presets.Length == 0)
            {
                menu.AddDisabledItem(new GUIContent("No Sea State Presets Found"));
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
            menu.AddItem(new GUIContent("Generate Starter Sea State Presets"), false, SeaStatePresetGenerator.GenerateStarterPresets);
            menu.ShowAsContext();
        }

        private void ApplyPreset(SeaStatePreset preset)
        {
            var surface = (OceanSurface)target;
            Undo.RecordObject(surface, $"Apply Sea State Preset ({preset.name})");
            surface.ApplyPreset(preset);
            EditorUtility.SetDirty(surface);
            serializedObject.Update();
            WaveLayerAssetEditor.RefreshPreview();
        }

        private void SaveCurrentAsPreset()
        {
            string defaultFolder = AssetDatabase.IsValidFolder("Assets/OceanWaves/Presets")
                ? "Assets/OceanWaves/Presets"
                : "Assets";
            string path = EditorUtility.SaveFilePanelInProject(
                "Save Sea State Preset", "Custom Sea State", "asset",
                "Choose where to save the Sea State Preset.", defaultFolder);
            if (string.IsNullOrEmpty(path))
            {
                return;
            }

            var preset = CreateInstance<SeaStatePreset>();
            using (var presetSo = new SerializedObject(preset))
            {
                var dstEntries = presetSo.FindProperty("waveLayers.entries");
                dstEntries.arraySize = entries.arraySize;
                for (int i = 0; i < entries.arraySize; i++)
                {
                    var src = entries.GetArrayElementAtIndex(i);
                    var dst = dstEntries.GetArrayElementAtIndex(i);
                    dst.FindPropertyRelative("layer").objectReferenceValue = src.FindPropertyRelative("layer").objectReferenceValue;
                    dst.FindPropertyRelative("enabled").boolValue = src.FindPropertyRelative("enabled").boolValue;
                    dst.FindPropertyRelative("weight").floatValue = src.FindPropertyRelative("weight").floatValue;
                }
                presetSo.ApplyModifiedPropertiesWithoutUndo();
            }

            AssetDatabase.CreateAsset(preset, AssetDatabase.GenerateUniqueAssetPath(path));
            AssetDatabase.SaveAssets();
            EditorGUIUtility.PingObject(preset);
        }

        private void ShowAddMenu()
        {
            var menu = new GenericMenu();
            menu.AddItem(new GUIContent("Assign Existing Asset"), false, () => AddLayer(null));
            menu.AddSeparator("");
            foreach (var layerType in TypeCache.GetTypesDerivedFrom<WaveLayer>()
                .Where(type => !type.IsAbstract && !type.ContainsGenericParameters)
                .OrderBy(type => type.Name))
            {
                var assetMenu = layerType.GetCustomAttribute<CreateAssetMenuAttribute>();
                string name = assetMenu?.menuName.Split('/')[^1] ?? ObjectNames.NicifyVariableName(layerType.Name);
                menu.AddItem(new GUIContent($"New {name}…"), false,
                    () => CreateLayer(layerType, assetMenu?.fileName ?? name));
            }
            menu.ShowAsContext();
        }

        private void CreateLayer(Type type, string fileName)
        {
            string defaultFolder = AssetDatabase.IsValidFolder("Assets/OceanWaves/Layers")
                ? "Assets/OceanWaves/Layers"
                : "Assets";
            string path = EditorUtility.SaveFilePanelInProject(
                "Create Wave Layer", fileName, "asset", "Choose where to save the reusable wave layer.",
                defaultFolder);
            if (string.IsNullOrEmpty(path))
            {
                return;
            }

            var layer = (WaveLayer)CreateInstance(type);
            AssetDatabase.CreateAsset(layer, AssetDatabase.GenerateUniqueAssetPath(path));
            AddLayer(layer);
        }

        private void AddLayer(WaveLayer layer)
        {
            serializedObject.Update();
            int index = entries.arraySize;
            entries.InsertArrayElementAtIndex(index);
            var entry = entries.GetArrayElementAtIndex(index);
            entry.FindPropertyRelative("layer").objectReferenceValue = layer;
            entry.FindPropertyRelative("enabled").boolValue = true;
            entry.FindPropertyRelative("weight").floatValue = 1f;
            entry.isExpanded = true;
            ApplyChanges();
        }

        private void MoveLayer(int from, int to)
        {
            entries.MoveArrayElement(from, to);
            ApplyChanges();
        }

        private void RemoveLayer(int index)
        {
            entries.DeleteArrayElementAtIndex(index);
            ApplyChanges();
        }

        private void ApplyChanges()
        {
            if (serializedObject.ApplyModifiedProperties())
            {
                WaveLayerAssetEditor.RefreshPreview();
            }
        }
    }

    [CustomEditor(typeof(WaveLayer), true)]
    internal sealed class WaveLayerAssetEditor : UnityEditor.Editor
    {
        private void OnEnable() => Undo.undoRedoPerformed += RefreshPreview;

        private void OnDisable() => Undo.undoRedoPerformed -= RefreshPreview;

        public override void OnInspectorGUI()
        {
            if (DrawDefaultInspector())
            {
                RefreshPreview();
            }
        }

        internal static void RefreshPreview()
        {
            EditorApplication.QueuePlayerLoopUpdate();
            SceneView.RepaintAll();
        }
    }
}
