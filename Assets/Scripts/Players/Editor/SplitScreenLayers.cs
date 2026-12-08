using UnityEditor;
using UnityEngine;

/// <summary>
/// Makes sure the layers "Camera P1" to "Camera P4" exist (Project Settings > Tags and Layers).
/// <see cref="MinigameCameraRig"/> puts each split-screen view's Cinemachine camera on its own
/// layer, so every view's brain only sees its own camera. Runs when the Editor loads scripts and
/// from Tools > Minigames > Add Split-Screen Camera Layers.
/// </summary>
[InitializeOnLoad]
internal static class SplitScreenLayers
{
    static SplitScreenLayers() => EditorApplication.delayCall += () => Ensure(logWhenPresent: false);

    [MenuItem("Tools/Minigames/Add Split-Screen Camera Layers")]
    private static void EnsureFromMenu() => Ensure(logWhenPresent: true);

    private static void Ensure(bool logWhenPresent)
    {
        Object[] assets = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset");
        if (assets == null || assets.Length == 0) return;
        var tagManager = new SerializedObject(assets[0]);
        SerializedProperty layers = tagManager.FindProperty("layers");
        if (layers == null) return;

        int added = 0;
        for (int view = 1; view <= MinigameCameraRig.MaxViews; view++)
        {
            string layerName = MinigameCameraRig.ViewLayerPrefix + view;
            if (LayerMask.NameToLayer(layerName) >= 0) continue;
            int slot = FreeSlot(layers);
            if (slot < 0)
            {
                Debug.LogWarning($"No free layer for '{layerName}': split screen will fall back to a shared screen.");
                break;
            }
            layers.GetArrayElementAtIndex(slot).stringValue = layerName;
            added++;
        }

        if (added > 0)
        {
            tagManager.ApplyModifiedPropertiesWithoutUndo();
            Debug.Log($"Added {added} split-screen camera layer(s) ('{MinigameCameraRig.ViewLayerPrefix}1'...).");
        }
        else if (logWhenPresent)
            Debug.Log("The split-screen camera layers are already set up.");
    }

    private static int FreeSlot(SerializedProperty layers)
    {
        // Layers 0-7 are Unity's own; user layers start at 8.
        for (int i = 8; i < layers.arraySize; i++)
            if (string.IsNullOrEmpty(layers.GetArrayElementAtIndex(i).stringValue)) return i;
        return -1;
    }
}
