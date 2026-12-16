using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// The main menu's character customization screen: each player (Jugador 1, 2...) picks the models of their
/// character's parts (face, hair, hat, glasses, shirt model, trousers...) and designs their shirt (pattern,
/// colors, number, logos), with a turning preview of the result. Saved per player number in
/// <see cref="CharacterLooks"/>; the players get it in every minigame.
/// <para>
/// The parts, colors, pattern images and logos come from Resources/PlayerCharacters. <see cref="MainMenu"/>
/// adds this component when it has none; the screen builds itself under the menu's canvas (colors and texts
/// below), with a button in the menu's top right corner (or your own Open Button).
/// </para>
/// <para>
/// Controls: up/down (stick, arrows, the left Joy-Con's buttons) choose a line, left/right change it, A
/// (or right on Listo) accepts, B / X / Esc go back. The mouse works too, and dragging the preview turns it.
/// </para>
/// </summary>
[DisallowMultipleComponent]
public sealed class CharacterCustomizer : MonoBehaviour
{
    private enum Focus { Spin, Front, Back, Face, Device }

    [Header("Texts")]
    [SerializeField] private string title = "Personaliza tu personaje";
    [Tooltip("The made open button's big line.")]
    [SerializeField] private string openButtonText = "Personalizar";
    [Tooltip("The made open button's small line under it. Empty = none.")]
    [SerializeField] private string openButtonSubtitle = "Tu jugador y tu teléfono";
    [Tooltip("The controller button on the made open button's chip.")]
    [SerializeField] private string openButtonKey = "Y";
    [SerializeField] private string hint = "Arriba / abajo: elegir  ·  Izquierda / derecha: cambiar  ·  A: aceptar  ·  B: volver";

    [Header("Look")]
    [Tooltip("Empty = the font of the menu's texts.")]
    [SerializeField] private TMP_FontAsset font;
    [SerializeField] private Color panelColor = new Color(0.03f, 0.05f, 0.09f, 0.97f);
    [SerializeField] private Color rowColor = new Color(1f, 1f, 1f, 0.05f);
    [SerializeField] private Color selectedRowColor = new Color(0.137f, 0.592f, 0.835f, 0.95f);
    [SerializeField] private Color headerColor = new Color(0.55f, 0.82f, 0.96f, 1f);
    [SerializeField] private Color textColor = Color.white;
    [SerializeField] private Color dimTextColor = new Color(1f, 1f, 1f, 0.4f);
    [Tooltip("Backdrop behind the preview.")]
    [SerializeField] private Color stageColor = new Color(1f, 1f, 1f, 0.05f);

    [Header("Open button")]
    [Tooltip("Your own button that opens the screen. Empty = one is made in the menu's top right corner.")]
    [SerializeField] private Button openButton;
    [Tooltip("Position of the made button from the menu's top right corner.")]
    [SerializeField] private Vector2 openButtonOffset = new Vector2(-48f, -40f);
    [Tooltip("Color of the made button. Empty (alpha 0) = the theme's Accent, so it stands out from the menu.")]
    [SerializeField] private Color openButtonColor = new Color(0f, 0f, 0f, 0f);
    [Tooltip("How much the made button breathes and shines while it waits, so players notice it (0 = still).")]
    [SerializeField, Range(0f, 1f)] private float openButtonAttention = 1f;

    [Header("Preview")]
    [Tooltip("Degrees per second the character turns while nothing is being looked at in particular.")]
    [SerializeField] private float spinSpeed = 30f;
    [SerializeField, Min(0.01f)] private float fadeSeconds = 0.25f;

    [Header("Sound (optional; empty = the main menu's)")]
    [SerializeField] private AudioClip moveClip;
    [SerializeField] private AudioClip changeClip;
    [SerializeField] private AudioClip openClip;
    [SerializeField] private AudioClip closeClip;

    private const float RowHeight = 54f;
    private const float HeaderHeight = 50f;
    private const float RowGap = 6f;
    private const float StickThreshold = 0.55f;
    private const float RepeatDelay = 0.4f;
    private const float RepeatInterval = 0.11f;
    private const float InputGraceSeconds = 0.25f;

    private sealed class Row
    {
        public string label;
        public bool header;
        public bool action;
        public Func<string> value;
        public Func<Color?> swatch;
        public Action<int> change;
        public Action activate;
        public Func<bool> available;
        public Focus focus;

        public float y, height;
        public RectTransform rect;
        public Image background;
        public TMP_Text labelText, valueText;
        public Image swatchImage;
        public GameObject arrows;
    }

    private readonly List<Row> rows = new List<Row>();
    private readonly List<MotionDevice> devices = new List<MotionDevice>();

    private CanvasGroup menuScreen;
    private CanvasGroup screen;
    private RectTransform listViewport, listContent;
    private RawImage preview;
    private AudioSource audioSource;
    private CharacterPreviewStage stage;
    private ShirtDesign previewDesign;

    private bool built;
    private bool isOpen;
    private float blend;
    private float shownAt;
    private int selected;
    private float scroll;
    private int player;
    private CharacterLook look;
    private int preset = -1;
    private bool respawnPending, shirtPending, changedSinceOpen;
    private CharacterPreviewStage deviceStage;
    private int shownDevice = -1, shownDeviceColor = -1;

    private int lastVertical, lastHorizontal;
    private float nextVertical, nextHorizontal;
    private bool waitForNeutral;
    private float yaw, zoom;
    private bool dragging;
    private float spinPausedUntil;

    /// <summary>Whether the screen is open (the menu behind it should not read input).</summary>
    public bool IsOpen => isOpen;
    /// <summary>The screen was closed.</summary>
    public event Action Closed;

    // ---- Setup -----------------------------------------------------------------------------------

    /// <summary>Builds the screen next to <paramref name="menu"/> (the menu screen) and its open button.</summary>
    public void Attach(CanvasGroup menu, AudioClip menuMove = null, AudioClip menuConfirm = null, AudioClip menuBack = null)
    {
        menuScreen = menu;
        if (moveClip == null) moveClip = menuMove;
        if (changeClip == null) changeClip = menuMove;
        if (openClip == null) openClip = menuConfirm;
        if (closeClip == null) closeClip = menuBack;
        if (!built) Build();
    }

