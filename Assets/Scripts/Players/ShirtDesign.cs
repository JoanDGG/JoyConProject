using System;
using UnityEngine;

/// <summary>
/// A shirt for the characters: base color, a pattern (stripes, squares, diagonals or a tileable
/// texture), a number and logos on the chest and back. Make one with Create > JoyCon Party > Shirt
/// Design and list it in Resources/PlayerCharacters (or a <see cref="CharacterStandIn"/>).
/// Changing it in Play mode updates the shirts that wear it.
/// </summary>
[CreateAssetMenu(menuName = "JoyCon Party/Shirt Design", fileName = "Shirt Design")]
public class ShirtDesign : ScriptableObject
{
    public enum Pattern { Solid, HorizontalStripes, VerticalStripes, Squares, Diagonal, Texture }
    /// <summary>Which color the player's own color replaces, so each player stands out.</summary>
    public enum PlayerColorUse { None, Base, Pattern, Number }
    public enum NumberSource { Fixed, PlayerNumber }
    public enum ChestPosition { Center, Left, Right }

    [Header("Colors")]
    public Color baseColor = Color.white;
    public Color patternColor = new Color(0.14f, 0.59f, 0.84f);
    [Tooltip("Replace one of the colors with the player's color (player 1 red, player 2 blue...).")]
    public PlayerColorUse playerColor = PlayerColorUse.None;

    [Header("Pattern")]
    public Pattern pattern = Pattern.Solid;
    [Tooltip("Stripes or squares per meter (the shirt is about half a meter tall). For a texture: times it " +
             "repeats every 4 meters.")]
    [Range(1f, 40f)] public float patternScale = 8f;
    [Tooltip("Width of each stripe, as a share of the space between stripes.")]
    [Range(0.05f, 0.95f)] public float stripeWidth = 0.5f;
    [Tooltip("For the Texture pattern: a tileable image (Wrap Mode: Repeat).")]
    public Texture2D patternTexture;
    [Tooltip("On: the texture is a mask (light = pattern color, dark = base color). Off: its own colors over the base.")]
    public bool tintPatternTexture = true;

    [Header("Number")]
    public bool showNumber = true;
    [Tooltip("Fixed = the number below; Player Number = 1 for player 1, 2 for player 2...")]
    public NumberSource numberSource = NumberSource.Fixed;
    [Range(0, 99)] public int number = 10;
    public Color numberColor = Color.white;
    [Tooltip("Also a small number on the chest (on the side opposite the chest logo).")]
    public bool numberOnChest;
    [Tooltip("Height of the back number, as a share of the torso.")]
    [Range(0.1f, 0.6f)] public float numberSize = 0.36f;

    [Header("Logos")]
    [Tooltip("Logo on the chest (an image with transparency works best).")]
    public Texture2D chestLogo;
    [Tooltip("Empty chest logo = this theme sprite (e.g. UI/Logo, the client's logo). Empty = none.")]
    public string chestLogoThemeKey = "";
    public ChestPosition chestLogoPosition = ChestPosition.Left;
    [Tooltip("Height of the chest logo, as a share of the torso.")]
    [Range(0.05f, 0.5f)] public float chestLogoSize = 0.2f;
    [Tooltip("Logo across the upper back, above the number (e.g. a sponsor).")]
    public Texture2D backLogo;
    [Tooltip("Empty back logo = this theme sprite (e.g. UI/LogoWide). Empty = none.")]
    public string backLogoThemeKey = "";
    [Tooltip("Height of the back logo, as a share of the torso.")]
    [Range(0.05f, 0.3f)] public float backLogoSize = 0.12f;

    [Header("Look")]
    [Tooltip("Keep some of the model's own light and dark details (seams, trims) over the design.")]
    [Range(0f, 1f)] public float keepOriginalShading;
    [Range(0f, 1f)] public float smoothness = 0.15f;

    /// <summary>A design was changed (in the Inspector while playing): shirts wearing it update.</summary>
    public static event Action<ShirtDesign> Changed;

    /// <summary>The number player <paramref name="playerIndex"/> wears with this design.</summary>
    public int NumberFor(int playerIndex) =>
        numberSource == NumberSource.PlayerNumber ? Mathf.Clamp(playerIndex + 1, 0, 99) : number;

    /// <summary>Call after changing a design from code, so the shirts wearing it update.</summary>
    public void NotifyChanged() => Changed?.Invoke(this);

    private void OnValidate()
    {
        if (Application.isPlaying) Changed?.Invoke(this);
    }
}
