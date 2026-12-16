using System.Collections;
using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

/// <summary>
/// The main menu: a title screen ("Toca para empezar"), then a big carousel with the selected minigame
/// in the middle and a strip with every minigame at the bottom. The minigames come from the
/// <see cref="MinigameCatalogue"/>.
/// <para>
/// The UI lives in the scene and in two card prefabs, so it can be styled freely: this component only
/// fills in each minigame (through <see cref="MinigameCardView"/>), animates the carousel and the
/// screens, and reads the controllers. Add <see cref="UiMotion"/> to any element for entrances and idle
/// motion. Tools > Minigames > Build Main Menu UI builds a starting layout.
/// </para>
/// <para>
/// Controls. Title screen: any button, key, click or tap. Menu: stick or arrows (left controller) to
/// choose, A to play (right controller; down arrow on a left controller held alone), X back to the
/// title. Keyboard: arrows or A/D, Enter or Space, Esc. Mouse: click a game to select it, click it again
/// to play; the wheel scrolls. Without input for a while (the catalogue's Idle Seconds To Title), the
/// menu goes back to the title screen.
/// </para>
/// <para>
/// Y (right controller; up arrow on a left controller; the Y key), the gamepad's top button or the
/// Personaje button open the <see cref="CharacterCustomizer"/>, where each player makes their character.
/// </para>
/// </summary>
[DisallowMultipleComponent]
public sealed class MainMenu : MonoBehaviour
{
    [Header("Content")]
    [Tooltip("Empty = the catalogue in Resources (MinigameCatalogue).")]
    [SerializeField] private MinigameCatalogue catalogue;

    [Header("Title screen")]
    [Tooltip("Shown first; any button, key, click or tap opens the menu. Empty = straight to the menu.")]
    [SerializeField] private CanvasGroup titleScreen;
    [Tooltip("The \"Toca para empezar\" text. With a UiMotion it gets a punch when pressed; without one it blinks here.")]
    [SerializeField] private CanvasGroup startPrompt;
    [SerializeField, Min(0.1f)] private float promptPulseSpeed = 2.5f;
    [SerializeField, Range(0f, 1f)] private float promptMinAlpha = 0.25f;
    [Tooltip("Show the title screen again when coming back from a minigame (otherwise straight to the menu).")]
    [SerializeField] private bool titleOnReturn;
    [Tooltip("X, B or Esc in the menu go back to the title screen.")]
    [SerializeField] private bool backToTitle = true;
    [Tooltip("Cross-fade between the title screen and the menu.")]
    [SerializeField, Min(0f)] private float screenFadeSeconds = 0.4f;
    [Tooltip("After the press on the title screen, the prompt's punch shows this long before the menu comes in.")]
    [SerializeField, Min(0f)] private float titleExitDelay = 0.15f;

    [Header("Menu screen")]
    [SerializeField] private CanvasGroup menuScreen;
    [Tooltip("Tinted with the selected minigame's accent color. Optional.")]
    [SerializeField] private Image background;
    [Tooltip("The big cards are created here, centered on it.")]
    [SerializeField] private RectTransform carousel;
    [SerializeField] private MinigameCardView cardPrefab;
    [Tooltip("The visible area of the bottom strip (add a RectMask2D to clip it). Optional.")]
    [SerializeField] private RectTransform strip;
    [Tooltip("Child of the strip where the small cards are created.")]
    [SerializeField] private RectTransform stripContent;
    [SerializeField] private MinigameCardView thumbnailPrefab;
    [Tooltip("Optional arrows beside the carousel: clickable, dimmed at the ends, kicked on each step (a UiMotion on a child).")]
    [SerializeField] private Button previousArrow;
    [SerializeField] private Button nextArrow;
    [Tooltip("Optional. {0} = selected number, {1} = how many.")]
    [SerializeField] private TMP_Text counterLabel;
    [SerializeField] private string counterFormat = "{0} / {1}";
    [Tooltip("Optional: which controllers are connected.")]
    [SerializeField] private TMP_Text controllersLabel;
    [Tooltip("{0} = the controllers, e.g. \"2 Joy-Con\".")]
    [SerializeField] private string controllersFormat = "Mandos: {0}";
    [SerializeField] private string noControllersText = "Conecta un mando o usa el teclado";
    [Tooltip("Shown when the catalogue has no minigames. Optional.")]
    [SerializeField] private GameObject emptyMessage;

