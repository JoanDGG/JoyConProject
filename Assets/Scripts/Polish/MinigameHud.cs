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
    [Tooltip("Minigames that support it (e.g. tennis) show the score as a scoreboard: a row per side with its color, " +
             "name, points and who serves, instead of the plain score text.")]
    public bool scoreboard = true;
    [Tooltip("Where the scoreboard goes (a RectTransform in the HUD canvas; centered on it). Empty = the Score Label's " +
             "top-right corner.")]
    public RectTransform scoreboardAnchor;
    [Tooltip("A brand logo in a HUD corner that small corner texts (e.g. the camera hint) move above while it shows. " +
             "Empty = the Brand Kit's \"Brand Logo (HUD)\" in the HUD canvas, if there is one.")]
    public ThemedLogo cornerLogo;
    [Tooltip("A rounded capsule behind the status line (e.g. \"A para sacar\") so it reads over the court.")]
    public bool statusCapsule = true;
    [Tooltip("Capsule color (alpha = how see-through). Black-ish by default; its alpha follows the text.")]
    public Color statusCapsuleColor = new Color(0.04f, 0.06f, 0.12f, 0.72f);
    [Tooltip("Space around the text inside the capsule (pixels).")]
    public Vector2 statusCapsulePadding = new Vector2(44f, 14f);

    private MonoBehaviour host;
    private RectTransform overlay;
    private Canvas hudCanvas;
    private TMP_FontAsset hudFont;
    private readonly System.Collections.Generic.List<TMP_Text> screenPops = new System.Collections.Generic.List<TMP_Text>();
    private Image flash;
    private TMP_Text callout;
    private TMP_Text calloutSub;
    private TMP_Text rallyLabel;
    private Coroutine calloutRoutine, flashRoutine, rallyRoutine, scoreRoutine, timerRoutine, statusRoutine;
    private Color dark, light, accent;
    private TMP_Text styledScore, styledTimer, styledStatus;
    private HudTimerBadge badge;
    private HudScoreboard scoreboardView;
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
        hudCanvas = canvas;
        if (cornerLogo == null && canvas != null)
        {
            Transform found = canvas.rootCanvas.transform.Find("Brand Logo (HUD)");
            if (found != null) cornerLogo = found.GetComponent<ThemedLogo>();
        }
        hudFont = font;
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
        // Point texts: a thicker dark outline and a shadow (set when first shown; see ApplyPendingOutlines).
        shadowed.Add(callout);
        Outline(callout, 0.3f);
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

    /// <summary>
    /// The scoreboard on the score label (built on first use), or null when Scoreboard is off or there is no
    /// score label. Fill its rows every frame; it then replaces the label's text.
    /// </summary>
    public HudScoreboard UseScoreboard()
    {
        if (!scoreboard || styledScore == null) return null;
        return scoreboardView ??= new HudScoreboard(styledScore, dark, scoreboardAnchor);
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

    /// <summary>The match ended: clears everything that would sit on top of the result panel.</summary>
    public void HideForResults()
    {
        HideTransient();
        // A callout still up (e.g. the last point's) would sit on top of the result panel: fade it out now.
        if (callout != null && callout.gameObject.activeSelf) Restart(ref calloutRoutine, CalloutOut());
        foreach (TMP_Text pop in screenPops)
            if (pop != null) pop.gameObject.SetActive(false);
        if (cornerStat != null) cornerStat.gameObject.SetActive(false);
        HideViewHints();
        HideIntroTips();
        foreach (ViewChip chip in viewChips.Values)
        {
            chip.alpha = 0f;
            chip.text.gameObject.SetActive(false);
        }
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

    private IEnumerator CalloutOut()
    {
        float from = callout.alpha;
        yield return Ease.Tween(0.15f, t =>
        {
            callout.alpha = from * (1f - t);
            calloutSub.alpha = Mathf.Min(calloutSub.alpha, 1f - t);
        }, x => x);
        callout.gameObject.SetActive(false);
        calloutSub.gameObject.SetActive(false);
        calloutRoutine = null;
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

    private sealed class ViewHint
    {
        public RectTransform root;
        public Image plate, left, right;
        public TMP_Text text;
        public float alpha;
    }
    private readonly System.Collections.Generic.Dictionary<int, ViewHint> viewHints =
        new System.Collections.Generic.Dictionary<int, ViewHint>();

    /// <summary>
    /// A hint that stays on a player's screen while <paramref name="show"/> is true: a capsule with the label and
    /// two arrows sliding out to the sides (e.g. "STICK" to move), low in the middle of <paramref name="camera"/>'s
    /// view (its split-screen part). Call every frame per player id; it fades in and out by itself.
    /// </summary>
    public void SetViewHint(int id, bool show, string label, Color color, Camera camera, float viewportY = 0.2f)
    {
        if (overlay == null) return;
        if (!viewHints.TryGetValue(id, out ViewHint hint))
        {
            if (!show) return;
            viewHints[id] = hint = BuildViewHint(id);
        }
        hint.alpha = Mathf.MoveTowards(hint.alpha, show ? 1f : 0f, Time.unscaledDeltaTime * 4f);
        bool visible = hint.alpha > 0.001f;
        if (hint.root.gameObject.activeSelf != visible) hint.root.gameObject.SetActive(visible);
        if (!visible) return;

        Vector2 screen = camera != null
            ? (Vector2)camera.ViewportToScreenPoint(new Vector3(0.5f, viewportY, 1f))
            : new Vector2(Screen.width * 0.5f, Screen.height * viewportY);
        Camera canvasCamera = hudCanvas != null && hudCanvas.renderMode != RenderMode.ScreenSpaceOverlay ? hudCanvas.worldCamera : null;
        if (RectTransformUtility.ScreenPointToLocalPointInRectangle(overlay, screen, canvasCamera, out Vector2 local))
            hint.root.anchoredPosition = local;

        hint.text.text = label;
        // Arrows slide outward and fade, over and over; the whole hint breathes a little.
        float cycle = Mathf.Repeat(Time.unscaledTime * 1.3f, 1f);
        float slide = Mathf.SmoothStep(0f, 1f, cycle) * 26f;
        float arrowAlpha = Mathf.Lerp(0.35f, 1f, Mathf.Sin(cycle * Mathf.PI));
        float half = hint.plate.rectTransform.sizeDelta.x * 0.5f;
        hint.left.rectTransform.anchoredPosition = new Vector2(-half - 34f - slide, 0f);
        hint.right.rectTransform.anchoredPosition = new Vector2(half + 34f + slide, 0f);
        hint.left.color = hint.right.color = new Color(color.r, color.g, color.b, arrowAlpha * hint.alpha);
        hint.plate.color = new Color(dark.r, dark.g, dark.b, 0.72f * hint.alpha);
        hint.text.color = new Color(color.r, color.g, color.b, hint.alpha);
        hint.root.localScale = Vector3.one * (Mathf.Lerp(0.8f, 1f, hint.alpha) * (1f + 0.04f * Mathf.Sin(Time.unscaledTime * 4f)));
    }

    private ViewHint BuildViewHint(int id)
    {
        var hint = new ViewHint();
        hint.root = new GameObject($"View Hint {id + 1}", typeof(RectTransform)).GetComponent<RectTransform>();
        hint.root.SetParent(overlay, false);
        hint.root.anchorMin = hint.root.anchorMax = new Vector2(0.5f, 0.5f);
        hint.root.sizeDelta = new Vector2(240f, 64f);

        hint.plate = new GameObject("Plate", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
        hint.plate.rectTransform.SetParent(hint.root, false);
        hint.plate.rectTransform.sizeDelta = new Vector2(220f, 64f);
        hint.plate.raycastTarget = false;
        RoundedSprites.Apply(hint.plate, 32f);

        hint.text = CreateText("Label", hudFont, 40f, Vector2.zero, FontStyles.Bold | FontStyles.UpperCase);
        hint.text.rectTransform.SetParent(hint.root, false);
        hint.text.rectTransform.anchorMin = hint.text.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
        hint.text.rectTransform.sizeDelta = new Vector2(200f, 56f);
        hint.text.rectTransform.anchoredPosition = Vector2.zero;
        hint.text.characterSpacing = 6f;

        hint.left = NewHintArrow("Left", hint.root, -90f);
        hint.right = NewHintArrow("Right", hint.root, 90f);
        hint.root.gameObject.SetActive(false);
        return hint;
    }

    private static Image NewHintArrow(string name, RectTransform parent, float angle)
    {
        Image arrow = new GameObject(name, typeof(RectTransform), typeof(Image)).GetComponent<Image>();
        arrow.rectTransform.SetParent(parent, false);
        arrow.rectTransform.sizeDelta = new Vector2(48f, 48f);
        // The sprite points down: turn it to point left (-90) or right (+90).
        arrow.rectTransform.localRotation = Quaternion.Euler(0f, 0f, angle);
        arrow.sprite = RoundedSprites.ArrowDown();
        arrow.preserveAspect = true;
        arrow.raycastTarget = false;
        return arrow;
    }

    // ---- Intro tips (start of a match) ------------------------------------------------------------

    /// <summary>One animated tip: a stick that moves side to side, or a button that gets pressed.</summary>
    public readonly struct IntroTip
    {
        public readonly string label;
        /// <summary>Null = a stick moving left and right; otherwise the button's name, pressed over and over.</summary>
        public readonly string button;
        public IntroTip(string label, string button = null)
        {
            this.label = label;
            this.button = button;
        }
    }

    private readonly System.Collections.Generic.Dictionary<int, Coroutine> introRoutines =
        new System.Collections.Generic.Dictionary<int, Coroutine>();
    private readonly System.Collections.Generic.Dictionary<int, RectTransform> introPanels =
        new System.Collections.Generic.Dictionary<int, RectTransform>();

    /// <summary>
    /// Shows a row of small animated tips (e.g. "move with the stick", "Y: camera") in the middle of a player's
    /// view for <paramref name="seconds"/>, then fades them out on their own. A new call replaces that player's.
    /// </summary>
    public void ShowIntroTips(int id, Camera camera, Color color, float seconds, params IntroTip[] tips)
    {
        if (overlay == null || host == null || !host.isActiveAndEnabled || tips == null || tips.Length == 0) return;
        HideIntroTips(id);
        introEndRequested.Remove(id);
        RectTransform panel = BuildIntroPanel(id, color, tips, out System.Action<float> animate);
        introPanels[id] = panel;
        introRoutines[id] = host.StartCoroutine(IntroRoutine(id, panel, camera, seconds, animate));
    }

    private readonly System.Collections.Generic.HashSet<int> introEndRequested = new System.Collections.Generic.HashSet<int>();

    /// <summary>Fades a player's intro tips out now instead of waiting for their time (id &lt; 0 = everyone's).</summary>
    public void EndIntroTips(int id = -1)
    {
        foreach (int key in introPanels.Keys)
            if (id < 0 || key == id) introEndRequested.Add(key);
    }

    /// <summary>A player's intro tips are showing.</summary>
    public bool HasIntroTips(int id) => introPanels.ContainsKey(id);

    /// <summary>Removes a player's intro tips now (id &lt; 0 = everyone's).</summary>
    public void HideIntroTips(int id = -1)
    {
        var ids = new System.Collections.Generic.List<int>(introPanels.Keys);
        foreach (int key in ids)
        {
            if (id >= 0 && key != id) continue;
            if (introRoutines.TryGetValue(key, out Coroutine routine) && routine != null && host != null) host.StopCoroutine(routine);
            if (introPanels[key] != null) Object.Destroy(introPanels[key].gameObject);
            introPanels.Remove(key);
            introRoutines.Remove(key);
        }
    }

    private IEnumerator IntroRoutine(int id, RectTransform panel, Camera camera, float seconds, System.Action<float> animate)
    {
        CanvasGroup group = panel.gameObject.AddComponent<CanvasGroup>();
        group.blocksRaycasts = false;
        float start = Time.unscaledTime;
        float total = 0.35f + seconds + 0.6f;
        while (panel != null)
        {
            float t = Time.unscaledTime - start;
            // Asked to go early (e.g. the player started playing): fade out from here.
            if (introEndRequested.Remove(id) && total > Mathf.Max(t, 0.35f) + 0.6f) total = Mathf.Max(t, 0.35f) + 0.6f;
            if (t >= total) break;
            // In, hold, out.
            float alpha = t < 0.35f ? Ease.OutCubic(t / 0.35f)
                : t > total - 0.6f ? 1f - (t - (total - 0.6f)) / 0.6f : 1f;
            group.alpha = alpha;
            panel.localScale = Vector3.one * Mathf.Lerp(0.85f, 1f, t < 0.35f ? Ease.OutBack(t / 0.35f) : 1f);
            Vector2 screen = camera != null
                ? (Vector2)camera.ViewportToScreenPoint(new Vector3(0.5f, 0.4f, 1f))
                : new Vector2(Screen.width * 0.5f, Screen.height * 0.4f);
            Camera canvasCamera = hudCanvas != null && hudCanvas.renderMode != RenderMode.ScreenSpaceOverlay ? hudCanvas.worldCamera : null;
            if (RectTransformUtility.ScreenPointToLocalPointInRectangle(overlay, screen, canvasCamera, out Vector2 local))
                panel.anchoredPosition = local;
            animate(Time.unscaledTime);
            yield return null;
        }
        if (panel != null) Object.Destroy(panel.gameObject);
        introPanels.Remove(id);
        introRoutines.Remove(id);
    }

    private RectTransform BuildIntroPanel(int id, Color color, IntroTip[] tips, out System.Action<float> animate)
    {
        const float cardWidth = 210f, cardHeight = 200f, gap = 22f;
        RectTransform panel = new GameObject($"Intro Tips {id + 1}", typeof(RectTransform)).GetComponent<RectTransform>();
        panel.SetParent(overlay, false);
        panel.anchorMin = panel.anchorMax = new Vector2(0.5f, 0.5f);
        panel.sizeDelta = new Vector2(tips.Length * cardWidth + (tips.Length - 1) * gap, cardHeight);

        System.Action<float> all = null;
        for (int i = 0; i < tips.Length; i++)
        {
            RectTransform card = new GameObject($"Tip {i + 1}", typeof(RectTransform), typeof(Image)).GetComponent<RectTransform>();
            card.SetParent(panel, false);
            card.anchorMin = card.anchorMax = new Vector2(0.5f, 0.5f);
            card.sizeDelta = new Vector2(cardWidth, cardHeight);
            card.anchoredPosition = new Vector2((i - (tips.Length - 1) * 0.5f) * (cardWidth + gap), 0f);
            Image plate = card.GetComponent<Image>();
            plate.color = new Color(dark.r, dark.g, dark.b, 0.8f);
            plate.raycastTarget = false;
            RoundedSprites.Apply(plate, 26f);

            TMP_Text label = CreateText("Label", hudFont, 30f, Vector2.zero, FontStyles.Bold);
            label.rectTransform.SetParent(card, false);
            label.rectTransform.anchorMin = new Vector2(0f, 0f);
            label.rectTransform.anchorMax = new Vector2(1f, 0.3f);
            label.rectTransform.offsetMin = new Vector2(10f, 8f);
            label.rectTransform.offsetMax = new Vector2(-10f, 0f);
            label.text = tips[i].label;
            label.color = light;

            RectTransform art = new GameObject("Art", typeof(RectTransform)).GetComponent<RectTransform>();
            art.SetParent(card, false);
            art.anchorMin = art.anchorMax = new Vector2(0.5f, 0.64f);
            art.sizeDelta = new Vector2(120f, 120f);
            all += tips[i].button == null ? BuildStickArt(art, color) : BuildButtonArt(art, color, tips[i].button);
        }
        animate = all ?? (_ => { });
        return panel;
    }

    /// <summary>A stick: ring base, knob sliding left and right, faint arrows at the sides.</summary>
    private System.Action<float> BuildStickArt(RectTransform art, Color color)
    {
        Image ring = NewArtImage("Base", art, RoundedSprites.Circle(0.12f), new Vector2(96f, 96f));
        ring.color = new Color(light.r, light.g, light.b, 0.55f);
        Image left = NewArtImage("Left", art, RoundedSprites.ArrowDown(), new Vector2(30f, 30f));
        Image right = NewArtImage("Right", art, RoundedSprites.ArrowDown(), new Vector2(30f, 30f));
        left.rectTransform.localRotation = Quaternion.Euler(0f, 0f, -90f);
        right.rectTransform.localRotation = Quaternion.Euler(0f, 0f, 90f);
        left.rectTransform.anchoredPosition = new Vector2(-66f, 0f);
        right.rectTransform.anchoredPosition = new Vector2(66f, 0f);
        Image knob = NewArtImage("Knob", art, RoundedSprites.Circle(), new Vector2(52f, 52f));
        knob.color = color;
        return time =>
        {
            // Push left, back, push right, back: a held push at each side.
            float s = Mathf.Sin(time * 3.2f);
            float push = Mathf.Sign(s) * Mathf.SmoothStep(0f, 1f, Mathf.Abs(s) * 1.4f);
            knob.rectTransform.anchoredPosition = new Vector2(push * 26f, 0f);
            left.color = new Color(color.r, color.g, color.b, push < -0.5f ? 1f : 0.3f);
            right.color = new Color(color.r, color.g, color.b, push > 0.5f ? 1f : 0.3f);
        };
    }

    /// <summary>A round button with its name, pressed every second (sinks, brightens, sends out a ring).</summary>
    private System.Action<float> BuildButtonArt(RectTransform art, Color color, string buttonName)
    {
        Image wave = NewArtImage("Wave", art, RoundedSprites.Circle(0.1f), new Vector2(84f, 84f));
        Image face = NewArtImage("Button", art, RoundedSprites.Circle(), new Vector2(84f, 84f));
        TMP_Text name = CreateText("Name", hudFont, 40f, Vector2.zero, FontStyles.Bold);
        name.rectTransform.SetParent(face.rectTransform, false);
        name.rectTransform.anchorMin = Vector2.zero;
        name.rectTransform.anchorMax = Vector2.one;
        name.rectTransform.offsetMin = new Vector2(8f, 8f);
        name.rectTransform.offsetMax = new Vector2(-8f, -8f);
        name.rectTransform.anchoredPosition = Vector2.zero;
        name.fontSizeMin = 14f;
        name.text = buttonName;
        name.color = dark;
        return time =>
        {
            float cycle = Mathf.Repeat(time, 1.1f);
            bool down = cycle > 0.55f && cycle < 0.75f;
            face.rectTransform.localScale = Vector3.one * (down ? 0.86f : 1f);
            face.color = down ? Color.Lerp(color, Color.white, 0.35f) : color;
            float w = Mathf.Clamp01((cycle - 0.55f) / 0.5f);
            wave.rectTransform.localScale = Vector3.one * (1f + w * 0.7f);
            wave.color = new Color(color.r, color.g, color.b, cycle > 0.55f ? (1f - w) * 0.8f : 0f);
        };
    }

    private static Image NewArtImage(string name, RectTransform parent, Sprite sprite, Vector2 size)
    {
        Image image = new GameObject(name, typeof(RectTransform), typeof(Image)).GetComponent<Image>();
        image.rectTransform.SetParent(parent, false);
        image.rectTransform.sizeDelta = size;
        image.sprite = sprite;
        image.preserveAspect = true;
        image.raycastTarget = false;
        return image;
    }

    /// <summary>The palette's text color (light), e.g. for stats that should read neutral.</summary>
    public Color LightColor => light;

    private sealed class ViewChip
    {
        public TMP_Text text;
        public float alpha, pop;
        public string lastText;
    }
    private readonly System.Collections.Generic.Dictionary<int, ViewChip> viewChips =
        new System.Collections.Generic.Dictionary<int, ViewChip>();

    /// <summary>
    /// A small, faint line in the bottom-right corner of a player's view (e.g. "Y · Cámara"), shown while
    /// <paramref name="show"/>. When its text changes it pops and is fully opaque for a moment. Call every frame.
    /// </summary>
    public void SetViewChip(int id, bool show, string text, Camera camera, float opacity = 0.6f)
    {
        if (overlay == null) return;
        if (!viewChips.TryGetValue(id, out ViewChip chip))
        {
            if (!show) return;
            chip = new ViewChip { text = CreateText($"View Chip {id + 1}", hudFont, 30f, Vector2.zero, FontStyles.Normal) };
            RectTransform rect = chip.text.rectTransform;
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(1f, 0f);
            rect.sizeDelta = new Vector2(460f, 44f);
            chip.text.alignment = TextAlignmentOptions.BottomRight;
            viewChips[id] = chip;
        }
        if (show && chip.lastText != null && chip.lastText != text) chip.pop = 1f;
        if (show) chip.lastText = text;
        chip.alpha = Mathf.MoveTowards(chip.alpha, show ? 1f : 0f, Time.unscaledDeltaTime * 4f);
        chip.pop = Mathf.Max(0f, chip.pop - Time.unscaledDeltaTime * 0.8f);
        bool visible = chip.alpha > 0.001f;
        if (chip.text.gameObject.activeSelf != visible) chip.text.gameObject.SetActive(visible);
        if (!visible) return;

        Vector2 screen = camera != null
            ? (Vector2)camera.ViewportToScreenPoint(new Vector3(0.975f, 0.035f, 1f))
            : new Vector2(Screen.width * 0.975f, Screen.height * 0.035f);
        Camera canvasCamera = hudCanvas != null && hudCanvas.renderMode != RenderMode.ScreenSpaceOverlay ? hudCanvas.worldCamera : null;
        if (RectTransformUtility.ScreenPointToLocalPointInRectangle(overlay, screen, canvasCamera, out Vector2 local))
            chip.text.rectTransform.anchoredPosition = AboveCornerLogo(local, chip.text.preferredWidth);
        if (chip.text.text != text) chip.text.text = text;
        chip.text.color = new Color(light.r, light.g, light.b, chip.alpha * Mathf.Lerp(opacity, 1f, Mathf.Clamp01(chip.pop * 1.5f)));
        // A quick bump in the first quarter second after a change.
        chip.text.rectTransform.localScale = Vector3.one * (1f + 0.2f * Mathf.Sin(Mathf.Clamp01((1f - chip.pop) * 4f) * Mathf.PI));
    }

    private readonly Vector3[] logoCorners = new Vector3[4];

    /// <summary>
    /// A bottom-right anchored text at <paramref name="point"/> (overlay space), moved up above the corner logo when
    /// they would overlap.
    /// </summary>
    private Vector2 AboveCornerLogo(Vector2 point, float width)
    {
        if (cornerLogo == null || !cornerLogo.IsShowing) return point;
        var rect = (RectTransform)cornerLogo.transform;
        rect.GetWorldCorners(logoCorners);
        Vector2 min = overlay.InverseTransformPoint(logoCorners[0]);
        Vector2 max = overlay.InverseTransformPoint(logoCorners[2]);
        const float gap = 12f;
        bool overlapsX = point.x - width < max.x && point.x > min.x;
        bool overlapsY = point.y < max.y + gap && point.y + 44f > min.y;
        return overlapsX && overlapsY ? new Vector2(point.x, max.y + gap) : point;
    }

    /// <summary>Hides every view hint at once (e.g. when the match ends).</summary>
    public void HideViewHints()
    {
        foreach (ViewHint hint in viewHints.Values)
        {
            hint.alpha = 0f;
            hint.root.gameObject.SetActive(false);
        }
    }

    private TMP_Text cornerStat;
    private Coroutine cornerRoutine;

    /// <summary>
    /// A small stat in the bottom-left corner (e.g. the ball's speed after a hit): pops in, stays a moment and fades.
    /// Rich text is fine. A new one replaces the one showing.
    /// </summary>
    public void CornerStat(string text, Color color, float seconds = 2.5f)
    {
        if (overlay == null || string.IsNullOrEmpty(text)) return;
        if (cornerStat == null)
        {
            cornerStat = CreateText("Corner Stat", hudFont, 40f, Vector2.zero, FontStyles.Bold);
            RectTransform rect = cornerStat.rectTransform;
            rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.zero;
            rect.sizeDelta = new Vector2(420f, 90f);
            rect.anchoredPosition = new Vector2(40f, 34f);
            cornerStat.alignment = TextAlignmentOptions.BottomLeft;
            cornerStat.lineSpacing = -12f;
        }
        cornerStat.text = text;
        cornerStat.color = color;
        cornerStat.gameObject.SetActive(true);
        Restart(ref cornerRoutine, CornerStatRoutine(seconds));
    }

    private IEnumerator CornerStatRoutine(float seconds)
    {
        RectTransform rect = cornerStat.rectTransform;
        yield return Ease.Tween(0.25f, t =>
        {
            rect.localScale = Vector3.one * Mathf.LerpUnclamped(0.6f, 1f, t);
            cornerStat.alpha = Mathf.Clamp01(t * 2f);
        }, Ease.OutBack);
        float end = Time.unscaledTime + seconds;
        while (Time.unscaledTime < end) yield return null;
        yield return Ease.Tween(0.4f, t => cornerStat.alpha = 1f - t, x => x);
        cornerStat.gameObject.SetActive(false);
        cornerRoutine = null;
    }

    /// <summary>
    /// A short word that pops on the screen (always visible, first or third person): over <paramref name="worldPosition"/>
    /// as <paramref name="camera"/> sees it, kept inside that camera's part of the screen (its split-screen view), so
    /// in first person, where the racket is at the edge of the view, it still shows near the middle.
    /// </summary>
    public void PopOnScreen(string text, Color color, Camera camera, Vector3 worldPosition, float size = 96f)
    {
        if (overlay == null || string.IsNullOrEmpty(text) || host == null || !host.isActiveAndEnabled) return;
        Vector3 viewport = camera != null ? camera.WorldToViewportPoint(worldPosition) : new Vector3(0.5f, 0.5f, 1f);
        if (viewport.z <= 0f) viewport = new Vector3(0.5f, 0.45f, 1f);
        viewport.x = Mathf.Clamp(viewport.x, 0.25f, 0.75f);
        viewport.y = Mathf.Clamp(viewport.y, 0.35f, 0.72f);
        Vector2 screen = camera != null ? (Vector2)camera.ViewportToScreenPoint(viewport)
            : new Vector2(viewport.x * Screen.width, viewport.y * Screen.height);
        Camera canvasCamera = hudCanvas != null && hudCanvas.renderMode != RenderMode.ScreenSpaceOverlay ? hudCanvas.worldCamera : null;
        if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(overlay, screen, canvasCamera, out Vector2 local)) return;

        TMP_Text pop = null;
        foreach (TMP_Text candidate in screenPops)
            if (candidate != null && !candidate.gameObject.activeSelf) { pop = candidate; break; }
        if (pop == null)
        {
            pop = CreateText("Screen Pop", hudFont, size, Vector2.zero, FontStyles.Bold | FontStyles.UpperCase);
            pop.rectTransform.anchorMin = pop.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            pop.rectTransform.sizeDelta = new Vector2(700f, size * 1.4f);
            screenPops.Add(pop);
        }
        pop.gameObject.SetActive(true);
        pop.text = text;
        pop.fontSizeMax = size;
        pop.color = color;
        RectTransform rect = pop.rectTransform;
        // Local point is from the overlay's pivot (its middle); anchors are in the middle too.
        Vector2 start = local;
        float tilt = Random.Range(-12f, 12f);
        host.StartCoroutine(Ease.Tween(0.75f, t =>
        {
            float pop01 = t < 0.25f ? Ease.OutBack(t / 0.25f) : 1f;
            float fade = t > 0.6f ? 1f - (t - 0.6f) / 0.4f : 1f;
            rect.anchoredPosition = start + new Vector2(0f, 70f * Ease.OutCubic(t));
            rect.localScale = Vector3.one * Mathf.Max(0.01f, pop01 * Mathf.Lerp(0.9f, 1f, fade));
            rect.localRotation = Quaternion.Euler(0f, 0f, tilt * (1f - t * 0.5f));
            pop.alpha = fade;
            if (t >= 1f) pop.gameObject.SetActive(false);
        }, x => x));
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

    /// <summary>Labels that also get a soft dark shadow (underlay) once their outline is applied.</summary>
    private readonly System.Collections.Generic.HashSet<TMP_Text> shadowed = new System.Collections.Generic.HashSet<TMP_Text>();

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
        pendingOutlines.RemoveAll(entry => entry.label == label);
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
            if (shadowed.Contains(label))
            {
                // Soft dark shadow under the outline, so bright or dark colors both read over the court.
                Material material = label.fontMaterial;
                material.EnableKeyword(ShaderUtilities.Keyword_Underlay);
                material.SetColor(ShaderUtilities.ID_UnderlayColor, new Color(dark.r, dark.g, dark.b, 0.7f));
                material.SetFloat(ShaderUtilities.ID_UnderlayOffsetX, 0.6f);
                material.SetFloat(ShaderUtilities.ID_UnderlayOffsetY, -0.6f);
                material.SetFloat(ShaderUtilities.ID_UnderlayDilate, 0.4f);
                material.SetFloat(ShaderUtilities.ID_UnderlaySoftness, 0.35f);
            }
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
