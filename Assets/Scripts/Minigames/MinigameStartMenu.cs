using UnityEngine;
using UnityEngine.Serialization;
using UnityEngine.UI;
using TMPro;

/// <summary>
/// Menu flow shared by every minigame: the controller synchronization window, the waiting menu (title,
/// how to play, start prompt), pause with sound/effects switches, and the result screen.
/// Works with any <see cref="MinigameBehaviour"/> on the same object through its optional hooks
/// (scores, outcome, HUD visibility, primary button). Add it as is, or subclass it for extras.
/// </summary>
[RequireComponent(typeof(JoyConInputSource))]
public partial class MinigameStartMenu : MonoBehaviour
{
    private enum PauseButtonChoice { Plus, Minus }

    [System.Serializable]
    private struct JoyConButtonBinding
    {
        public bool leftJoyCon;
        public JoyConCylinderMover.FaceButton button;

        public JoyConButtonBinding(bool left, JoyConCylinderMover.FaceButton faceButton)
        {
            leftJoyCon = left;
            button = faceButton;
        }
    }

    [SerializeField, Min(10f)] private float matchDuration = 60f;
    [SerializeField] private bool requireGyroCalibration = true;
    [SerializeField] private bool showDebugs;
    [SerializeField] private PauseButtonChoice pauseButton = PauseButtonChoice.Plus;

    [Header("Menus")]
    [Tooltip("Assign a child panel, not the GameObject that has the start menu.")]
    [SerializeField] private GameObject waitingPanel;
    [Tooltip("Assign a separate child panel for the end-of-match message.")]
    [SerializeField] private GameObject resultPanel;
    [SerializeField] private TMP_Text titleLabel;
    [Tooltip("How-to-play text on the waiting menu.")]
    [SerializeField] private TMP_Text instructionsLabel;
    [SerializeField] private TMP_Text promptLabel;
    [SerializeField] private TMP_Text resultLabel;

    [Header("Joy-Con synchronization")]
    [Tooltip("Pop-up that shows connection and calibration. Opens at boot, on recalibration and when a Joy-Con drops out.")]
    [SerializeField] private JoyConSyncWindow syncWindow;
    [Tooltip("Show a small pop-up when a controller looks out of sync (turned backwards or far sideways) and re-align it while it is held still.")]
    [SerializeField] private bool alignmentWarnings = true;
    [Tooltip("Multiplayer (MinigamePlayers): area of the waiting menu where the join lobby is drawn. " +
             "Empty = the lobby covers the screen and hides the waiting panel.")]
    [SerializeField] private RectTransform lobbyArea;
    [Tooltip("Controller pictures for the lobby seat cards (they fill up while calibrating). Empty = a plain shape.")]
    [SerializeField] private Sprite leftControllerIcon;
    [SerializeField] private Sprite rightControllerIcon;

    [Header("Pause")]
    [Tooltip("Optional pause overlay. Create and design it in the Canvas, then assign it here.")]
    [SerializeField] private GameObject pausePanel;
    [SerializeField] private Button resumeButton;
    [SerializeField] private Button restartButton;
    [Tooltip("Assign recalibration buttons from the waiting menu and/or pause panel.")]
    [SerializeField] private Button[] recalibrateButtons;
    [Tooltip("Line on the pause menu that explains how to recalibrate.")]
    [FormerlySerializedAs("recalibrationStatusLabel")]
    [SerializeField] private TMP_Text pauseHintLabel;
    [SerializeField] private PauseSettingsPanel pauseSettings;
    [Tooltip("Joy-Con button that mutes or unmutes the sound while paused.")]
    [SerializeField] private JoyConButtonBinding toggleAudioButton =
        new JoyConButtonBinding(false, JoyConCylinderMover.FaceButton.Down);
    [Tooltip("Joy-Con button that turns visual effects on or off while paused.")]
    [SerializeField] private JoyConButtonBinding toggleEffectsButton =
        new JoyConButtonBinding(true, JoyConCylinderMover.FaceButton.Right);

    [Header("UI text")]
    [SerializeField] protected string menuTitle = "MINIJUEGO";
    [Tooltip("{0} = points to win, {1} = match length in seconds.")]
    [SerializeField, TextArea(3, 8)] protected string howToPlayText =
        "<size=120%><b>CÓMO JUGAR</b></size>\n" +
        "Mueve los Joy-Con para jugar\n" +
        "<b>+</b> pausa  ·  <b>{1}</b> s";
    [SerializeField] protected string startPrompt = "<b>A</b> para empezar";
    [SerializeField] protected string syncingPrompt = "Sincronizando Joy-Con…";
    [SerializeField] protected string returnToMenuPrompt = "<b>A</b> para volver";