    [Header("Idle (time set in the catalogue)")]
    [Tooltip("Fades in for the last seconds before going back to the title screen. Optional.")]
    [SerializeField] private CanvasGroup idleWarning;
    [SerializeField] private TMP_Text idleWarningLabel;
    [Tooltip("{0} = seconds left.")]
    [SerializeField] private string idleWarningFormat = "Volviendo al título en {0}";

    [Header("Carousel")]
    [Tooltip("Distance between the centers of neighboring big cards.")]
    [SerializeField, Min(10f)] private float cardSpacing = 780f;
    [SerializeField, Range(0.3f, 1f)] private float sideCardScale = 0.7f;
    [SerializeField, Range(0f, 1f)] private float sideCardAlpha = 0.55f;
    [Tooltip("Side cards sit this much lower (pixels at one card away), like on an arc.")]
    [SerializeField] private float sideCardDrop = 28f;
    [Tooltip("Side cards lean outwards this many degrees (at one card away).")]
    [SerializeField] private float sideCardTilt = 4f;
    [Tooltip("The selected card breathes by this fraction.")]
    [SerializeField, Range(0f, 0.05f)] private float selectedBreathe = 0.012f;
    [Tooltip("Springy kick of a card when it becomes selected.")]
    [SerializeField, Range(0f, 0.3f)] private float selectPop = 0.07f;
    [Tooltip("How fast the carousel slides to the selected minigame.")]
    [SerializeField, Min(1f)] private float slideSpeed = 12f;
    [SerializeField, Min(0f)] private float thumbnailGap = 24f;
    [SerializeField, Range(1f, 1.5f)] private float selectedThumbnailScale = 1.12f;
    [SerializeField, Range(0f, 1f)] private float thumbnailAlpha = 0.6f;
    [Tooltip("When the menu comes in, the small cards rise one after another, this many seconds apart.")]
    [SerializeField, Min(0f)] private float thumbnailStagger = 0.05f;
    [Tooltip("Picking a minigame: the card grows and flashes, the others fade, for this long before the scene fades out.")]
    [SerializeField, Min(0f)] private float launchSeconds = 0.35f;
    [SerializeField, Range(0f, 0.3f)] private float launchScale = 0.08f;

    [Header("Background")]
    [SerializeField] private Color backgroundColor = new Color(0.05f, 0.07f, 0.12f, 1f);
    [Tooltip("How much the background takes the selected minigame's accent color.")]
    [SerializeField, Range(0f, 1f)] private float backgroundTint = 0.3f;

    /// <summary>Background colour of the title and the menu (themes set it: <see cref="ThemedMainMenu"/>).</summary>
    public Color BackgroundColor { get => backgroundColor; set => backgroundColor = value; }

    [Header("Character customization")]
    [Tooltip("Players can make their own character and shirt from the menu: Y (on the controller or the keyboard), the gamepad's top " +
             "button or the Personaje button (needs customization on in Resources/PlayerCharacters).")]
    [SerializeField] private bool offerCustomization = true;
    [Tooltip("The customization screen. Empty = one is added here and builds itself.")]
    [SerializeField] private CharacterCustomizer customizer;

    [Header("Sound (optional)")]
    [SerializeField] private AudioClip startClip;
    [SerializeField] private AudioClip moveClip;
    [SerializeField] private AudioClip confirmClip;
    [SerializeField] private AudioClip blockedClip;
    [SerializeField] private AudioClip backClip;

    private const string SelectedKey = "MainMenu.Selected";
    private const float StickThreshold = 0.55f;
    private const float RepeatDelay = 0.4f;
    private const float RepeatInterval = 0.15f;
    // Ignore presses right after a screen appears (the press that opened it, a held key).
    private const float InputGraceSeconds = 0.25f;
    private const float ThumbnailRise = 60f;
    private const float ThumbnailIntroSeconds = 0.45f;

    private static readonly MotionButton[] AllButtons = (MotionButton[])System.Enum.GetValues(typeof(MotionButton));

    private sealed class Card
    {
        public MinigameDefinition definition;
        public bool playable;
        public MinigameCardView big;
        public MinigameCardView thumb;
        public float thumbScale = 1f;
        public float thumbAlpha;
        public float thumbX;
    }

