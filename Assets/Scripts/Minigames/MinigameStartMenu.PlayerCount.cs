using UnityEngine;
using UnityEngine.Serialization;

// The "1 or more players" option of the waiting menu, shared by every first-person minigame.
public partial class MinigameStartMenu
{
    [Header("Player count option")]
    [Tooltip("Lets the waiting menu switch between 1 player (a pair of controllers) and several players (one " +
             "controller each, split screen). The minigame must say which rig is its First Person Player " +
             "(MinigameBehaviour.FirstPersonPlayer): players 2 and up are copies of it.")]
    [FormerlySerializedAs("allowTwoPlayers")]
    [SerializeField] private bool offerPlayerCount;
    [Tooltip("Most players in the several-players mode.")]
    [SerializeField, Range(2, PlayerRoster.MaxSupportedPlayers)] private int maxPlayersTogether = 2;
    [Tooltip("Button that switches the player count, on any controller of a player in the menu.")]
    [FormerlySerializedAs("playersButton")]
    [SerializeField] private JoyConCylinderMover.FaceButton playerCountButton = JoyConCylinderMover.FaceButton.Up;
    [Tooltip("{0} = the current choice, {1} = the button that changes it.")]
    [FormerlySerializedAs("playersText")]
    [SerializeField] private string playerCountText = "Jugadores: <b>{0}</b>   ({1})";
    [FormerlySerializedAs("onePlayerName")]
    [SerializeField] private string soloName = "1";
    [Tooltip("Adds a choice to the player count option: 1 player holding ONE controller (it moves and plays), against the " +
             "AI. The minigame sees PlayerMode.Solo with PlayerRoster.Setup = Single.")]
    [SerializeField] private bool offerSoloOneController = true;
    [SerializeField] private string soloOneControllerName = "1 · un mando";
    [Tooltip("Offers 1 player holding a pair of controllers. Off (with Offer Solo One Controller on) = 1 player always " +
             "plays with one controller, and the choice is just called Solo Name.")]
    [SerializeField] private bool offerSoloPair = true;
    [Tooltip("{0} = how many can play (\"2\" or \"2-4\").")]
    [FormerlySerializedAs("twoPlayersName")]
    [SerializeField] private string multiplayerName = "{0}";
    [Tooltip("Split screen with player 1 on the right half and player 2 on the left (the lobby cards follow). " +
             "Only used when this option adds the camera rig.")]
    [SerializeField] private bool playerOneOnRight = true;
    [Tooltip("Give each player a body in their color (a copy of the minigame's PlayerBodyTemplate, or a capsule), so " +
             "the others see where they are. Their own camera only shows its shadow. Not used when the rig has a character (PlayerAvatar).")]
    [SerializeField] private bool playerBodies = true;

    [Header("Team mode (player count option)")]
    [Tooltip("Adds a third choice to the player count option: two teams (e.g. 2 against 2), one controller each. " +
             "Players pick their team in the lobby. The minigame gets PlayerMode.Teams (MinigameBehaviour.SetPlayerMode).")]
    [SerializeField] private bool offerTeamMode;
    [SerializeField, Range(1, PlayerRoster.MaxSupportedPlayers / 2)] private int playersPerTeam = 2;
    [Tooltip("Players needed to start in team mode (2 × Players Per Team = full teams; fewer allows uneven ones).")]
    [SerializeField, Range(2, PlayerRoster.MaxSupportedPlayers)] private int teamModeMinPlayers = 4;
    [Tooltip("{0} = players per team.")]
    [SerializeField] private string teamModeName = "{0} vs {0}";
    [Tooltip("Button that changes team in the lobby. Not the player count button, which already uses its own.")]
    [SerializeField] private JoyConCylinderMover.FaceButton teamButton = JoyConCylinderMover.FaceButton.Left;

    private MinigamePlayers playerCountSettings;
    private PlayerRig playerOneRig;
    private PlayerMode playerMode;
    private bool soloOneController;
    private bool SoloPairOffered => offerSoloPair || !offerSoloOneController;
    private string SoloChoiceName => soloOneController && SoloPairOffered ? soloOneControllerName : soloName;

