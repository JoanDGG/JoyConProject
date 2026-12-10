using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>How the screen is shared when several people play.</summary>
public enum CameraLayout
{
    [InspectorName("Shared screen (the camera frames every player)")] SharedScreen,
    [InspectorName("Turn based (full screen on the player whose turn it is)")] TurnBased,
    [InspectorName("Split screen (one view per player)")] SplitScreen,
    [InspectorName("Split screen per team (one view per team)")] SplitByTeam,
}

/// <summary>
/// Says how many people can play a minigame and how: controllers per player (a pair or a single
/// one), minimum and maximum players, teams, and the camera layout for each player count.
/// It spawns a <see cref="PlayerRig"/> per player and keeps track of turns.
/// <para>
/// Add it next to the minigame and its start menu. Without it a minigame is one player with a
/// pair of controllers, as before. With Max Players above 1 the start menu shows a join lobby
/// (press a button to join) instead of the sync window. <see cref="MinigameCameraRig"/> applies the
/// camera layout.
/// </para>
/// </summary>
[DisallowMultipleComponent]
public sealed class MinigamePlayers : MonoBehaviour
{
    [Header("Players")]
    [Tooltip("Pair: each player holds two controllers (one per hand). Single: one controller each.")]
    [SerializeField] private ControllerSetup controllers = ControllerSetup.Pair;
    [SerializeField, Range(1, PlayerRoster.MaxSupportedPlayers)] private int minPlayers = 1;
    [Tooltip("1 = single-player game (no lobby).")]
    [SerializeField, Range(1, PlayerRoster.MaxSupportedPlayers)] private int maxPlayers = 1;
    [Tooltip("Teams for team games and 'Split screen per team'. 1 = everyone plays for themselves. " +
             "Players are spread over the teams when they join and change team with Up in the lobby.")]
    [SerializeField, Range(1, 4)] private int teams = 1;

    [Header("Player rigs")]
    [Tooltip("Rig already in the scene for player 1 (e.g. the First Person Player). Empty = player 1 is spawned from the prefab too.")]
    [SerializeField] private PlayerRig playerOneRig;
    [Tooltip("Spawned for every other player (and for player 1 if Player One Rig is empty).")]
    [SerializeField] private PlayerRig playerRigPrefab;
    [Tooltip("Where each player's rig appears, by seat (player 1 = first). Missing ones are placed in a row.")]
    [SerializeField] private Transform[] spawnPoints;
    [Tooltip("Distance between rigs placed in a row when there are not enough spawn points.")]
    [SerializeField, Min(0f)] private float rowSpacing = 2f;

    [Header("Camera layout by player count")]
    [Tooltip("One player: Turn Based = full screen on the player (their own camera if the rig has one); Shared Screen = the shared camera.")]
    [SerializeField] private CameraLayout onePlayer = CameraLayout.TurnBased;
    [SerializeField] private CameraLayout twoPlayers = CameraLayout.SharedScreen;
    [SerializeField] private CameraLayout threePlayers = CameraLayout.SharedScreen;
    [SerializeField] private CameraLayout fourOrMorePlayers = CameraLayout.SharedScreen;

    [Header("Text")]
    [Tooltip("{0} = team letter (A, B...).")]
    [SerializeField] private string teamNameFormat = "Equipo {0}";

    /// <summary>Rigs were spawned, removed or re-seated (players joined or left).</summary>
    public event Action RigsChanged;
    /// <summary>The player whose turn it is changed (index from 0).</summary>
    public event Action<int> TurnChanged;

    private readonly List<PlayerRig> rigs = new List<PlayerRig>();
    private bool configured;
    private int activePlayer;

    public ControllerSetup Controllers => controllers;
    public int MinPlayers => Mathf.Min(minPlayers, maxPlayers);
    public int MaxPlayers => maxPlayers;
    public int TeamCount => Mathf.Clamp(teams, 1, maxPlayers);
    public bool IsMultiplayer => maxPlayers > 1;
    /// <summary>Joined players (always 1 in single-player games).</summary>
    public int PlayerCount => PlayerRoster.Count;
    public IReadOnlyList<Player> Players => PlayerRoster.Players;
    /// <summary>One rig per joined player, in seat order.</summary>
    public IReadOnlyList<PlayerRig> Rigs => rigs;
    public PlayerRig RigOf(int playerIndex) => playerIndex >= 0 && playerIndex < rigs.Count ? rigs[playerIndex] : null;

