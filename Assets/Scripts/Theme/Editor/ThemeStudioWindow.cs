using System.Collections.Generic;
using System.IO;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Tools > Theme Studio: one place to change a game's look and sound. Pick or create a theme,
/// fill its fonts, colours, images, textures, audio and models by key, turn any TTF/OTF into a
/// TextMeshPro font, preview the theme on the open scene/prefab and check which keys it uses.
/// </summary>
public sealed class ThemeStudioWindow : EditorWindow
{
    private static readonly string[] TabNames = { "Tipografías", "Colores", "Imágenes UI", "Texturas 3D", "Audio", "Modelos", "Escena" };
    private static readonly string[] ListProperties = { "fonts", "colors", "sprites", "textures", "audio", "models" };
    private static readonly ThemeKind[] TabKinds = { ThemeKind.Font, ThemeKind.Color, ThemeKind.Sprite, ThemeKind.Texture, ThemeKind.Audio, ThemeKind.Model };

    private GameTheme theme;
    private SerializedObject serializedTheme;
    private int tab;
    private Vector2 scroll;
    private Font sourceFont;
    private string newFontKey = "Title";
    private List<(ThemeKind kind, string key, int uses)> scan;

    [MenuItem("Tools/Theme Studio", priority = 10)]
    public static void Open() => GetWindow<ThemeStudioWindow>("Theme Studio").Show();

    private void OnEnable()
    {
        ThemeSettings settings = ThemeSettings.Load();
        if (theme == null && settings != null) theme = settings.activeTheme;
    }

    private void OnGUI()
    {
        DrawHeader();
        if (theme == null)
        {
            EditorGUILayout.HelpBox("Elige un tema o crea uno nuevo para empezar.", MessageType.Info);
            return;
        }

        if (serializedTheme == null || serializedTheme.targetObject != theme)
            serializedTheme = new SerializedObject(theme);
        serializedTheme.Update();

        tab = GUILayout.Toolbar(tab, TabNames);
        EditorGUILayout.Space(4);
        scroll = EditorGUILayout.BeginScrollView(scroll);
        if (tab < ListProperties.Length)
        {
            EditorGUILayout.HelpBox(TabHelp(tab), MessageType.None);
            if (tab == 0) DrawFontTools();
            EditorGUILayout.PropertyField(serializedTheme.FindProperty(ListProperties[tab]), new GUIContent(TabNames[tab]), true);
        }
        else DrawSceneTab();
        EditorGUILayout.EndScrollView();

        if (serializedTheme.ApplyModifiedProperties())
            GameTheme.ReloadActive();
    }

    // ---- Header: which theme ---------------------------------------------------------------

    private void DrawHeader()
    {
        ThemeSettings settings = ThemeSettings.Load();
        using (new EditorGUILayout.HorizontalScope())
        {
            theme = (GameTheme)EditorGUILayout.ObjectField("Tema", theme, typeof(GameTheme), false);
            if (GUILayout.Button("Nuevo", GUILayout.Width(60))) CreateTheme(null);
            using (new EditorGUI.DisabledScope(theme == null))
                if (GUILayout.Button("Duplicar", GUILayout.Width(70))) CreateTheme(theme);
        }

        if (theme == null) return;
        bool isActive = settings != null && settings.activeTheme == theme;
        using (new EditorGUILayout.HorizontalScope())
        {
            EditorGUILayout.LabelField(isActive ? "✔ Es el tema activo del juego" : "No es el tema activo",
                isActive ? EditorStyles.boldLabel : EditorStyles.label);
            using (new EditorGUI.DisabledScope(isActive))
                if (GUILayout.Button("Usar como tema activo", GUILayout.Width(170))) MakeActive(theme);
        }

        var so = new SerializedObject(theme);
        so.Update();
        EditorGUILayout.PropertyField(so.FindProperty("description"), new GUIContent("Descripción"));
        EditorGUILayout.PropertyField(so.FindProperty("baseTheme"), new GUIContent("Tema base", "Las claves que falten se toman de este tema."));
        so.ApplyModifiedProperties();
        EditorGUILayout.Space(4);
    }

