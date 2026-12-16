using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// A round, colorful match timer that replaces the plain timer text: a ring that drains as time runs out and
/// shifts from teal to yellow, orange and red, a glowing dot riding its end, and the time in the middle that
/// pops every second. In the final countdown it shows just the seconds, pulses red and shakes.
/// <see cref="MinigameHud"/> builds it on the minigame's timer label (which it hides, reading its text), so it
/// follows that label's place and animations.
/// </summary>
public sealed class HudTimerBadge
{
    private static readonly Color Teal = new Color(0.2f, 0.85f, 0.95f, 1f);
    private static readonly Color Lime = new Color(0.72f, 0.95f, 0.22f, 1f);
    private static readonly Color Yellow = new Color(1f, 0.85f, 0.2f, 1f);
    private static readonly Color Orange = new Color(1f, 0.55f, 0.15f, 1f);
    private static readonly Color Red = new Color(1f, 0.3f, 0.35f, 1f);

    private readonly TMP_Text source;
    private readonly RectTransform root, spin, numberRect;
    private readonly Image glow, progress, inner, head;
    private readonly TMP_Text number;
    private readonly Color dark;
    private int lastSecond = -1;
    private bool outlined;
    private float popAge = 10f, popStrength;
    private float shake;

    /// <summary>
    /// Builds the badge and hides the label's own text (the label keeps receiving the time). With no
    /// <paramref name="anchor"/> it hangs under the top of <paramref name="timerLabel"/>; with one it sits centered
    /// on it, as big as its smaller side (or <paramref name="diameter"/> when the anchor has no size).
    /// </summary>
    public HudTimerBadge(TMP_Text timerLabel, Color darkColor, RectTransform anchor = null, float diameter = 150f)
    {
        source = timerLabel;
        dark = darkColor;
        if (anchor != null)
        {
            Rect area = anchor.rect;
            float side = Mathf.Min(area.width, area.height);
            if (side >= 20f) diameter = side;
        }
        root = NewRect("Timer Badge", anchor != null ? anchor : timerLabel.rectTransform);
        Vector2 at = anchor != null ? new Vector2(0.5f, 0.5f) : new Vector2(0.5f, 1f);
        root.anchorMin = root.anchorMax = root.pivot = at;
        root.anchoredPosition = anchor != null ? Vector2.zero : new Vector2(0f, -8f);
        root.sizeDelta = new Vector2(diameter, diameter);

        // Everything that shakes and pops lives under Spin, centered in the badge.
        spin = NewRect("Spin", root);
        spin.anchorMin = spin.anchorMax = new Vector2(0.5f, 0.5f);
        spin.sizeDelta = root.sizeDelta;

        Image shadow = NewImage("Shadow", spin, RoundedSprites.Circle(), new Color(0f, 0f, 0f, 0.35f), 1f);
        shadow.rectTransform.anchoredPosition = new Vector2(4f, -6f);
        glow = NewImage("Glow", spin, RoundedSprites.Circle(), Color.clear, 1.18f);
        NewImage("Base", spin, RoundedSprites.Circle(), new Color(dark.r, dark.g, dark.b, 0.95f), 1f);
        NewImage("Track", spin, RoundedSprites.Circle(0.26f), new Color(1f, 1f, 1f, 0.12f), 0.92f);
        progress = NewImage("Progress", spin, RoundedSprites.Circle(0.26f), Teal, 0.92f);
        progress.type = Image.Type.Filled;
        progress.fillMethod = Image.FillMethod.Radial360;
        progress.fillOrigin = (int)Image.Origin360.Top;
        progress.fillClockwise = true;
        inner = NewImage("Inner", spin, RoundedSprites.Circle(), Color.white, 0.66f);
        head = NewImage("Head", spin, RoundedSprites.Circle(), Color.white, 0.16f);

        numberRect = NewRect("Time", spin);
        number = numberRect.gameObject.AddComponent<TextMeshProUGUI>();
        number.font = timerLabel.font;
        numberRect.anchorMin = numberRect.anchorMax = new Vector2(0.5f, 0.5f);
        numberRect.pivot = new Vector2(0.5f, 0.5f);
        numberRect.anchoredPosition = new Vector2(0f, 2f);
        numberRect.sizeDelta = new Vector2(diameter * 0.6f, diameter * 0.42f);
        numberRect.localScale = Vector3.one;
        number.enableAutoSizing = true;
        number.fontSizeMin = 10f;
        number.fontSizeMax = 200f;
        number.fontStyle = FontStyles.Bold;
        number.alignment = TextAlignmentOptions.Center;
        number.enableWordWrapping = false;
        number.color = Color.white;
        number.raycastTarget = false;

        // The label keeps receiving the time; only the badge shows it.
        timerLabel.enabled = false;
    }

