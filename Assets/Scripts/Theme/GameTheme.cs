using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;

/// <summary>What kind of asset a theme key points to.</summary>
public enum ThemeKind { Font, Color, Sprite, Texture, Audio, Model }

/// <summary>Shows a theme-key picker in the Inspector for a string field.</summary>
public sealed class ThemeKeyAttribute : PropertyAttribute
{
    public readonly ThemeKind Kind;
    public ThemeKeyAttribute(ThemeKind kind) => Kind = kind;
}

/// <summary>
/// A look-and-sound package: fonts, colours, images, textures, audio and models, each stored
/// under a key such as "Title", "Accent" or "Music/Match". Themed components in the scenes ask
/// for keys; a key the theme doesn't define leaves the original art untouched, so a theme only
/// needs the things it changes. A theme can inherit missing keys from a Base Theme.
/// Edit themes in Tools > Theme Studio.
/// </summary>
[CreateAssetMenu(fileName = "New Theme", menuName = "Theme/Game Theme")]
public sealed class GameTheme : ScriptableObject
{
    [Serializable] public sealed class FontEntry { public string key; public TMP_FontAsset font; }
    [Serializable] public sealed class ColorEntry { public string key; public Color color = Color.white; }
    [Serializable] public sealed class SpriteEntry { public string key; public Sprite sprite; }
    [Serializable] public sealed class TextureEntry { public string key; public Texture2D texture; }
    [Serializable] public sealed class AudioEntry { public string key; [Tooltip("Several clips = one picked at random each time.")] public AudioClip[] clips; }
    [Serializable] public sealed class ModelEntry { public string key; public GameObject prefab; }

    [TextArea(2, 4)] public string description;
    [Tooltip("Keys missing here are taken from this theme.")]
    public GameTheme baseTheme;

    public List<FontEntry> fonts = new List<FontEntry>();
    public List<ColorEntry> colors = new List<ColorEntry>();
    public List<SpriteEntry> sprites = new List<SpriteEntry>();
    public List<TextureEntry> textures = new List<TextureEntry>();
    public List<AudioEntry> audio = new List<AudioEntry>();
    public List<ModelEntry> models = new List<ModelEntry>();

    // ---- Active theme ---------------------------------------------------------------------

    private static GameTheme active;
    private static bool activeLoaded;

    /// <summary>Raised when the active theme is switched at runtime (themed components re-apply).</summary>
    public static event Action ActiveChanged;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        active = null;
        activeLoaded = false;
        ActiveChanged = null;
    }

    /// <summary>The theme in use: Resources/ThemeSettings' active theme unless switched with <see cref="SetActive"/>.</summary>
    public static GameTheme Active
    {
        get
        {
            if (!activeLoaded)
            {
                ThemeSettings settings = ThemeSettings.Load();
                active = settings != null ? settings.activeTheme : null;
                activeLoaded = true;
            }
            return active;
        }
    }

    /// <summary>Switches theme while the game runs, e.g. from a menu.</summary>
    public static void SetActive(GameTheme theme)
    {
        active = theme;
        activeLoaded = true;
        ActiveChanged?.Invoke();
    }

    /// <summary>Forget the cached theme so the next read uses ThemeSettings again (Editor tools).</summary>
    public static void ReloadActive()
    {
        activeLoaded = false;
        ActiveChanged?.Invoke();
    }

    // ---- Lookups (with inheritance) ---------------------------------------------------------

    public bool TryGetFont(string key, out TMP_FontAsset value) => TryGet(key, t => t.fonts, e => e.key, e => e.font, out value);
    public bool TryGetColor(string key, out Color value) => TryGet(key, t => t.colors, e => e.key, e => e.color, out value, requireObject: false);
    public bool TryGetSprite(string key, out Sprite value) => TryGet(key, t => t.sprites, e => e.key, e => e.sprite, out value);
    public bool TryGetTexture(string key, out Texture2D value) => TryGet(key, t => t.textures, e => e.key, e => e.texture, out value);
    public bool TryGetModel(string key, out GameObject value) => TryGet(key, t => t.models, e => e.key, e => e.prefab, out value);

    public bool TryGetAudio(string key, out AudioClip[] clips)
    {
        bool found = TryGet(key, t => t.audio, e => e.key, e => e.clips, out clips, requireObject: false);
        if (!found || clips == null) { clips = null; return false; }
        int valid = 0;
        foreach (AudioClip clip in clips) if (clip != null) valid++;
        if (valid == 0) { clips = null; return false; }
        if (valid == clips.Length) return true;
        var filtered = new AudioClip[valid];
        int index = 0;
        foreach (AudioClip clip in clips) if (clip != null) filtered[index++] = clip;
        clips = filtered;
        return true;
    }

    /// <summary>The first clip under the key (for single-clip slots such as music).</summary>
    public bool TryGetClip(string key, out AudioClip clip)
    {
        clip = TryGetAudio(key, out AudioClip[] clips) ? clips[0] : null;
        return clip != null;
    }

    public bool HasKey(ThemeKind kind, string key)
    {
        switch (kind)
        {
            case ThemeKind.Font: return TryGetFont(key, out _);
            case ThemeKind.Color: return TryGetColor(key, out _);
            case ThemeKind.Sprite: return TryGetSprite(key, out _);
            case ThemeKind.Texture: return TryGetTexture(key, out _);
            case ThemeKind.Audio: return TryGetAudio(key, out _);
            default: return TryGetModel(key, out _);
        }
    }

    /// <summary>Every key of this kind, including inherited ones, sorted.</summary>
    public List<string> Keys(ThemeKind kind)
    {
        var result = new SortedSet<string>(StringComparer.Ordinal);
        var visited = new HashSet<GameTheme>();
        for (GameTheme theme = this; theme != null && visited.Add(theme); theme = theme.baseTheme)
        {
            switch (kind)
            {
                case ThemeKind.Font: foreach (var e in theme.fonts) Add(result, e.key); break;
                case ThemeKind.Color: foreach (var e in theme.colors) Add(result, e.key); break;
                case ThemeKind.Sprite: foreach (var e in theme.sprites) Add(result, e.key); break;
                case ThemeKind.Texture: foreach (var e in theme.textures) Add(result, e.key); break;
                case ThemeKind.Audio: foreach (var e in theme.audio) Add(result, e.key); break;
                default: foreach (var e in theme.models) Add(result, e.key); break;
            }
        }
        return new List<string>(result);
    }

    private static void Add(SortedSet<string> set, string key)
    {
        if (!string.IsNullOrEmpty(key)) set.Add(key);
    }

    private bool TryGet<TEntry, TValue>(string key, Func<GameTheme, List<TEntry>> list, Func<TEntry, string> keyOf,
        Func<TEntry, TValue> valueOf, out TValue value, bool requireObject = true)
    {
        value = default;
        if (string.IsNullOrEmpty(key)) return false;
        var visited = new HashSet<GameTheme>();
        for (GameTheme theme = this; theme != null && visited.Add(theme); theme = theme.baseTheme)
        {
            List<TEntry> entries = list(theme);
            if (entries == null) continue;
            foreach (TEntry entry in entries)
            {
                if (entry == null || !string.Equals(keyOf(entry), key, StringComparison.Ordinal)) continue;
                TValue candidate = valueOf(entry);
                if (requireObject && candidate is UnityEngine.Object obj && obj == null) continue;
                value = candidate;
                return true;
            }
        }
        return false;
    }
}
