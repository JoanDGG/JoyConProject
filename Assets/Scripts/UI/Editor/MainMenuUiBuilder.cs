using System.Collections.Generic;
using System.IO;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Tools > Minigames > Build Main Menu UI: builds a starting layout for the <see cref="MainMenu"/> in
/// its scene (title screen, carousel, bottom strip) and the two card prefabs, all wired up. From then on
/// it is ordinary scene UI: move, restyle and replace anything in the editor.
/// <list type="bullet">
/// <item>Scene: a "Main Menu Canvas" under the Main Menu object, with "Title Screen" and "Menu Screen".</item>
/// <item>Prefabs: <c>Assets/Prefabs/UI/Main Menu/Minigame Card.prefab</c> (carousel) and
/// <c>Minigame Thumbnail.prefab</c> (strip). Existing prefabs are kept, never overwritten.</item>
/// </list>
/// </summary>
internal static class MainMenuUiBuilder
{
    private const string PrefabFolder = "Assets/Prefabs/UI/Main Menu";
    private const string CardPrefabPath = PrefabFolder + "/Minigame Card.prefab";
    private const string ThumbnailPrefabPath = PrefabFolder + "/Minigame Thumbnail.prefab";
    private const string CanvasName = "Main Menu Canvas";

    private static readonly Color TextColor = new Color(0.97f, 0.97f, 0.92f, 1f);
    private static readonly Color HighlightColor = new Color(1f, 0.85f, 0.3f, 1f);
    private static readonly Color BackgroundColor = new Color(0.05f, 0.07f, 0.12f, 1f);
    private static readonly Color BadgeColor = new Color(0.75f, 0.15f, 0.12f, 0.92f);
    private static readonly Vector2 CardSize = new Vector2(960f, 540f);
    private static readonly Vector2 ThumbnailSize = new Vector2(240f, 135f);

    [MenuItem("Tools/Minigames/Build Main Menu UI")]
    private static void BuildFromMenu()
    {
        MainMenu menu = Object.FindAnyObjectByType<MainMenu>();
        if (menu == null)
        {
            string path = MainMenuScenePath();
            if (path == null)
            {
                EditorUtility.DisplayDialog("Build Main Menu UI",
                    "There is no main menu scene yet. Run Tools > Minigames > Set Up Main Menu first.", "OK");
                return;
            }
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
            menu = Object.FindAnyObjectByType<MainMenu>();
            if (menu == null) menu = new GameObject("Main Menu").AddComponent<MainMenu>();
        }

        if (HasUi(menu))
        {
            int choice = EditorUtility.DisplayDialogComplex("Main menu UI",
                "The main menu already has its UI.\n\n" +
                "Add Missing Parts: adds what it doesn't have yet (arrows, idle countdown, background circles, " +
                "animations, and the card flash and rotation-safe mask in the card prefabs). Your changes are kept.\n\n" +
                "Rebuild: replaces the main menu's Canvas in the scene, and every change made to it. The card " +
                $"prefabs in {PrefabFolder} are kept either way (delete them first to rebuild them).",
                "Add Missing Parts", "Cancel", "Rebuild");
            if (choice == 1) return;
            if (choice == 0)
            {
                string added = AddMissingParts(menu);
                EditorSceneManager.SaveScene(menu.gameObject.scene);
                Selection.activeObject = menu.gameObject;
                Debug.Log(added.Length == 0 ? "Main menu UI: nothing was missing." : "Main menu UI: added " + added + ".", menu);
                return;
            }
        }

        Build(menu);
        EditorSceneManager.SaveScene(menu.gameObject.scene);
        Selection.activeObject = menu.gameObject;
        Debug.Log($"Main menu UI built in '{menu.gameObject.scene.path}'. Style it in the scene (Main Menu Canvas) " +
                  $"and in the card prefabs ({PrefabFolder}).", menu);
    }

    /// <summary>
    /// For Set Up Main Menu: opens the main menu scene and builds its UI when it has none, or adds the
    /// parts it is missing. The caller has already offered to save the open scenes.
    /// </summary>
    public static void EnsureBuilt(string scenePath)
    {
        Scene scene = SceneManager.GetActiveScene();
        if (scene.path != scenePath) scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
        MainMenu menu = Object.FindAnyObjectByType<MainMenu>();
        if (menu == null) menu = new GameObject("Main Menu").AddComponent<MainMenu>();
        else if (HasUi(menu))
        {
            string added = AddMissingParts(menu);
            if (added.Length > 0)
            {
                EditorSceneManager.SaveScene(scene);
                Debug.Log("Main menu UI: added " + added + ".", menu);
            }
            return;
        }
        Build(menu);
        EditorSceneManager.SaveScene(scene);
    }

