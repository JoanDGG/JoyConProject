using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// A character a player made in the customization menu: which model goes on each part (hair, hat, shirt
/// model...) and their shirt design. Saved per player number by <see cref="CharacterLooks"/>.
/// </summary>
[Serializable]
public class CharacterLook
{
    /// <summary>The model on one part: an index into the part's variants in <see cref="PlayerCharacters"/>, -1 = none.</summary>
    [Serializable]
    public struct PartPick
    {
        public string part;
        public int variant;
    }

    public List<PartPick> parts = new List<PartPick>();
    public ShirtLook shirt = new ShirtLook();
    [Tooltip("Index into the settings' Held Devices.")]
    public int heldDevice;
    [Tooltip("Index into that device's Colors.")]
    public int deviceColor;

    /// <summary>The variant on <paramref name="part"/>, -1 = none, <paramref name="fallback"/> = not chosen.</summary>
    public int VariantOf(string part, int fallback = int.MinValue)
    {
        foreach (PartPick pick in parts)
            if (pick.part == part) return pick.variant;
        return fallback;
    }

    public void SetVariant(string part, int variant)
    {
        for (int i = 0; i < parts.Count; i++)
        {
            if (parts[i].part != part) continue;
            parts[i] = new PartPick { part = part, variant = variant };
            return;
        }
        parts.Add(new PartPick { part = part, variant = variant });
    }

    public CharacterLook Clone() => JsonUtility.FromJson<CharacterLook>(JsonUtility.ToJson(this));
}

/// <summary>A player's own shirt design, kept as values and indices so it can be saved (see <see cref="ShirtDesign"/>).</summary>
[Serializable]
public class ShirtLook
{
    /// <summary>Pattern sizes offered in the menu (stripes or squares per meter), from big to small.</summary>
    public static readonly float[] PatternScales = { 4f, 6f, 9f, 13f, 18f };
    public static readonly string[] PatternSizeNames = { "Muy grande", "Grande", "Mediano", "Pequeño", "Muy pequeño" };

    [Tooltip("Off = the model's own shirt, with no design.")]
    public bool useDesign = true;
    public Color baseColor = Color.white;
    public Color patternColor = new Color(0.137f, 0.592f, 0.835f);
    public ShirtDesign.Pattern pattern = ShirtDesign.Pattern.Solid;
    [Tooltip("For the Texture pattern: index into the settings' Pattern Textures.")]
    public int patternTexture;
    [Tooltip("Index into PatternScales.")]
    public int patternSize = 2;
    public bool showNumber = true;
    public int number = 10;
    public Color numberColor = new Color(0.106f, 0.231f, 0.447f);
    public bool numberOnChest;
    [Tooltip("Index into the settings' Logo Options, -1 = none.")]
    public int chestLogo = -1;
    [Tooltip("Index into the settings' Logo Options, -1 = none.")]
    public int backLogo = -1;

    /// <summary>Writes this look into <paramref name="design"/> (a runtime instance).</summary>
    public void WriteTo(ShirtDesign design, PlayerCharacters settings)
    {
        design.baseColor = baseColor;
        design.patternColor = patternColor;
        design.playerColor = ShirtDesign.PlayerColorUse.None;
        Texture2D[] textures = settings != null ? settings.PatternTextures : Array.Empty<Texture2D>();
        Texture2D texture = pattern == ShirtDesign.Pattern.Texture && patternTexture >= 0 && patternTexture < textures.Length
            ? textures[patternTexture] : null;
        design.pattern = pattern == ShirtDesign.Pattern.Texture && texture == null ? ShirtDesign.Pattern.Solid : pattern;
        design.patternTexture = texture;
        design.tintPatternTexture = true;
        design.patternScale = PatternScales[Mathf.Clamp(patternSize, 0, PatternScales.Length - 1)];
        design.stripeWidth = 0.5f;
        design.showNumber = showNumber;
        design.numberSource = ShirtDesign.NumberSource.Fixed;
        design.number = Mathf.Clamp(number, 0, 99);
        design.numberColor = numberColor;
        design.numberOnChest = numberOnChest;
        WriteLogo(chestLogo, settings, out design.chestLogo, out design.chestLogoThemeKey);
        WriteLogo(backLogo, settings, out design.backLogo, out design.backLogoThemeKey);
        design.chestLogoPosition = ShirtDesign.ChestPosition.Left;
    }