    private readonly List<MinigameDefinition> visible = new List<MinigameDefinition>();
    private readonly List<Card> cards = new List<Card>();
    private readonly List<MotionDevice> devices = new List<MotionDevice>();
    private readonly List<int> drawOrder = new List<int>();
    private readonly Dictionary<ControllerFamily, int> familyCounts = new Dictionary<ControllerFamily, int>();
    private readonly StringBuilder familyText = new StringBuilder();

    private AudioSource audioSource;
    private bool onMenu;
    private float menuBlend;
    private float screenShownAt;
    private float leaveTitleAt = -1f;
    private bool waitForNeutral;

    private int selected;
    private float displayPosition;
    private int sortedAround = int.MinValue;
    private int lastDirection;
    private float nextRepeatTime;
    private float nextControllersRefresh;
    private int lastCounterSelected = -1;
    private float blockedShakeUntil;
    private int blockedCard = -1;
    private float popStart = float.NegativeInfinity;
    private float bumpStart = float.NegativeInfinity;
    private int bumpDirection;
    private float thumbIntroStart = float.NegativeInfinity;
    private bool launching;
    private float launchStart;
    private int idleSecondsShown = -1;

    private CanvasGroup previousGroup, nextGroup;
    private UiMotion previousIcon, nextIcon;

    // ---- Lifecycle -------------------------------------------------------------------------------

    private void Awake()
    {
        Time.timeScale = 1f;
        PlayerRoster.InMatch = false;
        PlayerRoster.JoiningOpen = false;
        if (catalogue == null) catalogue = MinigameCatalogue.Instance;
        if (catalogue != null) catalogue.GetVisible(visible);

        audioSource = gameObject.AddComponent<AudioSource>();
        audioSource.playOnAwake = false;
        EnsureEventSystem();
        bool titleRequested = SceneFlow.ConsumeTitleRequest();

        if (menuScreen == null || carousel == null || cardPrefab == null)
        {
            Debug.LogError("MainMenu: its UI is missing (Menu Screen, Carousel or Card Prefab). " +
                           "Use Tools > Minigames > Build Main Menu UI.", this);
            enabled = false;
            return;
        }

        SetUpCustomizer();
        if (emptyMessage != null) emptyMessage.SetActive(visible.Count == 0);
        for (int i = 0; i < visible.Count; i++) CreateCard(i);
        SetUpArrow(previousArrow, -1, out previousGroup, out previousIcon);
        SetUpArrow(nextArrow, 1, out nextGroup, out nextIcon);
        // A single minigame (e.g. a one-game build): no "1 / 1" counter or one-picture strip.
        if (cards.Count <= 1)
        {
            if (counterLabel != null) counterLabel.gameObject.SetActive(false);
            if (strip != null) strip.gameObject.SetActive(false);
        }
        if (idleWarning != null) idleWarning.alpha = 0f;

        // Back from a minigame: that one stays selected. Otherwise the last one picked in an earlier session.
        string remembered = SceneFlow.LastMinigame != null ? SceneFlow.LastMinigame.ScenePath : PlayerPrefs.GetString(SelectedKey, "");
        for (int i = 0; i < cards.Count; i++)
            if (cards[i].definition.ScenePath == remembered) selected = i;
        displayPosition = selected;

        bool showTitle = titleScreen != null && (SceneFlow.LastMinigame == null || titleOnReturn || titleRequested);
        onMenu = !showTitle;
        menuBlend = onMenu ? 1f : 0f;
        screenShownAt = Time.unscaledTime;
        ApplyScreens();
        RefreshControllers();
    }

    private void Start()
    {
        // Snapped once the layout has sizes.
        Animate(1f);
        if (onMenu) thumbIntroStart = Time.unscaledTime;
    }

    private void SetUpCustomizer()
    {
        PlayerCharacters characters = PlayerCharacters.Active;
        if (!offerCustomization || characters == null || !characters.AllowsCustomization)
        {
            customizer = null;
            return;
        }
        if (customizer == null) customizer = GetComponent<CharacterCustomizer>();
        if (customizer == null) customizer = gameObject.AddComponent<CharacterCustomizer>();
        customizer.Attach(menuScreen, moveClip, confirmClip, backClip);
        customizer.Closed += () =>
        {
            // Back on the menu: the press that closed the screen must not also act here.
            screenShownAt = Time.unscaledTime;
            waitForNeutral = true;
            popStart = Time.unscaledTime;
        };
    }

    private bool CustomizerOpen => customizer != null && customizer.IsOpen;