    private void Build()
    {
        if (menuScreen == null) return;
        Transform parent = menuScreen.transform.parent != null ? menuScreen.transform.parent : menuScreen.transform;
        if (font == null)
        {
            TMP_Text any = menuScreen.GetComponentInChildren<TMP_Text>(true);
            font = any != null ? any.font : TMP_Settings.defaultFontAsset;
        }
        audioSource = GetComponent<AudioSource>();
        if (audioSource == null)
        {
            audioSource = gameObject.AddComponent<AudioSource>();
            audioSource.playOnAwake = false;
        }

        // The screen, over the whole menu.
        var screenObject = new GameObject("Character Customizer", typeof(RectTransform), typeof(CanvasGroup));
        RectTransform screenRect = (RectTransform)screenObject.transform;
        screenRect.SetParent(parent, false);
        Stretch(screenRect);
        screenRect.SetAsLastSibling();
        screen = screenObject.GetComponent<CanvasGroup>();
        Image background = NewImage("Background", screenRect, panelColor);
        Stretch(background.rectTransform);

        TMP_Text titleText = NewText("Title", screenRect, title, 54f, textColor, TextAlignmentOptions.MidlineLeft);
        titleText.fontStyle = FontStyles.Bold;
        Place(titleText.rectTransform, new Vector2(0.04f, 0.88f), new Vector2(0.6f, 0.97f));

        // The list of options, scrolled to keep the chosen one in view.
        var viewportObject = new GameObject("Options", typeof(RectTransform), typeof(RectMask2D));
        listViewport = (RectTransform)viewportObject.transform;
        listViewport.SetParent(screenRect, false);
        Place(listViewport, new Vector2(0.04f, 0.12f), new Vector2(0.5f, 0.86f));
        var contentObject = new GameObject("Content", typeof(RectTransform));
        listContent = (RectTransform)contentObject.transform;
        listContent.SetParent(listViewport, false);
        listContent.anchorMin = new Vector2(0f, 1f);
        listContent.anchorMax = new Vector2(1f, 1f);
        listContent.pivot = new Vector2(0.5f, 1f);
        listContent.sizeDelta = Vector2.zero;

        // The preview.
        Image backdrop = NewImage("Preview Backdrop", screenRect, stageColor);
        Place(backdrop.rectTransform, new Vector2(0.54f, 0.1f), new Vector2(0.96f, 0.92f));
        var previewObject = new GameObject("Preview", typeof(RectTransform), typeof(RawImage));
        preview = previewObject.GetComponent<RawImage>();
        preview.rectTransform.SetParent(backdrop.rectTransform, false);
        Stretch(preview.rectTransform);
        preview.color = Color.white;
        preview.raycastTarget = true;
        preview.enabled = false;

        TMP_Text hintText = NewText("Hint", screenRect, hint, 26f, dimTextColor, TextAlignmentOptions.Center);
        Place(hintText.rectTransform, new Vector2(0.04f, 0.02f), new Vector2(0.96f, 0.08f));

        BuildRows();
        BuildOpenButton();

        screen.alpha = 0f;
        screen.interactable = screen.blocksRaycasts = false;
        screenObject.SetActive(false);
        built = true;
    }

    private void BuildOpenButton()
    {
        if (openButton == null && menuScreen != null) BuildMadeOpenButton();
        if (openButton == null) return;
        openButton.navigation = new Navigation { mode = Navigation.Mode.None };
        openButton.onClick.AddListener(() =>
        {
            Deselect();
            if (!isOpen) Open();
        });
    }

    private RectTransform madeButton;
    private RectTransform madeButtonShine;
    private RectTransform madeKeyChip;
    private TMP_Text madeKeyText;
    private RectTransform madeLabel, madeSubtitle;
    private float madeChipSize;
    private string shownKey;
    private float nextKeyCheck;
    private readonly List<MotionDevice> keyDevices = new List<MotionDevice>();

    /// <summary>A rounded button in the theme's accent: the controller key on a chip, a title and a subtitle.</summary>
    private void BuildMadeOpenButton()
    {
        Color fill = openButtonColor.a > 0f ? openButtonColor : ThemeColor("Accent", selectedRowColor);
        Color dark = ThemeColor("Dark", new Color(0.05f, 0.1f, 0.2f));
        Color ink = fill.grayscale > 0.62f ? dark : Color.white;
        bool subtitle = !string.IsNullOrEmpty(openButtonSubtitle);

        var holder = new GameObject("Customize Button", typeof(RectTransform));
        madeButton = (RectTransform)holder.transform;
        madeButton.SetParent((RectTransform)menuScreen.transform, false);
        madeButton.anchorMin = madeButton.anchorMax = madeButton.pivot = new Vector2(1f, 1f);
        madeButton.sizeDelta = new Vector2(400f, subtitle ? 104f : 84f);
        madeButton.anchoredPosition = openButtonOffset;

        Image shadow = NewImage("Shadow", madeButton, new Color(0f, 0f, 0f, 0.35f));
        RoundedSprites.Apply(shadow, 30f);
        Stretch(shadow.rectTransform);
        shadow.rectTransform.anchoredPosition = new Vector2(0f, -6f);
        shadow.raycastTarget = false;

        Image plate = NewImage("Plate", madeButton, fill);
        RoundedSprites.Apply(plate, 30f);
        Stretch(plate.rectTransform);
        openButton = plate.gameObject.AddComponent<Button>();
        ColorBlock colors = openButton.colors;
        colors.highlightedColor = new Color(1.08f, 1.08f, 1.08f, 1f);
        colors.pressedColor = new Color(0.85f, 0.85f, 0.85f, 1f);
        openButton.colors = colors;

        // A light band that sweeps across now and then.
        var shineMask = new GameObject("Shine Mask", typeof(RectTransform), typeof(RectMask2D));
        RectTransform maskRect = (RectTransform)shineMask.transform;
        maskRect.SetParent(plate.rectTransform, false);
        Stretch(maskRect);
        maskRect.offsetMin = new Vector2(10f, 4f);
        maskRect.offsetMax = new Vector2(-10f, -4f);
        Image shine = NewImage("Shine", maskRect, new Color(1f, 1f, 1f, 0.22f));
        shine.raycastTarget = false;
        madeButtonShine = shine.rectTransform;
        madeButtonShine.anchorMin = new Vector2(0f, 0f);
        madeButtonShine.anchorMax = new Vector2(0f, 1f);
        madeButtonShine.pivot = new Vector2(0.5f, 0.5f);
        madeButtonShine.sizeDelta = new Vector2(46f, 40f);
        madeButtonShine.localRotation = Quaternion.Euler(0f, 0f, -18f);
        madeButtonShine.anchoredPosition = new Vector2(-200f, 0f);

        // The controller key, on a round chip.
        float chipSize = subtitle ? 64f : 56f;
        Image chip = NewImage("Key", plate.rectTransform, dark);
        RoundedSprites.Apply(chip, chipSize * 0.5f);
        chip.raycastTarget = false;
        RectTransform chipRect = chip.rectTransform;
        chipRect.anchorMin = chipRect.anchorMax = new Vector2(0f, 0.5f);
        chipRect.pivot = new Vector2(0f, 0.5f);
        chipRect.sizeDelta = new Vector2(chipSize, chipSize);
        chipRect.anchoredPosition = new Vector2(20f, 0f);
        TMP_Text key = NewText("Label", chipRect, openButtonKey, 32f, Color.white, TextAlignmentOptions.Center);
        key.fontStyle = FontStyles.Bold;
        Stretch(key.rectTransform);
        chip.gameObject.SetActive(!string.IsNullOrEmpty(openButtonKey));
        madeKeyChip = chipRect;
        madeKeyText = key;
        madeChipSize = chipSize;

        float textLeft = string.IsNullOrEmpty(openButtonKey) ? 28f : 20f + chipSize + 18f;
        TMP_Text label = NewText("Label", plate.rectTransform, openButtonText, 38f, ink, TextAlignmentOptions.MidlineLeft);
        label.fontStyle = FontStyles.Bold;
        label.raycastTarget = false;
        Stretch(label.rectTransform);
        label.rectTransform.offsetMin = new Vector2(textLeft, subtitle ? 38f : 0f);
        label.rectTransform.offsetMax = new Vector2(-20f, subtitle ? -10f : 0f);
        madeLabel = label.rectTransform;
        if (subtitle)
        {
            Color soft = ink;
            soft.a = 0.8f;
            TMP_Text small = NewText("Subtitle", plate.rectTransform, openButtonSubtitle, 24f, soft, TextAlignmentOptions.MidlineLeft);
            small.raycastTarget = false;
            Stretch(small.rectTransform);
            small.rectTransform.offsetMin = new Vector2(textLeft, 14f);
            small.rectTransform.offsetMax = new Vector2(-20f, -60f);
            madeSubtitle = small.rectTransform;
        }
    }

