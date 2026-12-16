using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Join screen for minigames with several players (or one player with a single controller).
/// One card per seat shows who joined, their controllers and calibration; the footer explains how
/// to join, leave, change team and start. It also reopens mid-match when a player's controller
/// drops out ("reconnect" mode) and closes itself once everyone is back.
/// <para>
/// <see cref="MinigameStartMenu"/> creates it when a <see cref="MinigamePlayers"/> needs it. It
/// builds its own UI: inside the menu's Lobby Area if assigned, otherwise as a centered overlay.
/// Runs on unscaled time.
/// </para>
/// </summary>
[DisallowMultipleComponent]
public sealed class PlayerLobby : MonoBehaviour
{
    [Header("Text")]
    [SerializeField] private string title = "JUGADORES";
    [SerializeField] private string reconnectTitle = "RECONECTANDO MANDOS";
    [SerializeField] private string emptySeatText = "Pulsa un botón\npara unirte";
    [SerializeField] private string singleChoiceText = "Pulsa un botón en el mando que quieras usar";
    [SerializeField] private string joinHint = "Pulsa un botón en tu mando para unirte";
    [SerializeField] private string joinPairHint = "Pulsa un botón en cada uno de tus dos mandos para unirte";
    [SerializeField] private string leaveHint = "Mantén + o − para salir";
    [Tooltip("{0} = the button (PlayerRoster.TeamButton).")]
    [SerializeField] private string teamHint = "{0} para cambiar de equipo";
    [SerializeField] private string zapBoxHint = "ZapBox: pulsa A en el mando de tu mano derecha";
    [Tooltip("{0} = player name, {1} = button.")]
    [SerializeField] private string startPrompt = "{0}: pulsa {1} para empezar";
    [Tooltip("{0} = minimum players.")]
    [SerializeField] private string needPlayersText = "Se necesitan al menos {0} jugadores";
    [SerializeField] private string waitingReadyText = "Esperando a que todos estén listos…";
    [Tooltip("{0} = hand (izquierdo/derecho).")]
    [SerializeField] private string missingHandText = "Falta el mando {0}";
    [SerializeField] private string leftHandName = "izquierdo";
    [SerializeField] private string rightHandName = "derecho";
    [SerializeField] private string disconnectedText = "Sin conexión";
    [SerializeField] private string holdStillText = "Déjalo quieto…";
    [Tooltip("{0} = percent.")]
    [SerializeField] private string calibratingText = "Calibrando {0}%";
    [SerializeField] private string readyText = "¡Listo!";
    [SerializeField] private string reconnectHint = "Vuelve a conectar los mandos que faltan";
    [Tooltip("Split screen: where the player's view will be. {0} = area (izquierda, derecha, arriba...).")]
    [SerializeField] private string screenAreaText = "Tu pantalla: {0}";

    [Header("Sections")]
    [Tooltip("Shows the hints (join, leave, team...) and the menu's options (players, difficulty...) as separate cards " +
             "above one prompt line, instead of lines of text.")]
    [SerializeField] private bool sectionedFooter = true;
    [Tooltip("Small line at the bottom of an empty seat when each player joins with two controllers.")]
    [SerializeField] private string joinPairValue = "Un botón en cada mando";
    [Tooltip("Opacity of the small line at the bottom of each seat (how to join or leave: Leave Hint).")]
    [SerializeField, Range(0f, 1f)] private float seatHintOpacity = 0.45f;
    [SerializeField] private string teamTitle = "Equipo";
    [Tooltip("{0} = the button (PlayerRoster.TeamButton).")]
    [SerializeField] private string teamValue = "{0}";
    [SerializeField] private string teamSectionHint = "cambiar";
    [SerializeField] private string zapBoxTitle = "ZapBox";
    [SerializeField] private string zapBoxValue = "A en la mano derecha";
    [Tooltip("Warning card while no controller at all is connected.")]
    [SerializeField] private string noControllerTitle = "Sin mandos";
    [SerializeField] private string noControllerValue = "No se ha encontrado ningún mando";
    [SerializeField] private string noControllerHint = "Pulsa un botón en un mando para conectarlo";

    [Header("Controller icons")]
    [Tooltip("Seat cards show each controller as an icon that fills up while it calibrates and shakes when it is moved. " +
             "Empty = a plain rounded shape. The start menu passes its own icons (Controller Icons) when it has them.")]
    [SerializeField] private Sprite leftControllerIcon;
    [SerializeField] private Sprite rightControllerIcon;

