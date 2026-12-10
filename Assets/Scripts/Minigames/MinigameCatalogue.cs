using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Every minigame the main menu offers, in order, and where the main menu scene is. Lives in
/// <c>Resources/MinigameCatalogue</c> so any scene can find it (e.g. to return to the main menu).
/// Tools > Minigames > Set Up Main Menu creates it.
/// </summary>
[CreateAssetMenu(menuName = "Minigames/Catalogue")]
public sealed class MinigameCatalogue : ScriptableObject
{
    public const string ResourcePath = "MinigameCatalogue";

    [Tooltip("Scene of the main menu. Minigames show \"back to main menu\" when it is in Build Settings.")]
    [SerializeField] private string mainMenuScenePath = "Assets/Scenes/MainMenu.unity";
    [Tooltip("In the order the main menu shows them.")]
    [SerializeField] private List<MinigameDefinition> minigames = new List<MinigameDefinition>();
    [Tooltip("Seconds without any input before the game goes back to the title screen: from the main menu, " +
             "and from a minigame's waiting menu, result screen or pause (never during a match). 0 = never.")]
    [SerializeField, Min(0f)] private float idleSecondsToTitle = 90f;
    [Tooltip("For the last seconds before going back, a countdown warns about it.")]
    [SerializeField, Min(0f)] private float idleWarningSeconds = 10f;

    public string MainMenuScenePath => mainMenuScenePath;
    public float IdleSecondsToTitle => idleSecondsToTitle;
    public float IdleWarningSeconds => idleWarningSeconds;
    public IReadOnlyList<MinigameDefinition> Minigames => minigames;

    private static MinigameCatalogue instance;
    private static bool searched;

    /// <summary>The catalogue in Resources, or null if the project has none.</summary>
    public static MinigameCatalogue Instance
    {
        get
        {
            if (instance == null && !searched)
            {
                searched = true;
                instance = Resources.Load<MinigameCatalogue>(ResourcePath);
            }
            return instance;
        }
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        instance = null;
        searched = false;
    }

    /// <summary>The minigames shown in the main menu (not hidden, with a definition).</summary>
    public void GetVisible(List<MinigameDefinition> results)
    {
        results.Clear();
        foreach (MinigameDefinition minigame in minigames)
            if (minigame != null && !minigame.Hidden) results.Add(minigame);
    }

    /// <summary>The minigame whose scene is <paramref name="scenePath"/>, or null.</summary>
    public MinigameDefinition FindByScene(string scenePath)
    {
        foreach (MinigameDefinition minigame in minigames)
            if (minigame != null && minigame.ScenePath == scenePath) return minigame;
        return null;
    }

#if UNITY_EDITOR
    public void EditorAdd(MinigameDefinition minigame)
    {
        if (minigame != null && !minigames.Contains(minigame)) minigames.Add(minigame);
    }
#endif
}
