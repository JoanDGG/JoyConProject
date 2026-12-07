using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Base for anything a theme can restyle. Applies the active theme when it wakes up in Play mode
/// (or earlier, when a <see cref="ThemeScope"/> above it applies its whole subtree), and again
/// if the theme is switched while playing. Theme Studio can also apply it in edit mode.
/// </summary>
public abstract class ThemeTarget : MonoBehaviour
{
    private bool appliedThisSession;

    /// <summary>Restyles this object. Keys the theme doesn't define must leave things as they are.</summary>
    public abstract void Apply(GameTheme theme);

    /// <summary>The keys this component reads, for Theme Studio's scene scan.</summary>
    public abstract IEnumerable<(ThemeKind kind, string key)> UsedKeys();

    /// <summary>False for targets that only make sense in Play mode (e.g. spawning models).</summary>
    public virtual bool PreviewInEditMode => true;

    internal void ApplyOnce(GameTheme theme)
    {
        if (appliedThisSession || theme == null) return;
        appliedThisSession = true;
        Apply(theme);
    }

    protected virtual void Awake()
    {
        if (Application.isPlaying) ApplyOnce(GameTheme.Active);
    }

    protected virtual void OnEnable()
    {
        if (Application.isPlaying) GameTheme.ActiveChanged += HandleThemeChanged;
    }

    protected virtual void OnDisable()
    {
        if (Application.isPlaying) GameTheme.ActiveChanged -= HandleThemeChanged;
    }

    private void HandleThemeChanged()
    {
        GameTheme theme = GameTheme.Active;
        if (theme != null) Apply(theme);
    }
}