    /// <summary>Camera layout for the current number of players.</summary>
    public CameraLayout CurrentLayout => LayoutFor(PlayerCount);

    public CameraLayout LayoutFor(int playerCount) => playerCount <= 1 ? onePlayer
        : playerCount == 2 ? twoPlayers
        : playerCount == 3 ? threePlayers
        : fourOrMorePlayers;

    public string TeamName(int team)
    {
        string letter = ((char)('A' + Mathf.Clamp(team, 0, 25))).ToString();
        try { return string.Format(teamNameFormat, letter); }
        catch (FormatException) { return teamNameFormat + " " + letter; }
    }

    public Color TeamColor(int team) => PlayerRoster.ColorOf(team);

    // ---- Turns -----------------------------------------------------------------------------------

    /// <summary>The player whose turn it is (index from 0). Turn-based cameras follow this player.</summary>
    public int ActivePlayer => PlayerCount == 0 ? 0 : Mathf.Clamp(activePlayer, 0, PlayerCount - 1);
    public Player ActivePlayerInfo => PlayerRoster.Get(ActivePlayer);

    /// <summary>Gives the turn to the next player (wraps around). Returns the new active player.</summary>
    public int NextTurn()
    {
        SetActivePlayer(PlayerCount == 0 ? 0 : (ActivePlayer + 1) % PlayerCount);
        return ActivePlayer;
    }

    public void SetActivePlayer(int playerIndex)
    {
        int clamped = PlayerCount == 0 ? 0 : Mathf.Clamp(playerIndex, 0, PlayerCount - 1);
        if (clamped == activePlayer) return;
        activePlayer = clamped;
        TurnChanged?.Invoke(activePlayer);
    }

    // ---- Setup -----------------------------------------------------------------------------------

    private Func<int, PlayerRig> rigFactory;

    /// <summary>
    /// Builds a player's rig in code (index from 0) when there is no Player Rig Prefab, e.g. for
    /// procedural avatars. Set it in Awake.
    /// </summary>
    public Func<int, PlayerRig> RigFactory
    {
        get => rigFactory;
        set
        {
            rigFactory = value;
            if (configured) SyncRigs();
        }
    }

    /// <summary>The player settings changed at runtime (<see cref="Reconfigure"/>): lobby or sync window, camera layouts.</summary>
    public event Action SettingsChanged;

    /// <summary>
    /// Changes how many play and how they hold the controllers while the game runs, e.g. a "1 or 2
    /// players" choice in the waiting menu. Joined players are kept when they still fit (see
    /// <see cref="PlayerRoster.Configure"/>); going between one and several players starts over.
    /// </summary>
    /// <param name="teamCount">Teams (1 = everyone for themselves); 0 = keep the current setting.</param>
    public void Reconfigure(ControllerSetup controllerSetup, int min, int max, int teamCount = 0)
    {
        controllers = controllerSetup;
        maxPlayers = Mathf.Clamp(max, 1, PlayerRoster.MaxSupportedPlayers);
        minPlayers = Mathf.Clamp(min, 1, maxPlayers);
        if (teamCount > 0) teams = teamCount;
        teams = Mathf.Clamp(teams, 1, Mathf.Min(4, maxPlayers));
        if (!configured)
        {
            EnsureConfigured();
        }
        else
        {
            PlayerRoster.Configure(controllers, MinPlayers, maxPlayers, TeamCount);
            SyncRigs();
        }
        SettingsChanged?.Invoke();
    }

    /// <summary>Sets the camera layout for each player count (for minigames set up in code).</summary>
    public void SetLayouts(CameraLayout one, CameraLayout two, CameraLayout three, CameraLayout fourOrMore)
    {
        onePlayer = one;
        twoPlayers = two;
        threePlayers = three;
        fourOrMorePlayers = fourOrMore;
        if (configured) SettingsChanged?.Invoke();
    }

    /// <summary>Sets player 1's rig already in the scene (for minigames set up in code).</summary>
    public void SetPlayerOneRig(PlayerRig rig)
    {
        if (playerOneRig == rig) return;
        if (rigs.Count > 0 && rigs[0] == playerOneRig) rigs.RemoveAt(0);
        playerOneRig = rig;
        if (configured) SyncRigs();
    }

    /// <summary>Sets where each player's rig appears, by seat (for minigames set up in code).</summary>
    public void SetSpawnPoints(params Transform[] points) => spawnPoints = points;

