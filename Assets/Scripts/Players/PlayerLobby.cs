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
            : string.IsNullOrEmpty(menuTitle) ? title : $"{menuTitle}  ·  {title}");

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

        SetText(footerLabel, BuildFooter(joined, multiplayer));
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
            SetText(card.status, (PlayerRoster.IsMultiplayer ? emptySeatText : singleChoiceText) + areaLine);
            card.status.color = Faded(textColor);
            card.background.color = new Color(cardColor.r, cardColor.g, cardColor.b, cardColor.a * 0.5f);
            return;
        }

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
        if (multiplayer)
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
        if (!string.IsNullOrEmpty(ExtraHint)) lines.Append("<size=75%>").Append(ExtraHint).Append("</size>\n");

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
            Stretch(card.status.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 0.54f), new Vector2(12f, 10f), new Vector2(-12f, 0f));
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
