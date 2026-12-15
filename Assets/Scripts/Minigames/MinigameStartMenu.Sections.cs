using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// The waiting menu as separate cards: how to play, the player count and each option (difficulty, racket...),
// each with its own title, its current value and the button that changes it. Replaces the instructions text and
// the option lines under the start prompt, which then only says how to start.
public partial class MinigameStartMenu
{
    /// <summary>One card of the waiting menu.</summary>
    protected readonly struct MenuSection
    {
        public readonly string title, value, hint;
        /// <summary>A wide card with lines of text in place of one big value (how to play).</summary>
        public readonly bool wide;

        /// <summary>Card color (e.g. the difficulty's); its texts turn black or white to read on it. Alpha 0 = the usual card.</summary>
        public readonly Color tint;

        public MenuSection(string title, string value, string hint, bool wide = false, Color tint = default)
        {
            this.tint = tint;
            this.title = title;
            this.value = value;
            this.hint = hint;
            this.wide = wide;
        }
    }

    [Header("Menu sections")]
    [Tooltip("Shows the waiting menu as separate cards (how to play, players, each option) instead of lines of text " +
             "under the title. The start prompt then only says how to start.")]
    [SerializeField] private bool sectionedMenu = true;
    [Tooltip("The how-to-play card: one short step per line ({0} = points to win, {1} = match seconds). Empty = the " +
             "minigame's default, or How To Play Text without its title line.")]
    [SerializeField, TextArea(2, 6)] private string howToPlayCardText = "";
    [SerializeField] private string howToPlayTitle = "Cómo jugar";
    [SerializeField] private string playersSectionTitle = "Jugadores";
    [Tooltip("Under a card's value: how to change it. {0} = the button.")]
    [SerializeField] private string changeHintFormat = "{0} cambiar";
    [SerializeField] private Color sectionCardColor = new Color(0.04f, 0.06f, 0.12f, 0.82f);
    [SerializeField] private Color sectionTitleColor = new Color(1f, 1f, 1f, 0.6f);
    [Tooltip("Size of an option card (pixels at the canvas' reference resolution); the how-to-play card is wider.")]
    [SerializeField] private Vector2 sectionCardSize = new Vector2(320f, 220f);
    [Tooltip("Where the row of cards sits, from the middle of the waiting panel (pixels).")]
    [SerializeField] private Vector2 sectionsOffset = new Vector2(0f, -10f);

    private RectTransform sectionsRoot;
    private readonly List<SectionCard> sectionCards = new List<SectionCard>();
    private readonly List<MenuSection> sectionBuffer = new List<MenuSection>();

    private sealed class SectionCard
    {
        public Image plate;
        public RectTransform root;
        public TMP_Text title, value, hint;
        public bool wide;
        public string lastValue;
        public float punch;
    }

    /// <summary>The cards to show, in order. Base: how to play and (with Offer Player Count) the player count.</summary>
    protected virtual void CollectMenuSections(List<MenuSection> sections)
    {
        string howTo = HowToPlayCard();
        if (!string.IsNullOrEmpty(howTo)) sections.Add(new MenuSection(howToPlayTitle, howTo, null, wide: true));
        string players = PlayerCountChoice;
        if (players != null)
            sections.Add(new MenuSection(playersSectionTitle, players, ChangeHint(playerCountButton, bothControllers: true)));
    }

    /// <summary>How to play, one step per line, for minigames without How To Play Card Text set.</summary>
    protected virtual string DefaultHowToPlayCard => null;

    /// <summary>"X cambiar": the button that changes an option, short.</summary>
    protected string ChangeHint(JoyConCylinderMover.FaceButton button, bool bothControllers)
    {
        string right = DescribeFaceButton(false, button);
        // A Joy-Con letter (A, B, X, Y): the left Joy-Con's arrow does the same.
        return FormatChangeHint(bothControllers && right.Length <= 2 ? $"<b>{right}</b> o {ArrowName(button)}" : $"<b>{right}</b>");
    }

    /// <summary>Change Hint Format with the given button text.</summary>
    protected string FormatChangeHint(string buttons)
    {
        try { return string.Format(changeHintFormat, buttons); }
        catch (System.FormatException) { return buttons; }
    }

    private static string ArrowName(JoyConCylinderMover.FaceButton button) => button switch
    {
        JoyConCylinderMover.FaceButton.Up => "flecha arriba",
        JoyConCylinderMover.FaceButton.Down => "flecha abajo",
        JoyConCylinderMover.FaceButton.Left => "flecha izquierda",
        _ => "flecha derecha",
    };

