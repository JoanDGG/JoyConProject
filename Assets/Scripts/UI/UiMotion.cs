using UnityEngine;

/// <summary>
/// Simple UI animation for any RectTransform, set up in the Inspector:
/// <list type="bullet">
/// <item><b>Entrance</b>: comes in from an offset, scale, rotation and/or transparent, after a delay
/// (when enabled, or when a menu calls <see cref="Play"/> / <see cref="PlayAll"/>).</item>
/// <item><b>Idle</b>: keeps floating, swaying, breathing and/or blinking afterwards.</item>
/// <item><b>Punch</b>: a springy scale kick on demand (<see cref="Punch"/>), e.g. when a button is pressed.</item>
/// </list>
/// It moves the object around where it was placed in the editor. Don't put it on an object whose
/// position another script sets every frame (the main menu's cards or the strip's content).
/// Plays in unscaled time, so it keeps going while a game is paused.
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(RectTransform))]
public sealed class UiMotion : MonoBehaviour
{
    public enum Ease { Linear, OutCubic, OutQuint, OutBack, OutElastic }

    [Header("Entrance")]
    [Tooltip("Play the entrance every time the object is enabled.")]
    [SerializeField] private bool playOnEnable = true;
    [Tooltip("Starts this far from its place (pixels of the 1920x1080 layout).")]
    [SerializeField] private Vector2 fromOffset;
    [Tooltip("Starts at this scale (1 = no change).")]
    [SerializeField] private float fromScale = 1f;
    [Tooltip("Starts turned this many degrees.")]
    [SerializeField] private float fromRotation;
    [SerializeField] private bool fadeIn = true;
    [SerializeField, Min(0f)] private float delay;
    [SerializeField, Min(0f)] private float duration = 0.45f;
    [SerializeField] private Ease ease = Ease.OutCubic;

    [Header("Idle (0 = off)")]
    [Tooltip("Floats this many pixels around its place.")]
    [SerializeField] private Vector2 floatAmplitude;
    [Tooltip("Float cycles per second.")]
    [SerializeField, Min(0f)] private float floatSpeed = 0.4f;
    [Tooltip("Rocks this many degrees each way.")]
    [SerializeField] private float swayDegrees;
    [SerializeField, Min(0f)] private float swaySpeed = 0.3f;
    [Tooltip("Breathes: grows and shrinks by this fraction (0.03 = 3%).")]
    [SerializeField] private float breatheScale;
    [SerializeField, Min(0f)] private float breatheSpeed = 0.5f;
    [Tooltip("Blinks down to this transparency (1 = no blinking).")]
    [SerializeField, Range(0f, 1f)] private float blinkMinAlpha = 1f;
    [SerializeField, Min(0f)] private float blinkSpeed = 0.6f;
    [Tooltip("Each object starts its idle motion at a different point, so a group doesn't move in step.")]
    [SerializeField] private bool randomPhase = true;

    [Header("Punch")]
    [Tooltip("How fast a punch settles.")]
    [SerializeField, Min(0.1f)] private float punchDamping = 7f;

    private const float TwoPi = Mathf.PI * 2f;

    private RectTransform rect;
    private CanvasGroup group;
    private bool captured;
    private Vector2 restPosition;
    private Vector3 restScale;
    private Quaternion restRotation;
    private float startTime = float.NegativeInfinity;
    private float phase;
    private float punchStart;
    private float punchAmount;

    /// <summary>The entrance (and its delay) has finished.</summary>
    public bool EntranceDone => Time.unscaledTime >= startTime + delay + duration;

    private void OnEnable()
    {
        Capture();
        if (playOnEnable) Play();
        Apply();
    }

    private void OnDisable()
    {
        if (!captured) return;
        rect.anchoredPosition = restPosition;
        rect.localScale = restScale;
        rect.localRotation = restRotation;
        punchAmount = 0f;
    }

    private void LateUpdate() => Apply();

    /// <summary>Plays the entrance from the start.</summary>
    public void Play()
    {
        Capture();
        startTime = Time.unscaledTime;
        Apply();
    }

    /// <summary>Skips the entrance: the object shows at its place.</summary>
    public void Finish()
    {
        startTime = float.NegativeInfinity;
        if (captured) Apply();
    }

    /// <summary>A springy scale kick: 0.15 = grows 15% and settles back.</summary>
    public void Punch(float amount)
    {
        Capture();
        punchStart = Time.unscaledTime;
        punchAmount = amount;
    }

