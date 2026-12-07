using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Tennis version of <see cref="MinigameThemeTarget"/>: music, crowd, sound effects and palette come
/// from the base class; this adds the stand banners drawn by <see cref="TennisCrowdRenderer"/>.
/// </summary>
public sealed class TennisThemeTarget : MinigameThemeTarget
{
    [Header("Stand banners")]
    [Tooltip("Section N (counting from 1) uses '<prefix>N', e.g. Banner/1; if missing, the key 'Banner' is used for every section.")]
    public string bannerKeyPrefix = "Banner/";
    [ThemeKey(ThemeKind.Texture)] public string sharedBannerKey = "Banner";
    [Tooltip("Material the banner images are drawn with (its texture is replaced). Empty = Unlit/Texture.")]
    public Material bannerMaterialTemplate;

    private readonly Dictionary<int, Material> createdBanners = new Dictionary<int, Material>();

    protected override void ApplyExtras(GameTheme theme)
    {
        TennisCrowdRenderer[] crowds = GetComponentsInChildren<TennisCrowdRenderer>(true);
        if (crowds.Length == 0)
            crowds = FindObjectsByType<TennisCrowdRenderer>(FindObjectsInactive.Include, FindObjectsSortMode.None);

        int globalIndex = 0;
        foreach (TennisCrowdRenderer crowd in crowds)
        {
            for (int section = 0; section < crowd.SectionCount; section++, globalIndex++)
            {
                if (!crowd.ShowsBanner(section)) continue;
                if (!theme.TryGetTexture(bannerKeyPrefix + (section + 1), out Texture2D texture) &&
                    !theme.TryGetTexture(sharedBannerKey, out texture))
                    continue;
                crowd.SetBannerMaterial(section, BannerMaterial(globalIndex, texture));
            }
        }
    }

    protected override IEnumerable<(ThemeKind kind, string key)> ExtraKeys()
    {
        yield return (ThemeKind.Texture, sharedBannerKey);
        int sections = 0;
        foreach (TennisCrowdRenderer crowd in FindObjectsByType<TennisCrowdRenderer>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            sections = Mathf.Max(sections, crowd.SectionCount);
        for (int i = 1; i <= sections; i++)
            yield return (ThemeKind.Texture, bannerKeyPrefix + i);
    }

    private Material BannerMaterial(int index, Texture2D texture)
    {
        if (!createdBanners.TryGetValue(index, out Material material) || material == null)
        {
            Shader shader = bannerMaterialTemplate != null && bannerMaterialTemplate.shader != null && bannerMaterialTemplate.shader.isSupported
                ? null
                : Shader.Find("Unlit/Texture") ?? Shader.Find("Sprites/Default");
            material = shader == null ? new Material(bannerMaterialTemplate) : new Material(shader);
            material.name = "Theme Banner " + (index + 1);
            createdBanners[index] = material;
        }
        material.mainTexture = texture;
        return material;
    }

    private void OnDestroy()
    {
        foreach (Material material in createdBanners.Values)
            if (material != null) Destroy(material);
        createdBanners.Clear();
    }
}
