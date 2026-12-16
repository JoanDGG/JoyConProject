using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Tools > Theme > Brand Kit: turns a client's logos into a theme for the whole game. From a stacked
/// logo, a wide logo and two brand colours (read from the logos) it makes:
/// <list type="bullet">
/// <item>the stadium boards (the wide logo repeated on white, scrolling) and the big banner above the
/// central stand (the stacked logo on a white sign);</item>
/// <item>the logos of the title screen, the menu header and the HUD corner, on white plates;</item>
/// <item>the menu's background and highlight colours and the effects palette;</item>
/// <item>a phone with the logo on its screen that replaces the controllers in the players' hands.</item>
/// </list>
/// Everything goes in a "Generated" folder next to the logos and in Assets/Themes/&lt;Brand&gt;.asset;
/// running it again updates them. Switch back with Tools > Theme Studio (active theme).
/// </summary>
public sealed class BrandKitWindow : EditorWindow
{
    private const string ThemesFolder = "Assets/Themes";

    [SerializeField] private DefaultAsset brandFolder;
    [SerializeField] private string brandName = "";
    [SerializeField] private Texture2D stackedLogo;
    [SerializeField] private Texture2D wideLogo;
    [SerializeField] private Color primary = new Color(0.106f, 0.231f, 0.447f);
    [SerializeField] private Color accent = new Color(0.137f, 0.592f, 0.835f);
    [SerializeField] private GameObject phoneModel;
    [SerializeField] private GameTheme baseTheme;
    [SerializeField] private bool makeActive = true;
    [SerializeField] private bool addSlots = true;
    private Vector2 scroll;

    [MenuItem("Tools/Theme/Brand Kit")]
    private static void Open() => GetWindow<BrandKitWindow>("Brand Kit").minSize = new Vector2(420f, 520f);

    private void OnEnable()
    {
        if (baseTheme == null)
        {
            string path = BrandSlots.FindAsset("Default Theme t:GameTheme", ".asset");
            if (path != null) baseTheme = AssetDatabase.LoadAssetAtPath<GameTheme>(path);
        }
        if (phoneModel == null)
        {
            string path = BrandSlots.FindAsset("phone1k t:Prefab", ".prefab") ?? BrandSlots.FindAsset("phone t:Prefab", ".prefab");
            if (path != null) phoneModel = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        }
    }

    private void OnGUI()
    {
        scroll = EditorGUILayout.BeginScrollView(scroll);
        EditorGUILayout.HelpBox(
            "Makes a theme from a client's logos: stadium boards, the big banner, title/menu/HUD logos, " +
            "colours and a phone with the logo that replaces the controllers. Run it again to update.",
            MessageType.Info);

        EditorGUI.BeginChangeCheck();
        brandFolder = (DefaultAsset)EditorGUILayout.ObjectField(
            new GUIContent("Brand folder", "e.g. Assets/Art/Brands/Telcel: fills the fields below from its images."),
            brandFolder, typeof(DefaultAsset), false);
        if (EditorGUI.EndChangeCheck() && brandFolder != null) LoadFolder();

        brandName = EditorGUILayout.TextField("Brand name", brandName);
        stackedLogo = (Texture2D)EditorGUILayout.ObjectField(
            new GUIContent("Stacked logo", "The compact one (e.g. two rows): title screen, big banner, phone screen."),
            stackedLogo, typeof(Texture2D), false);
        wideLogo = (Texture2D)EditorGUILayout.ObjectField(
            new GUIContent("Wide logo", "The long one (one row): stadium boards, menu header and HUD."),
            wideLogo, typeof(Texture2D), false);

        EditorGUILayout.Space();
        primary = EditorGUILayout.ColorField(new GUIContent("Primary colour", "Dark brand colour: backgrounds."), primary);
        accent = EditorGUILayout.ColorField(new GUIContent("Accent colour", "Bright brand colour: highlights, stripes, effects."), accent);
        using (new EditorGUI.DisabledScope(stackedLogo == null && wideLogo == null))
            if (GUILayout.Button("Read colours from the logos")) DetectColors();

        EditorGUILayout.Space();
        phoneModel = (GameObject)EditorGUILayout.ObjectField(
            new GUIContent("Phone model", "Its screen material (name with 'Screen') gets the logo. Empty = keep the controllers."),
            phoneModel, typeof(GameObject), false);
        baseTheme = (GameTheme)EditorGUILayout.ObjectField(
            new GUIContent("Base theme", "Everything the brand doesn't change (fonts, music...) comes from it."),
            baseTheme, typeof(GameTheme), false);
        makeActive = EditorGUILayout.Toggle(new GUIContent("Make it the active theme"), makeActive);
        addSlots = EditorGUILayout.Toggle(new GUIContent("Add brand slots",
            "Logo places in the main menu and tennis HUD, and the phone slot in the hands (only if missing)."), addSlots);

        EditorGUILayout.Space();
        using (new EditorGUI.DisabledScope(string.IsNullOrWhiteSpace(brandName) || (stackedLogo == null && wideLogo == null)))
            if (GUILayout.Button("Create / Update Brand Theme", GUILayout.Height(34f))) Create();
        EditorGUILayout.EndScrollView();
    }

