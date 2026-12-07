using UnityEngine;

/// <summary>
/// Project-wide theme choice. Lives at Resources/ThemeSettings; Tools > Theme Studio edits it.
/// </summary>
public sealed class ThemeSettings : ScriptableObject
{
    public const string ResourcePath = "ThemeSettings";

    [Tooltip("The theme the game starts with.")]
    public GameTheme activeTheme;

    public static ThemeSettings Load() => Resources.Load<ThemeSettings>(ResourcePath);
}
