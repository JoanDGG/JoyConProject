using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Stadium crowd for any minigame: editable stand sections with advertising banners, spectators drawn in
/// GPU-instanced batches for every camera (split screen included). Themes swap the banners
/// (<see cref="SetBannerMaterial"/>) and the big top banners with a logo (<see cref="SetTopBannerImage"/>).
/// </summary>
[DisallowMultipleComponent]
public sealed class StadiumCrowdRenderer : MonoBehaviour
{
    private const int MaxInstancesPerBatch = 1023;
    private static readonly int CrowdColorId = Shader.PropertyToID("_CrowdColor");
    private static readonly int CrowdDataId = Shader.PropertyToID("_CrowdData");
    private static readonly int ColorId = Shader.PropertyToID("_Color");
    private static readonly int MainTexId = Shader.PropertyToID("_MainTex");
    private static readonly int[] BoxFaces =
    {
        0, 2, 1, 0, 3, 2, 4, 5, 6, 4, 6, 7, 0, 1, 5, 0, 5, 4,
        3, 7, 6, 3, 6, 2, 0, 4, 7, 0, 7, 3, 1, 2, 6, 1, 6, 5
    };

    [Serializable]
    private sealed class CrowdSection
    {
        [Tooltip("Editor label only.")]
        public string sectionName = "Sección";
        [Tooltip("Local position of the center of this section's front row. Its local +Z points toward the back of the stands.")]
        public Vector3 localPosition;
        [Tooltip("Local rotation for the section. The spectators and banner face toward local -Z.")]
        public Vector3 localEulerAngles;
        [Min(1)] public int rows = 4;
        [Min(1)] public int seatsPerRow = 12;
        [Range(0f, 1f)] public float occupancy = 0.88f;
        [Min(1f)] public float width = 7f;
        [Min(0.1f)] public float rowDepth = 0.8f;
        [Min(0f)] public float rowRise = 0.38f;
        [Min(0f)] public float seatHeight = 0.12f;
        [Min(0f)] public float seatJitter = 0.08f;

        [Header("Advertising banner")]
        public bool showBanner;
        [Tooltip("Width <= 0 uses the section width.")]
        [Min(0f)] public float bannerWidth;
        [Min(0.1f)] public float bannerHeight = 0.72f;
        public float bannerBottom = 0.08f;
        [Min(0f)] public float bannerFrontOffset = 0.08f;
        [Tooltip("Assign a material with a brand image/texture, such as Unlit/Texture. Leave empty to use the banner color.")]
        public Material bannerMaterial;
        public Color bannerColor = new Color(0.08f, 0.2f, 0.42f, 1f);

        [Header("Top banner (big logo above the stand)")]
        [Tooltip("A big banner above the back row, on a board with two posts: for the game's logo or a poster.")]
        public bool showTopBanner;
        [Tooltip("The logo or poster. Transparent PNGs work: the board shows behind. Themes can replace it (key 'TopBanner').")]
        public Texture2D topBannerImage;
        [Tooltip("Optional: draw the image with this material instead (it uses its own texture).")]
        public Material topBannerMaterial;
        [Tooltip("Multiplies the image (white = its true colours). Without an image, the banner is this color.")]
        public Color topBannerTint = Color.white;
        [Tooltip("Height of the image in meters (0 = 2 m).")]
        [Min(0f)] public float topBannerHeight = 2f;
        [Tooltip("Width in meters. 0 = from the image's proportions (70% of the section without an image). " +
                 "Never wider than the stand: a wider one shrinks, keeping its proportions.")]
        [Min(0f)] public float topBannerWidth;
        [Tooltip("Meters between the back row's heads and the bottom of the banner.")]
        public float topBannerLift = 0.4f;
        [Tooltip("Meters behind the back row.")]
        public float topBannerBackOffset = 0.25f;
        [Tooltip("Degrees the top leans toward the court, so it reads better from below.")]
        [Range(-30f, 30f)] public float topBannerTilt = 8f;
        [Tooltip("Board behind the image and two posts down to the ground (posts in the stand color).")]
        public bool topBannerFrame = true;
        [Tooltip("Border of the board around the image, in meters.")]
        [Min(0f)] public float topBannerBorder = 0.15f;
        public Color topBannerBoardColor = new Color(0.05f, 0.08f, 0.13f, 1f);
    }

    private struct BannerDraw
    {
        public Matrix4x4 localMatrix;
        public Material material;
        public Color color;
        public Texture texture;
    }

    [Header("Sections")]
    [Tooltip("Add, remove, move and rotate sections independently. Section transforms are local to this object.")]
    [SerializeField] private List<CrowdSection> sections = new List<CrowdSection>
    {
        new CrowdSection
        {
            sectionName = "Grada izquierda", localPosition = new Vector3(-6.4f, 0f, 9.4f),
            localEulerAngles = new Vector3(0f, -18f, 0f), rows = 4, seatsPerRow = 10, width = 6.5f,
            showBanner = true, bannerColor = new Color(0.08f, 0.25f, 0.56f, 1f)
        },
        new CrowdSection
        {
            sectionName = "Grada central", localPosition = new Vector3(0f, 0f, 9.4f),
            rows = 4, seatsPerRow = 12, width = 7f,
            showBanner = true, bannerColor = new Color(0.55f, 0.08f, 0.08f, 1f)
        },
        new CrowdSection
        {
            sectionName = "Grada derecha", localPosition = new Vector3(6.4f, 0f, 9.4f),
            localEulerAngles = new Vector3(0f, 18f, 0f), rows = 4, seatsPerRow = 10, width = 6.5f,
            showBanner = true, bannerColor = new Color(0.72f, 0.42f, 0.06f, 1f)
        }
    };