    [Header("Result screen")]
    [SerializeField] protected string victoryText = "¡Victoria!";
    [SerializeField] protected string defeatText = "Derrota";
    [SerializeField] protected string drawText = "¡Empate!";
    [Tooltip("Title for games without an opponent (score attack).")]
    [SerializeField] protected string finishedText = "¡Fin de la partida!";
    [Tooltip("Score line for games without an opponent. {0} = score.")]
    [SerializeField] protected string soloScoreFormat = "{0} puntos";
    [Tooltip("Multiplayer result title. {0} = winning player or team.")]
    [SerializeField] protected string winnerFormat = "¡Gana {0}!";
    [Tooltip("Small line under the score when the match ended on time instead of points. Leave empty to hide it.")]
    [SerializeField] protected string timeUpText = "¡Tiempo!";
    [SerializeField] protected Color victoryColor = new Color(0.78f, 0.93f, 0.17f, 1f);
    [SerializeField] protected Color defeatColor = new Color(1f, 0.38f, 0.32f, 1f);
    [SerializeField] protected Color drawColor = new Color(0.97f, 0.97f, 0.92f, 1f);
    [SerializeField] protected Color finishedColor = new Color(0.97f, 0.97f, 0.92f, 1f);
    [SerializeField] protected string pauseHintText = "Mantén <b>Y</b> para recalibrar";

    private sealed class MatchContext : IMinigameContext
    {
        private readonly JoyConInputSource input;
        public float RemainingSeconds { get; set; }
        private readonly PlayerScores scores = new PlayerScores();
        public int Score => scores[0];
        public bool IsComplete { get; private set; }
        public string ResultMessage { get; private set; }
        public bool EndedOnTime { get; set; }
        public VirtualControllerState Controller => input != null ? input.State : default;

        public MatchContext(JoyConInputSource inputSource, float duration)
        {
            input = inputSource;
            RemainingSeconds = duration;
        }

        public void AddScore(int amount) => scores.Add(0, amount);
        public int ScoreOf(int player) => scores[player];
        public void AddScore(int player, int amount) => scores.Add(player, amount);
        public void Complete(string message = "")
        {
            IsComplete = true;
            ResultMessage = message;
        }
    }

    /// <summary>A match started or restarted.</summary>
    public event System.Action MatchStarted;
    /// <summary>The match ended (points or time): player points, opponent points.</summary>
    public event System.Action<int, int> MatchEnded;
    public event System.Action Paused;
    public event System.Action Resumed;
    /// <summary>The waiting menu is shown again after a match.</summary>
    public event System.Action ReturnedToMenu;
    /// <summary>The synchronization window closed with both Joy-Cons connected and calibrated.</summary>
    public event System.Action ControllersSynced;

    public bool IsMatchRunning => matchStarted && !isPaused && context != null && !context.IsComplete;
    public bool IsPaused => isPaused;
    /// <summary>The sync window is up, or the lobby is waiting for a controller to reconnect mid-match.</summary>
    public bool IsSyncWindowOpen => (syncWindow != null && syncWindow.IsOpen) || (lobby != null && lobby.IsReconnecting);
    /// <summary>Player settings of this minigame, or null (one player with a pair).</summary>
    public MinigamePlayers Players => players;
    public float RemainingSeconds => context != null ? context.RemainingSeconds : 0f;
    /// <summary>Length of a match, in seconds.</summary>
    public float MatchDuration => matchDuration;
    public TMP_Text PromptLabel => promptLabel;
    public TMP_Text TitleLabel => titleLabel;
    /// <summary>How the last finished match ended. Valid from <see cref="MatchEnded"/> on.</summary>
    public MatchOutcome LastOutcome { get; private set; } = MatchOutcome.Finished;
    /// <summary>The minigame this menu drives.</summary>
    public MinigameBehaviour Minigame => minigame;

    private MinigameBehaviour minigame;
    private JoyConInputSource input;
    private MinigamePlayers players;
    private PlayerLobby lobbyComponent;
    private bool lobbyActive;
    private Canvas uiCanvas;
    private TMP_FontAsset uiFont;
    // The join lobby while the player settings call for one (several players, or one with a single
    // controller); null with one player and a pair (the sync window is used then).
    private PlayerLobby lobby => lobbyActive ? lobbyComponent : null;
    private readonly System.Collections.Generic.HashSet<JoyConCylinderMover> configuredHands =
        new System.Collections.Generic.HashSet<JoyConCylinderMover>();
    // Player 1's hands (menus, pause and the single-player button bindings use them).
    private JoyConCylinderMover leftController;
    private JoyConCylinderMover rightController;
    private MatchContext context;
    private bool matchStarted;
    private bool hasPlayedMatch;
    private float nextMenuUiRefreshTime;
    private bool isPaused;
    private bool recalibrationInProgress;
    private float previousTimeScale = 1f;