    private static string TabHelp(int index) => index switch
    {
        0 => "Fuentes por rol. Claves habituales: Title (títulos), Body (textos), Numbers (marcador y tiempo). " +
             "Los textos con el componente ThemedText usan la fuente de su rol.",
        1 => "Claves habituales: Accent, Primary, Text, Dark, Opponent, Panel. Las usan ThemedText, ThemedGraphic, " +
             "ThemedRenderer y la paleta de efectos del minijuego. Menú principal: Menu/Background, Menu/Highlight; " +
             "placa detrás de los logos: Logo/Plate.",
        2 => "Sprites para la interfaz (fondos de panel, logos, iconos). Los aplica ThemedGraphic. Logos de marca: " +
             "UI/Logo (título) y UI/LogoWide (menú y marcador), los muestra ThemedLogo.",
        3 => "Texturas para objetos 3D: pancartas de las gradas (Banner, Banner/1, Banner/2...), logo grande sobre las gradas (TopBanner, TopBanner/2...), logos en el suelo, " +
             "camisetas. Las aplican ThemedRenderer y el componente del minijuego.",
        4 => "Música y sonidos. Varias pistas en una clave = se elige una al azar cada vez. " +
             "Tenis: Music/Menu, Music/Match, Crowd/..., SFX/BallHit, SFX/BallBounce, SFX/Swing.",
        _ => "Prefabs que sustituyen modelos en Play mode (manos, raqueta, mascota). Los coloca ThemedModelSlot; " +
             "Hands/Model (p. ej. un teléfono) sustituye a los mandos en las manos (ThemedHandModel).",
    };

    // ---- Fonts -------------------------------------------------------------------------------

    private void DrawFontTools()
    {
        using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
        {
            EditorGUILayout.LabelField("Crear fuente desde un archivo TTF/OTF", EditorStyles.boldLabel);
            sourceFont = (Font)EditorGUILayout.ObjectField("Archivo de fuente", sourceFont, typeof(Font), false);
            newFontKey = EditorGUILayout.TextField("Asignar a la clave", newFontKey);
            using (new EditorGUI.DisabledScope(sourceFont == null || string.IsNullOrEmpty(newFontKey)))
            {
                if (GUILayout.Button("Crear fuente TextMeshPro y asignarla"))
                {
                    TMP_FontAsset created = CreateTmpFont(sourceFont);
                    if (created != null)
                    {
                        SetEntry(theme.fonts, newFontKey, e => e.font = created, () => new GameTheme.FontEntry { key = newFontKey });
                        serializedTheme = null;
                    }
                }
            }
            EditorGUILayout.LabelField("La fuente se crea dinámica: incluye cualquier carácter (acentos, ñ, ¡¿) al usarse.",
                EditorStyles.miniLabel);
        }
    }

    private static TMP_FontAsset CreateTmpFont(Font font)
    {
        string fontPath = AssetDatabase.GetAssetPath(font);
        string target = Path.Combine(Path.GetDirectoryName(fontPath) ?? "Assets", font.name + " SDF.asset").Replace('\\', '/');
        var existing = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(target);
        if (existing != null) return existing;

        // Use TextMeshPro's own command so the asset is set up exactly as TMP expects.
        Object previous = Selection.activeObject;
        Selection.activeObject = font;
        bool ran = EditorApplication.ExecuteMenuItem("Assets/Create/TextMeshPro/Font Asset");
        Selection.activeObject = previous;
        AssetDatabase.Refresh();
        var created = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(target);
        if (!ran || created == null)
            Debug.LogError($"No se pudo crear la fuente TMP para {font.name}. Créala con Assets > Create > TextMeshPro > Font Asset.");
        return created;
    }

    // ---- Scene tab -----------------------------------------------------------------------------