    private void OpenCustomizer()
    {
        if (customizer == null || launching || SceneFlow.IsLoading) return;
        customizer.Open();
    }

    private void Update()
    {
        float dt = Time.unscaledDeltaTime;
        if (onMenu)
        {
            if (!CustomizerOpen) HandleMenuInput();
        }
        else HandleTitleInput();
        if (leaveTitleAt >= 0f && Time.unscaledTime >= leaveTitleAt)
        {
            leaveTitleAt = -1f;
            ShowMenu();
        }

        float target = onMenu ? 1f : 0f;
        if (menuBlend != target)
        {
            menuBlend = screenFadeSeconds <= 0f ? target : Mathf.MoveTowards(menuBlend, target, dt / screenFadeSeconds);
            ApplyScreens();
        }
        if (!onMenu && startPrompt != null && startPrompt.GetComponent<UiMotion>() == null)
            startPrompt.alpha = Mathf.Lerp(promptMinAlpha, 1f, 0.5f + 0.5f * Mathf.Cos((Time.unscaledTime - screenShownAt) * promptPulseSpeed));

        UpdateIdle(dt);
        if (cards.Count > 0) Animate(dt);
        if (Time.unscaledTime >= nextControllersRefresh)
        {
            nextControllersRefresh = Time.unscaledTime + 0.5f;
            RefreshControllers();
        }
    }

    // ---- Screens ---------------------------------------------------------------------------------

    private void ApplyScreens()
    {
        float blend = Mathf.SmoothStep(0f, 1f, menuBlend);
        menuScreen.alpha = blend;
        menuScreen.interactable = menuScreen.blocksRaycasts = onMenu;
        // The menu settles in from slightly smaller; the title grows a little as it goes.
        menuScreen.transform.localScale = Vector3.one * Mathf.Lerp(0.96f, 1f, blend);
        if (titleScreen != null)
        {
            titleScreen.alpha = 1f - blend;
            titleScreen.interactable = titleScreen.blocksRaycasts = !onMenu;
            titleScreen.transform.localScale = Vector3.one * Mathf.Lerp(1f, 1.06f, blend);
            bool titleVisible = menuBlend < 1f;
            if (titleScreen.gameObject.activeSelf != titleVisible) titleScreen.gameObject.SetActive(titleVisible);
        }
    }

    private void ShowMenu()
    {
        onMenu = true;
        screenShownAt = Time.unscaledTime;
        // A stick pushed to open the menu must come back to the center before it moves the carousel.
        waitForNeutral = true;
        InputActivity.MarkActive();
        UiMotion.PlayAll(menuScreen);
        thumbIntroStart = Time.unscaledTime;
        popStart = Time.unscaledTime;
    }

    private void ShowTitle(bool playSound)
    {
        if (titleScreen == null) return;
        if (CustomizerOpen) customizer.Close();
        onMenu = false;
        leaveTitleAt = -1f;
        screenShownAt = Time.unscaledTime;
        if (!titleScreen.gameObject.activeSelf) titleScreen.gameObject.SetActive(true);
        UiMotion.PlayAll(titleScreen);
        if (playSound) PlayClip(backClip);
    }

    private void UpdateIdle(float dt)
    {
        float limit = catalogue != null ? catalogue.IdleSecondsToTitle : 0f;
        float warning = 0f;
        if (onMenu && !launching && !SceneFlow.IsLoading && limit > 0f && titleScreen != null)
        {
            float remaining = limit - InputActivity.SecondsIdle;
            if (remaining <= 0f) ShowTitle(false);
            else if (remaining <= catalogue.IdleWarningSeconds)
            {
                warning = 1f;
                int seconds = Mathf.CeilToInt(remaining);
                if (idleWarningLabel != null && seconds != idleSecondsShown)
                {
                    idleSecondsShown = seconds;
                    try { idleWarningLabel.SetText(string.Format(idleWarningFormat, seconds)); }
                    catch (System.FormatException) { idleWarningLabel.SetText(idleWarningFormat); }
                }
            }
        }
        if (idleWarning != null) idleWarning.alpha = Mathf.MoveTowards(idleWarning.alpha, warning, dt * 4f);
    }

    // ---- Input -----------------------------------------------------------------------------------