    /// <summary>The made button breathes, and a shine crosses it every few seconds.</summary>
    private void AnimateMadeButton()
    {
        if (madeButton == null) return;
        UpdateMadeButtonKey();
        KeepMadeButtonClearOfLogos();
        float t = Time.unscaledTime;
        float attention = isOpen ? 0f : openButtonAttention;
        madeButton.localScale = Vector3.one * (1f + 0.035f * attention * (0.5f + 0.5f * Mathf.Sin(t * 2.6f)));
        if (madeButtonShine == null) return;
        const float Period = 3.2f, Sweep = 0.7f;
        float phase = Mathf.Repeat(t, Period);
        float width = madeButton.rect.width;
        bool sweeping = attention > 0f && phase < Sweep;
        madeButtonShine.gameObject.SetActive(sweeping);
        if (sweeping) madeButtonShine.anchoredPosition = new Vector2(Mathf.Lerp(-60f, width + 60f, Ease.OutCubic(phase / Sweep)), 0f);
    }

    /// <summary>
    /// The button that opens this screen on the controllers in use: Grip on a ZapBox (the trigger on one in the
    /// left hand), the stand-in's key on a simulated controller, else <see cref="openButtonKey"/> (Y).
    /// </summary>
    private string OpenKeyLabel()
    {
        ControllerHub.GetConnectedDevices(keyDevices);
        MotionDevice device = null;
        foreach (MotionDevice candidate in keyDevices)
        {
            if (device == null || (device.IsLeftHand && !candidate.IsLeftHand)) device = candidate;
        }
        if (device == null) return openButtonKey;
        // The menu opens this screen with Left on a right-hand controller and Up on a left-hand one.
        MotionButton button = device.IsLeftHand ? MotionButton.Up : MotionButton.Left;
        if (device is SimulatedDevice simulated) return simulated.ButtonName(button);
        if (device.Family == ControllerFamily.ZapBox) return device.IsLeftHand ? "Gatillo" : "Grip";
        return device.IsLeftHand ? "Arriba" : openButtonKey;
    }

    private readonly List<ThemedLogo> menuLogos = new List<ThemedLogo>();
    private float nextLogoCheck;

    /// <summary>
    /// On narrow screens (portrait) a wide brand logo in the other top corner can reach the made button: the button
    /// then moves down to just under the logo. Checked a few times a second (the screen can turn).
    /// </summary>
    private void KeepMadeButtonClearOfLogos()
    {
        if (Time.unscaledTime < nextLogoCheck) return;
        nextLogoCheck = Time.unscaledTime + 0.25f;
        RectTransform parent = madeButton.parent as RectTransform;
        if (parent == null) return;
        Canvas canvas = madeButton.GetComponentInParent<Canvas>();
        if (canvas != null) canvas = canvas.rootCanvas;
        if (menuLogos.Count == 0 && canvas != null) canvas.GetComponentsInChildren(true, menuLogos);

        // Where the button sits when nothing is in the way, in its parent's space (pivot: top right).
        Rect area = parent.rect;
        Vector2 size = madeButton.rect.size;
        float right = area.xMax + openButtonOffset.x;
        float top = area.yMax + openButtonOffset.y;
        var button = new Rect(right - size.x, top - size.y, size.x, size.y);

        float lowestTop = top;
        var corners = new Vector3[4];
        foreach (ThemedLogo logo in menuLogos)
        {
            if (logo == null || !logo.IsShowing || !logo.gameObject.activeInHierarchy) continue;
            ((RectTransform)logo.transform).GetWorldCorners(corners);
            Vector2 min = parent.InverseTransformPoint(corners[0]), max = parent.InverseTransformPoint(corners[2]);
            var logoRect = Rect.MinMaxRect(min.x, min.y, max.x, max.y);
            // Only logos the button would touch (with a small gap).
            if (logoRect.xMax + 16f <= button.xMin || logoRect.xMin - 16f >= button.xMax) continue;
            if (logoRect.yMin - 16f >= button.yMax || logoRect.yMax + 16f <= button.yMin) continue;
            lowestTop = Mathf.Min(lowestTop, logoRect.yMin - 20f);
        }
        float y = openButtonOffset.y + (lowestTop - top);
        Vector2 position = madeButton.anchoredPosition;
        if (Mathf.Abs(position.y - y) > 0.5f) madeButton.anchoredPosition = new Vector2(openButtonOffset.x, y);
    }

    /// <summary>Keeps the chip's key in step with the controllers (checked twice a second).</summary>
    private void UpdateMadeButtonKey()
    {
        if (madeKeyChip == null || string.IsNullOrEmpty(openButtonKey) || Time.unscaledTime < nextKeyCheck) return;
        nextKeyCheck = Time.unscaledTime + 0.5f;
        string key = OpenKeyLabel();
        if (key == shownKey) return;
        shownKey = key;
        madeKeyText.text = key;
        // One letter fits the circle; a word (Grip, Gatillo) gets a pill as wide as it needs.
        madeKeyText.fontSize = key.Length <= 2 ? 32f : 26f;
        madeKeyText.ForceMeshUpdate();
        float width = Mathf.Max(madeChipSize, madeKeyText.preferredWidth + 30f);
        madeKeyChip.sizeDelta = new Vector2(width, madeChipSize);
        float textLeft = 20f + width + 18f;
        madeButton.sizeDelta = new Vector2(400f + (width - madeChipSize), madeButton.sizeDelta.y);
        if (madeLabel != null) madeLabel.offsetMin = new Vector2(textLeft, madeLabel.offsetMin.y);
        if (madeSubtitle != null) madeSubtitle.offsetMin = new Vector2(textLeft, madeSubtitle.offsetMin.y);
    }

    private static Color ThemeColor(string key, Color fallback) =>
        GameTheme.Active != null && GameTheme.Active.TryGetColor(key, out Color color) ? color : fallback;