    private string HowToPlayCard()
    {
        string text = !string.IsNullOrWhiteSpace(howToPlayCardText) ? howToPlayCardText : DefaultHowToPlayCard;
        if (string.IsNullOrWhiteSpace(text))
        {
            // How To Play Text without its title line ("<size=120%><b>CÓMO JUGAR</b></size>").
            text = howToPlayText ?? "";
            int firstBreak = text.IndexOf('\n');
            if (firstBreak >= 0 && text.Substring(0, firstBreak).Contains("<size")) text = text.Substring(firstBreak + 1);
        }
        try { return string.Format(text, minigame.PointsToWin, Mathf.RoundToInt(matchDuration)); }
        catch (System.FormatException) { return text; }
    }

    /// <summary>Builds or updates the cards; hides them (and brings back the instructions text) when off.</summary>
    private void RefreshSections(bool visible)
    {
        if (!sectionedMenu)
        {
            if (sectionsRoot != null) sectionsRoot.gameObject.SetActive(false);
            return;
        }
        if (instructionsLabel != null && instructionsLabel.gameObject.activeSelf) instructionsLabel.gameObject.SetActive(false);
        if (!visible)
        {
            if (sectionsRoot != null && sectionsRoot.gameObject.activeSelf) sectionsRoot.gameObject.SetActive(false);
            return;
        }
        if (sectionsRoot == null && !BuildSectionsRoot()) return;
        if (!sectionsRoot.gameObject.activeSelf) sectionsRoot.gameObject.SetActive(true);

        sectionBuffer.Clear();
        CollectMenuSections(sectionBuffer);
        while (sectionCards.Count < sectionBuffer.Count) sectionCards.Add(NewSectionCard(sectionCards.Count));
        for (int i = 0; i < sectionCards.Count; i++)
        {
            SectionCard card = sectionCards[i];
            bool used = i < sectionBuffer.Count;
            if (card.root.gameObject.activeSelf != used) card.root.gameObject.SetActive(used);
            if (!used) continue;
            MenuSection section = sectionBuffer[i];
            if (card.wide != section.wide) ShapeSectionCard(card, section.wide);
            SetTextIfChanged(card.title, section.title?.ToUpperInvariant());
            SetTextIfChanged(card.value, section.value);
            SetTextIfChanged(card.hint, section.hint);
            card.hint.gameObject.SetActive(!string.IsNullOrEmpty(section.hint));
            // A colored card (e.g. the difficulty) with black or white text, whichever reads on it.
            bool tinted = section.tint.a > 0f;
            Color ink = tinted ? PlayerLobby.ReadableOn(section.tint) : Color.white;
            card.plate.color = tinted ? new Color(section.tint.r, section.tint.g, section.tint.b, 0.95f) : sectionCardColor;
            card.value.color = ink;
            card.title.color = tinted ? new Color(ink.r, ink.g, ink.b, 0.75f) : sectionTitleColor;
            card.hint.color = new Color(ink.r, ink.g, ink.b, tinted ? 0.8f : 0.75f);
            // A changed option pops, so the player sees what their button did.
            if (card.lastValue != null && card.lastValue != section.value) card.punch = 1f;
            card.lastValue = section.value;
        }
    }

    private readonly List<PlayerLobby.Section> lobbySections = new List<PlayerLobby.Section>();

    /// <summary>The option cards (not how to play) for the lobby, which shows them under its seats.</summary>
    private List<PlayerLobby.Section> LobbySections()
    {
        sectionBuffer.Clear();
        CollectMenuSections(sectionBuffer);
        lobbySections.Clear();
        foreach (MenuSection section in sectionBuffer)
            if (!section.wide) lobbySections.Add(new PlayerLobby.Section(section.title, section.value, section.hint, false, section.tint));
        return lobbySections;
    }

    /// <summary>Animates the cards (called every frame while the waiting menu is up).</summary>
    private void AnimateSections()
    {
        if (sectionsRoot == null || !sectionsRoot.gameObject.activeInHierarchy) return;
        foreach (SectionCard card in sectionCards)
        {
            if (card.punch <= 0f) continue;
            card.punch = Mathf.Max(0f, card.punch - Time.unscaledDeltaTime * 3.5f);
            float bounce = Mathf.Sin(card.punch * Mathf.PI) * 0.12f;
            card.root.localScale = Vector3.one * (1f + bounce);
        }
    }