    private void HandleTitleInput()
    {
        if (leaveTitleAt >= 0f || SceneFlow.IsLoading || Time.unscaledTime - screenShownAt < InputGraceSeconds) return;
        if (!AnyPressed()) return;
        PlayClip(startClip);
        UiMotion promptMotion = startPrompt != null ? startPrompt.GetComponent<UiMotion>() : null;
        if (promptMotion != null) promptMotion.Punch(0.18f);
        leaveTitleAt = Time.unscaledTime + titleExitDelay;
    }

    /// <summary>Any button of any controller, any key, a click or a tap.</summary>
    private bool AnyPressed()
    {
        Keyboard keyboard = Keyboard.current;
        if (keyboard != null && keyboard.anyKey.wasPressedThisFrame) return true;
        Mouse mouse = Mouse.current;
        if (mouse != null && (mouse.leftButton.wasPressedThisFrame || mouse.rightButton.wasPressedThisFrame)) return true;
        Touchscreen touch = Touchscreen.current;
        if (touch != null && touch.primaryTouch.press.wasPressedThisFrame) return true;
        Gamepad gamepad = Gamepad.current;
        if (gamepad != null && (gamepad.buttonSouth.wasPressedThisFrame || gamepad.buttonEast.wasPressedThisFrame
                                || gamepad.buttonNorth.wasPressedThisFrame || gamepad.buttonWest.wasPressedThisFrame
                                || gamepad.startButton.wasPressedThisFrame)) return true;

        ControllerHub.GetConnectedDevices(devices);
        foreach (MotionDevice device in devices)
            foreach (MotionButton button in AllButtons)
                if (device.WasPressedThisFrame(button)) return true;
        return false;
    }

    private void HandleMenuInput()
    {
        if (launching || SceneFlow.IsLoading || Time.unscaledTime - screenShownAt < InputGraceSeconds) return;
        int direction = 0;
        bool confirm = false;
        bool back = false;
        bool customize = false;

        Keyboard keyboard = Keyboard.current;
        if (keyboard != null)
        {
            if (keyboard.leftArrowKey.isPressed || keyboard.aKey.isPressed) direction -= 1;
            if (keyboard.rightArrowKey.isPressed || keyboard.dKey.isPressed) direction += 1;
            confirm |= keyboard.enterKey.wasPressedThisFrame || keyboard.numpadEnterKey.wasPressedThisFrame
                       || keyboard.spaceKey.wasPressedThisFrame;
            back |= keyboard.escapeKey.wasPressedThisFrame || keyboard.backspaceKey.wasPressedThisFrame;
            customize |= keyboard.yKey.wasPressedThisFrame;
        }

        Gamepad gamepad = Gamepad.current;
        if (gamepad != null)
        {
            float x = gamepad.leftStick.ReadValue().x;
            if (gamepad.dpad.left.isPressed || x < -StickThreshold) direction -= 1;
            if (gamepad.dpad.right.isPressed || x > StickThreshold) direction += 1;
            confirm |= gamepad.buttonSouth.wasPressedThisFrame || gamepad.startButton.wasPressedThisFrame;
            back |= gamepad.buttonEast.wasPressedThisFrame;
            customize |= gamepad.buttonNorth.wasPressedThisFrame;
        }

        // Every controller can drive the menu (Joy-Con, ZapBox, simulated).
        ControllerHub.GetConnectedDevices(devices);
        foreach (MotionDevice device in devices)
        {
            float x = PlayerRigBuilder.StickWithDeadzone(device, 0.25f).x;
            if (x < -StickThreshold) direction -= 1;
            if (x > StickThreshold) direction += 1;
            if (device.IsLeftHand)
            {
                if (device.IsPressed(MotionButton.Left)) direction -= 1;
                if (device.IsPressed(MotionButton.Right)) direction += 1;
                confirm |= device.WasPressedThisFrame(MotionButton.Down);
                customize |= device.WasPressedThisFrame(MotionButton.Up);
            }
            else
            {
                confirm |= device.WasPressedThisFrame(MotionButton.Right);
                back |= device.WasPressedThisFrame(MotionButton.Up);
                customize |= device.WasPressedThisFrame(MotionButton.Left);
            }
        }

        if (customize && customizer != null)
        {
            OpenCustomizer();
            return;
        }

        if (back && backToTitle && titleScreen != null)
        {
            ShowTitle(true);
            return;
        }

        // One step when a direction is pushed, then repeats while it is held. Several sources pushing
        // the same way (e.g. a simulated controller on the keyboard) still count once.
        int held = System.Math.Sign(direction);
        if (waitForNeutral)
        {
            if (held == 0) waitForNeutral = false;
            held = 0;
        }
        float now = Time.unscaledTime;
        if (held != 0 && held != lastDirection)
        {
            Step(held);
            nextRepeatTime = now + RepeatDelay;
        }
        else if (held != 0 && now >= nextRepeatTime)
        {
            Step(held);
            nextRepeatTime = now + RepeatInterval;
        }
        lastDirection = held;

        Mouse mouse = Mouse.current;
        if (mouse != null)
        {
            Vector2 scroll = mouse.scroll.ReadValue();
            float amount = Mathf.Abs(scroll.y) >= Mathf.Abs(scroll.x) ? -scroll.y : scroll.x;
            if (Mathf.Abs(amount) > 0.01f) Step(amount > 0f ? 1 : -1);
        }

        if (confirm) Play(selected);
    }