    [Header("Shared appearance")]
    [Tooltip("Optional static mesh with its origin at the feet and forward facing +Z. Skinned meshes are not required.")]
    [SerializeField] private Mesh spectatorMesh;
    [Tooltip("Use the Crowd/Instanced Spectator shader for per-spectator colors and procedural idle motion.")]
    [SerializeField] private Material spectatorMaterial;
    [SerializeField] private Color[] outfitPalette =
    {
        new Color(0.16f, 0.34f, 0.72f), new Color(0.82f, 0.22f, 0.2f),
        new Color(0.93f, 0.69f, 0.18f), new Color(0.18f, 0.56f, 0.39f),
        new Color(0.78f, 0.78f, 0.8f), new Color(0.43f, 0.24f, 0.58f)
    };
    [SerializeField, Min(0.01f)] private float spectatorScale = 0.78f;
    [SerializeField, Range(0f, 0.5f)] private float scaleVariation = 0.12f;
    [SerializeField, Range(0f, 0.25f)] private float idleSway = 0.035f;
    [SerializeField, Min(0f)] private float idleFrequency = 1.8f;
    [SerializeField] private int randomSeed = 1979;
    [SerializeField] private bool castShadows;

    [Header("Stand structure")]
    [SerializeField] private bool generateStands = true;
    [Tooltip("Fill every row of the stands down to the ground (this object's Y = 0), so sections raised with their " +
             "Local Position Y stand on a solid stepped base instead of floating. Off: thin platforms per row.")]
    [SerializeField] private bool solidStands = true;
    [SerializeField] private Color standColor = new Color(0.12f, 0.16f, 0.21f);
    [SerializeField] private Material standMaterial;
    [Tooltip("A third-person camera sees through the stands and their banners (dithered) where they stand between it " +
             "and its player, like the spectators. Not used with a Stand Material of your own.")]
    [SerializeField] private bool seeThroughStands = true;
    [Tooltip("Shader for that (Crowd/See-Through Unlit). Assigned so builds include it.")]
    [SerializeField] private Shader seeThroughShader;

    private readonly List<Matrix4x4> instanceMatrices = new List<Matrix4x4>();
    private readonly List<Vector4> instanceColors = new List<Vector4>();
    private readonly List<Vector4> instanceAnimation = new List<Vector4>();
    private readonly List<BannerDraw> bannerDraws = new List<BannerDraw>();
    private readonly Matrix4x4[] batchMatrices = new Matrix4x4[MaxInstancesPerBatch];
    private readonly Vector4[] batchColors = new Vector4[MaxInstancesPerBatch];
    private readonly Vector4[] batchAnimation = new Vector4[MaxInstancesPerBatch];
    private readonly Plane[] cameraPlanes = new Plane[6];
    private MaterialPropertyBlock propertyBlock;

    private Mesh generatedSpectatorMesh;
    private Mesh generatedStandMesh;
    private Mesh generatedBannerMesh;
    private Material generatedCrowdMaterial;
    private Material generatedStandMaterial;
    private Material generatedBannerMaterial;
    // Top banner images: unlit, with transparency, seen from both sides.
    private Material generatedImageMaterial;
    private Bounds localCrowdBounds;
    private int layoutSignature;

    public int SpectatorCount => instanceMatrices.Count;
    public int SectionCount => sections != null ? sections.Count : 0;

    /// <summary>Whether this section draws an advertising banner.</summary>
    public bool ShowsBanner(int section) =>
        sections != null && section >= 0 && section < sections.Count && sections[section] != null && sections[section].showBanner;

    /// <summary>Replaces a section's banner material (used by themes). White tint so the image shows true colours.</summary>
    public void SetBannerMaterial(int section, Material material)
    {
        if (sections == null || section < 0 || section >= sections.Count || sections[section] == null) return;
        sections[section].bannerMaterial = material;
        sections[section].bannerColor = Color.white;
    }

    /// <summary>Height of a section's advertising banner, in meters (0 if there is no such section).</summary>
    public float BannerHeight(int section) =>
        sections != null && section >= 0 && section < sections.Count && sections[section] != null
            ? Mathf.Max(0.1f, sections[section].bannerHeight) : 0f;

    /// <summary>Width ÷ height of a section's advertising banner (1 if there is no such section).</summary>
    public float BannerAspect(int section)
    {
        if (sections == null || section < 0 || section >= sections.Count || sections[section] == null) return 1f;
        CrowdSection s = sections[section];
        float width = s.bannerWidth > 0f ? s.bannerWidth : Mathf.Max(1f, s.width);
        return width / Mathf.Max(0.1f, s.bannerHeight);
    }

    /// <summary>Whether this section draws the big top banner.</summary>
    public bool ShowsTopBanner(int section) =>
        sections != null && section >= 0 && section < sections.Count && sections[section] != null && sections[section].showTopBanner;

