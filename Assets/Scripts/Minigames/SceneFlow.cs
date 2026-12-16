using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Moves between the main menu and the minigames: fades to black, loads the scene, fades back in.
/// Scenes are named by project path (<see cref="MinigameDefinition.ScenePath"/>) and must be in
/// Build Settings.
/// </summary>
public static class SceneFlow
{
    private const float FadeSeconds = 0.3f;

    /// <summary>A scene is loading (input that would load another one is ignored meanwhile).</summary>
    public static bool IsLoading { get; private set; }
    /// <summary>The minigame picked last in the main menu (null before the first pick).</summary>
    public static MinigameDefinition LastMinigame { get; private set; }

    /// <summary>
    /// The project has a main menu (catalogue + scene in Build Settings) and this is not it: minigames
    /// offer "back to main menu".
    /// </summary>
    public static bool CanReturnToMainMenu
    {
        get
        {
            MinigameCatalogue catalogue = MinigameCatalogue.Instance;
            if (catalogue == null || !IsInBuild(catalogue.MainMenuScenePath)) return false;
            return SceneManager.GetActiveScene().path != catalogue.MainMenuScenePath;
        }
    }

    /// <summary>The minigame has a scene in Build Settings.</summary>
    public static bool CanLoad(MinigameDefinition minigame) =>
        minigame != null && !minigame.ComingSoon && IsInBuild(minigame.ScenePath);

    public static bool IsInBuild(string scenePath) =>
        !string.IsNullOrEmpty(scenePath) && SceneUtility.GetBuildIndexByScenePath(scenePath) >= 0;

    public static void LoadMinigame(MinigameDefinition minigame)
    {
        if (!CanLoad(minigame))
        {
            Debug.LogWarning(minigame == null ? "SceneFlow: no minigame to load."
                : $"SceneFlow: the scene of '{minigame.DisplayName}' ('{minigame.ScenePath}') is not in Build Settings.");
            return;
        }
        LastMinigame = minigame;
        Load(minigame.ScenePath);
    }

    public static void ReturnToMainMenu()
    {
        if (!CanReturnToMainMenu) return;
        Load(MinigameCatalogue.Instance.MainMenuScenePath);
    }

    /// <summary>Back to the main menu, opening on its title screen (e.g. nobody has played for a while).</summary>
    public static void ReturnToTitle()
    {
        if (!CanReturnToMainMenu || IsLoading) return;
        titleRequested = true;
        Load(MinigameCatalogue.Instance.MainMenuScenePath);
    }

    private static bool titleRequested;

    /// <summary>The main menu should open on its title screen (asked by <see cref="ReturnToTitle"/>). Clears the request.</summary>
    public static bool ConsumeTitleRequest()
    {
        bool requested = titleRequested;
        titleRequested = false;
        return requested;
    }

    /// <summary>Seconds without input before going back to the title screen (0 = never). From the catalogue.</summary>
    public static float IdleSecondsToTitle
    {
        get
        {
            MinigameCatalogue catalogue = MinigameCatalogue.Instance;
            return catalogue != null ? catalogue.IdleSecondsToTitle : 0f;
        }
    }

    /// <summary>Seconds of countdown shown before an idle return to the title screen.</summary>
    public static float IdleWarningSeconds
    {
        get
        {
            MinigameCatalogue catalogue = MinigameCatalogue.Instance;
            return catalogue != null ? catalogue.IdleWarningSeconds : 0f;
        }
    }

    private static void Load(string scenePath)
    {
        if (IsLoading) return;
        IsLoading = true;
        Runner.Get().StartCoroutine(LoadRoutine(scenePath));
    }

    private static IEnumerator LoadRoutine(string scenePath)
    {
        Runner runner = Runner.Get();
        // A paused minigame left time stopped.
        Time.timeScale = 1f;
        yield return runner.Fade(1f);
        AsyncOperation loading = SceneManager.LoadSceneAsync(scenePath);
        if (loading != null)
            while (!loading.isDone) yield return null;
        // One frame for the new scene's Awake/Start to settle before it shows.
        yield return null;
        IsLoading = false;
        yield return runner.Fade(0f);
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        IsLoading = false;
        LastMinigame = null;
        titleRequested = false;
    }

    /// <summary>Survives scene loads: runs the loading coroutine and draws the black fade on top of everything.</summary>
    private sealed class Runner : MonoBehaviour
    {
        private static Runner instance;
        private CanvasGroup fade;

        public static Runner Get()
        {
            if (instance != null) return instance;
            var go = new GameObject("Scene Flow");
            DontDestroyOnLoad(go);
            instance = go.AddComponent<Runner>();
            instance.BuildFade();
            return instance;
        }

        private void BuildFade()
        {
            var canvas = gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = short.MaxValue;
            fade = gameObject.AddComponent<CanvasGroup>();
            fade.alpha = 0f;
            fade.blocksRaycasts = false;
            var image = new GameObject("Fade", typeof(RectTransform), typeof(Image));
            image.transform.SetParent(transform, false);
            var rect = (RectTransform)image.transform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            image.GetComponent<Image>().color = Color.black;
        }

        public IEnumerator Fade(float target)
        {
            fade.blocksRaycasts = true;
            float start = fade.alpha;
            for (float t = 0f; t < FadeSeconds; t += Time.unscaledDeltaTime)
            {
                fade.alpha = Mathf.Lerp(start, target, t / FadeSeconds);
                yield return null;
            }
            fade.alpha = target;
            fade.blocksRaycasts = target > 0.5f;
        }
    }
}
