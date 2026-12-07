using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Gives a 3D object (any Renderer) the theme's texture and/or colour, e.g. a banner, a logo
/// on the floor or a player's shirt. Uses a MaterialPropertyBlock, so the shared material asset
/// is never modified and objects sharing it can still be themed separately.
/// </summary>
[RequireComponent(typeof(Renderer))]
[DisallowMultipleComponent]
public sealed class ThemedRenderer : ThemeTarget
{
    [ThemeKey(ThemeKind.Texture)] public string textureKey = "";
    [ThemeKey(ThemeKind.Color)] public string colorKey = "";
    [Tooltip("-1 = every material on the renderer.")]
    public int materialIndex = -1;
    [Tooltip("Shader property for the texture (_MainTex for Standard/Unlit, _BaseMap for URP Lit).")]
    public string textureProperty = "_MainTex";
    [Tooltip("Shader property for the colour (_Color for Standard/Unlit, _BaseColor for URP Lit).")]
    public string colorProperty = "_Color";

    public override void Apply(GameTheme theme)
    {
        Renderer target = GetComponent<Renderer>();
        if (target == null || theme == null) return;
        bool hasTexture = theme.TryGetTexture(textureKey, out Texture2D texture);
        bool hasColor = theme.TryGetColor(colorKey, out Color color);
        if (!hasTexture && !hasColor) return;

        int count = target.sharedMaterials.Length;
        for (int i = 0; i < count; i++)
        {
            if (materialIndex >= 0 && i != materialIndex) continue;
            var block = new MaterialPropertyBlock();
            target.GetPropertyBlock(block, i);
            if (hasTexture) block.SetTexture(textureProperty, texture);
            if (hasColor) block.SetColor(colorProperty, color);
            target.SetPropertyBlock(block, i);
        }
    }

    public override IEnumerable<(ThemeKind kind, string key)> UsedKeys()
    {
        if (!string.IsNullOrEmpty(textureKey)) yield return (ThemeKind.Texture, textureKey);
        if (!string.IsNullOrEmpty(colorKey)) yield return (ThemeKind.Color, colorKey);
    }
}
