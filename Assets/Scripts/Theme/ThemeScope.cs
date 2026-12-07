using UnityEngine;

/// <summary>
/// Put on the root of a minigame prefab: before anything else wakes up, applies the active theme
/// to every <see cref="ThemeTarget"/> below it, including inactive panels. This way gameplay and
/// polish scripts read the themed fonts, colours and sounds from their very first frame.
/// </summary>
[DefaultExecutionOrder(-1000)]
[DisallowMultipleComponent]
public sealed class ThemeScope : MonoBehaviour
{
    private void Awake()
    {
        GameTheme theme = GameTheme.Active;
        if (theme == null) return;
        foreach (ThemeTarget target in GetComponentsInChildren<ThemeTarget>(true))
        {
            try { target.ApplyOnce(theme); }
            catch (System.Exception exception) { Debug.LogException(exception, target); }
        }
    }
}