    private static void WriteLogo(int index, PlayerCharacters settings, out Texture2D image, out string themeKey)
    {
        image = null;
        themeKey = "";
        PlayerCharacters.LogoOption[] options = settings != null ? settings.LogoOptions : Array.Empty<PlayerCharacters.LogoOption>();
        if (index < 0 || index >= options.Length || options[index] == null) return;
        image = options[index].image;
        themeKey = options[index].themeKey ?? "";
    }

    /// <summary>A look that matches <paramref name="design"/> as closely as the menu's options allow (null = the model's shirt).</summary>
    public static ShirtLook From(ShirtDesign design, int playerIndex, PlayerCharacters settings)
    {
        var look = new ShirtLook();
        if (design == null)
        {
            look.useDesign = false;
            return look;
        }
        Color player = PlayerRoster.ColorOf(playerIndex);
        look.baseColor = design.playerColor == ShirtDesign.PlayerColorUse.Base ? player : design.baseColor;
        look.patternColor = design.playerColor == ShirtDesign.PlayerColorUse.Pattern ? player : design.patternColor;
        look.numberColor = design.playerColor == ShirtDesign.PlayerColorUse.Number ? player : design.numberColor;
        look.pattern = design.pattern;
        if (design.pattern == ShirtDesign.Pattern.Texture)
        {
            int index = settings != null ? Array.IndexOf(settings.PatternTextures, design.patternTexture) : -1;
            if (index >= 0) look.patternTexture = index;
            else look.pattern = ShirtDesign.Pattern.Solid;
        }
        look.patternSize = NearestSize(design.patternScale);
        look.showNumber = design.showNumber;
        look.number = design.NumberFor(playerIndex);
        look.numberOnChest = design.numberOnChest;
        look.chestLogo = LogoIndex(design.chestLogo, design.chestLogoThemeKey, settings);
        look.backLogo = LogoIndex(design.backLogo, design.backLogoThemeKey, settings);
        return look;
    }

    private static int NearestSize(float scale)
    {
        int best = 0;
        for (int i = 1; i < PatternScales.Length; i++)
            if (Mathf.Abs(PatternScales[i] - scale) < Mathf.Abs(PatternScales[best] - scale)) best = i;
        return best;
    }

    private static int LogoIndex(Texture2D image, string themeKey, PlayerCharacters settings)
    {
        if (settings == null) return -1;
        PlayerCharacters.LogoOption[] options = settings.LogoOptions;
        for (int i = 0; i < options.Length; i++)
        {
            if (options[i] == null) continue;
            if (image != null ? options[i].image == image
                              : options[i].image == null && !string.IsNullOrEmpty(themeKey) && options[i].themeKey == themeKey)
                return i;
        }
        return -1;
    }
}

/// <summary>
/// The characters players made in the main menu, saved per player number (PlayerPrefs). Players without
/// one play the character and shirt <see cref="PlayerCharacters"/> gives them.
/// </summary>
public static class CharacterLooks
{
    private const string PrefsKey = "CharacterLook.P";

    private static readonly Dictionary<int, CharacterLook> Looks = new Dictionary<int, CharacterLook>();
    private static readonly HashSet<int> Loaded = new HashSet<int>();
    private static readonly Dictionary<int, ShirtDesign> Designs = new Dictionary<int, ShirtDesign>();

