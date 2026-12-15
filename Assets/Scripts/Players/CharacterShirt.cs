using System.Collections.Generic;
using TMPro;
using UnityEngine;

/// <summary>
/// Puts a <see cref="ShirtDesign"/> on a character's shirt (the renderers named in
/// <see cref="PlayerCharacters"/>' Shirt Parts, e.g. "Outerwear"). The kit's meshes only have color-swatch
/// UVs, so the shirt mesh gets a copy that also stores each vertex's T-pose position and normal (in
/// meters, x right, y up, z forward): the "Character Shirt" shader places stripes, squares, the number
/// and the logos with them. The shirt meshes need Read/Write on in their import settings.
/// <see cref="PlayerAvatar"/> and <see cref="CharacterStandIn"/> dress their characters with it.
/// </summary>
[DisallowMultipleComponent]
public class CharacterShirt : MonoBehaviour
{
    private const int NumberTextureSize = 256;

    private static readonly int MainTexId = Shader.PropertyToID("_MainTex");
    private static readonly int KeepOriginalId = Shader.PropertyToID("_KeepOriginal");
    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    private static readonly int PatternColorId = Shader.PropertyToID("_PatternColor");
    private static readonly int PatternId = Shader.PropertyToID("_Pattern");
    private static readonly int PatternScaleId = Shader.PropertyToID("_PatternScale");
    private static readonly int PatternWidthId = Shader.PropertyToID("_PatternWidth");
    private static readonly int PatternTexId = Shader.PropertyToID("_PatternTex");
    private static readonly int TintPatternTexId = Shader.PropertyToID("_TintPatternTex");
    private static readonly int NumberTexId = Shader.PropertyToID("_NumberTex");
    private static readonly int NumberColorId = Shader.PropertyToID("_NumberColor");
    private static readonly int NumberRectId = Shader.PropertyToID("_NumberRect");
    private static readonly int FrontNumberRectId = Shader.PropertyToID("_FrontNumberRect");
    private static readonly int ChestLogoTexId = Shader.PropertyToID("_ChestLogoTex");
    private static readonly int ChestLogoUvId = Shader.PropertyToID("_ChestLogoUV");
    private static readonly int ChestLogoRectId = Shader.PropertyToID("_ChestLogoRect");
    private static readonly int BackLogoTexId = Shader.PropertyToID("_BackLogoTex");
    private static readonly int BackLogoUvId = Shader.PropertyToID("_BackLogoUV");
    private static readonly int BackLogoRectId = Shader.PropertyToID("_BackLogoRect");
    private static readonly int GlossinessId = Shader.PropertyToID("_Glossiness");

    // Shirt meshes with the T-pose data, shared by every character wearing the same mesh the same way.
    private static readonly Dictionary<(Mesh, Matrix4x4), Mesh> PreparedMeshes = new Dictionary<(Mesh, Matrix4x4), Mesh>();
    private static readonly Dictionary<(int, TMP_FontAsset), RenderTexture> NumberTextures =
        new Dictionary<(int, TMP_FontAsset), RenderTexture>();
    private static readonly HashSet<Mesh> WarnedMeshes = new HashSet<Mesh>();

    private sealed class Part
    {
        public Renderer Renderer;
        public Material[] Original;
        public Material Material;
    }

    private readonly List<Part> parts = new List<Part>();
    private bool prepared;
    // The torso in the character's own space (meters, T-pose): bottom and top of the shirt, half the shoulder width.
    private float torsoBottom, torsoTop = 1.4f, halfWidth = 0.2f;

    /// <summary>The design worn now, or null.</summary>
    public ShirtDesign Design { get; private set; }
    /// <summary>The player whose number and color the shirt shows (0 = player 1).</summary>
    public int PlayerIndex { get; private set; }

    /// <summary>Dresses <paramref name="character"/> (adds this component if needed). Null design = its own shirt.</summary>
    public static CharacterShirt Dress(GameObject character, ShirtDesign design, int playerIndex)
    {
        if (character == null) return null;
        CharacterShirt shirt = character.GetComponent<CharacterShirt>();
        if (shirt == null)
        {
            if (design == null) return null;
            shirt = character.AddComponent<CharacterShirt>();
        }
        shirt.Wear(design, playerIndex);
        return shirt;
    }

    /// <summary>Wears <paramref name="design"/> with player <paramref name="playerIndex"/>'s number and color. Null = the model's own shirt.</summary>
    public void Wear(ShirtDesign design, int playerIndex)
    {
        Design = design;
        PlayerIndex = Mathf.Max(0, playerIndex);
        if (design != null) Prepare(); // First time: best right after spawning, in the T-pose.
        Refresh();
    }

    private void OnEnable()
    {
        ShirtDesign.Changed += HandleDesignChanged;
        GameTheme.ActiveChanged += Refresh;
    }

