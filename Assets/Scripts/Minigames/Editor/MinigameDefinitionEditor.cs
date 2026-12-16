using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

/// <summary>Picks the minigame's scene with a scene field, and warns when it is missing from Build Settings.</summary>
[CustomEditor(typeof(MinigameDefinition))]
internal sealed class MinigameDefinitionEditor : Editor
{
    public override void OnInspectorGUI()
    {
        serializedObject.Update();
        SerializedProperty scenePath = serializedObject.FindProperty("scenePath");

        var current = AssetDatabase.LoadAssetAtPath<SceneAsset>(scenePath.stringValue);
        EditorGUI.BeginChangeCheck();
        var picked = (SceneAsset)EditorGUILayout.ObjectField(
            new GUIContent("Scene", "Scene loaded when the minigame is picked in the main menu."), current, typeof(SceneAsset), false);
        if (EditorGUI.EndChangeCheck())
            scenePath.stringValue = picked != null ? AssetDatabase.GetAssetPath(picked) : "";

        if (!string.IsNullOrEmpty(scenePath.stringValue) && !InBuildSettings(scenePath.stringValue))
        {
            EditorGUILayout.HelpBox("This scene is not in Build Settings: the main menu can't open it.", MessageType.Warning);
            if (GUILayout.Button("Add to Build Settings"))
            {
                var scenes = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes)
                {
                    new EditorBuildSettingsScene(scenePath.stringValue, true)
                };
                EditorBuildSettings.scenes = scenes.ToArray();
            }
        }

        DrawPropertiesExcluding(serializedObject, "m_Script", "scenePath");
        serializedObject.ApplyModifiedProperties();
    }

    private static bool InBuildSettings(string path)
    {
        foreach (EditorBuildSettingsScene scene in EditorBuildSettings.scenes)
            if (scene.path == path && scene.enabled) return true;
        return false;
    }
}