    /// <summary>Goes up on every change, so whoever shows a character knows to update it.</summary>
    public static int Version { get; private set; }
    /// <summary>A player's look was saved or cleared (player index).</summary>
    public static event Action<int> Changed;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        Looks.Clear();
        Loaded.Clear();
        Designs.Clear();
        Version = 0;
        Changed = null;
    }

    /// <summary>Whether player <paramref name="playerIndex"/> (0 = player 1) made their own character.</summary>
    public static bool Has(int playerIndex) => Get(playerIndex) != null;

    /// <summary>Player <paramref name="playerIndex"/>'s own character, or null. Don't change it: use <see cref="Save"/>.</summary>
    public static CharacterLook Get(int playerIndex)
    {
        if (playerIndex < 0) return null;
        PlayerCharacters settings = PlayerCharacters.Active;
        if (settings == null || !settings.AllowsCustomization || playerIndex >= settings.CustomizablePlayers) return null;
        if (Loaded.Add(playerIndex))
        {
            string json = PlayerPrefs.GetString(PrefsKey + playerIndex, "");
            CharacterLook look = null;
            if (!string.IsNullOrEmpty(json))
            {
                try { look = JsonUtility.FromJson<CharacterLook>(json); }
                catch (ArgumentException) { look = null; }
            }
            if (look != null)
            {
                KeepHiddenDefaults(playerIndex, look);
                Looks[playerIndex] = look;
            }
        }
        return Looks.TryGetValue(playerIndex, out CharacterLook found) ? found : null;
    }

    /// <summary>
    /// Puts back the default (<see cref="DefaultLook"/>) of every option the customization menu hides
    /// (PlayerCharacters > Customizer Options, and each part's Show), e.g. the brand's logos.
    /// </summary>
    public static void KeepHiddenDefaults(int playerIndex, CharacterLook look)
    {
        PlayerCharacters settings = PlayerCharacters.Active;
        if (settings == null || look == null) return;
        CharacterLook defaults = null;
        foreach (PlayerCharacters.PartSlot slot in settings.PartSlots)
        {
            if (slot == null || slot.show || string.IsNullOrEmpty(slot.part)) continue;
            defaults ??= DefaultLook(playerIndex);
            look.SetVariant(slot.part, defaults.VariantOf(slot.part));
        }
        PlayerCharacters.CustomizerOptions shown = settings.Customizer;
        if (!shown.heldDevice)
        {
            look.heldDevice = 0;
            look.deviceColor = 0;
        }
        if (shown.style && shown.patternSize && shown.mainColor && shown.patternColor && shown.number &&
            shown.numberColor && shown.numberOnChest && shown.chestLogo && shown.backLogo) return;
        defaults ??= DefaultLook(playerIndex);
        ShirtLook to = look.shirt ??= new ShirtLook();
        ShirtLook from = defaults.shirt ?? new ShirtLook();
        if (!shown.style)
        {
            to.useDesign = from.useDesign;
            to.pattern = from.pattern;
            to.patternTexture = from.patternTexture;
        }
        if (!shown.patternSize) to.patternSize = from.patternSize;
        if (!shown.mainColor) to.baseColor = from.baseColor;
        if (!shown.patternColor) to.patternColor = from.patternColor;
        if (!shown.number)
        {
            to.showNumber = from.showNumber;
            to.number = from.number;
        }
        if (!shown.numberColor) to.numberColor = from.numberColor;
        if (!shown.numberOnChest) to.numberOnChest = from.numberOnChest;
        if (!shown.chestLogo) to.chestLogo = from.chestLogo;
        if (!shown.backLogo) to.backLogo = from.backLogo;
    }

    /// <summary>Saves player <paramref name="playerIndex"/>'s own character (a copy of <paramref name="look"/>).</summary>
    public static void Save(int playerIndex, CharacterLook look, bool writeToDisk = true)
    {
        if (playerIndex < 0 || look == null) return;
        KeepHiddenDefaults(playerIndex, look);
        CharacterLook copy = look.Clone();
        Looks[playerIndex] = copy;
        Loaded.Add(playerIndex);
        PlayerPrefs.SetString(PrefsKey + playerIndex, JsonUtility.ToJson(copy));
        if (writeToDisk) PlayerPrefs.Save();
        UpdateDesign(playerIndex);
        Version++;
        Changed?.Invoke(playerIndex);
    }

    /// <summary>Player <paramref name="playerIndex"/> goes back to the character and shirt the settings give them.</summary>
    public static void Clear(int playerIndex)
    {
        if (playerIndex < 0) return;
        Looks.Remove(playerIndex);
        Loaded.Add(playerIndex);
        PlayerPrefs.DeleteKey(PrefsKey + playerIndex);
        PlayerPrefs.Save();
        Version++;
        Changed?.Invoke(playerIndex);
    }

    /// <summary>
    /// The shirt of player <paramref name="playerIndex"/>'s own character (a runtime design, updated when
    /// they change it). Null = the model's own shirt, or no character of their own.
    /// </summary>
    public static ShirtDesign DesignFor(int playerIndex)
    {
        CharacterLook look = Get(playerIndex);
        if (look == null || look.shirt == null || !look.shirt.useDesign) return null;
        if (!Designs.TryGetValue(playerIndex, out ShirtDesign design) || design == null) UpdateDesign(playerIndex);
        return Designs.TryGetValue(playerIndex, out design) ? design : null;
    }

    private static void UpdateDesign(int playerIndex)
    {
        CharacterLook look = Looks.TryGetValue(playerIndex, out CharacterLook found) ? found : null;
        if (look == null || look.shirt == null || !look.shirt.useDesign) return;
        if (!Designs.TryGetValue(playerIndex, out ShirtDesign design) || design == null)
        {
            design = ScriptableObject.CreateInstance<ShirtDesign>();
            design.name = "Player " + (playerIndex + 1) + " Shirt";
            design.hideFlags = HideFlags.DontSave;
            Designs[playerIndex] = design;
        }
        look.shirt.WriteTo(design, PlayerCharacters.Active);
        design.NotifyChanged();
    }

    /// <summary>
    /// The look player <paramref name="playerIndex"/> starts from in the menu: their own, or the character
    /// and shirt the settings give them.
    /// </summary>
    public static CharacterLook StartingLook(int playerIndex)
    {
        CharacterLook own = Get(playerIndex);
        if (own != null) return own.Clone();
        return DefaultLook(playerIndex);
    }

    /// <summary>The character and shirt the settings give player <paramref name="playerIndex"/>, as a look.</summary>
    public static CharacterLook DefaultLook(int playerIndex)
    {
        PlayerCharacters settings = PlayerCharacters.Active;
        var look = new CharacterLook();
        if (settings == null) return look;
        GameObject character = settings.CharacterFor(playerIndex);
        foreach (PlayerCharacters.PartSlot slot in settings.PartSlots)
        {
            if (slot == null || string.IsNullOrEmpty(slot.part) || slot.Count == 0) continue;
            SkinnedMeshRenderer renderer = character != null ? FindPart(character.transform, slot.part) : null;
            int variant = renderer != null && renderer.enabled ? slot.IndexOf(renderer.sharedMesh) : -1;
            if (variant < 0 && !slot.allowNone) variant = 0;
            look.SetVariant(slot.part, variant);
        }
        look.shirt = ShirtLook.From(settings.ShirtAt(playerIndex), playerIndex, settings);
        return look;
    }

    /// <summary>Puts <paramref name="look"/>'s parts on <paramref name="character"/> (before its shirt is dressed).</summary>
    public static void ApplyParts(GameObject character, CharacterLook look)
    {
        PlayerCharacters settings = PlayerCharacters.Active;
        if (character == null || look == null || settings == null) return;
        foreach (PlayerCharacters.PartSlot slot in settings.PartSlots)
        {
            if (slot == null || string.IsNullOrEmpty(slot.part)) continue;
            int variant = look.VariantOf(slot.part);
            if (variant == int.MinValue) continue; // Not chosen: the model's own.
            SkinnedMeshRenderer renderer = FindPart(character.transform, slot.part);
            if (renderer == null) continue;
            if (variant < 0)
            {
                renderer.enabled = false;
                continue;
            }
            Mesh mesh = slot.MeshAt(variant);
            if (mesh == null) continue;
            renderer.sharedMesh = mesh;
            renderer.localBounds = mesh.bounds;
            renderer.enabled = true;
        }
    }

    /// <summary>Puts player <paramref name="playerIndex"/>'s own parts on <paramref name="character"/>, if they made a character.</summary>
    public static void ApplyParts(GameObject character, int playerIndex) => ApplyParts(character, Get(playerIndex));

    /// <summary>The character's part (renderer) named <paramref name="part"/>: a direct child first, else anywhere below.</summary>
    public static SkinnedMeshRenderer FindPart(Transform character, string part)
    {
        if (character == null || string.IsNullOrEmpty(part)) return null;
        foreach (Transform child in character)
            if (child.name == part && child.TryGetComponent(out SkinnedMeshRenderer direct)) return direct;
        foreach (SkinnedMeshRenderer renderer in character.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            if (renderer.name == part) return renderer;
        return null;
    }
}