    private bool BuildSectionsRoot()
    {
        Transform parent = waitingPanel != null ? waitingPanel.transform
            : titleLabel != null ? titleLabel.transform.parent
            : uiCanvas != null ? uiCanvas.transform : null;
        if (parent == null) return false;
        sectionsRoot = (RectTransform)new GameObject("Menu Sections", typeof(RectTransform)).transform;
        sectionsRoot.SetParent(parent, false);
        sectionsRoot.anchorMin = sectionsRoot.anchorMax = sectionsRoot.pivot = new Vector2(0.5f, 0.5f);
        sectionsRoot.anchoredPosition = sectionsOffset;
        sectionsRoot.sizeDelta = new Vector2(1800f, sectionCardSize.y);
        HorizontalLayoutGroup row = sectionsRoot.gameObject.AddComponent<HorizontalLayoutGroup>();
        row.childAlignment = TextAnchor.MiddleCenter;
        row.spacing = 28f;
        row.childControlWidth = row.childControlHeight = false;
        row.childForceExpandWidth = row.childForceExpandHeight = false;
        return true;
    }

    private SectionCard NewSectionCard(int index)
    {
        var card = new SectionCard();
        card.root = (RectTransform)new GameObject($"Section {index + 1}", typeof(RectTransform)).transform;
        card.root.SetParent(sectionsRoot, false);
        Image plate = card.plate = card.root.gameObject.AddComponent<Image>();
        plate.color = sectionCardColor;
        plate.raycastTarget = false;
        RoundedSprites.Apply(plate, 26f);
        card.title = SectionText("Title", card.root, 26f, sectionTitleColor, FontStyles.Bold);
        card.value = SectionText("Value", card.root, 56f, Color.white, FontStyles.Bold);
        card.hint = SectionText("Hint", card.root, 24f, new Color(1f, 1f, 1f, 0.75f), FontStyles.Normal);
        card.title.characterSpacing = 6f;
        ShapeSectionCard(card, false);
        return card;
    }

    /// <summary>Option card: title, big value, hint. Wide card: title, then lines of text.</summary>
    private void ShapeSectionCard(SectionCard card, bool wide)
    {
        card.wide = wide;
        Vector2 size = wide ? new Vector2(sectionCardSize.x * 1.75f, sectionCardSize.y) : sectionCardSize;
        card.root.sizeDelta = size;
        Place(card.title.rectTransform, 1f, -18f, 40f, size.x - 40f);
        if (wide)
        {
            Place(card.value.rectTransform, 1f, -66f, size.y - 84f, size.x - 60f);
            card.value.fontSizeMax = 34f;
            card.value.alignment = TextAlignmentOptions.Left;
            card.value.fontStyle = FontStyles.Normal;
            card.value.lineSpacing = 8f;
        }
        else
        {
            Place(card.value.rectTransform, 0.5f, 8f, 80f, size.x - 40f);
            card.value.fontSizeMax = 56f;
            card.value.alignment = TextAlignmentOptions.Center;
            card.value.fontStyle = FontStyles.Bold;
            card.value.lineSpacing = 0f;
        }
        Place(card.hint.rectTransform, 0f, 22f, 34f, size.x - 30f);
    }

    /// <summary>Anchors a text to a horizontal band of the card: <paramref name="anchorY"/> 1 = top, 0 = bottom.</summary>
    private static void Place(RectTransform rect, float anchorY, float y, float height, float width)
    {
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, anchorY);
        rect.pivot = new Vector2(0.5f, anchorY >= 1f ? 1f : anchorY <= 0f ? 0f : 0.5f);
        rect.anchoredPosition = new Vector2(0f, y);
        rect.sizeDelta = new Vector2(width, height);
    }

    private TMP_Text SectionText(string name, Transform parent, float size, Color color, FontStyles style)
    {
        var rect = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
        rect.SetParent(parent, false);
        TextMeshProUGUI text = rect.gameObject.AddComponent<TextMeshProUGUI>();
        if (uiFont != null) text.font = uiFont;
        text.enableAutoSizing = true;
        text.fontSizeMin = 14f;
        text.fontSizeMax = size;
        text.fontStyle = style;
        text.color = color;
        text.alignment = TextAlignmentOptions.Center;
        text.raycastTarget = false;
        text.enableWordWrapping = true;
        return text;
    }
}