    [Header("Look")]
    [SerializeField] private Color panelColor = new Color(0.04f, 0.08f, 0.18f, 0.92f);
    [SerializeField] private Color cardColor = new Color(1f, 1f, 1f, 0.07f);
    [SerializeField] private Color textColor = new Color(0.97f, 0.97f, 0.92f, 1f);
    [SerializeField] private Color readyColor = new Color(0.78f, 0.93f, 0.17f, 1f);
    [SerializeField] private Color problemColor = new Color(1f, 0.55f, 0.45f, 1f);
    [Tooltip("Seconds 'ready' stays up before reconnect mode closes.")]
    [SerializeField, Min(0f)] private float closeDelay = 0.9f;

    private sealed class Card
    {
        public RectTransform root;
        public Image background, strip;
        public TMP_Text name, status, team;
        /// <summary>Small, faint line at the bottom: how to join (empty seat) or leave (taken seat).</summary>
        public TMP_Text hint;
        public RectTransform icons;
        public readonly ControllerIcon[] hands = new ControllerIcon[2];
        public bool iconsShown;
    }

    private sealed class ControllerIcon
    {
        public RectTransform root;
        public Image back, fill;
        public float shownFill, pop, target;
        public bool wasReady, connected, shaken;
        public Color tint;
    }

    /// <summary>Reconnect mode finished: everyone is connected and ready again.</summary>
    public event System.Action ReconnectClosed;

    private MinigamePlayers players;
    private MinigameCameraRig cameras;
    private Canvas canvas;
    private RectTransform area;
    private TMP_FontAsset font;
    private bool requireCalibration = true;
    private string menuTitle;
    private RectTransform panel;
    private CanvasGroup group;
    private TMP_Text titleLabel, footerLabel;
    private GridLayoutGroup grid;
    private RectTransform sectionsRow;
    private readonly List<SectionCard> sectionCards = new List<SectionCard>();
    private readonly List<Section> sectionBuffer = new List<Section>();
    private IReadOnlyList<Section> menuSections;

    /// <summary>A card under the seats: a title, a value and a hint (how to change it).</summary>
    public readonly struct Section
    {
        public readonly string title, value, hint;
        /// <summary>Shown in the problem color (e.g. no controller found).</summary>
        public readonly bool warning;
        /// <summary>Card color (e.g. the difficulty's); its texts turn black or white to read on it. Alpha 0 = the usual card.</summary>
        public readonly Color tint;
        public Section(string title, string value, string hint, bool warning = false, Color tint = default)
        {
            this.tint = tint;
            this.warning = warning;
            this.title = title;
            this.value = value;
            this.hint = hint;
        }
    }

    private sealed class SectionCard
    {
        public RectTransform root;
        public Image background;
        public TMP_Text title, value, hint;
        public string lastValue;
        public float punch;
    }

    /// <summary>
    /// The menu's options as cards (Sectioned Footer), after the lobby's own hints. Null or empty = none. The list is
    /// read at each refresh, so the menu can keep updating the same one.
    /// </summary>
    public void SetSections(IReadOnlyList<Section> sections) => menuSections = sections;
    private readonly List<MotionDevice> deviceBuffer = new List<MotionDevice>();

    /// <summary>The controller pictures for the seat cards (null keeps the current ones).</summary>
    public void SetControllerIcons(Sprite left, Sprite right)
    {
        if (left != null) leftControllerIcon = left;
        if (right != null) rightControllerIcon = right;
    }
    private RectTransform gridRect;
    private readonly List<Card> cards = new List<Card>();
    private Vector2 lastGridSize;
    private bool visible, reconnecting;
    private float readySince = -1f;
    private float alpha;
    private float nextRefresh;

    public bool IsVisible => visible;
    /// <summary>Open because a controller dropped out mid-match.</summary>
    public bool IsReconnecting => reconnecting;

    /// <summary>Sets up the lobby. <paramref name="lobbyArea"/> may be null (centered overlay).</summary>
    public void Initialize(MinigamePlayers owner, Canvas targetCanvas, RectTransform lobbyArea, TMP_FontAsset textFont,
        bool calibrationRequired, string gameTitle)
    {
        players = owner;
        canvas = targetCanvas != null ? targetCanvas.rootCanvas : null;
        area = lobbyArea;
        font = textFont;
        requireCalibration = calibrationRequired;
        menuTitle = gameTitle;
    }

    /// <summary>Shows the lobby for joining (menu) or for reconnecting (mid-match).</summary>
    public void Show(bool reconnect)
    {
        if (!reconnect && reconnecting) return; // finish reconnecting first
        reconnecting = reconnect;
        readySince = -1f;
        visible = true;
    }

