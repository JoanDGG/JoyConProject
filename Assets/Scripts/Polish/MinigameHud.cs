using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Animated HUD layer: center callouts, a screen flash, score pops, a rally or combo counter, the final
/// countdown and gentle motion on menu text. Built at runtime on top of the existing canvas,
/// and every tween runs on unscaled time so it keeps working while paused.
/// </summary>
[System.Serializable]
public sealed class MinigameHud
{
    [Min(0.1f)] public float calloutHold = 1.1f;
    [Tooltip("Rally length (hits) that starts showing the rally counter.")]
    [Min(1)] public int rallyCounterFrom = 3;
    [Tooltip("Counter text. {0} = hits in a row (rally, combo, streak).")]
    public string rallyCounterFormat = "Rally  x{0}";
    [Tooltip("Seconds left when the timer turns red and starts ticking.")]
    [Min(0f)] public float countdownFrom = 10f;
    [Range(0f, 1f)] public float flashStrength = 0.35f;
    [Tooltip("Show the match time as a round, colorful badge (a ring that drains and changes color) instead of plain text.")]
    public bool timerBadge = true;
    [Tooltip("Where the timer goes: any RectTransform in the HUD canvas (an empty object you place and size). The " +
             "badge sits centered on it, as big as its smaller side. Empty = where the Timer Label is.")]
    public RectTransform timerAnchor;
    [Tooltip("A rounded capsule behind the status line (e.g. \"A para sacar\") so it reads over the court.")]
    public bool statusCapsule = true;
    [Tooltip("Capsule color (alpha = how see-through). Black-ish by default; its alpha follows the text.")]
    public Color statusCapsuleColor = new Color(0.04f, 0.06f, 0.12f, 0.72f);
    [Tooltip("Space around the text inside the capsule (pixels).")]
    public Vector2 statusCapsulePadding = new Vector2(44f, 14f);

    private MonoBehaviour host;
    private RectTransform overlay;
    private Image flash;
    private TMP_Text callout;
    private TMP_Text calloutSub;
    private TMP_Text rallyLabel;
    private Coroutine calloutRoutine, flashRoutine, rallyRoutine, scoreRoutine, timerRoutine, statusRoutine;
    private Color dark, light, accent;
    private TMP_Text styledScore, styledTimer, styledStatus;
    private HudTimerBadge badge;
    private Color scoreBaseColor, timerBaseColor;
    private Vector3 scoreBaseScale = Vector3.one, timerBaseScale = Vector3.one;
    private int lastCountdownSecond = -1;
    private string lastStatus;
    private Vector2 statusBasePosition;
    private bool statusBaseCaptured;
    private Image statusPill;
    private float statusPillRadius = -1f;
    private Vector2 titleBasePosition;
    private RectTransform titleRect;

