using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

// "Back to the main menu" for every minigame, when the project has one (Tools > Minigames > Set Up Main Menu).
public partial class MinigameStartMenu
{
    [Header("Main menu")]
    [Tooltip("Offer going back to the main menu on the waiting menu, the result screen and the pause: a corner " +
             "button, Esc, or holding + or − on a controller. Only when the main menu scene is in Build Settings.")]
    [SerializeField] private bool offerMainMenu = true;
    [SerializeField] private string mainMenuText = "Menú principal";
    [Tooltip("How to go back with a controller, after the button text. Empty = not shown.")]
    [SerializeField] private string mainMenuHoldHint = "mantén + o −";
    [Tooltip("Replaces the button text while counting down to an idle return to the title screen (time set in the " +
             "catalogue). {0} = seconds left.")]
    [SerializeField] private string idleWarningText = "Volviendo al inicio en {0}";
    [Tooltip("Where an idle return goes: the title screen, or the main menu (the minigame list).")]
    [SerializeField] private bool idleReturnToMainMenu = true;
    [Tooltip("Seconds without input (between matches) before that idle return. 0 = the catalogue's time.")]
    [SerializeField, Min(0f)] private float idleSecondsOverride;
    [Header("After a match")]
    [Tooltip("The result screen goes back to the waiting menu (or lobby) on its own after this many seconds. 0 = only " +
             "when a player presses the confirm button.")]
    [SerializeField, Min(0f)] private float resultAutoReturnSeconds = 10f;

    // Longer than leaving the lobby (PlayerRoster.LeaveHoldSeconds): there, holding first leaves, then goes back.
    private const float MainMenuHoldSeconds = 2f;

    private readonly List<MotionDevice> mainMenuDevices = new List<MotionDevice>();
    private GameObject mainMenuRoot;
    private Image mainMenuFill;
    private float mainMenuHoldStart = -1f;
    private TMP_Text mainMenuLabel;
    private string mainMenuLabelText;
    private bool mainMenuWasAvailable;
    private int idleSecondsShown = -1;

    /// <summary>Not in the middle of a match: the waiting menu, the result screen or the sync window.</summary>
    private bool BetweenMatches => !matchStarted || (context != null && context.IsComplete);

    private void UpdateMainMenuReturn()
    {
        bool available = offerMainMenu && SceneFlow.CanReturnToMainMenu && !SceneFlow.IsLoading
                         && (BetweenMatches || isPaused);
        if (!available)
        {
            if (mainMenuRoot != null && mainMenuRoot.activeSelf) mainMenuRoot.SetActive(false);
            mainMenuHoldStart = -1f;
            mainMenuWasAvailable = false;
            return;
        }
        if (mainMenuRoot == null) BuildMainMenuButton();
        if (!mainMenuRoot.activeSelf) mainMenuRoot.SetActive(true);
        if (!mainMenuWasAvailable)
        {
            // The idle time starts when the menu appears (a match without button presses is not idle).
            mainMenuWasAvailable = true;
            InputActivity.MarkActive();
        }
        if (UpdateIdleReturn()) return;

        Keyboard keyboard = Keyboard.current;
        if (keyboard != null && keyboard.escapeKey.wasPressedThisFrame)
        {
            GoToMainMenu();
            return;
        }

        // While paused, + and − resume the match: there the button and Esc go back (or X to the waiting menu first).
        bool holding = !isPaused && AnyPlusOrMinusHeld();
        if (!holding) mainMenuHoldStart = -1f;
        else if (mainMenuHoldStart < 0f) mainMenuHoldStart = Time.unscaledTime;
        float progress = mainMenuHoldStart < 0f ? 0f : (Time.unscaledTime - mainMenuHoldStart) / MainMenuHoldSeconds;
        mainMenuFill.fillAmount = Mathf.Clamp01(progress);
        if (progress >= 1f) GoToMainMenu();
    }

    private bool AnyPlusOrMinusHeld()
    {
        ControllerHub.GetConnectedDevices(mainMenuDevices);
        foreach (MotionDevice device in mainMenuDevices)
            if (device.IsPressed(MotionButton.Plus) || device.IsPressed(MotionButton.Minus)) return true;
        return false;
    }

    private void GoToMainMenu() => LeaveForMainMenu(false);

    private void LeaveForMainMenu(bool toTitle)
    {
        mainMenuHoldStart = -1f;
        if (isPaused)
        {
            isPaused = false;
            SetPanelVisible(pausePanel, false);
        }
        if (toTitle) SceneFlow.ReturnToTitle();
        else SceneFlow.ReturnToMainMenu();
    }

