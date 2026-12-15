using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// A TV-style scoreboard that replaces a plain score text: one row per side on a dark rounded plate, each with
/// its color, its name, its points in a colored box (they pop when they change) and a ball next to whoever
/// serves. It reads nothing by itself: call <see cref="SetRow"/> and <see cref="Update"/>. Built on the
/// minigame's score label (whose own text it hides), at its top-right corner, or centered on an anchor.
/// </summary>
public sealed class HudScoreboard
{
    private sealed class Row
    {
        public RectTransform root;
        public Image chip, pointsBox, serveBall;
        public TMP_Text name, points;
        public int shownPoints = int.MinValue;
        public float pop;
        public bool serving;
    }

    private static readonly Color BallColor = new Color(0.86f, 0.98f, 0.25f, 1f);
    private readonly RectTransform root;
    private readonly Row[] rows;
    private readonly TMP_Text label;

    public HudScoreboard(TMP_Text scoreLabel, Color darkColor, RectTransform anchor = null, int rowCount = 2,
        float width = 430f, float rowHeight = 62f)
    {
        label = scoreLabel;
        const float padding = 12f, gap = 8f;
        float height = padding * 2f + rowCount * rowHeight + (rowCount - 1) * gap;
        root = NewRect("Scoreboard", anchor != null ? anchor : scoreLabel.rectTransform);
        Vector2 corner = anchor != null ? new Vector2(0.5f, 0.5f) : new Vector2(1f, 1f);
        root.anchorMin = root.anchorMax = root.pivot = corner;
        root.anchoredPosition = anchor != null ? Vector2.zero : new Vector2(-6f, -6f);
        root.sizeDelta = new Vector2(width, height);

        Image shadow = NewImage("Shadow", root, new Color(0f, 0f, 0f, 0.3f));
        Stretch(shadow.rectTransform, new Vector2(5f, -7f));
        RoundedSprites.Apply(shadow, 22f);
        Image plate = NewImage("Plate", root, new Color(darkColor.r, darkColor.g, darkColor.b, 0.9f));
        Stretch(plate.rectTransform, Vector2.zero);
        RoundedSprites.Apply(plate, 22f);

        rows = new Row[rowCount];
        for (int i = 0; i < rowCount; i++)
        {
            var row = new Row { root = NewRect($"Row {i + 1}", root) };
            row.root.anchorMin = new Vector2(0f, 1f);
            row.root.anchorMax = new Vector2(1f, 1f);
            row.root.pivot = new Vector2(0.5f, 1f);
            row.root.offsetMin = new Vector2(padding, 0f);
            row.root.offsetMax = new Vector2(-padding, 0f);
            row.root.anchoredPosition = new Vector2(0f, -padding - i * (rowHeight + gap));
            row.root.sizeDelta = new Vector2(-padding * 2f, rowHeight);

            Image band = NewImage("Band", row.root, new Color(1f, 1f, 1f, 0.06f));
            Stretch(band.rectTransform, Vector2.zero);
            RoundedSprites.Apply(band, 14f);

            row.chip = NewImage("Color", row.root, Color.white);
            Place(row.chip.rectTransform, new Vector2(0f, 0.5f), new Vector2(10f, 0f), new Vector2(14f, rowHeight - 18f));
            RoundedSprites.Apply(row.chip, 7f);

            row.serveBall = NewImage("Serve", row.root, BallColor);
            row.serveBall.sprite = RoundedSprites.Circle();
            Place(row.serveBall.rectTransform, new Vector2(0f, 0.5f), new Vector2(40f, 0f), new Vector2(22f, 22f));

            row.name = NewText("Name", row.root, scoreLabel, 34f, TextAlignmentOptions.Left);
            row.name.rectTransform.anchorMin = new Vector2(0f, 0f);
            row.name.rectTransform.anchorMax = new Vector2(1f, 1f);
            row.name.rectTransform.offsetMin = new Vector2(62f, 4f);
            row.name.rectTransform.offsetMax = new Vector2(-rowHeight - 18f, -4f);

            row.pointsBox = NewImage("Points Box", row.root, Color.white);
            Place(row.pointsBox.rectTransform, new Vector2(1f, 0.5f), new Vector2(-6f, 0f), new Vector2(rowHeight + 6f, rowHeight - 8f));
            RoundedSprites.Apply(row.pointsBox, 12f);
            row.points = NewText("Points", row.pointsBox.rectTransform, scoreLabel, 44f, TextAlignmentOptions.Center);
            Stretch(row.points.rectTransform, Vector2.zero);
            row.points.color = darkColor;
            rows[i] = row;
        }

        // The label keeps its text (other code may read it); only the scoreboard shows the score.
        scoreLabel.enabled = false;
    }