    /// <summary>A several-players mode is chosen (on their own or in teams).</summary>
    public bool MultiplayerModeChosen => playerMode != PlayerMode.Solo;
    /// <summary>The player mode chosen with the player count option.</summary>
    public PlayerMode PlayerModeChosen => playerMode;
    /// <summary>1 player with a single controller (the "1 · un mando" choice).</summary>
    public bool SoloOneControllerChosen => playerMode == PlayerMode.Solo && soloOneController;

    /// <summary>Where the chosen player count is remembered between sessions.</summary>
    protected virtual string PlayerCountPrefsKey => minigame.GetType().Name + ".PlayerCount";

    /// <summary>
    /// Builds the several-players setup around the minigame's First Person Player: a <see cref="PlayerRig"/>
    /// on it, a <see cref="MinigamePlayers"/> that copies it for players 2 and up and a
    /// <see cref="MinigameCameraRig"/>. A <see cref="MinigamePlayers"/> already on the object is used as is.
    /// </summary>
    private void SetUpPlayerCountOption()
    {
        if (!offerPlayerCount) return;
        Transform root = minigame.FirstPersonPlayer;
        if (root == null)
        {
            Debug.LogWarning($"{GetType().Name}: 'Offer Player Count' needs {minigame.GetType().Name} to override " +
                             "FirstPersonPlayer; the option is off.", this);
            return;
        }

        playerOneRig = PlayerRigBuilder.EnsureRig(root);
        // Before the copies are made, so each copy gets a body of its own. A character (PlayerAvatar) is the body
        // when the rig has one.
        if (playerBodies && !PlayerAvatar.ShowsCharacter(root))
        {
            Renderer body = PlayerRigBuilder.CreateBody(root, playerOneRig.OwnCamera, minigame.PlayerBodyTemplate);
            if (body != null) playerOneRig.SetHiddenFromOwnCamera(body);
        }

        playerCountSettings = GetComponent<MinigamePlayers>();
        if (playerCountSettings == null)
        {
            playerCountSettings = gameObject.AddComponent<MinigamePlayers>();
            // 1 player: their own first-person view. Several: one part of the screen each.
            playerCountSettings.SetLayouts(CameraLayout.TurnBased, CameraLayout.SplitScreen,
                CameraLayout.SplitScreen, CameraLayout.SplitScreen);
            playerCountSettings.SetPlayerOneRig(playerOneRig);
            playerCountSettings.SetSpawnPoints(CreateSpawnPoints(root));
            playerCountSettings.RigFactory = index =>
            {
                PlayerRig copy = PlayerRigBuilder.CopyRig(root);
                if (copy != null) minigame.ConfigureCopiedRig(copy, index);
                return copy;
            };
        }
        if (GetComponent<MinigameCameraRig>() == null)
            gameObject.AddComponent<MinigameCameraRig>().PlayerOneOnRight = playerOneOnRight;

        // The player count button would also change team in the lobby: teams use their own button.
        PlayerRoster.TeamButton = ToMotionButton(teamButton);
        int saved = PlayerPrefs.GetInt(PlayerCountPrefsKey, 1);
        soloOneController = (saved == 4 || (saved <= 1 && !SoloPairOffered)) && offerSoloOneController;
        playerMode = soloOneController ? PlayerMode.Solo
            : saved == 3 && offerTeamMode ? PlayerMode.Teams : saved >= 2 && saved != 4 ? PlayerMode.Multiplayer : PlayerMode.Solo;
        ApplyPlayerCount();
    }

    /// <summary>Player 1 stands on their rig; the others where the minigame says (or in a row next to player 1).</summary>
    private Transform[] CreateSpawnPoints(Transform root)
    {
        var points = new Transform[Mathf.Max(maxPlayersTogether, offerTeamMode ? playersPerTeam * 2 : 0)];
        points[0] = root;
        for (int i = 1; i < points.Length; i++)
        {
            if (!minigame.TryGetSpawnPose(i, out Vector3 position, out Quaternion rotation)) continue;
            Transform spawn = new GameObject($"Player {i + 1} Spawn").transform;
            spawn.SetParent(transform, false);
            spawn.SetPositionAndRotation(position, rotation);
            points[i] = spawn;
        }
        return points;
    }