    protected virtual void Awake()
    {
        JoyConDebugSettings.SetEnabled(showDebugs);
        minigame = GetComponent<MinigameBehaviour>();
        input = GetComponent<JoyConInputSource>();
        if (minigame == null)
        {
            Debug.LogError($"{GetType().Name} needs a MinigameBehaviour on the same GameObject.", this);
            enabled = false;
            return;
        }
        // Before anything reads the player settings: the "1 or more players" option may add them.
        SetUpPlayerCountOption();
        minigame.PrepareForMenus();
        minigame.SetHudVisible(false);

        // Who plays and with which controllers. Without MinigamePlayers: one player with a pair.
        players = GetComponent<MinigamePlayers>();
        if (players != null) players.EnsureConfigured();
        else PlayerRoster.Configure(ControllerSetup.Pair, 1, 1, 1);

        ConfigureHandControllers();
        if (players != null) players.RigsChanged += ConfigureHandControllers;

        TMP_Text styleSource = promptLabel != null ? promptLabel : titleLabel;
        uiCanvas = styleSource != null ? styleSource.canvas : GetComponentInChildren<Canvas>(true);
        uiFont = styleSource != null ? styleSource.font : null;
        if (alignmentWarnings)
        {
            ControllerAlignmentWarning warning = GetComponent<ControllerAlignmentWarning>();
            if (warning == null) warning = gameObject.AddComponent<ControllerAlignmentWarning>();
            warning.Initialize(this, uiCanvas, uiFont);
        }

        // Several players, or one player with a single controller: a join lobby replaces the sync window.
        UpdateLobbyMode();
        if (players != null) players.SettingsChanged += HandlePlayerSettingsChanged;

        context = new MatchContext(input, matchDuration);
        minigame.Ended += HandleMatchEnded;
        if (resumeButton != null) resumeButton.onClick.AddListener(ResumeGame);
        if (restartButton != null) restartButton.onClick.AddListener(RestartMatch);
        if (recalibrateButtons != null)
        {
            foreach (Button button in recalibrateButtons)
                if (button != null) button.onClick.AddListener(RecalibrateControls);
        }
        if (syncWindow != null) syncWindow.Closed += HandleSyncWindowClosed;

        SetTextIfChanged(titleLabel, menuTitle);
        SetTextIfChanged(instructionsLabel, FormatHowToPlay());
        SetTextIfChanged(pauseHintLabel, pauseHintText);
        RefreshButtonHints();
        ControllerHub.Changed += RefreshButtonHints;

        SetPanelVisible(pausePanel, false);
        // The window always starts open: it closes itself as soon as both Joy-Cons are ready.
        OpenSyncWindow();
        RefreshMenuUI();
        nextMenuUiRefreshTime = Time.unscaledTime + 0.1f;
    }

    /// <summary>
    /// For minigames that build their UI in code: the labels and panels this menu writes to. Call it
    /// before this menu's Awake (e.g. from a script with an earlier execution order) or right after.
    /// </summary>
    public void SetRuntimeLabels(TMP_Text title, TMP_Text prompt, TMP_Text result, GameObject resultPanelObject)
    {
        titleLabel = title;
        promptLabel = prompt;
        resultLabel = result;
        resultPanel = resultPanelObject;
        if (minigame == null) return; // Awake has not run yet: it will use these.
        SetTextIfChanged(titleLabel, menuTitle);
        RefreshMenuUI();
    }

    /// <summary>Turns the join lobby on or off to match the player settings (they can change in the menu).</summary>
    private void UpdateLobbyMode()
    {
        bool wanted = players != null && (players.IsMultiplayer || players.Controllers == ControllerSetup.Single);
        if (wanted == lobbyActive) return;
        if (wanted && lobbyComponent == null)
        {
            lobbyComponent = GetComponent<PlayerLobby>();
            if (lobbyComponent == null) lobbyComponent = gameObject.AddComponent<PlayerLobby>();
            lobbyComponent.Initialize(players, uiCanvas, lobbyArea, uiFont, requireGyroCalibration, menuTitle);
            lobbyComponent.SetControllerIcons(leftControllerIcon, rightControllerIcon);
            lobbyComponent.ReconnectClosed += HandleSyncWindowClosed;
        }
        if (!wanted && lobbyComponent != null) lobbyComponent.Hide();
        lobbyActive = wanted;
        if (wanted && syncWindow != null) syncWindow.HideImmediate();
    }

    /// <summary>The minigame changed its player settings (e.g. a "1 or 2 players" menu option).</summary>
    private void HandlePlayerSettingsChanged()
    {
        UpdateLobbyMode();
        ConfigureHandControllers();
        if (!matchStarted || context.IsComplete)
        {
            // Back to one player with a pair: the sync window takes over until the pair is ready.
            if (lobby == null && !ControllersReady()) OpenSyncWindow();
            RefreshMenuUI();
        }
    }