    // ---- Adding what an older layout lacks -------------------------------------------------------

    /// <summary>
    /// Adds to an existing main menu what newer versions of this builder bring, keeping everything
    /// that is there. Returns what was added ("" = nothing).
    /// </summary>
    private static string AddMissingParts(MainMenu menu)
    {
        var added = new List<string>();
        var serialized = new SerializedObject(menu);
        var menuScreen = serialized.FindProperty("menuScreen").objectReferenceValue as CanvasGroup;
        var titleScreen = serialized.FindProperty("titleScreen").objectReferenceValue as CanvasGroup;
        var carousel = serialized.FindProperty("carousel").objectReferenceValue as RectTransform;
        var background = serialized.FindProperty("background").objectReferenceValue as Image;
        var cardPrefab = serialized.FindProperty("cardPrefab").objectReferenceValue as MinigameCardView;
        var thumbnailPrefab = serialized.FindProperty("thumbnailPrefab").objectReferenceValue as MinigameCardView;
        if (menuScreen == null) return "";
        var menuRect = (RectTransform)menuScreen.transform;
        var canvasRect = (RectTransform)menuScreen.GetComponentInParent<Canvas>().rootCanvas.transform;

        if (canvasRect.Find("Background Shapes") == null)
        {
            RectTransform shapes = BuildBackgroundShapes(canvasRect);
            bool besideBackground = background != null && background.transform.parent == canvasRect;
            shapes.SetSiblingIndex(besideBackground ? background.transform.GetSiblingIndex() + 1 : 0);
            Undo.RegisterCreatedObjectUndo(shapes.gameObject, "Add Main Menu Parts");
            added.Add("background circles");
        }

        if (serialized.FindProperty("previousArrow").objectReferenceValue == null
            && serialized.FindProperty("nextArrow").objectReferenceValue == null)
        {
            Vector2 center = carousel != null && carousel.parent == menuRect ? carousel.anchoredPosition : new Vector2(0f, 70f);
            float half = (cardPrefab != null ? cardPrefab.Rect.sizeDelta.x : CardSize.x) * 0.5f;
            Button previous = NewArrow("Previous", menuRect, "<", center + new Vector2(-(half + 70f), 0f));
            Button next = NewArrow("Next", menuRect, ">", center + new Vector2(half + 70f, 0f));
            Undo.RegisterCreatedObjectUndo(previous.gameObject, "Add Main Menu Parts");
            Undo.RegisterCreatedObjectUndo(next.gameObject, "Add Main Menu Parts");
            Set(serialized, "previousArrow", previous);
            Set(serialized, "nextArrow", next);
            added.Add("carousel arrows");
        }

        if (serialized.FindProperty("idleWarning").objectReferenceValue == null)
        {
            CanvasGroup warning = BuildIdleWarning(menuRect, out TMP_Text label);
            Undo.RegisterCreatedObjectUndo(warning.gameObject, "Add Main Menu Parts");
            Set(serialized, "idleWarning", warning);
            Set(serialized, "idleWarningLabel", label);
            added.Add("idle countdown");
        }
        serialized.ApplyModifiedProperties();

        int animated = AddMotionPresets(menuRect, titleScreen != null ? (RectTransform)titleScreen.transform : null);
        if (animated > 0) added.Add($"animations on {animated} elements");

        int brandSlots = BrandSlots.AddMainMenuSlots(menu);
        if (brandSlots > 0) added.Add($"{brandSlots} brand logo slots");

        if (cardPrefab != null && UpgradeCardPrefab(AssetDatabase.GetAssetPath(cardPrefab), true))
            added.Add("flash and rotation-safe mask in " + cardPrefab.name);
        if (thumbnailPrefab != null && UpgradeCardPrefab(AssetDatabase.GetAssetPath(thumbnailPrefab), false))
            added.Add("flash in " + thumbnailPrefab.name);

        EditorSceneManager.MarkSceneDirty(menu.gameObject.scene);
        return string.Join(", ", added);
    }