    private void ApplyPlayerCount()
    {
        if (playerCountSettings == null) return;
        switch (playerMode)
        {
            case PlayerMode.Teams:
                int full = playersPerTeam * 2;
                playerCountSettings.Reconfigure(ControllerSetup.Single, Mathf.Clamp(teamModeMinPlayers, 2, full), full, 2);
                break;
            case PlayerMode.Multiplayer:
                playerCountSettings.Reconfigure(ControllerSetup.Single, 2, maxPlayersTogether, 1);
                break;
            default:
                playerCountSettings.Reconfigure(soloOneController ? ControllerSetup.Single : ControllerSetup.Pair, 1, 1, 1);
                break;
        }
        minigame.SetPlayerMode(playerMode);
        // Several players: player 1's controllers take their color too. Alone: their own red and blue.
        PlayerRigBuilder.SetTinted(playerOneRig, playerMode != PlayerMode.Solo);
    }

    private bool UpdatePlayerCountOption()
    {
        if (playerCountSettings == null || !PlayerCountButtonPressed()) return false;
        // 1 (pair) → 1 (one controller, if offered) → several → teams (if offered) → 1.
        if (playerMode == PlayerMode.Solo && !soloOneController && offerSoloOneController)
            soloOneController = true;
        else
        {
            soloOneController = false;
            playerMode = playerMode switch
            {
                PlayerMode.Solo => PlayerMode.Multiplayer,
                PlayerMode.Multiplayer when offerTeamMode => PlayerMode.Teams,
                _ => PlayerMode.Solo,
            };
            // Without the pair choice, 1 player is always the one-controller one.
            soloOneController = playerMode == PlayerMode.Solo && !SoloPairOffered;
        }
        PlayerPrefs.SetInt(PlayerCountPrefsKey, SoloOneControllerChosen ? 4
            : playerMode == PlayerMode.Teams ? 3 : playerMode == PlayerMode.Multiplayer ? 2 : 1);
        ApplyPlayerCount();
        return true;
    }

    private bool PlayerCountButtonPressed()
    {
        if (playerMode == PlayerMode.Solo && !soloOneController)
            return PressedOn(LeftController) || PressedOn(RightController);
        MotionButton button = ToMotionButton(playerCountButton);
        foreach (Player player in PlayerRoster.Players)
            if (!player.JoinedThisFrame && player.WasPressed(button)) return true;
        return false;
    }

    private bool PressedOn(JoyConCylinderMover controller) =>
        controller != null && controller.WasFaceButtonPressedThisFrame(playerCountButton);

    private static MotionButton ToMotionButton(JoyConCylinderMover.FaceButton button) => button switch
    {
        JoyConCylinderMover.FaceButton.Up => MotionButton.Up,
        JoyConCylinderMover.FaceButton.Down => MotionButton.Down,
        JoyConCylinderMover.FaceButton.Left => MotionButton.Left,
        _ => MotionButton.Right,
    };

    /// <summary>The player count choice's name ("1", "2", "2 vs 2"...), or null without the option.</summary>
    protected string PlayerCountChoice
    {
        get
        {
            if (playerCountSettings == null) return null;
            string howMany = maxPlayersTogether > 2 ? $"2-{maxPlayersTogether}" : "2";
            return playerMode switch
            {
                PlayerMode.Teams => FormatOrRaw(teamModeName, playersPerTeam),
                PlayerMode.Multiplayer => FormatOrRaw(multiplayerName, howMany),
                _ => SoloChoiceName,
            };
        }
    }

    private string PlayerCountText
    {
        get
        {
            if (playerCountSettings == null) return null;
            string buttons = $"{DescribeFaceButton(true, playerCountButton)} / {DescribeFaceButton(false, playerCountButton)}";
            string howMany = maxPlayersTogether > 2 ? $"2-{maxPlayersTogether}" : "2";
            string choice = playerMode switch
            {
                PlayerMode.Teams => FormatOrRaw(teamModeName, playersPerTeam),
                PlayerMode.Multiplayer => FormatOrRaw(multiplayerName, howMany),
                _ => SoloChoiceName,
            };
            try { return string.Format(playerCountText, choice, buttons); }
            catch (System.FormatException) { return playerCountText; }
        }
    }

    private static string FormatOrRaw(string format, object value)
    {
        try { return string.Format(format, value); }
        catch (System.FormatException) { return format; }
    }
}