    /// <summary>Prepares every hand controller (player rigs included) and finds player 1's hands.</summary>
    private void ConfigureHandControllers()
    {
        configuredHands.RemoveWhere(hand => hand == null);
        foreach (JoyConCylinderMover controller in GetComponentsInChildren<JoyConCylinderMover>(true))
            ConfigureHand(controller);
        if (players != null)
        {
            foreach (PlayerRig rig in players.Rigs)
                if (rig != null)
                    foreach (JoyConCylinderMover controller in rig.Movers) ConfigureHand(controller);
        }

        PlayerRig firstRig = players != null ? players.RigOf(0) : null;
        leftController = rightController = null;
        if (firstRig != null)
        {
            leftController = firstRig.Hand(true);
            rightController = firstRig.Hand(false);
            return;
        }
        foreach (JoyConCylinderMover controller in configuredHands)
        {
            if (controller.PlayerIndex != 0) continue;
            if (controller.IsLeftController) { if (leftController == null) leftController = controller; }
            else if (rightController == null) rightController = controller;
        }
    }

    private void ConfigureHand(JoyConCylinderMover controller)
    {
        if (controller == null || !configuredHands.Add(controller)) return;
        controller.ConfigureForFirstPersonHand();
        controller.SetDebugReadout(showDebugs);
    }

    /// <summary>True when the players setup (MinigamePlayers) drives readiness and buttons instead of player 1's two hands.</summary>
    private bool UsesPlayerRoster => players != null;

    /// <summary>Player 1's confirm button (A on the right controller; the only controller's A for a single controller).</summary>
    private bool ConfirmPressed()
    {
        if (!UsesPlayerRoster)
            return rightController != null && rightController.IsConnected && rightController.AButtonPressedThisFrame;
        Player first = PlayerRoster.Get(0);
        return first != null && first.ConfirmPressed;
    }

    /// <summary>Player 1's back button (X on the right Joy-Con, trigger on a ZapBox).</summary>
    private bool BackPressed()
    {
        if (!UsesPlayerRoster)
            return rightController != null && rightController.IsConnected && rightController.XButtonPressedThisFrame;
        Player first = PlayerRoster.Get(0);
        MotionDevice device = first?.Primary;
        return device != null && device.IsConnected && device.WasPressedThisFrame(MotionButton.Up);
    }

    private void Update()
    {
        if (context == null)
            return;

        AnimateSections();
        UpdateMainMenuReturn();
        if (SceneFlow.IsLoading)
            return;

        // The lobby takes joins (and single-controller choices) only while the waiting menu is up.
        PlayerRoster.JoiningOpen = !matchStarted && !context.IsComplete && !isPaused;
        // During the match, controllers nobody holds are disconnected so they don't delay the ones in use.
        PlayerRoster.InMatch = matchStarted && !context.IsComplete;

        if (recalibrationInProgress && (GyrosCalibrated() || !ControllersConnected()))
            recalibrationInProgress = false;

        // A controller dropped out or lost its calibration: pause a running match and resync.
        // (In the lobby's menu mode the cards already show who is missing.)
        if (!context.IsComplete && !IsSyncWindowOpen && !ControllersReady() && (lobby == null || matchStarted))
        {
            if (matchStarted && !isPaused)
                PauseGame();
            OpenSyncWindow();
        }

        if (isPaused)
        {
            UpdatePaused();
            return;
        }

        if (context.IsComplete)
        {
            // Back to the waiting menu (or lobby) on a press, or by itself after Result Auto Return Seconds.
            if (resultShownAt < 0f) resultShownAt = Time.unscaledTime;
            bool timedOut = resultAutoReturnSeconds > 0f && Time.unscaledTime - resultShownAt >= resultAutoReturnSeconds;
            if (ConfirmPressed() || timedOut)
                ReturnToMenu();
            return;
        }
        resultShownAt = -1f;

        if (!matchStarted)
        {
            if (UpdatePlayerOptions())
            {
                RefreshMenuUI();
                nextMenuUiRefreshTime = Time.unscaledTime + 0.1f;
            }
            else if (!IsSyncWindowOpen && ControllersReady() && ConfirmPressed())
            {
                StartMatch();
            }
            else if (!IsSyncWindowOpen && ControllersReady() && UpdateMenuOptions())
            {
                RefreshMenuUI();
                nextMenuUiRefreshTime = Time.unscaledTime + 0.1f;
            }
            else if (Time.unscaledTime >= nextMenuUiRefreshTime)
            {
                RefreshMenuUI();
                nextMenuUiRefreshTime = Time.unscaledTime + 0.1f;
            }
            return;
        }

        if (!UsesPlayerRoster)
        {
            if (ConfirmPressed()) minigame.OnPrimaryButton();
        }
        else
        {
            System.Collections.Generic.IReadOnlyList<Player> joined = PlayerRoster.Players;
            for (int i = 0; i < joined.Count; i++)
                if (joined[i].ConfirmPressed) minigame.OnPrimaryButton(i);
        }

        if (IsPauseButtonPressed())
        {
            PauseGame();
            return;
        }

        if (!minigame.IsClockPaused)
            context.RemainingSeconds = Mathf.Max(0f, context.RemainingSeconds - Time.deltaTime);
        minigame.Tick(context, Time.deltaTime);
        if (!context.IsComplete && context.RemainingSeconds <= 0f && !minigame.KeepPlayingAfterTime(context))
        {
            context.EndedOnTime = true;
            context.Complete(timeUpText);
            RefreshMenuUI();
            RaiseMatchEnded();
        }
    }