    /// <summary>Replaces a section's top banner image (used by themes), shown in its true colours.</summary>
    public void SetTopBannerImage(int section, Texture2D image)
    {
        if (sections == null || section < 0 || section >= sections.Count || sections[section] == null) return;
        sections[section].topBannerImage = image;
        sections[section].topBannerMaterial = null;
        sections[section].topBannerTint = Color.white;
        RebuildLayout();
    }

    private void Awake()
    {
        propertyBlock = new MaterialPropertyBlock();
        EnsureResources();
        RebuildLayout();
    }

    private void OnValidate()
    {
        spectatorScale = Mathf.Max(0.01f, spectatorScale);
        if (sections != null)
        {
            for (int i = 0; i < sections.Count; i++)
            {
                CrowdSection section = sections[i];
                if (section == null) continue;
                section.rows = Mathf.Max(1, section.rows);
                section.seatsPerRow = Mathf.Max(1, section.seatsPerRow);
                section.width = Mathf.Max(1f, section.width);
                section.rowDepth = Mathf.Max(0.1f, section.rowDepth);
                section.bannerHeight = Mathf.Max(0.1f, section.bannerHeight);
            }
        }

        if (Application.isPlaying)
            RebuildLayout();
    }

    private void LateUpdate()
    {
        int currentSignature = CalculateLayoutSignature();
        if (currentSignature != layoutSignature)
            RebuildLayout();

        // Every enabled camera that sees this layer gets the crowd: one per player in split screen
        // (Camera.main alone would leave the other halves of the screen without spectators).
        int cameraCount = Camera.allCamerasCount;
        if (cameraBuffer.Length < cameraCount)
            cameraBuffer = new Camera[cameraCount * 2];
        cameraCount = Camera.GetAllCameras(cameraBuffer);
        Bounds worldBounds = TransformBounds(localCrowdBounds, transform.localToWorldMatrix);
        int layerMask = 1 << gameObject.layer;
        for (int i = 0; i < cameraCount; i++)
        {
            Camera camera = cameraBuffer[i];
            cameraBuffer[i] = null;
            if (camera == null || (camera.cullingMask & layerMask) == 0)
                continue;

            GeometryUtility.CalculateFrustumPlanes(camera, cameraPlanes);
            if (!GeometryUtility.TestPlanesAABB(cameraPlanes, worldBounds))
                continue;

            if (instanceMatrices.Count > 0 && spectatorMesh != null && spectatorMaterial != null)
                DrawSpectators(camera);
            DrawStandsAndBanners(camera);
        }
    }

    private static Camera[] cameraBuffer = new Camera[8];

    [ContextMenu("Regenerate Crowd")]
    public void RebuildLayout()
    {
        EnsureResources();
        instanceMatrices.Clear();
        instanceColors.Clear();
        instanceAnimation.Clear();
        bannerDraws.Clear();

        System.Random random = new System.Random(randomSeed);
        Color[] palette = outfitPalette != null && outfitPalette.Length > 0
            ? outfitPalette
            : new[] { Color.white };
        Bounds combinedBounds = new Bounds(Vector3.zero, Vector3.zero);
        bool boundsInitialized = false;

        if (sections != null)
        {
            for (int sectionIndex = 0; sectionIndex < sections.Count; sectionIndex++)
            {
                CrowdSection section = sections[sectionIndex];
                if (section == null) continue;

                int sectionRows = Mathf.Max(1, section.rows);
                int seats = Mathf.Max(1, section.seatsPerRow);
                float width = Mathf.Max(1f, section.width);
                float rowDepth = Mathf.Max(0.1f, section.rowDepth);
                float rowRise = Mathf.Max(0f, section.rowRise);
                float spacing = seats > 1 ? width / (seats - 1) : 0f;
                Quaternion sectionRotation = Quaternion.Euler(section.localEulerAngles);
                Matrix4x4 sectionMatrix = Matrix4x4.TRS(section.localPosition, sectionRotation, Vector3.one);

                for (int row = 0; row < sectionRows; row++)
                {
                    for (int seat = 0; seat < seats; seat++)
                    {
                        if (Next01(random) > Mathf.Clamp01(section.occupancy))
                            continue;

                        float x = (seat - (seats - 1) * 0.5f) * spacing;
                        x += Range(random, -section.seatJitter, section.seatJitter);
                        float z = row * rowDepth + Range(random, -section.seatJitter, section.seatJitter);
                        float y = section.seatHeight + row * rowRise;
                        Vector3 localPosition = new Vector3(x, y, z);
                        Vector3 towardCourt = new Vector3(-x * 0.035f, 0f, -1f);
                        Quaternion localRotation = sectionRotation
                            * Quaternion.LookRotation(towardCourt, Vector3.up)
                            * Quaternion.Euler(0f, Range(random, -7f, 7f), 0f);
                        float scale = spectatorScale * (1f + Range(random, -scaleVariation, scaleVariation));
                        Matrix4x4 characterMatrix = Matrix4x4.TRS(
                            sectionMatrix.MultiplyPoint3x4(localPosition), localRotation, Vector3.one * scale);
                        instanceMatrices.Add(transform.localToWorldMatrix * characterMatrix);

                        Color color = palette[random.Next(palette.Length)];
                        instanceColors.Add(new Vector4(color.r, color.g, color.b, color.a));
                        instanceAnimation.Add(new Vector4(Next01(random) * 6.28318f,
                            Range(random, 0.65f, 1.35f), idleSway, idleFrequency));
                    }
                }

                AddSectionBounds(ref combinedBounds, ref boundsInitialized, section, sectionMatrix);
                if (section.showBanner && generatedBannerMesh != null)
                {
                    float bannerWidth = section.bannerWidth > 0f ? section.bannerWidth : width;
                    Vector3 bannerPosition = new Vector3(0f,
                        section.bannerBottom + section.bannerHeight * 0.5f,
                        -section.bannerFrontOffset);
                    Matrix4x4 bannerLocal = sectionMatrix
                        * Matrix4x4.TRS(bannerPosition, Quaternion.identity,
                            new Vector3(bannerWidth, section.bannerHeight, 1f));
                    Material bannerMat = section.bannerMaterial != null
                        ? section.bannerMaterial
                        : generatedBannerMaterial;
                    bannerDraws.Add(new BannerDraw
                    {
                        localMatrix = bannerLocal,
                        material = bannerMat,
                        color = section.bannerColor
                    });
                }
                if (section.showTopBanner && generatedBannerMesh != null)
                    AddTopBannerDraws(section, sectionMatrix);
            }
        }

        if (generateStands)
            BuildStands();
        if (!boundsInitialized)
            combinedBounds = new Bounds(Vector3.zero, Vector3.one * 2f);
        localCrowdBounds = combinedBounds;
        layoutSignature = CalculateLayoutSignature();
    }