    private void Step(int direction)
    {
        if (cards.Count == 0) return;
        int target = Mathf.Clamp(selected + direction, 0, cards.Count - 1);
        if (target == selected)
        {
            // At the end: a small bump that way instead.
            if (Time.unscaledTime - bumpStart > 0.35f)
            {
                bumpStart = Time.unscaledTime;
                bumpDirection = direction;
                PlayClip(blockedClip);
            }
            return;
        }
        Select(target);
        UiMotion arrow = direction < 0 ? previousIcon : nextIcon;
        if (arrow != null) arrow.Punch(0.3f);
    }

    private void Select(int index)
    {
        if (cards.Count == 0) return;
        index = Mathf.Clamp(index, 0, cards.Count - 1);
        if (index == selected) return;
        selected = index;
        popStart = Time.unscaledTime;
        PlayClip(moveClip);
        PlayerPrefs.SetString(SelectedKey, cards[selected].definition.ScenePath);
    }

    private void Play(int index)
    {
        if (launching || SceneFlow.IsLoading || index < 0 || index >= cards.Count) return;
        Card card = cards[index];
        if (!card.playable)
        {
            PlayClip(blockedClip);
            blockedCard = index;
            blockedShakeUntil = Time.unscaledTime + 0.35f;
            if (!card.definition.ComingSoon)
                Debug.LogWarning($"MainMenu: add the scene of '{card.definition.DisplayName}' ({card.definition.ScenePath}) to Build Settings.", this);
            return;
        }
        PlayClip(confirmClip);
        PlayerPrefs.SetString(SelectedKey, card.definition.ScenePath);
        launching = true;
        launchStart = Time.unscaledTime;
        card.big.Flash();
        StartCoroutine(Launch(card.definition));
    }

    private IEnumerator Launch(MinigameDefinition minigame)
    {
        // The scene fade starts part-way through the card's animation.
        yield return new WaitForSecondsRealtime(launchSeconds * 0.6f);
        SceneFlow.LoadMinigame(minigame);
        if (!SceneFlow.IsLoading) launching = false;
    }

    // A click on the selected game plays it; on any other, selects it.
    private void Clicked(int index)
    {
        if (!onMenu || launching) return;
        if (index == selected) Play(index);
        else Select(index);
    }

    private void PlayClip(AudioClip clip)
    {
        if (clip != null && !GameFeelSettings.AudioMuted) audioSource.PlayOneShot(clip);
    }

    // ---- Cards -----------------------------------------------------------------------------------

    private void CreateCard(int index)
    {
        var card = new Card { definition = visible[index], playable = SceneFlow.CanLoad(visible[index]) };

        card.big = Instantiate(cardPrefab, carousel, false);
        card.big.Bind(card.definition, card.playable);
        RectTransform big = card.big.Rect;
        big.anchorMin = big.anchorMax = new Vector2(0.5f, 0.5f);
        card.big.Clicked += () => Clicked(index);

        if (thumbnailPrefab != null && stripContent != null)
        {
            card.thumb = Instantiate(thumbnailPrefab, stripContent, false);
            card.thumb.Bind(card.definition, card.playable);
            RectTransform thumb = card.thumb.Rect;
            thumb.anchorMin = thumb.anchorMax = new Vector2(0f, 0.5f);
            thumb.pivot = new Vector2(0.5f, 0.5f);
            float width = thumb.rect.width;
            card.thumbX = index * (width + thumbnailGap) + width * 0.5f;
            thumb.anchoredPosition = new Vector2(card.thumbX, 0f);
            card.thumbAlpha = thumbnailAlpha;
            card.thumb.Clicked += () => Clicked(index);
        }
        cards.Add(card);
    }

