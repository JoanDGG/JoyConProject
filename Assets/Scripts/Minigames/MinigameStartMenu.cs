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
public class MinigameStartMenu : MonoBehaviour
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
        "Presiona <b>+</b> para pausar\n" +
        "La partida dura <b>{1}</b> segundos";
    [SerializeField] protected string startPrompt = "Presiona A en el JoyCon derecho para comenzar";
    [SerializeField] protected string syncingPrompt = "Sincronizando Joy-Con…";
    [SerializeField] protected string returnToMenuPrompt = "Presiona A para volver al menú";

    [Header("Result screen")]
    [SerializeField] protected string victoryText = "¡Victoria!";
    [SerializeField] protected string defeatText = "Derrota";
    [SerializeField] protected string drawText = "¡Empate!";
    [Tooltip("Title for games without an opponent (score attack).")]
    [SerializeField] protected string finishedText = "¡Fin de la partida!";
    [Tooltip("Score line for games without an opponent. {0} = score.")]
    [SerializeField] protected string soloScoreFormat = "{0} puntos";
    [Tooltip("Small line under the score when the match ended on time instead of points. Leave empty to hide it.")]
    [SerializeField] protected string timeUpText = "Se acabó el tiempo";
    [SerializeField] protected Color victoryColor = new Color(0.78f, 0.93f, 0.17f, 1f);
    [SerializeField] protected Color defeatColor = new Color(1f, 0.38f, 0.32f, 1f);
    [SerializeField] protected Color drawColor = new Color(0.97f, 0.97f, 0.92f, 1f);
    [SerializeField] protected Color finishedColor = new Color(0.97f, 0.97f, 0.92f, 1f);
    [SerializeField] protected string pauseHintText = "Mantén Y (derecho) o abajo (izquierdo) para recalibrar";

    private sealed class MatchContext : IMinigameContext
    {
        private readonly JoyConInputSource input;
        public float RemainingSeconds { get; set; }
        public int Score { get; private set; }
        public bool IsComplete { get; private set; }
        public string ResultMessage { get; private set; }
        public bool EndedOnTime { get; set; }
        public VirtualControllerState Controller => input != null ? input.State : default;

        public MatchContext(JoyConInputSource inputSource, float duration)
        {
            input = inputSource;
            RemainingSeconds = duration;
        }

        public void AddScore(int amount) => Score = Mathf.Max(0, Score + amount);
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
    public bool IsSyncWindowOpen => syncWindow != null && syncWindow.IsOpen;
    public float RemainingSeconds => context != null ? context.RemainingSeconds : 0f;
    public TMP_Text PromptLabel => promptLabel;
    public TMP_Text TitleLabel => titleLabel;
    /// <summary>How the last finished match ended. Valid from <see cref="MatchEnded"/> on.</summary>
    public MatchOutcome LastOutcome { get; private set; } = MatchOutcome.Finished;
    /// <summary>The minigame this menu drives.</summary>
    public MinigameBehaviour Minigame => minigame;

    private MinigameBehaviour minigame;
    private JoyConInputSource input;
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
        minigame.PrepareForMenus();
        minigame.SetHudVisible(false);

        JoyConCylinderMover[] controllers = GetComponentsInChildren<JoyConCylinderMover>(true);
        foreach (JoyConCylinderMover controller in controllers)
        {
            controller.ConfigureForFirstPersonHand();
            controller.SetDebugReadout(showDebugs);
            if (controller.IsLeftController) leftController = controller;
            else rightController = controller;
        }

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

    private void Update()
    {
        if (context == null)
            return;

        if (recalibrationInProgress && (GyrosCalibrated() || !ControllersConnected()))
            recalibrationInProgress = false;

        // A Joy-Con dropped out or lost its calibration: pause a running match and resync.
        if (!context.IsComplete && !IsSyncWindowOpen && !ControllersReady())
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
            if (rightController != null && rightController.IsConnected
                && rightController.AButtonPressedThisFrame)
                ReturnToMenu();
            return;
        }

        if (!matchStarted)
        {
            if (!IsSyncWindowOpen && ControllersReady() && rightController.AButtonPressedThisFrame)
            {
                StartMatch();
            }
            else if (Time.unscaledTime >= nextMenuUiRefreshTime)
            {
                RefreshMenuUI();
                nextMenuUiRefreshTime = Time.unscaledTime + 0.1f;
            }
            return;
        }

        if (rightController != null && rightController.AButtonPressedThisFrame)
            minigame.OnPrimaryButton();

        if (IsPauseButtonPressed())
        {
            PauseGame();
            return;
        }

        if (!minigame.IsClockPaused)
            context.RemainingSeconds = Mathf.Max(0f, context.RemainingSeconds - Time.deltaTime);
        minigame.Tick(context, Time.deltaTime);
        if (!context.IsComplete && context.RemainingSeconds <= 0f)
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
            if (IsPauseButtonPressed() || (rightController != null && rightController.XButtonPressedThisFrame))
                NudgeSyncWindow();
            return;
        }

        if (WasPressed(toggleAudioButton)) GameFeelSettings.ToggleAudio();
        if (WasPressed(toggleEffectsButton)) GameFeelSettings.ToggleEffects();

        if (rightController != null && rightController.IsConnected && rightController.XButtonPressedThisFrame)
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
        return input != null && input.IsConnected
            && rightController != null && rightController.IsConnected
            && leftController != null && leftController.IsConnected;
    }

    private bool GyrosCalibrated()
    {
        if (!requireGyroCalibration) return true;
        if (rightController == null || !rightController.IsGyroCalibrated) return false;
        return leftController != null && leftController.IsGyroCalibrated;
    }

    private bool ControllersReady() => ControllersConnected() && GyrosCalibrated();

    private void OpenSyncWindow()
    {
        if (syncWindow == null) return;
        syncWindow.Open(leftController, rightController, requireGyroCalibration);
        RefreshMenuUI();
    }

    private void NudgeSyncWindow()
    {
        if (syncWindow != null) syncWindow.Nudge();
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

    private void ReturnToMenu()
    {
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
        ControllerHub.Changed -= RefreshButtonHints;
        if (resumeButton != null) resumeButton.onClick.RemoveListener(ResumeGame);
        if (restartButton != null) restartButton.onClick.RemoveListener(RestartMatch);
        if (recalibrateButtons != null)
        {
            foreach (Button button in recalibrateButtons)
                if (button != null) button.onClick.RemoveListener(RecalibrateControls);
        }
        if (isPaused) Time.timeScale = previousTimeScale;
    }

    private void RefreshMenuUI()
    {
        bool inMenu = !matchStarted && (context == null || !context.IsComplete);
        // The waiting menu steps aside while the sync window is up, then comes back with the start prompt.
        bool showWaiting = inMenu && !IsSyncWindowOpen;
        bool showResult = context != null && context.IsComplete;
        SetPanelVisible(waitingPanel, showWaiting);
        SetPanelVisible(resultPanel, showResult);

        if (inMenu)
            SetTextIfChanged(promptLabel, ControllersReady() ? startPrompt : syncingPrompt);

        if (showResult && resultLabel != null)
            SetTextIfChanged(resultLabel, BuildResultText());
    }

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
