using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Rounded rectangle sprites made at runtime, for uGUI Images set to Sliced: a filled one (card
/// backgrounds, masks) and outlines (frames). Use <see cref="Apply"/> to give an Image rounded corners
/// of a size in canvas units.
/// </summary>
public static class RoundedSprites
{
    /// <summary>Corner radius inside the generated textures, in pixels.</summary>
    private const int Radius = 32;

    private static readonly Dictionary<int, Sprite> cache = new Dictionary<int, Sprite>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        cache.Clear();
        circles.Clear();
        arrow = null;
    }

    /// <summary>
    /// Turns <paramref name="image"/> into a rounded rectangle with corners of <paramref name="radius"/>
    /// canvas units. <paramref name="outline"/> &gt; 0 draws only an outline that thick (canvas units).
    /// </summary>
    public static void Apply(Image image, float radius, float outline = 0f)
    {
        if (image == null) return;
        radius = Mathf.Max(0.5f, radius);
        // Outline thickness as a share of the radius, in steps of 1/32 (one texture pixel).
        int thickness = outline > 0f ? Mathf.Clamp(Mathf.RoundToInt(Radius * outline / radius), 1, Radius) : 0;
        image.sprite = Get(thickness);
        image.type = Image.Type.Sliced;
        image.fillCenter = true;
        // The sprite's corners are Radius pixels at 100 px/unit: scale them to the radius asked for.
        image.pixelsPerUnitMultiplier = Radius / radius;
    }

    private static readonly Dictionary<int, Sprite> circles = new Dictionary<int, Sprite>();
    private static Sprite arrow;

    /// <summary>
    /// A white disc (<paramref name="ring"/> 0) or ring (<paramref name="ring"/> = its width as a share of the
    /// radius), 128 pixels wide and 1 unit across at 128 pixels per unit. Use it with Image (Simple or Filled) or
    /// SpriteRenderer.
    /// </summary>
    public static Sprite Circle(float ring = 0f)
    {
        int key = Mathf.RoundToInt(Mathf.Clamp01(ring) * 100f);
        if (circles.TryGetValue(key, out Sprite cached) && cached != null) return cached;
        const int size = 128;
        float radius = size * 0.5f - 1f, width = key / 100f * radius;
        Sprite sprite = Bake(key == 0 ? "Disc" : $"Ring {key}", size, (x, y) =>
        {
            float d = new Vector2(x - size * 0.5f, y - size * 0.5f).magnitude - radius; // < 0 inside
            float alpha = Mathf.Clamp01(0.5f - d);
            if (key > 0) alpha *= Mathf.Clamp01(0.5f + d + width);
            return alpha;
        });
        circles[key] = sprite;
        return sprite;
    }

    /// <summary>A white arrow pointing down (a rounded triangle), 1 unit wide at 128 pixels per unit.</summary>
    public static Sprite ArrowDown()
    {
        if (arrow != null) return arrow;
        const int size = 128;
        Vector2 a = new Vector2(12f, 104f), b = new Vector2(116f, 104f), c = new Vector2(64f, 18f);
        arrow = Bake("Arrow Down", size, (x, y) =>
        {
            var p = new Vector2(x, y);
            // Distance inside the triangle (min distance to its three edges, positive inside).
            float inside = Mathf.Min(EdgeDistance(p, a, b), Mathf.Min(EdgeDistance(p, b, c), EdgeDistance(p, c, a)));
            return Mathf.Clamp01(inside + 0.5f);
        });
        return arrow;
    }

    private static float EdgeDistance(Vector2 p, Vector2 from, Vector2 to)
    {
        Vector2 edge = (to - from).normalized;
        Vector2 normal = new Vector2(edge.y, -edge.x); // points inside for clockwise points
        return Vector2.Dot(p - from, normal);
    }

    private static Sprite Bake(string name, int size, System.Func<float, float, float> alphaAt)
    {
        var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
        {
            name = name,
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Bilinear,
            hideFlags = HideFlags.DontSave,
        };
        var pixels = new Color32[size * size];
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
                pixels[y * size + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(alphaAt(x + 0.5f, y + 0.5f) * 255f));
        texture.SetPixels32(pixels);
        texture.Apply(false, true);
        Sprite sprite = Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size, 0, SpriteMeshType.FullRect);
        sprite.name = name;
        sprite.hideFlags = HideFlags.DontSave;
        return sprite;
    }

    /// <summary>Filled (thickness 0) or outline sprite, corners of <see cref="Radius"/> pixels.</summary>
    public static Sprite Get(int thickness)
    {
        if (cache.TryGetValue(thickness, out Sprite cached) && cached != null) return cached;

        int size = Radius * 2 + 2;
        var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
        {
            name = thickness == 0 ? "Rounded Rect" : $"Rounded Outline {thickness}",
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Bilinear,
            hideFlags = HideFlags.DontSave,
        };
        var pixels = new Color32[size * size];
        float half = size * 0.5f;
        float inner = half - Radius;
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                // Signed distance to the rounded rectangle's edge (negative inside).
                float qx = Mathf.Abs(x + 0.5f - half) - inner;
                float qy = Mathf.Abs(y + 0.5f - half) - inner;
                float outside = new Vector2(Mathf.Max(qx, 0f), Mathf.Max(qy, 0f)).magnitude;
                float distance = outside + Mathf.Min(Mathf.Max(qx, qy), 0f) - Radius;
                float alpha = Mathf.Clamp01(0.5f - distance);
                if (thickness > 0) alpha *= Mathf.Clamp01(0.5f + distance + thickness);
                pixels[y * size + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(alpha * 255f));
            }
        texture.SetPixels32(pixels);
        texture.Apply(false, true);

        Sprite sprite = Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0,
            SpriteMeshType.FullRect, new Vector4(Radius, Radius, Radius, Radius));
        sprite.name = texture.name;
        sprite.hideFlags = HideFlags.DontSave;
        cache[thickness] = sprite;
        return sprite;
    }
}