    public void Hide()
    {
        visible = false;
        reconnecting = false;
    }

    private void Update()
    {
        if (players == null) return;
        if (panel == null && !BuildUi()) return;

        if (reconnecting) UpdateReconnect();

        alpha = Mathf.MoveTowards(alpha, visible ? 1f : 0f, Time.unscaledDeltaTime * 6f);
        group.alpha = alpha;
        bool shown = alpha > 0.001f;
        if (panel.gameObject.activeSelf != shown) panel.gameObject.SetActive(shown);
        if (!shown) return;

        LayoutCards();
        AnimateSections();
        AnimateIcons();
        if (Time.unscaledTime < nextRefresh) return;
        nextRefresh = Time.unscaledTime + 0.1f;
        Refresh();
    }

    private void UpdateReconnect()
    {
        if (!players.EveryoneReady(requireCalibration))
        {
            readySince = -1f;
            return;
        }
        if (readySince < 0f) readySince = Time.unscaledTime;
        else if (Time.unscaledTime - readySince >= closeDelay)
        {
            reconnecting = false;
            visible = false;
            ReconnectClosed?.Invoke();
        }
    }

    // ---- Content ---------------------------------------------------------------------------------

    private void Refresh()
    {
        IReadOnlyList<Player> joined = PlayerRoster.Players;
        bool multiplayer = PlayerRoster.IsMultiplayer;
        SetText(titleLabel, reconnecting ? reconnectTitle
            : string.IsNullOrEmpty(menuTitle) ? title : $"{menuTitle}");

        int seats = multiplayer ? players.MaxPlayers : 1;
        EnsureCards(seats);
        // The cards sit in the same order as the split-screen views (player 1 on the right if mirrored).
        if (cameras == null) cameras = players.GetComponent<MinigameCameraRig>();
        GridLayoutGroup.Corner corner = cameras != null && cameras.PlayerOneOnRight
            ? GridLayoutGroup.Corner.UpperRight : GridLayoutGroup.Corner.UpperLeft;
        if (grid != null && grid.startCorner != corner) grid.startCorner = corner;
        // Views are split for the players expected in the match (at least the minimum).
        int expected = Mathf.Clamp(Mathf.Max(joined.Count, players.MinPlayers), 1, players.MaxPlayers);
        for (int i = 0; i < cards.Count; i++)
            RefreshCard(cards[i], i, i < joined.Count ? joined[i] : null,
                multiplayer && cameras != null ? cameras.ScreenAreaName(i, expected) : null);

        if (sectionsRow != null) RefreshSections(joined, multiplayer);
        SetText(footerLabel, BuildFooter(joined, multiplayer));
    }

    // ---- Section cards ------------------------------------------------------------------------------

    private void RefreshSections(IReadOnlyList<Player> joined, bool multiplayer)
    {
        sectionBuffer.Clear();
        if (!reconnecting)
        {
            bool pair = PlayerRoster.Setup == ControllerSetup.Pair;
            if (multiplayer)
            {
                // Joining and leaving are told on the seat cards themselves (small line at the bottom).
                if (players.TeamCount > 1)
                {
                    string button = PlayerRoster.ButtonName(PlayerRoster.TeamButton);
                    string value;
                    try { value = string.Format(teamValue, button); }
                    catch (System.FormatException) { value = teamValue; }
                    sectionBuffer.Add(new Section(teamTitle, value, teamSectionHint));
                }
                if (pair && AnyZapBox(joined)) sectionBuffer.Add(new Section(zapBoxTitle, zapBoxValue, null));
            }
            deviceBuffer.Clear();
            ControllerHub.GetConnectedDevices(deviceBuffer);
            if (deviceBuffer.Count == 0) sectionBuffer.Insert(0, new Section(noControllerTitle, noControllerValue, noControllerHint, true));
            if (menuSections != null) sectionBuffer.AddRange(menuSections);
        }

        while (sectionCards.Count < sectionBuffer.Count) sectionCards.Add(NewSectionCard());
        for (int i = 0; i < sectionCards.Count; i++)
        {
            SectionCard card = sectionCards[i];
            bool used = i < sectionBuffer.Count;
            if (card.root.gameObject.activeSelf != used) card.root.gameObject.SetActive(used);
            if (!used) continue;
            Section section = sectionBuffer[i];
            SetText(card.title, section.title?.ToUpperInvariant());
            SetText(card.value, section.value);
            SetText(card.hint, section.hint);
            bool tinted = section.tint.a > 0f;
            Color ink = tinted ? ReadableOn(section.tint) : textColor;
            card.value.color = section.warning ? problemColor : ink;
            card.title.color = card.hint.color = tinted ? new Color(ink.r, ink.g, ink.b, 0.75f) : Faded(textColor);
            card.background.color = section.warning ? new Color(problemColor.r, problemColor.g, problemColor.b, 0.18f)
                : tinted ? new Color(section.tint.r, section.tint.g, section.tint.b, 0.95f) : cardColor;
            if (card.lastValue != null && card.lastValue != section.value) card.punch = 1f;
            card.lastValue = section.value;
        }
    }