    /// <summary>The entrance and idle motion of each element the builder names, by name.</summary>
    private static readonly (string name, bool onTitle, System.Action<UiMotion> setUp)[] MotionPresets =
    {
        ("Title", false, m => m.EditorEntrance(new Vector2(-80f, 0f), 1f, 0f, true, 0f, 0.5f, UiMotion.Ease.OutCubic)),
        ("Subtitle", false, m => m.EditorEntrance(new Vector2(-80f, 0f), 1f, 0f, true, 0.08f, 0.5f, UiMotion.Ease.OutCubic)),
        ("Controllers", false, m => m.EditorEntrance(new Vector2(80f, 0f), 1f, 0f, true, 0.08f, 0.5f, UiMotion.Ease.OutCubic)),
        ("Carousel", false, m => m.EditorEntrance(new Vector2(0f, -40f), 0.88f, 0f, true, 0.05f, 0.55f, UiMotion.Ease.OutBack)),
        ("Counter", false, m => m.EditorEntrance(Vector2.zero, 1f, 0f, true, 0.25f, 0.4f, UiMotion.Ease.OutCubic)),
        ("Prompt", false, m => m.EditorEntrance(new Vector2(0f, -20f), 1f, 0f, true, 0.3f, 0.5f, UiMotion.Ease.OutCubic)),
        ("Logo", true, m => m.EditorEntrance(Vector2.zero, 0.6f, -4f, true, 0.1f, 0.8f, UiMotion.Ease.OutBack)
            .EditorIdle(new Vector2(0f, 10f), 0.25f, 1f, 0.18f, 0.01f, 0.3f)),
        ("Underline", true, m => m.EditorEntrance(Vector2.zero, 0f, 0f, true, 0.4f, 0.5f, UiMotion.Ease.OutBack)),
        ("Tagline", true, m => m.EditorEntrance(new Vector2(0f, -30f), 1f, 0f, true, 0.5f, 0.5f, UiMotion.Ease.OutCubic)),
        // Comes in, then breathes and blinks; the main menu punches it when pressed.
        ("Start Prompt", true, m => m.EditorEntrance(new Vector2(0f, -20f), 0.9f, 0f, true, 0.85f, 0.5f, UiMotion.Ease.OutBack)
            .EditorIdle(Vector2.zero, 0f, 0f, 0f, 0.03f, 0.6f, 0.35f, 0.6f)),
        ("Hint", true, m => m.EditorEntrance(Vector2.zero, 1f, 0f, true, 1.1f, 0.6f, UiMotion.Ease.OutCubic)),
    };

    /// <summary>Adds the preset motion to each named element that has no UiMotion yet. Returns how many.</summary>
    private static int AddMotionPresets(RectTransform menuRect, RectTransform titleRect)
    {
        int count = 0;
        foreach (var preset in MotionPresets)
        {
            RectTransform parent = preset.onTitle ? titleRect : menuRect;
            Transform target = parent != null ? parent.Find(preset.name) : null;
            if (target == null || target.GetComponent<UiMotion>() != null) continue;
            preset.setUp(Undo.AddComponent<UiMotion>(target.gameObject));
            count++;
        }
        return count;
    }