    // ---- Top banner ------------------------------------------------------------------------------

    /// <summary>
    /// Where a section's top banner goes, in the section's space: the image's center, its lean and size
    /// (the image only; the board adds the border around it).
    /// </summary>
    private void GetTopBannerLayout(CrowdSection section, out Vector3 center, out Quaternion rotation, out Vector2 size)
    {
        int rows = Mathf.Max(1, section.rows);
        float standWidth = Mathf.Max(1f, section.width) + 0.8f;
        float height = section.topBannerHeight > 0f ? section.topBannerHeight : 2f;
        float width = section.topBannerWidth;
        if (width <= 0f)
        {
            Texture image = TopBannerTexture(section);
            width = image != null && image.height > 0
                ? height * image.width / image.height
                : Mathf.Max(1f, section.width) * 0.7f;
        }
        // Too wide for the stand: shrink, keeping the proportions.
        float maxWidth = standWidth - 2f * Mathf.Max(0f, section.topBannerBorder);
        if (width > maxWidth && maxWidth > 0.5f)
        {
            height *= maxWidth / width;
            width = maxWidth;
        }
        size = new Vector2(width, height);

        float backRowSeat = section.seatHeight + (rows - 1) * Mathf.Max(0f, section.rowRise);
        float bottom = backRowSeat + SpectatorHeight() + section.topBannerLift;
        float z = (rows - 1) * Mathf.Max(0.1f, section.rowDepth) + Mathf.Max(0.1f, section.rowDepth) * 0.5f
                  + section.topBannerBackOffset;
        rotation = Quaternion.Euler(-section.topBannerTilt, 0f, 0f);
        // Leaning moves the bottom edge: keep it at the chosen height.
        center = new Vector3(0f, bottom, z) + rotation * new Vector3(0f, height * 0.5f + section.topBannerBorder, 0f);
    }

    private static Texture TopBannerTexture(CrowdSection section)
    {
        if (section.topBannerMaterial != null)
            return section.topBannerMaterial.HasProperty(MainTexId) ? section.topBannerMaterial.GetTexture(MainTexId) : null;
        return section.topBannerImage;
    }

    /// <summary>How tall the spectators are, roughly (the tallest of them).</summary>
    private float SpectatorHeight()
    {
        float meshHeight = spectatorMesh != null ? spectatorMesh.bounds.max.y : 1.8f;
        return Mathf.Max(0.5f, meshHeight * spectatorScale * (1f + scaleVariation));
    }

    private void AddTopBannerDraws(CrowdSection section, Matrix4x4 sectionMatrix)
    {
        GetTopBannerLayout(section, out Vector3 center, out Quaternion rotation, out Vector2 size);
        float border = Mathf.Max(0f, section.topBannerBorder);
        if (section.topBannerFrame && generatedBannerMaterial != null)
        {
            // The board, just in front of the frame box (which is part of the stands mesh).
            bannerDraws.Add(new BannerDraw
            {
                localMatrix = sectionMatrix * Matrix4x4.TRS(center + rotation * new Vector3(0f, 0f, -0.005f), rotation,
                    new Vector3(size.x + 2f * border, size.y + 2f * border, 1f)),
                material = generatedBannerMaterial,
                color = section.topBannerBoardColor,
            });
        }

        Material material = section.topBannerMaterial;
        Texture texture = null;
        Color color = section.topBannerTint.a > 0f ? section.topBannerTint : Color.white;
        if (material == null && section.topBannerImage != null && generatedImageMaterial != null)
        {
            material = generatedImageMaterial;
            texture = section.topBannerImage;
        }
        // No image: a plain banner in the tint color.
        if (material == null) material = generatedBannerMaterial;
        bannerDraws.Add(new BannerDraw
        {
            localMatrix = sectionMatrix * Matrix4x4.TRS(center + rotation * new Vector3(0f, 0f, -0.02f), rotation,
                new Vector3(size.x, size.y, 1f)),
            material = material,
            color = color,
            texture = texture,
        });
    }