    /// <summary>Call every frame. <paramref name="countdownFrom"/>: seconds left when the final countdown starts.</summary>
    public void Update(float remaining, float total, bool running, float countdownFrom, float deltaTime)
    {
        if (root == null) return;
        if (!outlined && number.isActiveAndEnabled)
        {
            // TextMesh Pro makes the outline material only once the text is showing.
            number.outlineWidth = 0.22f;
            number.outlineColor = dark;
            outlined = true;
        }
        float fraction = running && total > 0f ? Mathf.Clamp01(remaining / total) : 1f;
        bool countdown = running && remaining > 0f && remaining <= countdownFrom;
        Color color = ColorAt(fraction, countdown);

        progress.fillAmount = fraction;
        progress.color = color;
        inner.color = Color.Lerp(dark, color, 0.28f);

        // A glowing dot rides the end of the ring.
        float angle = (90f - fraction * 360f) * Mathf.Deg2Rad;
        float radius = root.sizeDelta.x * 0.5f * 0.92f * (1f - 0.13f);
        head.rectTransform.anchoredPosition = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius;
        float sparkle = 1f + Mathf.Sin(Time.unscaledTime * 12f) * 0.15f;
        head.rectTransform.localScale = Vector3.one * (fraction > 0.001f && fraction < 0.999f ? sparkle : 0f);

        // Text: the label's (e.g. 1:05), or just the seconds in the countdown.
        int second = Mathf.CeilToInt(Mathf.Max(0f, remaining));
        string text = countdown ? second.ToString() : source.text;
        if (number.text != text) number.text = text;

        if (running && second != lastSecond)
        {
            if (lastSecond >= 0)
            {
                popAge = 0f;
                popStrength = countdown ? 0.35f : 0.1f;
                if (countdown) shake = 1f;
            }
            lastSecond = second;
        }
        else if (!running) lastSecond = -1;

        popAge += deltaTime;
        float pop = 1f + popStrength * Mathf.Exp(-popAge * 9f) * Mathf.Cos(popAge * 18f);
        numberRect.localScale = Vector3.one * pop;

        shake = Mathf.MoveTowards(shake, 0f, deltaTime * 2.5f);
        spin.localRotation = Quaternion.Euler(0f, 0f, Mathf.Sin(Time.unscaledTime * 40f) * 7f * shake);
        float breathe = countdown ? 1f + Mathf.Sin(Time.unscaledTime * 8f) * 0.03f : 1f;
        spin.localScale = Vector3.one * breathe;

        float glowAlpha = countdown ? 0.35f + 0.25f * Mathf.Sin(Time.unscaledTime * 8f) : 0.18f;
        glow.color = new Color(color.r, color.g, color.b, glowAlpha);
    }

    private static Color ColorAt(float fraction, bool countdown)
    {
        if (countdown) return Red;
        if (fraction > 0.75f) return Color.Lerp(Lime, Teal, (fraction - 0.75f) / 0.25f);
        if (fraction > 0.5f) return Color.Lerp(Yellow, Lime, (fraction - 0.5f) / 0.25f);
        if (fraction > 0.25f) return Color.Lerp(Orange, Yellow, (fraction - 0.25f) / 0.25f);
        return Color.Lerp(Red, Orange, fraction / 0.25f);
    }

    private static RectTransform NewRect(string name, Transform parent)
    {
        var rect = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
        rect.SetParent(parent, false);
        return rect;
    }

    private static Image NewImage(string name, RectTransform parent, Sprite sprite, Color color, float size)
    {
        RectTransform rect = NewRect(name, parent);
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.sizeDelta = parent.sizeDelta * size;
        Image image = rect.gameObject.AddComponent<Image>();
        image.sprite = sprite;
        image.color = color;
        image.raycastTarget = false;
        image.preserveAspect = true;
        return image;
    }
}