    private void BuildRows()
    {
        rows.Clear();
        PlayerCharacters settings = PlayerCharacters.Active;
        if (settings == null) return;

        PlayerCharacters.CustomizerOptions shown = settings.Customizer;
        if (shown.playerSelect)
        AddRow(new Row
        {
            label = "Jugador",
            value = () => "Jugador " + (player + 1),
            swatch = () => PlayerRoster.ColorOf(player),
            change = d => SwitchPlayer(Wrap(player + d, 0, settings.CustomizablePlayers - 1)),
        });

        bool anyPart = false;
        foreach (PlayerCharacters.PartSlot slot in settings.PartSlots)
            if (slot != null && slot.show && !string.IsNullOrEmpty(slot.part) && slot.Count > 0) anyPart = true;
        if (anyPart) AddHeader("Personaje");
        foreach (PlayerCharacters.PartSlot slot in settings.PartSlots)
        {
            if (slot == null || string.IsNullOrEmpty(slot.part) || slot.Count == 0 || !slot.show) continue;
            PlayerCharacters.PartSlot part = slot;
            AddRow(new Row
            {
                label = string.IsNullOrEmpty(part.label) ? part.part : part.label,
                value = () =>
                {
                    int v = look.VariantOf(part.part, part.allowNone ? -1 : 0);
                    return v < 0 ? "Ninguno" : (v + 1) + " de " + part.Count;
                },
                change = d =>
                {
                    int v = look.VariantOf(part.part, part.allowNone ? -1 : 0);
                    look.SetVariant(part.part, Wrap(v + d, part.allowNone ? -1 : 0, part.Count - 1));
                    Changed(true);
                },
                focus = IsHeadPart(part.part) ? Focus.Face : Focus.Spin,
            });
        }

        if (shown.shirtPresets || shown.style || shown.patternSize || shown.mainColor || shown.patternColor ||
            shown.number || shown.numberColor || shown.numberOnChest || shown.chestLogo || shown.backLogo)
            AddHeader("Camiseta");
        ShirtDesign[] presets = settings.Shirts;
        if (shown.shirtPresets && CountPresets(presets) > 0)
        {
            AddRow(new Row
            {
                label = "Diseño",
                value = () => preset >= 0 && preset < presets.Length && presets[preset] != null ? presets[preset].name : "Personalizado",
                change = d =>
                {
                    int next = preset;
                    for (int i = 0; i < presets.Length; i++)
                    {
                        next = Wrap(next + d, 0, presets.Length - 1);
                        if (presets[next] != null) break;
                    }
                    if (presets[next] == null) return;
                    look.shirt = ShirtLook.From(presets[next], player, settings);
                    Changed(false);
                    preset = next;
                },
            });
        }

        if (shown.style)
        AddRow(new Row
        {
            label = "Estilo",
            value = () => PatternName(PatternIndex(), settings),
            change = d =>
            {
                int count = 6 + settings.PatternTextures.Length;
                SetPattern(Wrap(PatternIndex() + d, 0, count - 1));
                Changed(false);
            },
        });
        Func<bool> design = () => look.shirt.useDesign;
        Func<bool> patterned = () => look.shirt.useDesign && look.shirt.pattern != ShirtDesign.Pattern.Solid;
        if (shown.patternSize)
        AddRow(new Row
        {
            label = "Tamaño del estampado",
            available = patterned,
            value = () => ShirtLook.PatternSizeNames[Mathf.Clamp(look.shirt.patternSize, 0, ShirtLook.PatternSizeNames.Length - 1)],
            change = d =>
            {
                look.shirt.patternSize = Mathf.Clamp(look.shirt.patternSize + d, 0, ShirtLook.PatternScales.Length - 1);
                Changed(false);
            },
        });
        if (shown.mainColor) AddColorRow("Color principal", design, () => look.shirt.baseColor, c => look.shirt.baseColor = c, Focus.Spin);
        if (shown.patternColor) AddColorRow("Color del estampado", patterned, () => look.shirt.patternColor, c => look.shirt.patternColor = c, Focus.Spin);
        if (shown.number)
        AddRow(new Row
        {
            label = "Número",
            available = design,
            value = () => look.shirt.showNumber ? look.shirt.number.ToString() : "Ninguno",
            change = d =>
            {
                int current = look.shirt.showNumber ? look.shirt.number : -1;
                int next = Wrap(current + d, -1, 99);
                look.shirt.showNumber = next >= 0;
                if (next >= 0) look.shirt.number = next;
                Changed(false);
            },
            focus = Focus.Back,
        });
        Func<bool> numbered = () => look.shirt.useDesign && look.shirt.showNumber;
        if (shown.numberColor) AddColorRow("Color del número", numbered, () => look.shirt.numberColor, c => look.shirt.numberColor = c, Focus.Back);
        if (shown.numberOnChest)
        AddRow(new Row
        {
            label = "Número en el pecho",
            available = numbered,
            value = () => look.shirt.numberOnChest ? "Sí" : "No",
            change = d =>
            {
                look.shirt.numberOnChest = !look.shirt.numberOnChest;
                Changed(false);
            },
            focus = Focus.Front,
        });
        if (shown.chestLogo) AddLogoRow("Logo del pecho", design, () => look.shirt.chestLogo, v => look.shirt.chestLogo = v, Focus.Front, settings);
        if (shown.backLogo) AddLogoRow("Logo de la espalda", design, () => look.shirt.backLogo, v => look.shirt.backLogo = v, Focus.Back, settings);

        if (shown.heldDevice && HeldDevices.Offered) AddDeviceRows(settings);

        AddHeader("");
        if (shown.randomButton) AddAction("Aleatorio", Randomize);
        if (shown.resetButton) AddAction("Restablecer", ResetPlayer);
        AddAction("Listo", Close);

        float y = 0f;
        foreach (Row row in rows)
        {
            row.y = y;
            row.rect.anchoredPosition = new Vector2(0f, -y);
            y += row.height + RowGap;
        }
        listContent.sizeDelta = new Vector2(0f, y);
    }

    /// <summary>The held device (phone, racket...): which model, and its color.</summary>
    private void AddDeviceRows(PlayerCharacters settings)
    {
        PlayerCharacters.HeldDevice[] devices = settings.HeldDevices;
        AddHeader(settings.HeldDeviceHeader);
        AddRow(new Row
        {
            label = "Modelo",
            value = () =>
            {
                PlayerCharacters.HeldDevice device = HeldDevices.DeviceOf(look, out _, out _);
                return device != null && !string.IsNullOrEmpty(device.name) ? device.name : "Original";
            },
            change = d =>
            {
                HeldDevices.DeviceOf(look, out int current, out _);
                int next = current;
                for (int i = 0; i < devices.Length; i++)
                {
                    next = Wrap(next + d, 0, devices.Length - 1);
                    if (devices[next] != null) break;
                }
                if (next == current) return;
                look.heldDevice = next;
                look.deviceColor = 0;
                DeviceChanged();
            },
            focus = Focus.Device,
        });
        AddRow(new Row
        {
            label = "Color",
            available = () => HeldDevices.DeviceOf(look, out _, out _)?.ColorCount > 0,
            value = () =>
            {
                PlayerCharacters.HeldDevice device = HeldDevices.DeviceOf(look, out _, out int color);
                PlayerCharacters.DeviceColor entry = device != null && device.ColorCount > 0 ? device.colors[color] : null;
                return entry != null && !string.IsNullOrEmpty(entry.name) ? entry.name : "Original";
            },
            swatch = () =>
            {
                PlayerCharacters.HeldDevice device = HeldDevices.DeviceOf(look, out _, out int color);
                PlayerCharacters.DeviceColor entry = device != null && device.ColorCount > 0 ? device.colors[color] : null;
                return entry != null ? entry.swatch : (Color?)null;
            },
            change = d =>
            {
                PlayerCharacters.HeldDevice device = HeldDevices.DeviceOf(look, out _, out int color);
                if (device == null || device.ColorCount < 2) return;
                look.deviceColor = Wrap(color + d, 0, device.ColorCount - 1);
                DeviceChanged();
            },
            focus = Focus.Device,
        });
    }

