using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The device each player holds (a phone, a racket...) and its color, from <see cref="PlayerCharacters"/> > Held Devices
/// and the player's own look. Used wherever the theme's hand model is shown: the controller in the hand
/// (<see cref="ThemedHandModel"/>), the character's hand (<see cref="CharacterStandIn"/>) and the customization preview.
/// Without Held Devices everything keeps the theme's model as it is.
/// </summary>
public static class HeldDevices
{
    /// <summary>The theme key of the default model in the hand.</summary>
    public const string ThemeModelKey = "Hands/Model";

    // Tinted copies, shared by every model painted the same color.
    private static readonly Dictionary<string, Material> Tinted = new Dictionary<string, Material>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() => Tinted.Clear();

    /// <summary>Whether the settings offer devices to pick from.</summary>
    public static bool Offered
    {
        get
        {
            PlayerCharacters settings = PlayerCharacters.Active;
            if (settings == null) return false;
            foreach (PlayerCharacters.HeldDevice device in settings.HeldDevices)
                if (device != null) return true;
            return false;
        }
    }

    /// <summary>Player <paramref name="playerIndex"/>'s look (their own, or the default one).</summary>
    public static CharacterLook LookOf(int playerIndex) => playerIndex >= 0 ? CharacterLooks.Get(playerIndex) : null;

    /// <summary>The device <paramref name="look"/> picked (null look = the first), or null when none are offered.</summary>
    public static PlayerCharacters.HeldDevice DeviceOf(CharacterLook look, out int deviceIndex, out int colorIndex)
    {
        deviceIndex = colorIndex = 0;
        PlayerCharacters settings = PlayerCharacters.Active;
        PlayerCharacters.HeldDevice[] devices = settings != null ? settings.HeldDevices : System.Array.Empty<PlayerCharacters.HeldDevice>();
        if (devices.Length == 0) return null;
        deviceIndex = look != null ? Mathf.Clamp(look.heldDevice, 0, devices.Length - 1) : 0;
        // A missing entry falls back to the first one there is.
        if (devices[deviceIndex] == null)
        {
            deviceIndex = System.Array.FindIndex(devices, d => d != null);
            if (deviceIndex < 0) return null;
        }
        PlayerCharacters.HeldDevice device = devices[deviceIndex];
        colorIndex = device.ColorCount > 0 && look != null ? Mathf.Clamp(look.deviceColor, 0, device.ColorCount - 1) : 0;
        return device;
    }

    /// <summary>The theme's model in the hand, or null.</summary>
    public static GameObject ThemeModel(string key = ThemeModelKey)
    {
        GameTheme theme = GameTheme.Active;
        return theme != null && !string.IsNullOrEmpty(key) && theme.TryGetModel(key, out GameObject prefab) ? prefab : null;
    }

    /// <summary>The model <paramref name="look"/> holds: its device's, or <paramref name="themeModel"/>.</summary>
    public static GameObject ModelFor(CharacterLook look, GameObject themeModel)
    {
        PlayerCharacters.HeldDevice device = DeviceOf(look, out _, out _);
        return device != null && device.prefab != null ? device.prefab : themeModel;
    }

    /// <summary>The model player <paramref name="playerIndex"/> holds (-1 = the default).</summary>
    public static GameObject ModelFor(int playerIndex, GameObject themeModel) => ModelFor(LookOf(playerIndex), themeModel);

    /// <summary>Paints a spawned model in player <paramref name="playerIndex"/>'s device color (-1 = the default).</summary>
    public static void Paint(GameObject model, int playerIndex) => Paint(model, LookOf(playerIndex));

    /// <summary>Paints a spawned model in <paramref name="look"/>'s device color (null look = the first color).</summary>
    public static void Paint(GameObject model, CharacterLook look)
    {
        if (model == null) return;
        PlayerCharacters.HeldDevice device = DeviceOf(look, out int deviceIndex, out int colorIndex);
        if (device == null || device.ColorCount == 0 || device.colorMaterials == null || device.colorMaterials.Length == 0) return;
        PlayerCharacters.DeviceColor color = device.colors[colorIndex];
        if (color == null) return;

        foreach (Renderer renderer in model.GetComponentsInChildren<Renderer>(true))
        {
            Material[] materials = renderer.sharedMaterials;
            bool changed = false;
            for (int i = 0; i < materials.Length; i++)
            {
                if (!IsColorMaterial(materials[i], device)) continue;
                Material wanted = color.material != null ? color.material : Tint(materials[i], color.swatch, deviceIndex, colorIndex);
                if (wanted == null || wanted == materials[i]) continue;
                materials[i] = wanted;
                changed = true;
            }
            if (changed) renderer.sharedMaterials = materials;
        }
    }

    private static bool IsColorMaterial(Material material, PlayerCharacters.HeldDevice device)
    {
        if (material == null) return false;
        string name = BaseName(material.name);
        foreach (Material colorMaterial in device.colorMaterials)
            if (colorMaterial != null && (colorMaterial == material || BaseName(colorMaterial.name) == name)) return true;
        // Another color's own material, so a painted model can be repainted.
        foreach (PlayerCharacters.DeviceColor color in device.colors)
            if (color != null && color.material != null && (color.material == material || BaseName(color.material.name) == name)) return true;
        return false;
    }

    private static string BaseName(string name) => name.EndsWith(" (Instance)") ? name.Substring(0, name.Length - 11) : name;

    /// <summary>A copy of <paramref name="source"/> in <paramref name="color"/>, kept for everyone using it.</summary>
    private static Material Tint(Material source, Color color, int deviceIndex, int colorIndex)
    {
        string key = deviceIndex + "/" + colorIndex + "/" + BaseName(source.name);
        if (Tinted.TryGetValue(key, out Material copy) && copy != null) return copy;
        // Same name as the original, so it is still recognized as a color material.
        copy = new Material(source) { name = BaseName(source.name) };
        if (copy.HasProperty("_Color")) copy.SetColor("_Color", color);
        if (copy.HasProperty("_BaseColor")) copy.SetColor("_BaseColor", color);
        Tinted[key] = copy;
        return copy;
    }
}
