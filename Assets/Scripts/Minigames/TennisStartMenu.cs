using UnityEngine;
using UnityEngine.UI;
using TMPro;

/// <summary>Waits for both Joy-Cons and gyro calibration, then starts the attached tennis match on A.</summary>
[RequireComponent(typeof(TennisMinigame))]
[RequireComponent(typeof(JoyConInputSource))]
public sealed class TennisStartMenu : MonoBehaviour
{
    [SerializeField, Min(10f)] private float matchDuration = 60f;
    [SerializeField] private bool requireGyroCalibration = true;

    [Header("UI references")]
    [Tooltip("Assign a child panel, not the GameObject that has TennisStartMenu.")]
    [SerializeField] private GameObject waitingPanel;
    [Tooltip("Assign a separate child panel for the end-of-match message.")]
    [SerializeField] private GameObject resultPanel;
    [SerializeField] private TMP_Text titleLabel;
    [SerializeField] private TMP_Text leftControllerStatusLabel;
    [SerializeField] private TMP_Text rightControllerStatusLabel;
    [SerializeField] private TMP_Text leftCalibrationCountdownLabel;
    [SerializeField] private TMP_Text rightCalibrationCountdownLabel;
    [SerializeField] private Slider leftCalibrationProgressBar;
    [SerializeField] private Slider rightCalibrationProgressBar;
    [SerializeField] private TMP_Text promptLabel;
    [SerializeField] private TMP_Text resultLabel;

    [Header("UI text")]
    [SerializeField] private string menuTitle = "PARTIDA DE TENIS";
    [SerializeField] private string startPrompt = "Presiona A en el JoyCon derecho para comenzar";
    [SerializeField] private string connectControllersPrompt = "Conecta los JoyCon para continuar";
    [SerializeField] private string calibrationPrompt = "Mantén ambos JoyCon quietos para calibrar";
    [SerializeField] private string calibrationReadyText = "Listo";
    [SerializeField] private string waitingForImuText = "Esperando señal del control";

    private sealed class MatchContext : IMinigameContext
    {
        private readonly JoyConInputSource input;
        public float RemainingSeconds { get; set; }
        public int Score { get; private set; }
        public bool IsComplete { get; private set; }
        public string ResultMessage { get; private set; }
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

    private TennisMinigame tennis;
    private JoyConInputSource input;
    private JoyConCylinderMover leftController;
    private JoyConCylinderMover rightController;
    private MatchContext context;
    private bool matchStarted;

    private void Awake()
    {
        tennis = GetComponent<TennisMinigame>();
        input = GetComponent<JoyConInputSource>();
        tennis.ConfigurePlayerStickMovement(false);
        tennis.SetHudVisible(false);

        JoyConCylinderMover[] controllers = GetComponentsInChildren<JoyConCylinderMover>(true);
        foreach (JoyConCylinderMover controller in controllers)
        {
            controller.ConfigureForFirstPersonHand();
            if (controller.IsLeftController) leftController = controller;
            else rightController = controller;
        }

        context = new MatchContext(input, matchDuration);
        tennis.Ended += HandleMatchEnded;
        RefreshMenuUI();
    }

    private void Update()
    {
        if (context == null)
            return;

        if (!context.IsComplete)
        {
            if (!matchStarted)
            {
                if (ControllersReady() && rightController.AButtonPressedThisFrame)
                {
                    matchStarted = true;
                    tennis.SetHudVisible(true);
                    tennis.Begin(context);
                }
            }
            else
            {
                context.RemainingSeconds = Mathf.Max(0f, context.RemainingSeconds - Time.deltaTime);
                tennis.Tick(context, Time.deltaTime);
                if (!context.IsComplete && context.RemainingSeconds <= 0f)
                    context.Complete("Se acabó el tiempo");
            }
        }

        RefreshMenuUI();
    }

    private bool ControllersReady()
    {
        bool connected = input != null && input.IsConnected
            && rightController != null && rightController.IsConnected
            && leftController != null && leftController.IsConnected;
        if (!connected) return false;
        if (!requireGyroCalibration) return true;
        return rightController.IsGyroCalibrated
            && leftController.IsGyroCalibrated;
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

    private void HandleMatchEnded(MinigameResult result)
    {
        context?.Complete(result.Message);
    }

    private void RefreshMenuUI()
    {
        bool showWaiting = !matchStarted && (context == null || !context.IsComplete);
        bool showResult = context != null && context.IsComplete;
        SetPanelVisible(waitingPanel, showWaiting);
        SetPanelVisible(resultPanel, showResult);

        if (showWaiting)
        {
            if (titleLabel != null)
                titleLabel.text = menuTitle;
            if (leftControllerStatusLabel != null)
                leftControllerStatusLabel.text = GetControllerStatus(leftController, "izquierdo", requireGyroCalibration,
                    leftCalibrationCountdownLabel == null);
            if (rightControllerStatusLabel != null)
                rightControllerStatusLabel.text = GetControllerStatus(rightController, "derecho", requireGyroCalibration,
                    rightCalibrationCountdownLabel == null);
            RefreshCalibrationFeedback(leftController, leftCalibrationCountdownLabel, leftCalibrationProgressBar);
            RefreshCalibrationFeedback(rightController, rightCalibrationCountdownLabel, rightCalibrationProgressBar);
            if (promptLabel != null)
            {
                promptLabel.text = !ControllersConnected()
                    ? connectControllersPrompt
                    : !GyrosCalibrated()
                        ? calibrationPrompt
                        : startPrompt;
            }
        }

        if (showResult && resultLabel != null)
            resultLabel.text = context.ResultMessage;
    }

    private static string GetControllerStatus(JoyConCylinderMover controller, string side, bool requireCalibration,
        bool includeCalibrationCountdown)
    {
        if (controller == null || !controller.IsConnected)
            return $"JoyCon {side}: esperando conexión";
        if (!requireCalibration)
            return $"JoyCon {side}: conectado";
        if (controller.IsGyroCalibrationActive && includeCalibrationCountdown)
            return $"JoyCon {side}: calibrando ({controller.GyroCalibrationSecondsRemaining:0.0} s)";
        return controller.IsGyroCalibrated
            ? $"JoyCon {side}: conectado y calibrado"
            : $"JoyCon {side}: quieto para calibrar";
    }

    private void RefreshCalibrationFeedback(JoyConCylinderMover controller, TMP_Text countdownLabel, Slider progressBar)
    {
        bool connected = controller != null && controller.IsConnected;
        bool calibrated = !requireGyroCalibration || (connected && controller.IsGyroCalibrated);
        if (progressBar != null)
            progressBar.value = !connected ? 0f : !requireGyroCalibration ? 1f : controller.GyroCalibrationProgress;

        if (countdownLabel == null)
            return;
        if (!connected)
            countdownLabel.text = string.Empty;
        else if (calibrated)
            countdownLabel.text = calibrationReadyText;
        else if (controller.IsGyroCalibrationActive)
            countdownLabel.text = $"{controller.GyroCalibrationSecondsRemaining:0.0} s";
        else
            countdownLabel.text = waitingForImuText;
    }

    private static void SetPanelVisible(GameObject panel, bool visible)
    {
        if (panel != null && panel.activeSelf != visible)
            panel.SetActive(visible);
    }
}