    /// <summary>Plays the entrance of every active <see cref="UiMotion"/> under <paramref name="root"/>.</summary>
    public static void PlayAll(Component root)
    {
        if (root == null) return;
        foreach (UiMotion motion in root.GetComponentsInChildren<UiMotion>()) motion.Play();
    }

    private void Capture()
    {
        if (captured) return;
        captured = true;
        rect = (RectTransform)transform;
        restPosition = rect.anchoredPosition;
        restScale = rect.localScale;
        restRotation = rect.localRotation;
        group = GetComponent<CanvasGroup>();
        if (group == null && (fadeIn || blinkMinAlpha < 1f)) group = gameObject.AddComponent<CanvasGroup>();
        phase = randomPhase ? Random.value * 100f : 0f;
    }

    private void Apply()
    {
        if (!captured) return;
        float now = Time.unscaledTime;
        float t = duration <= 0f ? (now >= startTime + delay ? 1f : 0f) : Mathf.Clamp01((now - startTime - delay) / duration);
        float e = Evaluate(ease, t);

        Vector2 position = restPosition + fromOffset * (1f - e);
        float scale = Mathf.LerpUnclamped(fromScale, 1f, e);
        float rotation = fromRotation * (1f - e);

        float time = now + phase;
        if (floatAmplitude != Vector2.zero)
            position += new Vector2(floatAmplitude.x * Mathf.Sin(TwoPi * floatSpeed * time * 0.77f),
                                    floatAmplitude.y * Mathf.Sin(TwoPi * floatSpeed * time));
        if (swayDegrees != 0f) rotation += swayDegrees * Mathf.Sin(TwoPi * swaySpeed * time);
        if (breatheScale != 0f) scale *= 1f + breatheScale * Mathf.Sin(TwoPi * breatheSpeed * time);
        if (punchAmount != 0f)
        {
            float since = now - punchStart;
            float decay = Mathf.Exp(-punchDamping * since);
            if (decay < 0.01f) punchAmount = 0f;
            else scale *= 1f + punchAmount * decay * Mathf.Cos(since * 22f);
        }

        rect.anchoredPosition = position;
        rect.localScale = restScale * scale;
        rect.localRotation = restRotation * Quaternion.Euler(0f, 0f, rotation);

        if (group != null && (fadeIn || blinkMinAlpha < 1f))
        {
            float alpha = fadeIn ? Mathf.SmoothStep(0f, 1f, t) : 1f;
            if (blinkMinAlpha < 1f && t >= 1f)
                alpha *= Mathf.Lerp(blinkMinAlpha, 1f, 0.5f + 0.5f * Mathf.Cos(TwoPi * blinkSpeed * (now - startTime - delay - duration)));
            group.alpha = alpha;
        }
    }

    public static float Evaluate(Ease ease, float t)
    {
        t = Mathf.Clamp01(t);
        switch (ease)
        {
            case Ease.OutCubic: return 1f - Mathf.Pow(1f - t, 3f);
            case Ease.OutQuint: return 1f - Mathf.Pow(1f - t, 5f);
            case Ease.OutBack:
            {
                const float c1 = 1.70158f, c3 = c1 + 1f;
                float u = t - 1f;
                return 1f + c3 * u * u * u + c1 * u * u;
            }
            case Ease.OutElastic:
                if (t <= 0f || t >= 1f) return t;
                return Mathf.Pow(2f, -10f * t) * Mathf.Sin((t * 10f - 0.75f) * (TwoPi / 3f)) + 1f;
            default: return t;
        }
    }

#if UNITY_EDITOR
    /// <summary>Editor builder: sets the entrance.</summary>
    public UiMotion EditorEntrance(Vector2 offset, float scale, float rotationDegrees, bool fade, float delaySeconds,
        float durationSeconds, Ease easing)
    {
        fromOffset = offset;
        fromScale = scale;
        fromRotation = rotationDegrees;
        fadeIn = fade;
        delay = delaySeconds;
        duration = durationSeconds;
        ease = easing;
        return this;
    }

    /// <summary>Editor builder: sets the idle motion.</summary>
    public UiMotion EditorIdle(Vector2 floatPixels, float floatCycles, float sway, float swayCycles, float breathe,
        float breatheCycles, float blinkAlpha = 1f, float blinkCycles = 0.6f)
    {
        floatAmplitude = floatPixels;
        floatSpeed = floatCycles;
        swayDegrees = sway;
        swaySpeed = swayCycles;
        breatheScale = breathe;
        breatheSpeed = breatheCycles;
        blinkMinAlpha = blinkAlpha;
        blinkSpeed = blinkCycles;
        return this;
    }
#endif
}