    private void UpdatePaused()
    {
        bool syncing = IsSyncWindowOpen || IsControlRecalibrationActive();
        if (resumeButton != null) resumeButton.interactable = !syncing;
        if (restartButton != null) restartButton.interactable = !syncing;

        if (syncing)
        {
            // The window explains what to do; a press that would leave it just points back at it.
            if (IsPauseButtonPressed() || BackPressed())
                NudgeSyncWindow();
            return;
        }

        if (WasPressed(toggleAudioButton)) GameFeelSettings.ToggleAudio();
        if (WasPressed(toggleEffectsButton)) GameFeelSettings.ToggleEffects();

        if (BackPressed())
        {
            ResumeGame();
            ReturnToMenu();
            return;
        }

        if (IsPauseButtonPressed())
            ResumeGame();
    }

    private void StartMatch()
    {
        matchStarted = true;
        minigame.SetHudVisible(true);
        if (hasPlayedMatch) minigame.Restart(context);
        else minigame.Begin(context);
        hasPlayedMatch = true;
        RefreshMenuUI();
        nextMenuUiRefreshTime = Time.unscaledTime + 0.1f;
        MatchStarted?.Invoke();
    }

    private bool ControllersConnected()
    {
        if (UsesPlayerRoster) return PlayerRoster.EveryoneConnected;
        return input != null && input.IsConnected
            && rightController != null && rightController.IsConnected
            && leftController != null && leftController.IsConnected;
    }

    private bool GyrosCalibrated()
    {
        if (!requireGyroCalibration) return true;
        if (UsesPlayerRoster) return players.EveryoneReady(true);
        if (rightController == null || !rightController.IsGyroCalibrated) return false;
        return leftController != null && leftController.IsGyroCalibrated;
    }

    private bool ControllersReady() => UsesPlayerRoster
        ? players.EveryoneReady(requireGyroCalibration)
        : ControllersConnected() && GyrosCalibrated();

    private void OpenSyncWindow()
    {
        if (lobby != null)
        {
            // Menu: the join lobby. Mid-match: the lobby in reconnect mode, closing once everyone is back.
            lobby.Show(reconnect: matchStarted && !context.IsComplete);
            RefreshMenuUI();
            return;
        }
        if (syncWindow == null) return;
        syncWindow.Open(leftController, rightController, requireGyroCalibration);
        RefreshMenuUI();
    }

    private void NudgeSyncWindow()
    {
        if (syncWindow != null && syncWindow.IsOpen) syncWindow.Nudge();
    }

    private void HandleSyncWindowClosed()
    {
        RefreshMenuUI();
        nextMenuUiRefreshTime = Time.unscaledTime + 0.1f;
        if (ControllersReady())
            ControllersSynced?.Invoke();
    }

    private void HandleMatchEnded(MinigameResult result)
    {
        context?.Complete(result.Message);
        RefreshMenuUI();
        RaiseMatchEnded();
    }

    private float resultShownAt = -1f;

    private void ReturnToMenu()
    {
        resultShownAt = -1f;
        minigame.ResetForMenu();
        matchStarted = false;
        context = new MatchContext(input, matchDuration);
        nextMenuUiRefreshTime = Time.unscaledTime + 0.1f;
        RefreshMenuUI();
        ReturnedToMenu?.Invoke();
    }

    /// <summary>UnityEvent callback for Joy-Con OnTap/OnHold: recalibrates both connected controls from the menu or while paused.</summary>
    public void RecalibrateControls()
    {
        if (JoyConDebugSettings.Enabled)
            Debug.Log("Recalibrating Joy-Con controls", this);
        // Ignored mid-rally so a stray press can't freeze the player's hands.
        if (matchStarted && !isPaused && context != null && !context.IsComplete)
            return;
        if (recalibrationInProgress)
            return;

        if (UsesPlayerRoster)
        {
            // Every player holds their controllers still; the lobby (or sync window) shows progress.
            bool any = false;
            foreach (PlayerRig rig in players.Rigs)
            {
                if (rig == null) continue;
                foreach (JoyConCylinderMover hand in rig.Movers)
                {
                    if (!hand.IsConnected || !hand.RecalibrateControlPose()) continue;
                    ResetLateralMovementToOrigin(hand);
                    any = true;
                }
            }
            recalibrationInProgress = any;
            if (lobby != null) { if (matchStarted && !context.IsComplete) lobby.Show(reconnect: true); RefreshMenuUI(); }
            else OpenSyncWindow();
            return;
        }

        if (leftController != null && rightController != null
            && leftController.IsConnected && rightController.IsConnected
            && leftController.RecalibrateControlPose() && rightController.RecalibrateControlPose())
        {
            ResetLateralMovementToOrigin(leftController);
            ResetLateralMovementToOrigin(rightController);
            recalibrationInProgress = true;
        }
        // Either way the window shows what is happening (or which Joy-Con is missing).
        OpenSyncWindow();
    }