    /// <summary>The frame box behind the board and its two posts down to the ground, in section space.</summary>
    private void AddTopBannerFrame(List<Vector3> vertices, List<int> triangles, CrowdSection section, Matrix4x4 sectionMatrix)
    {
        GetTopBannerLayout(section, out Vector3 center, out Quaternion rotation, out Vector2 size);
        float border = Mathf.Max(0f, section.topBannerBorder);
        const float thickness = 0.12f;
        const float postWidth = 0.16f;

        int start = vertices.Count;
        AddBox(vertices, triangles, Vector3.zero,
            new Vector3(size.x + 2f * border + 0.08f, size.y + 2f * border + 0.08f, thickness));
        Matrix4x4 frameMatrix = sectionMatrix * Matrix4x4.TRS(center + rotation * new Vector3(0f, 0f, thickness * 0.5f),
            rotation, Vector3.one);
        for (int vertex = start; vertex < vertices.Count; vertex++)
            vertices[vertex] = frameMatrix.MultiplyPoint3x4(vertices[vertex]);

        // Posts from the ground (this object's Y = 0) to the middle of the board, behind it.
        float ground = -section.localPosition.y;
        Vector3 back = center + rotation * new Vector3(0f, 0f, thickness + postWidth * 0.5f);
        float top = back.y;
        for (int side = -1; side <= 1; side += 2)
        {
            start = vertices.Count;
            float x = side * (size.x * 0.5f + border) * 0.7f;
            AddBox(vertices, triangles, new Vector3(x, (ground + top) * 0.5f, back.z),
                new Vector3(postWidth, Mathf.Max(0.1f, top - ground), postWidth));
            for (int vertex = start; vertex < vertices.Count; vertex++)
                vertices[vertex] = sectionMatrix.MultiplyPoint3x4(vertices[vertex]);
        }
    }

    private void OnDrawGizmosSelected()
    {
        if (sections == null) return;
        // The top banners, so they can be placed without entering Play mode.
        Gizmos.color = new Color(1f, 0.85f, 0.2f, 0.9f);
        foreach (CrowdSection section in sections)
        {
            if (section == null || !section.showTopBanner) continue;
            GetTopBannerLayout(section, out Vector3 center, out Quaternion rotation, out Vector2 size);
            Matrix4x4 sectionMatrix = Matrix4x4.TRS(section.localPosition, Quaternion.Euler(section.localEulerAngles), Vector3.one);
            Gizmos.matrix = transform.localToWorldMatrix * sectionMatrix * Matrix4x4.TRS(center, rotation, Vector3.one);
            Gizmos.DrawWireCube(Vector3.zero, new Vector3(size.x, size.y, 0.02f));
            Gizmos.DrawLine(new Vector3(-size.x * 0.5f, -size.y * 0.5f, 0f), new Vector3(size.x * 0.5f, size.y * 0.5f, 0f));
        }
        Gizmos.matrix = Matrix4x4.identity;
    }

    private void DrawSpectators(Camera camera)
    {
        ShadowCastingMode shadows = castShadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
        if (!SystemInfo.supportsInstancing || !spectatorMaterial.enableInstancing)
        {
            for (int i = 0; i < instanceMatrices.Count; i++)
            {
                propertyBlock.Clear();
                propertyBlock.SetColor(CrowdColorId, instanceColors[i]);
                propertyBlock.SetVector(CrowdDataId, instanceAnimation[i]);
                Graphics.DrawMesh(spectatorMesh, instanceMatrices[i], spectatorMaterial, gameObject.layer,
                    camera, 0, propertyBlock, shadows, false);
            }
            return;
        }

        int start = 0;
        while (start < instanceMatrices.Count)
        {
            int count = Mathf.Min(MaxInstancesPerBatch, instanceMatrices.Count - start);
            for (int i = 0; i < count; i++)
            {
                batchMatrices[i] = instanceMatrices[start + i];
                batchColors[i] = instanceColors[start + i];
                batchAnimation[i] = instanceAnimation[start + i];
            }

            propertyBlock.Clear();
            propertyBlock.SetVectorArray(CrowdColorId, batchColors);
            propertyBlock.SetVectorArray(CrowdDataId, batchAnimation);
            Graphics.DrawMeshInstanced(spectatorMesh, 0, spectatorMaterial, batchMatrices, count,
                propertyBlock, shadows, false, gameObject.layer, camera);
            start += count;
        }
    }