    public void Build(MonoBehaviour owner, Canvas canvas, TMP_FontAsset font, Color darkColor, Color lightColor, Color accentColor)
    {
        host = owner;
        dark = darkColor;
        light = lightColor;
        accent = accentColor;
        if (canvas == null)
            return;

        overlay = new GameObject("Polish Overlay", typeof(RectTransform)).GetComponent<RectTransform>();
        overlay.SetParent(canvas.transform, false);
        Stretch(overlay);
        overlay.SetAsLastSibling();

        flash = new GameObject("Screen Flash", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
        flash.rectTransform.SetParent(overlay, false);
        Stretch(flash.rectTransform);
        flash.raycastTarget = false;
        flash.color = Color.clear;

        callout = CreateText("Callout", font, 132f, new Vector2(0f, 120f), FontStyles.Bold | FontStyles.UpperCase);
        callout.characterSpacing = 4f;
        calloutSub = CreateText("Callout Subline", font, 44f, new Vector2(0f, 10f), FontStyles.Normal);
        rallyLabel = CreateText("Rally Counter", font, 46f, Vector2.zero, FontStyles.Bold | FontStyles.UpperCase);
        rallyLabel.rectTransform.anchorMin = rallyLabel.rectTransform.anchorMax = new Vector2(0.5f, 0f);
        rallyLabel.rectTransform.anchoredPosition = new Vector2(0f, 90f);
        rallyLabel.color = accent;
        callout.gameObject.SetActive(false);
        calloutSub.gameObject.SetActive(false);
        rallyLabel.gameObject.SetActive(false);
    }

    /// <summary>Adds an outline so HUD text stays readable over the bright court.</summary>
    public void StyleHudLabels(TMP_Text score, TMP_Text timer, TMP_Text status, TMP_Text title)
    {
        styledScore = score;
        styledTimer = timer;
        styledStatus = status;
        foreach (TMP_Text label in new[] { score, timer, status })
            Outline(label, 0.2f);
        if (score != null) { scoreBaseColor = score.color; scoreBaseScale = score.rectTransform.localScale; }
        if (timer != null) { timerBaseColor = timer.color; timerBaseScale = timer.rectTransform.localScale; }
        if (timer != null && timerBadge && badge == null) badge = new HudTimerBadge(timer, dark, timerAnchor);
        else if (timer != null && !timerBadge && timerAnchor != null && timer.transform.parent != timerAnchor)
        {
            // Plain text: the label itself moves onto the anchor.
            RectTransform rect = timer.rectTransform;
            rect.SetParent(timerAnchor, false);
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = Vector2.zero;
        }
        if (title != null)
        {
            Outline(title, 0.15f);
            titleRect = title.rectTransform;
            titleBasePosition = titleRect.anchoredPosition;
        }
    }

    /// <summary>
    /// The UI switched between landscape and portrait (see <see cref="ResponsiveCanvas"/>):
    /// animations that move labels re-read their resting positions.
    /// </summary>
    public void RefreshLayout()
    {
        if (titleRect != null) titleBasePosition = titleRect.anchoredPosition;
        if (statusRoutine != null && host != null) host.StopCoroutine(statusRoutine);
        statusRoutine = null;
        if (styledStatus != null) styledStatus.alpha = 1f;
        statusBaseCaptured = false;
    }

    public void Flash(Color color, float strength = -1f, float duration = 0.22f)
    {
        if (flash == null) return;
        Restart(ref flashRoutine, FlashRoutine(color, strength < 0f ? flashStrength : strength, duration));
    }

    public void Callout(string text, string subline, Color color, float holdScale = 1f)
    {
        if (callout == null) return;
        Restart(ref calloutRoutine, CalloutRoutine(text, subline, color, calloutHold * holdScale));
    }

    /// <summary>Pops the score label and tints it with the scorer's color for a moment.</summary>
    public void PunchScore(Color tint)
    {
        if (styledScore == null) return;
        Restart(ref scoreRoutine, PunchRoutine(styledScore, scoreBaseScale, scoreBaseColor, tint, 1.35f, 0.45f));
    }

    public void SetRally(int hits)
    {
        if (rallyLabel == null) return;
        if (hits < rallyCounterFrom)
        {
            if (rallyLabel.gameObject.activeSelf)
                rallyLabel.gameObject.SetActive(false);
            return;
        }
        try { rallyLabel.text = string.Format(rallyCounterFormat ?? "x{0}", hits); }
        catch (System.FormatException) { rallyLabel.text = $"x{hits}"; }
        rallyLabel.gameObject.SetActive(true);
        Restart(ref rallyRoutine, PunchRoutine(rallyLabel, Vector3.one, accent, Color.white, 1.3f, 0.3f));
    }

    /// <summary>Call each frame during a match; returns true on each new second of the final countdown.</summary>
    public bool UpdateCountdown(float remainingSeconds, bool running)
    {
        if (styledTimer == null) return false;
        bool inCountdown = running && remainingSeconds > 0f && remainingSeconds <= countdownFrom;
        if (!inCountdown)
        {
            if (lastCountdownSecond != -1)
            {
                lastCountdownSecond = -1;
                styledTimer.color = timerBaseColor;
                styledTimer.rectTransform.localScale = timerBaseScale;
            }
            return false;
        }

        int second = Mathf.CeilToInt(remainingSeconds);
        if (second == lastCountdownSecond)
            return false;
        lastCountdownSecond = second;
        Color warning = new Color(1f, 0.36f, 0.3f, 1f);
        // The badge pops and shakes on its own.
        if (badge == null) Restart(ref timerRoutine, PunchRoutine(styledTimer, timerBaseScale, warning, Color.white, 1.25f, 0.35f));
        return true;
    }

    /// <summary>Call every frame: animates the timer badge (if any). <paramref name="total"/> = match length.</summary>
    public void UpdateTimerBadge(float remainingSeconds, float total, bool running) =>
        badge?.Update(remainingSeconds, total, running, countdownFrom, Time.unscaledDeltaTime);

    /// <summary>Slides and fades the status line in whenever its text changes.</summary>
    public void UpdateStatus()
    {
        UpdateStatusCapsule();
        if (styledStatus == null || !styledStatus.isActiveAndEnabled) return;
        if (!statusBaseCaptured)
        {
            statusBasePosition = styledStatus.rectTransform.anchoredPosition;
            statusBaseCaptured = true;
            lastStatus = styledStatus.text;
            return;
        }
        if (styledStatus.text == lastStatus) return;
        lastStatus = styledStatus.text;
        TMP_Text label = styledStatus;
        Vector2 basePosition = statusBasePosition;
        Restart(ref statusRoutine, Ease.Tween(0.28f, t =>
        {
            label.alpha = t;
            label.rectTransform.anchoredPosition = basePosition + new Vector2(0f, -18f * (1f - t));
        }, Ease.OutCubic));
    }

    /// <summary>
    /// Keeps the capsule behind the status text: just behind it in the hierarchy, sized to the text (plus Status
    /// Capsule Padding), fully rounded, fading with it and hidden when there is no text.
    /// </summary>
    private void UpdateStatusCapsule()
    {
        TMP_Text label = styledStatus;
        bool show = statusCapsule && label != null && label.isActiveAndEnabled && !string.IsNullOrWhiteSpace(label.text);
        if (show && statusPill == null)
        {
            var rect = (RectTransform)new GameObject("Status Capsule", typeof(RectTransform)).transform;
            rect.SetParent(label.transform.parent, false);
            statusPill = rect.gameObject.AddComponent<Image>();
            statusPill.raycastTarget = false;
        }
        if (statusPill == null) return;
        if (!show)
        {
            if (statusPill.gameObject.activeSelf) statusPill.gameObject.SetActive(false);
            return;
        }
        if (!statusPill.gameObject.activeSelf) statusPill.gameObject.SetActive(true);
        RectTransform pill = statusPill.rectTransform;
        // Right behind the label, so the text draws over it.
        int labelIndex = label.transform.GetSiblingIndex();
        if (pill.parent != label.transform.parent) pill.SetParent(label.transform.parent, false);
        int pillIndex = pill.GetSiblingIndex();
        if (pillIndex != labelIndex - 1) pill.SetSiblingIndex(pillIndex < labelIndex ? labelIndex - 1 : labelIndex);

        Bounds bounds = label.textBounds;
        if (bounds.size.x <= 0f) { statusPill.enabled = false; return; }
        statusPill.enabled = true;
        Vector3 scale = label.rectTransform.localScale;
        Vector2 size = new Vector2(bounds.size.x * scale.x, bounds.size.y * scale.y) + statusCapsulePadding * 2f;
        pill.anchorMin = pill.anchorMax = pill.pivot = new Vector2(0.5f, 0.5f);
        pill.sizeDelta = size;
        pill.position = label.transform.TransformPoint(bounds.center);
        pill.localScale = Vector3.one;
        float radius = Mathf.Round(size.y * 0.5f);
        if (!Mathf.Approximately(radius, statusPillRadius))
        {
            statusPillRadius = radius;
            RoundedSprites.Apply(statusPill, radius);
        }
        Color color = statusCapsuleColor;
        color.a *= label.alpha;
        statusPill.color = color;
    }

    /// <summary>Menu text motion: the start prompt breathes, the title floats.</summary>
    public void AnimateMenu(TMP_Text prompt, bool menuVisible)
    {
        float time = Time.unscaledTime;
        if (prompt != null && prompt.isActiveAndEnabled)
            prompt.alpha = 0.55f + 0.45f * (0.5f + 0.5f * Mathf.Sin(time * Mathf.PI * 2f / 1.6f));
        if (titleRect != null && menuVisible)
            titleRect.anchoredPosition = titleBasePosition + new Vector2(0f, Mathf.Sin(time * Mathf.PI * 2f / 3.2f) * 8f);
    }

    public void HideTransient()
    {
        if (rallyLabel != null) rallyLabel.gameObject.SetActive(false);
    }

    private IEnumerator FlashRoutine(Color color, float strength, float duration)
    {
        yield return Ease.Tween(duration, t =>
        {
            Color c = color;
            c.a = strength * (1f - t);
            flash.color = c;
        }, Ease.OutCubic);
    }

    private IEnumerator CalloutRoutine(string text, string subline, Color color, float hold)
    {
        callout.text = text;
        callout.color = color;
        callout.alpha = 1f;
        callout.gameObject.SetActive(true);
        bool hasSub = !string.IsNullOrEmpty(subline);
        calloutSub.gameObject.SetActive(hasSub);
        calloutSub.text = subline ?? string.Empty;
        calloutSub.color = light;
        calloutSub.alpha = 0f;
        RectTransform rect = callout.rectTransform;

        yield return Ease.Tween(0.35f, t =>
        {
            rect.localScale = Vector3.one * Mathf.LerpUnclamped(0.2f, 1f, t);
            calloutSub.alpha = Mathf.Clamp01(t * 1.5f - 0.5f);
        }, Ease.OutBack);

        float end = Time.unscaledTime + hold;
        while (Time.unscaledTime < end)
            yield return null;

        yield return Ease.Tween(0.22f, t =>
        {
            rect.localScale = Vector3.one * Mathf.Lerp(1f, 1.15f, t);
            callout.alpha = 1f - t;
            calloutSub.alpha = 1f - t;
        }, Ease.InCubic);
        callout.gameObject.SetActive(false);
        calloutSub.gameObject.SetActive(false);
        calloutRoutine = null;
    }

    private static IEnumerator PunchRoutine(TMP_Text label, Vector3 baseScale, Color settleColor, Color flashColor,
        float punch, float duration)
    {
        RectTransform rect = label.rectTransform;
        yield return Ease.Tween(duration, t =>
        {
            rect.localScale = baseScale * Mathf.LerpUnclamped(punch, 1f, t);
            label.color = Color.Lerp(flashColor, settleColor, t);
        }, Ease.OutBack);
    }

    private TMP_Text CreateText(string name, TMP_FontAsset font, float size, Vector2 position, FontStyles style)
    {
        TextMeshProUGUI text = new GameObject(name, typeof(RectTransform)).AddComponent<TextMeshProUGUI>();
        text.rectTransform.SetParent(overlay, false);
        // Stretched across the screen (minus a margin) so callouts fit portrait screens too;
        // auto-size shrinks long words instead of letting them overflow.
        text.rectTransform.anchorMin = new Vector2(0f, 0.5f);
        text.rectTransform.anchorMax = new Vector2(1f, 0.5f);
        text.rectTransform.sizeDelta = new Vector2(-80f, size * 1.4f);
        text.rectTransform.anchoredPosition = position;
        if (font != null) text.font = font;
        text.fontSize = size;
        text.enableAutoSizing = true;
        text.fontSizeMax = size;
        text.fontSizeMin = size * 0.45f;
        text.fontStyle = style;
        text.alignment = TextAlignmentOptions.Center;
        text.enableWordWrapping = false;
        text.raycastTarget = false;
        text.color = light;
        Outline(text, 0.22f);
        return text;
    }

    private readonly System.Collections.Generic.List<(TMP_Text label, float width)> pendingOutlines =
        new System.Collections.Generic.List<(TMP_Text, float)>();

    /// <summary>
    /// TextMeshPro throws if its outline is set before the label has ever been enabled (its
    /// material isn't created yet), and the HUD starts hidden. Outlines are queued and applied
    /// the first time each label is active.
    /// </summary>
    private void Outline(TMP_Text label, float width)
    {
        if (label == null) return;
        pendingOutlines.Add((label, width));
        ApplyPendingOutlines();
    }

    /// <summary>Call every frame; applies queued outlines to labels that have become active.</summary>
    public void ApplyPendingOutlines()
    {
        for (int i = pendingOutlines.Count - 1; i >= 0; i--)
        {
            (TMP_Text label, float width) = pendingOutlines[i];
            if (label == null)
            {
                pendingOutlines.RemoveAt(i);
                continue;
            }
            if (!label.isActiveAndEnabled)
                continue;
            label.outlineWidth = width;
            label.outlineColor = dark;
            pendingOutlines.RemoveAt(i);
        }
    }

    private void Restart(ref Coroutine routine, IEnumerator next)
    {
        if (host == null || !host.isActiveAndEnabled) return;
        if (routine != null) host.StopCoroutine(routine);
        routine = host.StartCoroutine(next);
    }

    private static void Stretch(RectTransform rect)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = rect.offsetMax = Vector2.zero;
    }
}