    private static void ResetLateralMovementToOrigin(JoyConCylinderMover controller)
    {
        JoyConAccelerometerPivotMover lateralMover = controller.GetComponent<JoyConAccelerometerPivotMover>();
        if (lateralMover != null)
            lateralMover.ResetToOrigin();
    }

    private bool IsPauseButtonPressed()
    {
        if (UsesPlayerRoster && (PlayerRoster.IsMultiplayer || PlayerRoster.Setup == ControllerSetup.Single))
        {
            // Any player pauses, with + or − (a lone left Joy-Con only has −).
            foreach (Player player in PlayerRoster.Players)
                if (player.WasPressed(MotionButton.Plus) || player.WasPressed(MotionButton.Minus)) return true;
            return false;
        }
        if (rightController == null || !rightController.IsConnected)
            return false;
        return pauseButton == PauseButtonChoice.Plus
            ? rightController.PlusButtonPressedThisFrame
            : rightController.MinusButtonPressedThisFrame;
    }

    private bool WasPressed(JoyConButtonBinding binding)
    {
        JoyConCylinderMover controller = binding.leftJoyCon ? leftController : rightController;
        return controller != null && controller.WasFaceButtonPressedThisFrame(binding.button);
    }

    private void RefreshButtonHints()
    {
        if (pauseSettings != null)
            pauseSettings.SetButtonHints(DescribeButton(toggleAudioButton), DescribeButton(toggleEffectsButton));
    }

    private static string DescribeButton(JoyConButtonBinding binding)
    {
        if (ControllerHub.GetDevice(binding.leftJoyCon) is SimulatedDevice simulated)
        {
            MotionButton button = binding.button switch
            {
                JoyConCylinderMover.FaceButton.Up => MotionButton.Up,
                JoyConCylinderMover.FaceButton.Down => MotionButton.Down,
                JoyConCylinderMover.FaceButton.Left => MotionButton.Left,
                _ => MotionButton.Right,
            };
            return $"{(simulated.IsGamepad ? "Botón" : "Tecla")} {simulated.ButtonName(button)}";
        }
        if (ControllerHub.ActiveFamily == ControllerFamily.ZapBox)
        {
            // ZapBox: Up = trigger, Down = B, Left = grip, Right = A (see ZapBoxDevice).
            string zapButton = binding.button switch
            {
                JoyConCylinderMover.FaceButton.Up => "Gatillo",
                JoyConCylinderMover.FaceButton.Down => "Botón B",
                JoyConCylinderMover.FaceButton.Left => "Grip",
                _ => "Botón A",
            };
            return binding.leftJoyCon ? $"{zapButton} (mando izq.)" : zapButton;
        }
        if (binding.leftJoyCon)
        {
            string arrow = binding.button switch
            {
                JoyConCylinderMover.FaceButton.Up => "arriba",
                JoyConCylinderMover.FaceButton.Down => "abajo",
                JoyConCylinderMover.FaceButton.Left => "izquierda",
                _ => "derecha",
            };
            return $"Flecha {arrow} (Joy-Con izq.)";
        }
        string face = binding.button switch
        {
            JoyConCylinderMover.FaceButton.Up => "X",
            JoyConCylinderMover.FaceButton.Down => "B",
            JoyConCylinderMover.FaceButton.Left => "Y",
            _ => "A",
        };
        return $"Botón {face}";
    }

    private void PauseGame()
    {
        if (isPaused || context == null || context.IsComplete || !matchStarted)
            return;
        previousTimeScale = Time.timeScale;
        isPaused = true;
        Time.timeScale = 0f;
        SetPanelVisible(pausePanel, true);
        Paused?.Invoke();
    }

    private void ResumeGame()
    {
        if (!isPaused) return;
        if (IsSyncWindowOpen || IsControlRecalibrationActive())
        {
            NudgeSyncWindow();
            return;
        }
        Time.timeScale = previousTimeScale;
        isPaused = false;
        SetPanelVisible(pausePanel, false);
        Resumed?.Invoke();
    }

    private bool IsControlRecalibrationActive()
    {
        if (UsesPlayerRoster)
        {
            if (recalibrationInProgress) return true;
            foreach (PlayerRig rig in players.Rigs)
                if (rig != null)
                    foreach (JoyConCylinderMover hand in rig.Movers)
                        if (hand.IsGyroCalibrationActive) return true;
            return false;
        }
        return recalibrationInProgress
            || (leftController != null && leftController.IsGyroCalibrationActive)
            || (rightController != null && rightController.IsGyroCalibrationActive);
    }