    /// <summary>The device or its color changed: save it (the preview follows on its own).</summary>
    private void DeviceChanged()
    {
        CharacterLooks.Save(player, look, writeToDisk: false);
        changedSinceOpen = true;
        PlayClip(changeClip);
    }

    private static int CountPresets(ShirtDesign[] presets)
    {
        int count = 0;
        foreach (ShirtDesign preset in presets)
            if (preset != null) count++;
        return count;
    }

    private static bool IsHeadPart(string part) =>
        part == "Faces" || part == "Hairstyle" || part == "Hat" || part == "Glasses" || part == "Accessories" || part == "Mustache";

    private void AddColorRow(string label, Func<bool> available, Func<Color> get, Action<Color> set, Focus focus)
    {
        AddRow(new Row
        {
            label = label,
            available = available,
            value = () => ColorName(get()),
            swatch = () => get(),
            change = d =>
            {
                PlayerCharacters.NamedColor[] palette = Palette();
                int index = NearestColor(get(), out bool exact);
                // From a color off the palette, the first step lands on the nearest one.
                int next = exact || d == 0 ? Wrap(index + d, 0, palette.Length - 1) : index;
                set(palette[next].color);
                Changed(false);
            },
            focus = focus,
        });
    }

    private void AddLogoRow(string label, Func<bool> available, Func<int> get, Action<int> set, Focus focus, PlayerCharacters settings)
    {
        AddRow(new Row
        {
            label = label,
            available = available,
            value = () =>
            {
                int index = get();
                PlayerCharacters.LogoOption[] options = settings.LogoOptions;
                if (index < 0 || index >= options.Length || options[index] == null) return "Ninguno";
                return string.IsNullOrEmpty(options[index].label) ? "Logo " + (index + 1) : options[index].label;
            },
            change = d =>
            {
                set(Wrap(get() + d, -1, settings.LogoOptions.Length - 1));
                Changed(false);
            },
            focus = focus,
        });
    }

    private void AddHeader(string label)
    {
        var row = new Row { label = label, header = true, height = HeaderHeight };
        var rowObject = new GameObject("Header " + label, typeof(RectTransform));
        row.rect = (RectTransform)rowObject.transform;
        SetUpRowRect(row);
        row.labelText = NewText("Label", row.rect, label.ToUpperInvariant(), 26f, headerColor, TextAlignmentOptions.BottomLeft);
        row.labelText.fontStyle = FontStyles.Bold;
        row.labelText.characterSpacing = 6f;
        Stretch(row.labelText.rectTransform);
        row.labelText.rectTransform.offsetMin = new Vector2(8f, 6f);
        rows.Add(row);
    }

    private void AddAction(string label, Action activate)
    {
        AddRow(new Row { label = label, action = true, activate = activate, change = d => { if (d > 0) activate(); } });
    }

    private void AddRow(Row row)
    {
        row.height = RowHeight;
        row.background = NewImage("Row " + row.label, listContent, rowColor);
        row.rect = row.background.rectTransform;
        SetUpRowRect(row);
        int index = rows.Count;
        Button button = row.background.gameObject.AddComponent<Button>();
        button.transition = Selectable.Transition.None;
        button.navigation = new Navigation { mode = Navigation.Mode.None };
        button.onClick.AddListener(() => RowClicked(index));

        if (row.action)
        {
            row.labelText = NewText("Label", row.rect, row.label, 32f, textColor, TextAlignmentOptions.Center);
            row.labelText.fontStyle = FontStyles.Bold;
            Stretch(row.labelText.rectTransform);
            rows.Add(row);
            return;
        }

        row.labelText = NewText("Label", row.rect, row.label, 30f, textColor, TextAlignmentOptions.MidlineLeft);
        Place(row.labelText.rectTransform, new Vector2(0f, 0f), new Vector2(0.44f, 1f));
        row.labelText.rectTransform.offsetMin = new Vector2(24f, 0f);

        var arrows = new GameObject("Value", typeof(RectTransform));
        RectTransform valueArea = (RectTransform)arrows.transform;
        valueArea.SetParent(row.rect, false);
        Place(valueArea, new Vector2(0.44f, 0f), new Vector2(1f, 1f));
        row.arrows = arrows;
        AddArrow(valueArea, "<", new Vector2(0f, 0.5f), new Vector2(30f, 0f), index, -1);
        AddArrow(valueArea, ">", new Vector2(1f, 0.5f), new Vector2(-30f, 0f), index, 1);

        row.valueText = NewText("Value", valueArea, "", 30f, textColor, TextAlignmentOptions.Center);
        Stretch(row.valueText.rectTransform);
        row.valueText.rectTransform.offsetMin = new Vector2(row.swatch != null ? 96f : 60f, 0f);
        row.valueText.rectTransform.offsetMax = new Vector2(-60f, 0f);
        if (row.swatch != null)
        {
            row.swatchImage = NewImage("Swatch", valueArea, Color.white);
            RectTransform swatch = row.swatchImage.rectTransform;
            swatch.anchorMin = swatch.anchorMax = new Vector2(0f, 0.5f);
            swatch.sizeDelta = new Vector2(30f, 30f);
            swatch.anchoredPosition = new Vector2(80f, 0f);
            row.swatchImage.raycastTarget = false;
            Outline outline = row.swatchImage.gameObject.AddComponent<Outline>();
            outline.effectColor = new Color(0f, 0f, 0f, 0.6f);
        }
        rows.Add(row);
    }

    private void AddArrow(RectTransform parent, string glyph, Vector2 anchor, Vector2 position, int row, int direction)
    {
        Image plate = NewImage("Arrow " + glyph, parent, new Color(1f, 1f, 1f, 0.08f));
        RectTransform rect = plate.rectTransform;
        rect.anchorMin = rect.anchorMax = anchor;
        rect.sizeDelta = new Vector2(46f, 46f);
        rect.anchoredPosition = position;
        Button button = plate.gameObject.AddComponent<Button>();
        button.navigation = new Navigation { mode = Navigation.Mode.None };
        button.onClick.AddListener(() =>
        {
            Deselect();
            if (!isOpen) return;
            Select(row);
            ChangeSelected(direction);
        });
        TMP_Text label = NewText("Glyph", rect, glyph, 32f, textColor, TextAlignmentOptions.Center);
        label.fontStyle = FontStyles.Bold;
        Stretch(label.rectTransform);
    }

    private void SetUpRowRect(Row row)
    {
        row.rect.SetParent(listContent, false);
        row.rect.anchorMin = new Vector2(0f, 1f);
        row.rect.anchorMax = new Vector2(1f, 1f);
        row.rect.pivot = new Vector2(0.5f, 1f);
        row.rect.sizeDelta = new Vector2(0f, row.height);
    }

