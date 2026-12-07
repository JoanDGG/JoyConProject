using System.Collections.Generic;
using TMPro;
using UnityEngine;

/// <summary>Gives a TextMeshPro text the theme's font (and optionally colour) for its role.</summary>
[RequireComponent(typeof(TMP_Text))]
[DisallowMultipleComponent]
public sealed class ThemedText : ThemeTarget
{
    [Tooltip("Font role, e.g. Title, Body or Numbers.")]
    [ThemeKey(ThemeKind.Font)] public string fontKey = "Body";
    [Tooltip("Optional colour key. Empty keeps the text's own colour.")]
    [ThemeKey(ThemeKind.Color)] public string colorKey = "";

    public override void Apply(GameTheme theme)
    {
        TMP_Text text = GetComponent<TMP_Text>();
        if (text == null || theme == null) return;
        if (theme.TryGetFont(fontKey, out TMP_FontAsset font) && text.font != font)
            text.font = font;
        if (theme.TryGetColor(colorKey, out Color color))
            text.color = color;
    }

    public override IEnumerable<(ThemeKind kind, string key)> UsedKeys()
    {
        yield return (ThemeKind.Font, fontKey);
        if (!string.IsNullOrEmpty(colorKey)) yield return (ThemeKind.Color, colorKey);
    }
}