    private void DrawStandsAndBanners(Camera camera)
    {
        if (generateStands && generatedStandMesh != null && generatedStandMesh.vertexCount > 0)
        {
            Material material = standMaterial != null ? standMaterial : generatedStandMaterial;
            if (material != null)
            {
                propertyBlock.Clear();
                propertyBlock.SetColor(ColorId, standColor);
                Graphics.DrawMesh(generatedStandMesh, transform.localToWorldMatrix, material, gameObject.layer,
                    camera, 0, propertyBlock, ShadowCastingMode.Off, false);
            }
        }

        for (int i = 0; i < bannerDraws.Count; i++)
        {
            BannerDraw banner = bannerDraws[i];
            if (banner.material == null) continue;
            propertyBlock.Clear();
            propertyBlock.SetColor(ColorId, banner.color);
            if (banner.texture != null) propertyBlock.SetTexture(MainTexId, banner.texture);
            Graphics.DrawMesh(generatedBannerMesh, transform.localToWorldMatrix * banner.localMatrix,
                banner.material, gameObject.layer, camera, 0, propertyBlock, ShadowCastingMode.Off, false);
        }
    }

    private void EnsureResources()
    {
        if (spectatorMesh == null)
        {
            if (generatedSpectatorMesh == null)
                generatedSpectatorMesh = CreateFallbackSpectatorMesh();
            spectatorMesh = generatedSpectatorMesh;
        }

        if (spectatorMaterial == null)
        {
            Shader shader = Shader.Find("Crowd/Instanced Spectator");
            if (shader != null)
            {
                generatedCrowdMaterial = new Material(shader) { enableInstancing = true };
                spectatorMaterial = generatedCrowdMaterial;
            }
        }

        if (generateStands && standMaterial == null && generatedStandMaterial == null)
        {
            Shader shader = StandShader();
            if (shader != null)
                generatedStandMaterial = new Material(shader) { color = standColor };
        }
        else if (generatedStandMaterial != null)
        {
            generatedStandMaterial.color = standColor;
        }

        if (generatedBannerMesh == null)
            generatedBannerMesh = CreateBannerMesh();
        if (generatedBannerMaterial == null)
        {
            Shader shader = StandShader();
            if (shader != null)
                generatedBannerMaterial = new Material(shader);
        }
        if (generatedImageMaterial == null)
        {
            Shader shader = Shader.Find("Sprites/Default") ?? Shader.Find("Unlit/Transparent");
            if (shader != null)
                generatedImageMaterial = new Material(shader) { name = "Generated Stadium Top Banner" };
        }
    }

    /// <summary>The see-through shader for stands and banners (or plain Unlit/Color).</summary>
    private Shader StandShader()
    {
        Shader seeThrough = seeThroughShader != null ? seeThroughShader : Shader.Find("Crowd/See-Through Unlit");
        return seeThroughStands && seeThrough != null && seeThrough.isSupported ? seeThrough : Shader.Find("Unlit/Color");
    }

    private void BuildStands()
    {
        if (generatedStandMesh == null)
        {
            generatedStandMesh = new Mesh { name = "Generated Stadium Stands" };
            generatedStandMesh.MarkDynamic();
        }

        List<Vector3> vertices = new List<Vector3>();
        List<int> triangles = new List<int>();
        if (sections != null)
        {
            for (int sectionIndex = 0; sectionIndex < sections.Count; sectionIndex++)
            {
                CrowdSection section = sections[sectionIndex];
                if (section == null) continue;
                Matrix4x4 sectionMatrix = Matrix4x4.TRS(section.localPosition,
                    Quaternion.Euler(section.localEulerAngles), Vector3.one);
                float width = Mathf.Max(1f, section.width) + 0.8f;
                int rows = Mathf.Max(1, section.rows);
                for (int row = 0; row < rows; row++)
                {
                    // Platform: 0.16 m thick, its top just under the row's seats.
                    float top = row * section.rowRise + 0.02f;
                    float bottom = top - 0.16f;
                    // Solid: down to the ground, which is -Y of the section in its own space.
                    if (solidStands) bottom = Mathf.Min(bottom, -section.localPosition.y);
                    float z = row * section.rowDepth;
                    int vertexStart = vertices.Count;
                    AddBox(vertices, triangles, new Vector3(0f, (top + bottom) * 0.5f, z),
                        new Vector3(width, top - bottom, section.rowDepth + 0.08f));
                    for (int vertex = vertexStart; vertex < vertices.Count; vertex++)
                        vertices[vertex] = sectionMatrix.MultiplyPoint3x4(vertices[vertex]);
                }
                if (section.showTopBanner && section.topBannerFrame)
                    AddTopBannerFrame(vertices, triangles, section, sectionMatrix);
            }
        }

        generatedStandMesh.Clear();
        if (vertices.Count == 0) return;
        generatedStandMesh.SetVertices(vertices);
        generatedStandMesh.SetTriangles(triangles, 0);
        generatedStandMesh.RecalculateNormals();
        generatedStandMesh.RecalculateBounds();
    }

