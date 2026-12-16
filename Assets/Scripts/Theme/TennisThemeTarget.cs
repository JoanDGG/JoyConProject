using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Tennis version of <see cref="MinigameThemeTarget"/>: music, crowd, sound effects and palette come
/// from the base class; this adds the stand banners and big top banners (logos) drawn by <see cref="StadiumCrowdRenderer"/>.
/// </summary>
public sealed class TennisThemeTarget : MinigameThemeTarget
{
    [Header("Stand banners")]
    [Tooltip("Section N (counting from 1) uses '<prefix>N', e.g. Banner/1; if missing, the key 'Banner' is used for every section.")]
    public string bannerKeyPrefix = "Banner/";
    [ThemeKey(ThemeKind.Texture)] public string sharedBannerKey = "Banner";
    [Tooltip("Big top banner of section N (counting from 1): '<prefix>N', e.g. TopBanner/2; if missing, the key 'TopBanner'.")]
    public string topBannerKeyPrefix = "TopBanner/";
    [ThemeKey(ThemeKind.Texture)] public string sharedTopBannerKey = "TopBanner";
    [Tooltip("Material the banner images are drawn with (its texture is replaced). Empty = Unlit/Texture.")]
    public Material bannerMaterialTemplate;
    [Tooltip("Banner images imported with Wrap Mode = Repeat are tiled along the board at their own proportions " +
             "(never stretched) and scroll like stadium LED boards, at this many meters per second (0 = still; " +
             "negative = the other way).")]
    public float bannerScrollMetersPerSecond = 1.6f;

    private readonly Dictionary<int, Material> createdBanners = new Dictionary<int, Material>();
    // Each scrolling banner and its speed in images per second (meters per second Ã· one image's width).
    private readonly Dictionary<Material, float> scrollingBanners = new Dictionary<Material, float>();

    protected override void ApplyExtras(GameTheme theme)
    {
        StadiumCrowdRenderer[] crowds = GetComponentsInChildren<StadiumCrowdRenderer>(true);
        if (crowds.Length == 0)
            crowds = FindObjectsByType<StadiumCrowdRenderer>(FindObjectsInactive.Include, FindObjectsSortMode.None);

        int globalIndex = 0;
        foreach (StadiumCrowdRenderer crowd in crowds)
        {
            for (int section = 0; section < crowd.SectionCount; section++, globalIndex++)
            {
                if (!crowd.ShowsBanner(section)) continue;
                if (!theme.TryGetTexture(bannerKeyPrefix + (section + 1), out Texture2D texture) &&
                    !theme.TryGetTexture(sharedBannerKey, out texture))
                    continue;
                Material material = BannerMaterial(globalIndex, texture);
                Tile(material, texture, crowd.BannerAspect(section), crowd.BannerHeight(section));
                crowd.SetBannerMaterial(section, material);
            }
            for (int section = 0; section < crowd.SectionCount; section++)
            {
                if (!crowd.ShowsTopBanner(section)) continue;
                if (theme.TryGetTexture(topBannerKeyPrefix + (section + 1), out Texture2D logo) ||
                    theme.TryGetTexture(sharedTopBannerKey, out logo))
                    crowd.SetTopBannerImage(section, logo);
            }
        }
    }

    protected override IEnumerable<(ThemeKind kind, string key)> ExtraKeys()
    {
        yield return (ThemeKind.Texture, sharedBannerKey);
        int sections = 0;
        foreach (StadiumCrowdRenderer crowd in FindObjectsByType<StadiumCrowdRenderer>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            sections = Mathf.Max(sections, crowd.SectionCount);
        for (int i = 1; i <= sections; i++)
            yield return (ThemeKind.Texture, bannerKeyPrefix + i);
        yield return (ThemeKind.Texture, sharedTopBannerKey);
        for (int i = 1; i <= sections; i++)
            yield return (ThemeKind.Texture, topBannerKeyPrefix + i);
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

    // A repeating image keeps its proportions: as many copies as fit along the board, centered.
    private void Tile(Material material, Texture2D texture, float boardAspect, float boardHeight)
    {
        scrollingBanners.Remove(material);
        material.mainTextureScale = Vector2.one;
        material.mainTextureOffset = Vector2.zero;
        if (texture == null || texture.height <= 0) return;
        if (texture.wrapModeU != TextureWrapMode.Repeat)
        {
            WarnStill(texture);
            return;
        }
        float copies = boardAspect / ((float)texture.width / texture.height);
        material.mainTextureScale = new Vector2(copies, 1f);
        material.mainTextureOffset = new Vector2((1f - copies) * 0.5f, 0f);
        float imageWidth = Mathf.Max(0.01f, boardHeight) * texture.width / texture.height;
        scrollingBanners[material] = bannerScrollMetersPerSecond / imageWidth;
    }

    private void Update()
    {
        if (bannerScrollMetersPerSecond == 0f) return;
        foreach (KeyValuePair<Material, float> banner in scrollingBanners)
        {
            Material material = banner.Key;
            if (material == null) continue;
            Vector2 offset = material.mainTextureOffset;
            offset.x = Mathf.Repeat(offset.x + banner.Value * Time.deltaTime, 1f);
            material.mainTextureOffset = offset;
        }
    }

    private readonly HashSet<Texture2D> warnedStill = new HashSet<Texture2D>();

    [System.Diagnostics.Conditional("UNITY_EDITOR")]
    private void WarnStill(Texture2D texture)
    {
        if (bannerScrollMetersPerSecond == 0f || !warnedStill.Add(texture)) return;
        Debug.LogWarning($"[Theme] The banner image '{texture.name}' stays still: set its Wrap Mode to Repeat (in its import " +
                         "settings) so it tiles and scrolls along the boards.", texture);
    }

    private void OnDestroy()
    {
        foreach (Material material in createdBanners.Values)
            if (material != null) Destroy(material);
        createdBanners.Clear();
    }
}