    // ---- Open and close --------------------------------------------------------------------------

    /// <summary>Opens the screen (for the player last edited, or player 1).</summary>
    public void Open()
    {
        if (!built) Build();
        if (!built || isOpen) return;
        isOpen = true;
        shownAt = Time.unscaledTime;
        waitForNeutral = true;
        dragging = false;
        changedSinceOpen = false;
        screen.gameObject.SetActive(true);
        screen.transform.SetAsLastSibling();
        if (previewDesign == null)
        {
            previewDesign = ScriptableObject.CreateInstance<ShirtDesign>();
            previewDesign.name = "Preview Shirt";
            previewDesign.hideFlags = HideFlags.DontSave;
        }
        if (stage == null) stage = new CharacterPreviewStage("Character Preview Stage");
        SwitchPlayer(Mathf.Clamp(player, 0, Mathf.Max(0, (PlayerCharacters.Active?.CustomizablePlayers ?? 1) - 1)));
        selected = FirstSelectable();
        scroll = 0f;
        InputActivity.MarkActive();
        PlayClip(openClip);
    }

    /// <summary>Saves and closes the screen.</summary>
    public void Close()
    {
        if (!isOpen) return;
        isOpen = false;
        if (changedSinceOpen) PlayerPrefs.Save();
        PlayClip(closeClip);
        Deselect();
        Closed?.Invoke();
    }

    private void OnDestroy()
    {
        stage?.Dispose();
        stage = null;
        if (previewDesign != null) Destroy(previewDesign);
    }

    // ---- Players and their look --------------------------------------------------------------------

    private void SwitchPlayer(int index)
    {
        player = index;
        look = CharacterLooks.StartingLook(player);
        preset = -1;
        respawnPending = true;
        shirtPending = false;
    }

    /// <summary>The look changed: save it and update the preview (respawn for parts, re-dress for the shirt).</summary>
    private void Changed(bool parts)
    {
        preset = -1;
        if (parts) respawnPending = true;
        else shirtPending = true;
        CharacterLooks.Save(player, look, writeToDisk: false);
        changedSinceOpen = true;
        PlayClip(changeClip);
    }

    private void ResetPlayer()
    {
        CharacterLooks.Clear(player);
        look = CharacterLooks.DefaultLook(player);
        preset = -1;
        respawnPending = true;
        PlayClip(changeClip);
    }

    private void Randomize()
    {
        PlayerCharacters settings = PlayerCharacters.Active;
        if (settings == null) return;
        foreach (PlayerCharacters.PartSlot slot in settings.PartSlots)
        {
            if (slot == null || string.IsNullOrEmpty(slot.part) || slot.Count == 0) continue;
            // Optional extras (hats, glasses...) stay off now and then.
            bool none = slot.allowNone && UnityEngine.Random.value < 0.4f;
            look.SetVariant(slot.part, none ? -1 : UnityEngine.Random.Range(0, slot.Count));
        }
        PlayerCharacters.NamedColor[] palette = Palette();
        ShirtLook shirt = look.shirt;
        shirt.useDesign = true;
        shirt.pattern = (ShirtDesign.Pattern)UnityEngine.Random.Range(0, 5);
        if (settings.PatternTextures.Length > 0 && UnityEngine.Random.value < 0.25f)
        {
            shirt.pattern = ShirtDesign.Pattern.Texture;
            shirt.patternTexture = UnityEngine.Random.Range(0, settings.PatternTextures.Length);
        }
        shirt.patternSize = UnityEngine.Random.Range(1, ShirtLook.PatternScales.Length - 1);
        int baseIndex = UnityEngine.Random.Range(0, palette.Length);
        int patternIndex = Wrap(baseIndex + UnityEngine.Random.Range(1, palette.Length), 0, palette.Length - 1);
        shirt.baseColor = palette[baseIndex].color;
        shirt.patternColor = palette[patternIndex].color;
        shirt.numberColor = Contrast(shirt.baseColor, palette);
        shirt.showNumber = UnityEngine.Random.value < 0.85f;
        shirt.number = UnityEngine.Random.Range(1, 100);
        shirt.numberOnChest = UnityEngine.Random.value < 0.3f;
        int logos = settings.LogoOptions.Length;
        shirt.chestLogo = logos > 0 && UnityEngine.Random.value < 0.6f ? UnityEngine.Random.Range(0, logos) : -1;
        shirt.backLogo = logos > 0 && UnityEngine.Random.value < 0.4f ? UnityEngine.Random.Range(0, logos) : -1;
        PlayerCharacters.HeldDevice held = HeldDevices.DeviceOf(look, out _, out _);
        if (settings.Customizer.heldDevice && held != null && held.ColorCount > 0)
            look.deviceColor = UnityEngine.Random.Range(0, held.ColorCount);
        Changed(true);
    }

    /// <summary>The palette color that reads best on <paramref name="background"/>.</summary>
    private static Color Contrast(Color background, PlayerCharacters.NamedColor[] palette)
    {
        float light = background.grayscale;
        Color best = light > 0.5f ? Color.black : Color.white;
        float bestScore = -1f;
        foreach (PlayerCharacters.NamedColor entry in palette)
        {
            float score = Mathf.Abs(entry.color.grayscale - light);
            if (score > bestScore)
            {
                bestScore = score;
                best = entry.color;
            }
        }
        return best;
    }

    // The "Estilo" options: 0 the model's own shirt, 1-5 the drawn patterns, then the pattern images.
    private int PatternIndex()
    {
        ShirtLook shirt = look.shirt;
        if (!shirt.useDesign) return 0;
        if (shirt.pattern == ShirtDesign.Pattern.Texture) return 6 + Mathf.Max(0, shirt.patternTexture);
        return 1 + (int)shirt.pattern;
    }

    private void SetPattern(int index)
    {
        ShirtLook shirt = look.shirt;
        shirt.useDesign = index != 0;
        if (index == 0) return;
        if (index >= 6)
        {
            shirt.pattern = ShirtDesign.Pattern.Texture;
            shirt.patternTexture = index - 6;
        }
        else shirt.pattern = (ShirtDesign.Pattern)(index - 1);
    }

    private static string PatternName(int index, PlayerCharacters settings)
    {
        switch (index)
        {
            case 0: return "Original";
            case 1: return "Liso";
            case 2: return "Rayas horizontales";
            case 3: return "Rayas verticales";
            case 4: return "Cuadros";
            case 5: return "Diagonales";
        }
        Texture2D[] textures = settings.PatternTextures;
        int texture = index - 6;
        return texture >= 0 && texture < textures.Length && textures[texture] != null ? textures[texture].name : "Imagen " + (texture + 1);
    }

    private static PlayerCharacters.NamedColor[] Palette()
    {
        PlayerCharacters settings = PlayerCharacters.Active;
        return settings != null ? settings.ShirtColors : PlayerCharacters.DefaultShirtColors;
    }