    private void AddSectionBounds(ref Bounds combined, ref bool initialized,
        CrowdSection section, Matrix4x4 sectionMatrix)
    {
        int rows = Mathf.Max(1, section.rows);
        float depth = rows * Mathf.Max(0.1f, section.rowDepth);
        float height = rows * Mathf.Max(0f, section.rowRise);
        float width = Mathf.Max(1f, section.width);
        // From the ground (solid base or banner below a raised section) to the top row's heads.
        float bottom = Mathf.Min(-1f, -section.localPosition.y + section.bannerBottom - 0.1f,
            solidStands ? -section.localPosition.y - 0.1f : -1f);
        float topY = height + 1f + section.seatHeight;
        if (section.showTopBanner)
        {
            GetTopBannerLayout(section, out Vector3 bannerCenter, out _, out Vector2 bannerSize);
            topY = Mathf.Max(topY, bannerCenter.y + bannerSize.y * 0.5f + section.topBannerBorder + 0.2f);
        }
        Bounds local = new Bounds(new Vector3(0f, (bottom + topY) * 0.5f, depth * 0.5f),
            new Vector3(width + 2f, topY - bottom, depth + 3f));
        Bounds sectionBounds = TransformBounds(local, sectionMatrix);
        if (!initialized)
        {
            combined = sectionBounds;
            initialized = true;
        }
        else
            combined.Encapsulate(sectionBounds);
    }

    private static void AddBox(List<Vector3> vertices, List<int> triangles, Vector3 center, Vector3 size)
    {
        int first = vertices.Count;
        Vector3 h = size * 0.5f;
        vertices.Add(center + new Vector3(-h.x, -h.y, -h.z));
        vertices.Add(center + new Vector3(h.x, -h.y, -h.z));
        vertices.Add(center + new Vector3(h.x, h.y, -h.z));
        vertices.Add(center + new Vector3(-h.x, h.y, -h.z));
        vertices.Add(center + new Vector3(-h.x, -h.y, h.z));
        vertices.Add(center + new Vector3(h.x, -h.y, h.z));
        vertices.Add(center + new Vector3(h.x, h.y, h.z));
        vertices.Add(center + new Vector3(-h.x, h.y, h.z));
        for (int i = 0; i < BoxFaces.Length; i++) triangles.Add(first + BoxFaces[i]);
    }

    private static Mesh CreateBannerMesh()
    {
        Mesh mesh = new Mesh { name = "Generated Stadium Advertising Banner" };
        mesh.vertices = new[]
        {
            new Vector3(-0.5f, -0.5f, 0f), new Vector3(0.5f, -0.5f, 0f),
            new Vector3(0.5f, 0.5f, 0f), new Vector3(-0.5f, 0.5f, 0f)
        };
        mesh.uv = new[] { new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(0f, 1f) };
        // White vertex colors: the top banner image shader (Sprites/Default) multiplies by them.
        mesh.colors = new[] { Color.white, Color.white, Color.white, Color.white };
        mesh.triangles = new[] { 0, 2, 1, 0, 3, 2 };
        mesh.RecalculateNormals();
        return mesh;
    }

    private static Mesh CreateFallbackSpectatorMesh()
    {
        Mesh sphere = CreateSphereMesh(8, 6);
        CombineInstance[] parts = new CombineInstance[2];
        parts[0] = new CombineInstance
        {
            mesh = sphere,
            transform = Matrix4x4.TRS(new Vector3(0f, 0.29f, 0f), Quaternion.identity,
                new Vector3(0.23f, 0.42f, 0.17f))
        };
        parts[1] = new CombineInstance
        {
            mesh = sphere,
            transform = Matrix4x4.TRS(new Vector3(0f, 0.68f, 0f), Quaternion.identity,
                new Vector3(0.16f, 0.16f, 0.16f))
        };
        Mesh combined = new Mesh { name = "Generated Low-poly Spectator" };
        combined.CombineMeshes(parts, true, true);
        combined.RecalculateBounds();
        DestroyRuntimeObject(sphere);
        return combined;
    }

    private static Mesh CreateSphereMesh(int longitudeSegments, int latitudeSegments)
    {
        List<Vector3> vertices = new List<Vector3>();
        List<int> triangles = new List<int>();
        for (int lat = 0; lat <= latitudeSegments; lat++)
        {
            float theta = Mathf.PI * lat / latitudeSegments;
            float sinTheta = Mathf.Sin(theta);
            float cosTheta = Mathf.Cos(theta);
            for (int lon = 0; lon <= longitudeSegments; lon++)
            {
                float phi = 2f * Mathf.PI * lon / longitudeSegments;
                vertices.Add(new Vector3(Mathf.Cos(phi) * sinTheta, cosTheta, Mathf.Sin(phi) * sinTheta));
            }
        }

        for (int lat = 0; lat < latitudeSegments; lat++)
        {
            for (int lon = 0; lon < longitudeSegments; lon++)
            {
                int current = lat * (longitudeSegments + 1) + lon;
                int next = current + longitudeSegments + 1;
                triangles.Add(current); triangles.Add(next); triangles.Add(current + 1);
                triangles.Add(current + 1); triangles.Add(next); triangles.Add(next + 1);
            }
        }

        Mesh mesh = new Mesh { name = "Temporary Low-poly Sphere" };
        mesh.SetVertices(vertices);
        mesh.SetTriangles(triangles, 0);
        mesh.RecalculateNormals();
        return mesh;
    }