    /// <summary>
    /// Card prefab of an older build: the big card's picture gets a stencil Mask (a RectMask2D cuts
    /// rotated cards wrong) and both get the flash. Returns true if it changed.
    /// </summary>
    private static bool UpgradeCardPrefab(string path, bool big)
    {
        if (string.IsNullOrEmpty(path)) return false;
        GameObject root = PrefabUtility.LoadPrefabContents(path);
        try
        {
            var view = root.GetComponent<MinigameCardView>();
            if (view == null) return false;
            bool changed = false;
            if (big)
                foreach (RectMask2D rectMask in root.GetComponentsInChildren<RectMask2D>(true))
                {
                    GameObject frame = rectMask.gameObject;
                    Object.DestroyImmediate(rectMask);
                    MakeStencilMask(frame);
                    changed = true;
                }

            var serialized = new SerializedObject(view);
            SerializedProperty flash = serialized.FindProperty("flash");
            if (flash.objectReferenceValue == null)
            {
                Image image = NewFlash((RectTransform)root.transform);
                Transform highlight = root.transform.Find("Selected Frame");
                if (highlight != null) image.transform.SetSiblingIndex(highlight.GetSiblingIndex());
                flash.objectReferenceValue = image;
                serialized.ApplyModifiedPropertiesWithoutUndo();
                changed = true;
            }
            if (changed) PrefabUtility.SaveAsPrefabAsset(root, path);
            return changed;
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }

    /// <summary>Clips the children to this object's shape, rotated or not (the image itself is not drawn).</summary>
    private static void MakeStencilMask(GameObject target)
    {
        Image image = target.GetComponent<Image>();
        if (image == null) image = target.AddComponent<Image>();
        image.color = Color.white;
        image.raycastTarget = false;
        Mask mask = target.GetComponent<Mask>();
        if (mask == null) mask = target.AddComponent<Mask>();
        mask.showMaskGraphic = false;
    }

    /// <summary>Transparent white over the whole card; the main menu flashes it when the minigame is picked.</summary>
    private static Image NewFlash(RectTransform card)
    {
        Image flash = NewImage("Flash", card, new Color(1f, 1f, 1f, 0f));
        flash.raycastTarget = false;
        Stretch(flash.rectTransform);
        return flash;
    }

    private static string MainMenuScenePath()
    {
        foreach (string guid in AssetDatabase.FindAssets("t:MinigameCatalogue"))
        {
            var catalogue = AssetDatabase.LoadAssetAtPath<MinigameCatalogue>(AssetDatabase.GUIDToAssetPath(guid));
            if (catalogue != null && AssetDatabase.LoadAssetAtPath<SceneAsset>(catalogue.MainMenuScenePath) != null)
                return catalogue.MainMenuScenePath;
        }
        return null;
    }

    private static bool HasUi(MainMenu menu) =>
        new SerializedObject(menu).FindProperty("menuScreen").objectReferenceValue != null;

    // ---- Scene -----------------------------------------------------------------------------------

    public static void Build(MainMenu menu)
    {
        Transform old = menu.transform.Find(CanvasName);
        if (old != null) Undo.DestroyObjectImmediate(old.gameObject);

        MinigameCardView cardPrefab = LoadOrCreateCard(CardPrefabPath, true);
        MinigameCardView thumbnailPrefab = LoadOrCreateCard(ThumbnailPrefabPath, false);

        var canvasObject = new GameObject(CanvasName, typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        Undo.RegisterCreatedObjectUndo(canvasObject, "Build Main Menu UI");
        canvasObject.transform.SetParent(menu.transform, false);
        canvasObject.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
        var scaler = canvasObject.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;
        var canvas = (RectTransform)canvasObject.transform;

        Image background = NewImage("Background", canvas, BackgroundColor);
        Stretch(background.rectTransform);
        background.raycastTarget = false;
        BuildBackgroundShapes(canvas);

        // Menu screen.
        RectTransform menuRect = NewRect("Menu Screen", canvas);
        Stretch(menuRect);
        var menuScreen = menuRect.gameObject.AddComponent<CanvasGroup>();

        TMP_Text title = NewText("Title", menuRect, "JOY-CON PARTY", 68f, TextAlignmentOptions.TopLeft, FontStyles.Bold);
        Place(title.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(80f, -48f), new Vector2(1100f, 90f));
        TMP_Text subtitle = NewText("Subtitle", menuRect, "Elige un minijuego", 32f, TextAlignmentOptions.TopLeft);
        subtitle.alpha = 0.75f;
        Place(subtitle.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(82f, -132f), new Vector2(1100f, 50f));
        TMP_Text controllers = NewText("Controllers", menuRect, "Mandos: 2 Joy-Con", 28f, TextAlignmentOptions.TopRight);
        controllers.alpha = 0.75f;
        Place(controllers.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-80f, -60f), new Vector2(800f, 50f));

        // The big cards are centered on it; its size only shows where they go.
        RectTransform carousel = NewRect("Carousel", menuRect);
        Place(carousel, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 70f), CardSize);

        Button previous = NewArrow("Previous", menuRect, "<", new Vector2(-(CardSize.x * 0.5f + 70f), 70f));
        Button next = NewArrow("Next", menuRect, ">", new Vector2(CardSize.x * 0.5f + 70f, 70f));

        TMP_Text counter = NewText("Counter", menuRect, "1 / 2", 26f, TextAlignmentOptions.Center);
        counter.alpha = 0.7f;
        Place(counter.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
            new Vector2(0f, 70f - CardSize.y * 0.5f - 34f), new Vector2(400f, 40f));

        RectTransform strip = NewRect("Strip", menuRect);
        strip.anchorMin = new Vector2(0f, 0f);
        strip.anchorMax = new Vector2(1f, 0f);
        strip.pivot = new Vector2(0.5f, 0f);
        strip.anchoredPosition = new Vector2(0f, 76f);
        strip.sizeDelta = new Vector2(-160f, ThumbnailSize.y * 1.12f + 24f);
        strip.gameObject.AddComponent<RectMask2D>();
        RectTransform stripContent = NewRect("Content", strip);
        Place(stripContent, new Vector2(0.5f, 0.5f), new Vector2(0f, 0.5f), Vector2.zero, new Vector2(0f, ThumbnailSize.y));

        TMP_Text prompt = NewText("Prompt", menuRect, "Stick o flechas: elegir   ·   A: jugar   ·   X: volver   ·   Ratón: clic",
            26f, TextAlignmentOptions.Bottom);
        prompt.alpha = 0.7f;
        Place(prompt.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 22f), new Vector2(1800f, 44f));

