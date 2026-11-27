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
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Wave Layers", EditorStyles.boldLabel);

            for (int index = 0; index < entries.arraySize; index++)
            {
                DrawEntry(index);
            }

            ApplyChanges();
            if (GUILayout.Button("Add Layer…"))
            {
                ShowAddMenu();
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