    private void SetUpArrow(Button arrow, int direction, out CanvasGroup group, out UiMotion icon)
    {
        group = null;
        icon = null;
        if (arrow == null) return;
        group = arrow.GetComponent<CanvasGroup>();
        if (group == null) group = arrow.gameObject.AddComponent<CanvasGroup>();
        icon = arrow.GetComponentInChildren<UiMotion>();
        arrow.navigation = new Navigation { mode = Navigation.Mode.None };
        arrow.onClick.AddListener(() =>
        {
            if (onMenu && !launching) Step(direction);
        });
        arrow.gameObject.SetActive(cards.Count > 1);
    }

    // ---- Animation -------------------------------------------------------------------------------

    private void Animate(float dt)
    {
        if (cards.Count == 0) return;
        float now = Time.unscaledTime;
        float blend = 1f - Mathf.Exp(-slideSpeed * dt);
        displayPosition = Mathf.Abs(displayPosition - selected) < 0.001f ? selected : Mathf.Lerp(displayPosition, selected, blend);

        // Nearest cards drawn last (on top).
        int around = Mathf.RoundToInt(displayPosition);
        if (around != sortedAround)
        {
            sortedAround = around;
            drawOrder.Clear();
            for (int i = 0; i < cards.Count; i++) drawOrder.Add(i);
            drawOrder.Sort((a, b) => Mathf.Abs(b - around).CompareTo(Mathf.Abs(a - around)));
            foreach (int i in drawOrder) cards[i].big.transform.SetAsLastSibling();
        }

        float pop = Spring(now - popStart);
        float bumpSince = now - bumpStart;
        float bump = bumpSince < 1f ? bumpDirection * 36f * Mathf.Exp(-9f * bumpSince) * Mathf.Sin(bumpSince * 30f) : 0f;
        float launch = launching ? UiMotion.Evaluate(UiMotion.Ease.OutCubic, (now - launchStart) / Mathf.Max(0.01f, launchSeconds)) : 0f;
        float breathe = 1f + selectedBreathe * Mathf.Sin(now * Mathf.PI);

        for (int i = 0; i < cards.Count; i++)
        {
            Card card = cards[i];
            bool isSelected = i == selected;
            float offset = i - displayPosition;
            float distance = Mathf.Abs(offset);
            bool show = distance < 2.4f;
            GameObject bigObject = card.big.gameObject;
            if (bigObject.activeSelf != show) bigObject.SetActive(show);
            if (show)
            {
                float scale = distance <= 1f ? Mathf.Lerp(1f, sideCardScale, distance)
                    : Mathf.Max(0.3f, sideCardScale - 0.12f * (distance - 1f));
                float centered = 1f - Mathf.Clamp01(distance);
                scale *= Mathf.Lerp(1f, breathe, centered);
                if (isSelected) scale *= (1f + selectPop * pop) * (1f + launchScale * launch);
                float shake = i == blockedCard && now < blockedShakeUntil ? Mathf.Sin(now * 60f) * 14f : 0f;
                float x = offset * cardSpacing + shake + bump;
                float y = -sideCardDrop * Mathf.Min(distance, 2.4f) * Mathf.Min(distance, 2.4f);
                RectTransform rect = card.big.Rect;
                rect.anchoredPosition = new Vector2(x, y);
                rect.localScale = new Vector3(scale, scale, 1f);
                rect.localRotation = Quaternion.Euler(0f, 0f, -sideCardTilt * Mathf.Clamp(offset, -2.4f, 2.4f));
                float alpha = distance <= 1f ? Mathf.Lerp(1f, sideCardAlpha, distance)
                    : Mathf.Max(0f, sideCardAlpha * (1f - (distance - 1f) / 1.4f));
                if (!isSelected) alpha *= 1f - launch;
                card.big.Group.alpha = alpha;
                card.big.Group.blocksRaycasts = alpha > 0.2f;
                card.big.SetDetailsAlpha(1f - Mathf.Clamp01(distance * 1.6f));
                card.big.SetSelected(isSelected);
            }

            if (card.thumb != null)
            {
                card.thumbScale = Mathf.Lerp(card.thumbScale, isSelected ? selectedThumbnailScale : 1f, blend);
                card.thumbAlpha = Mathf.Lerp(card.thumbAlpha, isSelected ? 1f : thumbnailAlpha, blend);
                float thumbPop = isSelected ? 1f + selectPop * 0.8f * pop : 1f;
                // Rise in one after another when the menu comes in.
                float intro = Mathf.Clamp01((now - thumbIntroStart - i * thumbnailStagger) / ThumbnailIntroSeconds);
                float rise = UiMotion.Evaluate(UiMotion.Ease.OutBack, intro);
                Transform thumb = card.thumb.transform;
                float s = card.thumbScale * thumbPop;
                thumb.localScale = new Vector3(s, s, 1f);
                card.thumb.Rect.anchoredPosition = new Vector2(card.thumbX, -ThumbnailRise * (1f - rise));
                card.thumb.Group.alpha = card.thumbAlpha * Mathf.SmoothStep(0f, 1f, intro);
                card.thumb.SetSelected(isSelected);
            }
        }

        AnimateArrow(previousGroup, selected > 0, dt);
        AnimateArrow(nextGroup, selected < cards.Count - 1, dt);
        ScrollStrip(dt >= 1f ? 1f : blend);

        if (background != null)
        {
            Color wanted = onMenu ? Color.Lerp(backgroundColor, cards[selected].definition.AccentColor * 0.6f, backgroundTint) : backgroundColor;
            wanted.a = 1f;
            background.color = dt >= 1f ? wanted : Color.Lerp(background.color, wanted, 1f - Mathf.Exp(-4f * dt));
        }

        if (counterLabel != null && lastCounterSelected != selected)
        {
            lastCounterSelected = selected;
            try { counterLabel.SetText(string.Format(counterFormat, selected + 1, cards.Count)); }
            catch (System.FormatException) { counterLabel.SetText(counterFormat); }
        }
    }