    private void DrawSceneTab()
    {
        EditorGUILayout.HelpBox(
            "Trabaja sobre la escena abierta, o sobre el prefab si estás editando uno.\n" +
            "• Aplicar: cambia fuentes, colores, imágenes y texturas en el editor (se puede deshacer). " +
            "Audio, pancartas y modelos se aplican al darle a Play.\n" +
            "• Revisar: lista las claves que usan los componentes Themed y si este tema las define.",
            MessageType.None);

        if (GUILayout.Button("Aplicar este tema a la escena / prefab abierto", GUILayout.Height(28)))
            ApplyToOpenContent();

        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button("Preparar textos (añadir ThemedText)"))
                AddThemedText();
            if (GUILayout.Button("Revisar claves usadas"))
                scan = ScanKeys();
        }

        if (scan == null) return;
        EditorGUILayout.Space(6);
        int missing = 0;
        foreach (var (kind, key, uses) in scan)
        {
            bool defined = theme.HasKey(kind, key);
            if (!defined) missing++;
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.LabelField(defined ? "✔" : "·", GUILayout.Width(16));
                EditorGUILayout.LabelField(KindName(kind), GUILayout.Width(90));
                EditorGUILayout.LabelField(key);
                EditorGUILayout.LabelField(defined ? $"{uses} uso(s)" : "usa el original", GUILayout.Width(110));
            }
        }
        if (missing > 0 && GUILayout.Button($"Añadir al tema las {missing} clave(s) que faltan (vacías, para rellenar)"))
        {
            Undo.RecordObject(theme, "Add theme keys");
            foreach (var (kind, key, _) in scan)
                if (!theme.HasKey(kind, key)) AddEmptyKey(kind, key);
            EditorUtility.SetDirty(theme);
            serializedTheme = null;
        }
    }

    private static string KindName(ThemeKind kind) => kind switch
    {
        ThemeKind.Font => "Fuente",
        ThemeKind.Color => "Color",
        ThemeKind.Sprite => "Imagen UI",
        ThemeKind.Texture => "Textura 3D",
        ThemeKind.Audio => "Audio",
        _ => "Modelo",
    };

    private static IEnumerable<GameObject> OpenRoots()
    {
        PrefabStage stage = PrefabStageUtility.GetCurrentPrefabStage();
        if (stage != null)
        {
            yield return stage.prefabContentsRoot;
            yield break;
        }
        for (int i = 0; i < UnityEngine.SceneManagement.SceneManager.sceneCount; i++)
        {
            var scene = UnityEngine.SceneManagement.SceneManager.GetSceneAt(i);
            if (!scene.isLoaded) continue;
            foreach (GameObject root in scene.GetRootGameObjects()) yield return root;
        }
    }

    private static IEnumerable<ThemeTarget> OpenTargets() =>
        OpenRoots().SelectMany(root => root.GetComponentsInChildren<ThemeTarget>(true));

    private void ApplyToOpenContent()
    {
        int count = 0;
        foreach (ThemeTarget target in OpenTargets())
        {
            if (!target.PreviewInEditMode) continue;
            Component[] components = target.GetComponents<Component>();
            Undo.RecordObjects(components, "Apply theme");
            target.Apply(theme);
            foreach (Component component in components)
            {
                if (component == null) continue;
                EditorUtility.SetDirty(component);
                if (PrefabUtility.IsPartOfPrefabInstance(component))
                    PrefabUtility.RecordPrefabInstancePropertyModifications(component);
            }
            count++;
        }
        MarkOpenContentDirty();
        Debug.Log($"Theme Studio: tema '{theme.name}' aplicado a {count} elemento(s).");
    }

    private static void AddThemedText()
    {
        GameObject[] selection = Selection.gameObjects;
        IEnumerable<GameObject> roots = selection.Length > 0 ? selection : OpenRoots();
        int added = 0;
        foreach (GameObject root in roots)
        {
            foreach (TMP_Text text in root.GetComponentsInChildren<TMP_Text>(true))
            {
                if (text.GetComponent<ThemedText>() != null) continue;
                var themed = Undo.AddComponent<ThemedText>(text.gameObject);
                themed.fontKey = text.fontSize >= 90f ? "Title" : "Body";
                added++;
            }
        }
        MarkOpenContentDirty();
        Debug.Log($"Theme Studio: ThemedText añadido a {added} texto(s) " +
                  (selection.Length > 0 ? "de la selección." : "de la escena/prefab abierto.") +
                  " Textos grandes (90+) = Title; el resto = Body. Ajusta los roles en el Inspector.");
    }

    private static List<(ThemeKind, string, int)> ScanKeys()
    {
        var counts = new Dictionary<(ThemeKind, string), int>();
        foreach (ThemeTarget target in OpenTargets())
            foreach (var used in target.UsedKeys())
                if (!string.IsNullOrEmpty(used.key))
                    counts[used] = counts.TryGetValue(used, out int n) ? n + 1 : 1;
        return counts.OrderBy(p => p.Key.Item1).ThenBy(p => p.Key.Item2)
            .Select(p => (p.Key.Item1, p.Key.Item2, p.Value)).ToList();
    }

    private static void MarkOpenContentDirty()
    {
        PrefabStage stage = PrefabStageUtility.GetCurrentPrefabStage();
        if (stage != null) EditorSceneManager.MarkSceneDirty(stage.scene);
        else EditorSceneManager.MarkAllScenesDirty();
    }

    // ---- Theme assets --------------------------------------------------------------------------

    private void AddEmptyKey(ThemeKind kind, string key)
    {
        switch (kind)
        {
            case ThemeKind.Font: theme.fonts.Add(new GameTheme.FontEntry { key = key }); break;
            case ThemeKind.Color: theme.colors.Add(new GameTheme.ColorEntry { key = key }); break;
            case ThemeKind.Sprite: theme.sprites.Add(new GameTheme.SpriteEntry { key = key }); break;
            case ThemeKind.Texture: theme.textures.Add(new GameTheme.TextureEntry { key = key }); break;
            case ThemeKind.Audio: theme.audio.Add(new GameTheme.AudioEntry { key = key, clips = new AudioClip[0] }); break;
            default: theme.models.Add(new GameTheme.ModelEntry { key = key }); break;
        }
    }

    private void SetEntry<T>(List<T> list, string key, System.Action<T> set, System.Func<T> create) where T : class
    {
        Undo.RecordObject(theme, "Set theme entry");
        T entry = list.FirstOrDefault(e => (string)typeof(T).GetField("key").GetValue(e) == key);
        if (entry == null)
        {
            entry = create();
            list.Add(entry);
        }
        set(entry);
        EditorUtility.SetDirty(theme);
        AssetDatabase.SaveAssetIfDirty(theme);
        GameTheme.ReloadActive();
    }

    private void CreateTheme(GameTheme source)
    {
        string folder = "Assets/Themes";
        if (!AssetDatabase.IsValidFolder(folder)) AssetDatabase.CreateFolder("Assets", "Themes");
        string path = AssetDatabase.GenerateUniqueAssetPath($"{folder}/{(source != null ? source.name + " copia" : "Nuevo tema")}.asset");
        GameTheme created;
        if (source != null)
        {
            AssetDatabase.CopyAsset(AssetDatabase.GetAssetPath(source), path);
            created = AssetDatabase.LoadAssetAtPath<GameTheme>(path);
        }
        else
        {
            created = CreateInstance<GameTheme>();
            created.baseTheme = ThemeSettings.Load() != null ? ThemeSettings.Load().activeTheme : null;
            created.description = "Solo define lo que cambia; lo demás se hereda del tema base.";
            AssetDatabase.CreateAsset(created, path);
        }
        AssetDatabase.SaveAssets();
        theme = created;
        serializedTheme = null;
        EditorGUIUtility.PingObject(created);
    }

    private static void MakeActive(GameTheme theme)
    {
        ThemeSettings settings = ThemeSettings.Load();
        if (settings == null)
        {
            if (!AssetDatabase.IsValidFolder("Assets/Resources")) AssetDatabase.CreateFolder("Assets", "Resources");
            settings = CreateInstance<ThemeSettings>();
            AssetDatabase.CreateAsset(settings, "Assets/Resources/ThemeSettings.asset");
        }
        Undo.RecordObject(settings, "Set active theme");
        settings.activeTheme = theme;
        EditorUtility.SetDirty(settings);
        AssetDatabase.SaveAssetIfDirty(settings);
        GameTheme.ReloadActive();
    }
}