    private void RestartMatch()
    {
        if (IsSyncWindowOpen || IsControlRecalibrationActive())
        {
            NudgeSyncWindow();
            return;
        }
        if (context == null || context.IsComplete && !matchStarted)
        {
            ResumeGame();
            return;
        }

        ResumeGame();
        context = new MatchContext(input, matchDuration);
        matchStarted = true;
        hasPlayedMatch = true;
        minigame.SetHudVisible(true);
        minigame.Restart(context);
        RefreshMenuUI();
        MatchStarted?.Invoke();
    }

    protected virtual void OnDestroy()
    {
        if (minigame != null) minigame.Ended -= HandleMatchEnded;
        if (syncWindow != null) syncWindow.Closed -= HandleSyncWindowClosed;
        if (lobbyComponent != null) lobbyComponent.ReconnectClosed -= HandleSyncWindowClosed;
        if (players != null) players.SettingsChanged -= HandlePlayerSettingsChanged;
        if (players != null) players.RigsChanged -= ConfigureHandControllers;
        ControllerHub.Changed -= RefreshButtonHints;
        // The player count option changed the lobby's team button; the next scene starts from the default.
        if (playerCountSettings != null) PlayerRoster.TeamButton = MotionButton.Up;
        if (resumeButton != null) resumeButton.onClick.RemoveListener(ResumeGame);
        if (restartButton != null) restartButton.onClick.RemoveListener(RestartMatch);
        if (recalibrateButtons != null)
        {
            foreach (Button button in recalibrateButtons)
                if (button != null) button.onClick.RemoveListener(RecalibrateControls);
        }
        if (isPaused) Time.timeScale = previousTimeScale;
        PlayerRoster.InMatch = false;
    }

    private void RefreshMenuUI()
    {
        bool inMenu = !matchStarted && (context == null || !context.IsComplete);
        // The waiting menu steps aside while the sync window is up, then comes back with the start prompt.
        // A full-screen lobby replaces it; a lobby drawn in the Lobby Area sits inside it.
        bool showWaiting = inMenu && !IsSyncWindowOpen && (lobby == null || lobbyArea != null);
        if (lobby != null)
        {
            if (inMenu) lobby.Show(reconnect: false);
            else if (!lobby.IsReconnecting) lobby.Hide();
        }
        bool showResult = context != null && context.IsComplete;
        SetPanelVisible(waitingPanel, showWaiting);
        SetPanelVisible(resultPanel, showResult);
        RefreshSections(showWaiting);

        if (inMenu)
        {
            bool ready = ControllersReady();
            // With a lobby, its footer says how to start.
            string prompt = lobby != null ? string.Empty : ready ? startPrompt : syncingPrompt;
            string options = ready && !sectionedMenu ? MenuOptionsText : null;
            string playerOptions = PlayerOptionsText;
            // With cards (Menu Sections) the options are on them; the prompt only says how to start.
            if (!string.IsNullOrEmpty(playerOptions) && lobby == null && !sectionedMenu)
                options = string.IsNullOrEmpty(options) ? playerOptions : $"{playerOptions}\n{options}";
            if (!string.IsNullOrEmpty(options))
                prompt += prompt.Length > 0 ? $"\n<size=65%>{options}</size>" : options;
            SetTextIfChanged(promptLabel, prompt);
            // The sync window and the lobby can cover the waiting panel: they show the player options too.
            if (syncWindow != null) syncWindow.ExtraHint = playerOptions;
            if (lobbyComponent != null)
            {
                lobbyComponent.ExtraHint = sectionedMenu ? null : playerOptions;
                lobbyComponent.SetSections(sectionedMenu ? LobbySections() : null);
            }
        }

        if (showResult && resultLabel != null)
            SetTextIfChanged(resultLabel, BuildResultText());
    }

    // ---- Waiting-menu options for subclasses (e.g. which hand holds the racket) ----

    /// <summary>
    /// Called every frame on the waiting menu while both controllers are ready. Read option buttons
    /// here and return true when an option changed, so the menu text is refreshed.
    /// </summary>
    protected virtual bool UpdateMenuOptions() => false;

    /// <summary>Extra line under the start prompt describing the options (null = none).</summary>
    protected virtual string MenuOptionsText => null;

    /// <summary>
    /// Called every frame on the waiting menu, even while the sync window or the lobby is up and the
    /// controllers are not ready: for options that change who plays (e.g. 1 or 2 players, through
    /// <see cref="MinigamePlayers.Reconfigure"/>). Return true when an option changed. By default: the
    /// built-in player count option (Offer Player Count); call base to keep it when overriding.
    /// </summary>
    protected virtual bool UpdatePlayerOptions() => UpdatePlayerCountOption();

    /// <summary>Line describing the player options, shown in the waiting menu, the sync window and the lobby (null = none).</summary>
    protected virtual string PlayerOptionsText => PlayerCountText;

    protected JoyConCylinderMover LeftController => leftController;
    protected JoyConCylinderMover RightController => rightController;

