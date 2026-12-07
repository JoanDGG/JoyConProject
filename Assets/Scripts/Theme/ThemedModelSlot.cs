using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// A place where a theme can swap in its own 3D model, e.g. the player's hands, the racket or a
/// mascot. If the theme has a prefab for the key, it is spawned here (local position, rotation
/// and scale of the prefab kept) and the Default Visuals are hidden; otherwise nothing changes.
/// Applies in Play mode only, so scenes and prefabs never get the spawned copies saved into them.
/// </summary>
[DisallowMultipleComponent]
public sealed class ThemedModelSlot : ThemeTarget
{
    [ThemeKey(ThemeKind.Model)] public string modelKey = "";
    [Tooltip("The original models to hide when the theme brings its own.")]
    public GameObject[] defaultVisuals = new GameObject[0];

    private GameObject spawned;

    public override bool PreviewInEditMode => false;

    public override void Apply(GameTheme theme)
    {
        if (!Application.isPlaying || theme == null) return;
        if (spawned != null) Destroy(spawned);
        spawned = null;

        bool replace = theme.TryGetModel(modelKey, out GameObject prefab);
        if (replace)
        {
            spawned = Instantiate(prefab, transform, false);
            spawned.name = $"{prefab.name} (theme)";
        }
        foreach (GameObject visual in defaultVisuals)
            if (visual != null) visual.SetActive(!replace);
    }

    public override IEnumerable<(ThemeKind kind, string key)> UsedKeys()
    {
        if (!string.IsNullOrEmpty(modelKey)) yield return (ThemeKind.Model, modelKey);
    }
}