    /// <summary>A springy kick: 1 at the start, wobbling down to 0.</summary>
    private static float Spring(float since)
    {
        if (since < 0f || since > 1.5f) return 0f;
        return Mathf.Exp(-7f * since) * Mathf.Cos(since * 22f);
    }

    private void AnimateArrow(CanvasGroup group, bool canMove, float dt)
    {
        if (group == null) return;
        float target = canMove && !launching ? 1f : 0.15f;
        group.alpha = dt >= 1f ? target : Mathf.MoveTowards(group.alpha, target, dt * 5f);
        group.interactable = group.blocksRaycasts = canMove;
    }

    /// <summary>The strip keeps the selected minigame in view (centered when everything fits).</summary>
    private void ScrollStrip(float blend)
    {
        if (stripContent == null || cards[0].thumb == null) return;
        float width = cards[0].thumb.Rect.rect.width;
        float step = width + thumbnailGap;
        float total = cards.Count * step - thumbnailGap;
        // The content's own left edge is where the first card starts.
        stripContent.anchorMin = stripContent.anchorMax = new Vector2(0.5f, 0.5f);
        stripContent.pivot = new Vector2(0f, 0.5f);
        float viewport = strip != null ? strip.rect.width : total;
        float target;
        if (total <= viewport) target = -total * 0.5f;
        else target = Mathf.Clamp(-(selected * step + width * 0.5f), viewport * 0.5f - total, -viewport * 0.5f);
        Vector2 position = stripContent.anchoredPosition;
        position.x = Mathf.Lerp(position.x, target, blend);
        stripContent.anchoredPosition = position;
    }

    private void RefreshControllers()
    {
        if (controllersLabel == null) return;
        ControllerHub.GetConnectedDevices(devices);
        if (devices.Count == 0)
        {
            controllersLabel.SetText(noControllersText);
            return;
        }
        familyCounts.Clear();
        foreach (MotionDevice device in devices)
            familyCounts[device.Family] = familyCounts.TryGetValue(device.Family, out int n) ? n + 1 : 1;
        familyText.Clear();
        foreach (KeyValuePair<ControllerFamily, int> entry in familyCounts)
        {
            if (familyText.Length > 0) familyText.Append(" · ");
            familyText.Append(entry.Value).Append(' ').Append(ControllerHub.FamilyName(entry.Key));
        }
        string line;
        try { line = string.Format(controllersFormat, familyText); }
        catch (System.FormatException) { line = controllersFormat; }
        controllersLabel.SetText(line);
    }

    private static void EnsureEventSystem()
    {
        if (EventSystem.current != null || FindAnyObjectByType<EventSystem>() != null) return;
        new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
    }
}