    private void OnDisable()
    {
        ShirtDesign.Changed -= HandleDesignChanged;
        GameTheme.ActiveChanged -= Refresh;
    }

    private void OnDestroy()
    {
        foreach (Part part in parts)
            if (part.Material != null) Destroy(part.Material);
    }

    private void HandleDesignChanged(ShirtDesign changed)
    {
        if (changed == Design) Refresh();
    }

    // ---- The shirt mesh and the torso --------------------------------------------------------------

    private void Prepare()
    {
        if (prepared) return;
        prepared = true;
        PlayerCharacters settings = PlayerCharacters.Active;
        string[] names = settings != null ? settings.ShirtParts : PlayerCharacters.DefaultShirtParts;

        bool any = false;
        float bottom = float.MaxValue, top = float.MinValue;
        foreach (Renderer renderer in GetComponentsInChildren<Renderer>(true))
        {
            if (System.Array.IndexOf(names, renderer.name) < 0) continue;
            Mesh source = MeshOf(renderer);
            if (source == null || source.vertexCount == 0) continue;
            if (!source.isReadable)
            {
                if (WarnedMeshes.Add(source))
                    Debug.LogWarning($"CharacterShirt: turn on Read/Write in the import settings of the model with mesh " +
                                     $"'{source.name}', or its shirt design cannot be placed.", source);
                continue;
            }
            Matrix4x4 toCharacter = transform.worldToLocalMatrix * renderer.transform.localToWorldMatrix;
            Mesh prepared = PreparedMesh(source, toCharacter);
            if (renderer is SkinnedMeshRenderer skinned) skinned.sharedMesh = prepared;
            else if (renderer.TryGetComponent(out MeshFilter filter)) filter.sharedMesh = prepared;

            foreach (Vector3 vertex in source.vertices)
            {
                float y = toCharacter.MultiplyPoint3x4(vertex).y;
                bottom = Mathf.Min(bottom, y);
                top = Mathf.Max(top, y);
            }
            parts.Add(new Part { Renderer = renderer, Original = renderer.sharedMaterials });
            any = true;
        }
        if (!any) return;

        torsoBottom = bottom;
        torsoTop = top;
        // The shoulders mark the top of the torso and its width (the shirt's top may be a collar or hood).
        Animator animator = GetComponent<Animator>();
        if (animator != null && animator.isHuman)
        {
            Transform left = animator.GetBoneTransform(HumanBodyBones.LeftUpperArm);
            Transform right = animator.GetBoneTransform(HumanBodyBones.RightUpperArm);
            if (left != null && right != null)
            {
                Vector3 l = transform.InverseTransformPoint(left.position);
                Vector3 r = transform.InverseTransformPoint(right.position);
                torsoTop = Mathf.Clamp((l.y + r.y) * 0.5f, bottom + 0.1f, top);
                halfWidth = Mathf.Max(0.05f, Mathf.Abs(l.x - r.x) * 0.5f);
            }
        }
    }

    private static Mesh MeshOf(Renderer renderer)
    {
        if (renderer is SkinnedMeshRenderer skinned) return skinned.sharedMesh;
        return renderer.TryGetComponent(out MeshFilter filter) ? filter.sharedMesh : null;
    }

    /// <summary>A copy of <paramref name="source"/> with the T-pose position (UV2) and normal (UV3) in the character's space.</summary>
    private static Mesh PreparedMesh(Mesh source, Matrix4x4 toCharacter)
    {
        if (PreparedMeshes.TryGetValue((source, toCharacter), out Mesh mesh) && mesh != null) return mesh;
        mesh = Instantiate(source);
        mesh.name = source.name + " (shirt)";
        Vector3[] vertices = source.vertices;
        Vector3[] normals = source.normals;
        var positions = new List<Vector3>(vertices.Length);
        var directions = new List<Vector3>(vertices.Length);
        for (int i = 0; i < vertices.Length; i++)
        {
            positions.Add(toCharacter.MultiplyPoint3x4(vertices[i]));
            Vector3 normal = i < normals.Length ? toCharacter.MultiplyVector(normals[i]) : Vector3.forward;
            directions.Add(normal.sqrMagnitude > 0f ? normal.normalized : Vector3.forward);
        }
        mesh.SetUVs(2, positions);
        mesh.SetUVs(3, directions);
        PreparedMeshes[(source, toCharacter)] = mesh;
        return mesh;
    }

    // ---- Materials -------------------------------------------------------------------------------