    /// <summary>The name of a face button for the controller in use ("Flecha derecha (Joy-Con izq.)", "Botón A"...).</summary>
    protected static string DescribeFaceButton(bool leftController, JoyConCylinderMover.FaceButton button) =>
        DescribeButton(new JoyConButtonBinding(leftController, button));

    private void RaiseMatchEnded()
    {
        LastOutcome = minigame.Outcome(context);
        MatchEnded?.Invoke(minigame.PlayerScore(context), minigame.HasOpponent ? minigame.OpponentScore : 0);
    }

    /// <summary>
    /// One result line (victory, defeat, draw or finished), the final score, and the prompt to continue.
    /// Override to show something else.
    /// </summary>
    protected virtual string BuildResultText()
    {
        if (PlayerRoster.IsMultiplayer && PlayerRoster.Count > 1)
            return BuildRankingText();

        MatchOutcome outcome = minigame.Outcome(context);
        int player = minigame.PlayerScore(context);
        string title;
        Color color;
        switch (outcome)
        {
            case MatchOutcome.Victory: title = victoryText; color = victoryColor; break;
            case MatchOutcome.Defeat: title = defeatText; color = defeatColor; break;
            case MatchOutcome.Draw: title = drawText; color = drawColor; break;
            default: title = finishedText; color = finishedColor; break;
        }

        string score;
        if (minigame.HasOpponent)
            score = $"{player}  —  {minigame.OpponentScore}";
        else
        {
            try { score = string.Format(soloScoreFormat, player); }
            catch (System.FormatException) { score = player.ToString(); }
        }

        string reason = context.EndedOnTime && !string.IsNullOrEmpty(timeUpText)
            ? $"\n<size=45%><alpha=#B0>{timeUpText}</size><alpha=#FF>"
            : string.Empty;
        return $"<color=#{ColorUtility.ToHtmlStringRGB(color)}>{title}</color>\n" +
               $"<size=70%>{score}</size>{reason}\n\n" +
               $"<size=60%>{returnToMenuPrompt}</size>";
    }

    /// <summary>
    /// Multiplayer result: the winner (player or team) and everyone's points, best first. Teams are
    /// ranked by the sum of their players' points. Points come from <see cref="MinigameBehaviour.ScoreOf"/>.
    /// </summary>
    protected virtual string BuildRankingText()
    {
        System.Collections.Generic.IReadOnlyList<Player> joined = PlayerRoster.Players;
        bool teams = players != null && players.TeamCount > 1;
        int entries = teams ? players.TeamCount : joined.Count;
        var names = new string[entries];
        var colors = new Color[entries];
        var points = new int[entries];
        for (int i = 0; i < entries; i++)
        {
            names[i] = teams ? players.TeamName(i) : joined[i].Name;
            colors[i] = teams ? players.TeamColor(i) : joined[i].Color;
        }
        for (int i = 0; i < joined.Count; i++)
            points[teams ? Mathf.Clamp(joined[i].Team, 0, entries - 1) : i] += minigame.ScoreOf(context, i);

        var order = new int[entries];
        for (int i = 0; i < entries; i++) order[i] = i;
        System.Array.Sort(order, (a, b) => points[b] != points[a] ? points[b].CompareTo(points[a]) : a.CompareTo(b));

        bool tie = entries > 1 && points[order[0]] == points[order[1]];
        string title = tie ? drawText : Format(winnerFormat, names[order[0]]);
        Color titleColor = tie ? drawColor : colors[order[0]];

        var text = new System.Text.StringBuilder();
        text.Append($"<color=#{ColorUtility.ToHtmlStringRGB(titleColor)}>{title}</color>\n<size=55%>");
        int place = 0;
        for (int i = 0; i < entries; i++)
        {
            if (i == 0 || points[order[i]] != points[order[i - 1]]) place = i + 1;
            int entry = order[i];
            text.Append($"<color=#{ColorUtility.ToHtmlStringRGB(colors[entry])}>{place}º  {names[entry]}</color>  —  {points[entry]}\n");
        }
        text.Append("</size>");
        if (context.EndedOnTime && !string.IsNullOrEmpty(timeUpText))
            text.Append($"<size=45%><alpha=#B0>{timeUpText}</size><alpha=#FF>\n");
        text.Append($"\n<size=60%>{returnToMenuPrompt}</size>");
        return text.ToString();
    }

    private static string Format(string format, object value)
    {
        try { return string.Format(format, value); }
        catch (System.FormatException) { return format; }
    }

    private string FormatHowToPlay()
    {
        try { return string.Format(howToPlayText, minigame.PointsToWin, Mathf.RoundToInt(matchDuration)); }
        catch (System.FormatException) { return howToPlayText; }
    }

    private static void SetTextIfChanged(TMP_Text label, string value)
    {
        if (label != null && label.text != value)
            label.text = value;
    }

    private static void SetPanelVisible(GameObject panel, bool visible)
    {
        if (panel != null)
            UIPanelFader.SetVisible(panel, visible);
    }
}