    private static int NearestColor(Color color, out bool exact)
    {
        PlayerCharacters.NamedColor[] palette = Palette();
        int best = 0;
        float bestDistance = float.MaxValue;
        for (int i = 0; i < palette.Length; i++)
        {
            Color c = palette[i].color;
            float distance = (c.r - color.r) * (c.r - color.r) + (c.g - color.g) * (c.g - color.g) + (c.b - color.b) * (c.b - color.b);
            if (distance < bestDistance)
            {
                bestDistance = distance;
                best = i;
            }
        }
        exact = bestDistance < 0.0004f;
        return best;
    }

    private static string ColorName(Color color)
    {
        int index = NearestColor(color, out bool exact);
        return exact ? Palette()[index].name : "Otro";
    }

    // ---- Every frame -----------------------------------------------------------------------------

    private void Update()
    {
        if (!built) return;
        AnimateMadeButton();
        float dt = Time.unscaledDeltaTime;
        float target = isOpen ? 1f : 0f;
        if (blend != target)
        {
            blend = Mathf.MoveTowards(blend, target, dt / fadeSeconds);
            float eased = Mathf.SmoothStep(0f, 1f, blend);
            screen.alpha = eased;
            screen.transform.localScale = Vector3.one * Mathf.Lerp(1.03f, 1f, eased);
            if (!isOpen && blend <= 0f)
            {
                screen.gameObject.SetActive(false);
                // Nothing to render while closed: free the picture.
                stage?.Dispose();
                stage = null;
                preview.texture = null;
                preview.enabled = false;
            }
        }
        screen.interactable = screen.blocksRaycasts = isOpen;
        if (!isOpen || look == null) return;

        HandleInput(dt);
        UpdatePreview(dt);
        UpdateRows(dt);
    }

    private void HandleInput(float dt)
    {
        if (Time.unscaledTime - shownAt < InputGraceSeconds) return;
        ReadInput(out int vertical, out int horizontal, out bool confirm, out bool back);
        if (vertical != 0 || horizontal != 0 || confirm || back) InputActivity.MarkActive();
        if (back)
        {
            Close();
            return;
        }

        if (waitForNeutral)
        {
            if (vertical == 0 && horizontal == 0) waitForNeutral = false;
            return;
        }
        float now = Time.unscaledTime;
        if (Repeats(vertical, ref lastVertical, ref nextVertical, now)) Move(vertical);
        if (Repeats(horizontal, ref lastHorizontal, ref nextHorizontal, now)) ChangeSelected(horizontal);
        if (confirm && selected >= 0 && selected < rows.Count)
        {
            Row row = rows[selected];
            if (row.action) row.activate?.Invoke();
            else ChangeSelected(1);
        }

        Mouse mouse = Mouse.current;
        if (mouse != null)
        {
            float wheel = mouse.scroll.ReadValue().y;
            if (Mathf.Abs(wheel) > 0.01f && !OverPreview(mouse.position.ReadValue())) Move(wheel > 0f ? -1 : 1);
        }
    }

    /// <summary>One step when a direction is pushed, then repeats while it is held.</summary>
    private static bool Repeats(int direction, ref int last, ref float next, float now)
    {
        bool step = false;
        if (direction != 0 && direction != last)
        {
            step = true;
            next = now + RepeatDelay;
        }
        else if (direction != 0 && now >= next)
        {
            step = true;
            next = now + RepeatInterval;
        }
        last = direction;
        return step;
    }

    private void ReadInput(out int vertical, out int horizontal, out bool confirm, out bool back)
    {
        int up = 0, right = 0;
        confirm = back = false;

        Keyboard keyboard = Keyboard.current;
        if (keyboard != null)
        {
            if (keyboard.upArrowKey.isPressed || keyboard.wKey.isPressed) up += 1;
            if (keyboard.downArrowKey.isPressed || keyboard.sKey.isPressed) up -= 1;
            if (keyboard.leftArrowKey.isPressed || keyboard.aKey.isPressed) right -= 1;
            if (keyboard.rightArrowKey.isPressed || keyboard.dKey.isPressed) right += 1;
            confirm |= keyboard.enterKey.wasPressedThisFrame || keyboard.numpadEnterKey.wasPressedThisFrame || keyboard.spaceKey.wasPressedThisFrame;
            back |= keyboard.escapeKey.wasPressedThisFrame || keyboard.backspaceKey.wasPressedThisFrame;
        }

        Gamepad gamepad = Gamepad.current;
        if (gamepad != null)
        {
            Vector2 stick = gamepad.leftStick.ReadValue();
            if (gamepad.dpad.up.isPressed || stick.y > StickThreshold) up += 1;
            if (gamepad.dpad.down.isPressed || stick.y < -StickThreshold) up -= 1;
            if (gamepad.dpad.left.isPressed || stick.x < -StickThreshold) right -= 1;
            if (gamepad.dpad.right.isPressed || stick.x > StickThreshold) right += 1;
            confirm |= gamepad.buttonSouth.wasPressedThisFrame;
            back |= gamepad.buttonEast.wasPressedThisFrame || gamepad.buttonNorth.wasPressedThisFrame;
        }

        // Every controller works here: sticks, the left Joy-Con's arrow buttons, A / B / X on the right one.
        ControllerHub.GetConnectedDevices(devices);
        foreach (MotionDevice device in devices)
        {
            Vector2 stick = PlayerRigBuilder.StickWithDeadzone(device, 0.25f);
            if (stick.y > StickThreshold) up += 1;
            if (stick.y < -StickThreshold) up -= 1;
            if (stick.x < -StickThreshold) right -= 1;
            if (stick.x > StickThreshold) right += 1;
            if (device.IsLeftHand)
            {
                if (device.IsPressed(MotionButton.Up)) up += 1;
                if (device.IsPressed(MotionButton.Down)) up -= 1;
                if (device.IsPressed(MotionButton.Left)) right -= 1;
                if (device.IsPressed(MotionButton.Right)) right += 1;
            }
            else
            {
                confirm |= device.WasPressedThisFrame(MotionButton.Right);
                back |= device.WasPressedThisFrame(MotionButton.Down) || device.WasPressedThisFrame(MotionButton.Up);
            }
        }

        // Several sources pushing the same way (e.g. a simulated controller on the keyboard) count once.
        vertical = -Math.Sign(up);
        horizontal = Math.Sign(right);
    }

    private void Move(int direction)
    {
        int index = selected;
        for (int i = 0; i < rows.Count; i++)
        {
            int next = index + direction;
            if (next < 0 || next >= rows.Count) return;
            index = next;
            if (!rows[index].header) break;
        }
        if (rows[index].header) return;
        Select(index);
        PlayClip(moveClip);
    }

    private void Select(int index)
    {
        if (index < 0 || index >= rows.Count || rows[index].header) return;
        selected = index;
    }

    private void ChangeSelected(int direction)
    {
        if (selected < 0 || selected >= rows.Count) return;
        Row row = rows[selected];
        if (row.header || row.change == null) return;
        if (row.available != null && !row.available()) return;
        row.change(direction);
    }

    private void RowClicked(int index)
    {
        Deselect();
        if (!isOpen) return;
        Select(index);
        if (rows[index].action) rows[index].activate?.Invoke();
    }

