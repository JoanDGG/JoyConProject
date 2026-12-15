using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// A place for the theme's logo (e.g. a sponsor's) in the UI: the title screen, the menu or a HUD
/// corner. With the logo, it shows it on an optional <see cref="plate"/> (e.g. a white card, so a
/// dark logo reads on a dark background) and hides the <see cref="fallback"/> (e.g. the game's name
/// as text). Without it, it hides itself and shows the fallback.
/// Put it on a container; an <see cref="AspectRatioFitter"/> on it takes the logo's proportions
/// (plus the plate's padding).
/// </summary>
[DisallowMultipleComponent]
public sealed class ThemedLogo : ThemeTarget
{
    [ThemeKey(ThemeKind.Sprite)] public string spriteKey = "UI/Logo";
    [Tooltip("The Image that shows the logo.")]
    public Image logo;
    [Tooltip("Optional: shown behind the logo only when there is one.")]
    public Graphic plate;
    [Tooltip("Optional colour key for the plate, e.g. Logo/Plate.")]
    [ThemeKey(ThemeKind.Color)] public string plateColorKey = "Logo/Plate";
    [Tooltip("Space around the logo inside the plate, as a fraction of the logo's height.")]
    [Min(0f)] public float platePadding = 0.25f;
    [Tooltip("Shown instead of the logo when the theme has none (e.g. the game's name as text).")]
    public GameObject[] fallback = new GameObject[0];

    /// <summary>The theme gave a logo and it is on screen (e.g. so HUD text can keep clear of it).</summary>
    public bool IsShowing => logo != null && logo.enabled && logo.sprite != null && isActiveAndEnabled;

    public override void Apply(GameTheme theme)
    {
        bool has = theme != null && theme.TryGetSprite(spriteKey, out Sprite sprite) && sprite != null;
        if (has && logo != null)
        {
            theme.TryGetSprite(spriteKey, out Sprite found);
            logo.sprite = found;
            logo.preserveAspect = true;
            if (TryGetComponent(out AspectRatioFitter fitter) && found.rect.height > 0f)
            {
                float pad = plate != null ? platePadding * 2f : 0f;
                fitter.aspectRatio = (found.rect.width / found.rect.height + pad) / (1f + pad);
            }
            if (logo.rectTransform.parent == transform && plate != null)
            {
                // The logo sits inside the plate's padding.
                float inset = platePadding / (1f + 2f * platePadding);
                logo.rectTransform.anchorMin = new Vector2(0f, inset);
                logo.rectTransform.anchorMax = new Vector2(1f, 1f - inset);
                logo.rectTransform.offsetMin = logo.rectTransform.offsetMax = Vector2.zero;
            }
        }
        if (logo != null) logo.enabled = has;
        if (plate != null)
        {
            plate.enabled = has;
            if (has && theme.TryGetColor(plateColorKey, out Color color)) plate.color = color;
        }
        foreach (GameObject item in fallback)
            if (item != null) item.SetActive(!has);
    }

    public override IEnumerable<(ThemeKind kind, string key)> UsedKeys()
    {
        if (!string.IsNullOrEmpty(spriteKey)) yield return (ThemeKind.Sprite, spriteKey);
        if (plate != null && !string.IsNullOrEmpty(plateColorKey)) yield return (ThemeKind.Color, plateColorKey);
    }
}