    /// <summary>Applies the design again (e.g. after the theme changed its logos).</summary>
    public void Refresh()
    {
        if (parts.Count == 0) return;
        if (Design == null)
        {
            foreach (Part part in parts)
                if (part.Renderer != null) part.Renderer.sharedMaterials = part.Original;
            return;
        }
        PlayerCharacters settings = PlayerCharacters.Active;
        Shader shader = settings != null && settings.ShirtShader != null ? settings.ShirtShader
                        : Shader.Find("JoyConParty/Character Shirt");
        if (shader == null)
        {
            Debug.LogWarning("CharacterShirt: the 'JoyConParty/Character Shirt' shader is missing. Assign it in " +
                             "Resources/PlayerCharacters so builds include it.", this);
            return;
        }
        foreach (Part part in parts)
        {
            if (part.Renderer == null) continue;
            if (part.Material == null || part.Material.shader != shader)
            {
                if (part.Material != null) Destroy(part.Material);
                part.Material = new Material(shader) { name = "Shirt (" + name + ")" };
            }
            Material original = part.Original != null && part.Original.Length > 0 ? part.Original[0] : null;
            if (original != null && original.HasProperty(MainTexId))
            {
                part.Material.SetTexture(MainTexId, original.GetTexture(MainTexId));
                part.Material.SetTextureScale(MainTexId, original.GetTextureScale(MainTexId));
                part.Material.SetTextureOffset(MainTexId, original.GetTextureOffset(MainTexId));
            }
            Setup(part.Material, Design, PlayerIndex, settings);
            var materials = new Material[Mathf.Max(1, part.Original != null ? part.Original.Length : 1)];
            for (int i = 0; i < materials.Length; i++) materials[i] = part.Material;
            part.Renderer.sharedMaterials = materials;
        }
    }

    private void Setup(Material material, ShirtDesign design, int playerIndex, PlayerCharacters settings)
    {
        Color player = PlayerRoster.ColorOf(playerIndex);
        Color baseColor = design.playerColor == ShirtDesign.PlayerColorUse.Base ? player : design.baseColor;
        Color patternColor = design.playerColor == ShirtDesign.PlayerColorUse.Pattern ? player : design.patternColor;
        Color numberColor = design.playerColor == ShirtDesign.PlayerColorUse.Number ? player : design.numberColor;

        material.SetFloat(KeepOriginalId, design.keepOriginalShading);
        material.SetFloat(GlossinessId, design.smoothness);
        material.SetColor(BaseColorId, baseColor);
        material.SetColor(PatternColorId, patternColor);
        bool texture = design.pattern == ShirtDesign.Pattern.Texture && design.patternTexture != null;
        material.SetFloat(PatternId, design.pattern == ShirtDesign.Pattern.Texture && !texture ? 0f : (float)design.pattern);
        material.SetFloat(PatternScaleId, design.patternScale);
        material.SetFloat(PatternWidthId, design.stripeWidth);
        material.SetTexture(PatternTexId, texture ? design.patternTexture : Texture2D.whiteTexture);
        material.SetFloat(TintPatternTexId, design.tintPatternTexture ? 1f : 0f);

        float torso = Mathf.Max(0.1f, torsoTop - torsoBottom);
        float chestSide = design.chestLogoPosition == ShirtDesign.ChestPosition.Center ? 0f
                          : design.chestLogoPosition == ShirtDesign.ChestPosition.Left ? -1f : 1f; // Left = the character's left (-x).

        // Back: a logo across the shoulders, the number below it.
        bool backLogo = TryGetLogo(design.backLogo, design.backLogoThemeKey, out Texture backTexture, out Vector4 backUv, out float backAspect);
        float backHeight = design.backLogoSize * torso;
        float backWidth = Mathf.Min(backHeight * backAspect, halfWidth * 1.7f);
        if (backLogo) backHeight = backWidth / Mathf.Max(0.01f, backAspect);
        material.SetTexture(BackLogoTexId, backLogo ? backTexture : Texture2D.blackTexture);
        material.SetVector(BackLogoUvId, backUv);
        material.SetVector(BackLogoRectId, backLogo ? new Vector4(0f, torsoBottom + 0.86f * torso, backWidth, backHeight) : Vector4.zero);

        // Chest logo.
        bool chestLogo = TryGetLogo(design.chestLogo, design.chestLogoThemeKey, out Texture chestTexture, out Vector4 chestUv, out float chestAspect);
        float chestHeight = design.chestLogoSize * torso;
        float chestWidth = Mathf.Min(chestHeight * chestAspect, chestSide == 0f ? halfWidth * 1.4f : halfWidth * 0.8f);
        if (chestLogo) chestHeight = chestWidth / Mathf.Max(0.01f, chestAspect);
        float chestY = torsoBottom + 0.7f * torso;
        material.SetTexture(ChestLogoTexId, chestLogo ? chestTexture : Texture2D.blackTexture);
        material.SetVector(ChestLogoUvId, chestUv);
        material.SetVector(ChestLogoRectId, chestLogo ? new Vector4(chestSide * 0.45f * halfWidth, chestY, chestWidth, chestHeight) : Vector4.zero);

        // Number.
        material.SetColor(NumberColorId, numberColor);
        if (design.showNumber)
        {
            TMP_FontAsset font = settings != null ? settings.NumberFont : null;
            material.SetTexture(NumberTexId, NumberTexture(design.NumberFor(playerIndex), font));
            float numberHeight = design.numberSize * torso;
            float numberY = torsoBottom + (backLogo ? 0.48f : 0.55f) * torso;
            material.SetVector(NumberRectId, new Vector4(0f, numberY, numberHeight, numberHeight));
            float small = 0.17f * torso;
            Vector4 front = chestSide == 0f && chestLogo
                ? new Vector4(0f, torsoBottom + 0.42f * torso, small, small)
                : new Vector4((chestLogo ? -chestSide : 1f) * 0.45f * halfWidth, chestY, small, small);
            material.SetVector(FrontNumberRectId, design.numberOnChest ? front : Vector4.zero);
        }
        else
        {
            material.SetTexture(NumberTexId, Texture2D.blackTexture);
            material.SetVector(NumberRectId, Vector4.zero);
            material.SetVector(FrontNumberRectId, Vector4.zero);
        }
    }