    private int CalculateLayoutSignature()
    {
        unchecked
        {
            int hash = randomSeed;
            hash = hash * 397 ^ spectatorScale.GetHashCode();
            hash = hash * 397 ^ scaleVariation.GetHashCode();
            hash = hash * 397 ^ idleSway.GetHashCode();
            hash = hash * 397 ^ idleFrequency.GetHashCode();
            hash = hash * 397 ^ (generateStands ? 1 : 0);
            hash = hash * 397 ^ (solidStands ? 1 : 0);
            hash = hash * 397 ^ standColor.GetHashCode();
            hash = hash * 397 ^ (standMaterial != null ? standMaterial.GetInstanceID() : 0);
            hash = hash * 397 ^ (spectatorMesh != null ? spectatorMesh.GetInstanceID() : 0);
            hash = hash * 397 ^ (spectatorMaterial != null ? spectatorMaterial.GetInstanceID() : 0);
            hash = hash * 397 ^ (sections != null ? sections.Count : 0);
            if (sections == null) return hash;
            if (outfitPalette != null)
            {
                for (int i = 0; i < outfitPalette.Length; i++)
                    hash = hash * 397 ^ outfitPalette[i].GetHashCode();
            }
            for (int i = 0; i < sections.Count; i++)
            {
                CrowdSection section = sections[i];
                if (section == null) { hash = hash * 397; continue; }
                hash = hash * 397 ^ (section.sectionName != null ? section.sectionName.GetHashCode() : 0);
                hash = hash * 397 ^ section.localPosition.GetHashCode();
                hash = hash * 397 ^ section.localEulerAngles.GetHashCode();
                hash = hash * 397 ^ section.rows;
                hash = hash * 397 ^ section.seatsPerRow;
                hash = hash * 397 ^ section.occupancy.GetHashCode();
                hash = hash * 397 ^ section.width.GetHashCode();
                hash = hash * 397 ^ section.rowDepth.GetHashCode();
                hash = hash * 397 ^ section.rowRise.GetHashCode();
                hash = hash * 397 ^ section.seatHeight.GetHashCode();
                hash = hash * 397 ^ section.seatJitter.GetHashCode();
                hash = hash * 397 ^ section.showBanner.GetHashCode();
                hash = hash * 397 ^ section.bannerWidth.GetHashCode();
                hash = hash * 397 ^ section.bannerHeight.GetHashCode();
                hash = hash * 397 ^ section.bannerBottom.GetHashCode();
                hash = hash * 397 ^ section.bannerFrontOffset.GetHashCode();
                hash = hash * 397 ^ section.bannerColor.GetHashCode();
                hash = hash * 397 ^ (section.bannerMaterial != null ? section.bannerMaterial.GetInstanceID() : 0);
                hash = hash * 397 ^ section.showTopBanner.GetHashCode();
                hash = hash * 397 ^ (section.topBannerImage != null ? section.topBannerImage.GetInstanceID() : 0);
                hash = hash * 397 ^ (section.topBannerMaterial != null ? section.topBannerMaterial.GetInstanceID() : 0);
                hash = hash * 397 ^ section.topBannerTint.GetHashCode();
                hash = hash * 397 ^ section.topBannerHeight.GetHashCode();
                hash = hash * 397 ^ section.topBannerWidth.GetHashCode();
                hash = hash * 397 ^ section.topBannerLift.GetHashCode();
                hash = hash * 397 ^ section.topBannerBackOffset.GetHashCode();
                hash = hash * 397 ^ section.topBannerTilt.GetHashCode();
                hash = hash * 397 ^ section.topBannerFrame.GetHashCode();
                hash = hash * 397 ^ section.topBannerBorder.GetHashCode();
                hash = hash * 397 ^ section.topBannerBoardColor.GetHashCode();
            }
            return hash;
        }
    }

    private static float Next01(System.Random random) => (float)random.NextDouble();
    private static float Range(System.Random random, float min, float max) => min + Next01(random) * (max - min);

    private static Bounds TransformBounds(Bounds localBounds, Matrix4x4 matrix)
    {
        Vector3 center = matrix.MultiplyPoint3x4(localBounds.center);
        Vector3 extents = localBounds.extents;
        Vector3 axisX = matrix.MultiplyVector(new Vector3(extents.x, 0f, 0f));
        Vector3 axisY = matrix.MultiplyVector(new Vector3(0f, extents.y, 0f));
        Vector3 axisZ = matrix.MultiplyVector(new Vector3(0f, 0f, extents.z));
        extents.x = Mathf.Abs(axisX.x) + Mathf.Abs(axisY.x) + Mathf.Abs(axisZ.x);
        extents.y = Mathf.Abs(axisX.y) + Mathf.Abs(axisY.y) + Mathf.Abs(axisZ.y);
        extents.z = Mathf.Abs(axisX.z) + Mathf.Abs(axisY.z) + Mathf.Abs(axisZ.z);
        return new Bounds(center, extents * 2f);
    }

    private void OnDestroy()
    {
        DestroyRuntimeObject(generatedSpectatorMesh);
        DestroyRuntimeObject(generatedStandMesh);
        DestroyRuntimeObject(generatedBannerMesh);
        DestroyRuntimeObject(generatedCrowdMaterial);
        DestroyRuntimeObject(generatedStandMaterial);
        DestroyRuntimeObject(generatedBannerMaterial);
        DestroyRuntimeObject(generatedImageMaterial);
    }

    private static void DestroyRuntimeObject(UnityEngine.Object value)
    {
        if (value == null) return;
        if (Application.isPlaying) Destroy(value);
        else DestroyImmediate(value);
    }
}