        TMP_Text empty = NewText("Empty Message", menuRect,
            "No hay minijuegos en el catálogo.\nUsa Tools > Minigames > Set Up Main Menu.", 40f, TextAlignmentOptions.Center);
        Place(empty.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1500f, 300f));
        empty.gameObject.SetActive(false);

        CanvasGroup idleWarning = BuildIdleWarning(menuRect, out TMP_Text idleLabel);

        // Title screen, on top. Its transparent image catches the clicks meant for "begin".
        Image titleBack = NewImage("Title Screen", canvas, new Color(0f, 0f, 0f, 0f));
        Stretch(titleBack.rectTransform);
        RectTransform titleRect = titleBack.rectTransform;
        var titleScreen = titleRect.gameObject.AddComponent<CanvasGroup>();

        TMP_Text logo = NewText("Logo", titleRect, "JOY-CON PARTY", 150f, TextAlignmentOptions.Center, FontStyles.Bold);
        Place(logo.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 120f), new Vector2(1700f, 200f));

        Image underline = NewImage("Underline", titleRect, HighlightColor);
        underline.raycastTarget = false;
        Place(underline.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 12f), new Vector2(360f, 8f));

        TMP_Text tagline = NewText("Tagline", titleRect, "Minijuegos con movimiento", 40f, TextAlignmentOptions.Center);
        tagline.alpha = 0.75f;
        Place(tagline.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, -40f), new Vector2(1600f, 60f));

        RectTransform startPromptRect = NewRect("Start Prompt", titleRect);
        Place(startPromptRect, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, -240f), new Vector2(1200f, 80f));
        var startPrompt = startPromptRect.gameObject.AddComponent<CanvasGroup>();
        startPrompt.blocksRaycasts = false;
        TMP_Text tapText = NewText("Text", startPromptRect, "Toca para empezar", 56f, TextAlignmentOptions.Center, FontStyles.Bold);
        tapText.color = HighlightColor;
        Stretch(tapText.rectTransform);

        TMP_Text hint = NewText("Hint", titleRect, "Cualquier botón, tecla o clic", 26f, TextAlignmentOptions.Center);
        hint.alpha = 0.55f;
        Place(hint.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, -310f), new Vector2(1200f, 40f));

        AddMotionPresets(menuRect, titleRect);
        EnsureEventSystem();

        var serialized = new SerializedObject(menu);
        Set(serialized, "titleScreen", titleScreen);
        Set(serialized, "startPrompt", startPrompt);
        Set(serialized, "menuScreen", menuScreen);
        Set(serialized, "background", background);
        Set(serialized, "carousel", carousel);
        Set(serialized, "cardPrefab", cardPrefab);
        Set(serialized, "strip", strip);
        Set(serialized, "stripContent", stripContent);
        Set(serialized, "thumbnailPrefab", thumbnailPrefab);
        Set(serialized, "counterLabel", counter);
        Set(serialized, "controllersLabel", controllers);
        Set(serialized, "emptyMessage", empty.gameObject);
        Set(serialized, "previousArrow", previous);
        Set(serialized, "nextArrow", next);
        Set(serialized, "idleWarning", idleWarning);
        Set(serialized, "idleWarningLabel", idleLabel);
        serialized.FindProperty("backgroundColor").colorValue = BackgroundColor;
        serialized.ApplyModifiedProperties();
        BrandSlots.AddMainMenuSlots(menu);
        EditorSceneManager.MarkSceneDirty(menu.gameObject.scene);
    }

    private static UiMotion Motion(Component target) => target.gameObject.AddComponent<UiMotion>();

    /// <summary>Unity's built-in round sprite (soft circles and round buttons).</summary>
    private static Sprite Circle() => AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/Knob.psd");

    /// <summary>Big faint circles drifting slowly behind both screens.</summary>
    private static RectTransform BuildBackgroundShapes(RectTransform canvas)
    {
        RectTransform shapes = NewRect("Background Shapes", canvas);
        Stretch(shapes);
        // x, y, size, alpha
        Vector4[] circles =
        {
            new Vector4(-700f, 300f, 520f, 0.05f), new Vector4(650f, -250f, 680f, 0.045f),
            new Vector4(200f, 420f, 300f, 0.06f), new Vector4(-300f, -380f, 380f, 0.05f),
            new Vector4(820f, 380f, 220f, 0.07f), new Vector4(-860f, -60f, 260f, 0.06f),
            new Vector4(0f, 0f, 900f, 0.025f),
        };
        for (int i = 0; i < circles.Length; i++)
        {
            Vector4 c = circles[i];
            Image circle = NewImage($"Circle {i + 1}", shapes, new Color(1f, 1f, 1f, c.w));
            circle.sprite = Circle();
            circle.raycastTarget = false;
            Place(circle.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(c.x, c.y), new Vector2(c.z, c.z));
            Motion(circle).EditorEntrance(Vector2.zero, 1f, 0f, false, 0f, 0f, UiMotion.Ease.Linear)
                .EditorIdle(new Vector2(30f + 10f * (i % 4), 25f + 8f * (i % 3)), 0.03f + 0.01f * (i % 4), 0f, 0f,
                    0.04f, 0.05f + 0.02f * (i % 3));
        }
        return shapes;
    }

    /// <summary>Countdown before an idle return to the title screen (the main menu fades it in and out).</summary>
    private static CanvasGroup BuildIdleWarning(RectTransform menuRect, out TMP_Text label)
    {
        Image back = NewImage("Idle Warning", menuRect, new Color(0f, 0f, 0f, 0.65f));
        back.raycastTarget = false;
        Place(back.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -40f), new Vector2(720f, 64f));
        var warning = back.gameObject.AddComponent<CanvasGroup>();
        warning.alpha = 0f;
        warning.blocksRaycasts = false;
        label = NewText("Text", back.rectTransform, "Volviendo al título en 10", 28f, TextAlignmentOptions.Center);
        label.color = HighlightColor;
        Stretch(label.rectTransform);
        Motion(label).EditorEntrance(Vector2.zero, 1f, 0f, false, 0f, 0f, UiMotion.Ease.Linear)
            .EditorIdle(Vector2.zero, 0f, 0f, 0f, 0.04f, 1f);
        return warning;
    }

    /// <summary>A round button beside the carousel; its icon floats sideways and is kicked on each step.</summary>
    private static Button NewArrow(string name, RectTransform parent, string icon, Vector2 position)
    {
        Image back = NewImage(name, parent, Color.white);
        back.sprite = Circle();
        Place(back.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), position, new Vector2(96f, 96f));
        var button = back.gameObject.AddComponent<Button>();
        button.targetGraphic = back;
        // The button tints the white circle: dark, lighter on hover, golden when pressed.
        ColorBlock colors = button.colors;
        colors.normalColor = new Color(0.08f, 0.08f, 0.1f, 0.55f);
        colors.highlightedColor = new Color(0.25f, 0.25f, 0.3f, 0.75f);
        colors.pressedColor = new Color(0.55f, 0.45f, 0.12f, 0.85f);
        colors.selectedColor = colors.normalColor;
        colors.disabledColor = colors.normalColor;
        button.colors = colors;
        button.navigation = new Navigation { mode = Navigation.Mode.None };
        TMP_Text label = NewText("Icon", back.rectTransform, icon, 64f, TextAlignmentOptions.Center, FontStyles.Bold);
        label.color = HighlightColor;
        Stretch(label.rectTransform);
        float side = Mathf.Sign(position.x);
        Motion(label).EditorEntrance(new Vector2(-side * 30f, 0f), 1f, 0f, true, 0.2f, 0.4f, UiMotion.Ease.OutBack)
            .EditorIdle(new Vector2(6f, 0f), 0.6f, 0f, 0f, 0f, 0f);
        return button;
    }

    private static void Set(SerializedObject serialized, string field, Object value)
    {
        SerializedProperty property = serialized.FindProperty(field);
        if (property == null) Debug.LogError($"MainMenu has no field '{field}'.");
        else property.objectReferenceValue = value;
    }

    private static void EnsureEventSystem()
    {
        if (Object.FindAnyObjectByType<EventSystem>() != null) return;
        var eventSystem = new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
        Undo.RegisterCreatedObjectUndo(eventSystem, "Build Main Menu UI");
    }

    // ---- Card prefabs ----------------------------------------------------------------------------

    /// <summary>The prefab at <paramref name="path"/>, or a new one built there.</summary>
    private static MinigameCardView LoadOrCreateCard(string path, bool big)
    {
        var existing = AssetDatabase.LoadAssetAtPath<MinigameCardView>(path);
        if (existing != null) return existing;

        Vector2 size = big ? CardSize : ThumbnailSize;
        float bandHeight = big ? size.y * 0.42f : 38f;
        var root = new GameObject(big ? "Minigame Card" : "Minigame Thumbnail", typeof(RectTransform));
        var rect = (RectTransform)root.transform;
        rect.sizeDelta = size;
        Image back = root.AddComponent<Image>();
        back.color = new Color(0.1f, 0.1f, 0.12f, 1f);
        root.AddComponent<CanvasGroup>();
        var button = root.AddComponent<Button>();
        button.targetGraphic = back;
        button.transition = Selectable.Transition.None;
        button.navigation = new Navigation { mode = Navigation.Mode.None };

        // Picture: the thumbnail, or (without one) the accent color with the name written large.
        RectTransform frame = NewRect("Picture Frame", rect);
        Stretch(frame);
        // The big card turns in the carousel: a RectMask2D only clips upright rectangles, a Mask follows the rotation.
        if (big) MakeStencilMask(frame.gameObject);
        else frame.gameObject.AddComponent<RectMask2D>();
        Image placeholder = NewImage("Placeholder", frame, Color.white);
        placeholder.raycastTarget = false;
        Stretch(placeholder.rectTransform);
        float placeholderSize = big ? 150f : 40f;
        TMP_Text placeholderName = NewText("Name", placeholder.rectTransform, "MINIJUEGO", placeholderSize,
            TextAlignmentOptions.Center, FontStyles.Bold);
        placeholderName.alpha = 0.3f;
        placeholderName.enableAutoSizing = true;
        placeholderName.fontSizeMin = placeholderSize * 0.3f;
        placeholderName.fontSizeMax = placeholderSize;
        Inset(placeholderName.rectTransform, 20f, 10f, 20f, bandHeight + 6f, -1f);
        Image picture = NewImage("Picture", frame, Color.white);
        picture.raycastTarget = false;
        Stretch(picture.rectTransform);
        var fitter = picture.gameObject.AddComponent<AspectRatioFitter>();
        fitter.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
        fitter.aspectRatio = 16f / 9f;
        picture.gameObject.SetActive(false);

        // Name (and on the big card, players and description) on a dark band at the bottom.
        Image band = NewImage(big ? "Info" : "Name Band", rect, new Color(0f, 0f, 0f, 0.62f));
        band.raycastTarget = false;
        RectTransform bandRect = band.rectTransform;
        bandRect.anchorMin = new Vector2(0f, 0f);
        bandRect.anchorMax = new Vector2(1f, 0f);
        bandRect.pivot = new Vector2(0.5f, 0f);
        bandRect.anchoredPosition = Vector2.zero;
        bandRect.sizeDelta = new Vector2(0f, bandHeight);

        TMP_Text name, players = null, description = null;
        CanvasGroup details = null;
        if (big)
        {
            name = NewText("Name", bandRect, "Minijuego", 58f, TextAlignmentOptions.TopLeft, FontStyles.Bold);
            Inset(name.rectTransform, 40f, 22f, 40f, -1f, 70f);
            RectTransform detailsRect = NewRect("Details", bandRect);
            Stretch(detailsRect);
            details = detailsRect.gameObject.AddComponent<CanvasGroup>();
            details.blocksRaycasts = false;
            players = NewText("Players", detailsRect, "1-2 jugadores   ·   Un mando por jugador", 28f, TextAlignmentOptions.TopLeft);
            players.color = HighlightColor;
            Inset(players.rectTransform, 42f, 98f, 40f, -1f, 40f);
            description = NewText("Description", detailsRect, "Descripción del minijuego.", 26f, TextAlignmentOptions.TopLeft);
            description.alpha = 0.9f;
            Inset(description.rectTransform, 42f, 142f, 40f, 16f, -1f);
        }
        else
        {
            name = NewText("Name", bandRect, "Minijuego", 22f, TextAlignmentOptions.Center, FontStyles.Bold);
            Stretch(name.rectTransform);
        }

        Image flash = NewFlash(rect);

        GameObject highlight = NewFrame(rect, big ? 6f : 4f, HighlightColor);

        Image badge = NewImage("Not In Build", rect, BadgeColor);
        badge.raycastTarget = false;
        if (big)
            Place(badge.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-24f, -24f), new Vector2(520f, 52f));
        else
        {
            badge.rectTransform.anchorMin = new Vector2(0f, 1f);
            badge.rectTransform.anchorMax = new Vector2(1f, 1f);
            badge.rectTransform.pivot = new Vector2(0.5f, 1f);
            badge.rectTransform.anchoredPosition = Vector2.zero;
            badge.rectTransform.sizeDelta = new Vector2(0f, 28f);
        }
        TMP_Text badgeText = NewText("Text", badge.rectTransform, big ? "Falta su escena en Build Settings" : "Sin escena",
            big ? 24f : 16f, TextAlignmentOptions.Center);
        Stretch(badgeText.rectTransform);
        badge.gameObject.SetActive(false);

        var view = root.AddComponent<MinigameCardView>();
        view.EditorWire(name, players, description, picture, placeholder.gameObject, placeholderName,
            new Graphic[] { placeholder }, new Graphic[] { back }, highlight, details, badge.gameObject, button, flash);

        EnsureFolder(PrefabFolder);
        PrefabUtility.SaveAsPrefabAsset(root, path);
        Object.DestroyImmediate(root);
        return AssetDatabase.LoadAssetAtPath<MinigameCardView>(path);
    }

    /// <summary>A border just outside the card, made of four bars (shown on the selected card).</summary>
    private static GameObject NewFrame(RectTransform parent, float width, Color color)
    {
        RectTransform frame = NewRect("Selected Frame", parent);
        frame.anchorMin = Vector2.zero;
        frame.anchorMax = Vector2.one;
        frame.offsetMin = new Vector2(-width, -width);
        frame.offsetMax = new Vector2(width, width);
        Bar("Top", new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, width));
        Bar("Bottom", new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, width));
        Bar("Left", new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(0f, 0.5f), new Vector2(width, 0f));
        Bar("Right", new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(1f, 0.5f), new Vector2(width, 0f));
        frame.gameObject.SetActive(false);
        return frame.gameObject;

        void Bar(string name, Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot, Vector2 size)
        {
            Image bar = NewImage(name, frame, color);
            bar.raycastTarget = false;
            RectTransform barRect = bar.rectTransform;
            barRect.anchorMin = anchorMin;
            barRect.anchorMax = anchorMax;
            barRect.pivot = pivot;
            barRect.anchoredPosition = Vector2.zero;
            barRect.sizeDelta = size;
        }
    }

    // ---- Helpers ---------------------------------------------------------------------------------

    private static RectTransform NewRect(string name, Transform parent)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        return (RectTransform)go.transform;
    }

    private static Image NewImage(string name, Transform parent, Color color)
    {
        RectTransform rect = NewRect(name, parent);
        Image image = rect.gameObject.AddComponent<Image>();
        image.color = color;
        return image;
    }

    private static TMP_Text NewText(string name, Transform parent, string text, float size, TextAlignmentOptions alignment,
        FontStyles style = FontStyles.Normal)
    {
        RectTransform rect = NewRect(name, parent);
        var label = rect.gameObject.AddComponent<TextMeshProUGUI>();
        if (TMP_Settings.defaultFontAsset != null) label.font = TMP_Settings.defaultFontAsset;
        label.text = text;
        label.fontSize = size;
        label.fontStyle = style;
        label.alignment = alignment;
        label.color = TextColor;
        label.raycastTarget = false;
        label.enableWordWrapping = true;
        label.overflowMode = TextOverflowModes.Ellipsis;
        return label;
    }

    private static void Stretch(RectTransform rect)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = rect.offsetMax = Vector2.zero;
    }

    private static void Place(RectTransform rect, Vector2 anchor, Vector2 pivot, Vector2 position, Vector2 size)
    {
        rect.anchorMin = rect.anchorMax = anchor;
        rect.pivot = pivot;
        rect.anchoredPosition = position;
        rect.sizeDelta = size;
    }

    /// <summary>
    /// Pins a rect inside its parent by its left, top and right margins, and either a fixed height
    /// (<paramref name="height"/> ≥ 0) or a bottom margin.
    /// </summary>
    private static void Inset(RectTransform rect, float left, float top, float right, float bottom, float height)
    {
        rect.pivot = new Vector2(0.5f, 1f);
        if (height >= 0f)
        {
            rect.anchorMin = new Vector2(0f, 1f);
            rect.anchorMax = new Vector2(1f, 1f);
            rect.offsetMin = new Vector2(left, -top - height);
            rect.offsetMax = new Vector2(-right, -top);
        }
        else
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = new Vector2(left, Mathf.Max(0f, bottom));
            rect.offsetMax = new Vector2(-right, -top);
        }
    }

    private static void EnsureFolder(string folder)
    {
        if (AssetDatabase.IsValidFolder(folder)) return;
        string parent = Path.GetDirectoryName(folder).Replace('\\', '/');
        EnsureFolder(parent);
        AssetDatabase.CreateFolder(parent, Path.GetFileName(folder));
    }
}
