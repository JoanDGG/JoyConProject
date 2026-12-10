using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Pop-up that walks the player through connecting and calibrating both Joy-Cons. Opened by
/// <see cref="MinigameStartMenu"/> at boot, when a controller drops out, or on a recalibration
/// request; it closes on its own a moment after both controllers are ready.
/// Runs on unscaled time, so it works over the pause menu.
/// </summary>
[DisallowMultipleComponent]
public sealed class JoyConSyncWindow : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private TMP_Text titleLabel;
    [SerializeField] private TMP_Text instructionsLabel;
    [SerializeField] private TMP_Text statusLabel;
    [SerializeField] private TMP_Text leftStatusLabel;
    [SerializeField] private TMP_Text rightStatusLabel;
    [SerializeField] private Slider leftProgressBar;
    [SerializeField] private Slider rightProgressBar;
    [Tooltip("Optional button that cycles the controller type (Auto, Joy-Con, ZapBox...). Hidden while only one type is available.")]
    [SerializeField] private Button controllerTypeButton;
    [SerializeField] private TMP_Text controllerTypeLabel;

    [Header("Behaviour")]
    [Tooltip("Seconds the window stays up showing 'ready' before it closes.")]
    [SerializeField, Min(0f)] private float closeDelay = 0.9f;
    [SerializeField] private Color readyColor = new Color(0.78f, 0.93f, 0.17f, 1f);
    [SerializeField] private Color pendingColor = new Color(0.97f, 0.97f, 0.92f, 1f);
    [SerializeField] private Color problemColor = new Color(1f, 0.55f, 0.45f, 1f);

    [Header("Text")]
    [Tooltip("{0} = controller name (Joy-Con, ZapBox...) in the texts below.")]
    [SerializeField] private string title = "SINCRONIZAR {0}";
    [SerializeField] private string connectInstructions = "Conecta ambos {0} por Bluetooth";
    [SerializeField] private string calibrateInstructions = "Deja ambos {0} quietos sobre una superficie plana";
    [Tooltip("Used instead of Connect Instructions for ZapBox controllers, which connect on their own once awake.")]
    [SerializeField] private string zapBoxConnectInstructions = "Pulsa un botón en cada {0} para encenderlos";
    [Tooltip("Extra line shown with ZapBox controllers (they are identical, so the player picks the hands).")]
    [SerializeField] private string zapBoxHandSwapHint = "Pulsa A en el mando de tu mano derecha";
    [Tooltip("Shown when other kinds of controllers are also connected: pressing a button on them switches to them.")]
    [SerializeField] private string otherControllersHint = "¿Otros mandos? Pulsa un botón en ellos para usarlos";
    [SerializeField] private string leftName = "Izquierdo";
    [SerializeField] private string rightName = "Derecho";
    [SerializeField] private string disconnectedText = "Sin conexión";
    [SerializeField] private string waitingSignalText = "Esperando señal";
    [SerializeField] private string holdStillText = "Déjalo quieto";
    [SerializeField] private string calibratingText = "Calibrando… {0:0.0} s";
    [SerializeField] private string readyText = "Listo";
    [SerializeField] private string syncingStatus = "Sincronizando…";
    [SerializeField] private string syncedStatus = "¡{0} sincronizados!";
    [Tooltip("Selector text. {0} = the controller in use (automatic) or the chosen one.")]
    [SerializeField] private string controllerTypeAuto = "Mandos: Automático ({0})";
    [SerializeField] private string controllerTypeFixed = "Mandos: {0}";

    /// <summary>The window finished and closed itself (or was closed from code).</summary>
    public event System.Action Closed;

    public bool IsOpen => isOpen;
    /// <summary>An extra line under the instructions (e.g. a menu option that works while this window is up).</summary>
    public string ExtraHint { get; set; }

    private JoyConCylinderMover left;
    private JoyConCylinderMover right;
    private bool requireCalibration = true;
    private bool isOpen;
    private float readySince = -1f;
    private Coroutine nudgeRoutine;
    private Vector3 instructionsBaseScale = Vector3.one;
    private Color instructionsBaseColor = Color.white;
    private bool baseScaleCaptured;

    /// <summary>Shows the window and tracks these controllers until both are ready.</summary>
    public void Open(JoyConCylinderMover leftController, JoyConCylinderMover rightController, bool requireGyroCalibration)
    {
        left = leftController;
        right = rightController;
        requireCalibration = requireGyroCalibration;
        readySince = -1f;
        RefreshTitle();
        if (!isOpen)
        {
            isOpen = true;
            UIPanelFader.SetVisible(gameObject, true);
        }
        Refresh();
    }

    public void Close()
    {
        if (!isOpen) return;
        isOpen = false;
        ZapBoxProvider.HandAssignmentActive = false;
        UIPanelFader.SetVisible(gameObject, false);
        Closed?.Invoke();
    }

    /// <summary>Hides the window at boot without raising <see cref="Closed"/>.</summary>
    public void HideImmediate()
    {
        isOpen = false;
        ZapBoxProvider.HandAssignmentActive = false;
        UIPanelFader.SetVisible(gameObject, false);
    }

    /// <summary>Pops the instructions to draw the eye, e.g. when the player tries to skip the window.</summary>
    public void Nudge()
    {
        if (instructionsLabel == null || !isActiveAndEnabled) return;
        if (!baseScaleCaptured)
        {
            instructionsBaseScale = instructionsLabel.rectTransform.localScale;
            instructionsBaseColor = instructionsLabel.color;
            baseScaleCaptured = true;
        }
        if (nudgeRoutine != null) StopCoroutine(nudgeRoutine);
        nudgeRoutine = StartCoroutine(NudgeRoutine());
    }

    public bool ControllersReady => IsReady(left) && IsReady(right);

    private void Update()
    {
        if (!isOpen) return;
        Refresh();

        if (!ControllersReady)
        {
            readySince = -1f;
            return;
        }
        if (readySince < 0f)
            readySince = Time.unscaledTime;
        else if (Time.unscaledTime - readySince >= closeDelay)
            Close();
    }

    private void Refresh()
    {
        bool zapBox = ControllerHub.ActiveFamily == ControllerFamily.ZapBox;
        // ZapBox controllers are identical: while this window is up, A picks the right hand.
        ZapBoxProvider.HandAssignmentActive = isOpen && zapBox;

        RefreshSide(left, true, leftName, leftStatusLabel, leftProgressBar, zapBox);
        RefreshSide(right, false, rightName, rightStatusLabel, rightProgressBar, zapBox);

        bool connected = IsConnected(left) && IsConnected(right);
        bool ready = ControllersReady;
        string instructions = Format(connected ? calibrateInstructions : zapBox ? zapBoxConnectInstructions : connectInstructions);
        if (zapBox && !string.IsNullOrEmpty(zapBoxHandSwapHint))
            instructions += $"\n<size=70%>{Format(zapBoxHandSwapHint)}</size>";
        if (ControllerHub.Preference == ControllerPreference.Auto && !string.IsNullOrEmpty(otherControllersHint)
            && ControllerHub.OtherFamilyConnected)
            instructions += $"\n<size=60%><alpha=#B0>{Format(otherControllersHint)}</size><alpha=#FF>";
        if (!string.IsNullOrEmpty(ExtraHint))
            instructions += $"\n<size=70%>{ExtraHint}</size>";
        SetText(instructionsLabel, instructions);
        if (statusLabel != null)
        {
            SetText(statusLabel, Format(ready ? syncedStatus : syncingStatus));
            statusLabel.color = ready ? readyColor : pendingColor;
        }
    }

    private void RefreshSide(JoyConCylinderMover controller, bool leftSide, string side, TMP_Text label, Slider progressBar, bool zapBox)
    {
        // Holding any button on a ZapBox highlights its side, so the player sees which is which.
        if (zapBox && IsAnyButtonHeld(ControllerHub.GetDevice(leftSide)))
            side = $"» {side} «";
        bool connected = IsConnected(controller);
        bool ready = IsReady(controller);
        if (progressBar != null)
            progressBar.value = !connected ? 0f : !requireCalibration ? 1f : controller.GyroCalibrationProgress;

        if (label == null) return;
        string state;
        Color color;
        if (!connected) { state = disconnectedText; color = problemColor; }
        else if (ready) { state = readyText; color = readyColor; }
        else if (controller.IsGyroCalibrationActive)
        {
            state = controller.GyroCalibrationProgress > 0.01f
                ? string.Format(calibratingText, controller.GyroCalibrationSecondsRemaining)
                : holdStillText;
            color = pendingColor;
        }
        else { state = waitingSignalText; color = pendingColor; }

        SetText(label, $"<b>{side}</b>\n<size=80%>{state}</size>");
        label.color = color;
    }

    private bool IsConnected(JoyConCylinderMover controller) => controller != null && controller.IsConnected;

    private static bool IsAnyButtonHeld(MotionDevice device)
    {
        if (device == null || !device.IsConnected) return false;
        foreach (MotionButton button in AllButtons)
            if (device.IsPressed(button)) return true;
        return false;
    }

    private static readonly MotionButton[] AllButtons =
        (MotionButton[])System.Enum.GetValues(typeof(MotionButton));

    private bool IsReady(JoyConCylinderMover controller) =>
        IsConnected(controller) && (!requireCalibration || controller.IsGyroCalibrated);

    private IEnumerator NudgeRoutine()
    {
        RectTransform rect = instructionsLabel.rectTransform;
        Color baseColor = instructionsBaseColor;
        yield return Ease.Tween(0.35f, t =>
        {
            rect.localScale = instructionsBaseScale * Mathf.LerpUnclamped(1.12f, 1f, t);
            instructionsLabel.color = Color.Lerp(readyColor, baseColor, t);
        }, Ease.OutBack);
        nudgeRoutine = null;
    }


    private void OnEnable()
    {
        ControllerHub.Changed += RefreshTitle;
        if (controllerTypeButton != null) controllerTypeButton.onClick.AddListener(ControllerHub.CyclePreference);
        RefreshTitle();
    }

    private void OnDisable()
    {
        ControllerHub.Changed -= RefreshTitle;
        ZapBoxProvider.HandAssignmentActive = false;
        if (controllerTypeButton != null) controllerTypeButton.onClick.RemoveListener(ControllerHub.CyclePreference);
    }

    /// <summary>Title and controller-type selector for the active controller family.</summary>
    private void RefreshTitle()
    {
        SetText(titleLabel, Format(title).ToUpperInvariant());
        if (controllerTypeButton != null)
            controllerTypeButton.gameObject.SetActive(ControllerHub.HasChoice);
        if (controllerTypeLabel != null)
        {
            ControllerPreference preference = ControllerHub.Preference;
            string chosen = preference == ControllerPreference.Auto
                ? ControllerHub.FamilyName(ControllerHub.ActiveFamily)
                : ControllerHub.FamilyName(ControllerHub.ToFamily(preference));
            SetText(controllerTypeLabel, string.Format(
                preference == ControllerPreference.Auto ? controllerTypeAuto : controllerTypeFixed, chosen));
        }
    }

    /// <summary>Fills {0} with the active controller's name (Joy-Con, ZapBox...).</summary>
    private static string Format(string text)
    {
        try { return string.Format(text, ControllerHub.FamilyName(ControllerHub.ActiveFamily)); }
        catch (System.FormatException) { return text; }
    }
    private static void SetText(TMP_Text label, string value)
    {
        if (label != null && label.text != value)
            label.text = value;
    }
}
