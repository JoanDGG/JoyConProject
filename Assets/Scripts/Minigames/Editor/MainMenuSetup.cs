using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Tools > Minigames > Set Up Main Menu: creates (or completes) everything the main menu needs.
/// Safe to run again: it only adds what is missing.
/// <list type="bullet">
/// <item>The catalogue in <c>Assets/Resources/MinigameCatalogue.asset</c>.</item>
/// <item>A definition for each known minigame scene that has none (Tennis, the Party Test) and every
/// definition with a scene, added to the catalogue.</item>
/// <item>The <c>MainMenu</c> scene (a camera and the <see cref="MainMenu"/> component).</item>
/// <item>Build Settings: the main menu first, then every minigame scene of the catalogue.</item>
/// </list>
/// </summary>
internal static class MainMenuSetup
{
    private const string CataloguePath = "Assets/Resources/MinigameCatalogue.asset";
    private const string DefinitionsFolder = "Assets/Scripts/Minigames/Definitions";

    private struct KnownMinigame
    {
        public string scene, asset, name, description, controllers;
        public int min, max;
        public Color accent;
    }

    private static readonly KnownMinigame[] Known =
    {
        new KnownMinigame
        {
            scene = "Assets/Scenes/Tennis.unity", asset = "Tennis", name = "Tenis",
            description = "Mueve el Joy-Con como una raqueta y devuelve la pelota. Juega contra la máquina " +
                          "o contra un amigo, cada uno con un mando.",
            controllers = "Un par de Joy-Con, o uno por jugador", min = 1, max = 2,
            accent = new Color(0.2f, 0.62f, 0.38f, 1f),
        },
        new KnownMinigame
        {
            scene = "Assets/Scenes/MultiplayerTest.unity", asset = "Party Test", name = "Party Test",
            description = "Muévete con el stick, impúlsate con A y recoge monedas. Una prueba para hasta cuatro jugadores.",
            controllers = "Un mando por jugador", min = 1, max = 4,
            accent = new Color(0.93f, 0.52f, 0.16f, 1f),
        },
    };

    [MenuItem("Tools/Minigames/Set Up Main Menu")]
    private static void SetUp()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

        MinigameCatalogue catalogue = LoadOrCreateCatalogue();
        var report = new List<string>();

        // Definitions for the known minigames that have a scene but no definition yet.
        var definitions = AllDefinitions();
        foreach (KnownMinigame known in Known)
        {
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(known.scene) == null) continue;
            if (definitions.Exists(d => d.ScenePath == known.scene)) continue;
            EnsureFolder(DefinitionsFolder);
            var definition = ScriptableObject.CreateInstance<MinigameDefinition>();
            definition.EditorSetUp(known.name, known.description, known.scene, known.min, known.max, known.controllers, known.accent);
            string path = AssetDatabase.GenerateUniqueAssetPath($"{DefinitionsFolder}/{known.asset}.asset");
            AssetDatabase.CreateAsset(definition, path);
            definitions.Add(definition);
            report.Add($"created {path}");
        }

        // Every definition with a scene goes in the catalogue (order kept; new ones at the end).
        Undo.RecordObject(catalogue, "Set Up Main Menu");
        foreach (MinigameDefinition definition in definitions)
            if (!string.IsNullOrEmpty(definition.ScenePath)) catalogue.EditorAdd(definition);
        EditorUtility.SetDirty(catalogue);
        AssetDatabase.SaveAssets();

        string menuScene = catalogue.MainMenuScenePath;
        if (AssetDatabase.LoadAssetAtPath<SceneAsset>(menuScene) == null)
        {
            CreateMainMenuScene(menuScene);
            report.Add($"created {menuScene}");
        }
        else
        {
            // Opens it, and builds its UI (title screen, carousel, strip) if it has none.
            MainMenuUiBuilder.EnsureBuilt(menuScene);
        }

        UpdateBuildSettings(catalogue);
        report.Add("Build Settings updated (main menu first)");

        Selection.activeObject = catalogue;
        Debug.Log("Main menu set up: " + string.Join("; ", report) + ". " + menuScene + " is open: press Play. " +
                  "Style its UI in the scene (Main Menu Canvas) and the card prefabs (Assets/Prefabs/UI/Main Menu); " +
                  "add pictures and descriptions on each definition in the catalogue.");
    }

    private static MinigameCatalogue LoadOrCreateCatalogue()
    {
        var catalogue = AssetDatabase.LoadAssetAtPath<MinigameCatalogue>(CataloguePath);
        if (catalogue != null) return catalogue;
        EnsureFolder(Path.GetDirectoryName(CataloguePath).Replace('\\', '/'));
        catalogue = ScriptableObject.CreateInstance<MinigameCatalogue>();
        AssetDatabase.CreateAsset(catalogue, CataloguePath);
        return catalogue;
    }

    private static List<MinigameDefinition> AllDefinitions()
    {
        var results = new List<MinigameDefinition>();
        foreach (string guid in AssetDatabase.FindAssets("t:MinigameDefinition"))
        {
            var definition = AssetDatabase.LoadAssetAtPath<MinigameDefinition>(AssetDatabase.GUIDToAssetPath(guid));
            if (definition != null) results.Add(definition);
        }
        return results;
    }

    private static void CreateMainMenuScene(string path)
    {
        Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var cameraObject = new GameObject("Main Camera", typeof(Camera), typeof(AudioListener));
        cameraObject.tag = "MainCamera";
        var camera = cameraObject.GetComponent<Camera>();
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = new Color(0.05f, 0.07f, 0.12f, 1f);
        camera.cullingMask = 0; // The menu is all UI.
        var menu = new GameObject("Main Menu", typeof(MainMenu)).GetComponent<MainMenu>();
        MainMenuUiBuilder.Build(menu);
        EnsureFolder(Path.GetDirectoryName(path).Replace('\\', '/'));
        EditorSceneManager.SaveScene(scene, path);
    }

    /// <summary>Main menu first, then the catalogue's minigames; other scenes already listed are kept after them.</summary>
    private static void UpdateBuildSettings(MinigameCatalogue catalogue)
    {
        var scenes = new List<EditorBuildSettingsScene>();
        var added = new HashSet<string>();

        void Add(string path, bool enabled)
        {
            if (string.IsNullOrEmpty(path) || added.Contains(path) || AssetDatabase.LoadAssetAtPath<SceneAsset>(path) == null) return;
            added.Add(path);
            scenes.Add(new EditorBuildSettingsScene(path, enabled));
        }

        Add(catalogue.MainMenuScenePath, true);
        foreach (MinigameDefinition minigame in catalogue.Minigames)
            if (minigame != null) Add(minigame.ScenePath, true);
        foreach (EditorBuildSettingsScene existing in EditorBuildSettings.scenes)
            Add(existing.path, existing.enabled);
        EditorBuildSettings.scenes = scenes.ToArray();
    }

    private static void EnsureFolder(string folder)
    {
        if (AssetDatabase.IsValidFolder(folder)) return;
        string parent = Path.GetDirectoryName(folder).Replace('\\', '/');
        EnsureFolder(parent);
        AssetDatabase.CreateFolder(parent, Path.GetFileName(folder));
    }
}
