using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>Gives a UI Image (or any UI Graphic) the theme's sprite and/or colour.</summary>
[RequireComponent(typeof(Graphic))]
[DisallowMultipleComponent]
public sealed class ThemedGraphic : ThemeTarget
{
    [Tooltip("Optional sprite key (Images only), e.g. UI/Panel or UI/Logo.")]
    [ThemeKey(ThemeKind.Sprite)] public string spriteKey = "";
    [Tooltip("Optional colour key, e.g. Panel or Accent.")]
    [ThemeKey(ThemeKind.Color)] public string colorKey = "";
    [Tooltip("Keep this graphic's own transparency when applying the colour.")]
    public bool keepAlpha = true;

    public override void Apply(GameTheme theme)
    {
        Graphic graphic = GetComponent<Graphic>();
        if (graphic == null || theme == null) return;
        if (graphic is Image image && theme.TryGetSprite(spriteKey, out Sprite sprite))
            image.sprite = sprite;
        if (theme.TryGetColor(colorKey, out Color color))
        {
            if (keepAlpha) color.a = graphic.color.a;
            graphic.color = color;
        }
    }

    public override IEnumerable<(ThemeKind kind, string key)> UsedKeys()
    {
        if (!string.IsNullOrEmpty(spriteKey)) yield return (ThemeKind.Sprite, spriteKey);
        if (!string.IsNullOrEmpty(colorKey)) yield return (ThemeKind.Color, colorKey);
    }
}