    /// <summary>Applies the player settings to <see cref="PlayerRoster"/>. Safe to call more than once.</summary>
    public void EnsureConfigured()
    {
        if (configured) return;
        configured = true;
        PlayerRoster.Configure(controllers, MinPlayers, maxPlayers, TeamCount);
        PlayerRoster.Changed += SyncRigs;
        SyncRigs();
    }

    private void Awake() => EnsureConfigured();

    private void OnDestroy()
    {
        PlayerRoster.Changed -= SyncRigs;
        if (PlayerRoster.IsMultiplayer) PlayerRoster.JoiningOpen = false;
    }

    private void OnValidate()
    {
        maxPlayers = Mathf.Clamp(maxPlayers, 1, PlayerRoster.MaxSupportedPlayers);
        minPlayers = Mathf.Clamp(minPlayers, 1, maxPlayers);
        teams = Mathf.Clamp(teams, 1, Mathf.Min(4, maxPlayers));
    }

    /// <summary>One rig per joined player: spawns the missing ones, removes extra ones, re-seats the rest.</summary>
    private void SyncRigs()
    {
        int count = PlayerRoster.Count;
        while (rigs.Count > count)
        {
            PlayerRig extra = rigs[rigs.Count - 1];
            rigs.RemoveAt(rigs.Count - 1);
            if (extra != null && extra != playerOneRig) Destroy(extra.gameObject);
            else if (extra != null) extra.gameObject.SetActive(false);
        }
        for (int i = rigs.Count; i < count; i++)
        {
            PlayerRig rig = CreateRig(i);
            if (rig == null) break;
            rigs.Add(rig);
        }
        bool changed = false;
        for (int i = 0; i < rigs.Count; i++)
        {
            if (rigs[i] == null) continue;
            if (!rigs[i].gameObject.activeSelf) rigs[i].gameObject.SetActive(true);
            if (rigs[i].PlayerIndex != i)
            {
                rigs[i].Bind(i);
                changed = true;
            }
        }
        if (activePlayer >= count) activePlayer = 0;
        if (changed || rigs.Count != lastRigCount)
        {
            lastRigCount = rigs.Count;
            RigsChanged?.Invoke();
        }
    }

    private int lastRigCount = -1;

    private PlayerRig CreateRig(int index)
    {
        if (index == 0 && playerOneRig != null) return playerOneRig;
        if (playerRigPrefab == null && rigFactory != null)
        {
            PlayerRig built = rigFactory(index);
            if (built != null)
            {
                GetSpawnPose(index, out Vector3 spawnPosition, out Quaternion spawnRotation);
                built.transform.SetParent(transform, false);
                built.transform.SetPositionAndRotation(spawnPosition, spawnRotation);
                return built;
            }
        }
        if (playerRigPrefab == null)
        {
            if (index > 0 && rigFactory == null)
                Debug.LogWarning($"{name}: assign a Player Rig Prefab to spawn players 2 and up.", this);
            return null;
        }
        GetSpawnPose(index, out Vector3 position, out Quaternion rotation);
        PlayerRig rig = Instantiate(playerRigPrefab, position, rotation, transform);
        rig.name = playerRigPrefab.name;
        return rig;
    }

    private void GetSpawnPose(int index, out Vector3 position, out Quaternion rotation)
    {
        if (spawnPoints != null && index < spawnPoints.Length && spawnPoints[index] != null)
        {
            position = spawnPoints[index].position;
            rotation = spawnPoints[index].rotation;
            return;
        }
        Transform origin = playerOneRig != null ? playerOneRig.transform : transform;
        float offset = (index - (maxPlayers - 1) * 0.5f) * rowSpacing;
        position = origin.position + origin.right * offset;
        rotation = origin.rotation;
    }

    // ---- Readiness -------------------------------------------------------------------------------

    /// <summary>
    /// Enough players joined, each holds all their controllers connected and (if asked) calibrated.
    /// </summary>
    public bool EveryoneReady(bool requireCalibration)
    {
        if (!PlayerRoster.EveryoneConnected) return false;
        int count = PlayerRoster.Count;
        if (count < MinPlayers) return false;
        for (int i = 0; i < count; i++)
        {
            PlayerRig rig = RigOf(i);
            // Without a rig there is nothing to calibrate: connected is enough.
            if (rig != null && !rig.IsReady(requireCalibration)) return false;
        }
        return true;
    }

    /// <summary>Restarts the gyro calibration of every player's controllers.</summary>
    public void RecalibrateAll()
    {
        foreach (PlayerRig rig in rigs)
            if (rig != null) rig.Recalibrate();
    }
}