    private void AnimateSections()
    {
        foreach (SectionCard card in sectionCards)
        {
            if (card.punch <= 0f) continue;
            card.punch = Mathf.Max(0f, card.punch - Time.unscaledDeltaTime * 3.5f);
            card.root.localScale = Vector3.one * (1f + Mathf.Sin(card.punch * Mathf.PI) * 0.12f);
        }
    }

    private SectionCard NewSectionCard()
    {
        var card = new SectionCard { root = NewRect($"Section {sectionCards.Count + 1}", sectionsRow) };
        Image background = card.background = card.root.gameObject.AddComponent<Image>();
        background.color = cardColor;
        background.raycastTarget = false;
        RoundedSprites.Apply(background, 18f);
        LayoutElement size = card.root.gameObject.AddComponent<LayoutElement>();
        size.preferredWidth = 290f;
        size.minWidth = 180f;
        card.title = NewText("Title", card.root, 22f, FontStyles.Bold);
        card.title.color = Faded(textColor);
        card.title.characterSpacing = 6f;
        Stretch(card.title.rectTransform, new Vector2(0f, 0.68f), new Vector2(1f, 1f), new Vector2(10f, 0f), new Vector2(-10f, -8f));
        card.value = NewText("Value", card.root, 36f, FontStyles.Bold);
        Stretch(card.value.rectTransform, new Vector2(0f, 0.28f), new Vector2(1f, 0.7f), new Vector2(10f, 0f), new Vector2(-10f, 0f));
        card.hint = NewText("Hint", card.root, 22f, FontStyles.Normal);
        card.hint.color = Faded(textColor);
        Stretch(card.hint.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 0.3f), new Vector2(10f, 6f), new Vector2(-10f, 0f));
        return card;
    }

    // ---- Controller icons ---------------------------------------------------------------------------

    /// <summary>
    /// Icons in the middle of the card: the name and team move up a little and the status goes under the icons.
    /// Without icons (empty seat) the card keeps its plain layout.
    /// </summary>
    private void ShowIcons(Card card, bool show)
    {
        if (card.iconsShown == show && (card.icons != null || !show)) return;
        card.iconsShown = show;
        if (show && card.icons == null) BuildIcons(card);
        if (card.icons != null) card.icons.gameObject.SetActive(show);
        if (show)
        {
            Stretch(card.name.rectTransform, new Vector2(0f, 0.8f), new Vector2(1f, 1f), new Vector2(12f, 0f), new Vector2(-12f, -14f));
            Stretch(card.team.rectTransform, new Vector2(0f, 0.69f), new Vector2(1f, 0.8f), new Vector2(12f, 0f), new Vector2(-12f, 0f));
            Stretch(card.icons, new Vector2(0.25f, 0.31f), new Vector2(0.75f, 0.69f), Vector2.zero, new Vector2(0f, -6f));
            Stretch(card.status.rectTransform, new Vector2(0f, 0.1f), new Vector2(1f, 0.31f), new Vector2(12f, 0f), new Vector2(-12f, 0f));
        }
        else
        {
            Stretch(card.name.rectTransform, new Vector2(0f, 0.7f), new Vector2(1f, 1f), new Vector2(12f, 0f), new Vector2(-12f, -14f));
            Stretch(card.team.rectTransform, new Vector2(0f, 0.54f), new Vector2(1f, 0.7f), new Vector2(12f, 0f), new Vector2(-12f, 0f));
            Stretch(card.status.rectTransform, new Vector2(0f, 0.1f), new Vector2(1f, 0.54f), new Vector2(12f, 0f), new Vector2(-12f, 0f));
        }
    }

    private void BuildIcons(Card card)
    {
        card.icons = NewRect("Controllers", card.root);
        Stretch(card.icons, new Vector2(0.03f, 0.05f), new Vector2(0.34f, 0.54f), Vector2.zero, Vector2.zero);
        for (int hand = 0; hand < 2; hand++)
        {
            bool left = hand == 0;
            var icon = new ControllerIcon { root = NewRect(left ? "Left" : "Right", card.icons) };
            // Two halves side by side; with one controller it takes the middle (see RefreshIcons).
            icon.back = NewIconImage("Outline", icon.root, left);
            icon.fill = NewIconImage("Fill", icon.root, left);
            icon.fill.type = Image.Type.Filled;
            icon.fill.fillMethod = Image.FillMethod.Vertical;
            icon.fill.fillOrigin = (int)Image.OriginVertical.Bottom;
            card.hands[hand] = icon;
        }
    }

    private Image NewIconImage(string objectName, RectTransform parent, bool left)
    {
        RectTransform rect = NewRect(objectName, parent);
        Stretch(rect, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        Image image = rect.gameObject.AddComponent<Image>();
        image.raycastTarget = false;
        Sprite sprite = left ? leftControllerIcon : rightControllerIcon;
        if (sprite != null)
        {
            image.sprite = sprite;
            image.preserveAspect = true;
        }
        else
        {
            // No picture: a tall rounded bar, about a Joy-Con's shape.
            image.sprite = RoundedSprites.Circle();
            rect.anchorMin = new Vector2(0.32f, 0f);
            rect.anchorMax = new Vector2(0.68f, 1f);
        }
        return image;
    }

    private void RefreshIcons(Card card, Player player, Color seatColor)
    {
        PlayerRig rig = players.RigOf(player.Index);
        ShowIcons(card, rig != null);
        if (rig == null) return;
        bool[] used = { false, false };
        for (int hand = 0; hand < 2; hand++)
        {
            ControllerIcon icon = card.hands[hand];
            used[hand] = rig.HandState(hand == 0, requireCalibration, out bool connected, out float progress, out bool shaken);
            icon.root.gameObject.SetActive(used[hand]);
            icon.connected = connected;
            icon.target = progress;
            icon.shaken = shaken;
            icon.tint = seatColor;
        }
        // Side by side with two controllers, centered with one.
        bool both = used[0] && used[1];
        for (int hand = 0; hand < 2; hand++)
        {
            RectTransform root = card.hands[hand].root;
            root.anchorMin = new Vector2(both ? hand * 0.5f : 0f, 0f);
            root.anchorMax = new Vector2(both ? hand * 0.5f + 0.5f : 1f, 1f);
            root.offsetMin = root.offsetMax = Vector2.zero;
        }
    }

    /// <summary>Every frame: fills follow the calibration, shaken controllers wobble, finished ones pop.</summary>
    private void AnimateIcons()
    {
        float time = Time.unscaledTime;
        foreach (Card card in cards)
        {
            if (card.icons == null || !card.iconsShown) continue;
            foreach (ControllerIcon icon in card.hands)
            {
                if (!icon.root.gameObject.activeSelf) continue;
                bool ready = icon.connected && icon.target >= 0.999f;
                if (ready && !icon.wasReady) icon.pop = 1f;
                icon.wasReady = ready;
                // Falls straight back when shaken (calibration restarts), fills smoothly otherwise.
                icon.shownFill = icon.target < icon.shownFill
                    ? icon.target
                    : Mathf.MoveTowards(icon.shownFill, icon.target, Time.unscaledDeltaTime * 2.5f);
                icon.fill.fillAmount = icon.shownFill;

                Color fillColor = !icon.connected ? problemColor : ready ? readyColor : icon.tint;
                icon.fill.color = fillColor;
                icon.back.color = icon.connected
                    ? new Color(1f, 1f, 1f, icon.shaken ? 0.35f : 0.18f)
                    : new Color(problemColor.r, problemColor.g, problemColor.b, 0.25f + 0.2f * Mathf.Sin(time * 6f));

                // Shake: quick wobble and jitter; pop: a short bounce when calibration finishes.
                float wobble = icon.shaken ? Mathf.Sin(time * 50f) * 7f : 0f;
                float jitter = icon.shaken ? Mathf.Sin(time * 67f) * 2.5f : 0f;
                icon.pop = Mathf.Max(0f, icon.pop - Time.unscaledDeltaTime * 3f);
                icon.root.localRotation = Quaternion.Euler(0f, 0f, wobble);
                icon.root.anchoredPosition = new Vector2(jitter, 0f);
                icon.root.localScale = Vector3.one * (1f + Mathf.Sin(icon.pop * Mathf.PI) * 0.18f);
            }
        }
    }

    private void RefreshCard(Card card, int seat, Player player, string screenArea)
    {
        // Where this player will look during the match, as a last line under the status.
        string areaLine = "";
        if (!string.IsNullOrEmpty(screenArea))
        {
            string area;
            try { area = string.Format(screenAreaText, screenArea); }
            catch (System.FormatException) { area = screenAreaText; }
            areaLine = $"\n<size=70%><color=#{ColorUtility.ToHtmlStringRGB(PlayerRoster.ColorOf(seat))}>{area}</color></size>";
        }

        Color seatColor = PlayerRoster.ColorOf(seat);
        card.strip.color = player != null ? seatColor : new Color(seatColor.r, seatColor.g, seatColor.b, 0.25f);
        SetText(card.name, PlayerRoster.NameOf(seat));
        card.name.color = player != null ? seatColor : Faded(textColor);

        bool teams = players.TeamCount > 1 && player != null;
        card.team.gameObject.SetActive(teams);
        if (teams)
        {
            SetText(card.team, players.TeamName(player.Team));
            card.team.color = players.TeamColor(player.Team);
        }

        if (player == null || (!PlayerRoster.IsMultiplayer && player.Primary == null))
        {
            ShowIcons(card, false);
            SetText(card.status, (PlayerRoster.IsMultiplayer ? emptySeatText : singleChoiceText) + areaLine);
            SetText(card.hint, PlayerRoster.IsMultiplayer && PlayerRoster.Setup == ControllerSetup.Pair ? joinPairValue : null);
            card.status.color = Faded(textColor);
            card.background.color = new Color(cardColor.r, cardColor.g, cardColor.b, cardColor.a * 0.5f);
            return;
        }

        RefreshIcons(card, player, seatColor);
        SetText(card.hint, PlayerRoster.IsMultiplayer && !reconnecting ? leaveHint : null);
        card.background.color = cardColor;
        Color color;
        string status = PlayerStatus(player, out color);
        string devices = DeviceLine(player);
        SetText(card.status, (string.IsNullOrEmpty(devices) ? status : $"{status}\n<size=70%><alpha=#A0>{devices}</size><alpha=#FF>") + areaLine);
        card.status.color = color;
    }

    private string PlayerStatus(Player player, out Color color)
    {
        if (PlayerRoster.Setup == ControllerSetup.Pair && !player.HasAllControllers)
        {
            color = textColor;
            return string.Format(missingHandText, player.Left == null ? leftHandName : rightHandName);
        }
        if (!player.IsConnected)
        {
            color = problemColor;
            return disconnectedText;
        }
        PlayerRig rig = players.RigOf(player.Index);
        if (rig == null || rig.IsReady(requireCalibration))
        {
            color = readyColor;
            return readyText;
        }
        color = textColor;
        float progress = rig.CalibrationProgress;
        return progress > 0.01f ? string.Format(calibratingText, Mathf.RoundToInt(progress * 100f)) : holdStillText;
    }

    private static string DeviceLine(Player player)
    {
        string left = Describe(player.Left), right = Describe(player.Right);
        if (left == null) return right;
        if (right == null) return left;
        return left == right ? $"2 × {left}" : $"{left} + {right}";
    }

    private static string Describe(MotionDevice device) => device == null ? null : ControllerHub.FamilyName(device.Family);

    /// <summary>An extra footer line (e.g. a menu option that works while the lobby is up).</summary>
    public string ExtraHint { get; set; }

    private string BuildFooter(IReadOnlyList<Player> joined, bool multiplayer)
    {
        if (reconnecting) return reconnectHint;

        var lines = new System.Text.StringBuilder();
        bool pair = PlayerRoster.Setup == ControllerSetup.Pair;
        if (sectionsRow != null) { }
        else if (multiplayer)
        {
            if (joined.Count < players.MaxPlayers) lines.Append(pair ? joinPairHint : joinHint).Append('\n');
            lines.Append("<size=75%><alpha=#B0>").Append(leaveHint);
            if (players.TeamCount > 1)
            {
                string hint;
                try { hint = string.Format(teamHint, PlayerRoster.ButtonName(PlayerRoster.TeamButton)); }
                catch (System.FormatException) { hint = teamHint; }
                lines.Append("  ·  ").Append(hint);
            }
            if (pair && AnyZapBox(joined)) lines.Append("  ·  ").Append(zapBoxHint);
            lines.Append("</size><alpha=#FF>\n");
        }
        else lines.Append("<size=75%><alpha=#B0>").Append(singleChoiceText).Append("</size><alpha=#FF>\n");
        if (!string.IsNullOrEmpty(ExtraHint) && sectionsRow == null) lines.Append("<size=75%>").Append(ExtraHint).Append("</size>\n");

        if (joined.Count < players.MinPlayers)
            lines.Append(string.Format(needPlayersText, players.MinPlayers));
        else if (!players.EveryoneReady(requireCalibration))
            lines.Append(waitingReadyText);
        else
        {
            Player first = joined[0];
            string prompt;
            try { prompt = string.Format(startPrompt, first.Name, ConfirmButtonName(first)); }
            catch (System.FormatException) { prompt = startPrompt; }
            lines.Append($"<color=#{ColorUtility.ToHtmlStringRGB(readyColor)}><b>{prompt}</b></color>");
        }
        return lines.ToString();
    }

    /// <summary>The name of the confirm button (<see cref="Player.ConfirmPressed"/>) on this player's controller.</summary>
    public static string ConfirmButtonName(Player player)
    {
        MotionDevice device = player?.Primary;
        if (device is SimulatedDevice simulated) return simulated.ButtonName(MotionButton.Right);
        if (device != null && device.Family == ControllerFamily.JoyCon && device.IsLeftHand) return "flecha derecha";
        return "A";
    }

    private static bool AnyZapBox(IReadOnlyList<Player> joined)
    {
        foreach (Player player in joined)
            if ((player.Left != null && !player.Left.HandIsFixed) || (player.Right != null && !player.Right.HandIsFixed))
                return true;
        return false;
    }

    // ---- UI construction -------------------------------------------------------------------------

    private bool BuildUi()
    {
        if (canvas == null && area == null)
        {
            canvas = CreateCanvas();
            if (canvas == null) return false;
        }

        panel = NewRect("Player Lobby", area != null ? area : canvas.transform);
        if (area != null)
        {
            panel.anchorMin = Vector2.zero;
            panel.anchorMax = Vector2.one;
            panel.offsetMin = panel.offsetMax = Vector2.zero;
        }
        else
        {
            panel.anchorMin = new Vector2(0.07f, 0.1f);
            panel.anchorMax = new Vector2(0.93f, 0.9f);
            panel.offsetMin = panel.offsetMax = Vector2.zero;
            panel.SetAsLastSibling();
        }
        Image background = panel.gameObject.AddComponent<Image>();
        background.color = area != null ? Color.clear : panelColor;
        background.raycastTarget = false;
        group = panel.gameObject.AddComponent<CanvasGroup>();
        group.interactable = false;
        group.blocksRaycasts = false;
        group.alpha = 0f;

        titleLabel = NewText("Title", panel, 56f, FontStyles.Bold);
        Stretch(titleLabel.rectTransform, new Vector2(0f, 0.84f), new Vector2(1f, 1f), new Vector2(30f, 0f), new Vector2(-30f, -16f));

        gridRect = NewRect("Seats", panel);
        Stretch(gridRect, new Vector2(0f, 0.3f), new Vector2(1f, 0.84f), new Vector2(40f, 0f), new Vector2(-40f, 0f));
        grid = gridRect.gameObject.AddComponent<GridLayoutGroup>();
        grid.childAlignment = TextAnchor.MiddleCenter;
        grid.spacing = new Vector2(24f, 24f);
        grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;

        footerLabel = NewText("Footer", panel, 40f, FontStyles.Normal);
        Stretch(footerLabel.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 0.3f), new Vector2(30f, 16f), new Vector2(-30f, -8f));
        if (sectionedFooter)
        {
            // Cards in the upper part of the footer area, one prompt line under them.
            Stretch(footerLabel.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 0.1f), new Vector2(30f, 8f), new Vector2(-30f, 0f));
            sectionsRow = NewRect("Sections", panel);
            Stretch(sectionsRow, new Vector2(0f, 0.1f), new Vector2(1f, 0.29f), new Vector2(30f, 4f), new Vector2(-30f, -4f));
            HorizontalLayoutGroup row = sectionsRow.gameObject.AddComponent<HorizontalLayoutGroup>();
            row.childAlignment = TextAnchor.MiddleCenter;
            row.spacing = 20f;
            row.childControlWidth = row.childControlHeight = true;
            row.childForceExpandWidth = false;
            row.childForceExpandHeight = true;
        }

        panel.gameObject.SetActive(false);
        return true;
    }

    private void EnsureCards(int seats)
    {
        while (cards.Count > seats)
        {
            Destroy(cards[cards.Count - 1].root.gameObject);
            cards.RemoveAt(cards.Count - 1);
            lastGridSize = Vector2.zero;
        }
        while (cards.Count < seats)
        {
            var card = new Card { root = NewRect($"Seat {cards.Count + 1}", gridRect) };
            card.background = card.root.gameObject.AddComponent<Image>();
            card.background.raycastTarget = false;

            RectTransform strip = NewRect("Color", card.root);
            Stretch(strip, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, -10f), Vector2.zero);
            card.strip = strip.gameObject.AddComponent<Image>();
            card.strip.raycastTarget = false;

            card.name = NewText("Name", card.root, 40f, FontStyles.Bold);
            Stretch(card.name.rectTransform, new Vector2(0f, 0.7f), new Vector2(1f, 1f), new Vector2(12f, 0f), new Vector2(-12f, -14f));
            card.team = NewText("Team", card.root, 30f, FontStyles.Bold);
            Stretch(card.team.rectTransform, new Vector2(0f, 0.54f), new Vector2(1f, 0.7f), new Vector2(12f, 0f), new Vector2(-12f, 0f));
            card.status = NewText("Status", card.root, 34f, FontStyles.Normal);
            Stretch(card.status.rectTransform, new Vector2(0f, 0.1f), new Vector2(1f, 0.54f), new Vector2(12f, 0f), new Vector2(-12f, 0f));
            card.hint = NewText("Hint", card.root, 22f, FontStyles.Normal);
            card.hint.color = new Color(textColor.r, textColor.g, textColor.b, seatHintOpacity);
            Stretch(card.hint.rectTransform, Vector2.zero, new Vector2(1f, 0.1f), new Vector2(12f, 8f), new Vector2(-12f, 0f));
            cards.Add(card);
            lastGridSize = Vector2.zero;
        }
    }

    private void LayoutCards()
    {
        Vector2 size = gridRect.rect.size;
        if (size == lastGridSize || cards.Count == 0) return;
        lastGridSize = size;
        int columns = Mathf.Min(cards.Count, 4);
        int rows = Mathf.CeilToInt(cards.Count / (float)columns);
        grid.constraintCount = columns;
        float width = (size.x - grid.spacing.x * (columns - 1)) / columns;
        float height = (size.y - grid.spacing.y * (rows - 1)) / rows;
        grid.cellSize = new Vector2(Mathf.Max(60f, Mathf.Min(width, 420f)), Mathf.Max(60f, height));
    }

    private Canvas CreateCanvas()
    {
        var root = new GameObject("Lobby Canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
        root.transform.SetParent(transform, false);
        Canvas created = root.GetComponent<Canvas>();
        created.renderMode = RenderMode.ScreenSpaceOverlay;
        created.sortingOrder = 50;
        CanvasScaler scaler = root.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;
        return created;
    }

    private static RectTransform NewRect(string objectName, Transform parent)
    {
        var rect = (RectTransform)new GameObject(objectName, typeof(RectTransform)).transform;
        rect.SetParent(parent, false);
        return rect;
    }

    private TMP_Text NewText(string objectName, Transform parent, float maxSize, FontStyles style)
    {
        RectTransform rect = NewRect(objectName, parent);
        TextMeshProUGUI text = rect.gameObject.AddComponent<TextMeshProUGUI>();
        if (font != null) text.font = font;
        text.alignment = TextAlignmentOptions.Center;
        text.enableAutoSizing = true;
        text.fontSizeMin = Mathf.Min(18f, maxSize);
        text.fontSizeMax = maxSize;
        text.fontStyle = style;
        text.color = textColor;
        text.raycastTarget = false;
        text.text = string.Empty;
        return text;
    }

    private static void Stretch(RectTransform rect, Vector2 anchorMin, Vector2 anchorMax, Vector2 offsetMin, Vector2 offsetMax)
    {
        rect.anchorMin = anchorMin;
        rect.anchorMax = anchorMax;
        rect.offsetMin = offsetMin;
        rect.offsetMax = offsetMax;
    }

    /// <summary>Near-black on light colors, white on dark ones (by perceived brightness).</summary>
    public static Color ReadableOn(Color background)
    {
        float luminance = 0.299f * background.r + 0.587f * background.g + 0.114f * background.b;
        return luminance > 0.6f ? new Color(0.07f, 0.08f, 0.1f, 1f) : Color.white;
    }

    private static Color Faded(Color color) => new Color(color.r, color.g, color.b, color.a * 0.55f);

    private static void SetText(TMP_Text label, string value)
    {
        if (label != null && label.text != value) label.text = value;
    }

    private void OnDestroy()
    {
        if (panel != null) Destroy(panel.gameObject);
    }
}