    /// <summary>The logo image, or the theme's sprite for <paramref name="themeKey"/>, with its uv rect and width/height.</summary>
    private static bool TryGetLogo(Texture2D image, string themeKey, out Texture texture, out Vector4 uv, out float aspect)
    {
        texture = null;
        uv = new Vector4(1f, 1f, 0f, 0f);
        aspect = 1f;
        if (image != null)
        {
            texture = image;
            aspect = image.width / (float)Mathf.Max(1, image.height);
            return true;
        }
        GameTheme theme = GameTheme.Active;
        if (string.IsNullOrEmpty(themeKey) || theme == null || !theme.TryGetSprite(themeKey, out Sprite sprite) || sprite == null)
            return false;
        texture = sprite.texture;
        Rect rect = sprite.textureRect;
        float width = Mathf.Max(1, texture.width), height = Mathf.Max(1, texture.height);
        uv = new Vector4(rect.width / width, rect.height / height, rect.x / width, rect.y / height);
        aspect = rect.width / Mathf.Max(1f, rect.height);
        return true;
    }

    // ---- The number --------------------------------------------------------------------------------

    /// <summary>The number drawn white on transparent (only its alpha is used), made once per number and font.</summary>
    private static RenderTexture NumberTexture(int number, TMP_FontAsset font)
    {
        if (font == null) font = TMP_Settings.defaultFontAsset;
        if (NumberTextures.TryGetValue((number, font), out RenderTexture texture) && texture != null && texture.IsCreated())
            return texture;

        if (texture == null)
        {
            texture = new RenderTexture(NumberTextureSize, NumberTextureSize, 16, RenderTextureFormat.ARGB32)
            {
                name = "Shirt Number " + number,
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
            };
        }
        texture.Create();
        NumberTextures[(number, font)] = texture;

        // A text and a camera that exist only while this one picture is taken, far from everything.
        int layer = UnusedLayer();
        var origin = new Vector3(0f, -10000f, 0f);
        var textObject = new GameObject("(shirt number)") { hideFlags = HideFlags.HideAndDontSave, layer = layer };
        textObject.transform.position = origin;
        TextMeshPro text = textObject.AddComponent<TextMeshPro>();
        if (font != null) text.font = font;
        text.text = number.ToString();
        text.color = Color.white;
        text.fontStyle = FontStyles.Bold;
        text.alignment = TextAlignmentOptions.Center;
        text.enableWordWrapping = false;
        text.enableAutoSizing = true;
        text.fontSizeMin = 1f;
        text.fontSizeMax = 200f;
        text.rectTransform.sizeDelta = new Vector2(1.9f, 1.9f);
        text.ForceMeshUpdate();

        var cameraObject = new GameObject("(shirt number camera)") { hideFlags = HideFlags.HideAndDontSave };
        Camera camera = cameraObject.AddComponent<Camera>();
        camera.enabled = false;
        camera.orthographic = true;
        camera.orthographicSize = 1f;
        camera.aspect = 1f;
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = Color.clear;
        camera.cullingMask = 1 << layer;
        camera.nearClipPlane = 0.01f;
        camera.farClipPlane = 10f;
        camera.allowHDR = false;
        camera.allowMSAA = false;
        cameraObject.transform.SetPositionAndRotation(origin - Vector3.forward * 5f, Quaternion.identity);
        camera.targetTexture = texture;
        camera.Render();
        camera.targetTexture = null;

        DestroyImmediate(cameraObject);
        DestroyImmediate(textObject);
        return texture;
    }

    private static int UnusedLayer()
    {
        for (int layer = 31; layer >= 8; layer--)
            if (string.IsNullOrEmpty(LayerMask.LayerToName(layer))) return layer;
        return 31;
    }
}