    // ---- Inputs --------------------------------------------------------------------------------------

    private void LoadFolder()
    {
        string folder = AssetDatabase.GetAssetPath(brandFolder);
        if (!AssetDatabase.IsValidFolder(folder)) return;
        brandName = Path.GetFileName(folder);
        Texture2D widest = null, tallest = null;
        foreach (string guid in AssetDatabase.FindAssets("t:Texture2D", new[] { folder }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            if (path.Contains("/Generated/")) continue;
            var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (texture == null || texture.height == 0) continue;
            float aspect = (float)texture.width / texture.height;
            if (widest == null || aspect > (float)widest.width / widest.height) widest = texture;
            if (tallest == null || aspect < (float)tallest.width / tallest.height) tallest = texture;
        }
        wideLogo = widest;
        stackedLogo = tallest;
        DetectColors();
    }

    /// <summary>The two most common saturated colours of the logos: the darker is the primary, the brighter the accent.</summary>
    private void DetectColors()
    {
        var counts = new Dictionary<int, int>();
        var sums = new Dictionary<int, Vector3>();
        foreach (Texture2D logo in new[] { stackedLogo, wideLogo })
        {
            if (logo == null) continue;
            Texture2D readable = Readable(logo);
            Color32[] pixels = readable.GetPixels32();
            DestroyImmediate(readable);
            for (int i = 0; i < pixels.Length; i += 2)
            {
                Color32 p = pixels[i];
                if (p.a < 200) continue;
                int max = Mathf.Max(p.r, Mathf.Max(p.g, p.b)), min = Mathf.Min(p.r, Mathf.Min(p.g, p.b));
                if (max - min < 40) continue; // greys, black, white
                int key = (p.r >> 4) << 8 | (p.g >> 4) << 4 | (p.b >> 4);
                counts.TryGetValue(key, out int count);
                counts[key] = count + 1;
                sums.TryGetValue(key, out Vector3 sum);
                sums[key] = sum + new Vector3(p.r, p.g, p.b);
            }
        }
        var keys = new List<int>(counts.Keys);
        keys.Sort((a, b) => counts[b].CompareTo(counts[a]));
        var found = new List<Color>();
        foreach (int key in keys)
        {
            Vector3 average = sums[key] / counts[key] / 255f;
            var color = new Color(average.x, average.y, average.z);
            bool distinct = true;
            foreach (Color other in found)
                if (Mathf.Abs(other.r - color.r) + Mathf.Abs(other.g - color.g) + Mathf.Abs(other.b - color.b) < 0.25f) distinct = false;
            if (distinct) found.Add(color);
            if (found.Count == 2) break;
        }
        if (found.Count == 0) return;
        if (found.Count == 1) found.Add(Color.Lerp(found[0], Color.white, 0.35f));
        bool firstDarker = Luminance(found[0]) <= Luminance(found[1]);
        primary = firstDarker ? found[0] : found[1];
        accent = firstDarker ? found[1] : found[0];
    }

    private static float Luminance(Color c) => 0.2126f * c.r + 0.7152f * c.g + 0.0722f * c.b;

    // ---- Create ------------------------------------------------------------------------------------

    private void Create()
    {
        Texture2D stacked = stackedLogo != null ? stackedLogo : wideLogo;
        Texture2D wide = wideLogo != null ? wideLogo : stackedLogo;
        string logoFolder = Path.GetDirectoryName(AssetDatabase.GetAssetPath(stacked)).Replace('\\', '/');
        string folder = logoFolder + "/Generated";
        EnsureFolder(folder);
        EnsureFolder(ThemesFolder);
        string safeName = string.Join("_", brandName.Trim().Split(Path.GetInvalidFileNameChars()));
        Color dark = Color.Lerp(primary, Color.black, 0.55f);
        var report = new List<string>();

        try
        {
            EditorUtility.DisplayProgressBar("Brand Kit", "Stadium boards", 0.1f);
            Texture2D stackedReadable = Readable(stacked);
            Texture2D wideReadable = Readable(wide);

            Texture2D board = SavePng(BuildBoard(wideReadable), $"{folder}/{safeName} Board.png", TextureWrapMode.Repeat);
            EditorUtility.DisplayProgressBar("Brand Kit", "Big banner", 0.3f);
            Texture2D banner = SavePng(BuildBigBanner(stackedReadable), $"{folder}/{safeName} Big Banner.png", TextureWrapMode.Clamp);

            GameObject phone = null;
            if (phoneModel != null)
            {
                EditorUtility.DisplayProgressBar("Brand Kit", "Phone", 0.5f);
                phone = BuildPhone(stackedReadable, folder, safeName, report);
            }
            DestroyImmediate(stackedReadable);
            DestroyImmediate(wideReadable);

            EditorUtility.DisplayProgressBar("Brand Kit", "Theme", 0.8f);
            Sprite stackedSprite = SpriteOf(stacked);
            Sprite wideSprite = SpriteOf(wide);

            string themePath = $"{ThemesFolder}/{safeName}.asset";
            GameTheme theme = AssetDatabase.LoadAssetAtPath<GameTheme>(themePath);
            if (theme == null)
            {
                theme = CreateInstance<GameTheme>();
                AssetDatabase.CreateAsset(theme, themePath);
            }
            Undo.RecordObject(theme, "Brand Kit");
            theme.description = $"Marca {brandName}: logos en el título, el menú, el marcador y las gradas, sus colores " +
                                "y un teléfono con su logo en lugar de los mandos. Lo demás se hereda del tema base. " +
                                "Hecho con Tools > Theme > Brand Kit.";
            if (baseTheme != theme) theme.baseTheme = baseTheme;
            SetColor(theme, "Accent", accent);
            SetColor(theme, "Primary", primary);
            SetColor(theme, "Dark", dark);
            SetColor(theme, "Menu/Background", dark);
            SetColor(theme, "Menu/Highlight", Color.Lerp(accent, Color.white, 0.15f));
            SetColor(theme, "Logo/Plate", Color.white);
            SetTexture(theme, "Banner", board);
            SetTexture(theme, "TopBanner", banner);
            SetSprite(theme, "UI/Logo", stackedSprite);
            SetSprite(theme, "UI/LogoWide", wideSprite);
            if (phone != null) SetModel(theme, "Hands/Model", phone);
            EditorUtility.SetDirty(theme);
            AssetDatabase.SaveAssets();
            report.Insert(0, $"Theme: {themePath}");
            report.Add($"Generated images in {folder}");

            if (makeActive)
            {
                ThemeSettings settings = ThemeSettings.Load();
                if (settings != null)
                {
                    Undo.RecordObject(settings, "Brand Kit");
                    settings.activeTheme = theme;
                    EditorUtility.SetDirty(settings);
                    AssetDatabase.SaveAssets();
                    GameTheme.ReloadActive();
                    report.Add("It is now the active theme.");
                }
                else report.Add("No Resources/ThemeSettings: pick the theme in Tools > Theme Studio.");
            }

            if (addSlots)
            {
                EditorUtility.DisplayProgressBar("Brand Kit", "Brand slots", 0.9f);
                string slots = BrandSlots.InstallAll();
                if (!string.IsNullOrEmpty(slots)) report.Add(slots);
            }
            Selection.activeObject = theme;
        }
        finally
        {
            EditorUtility.ClearProgressBar();
        }
        EditorUtility.DisplayDialog("Brand Kit", string.Join("\n", report), "OK");
    }

    // ---- Images -------------------------------------------------------------------------------------

    /// <summary>One tile of the stadium boards: the wide logo on white with an accent stripe. Repeats along the board.</summary>
    private Texture2D BuildBoard(Texture2D logo)
    {
        const int height = 256;
        int stripe = 22;
        float logoHeight = height * 0.6f;
        float logoWidth = logoHeight * logo.width / logo.height;
        int width = Mathf.Clamp(Mathf.RoundToInt(logoWidth + height * 0.8f), height, 4096);
        if (logoWidth > width - height * 0.4f)
        {
            logoWidth = width - height * 0.4f;
            logoHeight = logoWidth * logo.height / logo.width;
        }
        var canvas = new PixelCanvas(width, height, Color.white);
        canvas.Fill(0, 0, width, stripe, accent);
        canvas.Fill(0, height - 6, width, 6, primary);
        canvas.Draw(logo, (width - logoWidth) * 0.5f, stripe + (height - 6 - stripe - logoHeight) * 0.5f, logoWidth, logoHeight);
        return canvas.ToTexture();
    }

    /// <summary>The big sign above the central stand: the stacked logo on white, an accent stripe at the bottom.</summary>
    private Texture2D BuildBigBanner(Texture2D logo)
    {
        float logoHeight = 560f;
        float logoWidth = logoHeight * logo.width / logo.height;
        if (logoWidth > 1700f)
        {
            logoWidth = 1700f;
            logoHeight = logoWidth * logo.height / logo.width;
        }
        float pad = logoHeight * 0.2f;
        int stripe = Mathf.RoundToInt(logoHeight * 0.08f);
        int width = Mathf.RoundToInt(logoWidth + pad * 2f);
        int height = Mathf.RoundToInt(logoHeight + pad * 2f + stripe);
        var canvas = new PixelCanvas(width, height, Color.white);
        canvas.Fill(0, 0, width, stripe, accent);
        canvas.Draw(logo, pad, stripe + pad, logoWidth, logoHeight);
        return canvas.ToTexture();
    }

    /// <summary>What the phone's screen shows, at (x, y) from its bottom-left in screen heights.</summary>
    private Color ScreenPixel(Texture2D logo, float x, float y, float aspect)
    {
        // A light app screen: status bar, the logo, and a button.
        Color color = Color.Lerp(Color.Lerp(Color.white, accent, 0.25f), Color.white, Mathf.SmoothStep(0f, 1f, y));
        if (y > 0.955f) return primary;
        float logoWidth = aspect * 0.8f;
        float logoHeight = logoWidth * logo.height / logo.width;
        float u = (x - (aspect - logoWidth) * 0.5f) / logoWidth;
        float v = (y - (0.6f - logoHeight * 0.5f)) / logoHeight;
        if (u >= 0f && u <= 1f && v >= 0f && v <= 1f)
        {
            Color ink = logo.GetPixelBilinear(u, v);
            color = Color.Lerp(color, new Color(ink.r, ink.g, ink.b, 1f), ink.a);
        }
        // A rounded button.
        float buttonWidth = aspect * 0.62f, buttonHeight = 0.065f, buttonY = 0.18f;
        float radius = buttonHeight * 0.5f;
        float dx = Mathf.Max(0f, Mathf.Abs(x - aspect * 0.5f) - (buttonWidth * 0.5f - radius));
        float dy = y - buttonY;
        if (dx * dx + dy * dy <= radius * radius) color = accent;
        return color;
    }

    // ---- Phone ---------------------------------------------------------------------------------------

    /// <summary>
    /// A copy of the phone model, turned and scaled to the hand-model convention (top +Y, screen +Z,
    /// centered, 1 unit long) with the logo on its screen. Saved as "&lt;Brand&gt; Phone.prefab".
    /// </summary>
    private GameObject BuildPhone(Texture2D logo, string folder, string safeName, List<string> report)
    {
        Scene preview = EditorSceneManager.NewPreviewScene();
        try
        {
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(phoneModel, preview);
            if (PrefabUtility.IsPartOfPrefabInstance(instance))
                PrefabUtility.UnpackPrefabInstance(instance, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            instance.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);

            var vertices = new List<Vector3>();
            Renderer screen = null;
            int screenSubmesh = -1;
            foreach (Renderer renderer in instance.GetComponentsInChildren<Renderer>(true))
            {
                Mesh mesh = MeshOf(renderer);
                if (mesh == null) continue;
                Matrix4x4 toRoot = instance.transform.worldToLocalMatrix * renderer.transform.localToWorldMatrix;
                foreach (Vector3 vertex in mesh.vertices) vertices.Add(toRoot.MultiplyPoint3x4(vertex));
                Material[] materials = renderer.sharedMaterials;
                for (int i = 0; i < materials.Length && i < mesh.subMeshCount && screen == null; i++)
                    if (materials[i] != null && materials[i].name.IndexOf("screen", System.StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        screen = renderer;
                        screenSubmesh = i;
                    }
            }
            if (vertices.Count == 0)
            {
                report.Add("The phone model has no meshes: skipped.");
                return null;
            }

            // The screen's facing (front) and its up (the texture's up), in the model's space.
            Vector3 front, up;
            var screenPoints = new List<Vector3>();
            var screenUvs = new List<Vector2>();
            if (screen != null)
            {
                Mesh mesh = MeshOf(screen);
                Matrix4x4 toRoot = instance.transform.worldToLocalMatrix * screen.transform.localToWorldMatrix;
                Vector3[] meshVertices = mesh.vertices, normals = mesh.normals;
                Vector2[] uvs = mesh.uv;
                var used = new HashSet<int>(mesh.GetTriangles(screenSubmesh));
                Vector3 normalSum = Vector3.zero;
                foreach (int index in used)
                {
                    screenPoints.Add(toRoot.MultiplyPoint3x4(meshVertices[index]));
                    screenUvs.Add(index < uvs.Length ? uvs[index] : Vector2.zero);
                    if (index < normals.Length) normalSum += toRoot.MultiplyVector(normals[index]).normalized;
                }
                front = normalSum.sqrMagnitude > 1e-8f ? normalSum.normalized : Vector3.forward;
                // Up = the direction in which the texture's V grows, fitted by least squares on the screen's
                // plane. (A plain correlation would lean toward wherever vertices crowd, e.g. a camera hole.)
                Vector3 axisA = Vector3.Cross(front, Mathf.Abs(front.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
                Vector3 axisB = Vector3.Cross(front, axisA);
                var planePoints = new List<Vector2>(screenPoints.Count);
                var vValues = new float[screenPoints.Count];
                for (int i = 0; i < screenPoints.Count; i++)
                {
                    planePoints.Add(new Vector2(Vector3.Dot(screenPoints[i], axisA), Vector3.Dot(screenPoints[i], axisB)));
                    vValues[i] = screenUvs[i].y;
                }
                up = FitAffine(planePoints, vValues, out Vector3 gradient)
                    ? axisA * gradient.x + axisB * gradient.y
                    : Vector3.zero;
                if (up.sqrMagnitude < 1e-10f) up = LongestAxis(vertices, front);
                up.Normalize();
            }
            else
            {
                report.Add("No material with 'Screen' in its name on the phone: no logo on the screen.");
                Bounds bounds = BoundsOf(vertices);
                front = SmallestAxis(bounds);
                up = LongestAxis(vertices, front);
            }
            Vector3 right = Vector3.Cross(up, -front);

            // Size and center along the phone's own axes.
            Vector3 min = Vector3.one * float.MaxValue, max = Vector3.one * float.MinValue;
            foreach (Vector3 vertex in vertices)
            {
                var local = new Vector3(Vector3.Dot(vertex, right), Vector3.Dot(vertex, up), Vector3.Dot(vertex, front));
                min = Vector3.Min(min, local);
                max = Vector3.Max(max, local);
            }
            Vector3 middle = (min + max) * 0.5f;
            Vector3 center = right * middle.x + up * middle.y + front * middle.z;
            float length = Mathf.Max(0.0001f, max.y - min.y);

            if (screen != null)
            {
                Material screenMaterial = BuildScreenMaterial(screen.sharedMaterials[screenSubmesh], logo, screenPoints,
                    screenUvs, right, up, folder, safeName);
                Material[] materials = screen.sharedMaterials;
                materials[screenSubmesh] = screenMaterial;
                screen.sharedMaterials = materials;
            }
            foreach (Collider collider in instance.GetComponentsInChildren<Collider>(true)) DestroyImmediate(collider);

            var root = new GameObject($"{brandName} Phone");
            SceneManager.MoveGameObjectToScene(root, preview);
            instance.name = "Model";
            instance.transform.SetParent(root.transform, false);
            Quaternion toConvention = Quaternion.Inverse(Quaternion.LookRotation(front, up));
            instance.transform.localRotation = toConvention;
            instance.transform.localScale = Vector3.one / length;
            instance.transform.localPosition = -(toConvention * center) / length;

            string path = $"{folder}/{safeName} Phone.prefab";
            int kept = KeepAddedParts(AssetDatabase.LoadAssetAtPath<GameObject>(path), root.transform, instance.transform);
            if (kept > 0) report.Add($"Kept {kept} object(s) you added to the phone (e.g. a screen Canvas).");
            GameObject saved = PrefabUtility.SaveAsPrefabAsset(root, path);
            report.Add($"Phone: {path}");
            return saved;
        }
        finally
        {
            EditorSceneManager.ClosePreviewScene(preview);
        }
    }

    /// <summary>
    /// Objects added by hand to an earlier phone prefab (under its root or its Model, e.g. a Canvas that
    /// shows the screen) are copied into the new one, at the same place. Returns how many.
    /// </summary>
    private static int KeepAddedParts(GameObject previous, Transform newRoot, Transform newModel)
    {
        if (previous == null) return 0;
        int kept = 0;
        Transform previousModel = previous.transform.Find("Model");
        foreach (Transform child in previous.transform)
            if (child != previousModel && newRoot.Find(child.name) == null) { Copy(child, newRoot); kept++; }
        if (previousModel != null)
            foreach (Transform child in previousModel)
                if (newModel.Find(child.name) == null) { Copy(child, newModel); kept++; }
        return kept;
    }

    private static void Copy(Transform source, Transform parent)
    {
        GameObject copy = Instantiate(source.gameObject, parent, false);
        copy.name = source.name;
        copy.transform.localPosition = source.localPosition;
        copy.transform.localRotation = source.localRotation;
        copy.transform.localScale = source.localScale;
    }

    /// <summary>A copy of the screen material with the branded screen painted where the screen's UVs point, glowing a little.</summary>
    private Material BuildScreenMaterial(Material original, Texture2D logo, List<Vector3> points, List<Vector2> uvs,
        Vector3 right, Vector3 up, string folder, string safeName)
    {
        Texture originalTexture = original != null ? original.mainTexture : null;
        int size = originalTexture != null ? Mathf.Clamp(Mathf.Max(originalTexture.width, originalTexture.height), 256, 2048) : 1024;

        // Screen coordinates (across, up) of each vertex, and the affine map from UV to them.
        var xs = new float[points.Count];
        var ys = new float[points.Count];
        float minX = float.MaxValue, maxX = float.MinValue, minY = float.MaxValue, maxY = float.MinValue;
        Vector2 minUv = Vector2.one * float.MaxValue, maxUv = Vector2.one * float.MinValue;
        for (int i = 0; i < points.Count; i++)
        {
            xs[i] = Vector3.Dot(points[i], right);
            ys[i] = Vector3.Dot(points[i], up);
            minX = Mathf.Min(minX, xs[i]); maxX = Mathf.Max(maxX, xs[i]);
            minY = Mathf.Min(minY, ys[i]); maxY = Mathf.Max(maxY, ys[i]);
            minUv = Vector2.Min(minUv, uvs[i]); maxUv = Vector2.Max(maxUv, uvs[i]);
        }
        bool fitted = FitAffine(uvs, xs, out Vector3 mapX) & FitAffine(uvs, ys, out Vector3 mapY);
        float screenWidth = Mathf.Max(1e-5f, maxX - minX), screenHeight = Mathf.Max(1e-5f, maxY - minY);
        float aspect = screenWidth / screenHeight;

        var canvas = new PixelCanvas(size, size, new Color(0.04f, 0.05f, 0.07f));
        int x0 = Mathf.Clamp(Mathf.FloorToInt(minUv.x * size) - 3, 0, size - 1), x1 = Mathf.Clamp(Mathf.CeilToInt(maxUv.x * size) + 3, 0, size - 1);
        int y0 = Mathf.Clamp(Mathf.FloorToInt(minUv.y * size) - 3, 0, size - 1), y1 = Mathf.Clamp(Mathf.CeilToInt(maxUv.y * size) + 3, 0, size - 1);
        for (int py = y0; py <= y1; py++)
            for (int px = x0; px <= x1; px++)
            {
                float u = (px + 0.5f) / size, v = (py + 0.5f) / size;
                float sx, sy;
                if (fitted)
                {
                    sx = (mapX.x * u + mapX.y * v + mapX.z - minX) / screenHeight;
                    sy = (mapY.x * u + mapY.y * v + mapY.z - minY) / screenHeight;
                }
                else
                {
                    sx = Mathf.InverseLerp(minUv.x, maxUv.x, u) * aspect;
                    sy = Mathf.InverseLerp(minUv.y, maxUv.y, v);
                }
                canvas.Set(px, py, ScreenPixel(logo, Mathf.Clamp(sx, 0f, aspect), Mathf.Clamp01(sy), aspect));
            }
        Texture2D texture = SavePng(canvas.ToTexture(), $"{folder}/{safeName} Phone Screen.png", TextureWrapMode.Clamp);

        string path = $"{folder}/{safeName} Phone Screen.mat";
        Material material = original != null ? new Material(original) : new Material(Shader.Find("Standard"));
        material.name = $"{brandName} Phone Screen";
        material.mainTexture = texture;
        material.color = Color.white;
        if (material.HasProperty("_EmissionMap"))
        {
            material.EnableKeyword("_EMISSION");
            material.SetTexture("_EmissionMap", texture);
            material.SetColor("_EmissionColor", Color.white * 0.75f);
            material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
        }
        Material existing = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (existing != null)
        {
            EditorUtility.CopySerialized(material, existing);
            DestroyImmediate(material);
            EditorUtility.SetDirty(existing);
            return existing;
        }
        AssetDatabase.CreateAsset(material, path);
        return material;
    }

    /// <summary>Least squares for value ≈ a·u + b·v + c over 2D points (u, v). False when the points don't span an area.</summary>
    private static bool FitAffine(List<Vector2> uvs, float[] values, out Vector3 coefficients)
    {
        double suu = 0, suv = 0, su = 0, svv = 0, sv = 0, n = uvs.Count, sxu = 0, sxv = 0, sx = 0;
        for (int i = 0; i < uvs.Count; i++)
        {
            double u = uvs[i].x, v = uvs[i].y, x = values[i];
            suu += u * u; suv += u * v; su += u; svv += v * v; sv += v;
            sxu += x * u; sxv += x * v; sx += x;
        }
        // | suu suv su | |a|   |sxu|
        // | suv svv sv | |b| = |sxv|
        // | su  sv  n  | |c|   |sx |
        double det = suu * (svv * n - sv * sv) - suv * (suv * n - sv * su) + su * (suv * sv - svv * su);
        coefficients = Vector3.zero;
        if (System.Math.Abs(det) < 1e-12) return false;
        double a = (sxu * (svv * n - sv * sv) - suv * (sxv * n - sv * sx) + su * (sxv * sv - svv * sx)) / det;
        double b = (suu * (sxv * n - sx * sv) - sxu * (suv * n - sv * su) + su * (suv * sx - sxv * su)) / det;
        double c = (suu * (svv * sx - sv * sxv) - suv * (suv * sx - sv * sxu) + su * (suv * sxv - svv * sxu)) / det;
        coefficients = new Vector3((float)a, (float)b, (float)c);
        return true;
    }

    private static Mesh MeshOf(Renderer renderer)
    {
        if (renderer is SkinnedMeshRenderer skinned) return skinned.sharedMesh;
        return renderer.TryGetComponent(out MeshFilter filter) ? filter.sharedMesh : null;
    }

    private static Bounds BoundsOf(List<Vector3> points)
    {
        var bounds = new Bounds(points[0], Vector3.zero);
        foreach (Vector3 point in points) bounds.Encapsulate(point);
        return bounds;
    }

    private static Vector3 SmallestAxis(Bounds bounds)
    {
        Vector3 size = bounds.size;
        if (size.x <= size.y && size.x <= size.z) return Vector3.right;
        return size.y <= size.z ? Vector3.up : Vector3.forward;
    }

    /// <summary>The longest axis of the points' box that is not along <paramref name="not"/>.</summary>
    private static Vector3 LongestAxis(List<Vector3> points, Vector3 not)
    {
        Bounds bounds = BoundsOf(points);
        Vector3 best = Vector3.up;
        float bestSize = -1f;
        foreach (Vector3 axis in new[] { Vector3.right, Vector3.up, Vector3.forward })
        {
            if (Mathf.Abs(Vector3.Dot(axis, not)) > 0.7f) continue;
            float size = Vector3.Dot(bounds.size, axis);
            if (size > bestSize) { bestSize = size; best = axis; }
        }
        return best;
    }

    // ---- Assets --------------------------------------------------------------------------------------

    /// <summary>A CPU copy of any texture (imported textures are usually not readable).</summary>
    private static Texture2D Readable(Texture2D source)
    {
        RenderTexture target = RenderTexture.GetTemporary(source.width, source.height, 0, RenderTextureFormat.ARGB32,
            RenderTextureReadWrite.sRGB);
        Graphics.Blit(source, target);
        RenderTexture previous = RenderTexture.active;
        RenderTexture.active = target;
        var copy = new Texture2D(source.width, source.height, TextureFormat.RGBA32, false, false);
        copy.ReadPixels(new Rect(0, 0, source.width, source.height), 0, 0);
        copy.Apply();
        RenderTexture.active = previous;
        RenderTexture.ReleaseTemporary(target);
        return copy;
    }

    private static Texture2D SavePng(Texture2D texture, string path, TextureWrapMode wrap)
    {
        File.WriteAllBytes(path, texture.EncodeToPNG());
        DestroyImmediate(texture);
        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
        var importer = (TextureImporter)AssetImporter.GetAtPath(path);
        importer.textureType = TextureImporterType.Default;
        importer.sRGBTexture = true;
        importer.alphaIsTransparency = true;
        importer.npotScale = TextureImporterNPOTScale.None;
        importer.mipmapEnabled = true;
        importer.wrapMode = wrap;
        importer.anisoLevel = 8;
        importer.maxTextureSize = 4096;
        importer.textureCompression = TextureImporterCompression.CompressedHQ;
        importer.SaveAndReimport();
        return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }

    /// <summary>The logo as a UI sprite (its importer is switched to Sprite if needed).</summary>
    private static Sprite SpriteOf(Texture2D texture)
    {
        string path = AssetDatabase.GetAssetPath(texture);
        var importer = AssetImporter.GetAtPath(path) as TextureImporter;
        if (importer != null && importer.textureType != TextureImporterType.Sprite)
        {
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.alphaIsTransparency = true;
            importer.SaveAndReimport();
        }
        return AssetDatabase.LoadAssetAtPath<Sprite>(path);
    }

    private static void SetColor(GameTheme theme, string key, Color color)
    {
        GameTheme.ColorEntry entry = theme.colors.Find(e => e.key == key);
        if (entry == null) theme.colors.Add(entry = new GameTheme.ColorEntry { key = key });
        entry.color = color;
    }

    private static void SetTexture(GameTheme theme, string key, Texture2D texture)
    {
        if (texture == null) return;
        GameTheme.TextureEntry entry = theme.textures.Find(e => e.key == key);
        if (entry == null) theme.textures.Add(entry = new GameTheme.TextureEntry { key = key });
        entry.texture = texture;
    }

    private static void SetSprite(GameTheme theme, string key, Sprite sprite)
    {
        if (sprite == null) return;
        GameTheme.SpriteEntry entry = theme.sprites.Find(e => e.key == key);
        if (entry == null) theme.sprites.Add(entry = new GameTheme.SpriteEntry { key = key });
        entry.sprite = sprite;
    }

    private static void SetModel(GameTheme theme, string key, GameObject prefab)
    {
        GameTheme.ModelEntry entry = theme.models.Find(e => e.key == key);
        if (entry == null) theme.models.Add(entry = new GameTheme.ModelEntry { key = key });
        entry.prefab = prefab;
    }

    private static void EnsureFolder(string folder)
    {
        if (AssetDatabase.IsValidFolder(folder)) return;
        string parent = Path.GetDirectoryName(folder).Replace('\\', '/');
        EnsureFolder(parent);
        AssetDatabase.CreateFolder(parent, Path.GetFileName(folder));
    }

    /// <summary>A simple RGBA image to paint into (origin bottom-left, like textures).</summary>
    private sealed class PixelCanvas
    {
        private readonly int width, height;
        private readonly Color[] pixels;

        public PixelCanvas(int width, int height, Color background)
        {
            this.width = width;
            this.height = height;
            pixels = new Color[width * height];
            for (int i = 0; i < pixels.Length; i++) pixels[i] = background;
        }

        public void Set(int x, int y, Color color)
        {
            if (x >= 0 && y >= 0 && x < width && y < height) pixels[y * width + x] = color;
        }

        public void Fill(int x, int y, int w, int h, Color color)
        {
            for (int py = Mathf.Max(0, y); py < Mathf.Min(height, y + h); py++)
                for (int px = Mathf.Max(0, x); px < Mathf.Min(width, x + w); px++)
                    pixels[py * width + px] = color;
        }

        /// <summary>Paints an image (with its transparency) into a rectangle, smoothly scaled.</summary>
        public void Draw(Texture2D image, float x, float y, float w, float h)
        {
            int fromX = Mathf.Max(0, Mathf.FloorToInt(x)), toX = Mathf.Min(width, Mathf.CeilToInt(x + w));
            int fromY = Mathf.Max(0, Mathf.FloorToInt(y)), toY = Mathf.Min(height, Mathf.CeilToInt(y + h));
            for (int py = fromY; py < toY; py++)
                for (int px = fromX; px < toX; px++)
                {
                    float u = (px + 0.5f - x) / w, v = (py + 0.5f - y) / h;
                    if (u < 0f || u > 1f || v < 0f || v > 1f) continue;
                    Color ink = image.GetPixelBilinear(u, v);
                    int index = py * width + px;
                    Color under = pixels[index];
                    pixels[index] = new Color(
                        Mathf.Lerp(under.r, ink.r, ink.a), Mathf.Lerp(under.g, ink.g, ink.a),
                        Mathf.Lerp(under.b, ink.b, ink.a), Mathf.Max(under.a, ink.a));
                }
        }

        public Texture2D ToTexture()
        {
            var texture = new Texture2D(width, height, TextureFormat.RGBA32, false, false);
            texture.SetPixels(pixels);
            texture.Apply();
            return texture;
        }
    }
}
