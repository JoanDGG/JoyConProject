using UnityEngine;

/// <summary>
/// One minigame: what the main menu shows about it (name, picture, players, description) and the scene
/// that runs it. List it in the <see cref="MinigameCatalogue"/> to make it appear in the main menu.
/// </summary>
[CreateAssetMenu(menuName = "Minigames/Definition")]
public sealed class MinigameDefinition : ScriptableObject
{
    [Header("Main menu")]
    [SerializeField] private string displayName = "New Minigame";
    [SerializeField, TextArea(2, 5)] private string description;
    [Tooltip("Picture for the main menu (16:9 looks best). Empty = the accent color with the name.")]
    [SerializeField] private Sprite thumbnail;
    [Tooltip("Card color, and the main menu background's tint while this minigame is selected.")]
    [SerializeField] private Color accentColor = new Color(0.22f, 0.45f, 0.9f, 1f);
    [Tooltip("Scene loaded when the minigame is picked. Set it with the Scene field; it must be in Build Settings.")]
    [SerializeField] private string scenePath;
    [SerializeField, Range(1, PlayerRoster.MaxSupportedPlayers)] private int minPlayers = 1;
    [SerializeField, Range(1, PlayerRoster.MaxSupportedPlayers)] private int maxPlayers = 1;
    [Tooltip("Shown on the card, e.g. \"Un par de Joy-Con\" or \"Un mando por jugador\". Empty = not shown.")]
    [SerializeField] private string controllersText;
    [Tooltip("Keep it out of the main menu (work in progress).")]
    [SerializeField] private bool hidden;
    [Tooltip("A preview card: the main menu shows it as coming soon (\"Próximamente\") and it can't be picked. " +
             "Needs no scene.")]
    [SerializeField] private bool comingSoon;

    [Header("Playlist (MinigameDirector)")]
    [SerializeField, Min(1f)] private float durationSeconds = 30f;
    [SerializeField, Min(0)] private int pointsToWin;
    [SerializeField] private GameObject scenePrefab;

    public string DisplayName => displayName;
    public string Description => description;
    public Sprite Thumbnail => thumbnail;
    public Color AccentColor => accentColor;
    /// <summary>Project path of the scene, e.g. "Assets/Scenes/Tennis.unity".</summary>
    public string ScenePath => scenePath;
    public int MinPlayers => Mathf.Min(minPlayers, maxPlayers);
    public int MaxPlayers => maxPlayers;
    public string ControllersText => controllersText;
    public bool Hidden => hidden;
    /// <summary>Shown in the main menu as coming soon; it can't be played.</summary>
    public bool ComingSoon => comingSoon;

    public float DurationSeconds => durationSeconds;
    public int PointsToWin => pointsToWin;
    public GameObject ScenePrefab => scenePrefab;

    /// <summary>"1 jugador", "1-2 jugadores", "2-4 jugadores"...</summary>
    public string PlayersText => MinPlayers == MaxPlayers
        ? (MaxPlayers == 1 ? "1 jugador" : $"{MaxPlayers} jugadores")
        : $"{MinPlayers}-{MaxPlayers} jugadores";

    private void OnValidate()
    {
        maxPlayers = Mathf.Clamp(maxPlayers, 1, PlayerRoster.MaxSupportedPlayers);
        minPlayers = Mathf.Clamp(minPlayers, 1, maxPlayers);
    }

#if UNITY_EDITOR
    /// <summary>Editor setup: fills in a new definition (Tools > Minigames > Set Up Main Menu).</summary>
    public void EditorSetUp(string name, string text, string scene, int min, int max, string controllers, Color accent)
    {
        displayName = name;
        description = text;
        scenePath = scene;
        maxPlayers = Mathf.Clamp(max, 1, PlayerRoster.MaxSupportedPlayers);
        minPlayers = Mathf.Clamp(min, 1, maxPlayers);
        controllersText = controllers;
        accentColor = accent;
    }
#endif
}