    /// <summary>Shows a side: its name and color, its points and whether it serves.</summary>
    public void SetRow(int index, string name, Color color, int points, bool serving)
    {
        if (rows == null || index < 0 || index >= rows.Length) return;
        Row row = rows[index];
        if (row.name.text != name) row.name.text = name;
        row.chip.color = color;
        row.pointsBox.color = color;
        // Dark digits on a light box, white ones on a dark box.
        float light = color.r * 0.3f + color.g * 0.59f + color.b * 0.11f;
        row.points.color = light > 0.55f ? new Color(0.04f, 0.06f, 0.12f, 1f) : Color.white;
        if (row.shownPoints != points)
        {
            if (row.shownPoints != int.MinValue && points > row.shownPoints) row.pop = 1f;
            row.shownPoints = points;
            row.points.text = points.ToString();
        }
        row.serving = serving;
    }

    /// <summary>Call every frame: pops changed points, bobs the serve ball.</summary>
    public void Update(float deltaTime)
    {
        if (root == null) return;
        if (label != null && label.enabled) label.enabled = false;
        float time = Time.unscaledTime;
        foreach (Row row in rows)
        {
            row.pop = Mathf.Max(0f, row.pop - deltaTime * 2.5f);
            float bounce = Mathf.Sin(row.pop * Mathf.PI) * 0.45f;
            row.pointsBox.rectTransform.localScale = Vector3.one * (1f + bounce);
            bool show = row.serving;
            if (row.serveBall.enabled != show) row.serveBall.enabled = show;
            if (show) row.serveBall.rectTransform.localScale = Vector3.one * (1f + Mathf.Sin(time * 6f) * 0.12f);
        }
    }

    private static RectTransform NewRect(string name, Transform parent)
    {
        var rect = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
        rect.SetParent(parent, false);
        return rect;
    }

    private static Image NewImage(string name, RectTransform parent, Color color)
    {
        Image image = NewRect(name, parent).gameObject.AddComponent<Image>();
        image.color = color;
        image.raycastTarget = false;
        return image;
    }

    private static TMP_Text NewText(string name, RectTransform parent, TMP_Text style, float size, TextAlignmentOptions alignment)
    {
        TextMeshProUGUI text = NewRect(name, parent).gameObject.AddComponent<TextMeshProUGUI>();
        text.font = style.font;
        text.enableAutoSizing = true;
        text.fontSizeMin = 14f;
        text.fontSizeMax = size;
        text.fontStyle = FontStyles.Bold;
        text.alignment = alignment;
        text.enableWordWrapping = false;
        text.overflowMode = TextOverflowModes.Ellipsis;
        text.color = Color.white;
        text.raycastTarget = false;
        return text;
    }

    private static void Place(RectTransform rect, Vector2 anchor, Vector2 position, Vector2 size)
    {
        rect.anchorMin = rect.anchorMax = rect.pivot = anchor;
        rect.anchoredPosition = position;
        rect.sizeDelta = size;
    }

    private static void Stretch(RectTransform rect, Vector2 offset)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = offset;
        rect.offsetMax = offset;
    }
}