    private int FirstSelectable()
    {
        for (int i = 0; i < rows.Count; i++)
            if (!rows[i].header) return i;
        return 0;
    }

    // The buttons only take clicks: keep the EventSystem from also "submitting" them with Enter or A.
    private static void Deselect()
    {
        if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null);
    }

    // ---- Preview ---------------------------------------------------------------------------------

    private void UpdatePreview(float dt)
    {
        if (stage == null) return;
        PlayerCharacters settings = PlayerCharacters.Active;
        if (respawnPending)
        {
            respawnPending = false;
            shirtPending = false;
            stage.Show(settings != null ? settings.CharacterFor(player) : null, look, ShirtFor(settings), player);
        }
        else if (shirtPending)
        {
            shirtPending = false;
            stage.Dress(ShirtFor(settings), player);
        }

        if (HeldDevices.Offered)
        {
            HeldDevices.DeviceOf(look, out int deviceIndex, out int colorIndex);
            if (deviceStage != stage || deviceIndex != shownDevice || colorIndex != shownDeviceColor)
            {
                deviceStage = stage;
                shownDevice = deviceIndex;
                shownDeviceColor = colorIndex;
                CharacterLook painted = look;
                stage.ShowDevice(HeldDevices.ModelFor(look, HeldDevices.ThemeModel()), model => HeldDevices.Paint(model, painted));
            }
        }

        // The picture matches the space it is shown in.
        Canvas canvas = preview.canvas;
        float scale = canvas != null ? canvas.scaleFactor : 1f;
        Rect rect = preview.rectTransform.rect;
        stage.Resize(Mathf.RoundToInt(rect.width * scale), Mathf.RoundToInt(rect.height * scale));
        preview.texture = stage.Texture;
        preview.enabled = stage.Texture != null;

        // Drag to turn; otherwise it turns on its own, or towards what is being changed.
        Mouse mouse = Mouse.current;
        float now = Time.unscaledTime;
        if (mouse != null)
        {
            if (mouse.leftButton.wasPressedThisFrame && OverPreview(mouse.position.ReadValue())) dragging = true;
            if (!mouse.leftButton.isPressed) dragging = false;
            if (dragging)
            {
                yaw -= mouse.delta.ReadValue().x * 0.45f;
                spinPausedUntil = now + 2f;
            }
        }
        Focus focus = selected >= 0 && selected < rows.Count ? rows[selected].focus : Focus.Spin;
        stage.DeviceMode = focus == Focus.Device && stage.Device != null;
        float ease = 1f - Mathf.Exp(-6f * dt);
        if (!dragging)
        {
            if (focus == Focus.Spin || focus == Focus.Device)
            {
                if (now >= spinPausedUntil) yaw += spinSpeed * dt;
            }
            else
            {
                float wanted = focus == Focus.Back ? 180f : focus == Focus.Front ? 20f : 12f;
                yaw = Mathf.LerpAngle(yaw, wanted, ease);
            }
        }
        yaw = Mathf.Repeat(yaw, 360f);
        zoom = Mathf.Lerp(zoom, focus == Focus.Face ? 1f : 0f, ease);
        stage.Yaw = yaw;
        stage.Zoom = zoom;
        stage.Tick();
    }

    private ShirtDesign ShirtFor(PlayerCharacters settings)
    {
        if (look.shirt == null || !look.shirt.useDesign) return null;
        look.shirt.WriteTo(previewDesign, settings);
        return previewDesign;
    }

    private bool OverPreview(Vector2 screenPoint)
    {
        if (preview == null) return false;
        Canvas canvas = preview.canvas;
        Camera eventCamera = canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.worldCamera : null;
        return RectTransformUtility.RectangleContainsScreenPoint(preview.rectTransform, screenPoint, eventCamera);
    }

    // ---- Rows ------------------------------------------------------------------------------------

    private void UpdateRows(float dt)
    {
        float ease = 1f - Mathf.Exp(-14f * dt);
        for (int i = 0; i < rows.Count; i++)
        {
            Row row = rows[i];
            if (row.header) continue;
            bool isSelected = i == selected;
            bool available = row.available == null || row.available();
            row.background.color = Color.Lerp(row.background.color, isSelected ? selectedRowColor : rowColor, ease);
            row.labelText.color = available ? textColor : dimTextColor;
            if (row.valueText != null)
            {
                row.valueText.SetText(row.value != null ? row.value() : "");
                row.valueText.color = available ? textColor : dimTextColor;
            }
            if (row.swatchImage != null)
            {
                Color? swatch = row.swatch();
                row.swatchImage.enabled = swatch.HasValue && available;
                if (swatch.HasValue) row.swatchImage.color = swatch.Value;
            }
            if (row.arrows != null)
            {
                CanvasGroup arrows = row.arrows.GetComponent<CanvasGroup>();
                if (arrows == null) arrows = row.arrows.AddComponent<CanvasGroup>();
                arrows.alpha = available ? 1f : 0.5f;
            }
        }

        // Keep the chosen line in view.
        if (selected >= 0 && selected < rows.Count)
        {
            Row row = rows[selected];
            float viewport = listViewport.rect.height;
            float content = listContent.sizeDelta.y;
            float wanted = Mathf.Clamp(row.y + row.height * 0.5f - viewport * 0.5f, 0f, Mathf.Max(0f, content - viewport));
            scroll = Mathf.Lerp(scroll, wanted, 1f - Mathf.Exp(-12f * dt));
            listContent.anchoredPosition = new Vector2(0f, scroll);
        }
    }

    // ---- Helpers ---------------------------------------------------------------------------------

    private static int Wrap(int value, int min, int max)
    {
        if (max < min) return min;
        int count = max - min + 1;
        return min + ((value - min) % count + count) % count;
    }

    private void PlayClip(AudioClip clip)
    {
        if (clip != null && audioSource != null && !GameFeelSettings.AudioMuted) audioSource.PlayOneShot(clip);
    }

    private static void Stretch(RectTransform rect)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = rect.offsetMax = Vector2.zero;
    }

    private static void Place(RectTransform rect, Vector2 min, Vector2 max)
    {
        rect.anchorMin = min;
        rect.anchorMax = max;
        rect.offsetMin = rect.offsetMax = Vector2.zero;
    }

    private static Image NewImage(string name, RectTransform parent, Color color)
    {
        var imageObject = new GameObject(name, typeof(RectTransform), typeof(Image));
        imageObject.transform.SetParent(parent, false);
        Image image = imageObject.GetComponent<Image>();
        image.color = color;
        return image;
    }

    private TMP_Text NewText(string name, RectTransform parent, string text, float size, Color color, TextAlignmentOptions alignment)
    {
        var textObject = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
        textObject.transform.SetParent(parent, false);
        TextMeshProUGUI label = textObject.GetComponent<TextMeshProUGUI>();
        if (font != null) label.font = font;
        label.text = text;
        label.fontSize = size;
        label.color = color;
        label.alignment = alignment;
        label.enableWordWrapping = false;
        label.overflowMode = TextOverflowModes.Ellipsis;
        label.raycastTarget = false;
        return label;
    }
}