    /// <summary>Nobody has pressed anything for a while: back to the title screen, after a countdown on the button.</summary>
    private bool UpdateIdleReturn()
    {
        float limit = idleSecondsOverride > 0f ? idleSecondsOverride : SceneFlow.IdleSecondsToTitle;
        int secondsLeft = -1;
        if (limit > 0f)
        {
            float remaining = limit - InputActivity.SecondsIdle;
            if (remaining <= 0f)
            {
                LeaveForMainMenu(!idleReturnToMainMenu);
                return true;
            }
            if (remaining <= SceneFlow.IdleWarningSeconds) secondsLeft = Mathf.CeilToInt(remaining);
        }
        if (secondsLeft != idleSecondsShown && mainMenuLabel != null)
        {
            idleSecondsShown = secondsLeft;
            string text = mainMenuLabelText;
            if (secondsLeft >= 0)
            {
                try { text = string.Format(idleWarningText, secondsLeft); }
                catch (System.FormatException) { text = idleWarningText; }
            }
            mainMenuLabel.text = text;
        }
        return false;
    }

    /// <summary>A small button in the top-left corner, on its own canvas so it works with any minigame UI.</summary>
    private void BuildMainMenuButton()
    {
        mainMenuRoot = new GameObject("Main Menu Button", typeof(RectTransform), typeof(Canvas),
            typeof(CanvasScaler), typeof(GraphicRaycaster));
        mainMenuRoot.transform.SetParent(transform, false);
        var canvas = mainMenuRoot.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 500;
        var scaler = mainMenuRoot.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        var buttonObject = new GameObject("Button", typeof(RectTransform), typeof(Image), typeof(Button));
        var rect = (RectTransform)buttonObject.transform;
        rect.SetParent(mainMenuRoot.transform, false);
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0f, 1f);
        rect.anchoredPosition = new Vector2(28f, -28f);
        rect.sizeDelta = new Vector2(string.IsNullOrEmpty(mainMenuHoldHint) ? 300f : 480f, 60f);
        var back = buttonObject.GetComponent<Image>();
        back.color = new Color(0f, 0f, 0f, 0.55f);
        var button = buttonObject.GetComponent<Button>();
        button.targetGraphic = back;
        button.navigation = new Navigation { mode = Navigation.Mode.None };
        button.onClick.AddListener(GoToMainMenu);

        // Fills while + or − is held.
        var fillObject = new GameObject("Hold", typeof(RectTransform), typeof(Image));
        var fillRect = (RectTransform)fillObject.transform;
        fillRect.SetParent(rect, false);
        fillRect.anchorMin = Vector2.zero;
        fillRect.anchorMax = Vector2.one;
        fillRect.offsetMin = fillRect.offsetMax = Vector2.zero;
        mainMenuFill = fillObject.GetComponent<Image>();
        mainMenuFill.sprite = WhiteSprite();
        mainMenuFill.type = Image.Type.Filled;
        mainMenuFill.fillMethod = Image.FillMethod.Horizontal;
        mainMenuFill.fillAmount = 0f;
        mainMenuFill.color = new Color(1f, 0.85f, 0.3f, 0.45f);
        mainMenuFill.raycastTarget = false;

        var labelObject = new GameObject("Label", typeof(RectTransform));
        var labelRect = (RectTransform)labelObject.transform;
        labelRect.SetParent(rect, false);
        labelRect.anchorMin = Vector2.zero;
        labelRect.anchorMax = Vector2.one;
        labelRect.offsetMin = new Vector2(20f, 0f);
        labelRect.offsetMax = new Vector2(-16f, 0f);
        var label = labelObject.AddComponent<TextMeshProUGUI>();
        if (uiFont != null) label.font = uiFont;
        label.fontSize = 26f;
        label.alignment = TextAlignmentOptions.MidlineLeft;
        label.color = new Color(0.97f, 0.97f, 0.92f, 1f);
        label.raycastTarget = false;
        label.enableWordWrapping = false;
        label.text = string.IsNullOrEmpty(mainMenuHoldHint)
            ? $"<b>‹</b>  {mainMenuText}"
            : $"<b>‹</b>  {mainMenuText}  <alpha=#A0><size=80%>({mainMenuHoldHint} · Esc)";
        mainMenuLabel = label;
        mainMenuLabelText = label.text;
        idleSecondsShown = -1;
    }

    private static Sprite whiteSprite;

    // Filled images need a sprite to fill.
    private static Sprite WhiteSprite()
    {
        if (whiteSprite == null)
            whiteSprite = Sprite.Create(Texture2D.whiteTexture, new Rect(0f, 0f, 4f, 4f), new Vector2(0.5f, 0.5f));
        return whiteSprite;
    }
}
