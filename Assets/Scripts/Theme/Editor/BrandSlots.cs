using System.Collections.Generic;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Adds the places a brand theme fills (<see cref="ThemedLogo"/>, <see cref="ThemedMainMenu"/>,
/// <see cref="ThemedHandModel"/>) to the main menu, the tennis HUD and the player's hands. Each one is
/// added only if missing, as normal objects you can then move and restyle. Without a brand theme
/// they stay hidden and the game looks as before.
/// </summary>
public static class BrandSlots
{
    public const string TitleLogoName = "Brand Logo";
    public const string MenuLogoName = "Brand Logo (Menu)";
    public const string HudLogoName = "Brand Logo (HUD)";

    [MenuItem("Tools/Theme/Add Brand Slots")]
    private static void AddFromMenu()
    {
        string report = InstallAll();
        EditorUtility.DisplayDialog("Brand slots", string.IsNullOrEmpty(report) ? "Everything already had its brand slots." : report, "OK");
    }

    /// <summary>Adds every slot to the project's main menu scene, tennis prefab and player prefab. Returns what it did.</summary>
    public static string InstallAll()
    {
        var lines = new List<string>();
        string player = FindAsset("First Person Player t:Prefab", ".prefab");
        if (player != null)
        {
            GameObject root = PrefabUtility.LoadPrefabContents(player);
            int hands = AddHandSlots(root);
            if (hands > 0) PrefabUtility.SaveAsPrefabAsset(root, player);
            PrefabUtility.UnloadPrefabContents(root);
            if (hands > 0) lines.Add($"Phone/model slot on {hands} hand(s) of the First Person Player.");
        }

        string tennis = FindAsset("Tennis Match t:Prefab", ".prefab");
        if (tennis != null)
        {
            GameObject root = PrefabUtility.LoadPrefabContents(tennis);
            bool added = AddHudLogo(root);
            if (added) PrefabUtility.SaveAsPrefabAsset(root, tennis);
            PrefabUtility.UnloadPrefabContents(root);
            if (added) lines.Add("Logo in the bottom-right corner of the tennis HUD.");
        }

        string menuScene = FindAsset("MainMenu t:Scene", ".unity");
        if (menuScene != null)
        {
            Scene scene = SceneManager.GetSceneByPath(menuScene);
            bool openedHere = !scene.isLoaded;
            if (openedHere) scene = EditorSceneManager.OpenScene(menuScene, OpenSceneMode.Additive);
            int count = 0;
            foreach (GameObject top in scene.GetRootGameObjects())
                foreach (MainMenu menu in top.GetComponentsInChildren<MainMenu>(true))
                    count += AddMainMenuSlots(menu);
            if (count > 0) EditorSceneManager.SaveScene(scene);
            if (openedHere) EditorSceneManager.CloseScene(scene, true);
            if (count > 0) lines.Add($"{count} logo/colour slot(s) in the main menu.");
        }
        return string.Join("\n", lines);
    }

    // ---- Main menu -------------------------------------------------------------------------------

    /// <summary>The title screen's big logo, the menu's header logo and the menu colours. Returns how many were added.</summary>
    public static int AddMainMenuSlots(MainMenu menu)
    {
        if (menu == null) return 0;
        var serialized = new SerializedObject(menu);
        var menuScreen = serialized.FindProperty("menuScreen").objectReferenceValue as CanvasGroup;
        var titleScreen = serialized.FindProperty("titleScreen").objectReferenceValue as CanvasGroup;
        int added = 0;

        RectTransform titleRect = titleScreen != null ? (RectTransform)titleScreen.transform : null;
        if (titleRect != null && titleRect.Find(TitleLogoName) == null)
        {
            Transform text = titleRect.Find("Logo");
            // Above the underline, where the game's name is; the name comes back without a brand logo.
            RectTransform slot = NewLogoSlot(TitleLogoName, titleRect, "UI/Logo", new Vector2(0.5f, 0.5f),
                new Vector2(0.5f, 0.5f), new Vector2(0f, 180f), 300f, 0.22f, text);
            if (text != null) slot.SetSiblingIndex(text.GetSiblingIndex() + 1);
            Undo.AddComponent<UiMotion>(slot.gameObject)
                .EditorEntrance(Vector2.zero, 0.6f, -4f, true, 0.1f, 0.8f, UiMotion.Ease.OutBack)
                .EditorIdle(new Vector2(0f, 8f), 0.25f, 0.6f, 0.18f, 0.008f, 0.3f);
            added++;
        }

        RectTransform menuRect = menuScreen != null ? (RectTransform)menuScreen.transform : null;
        if (menuRect != null && menuRect.Find(MenuLogoName) == null)
        {
            Transform title = menuRect.Find("Title");
            // The header: the brand's wide logo where the game's name is.
            RectTransform slot = NewLogoSlot(MenuLogoName, menuRect, "UI/LogoWide", new Vector2(0f, 1f),
                new Vector2(0f, 1f), new Vector2(76f, -34f), 92f, 0.28f, title);
            if (title != null) slot.SetSiblingIndex(title.GetSiblingIndex() + 1);
            Undo.AddComponent<UiMotion>(slot.gameObject)
                .EditorEntrance(new Vector2(-80f, 0f), 1f, 0f, true, 0f, 0.5f, UiMotion.Ease.OutCubic);
            added++;
        }

        if (menu.GetComponent<ThemedMainMenu>() == null)
        {
            ThemedMainMenu colors = Undo.AddComponent<ThemedMainMenu>(menu.gameObject);
            var highlights = new List<Graphic>();
            if (titleRect != null)
            {
                AddGraphic(highlights, titleRect.Find("Underline"));
                AddGraphic(highlights, titleRect.Find("Start Prompt/Text"));
            }
            colors.highlights = highlights.ToArray();
            added++;
        }

        if (added > 0) EditorSceneManager.MarkSceneDirty(menu.gameObject.scene);
        return added;
    }

    // ---- Tennis HUD ------------------------------------------------------------------------------

    /// <summary>A small logo in the bottom-right corner of the canvas that shows the score.</summary>
    public static bool AddHudLogo(GameObject minigameRoot)
    {
        Canvas canvas = null;
        foreach (TMP_Text label in minigameRoot.GetComponentsInChildren<TMP_Text>(true))
            if (label.name == "Score Label")
            {
                canvas = label.GetComponentInParent<Canvas>(true);
                break;
            }
        if (canvas == null) canvas = minigameRoot.GetComponentInChildren<Canvas>(true);
        if (canvas == null) return false;
        canvas = canvas.rootCanvas;
        if (canvas.transform.Find(HudLogoName) != null) return false;
        NewLogoSlot(HudLogoName, (RectTransform)canvas.transform, "UI/LogoWide", new Vector2(1f, 0f), new Vector2(1f, 0f),
            new Vector2(-40f, 36f), 76f, 0.3f, null);
        return true;
    }

    // ---- Hands -----------------------------------------------------------------------------------

    /// <summary>A <see cref="ThemedHandModel"/> on every controller of a player rig. Returns how many were added.</summary>
    public static int AddHandSlots(GameObject playerRoot)
    {
        int added = 0;
        foreach (JoyConCylinderMover hand in playerRoot.GetComponentsInChildren<JoyConCylinderMover>(true))
        {
            if (hand.GetComponent<ThemedHandModel>() != null) continue;
            Renderer body = null;
            var parts = new List<Renderer>();
            foreach (MeshRenderer part in hand.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (part.name == PlayerRigBuilder.ControllerBodyName && body == null) body = part;
                // The arm stays: the phone is held in its hand.
                if (part.name.IndexOf("Arm", System.StringComparison.OrdinalIgnoreCase) < 0) parts.Add(part);
            }
            if (body == null) continue;
            ThemedHandModel slot = hand.gameObject.AddComponent<ThemedHandModel>();
            slot.fitTo = body;
            slot.faceMarker = FindDeep(hand.transform, "ButtonNorth") ?? FindDeep(hand.transform, "Stick");
            // Every phone points the same way along the controller (its +Y). The fist grips the right
            // Joy-Con at its low end but the left one at its high end, so the arm is the bottom on one
            // hand and the top on the other.
            Transform arm = FindDeep(hand.transform, "Arm");
            Vector3 bodyCenter = hand.transform.InverseTransformPoint(body.bounds.center);
            if (arm != null && hand.transform.InverseTransformPoint(arm.position).y > bodyCenter.y) slot.topMarker = arm;
            else slot.bottomMarker = arm;
            slot.hide = parts.ToArray();
            added++;
        }
        return added;
    }

    // ---- Helpers ---------------------------------------------------------------------------------

    /// <summary>Container (aspect fitter + <see cref="ThemedLogo"/>) with a rounded white plate and the logo image, hidden until a theme fills it.</summary>
    private static RectTransform NewLogoSlot(string name, RectTransform parent, string key, Vector2 anchor, Vector2 pivot,
        Vector2 position, float height, float padding, Transform fallback)
    {
        var rect = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
        rect.SetParent(parent, false);
        rect.anchorMin = rect.anchorMax = anchor;
        rect.pivot = pivot;
        rect.anchoredPosition = position;
        rect.sizeDelta = new Vector2(height * 4f, height);
        var fitter = rect.gameObject.AddComponent<AspectRatioFitter>();
        fitter.aspectMode = AspectRatioFitter.AspectMode.HeightControlsWidth;
        fitter.aspectRatio = 4f;

        Image plate = NewImage("Plate", rect);
        plate.sprite = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/UISprite.psd");
        plate.type = Image.Type.Sliced;
        plate.pixelsPerUnitMultiplier = 0.25f;
        plate.enabled = false;

        Image logo = NewImage("Logo Image", rect);
        logo.preserveAspect = true;
        logo.enabled = false;

        ThemedLogo themed = rect.gameObject.AddComponent<ThemedLogo>();
        themed.spriteKey = key;
        themed.logo = logo;
        themed.plate = plate;
        themed.platePadding = padding;
        themed.fallback = fallback != null ? new[] { fallback.gameObject } : new GameObject[0];
        Undo.RegisterCreatedObjectUndo(rect.gameObject, "Add Brand Slot");
        return rect;
    }

    private static Image NewImage(string name, RectTransform parent)
    {
        var rect = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
        rect.SetParent(parent, false);
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = rect.offsetMax = Vector2.zero;
        Image image = rect.gameObject.AddComponent<Image>();
        image.raycastTarget = false;
        return image;
    }

    private static void AddGraphic(List<Graphic> list, Transform target)
    {
        if (target != null && target.TryGetComponent(out Graphic graphic)) list.Add(graphic);
    }

    private static Transform FindDeep(Transform root, string name)
    {
        foreach (Transform child in root.GetComponentsInChildren<Transform>(true))
            if (child.name == name) return child;
        return null;
    }

    /// <summary>The first asset matching a search, with that extension, or null.</summary>
    public static string FindAsset(string filter, string extension)
    {
        foreach (string guid in AssetDatabase.FindAssets(filter))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            if (path.EndsWith(extension) && path.StartsWith("Assets/")) return path;
        }
        return null;
    }
}
