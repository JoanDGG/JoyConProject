using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Gives the main menu (title and minigame menu) the theme's colours: the background and the
/// highlights (underline, selected frames...). Keys the theme doesn't define keep the scene's colours,
/// so the default look only changes with a theme made for it (e.g. a client's brand).
/// </summary>
[RequireComponent(typeof(MainMenu))]
[DisallowMultipleComponent]
public sealed class ThemedMainMenu : ThemeTarget
{
    [ThemeKey(ThemeKind.Color)] public string backgroundKey = "Menu/Background";
    [ThemeKey(ThemeKind.Color)] public string highlightKey = "Menu/Highlight";
    [Tooltip("Graphics that take the highlight colour (their own transparency is kept).")]
    public Graphic[] highlights = new Graphic[0];

    // Edit-mode previews would save the theme's colours into the scene.
    public override bool PreviewInEditMode => false;

    public override void Apply(GameTheme theme)
    {
        if (theme == null) return;
        if (theme.TryGetColor(backgroundKey, out Color background))
            GetComponent<MainMenu>().BackgroundColor = background;
        if (!theme.TryGetColor(highlightKey, out Color highlight)) return;
        foreach (Graphic graphic in highlights)
        {
            if (graphic == null) continue;
            Color color = highlight;
            color.a = graphic.color.a;
            graphic.color = color;
        }
    }

    public override IEnumerable<(ThemeKind kind, string key)> UsedKeys()
    {
        yield return (ThemeKind.Color, backgroundKey);
        yield return (ThemeKind.Color, highlightKey);
    }
}
