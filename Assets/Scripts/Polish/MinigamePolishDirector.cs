using TMPro;
using UnityEngine;
using UnityEngine.Serialization;

/// <summary>
/// Game-feel layer shared by every minigame. Listens to <see cref="MinigameStartMenu"/> events and
/// answers each one with music, crowd reactions, HUD motion, flashes, confetti, camera shake and
/// Joy-Con rumble. Gameplay code knows nothing about it, so it can be removed without touching the game.
/// <para>
/// Works as is on any <see cref="MinigameBehaviour"/>. For gameplay moments (a hit, a goal, a
/// combo), subclass it, subscribe to your minigame's events in <see cref="OnEnable"/>, and answer
/// them with the protected helpers (<see cref="HitFeedback"/>, <see cref="PointFeedback"/>,
/// <see cref="Celebrate"/>, <see cref="RumbleBoth"/>, ...). See TennisPolishDirector for an example.
/// </para>
/// </summary>
[DisallowMultipleComponent]
public class MinigamePolishDirector : MonoBehaviour
{
    [Header("Palette (themes can replace it)")]
    [FormerlySerializedAs("ballAccent")]
    [SerializeField] private Color accent = new Color(0.78f, 0.93f, 0.17f, 1f);
    [FormerlySerializedAs("courtBlue")]
    [SerializeField] private Color primary = new Color(0.2f, 0.4f, 0.6f, 1f);
    [Tooltip("Point texts (\"¡Punto!\", \"Punto rival\", \"Punto de partido\", \"+1\"...) in the Primary color, with a dark " +
             "outline. Off = the scorer's color (Accent, Opponent, or the side's in versus).")]
    [SerializeField] private bool pointTextsInPrimary = true;
    [FormerlySerializedAs("lineWhite")]
    [SerializeField] private Color text = new Color(0.97f, 0.97f, 0.92f, 1f);
    [FormerlySerializedAs("navy")]
    [SerializeField] private Color dark = new Color(0.04f, 0.08f, 0.18f, 1f);
    [FormerlySerializedAs("opponentRed")]
    [SerializeField] private Color opponent = new Color(1f, 0.38f, 0.32f, 1f);

    [Header("Systems")]
    [SerializeField] private MinigameAudio audioSettings = new MinigameAudio();
    [SerializeField] private MinigameVfx vfx = new MinigameVfx();
    [SerializeField] private MinigameHud hud = new MinigameHud();

    [Header("HUD labels to animate (optional)")]
    [Tooltip("Score text: pops on every point.")]
    [SerializeField] private TMP_Text scoreLabel;
    [Tooltip("Timer text: turns red and ticks in the final seconds.")]
    [SerializeField] private TMP_Text timerLabel;
    [Tooltip("Status line: slides in whenever its text changes.")]
    [SerializeField] private TMP_Text statusLabel;

    [Header("Callouts")]
    [SerializeField] private string startCallout = "¡A jugar!";
    [Tooltip("Line under the start callout. {0} = points to win. Used only when the minigame has a points target.")]
    [SerializeField] private string startCalloutTarget = "Primero a {0} puntos";

    [Header("Camera")]
    [SerializeField] private bool cameraShake = true;
    [Tooltip("Shake trauma for a soft hit and a full-power hit (0-1). The shake scales with trauma squared.")]
    [SerializeField] private Vector2 hitTrauma = new Vector2(0.22f, 0.45f);
    [Tooltip("Field-of-view kick on a full-power hit (degrees).")]
    [SerializeField, Min(0f)] private float hitFovKick = 1.2f;

    [Header("Joy-Con rumble")]
    [SerializeField] private bool rumble = true;
    [Tooltip("Rumble strength on a full-power hit (0-0.8).")]
    [SerializeField, Range(0f, 0.8f)] private float hitRumble = 0.65f;
    [SerializeField, Min(0.01f)] private float hitRumbleDuration = 0.09f;

    [Header("Crowd animation")]
    [Tooltip("How much the stands jump while the crowd cheers.")]
    [SerializeField, Range(0f, 2f)] private float crowdExcitementScale = 1f;

    private static readonly int CrowdExcitementId = Shader.PropertyToID("_CrowdExcitement");

    private CameraShake shake;
    private Camera cachedCamera;
    private float crowdExcitement;

    /// <summary>Music, crowd and SFX clips. Themes swap clips here before the match starts.</summary>
    public MinigameAudio AudioSettings => audioSettings;

    protected MinigameBehaviour Minigame { get; private set; }
    protected MinigameStartMenu Menu { get; private set; }
    protected JoyConCylinderMover LeftController { get; private set; }
    protected JoyConCylinderMover RightController { get; private set; }
    /// <summary>True from match start until it ends or the player leaves it.</summary>
    protected bool InMatch { get; private set; }

    protected MinigameAudio Audio => audioSettings;
    protected MinigameVfx Vfx => vfx;
    protected MinigameHud Hud => hud;

    protected Color Accent => accent;
    protected Color Primary => primary;
    /// <summary>The color for a point text: Primary (Point Texts In Primary), or <paramref name="usual"/>.</summary>
    protected Color PointTextColor(Color usual) => pointTextsInPrimary ? primary : usual;
    protected Color TextColor => text;
    protected Color Dark => dark;
    protected Color Opponent => opponent;

    /// <summary>Labels the HUD layer styles and animates. Override to take them from your minigame.</summary>
    protected virtual TMP_Text ScoreLabel => scoreLabel;
    protected virtual TMP_Text TimerLabel => timerLabel;
    protected virtual TMP_Text StatusLabel => statusLabel;

    /// <summary>Visual effects (particles, flashes, shake) are on in the player's settings.</summary>
    protected static bool Effects => GameFeelSettings.EffectsEnabled;

    /// <summary>Overrides palette colours (null keeps the current one). Takes effect for systems built afterwards, so call it before Awake (themes do).</summary>
    public void SetPalette(Color? accent = null, Color? primary = null, Color? text = null, Color? dark = null, Color? opponent = null)
    {
        if (accent.HasValue) this.accent = accent.Value;
        if (primary.HasValue) this.primary = primary.Value;
        if (text.HasValue) this.text = text.Value;
        if (dark.HasValue) this.dark = dark.Value;
        if (opponent.HasValue) this.opponent = opponent.Value;
    }

    // ---- Unity messages (call base when overriding) ----

    protected virtual void Awake()
    {
        FindParts();

        // Each system is built on its own, so one failure can't silence the others.
        try { audioSettings.Build(transform); }
        catch (System.Exception exception) { Debug.LogException(exception, this); }

        try { vfx.Build(transform, accent, text, primary, new[] { accent, text, primary, opponent }); }
        catch (System.Exception exception) { Debug.LogException(exception, this); }

        try
        {
            TMP_Text fontSource = ScoreLabel != null ? ScoreLabel : Menu != null ? Menu.TitleLabel : null;
            hud.Build(this, FindRootCanvas(), fontSource != null ? fontSource.font : null, dark, text, accent);
            hud.StyleHudLabels(ScoreLabel, TimerLabel, StatusLabel, Menu != null ? Menu.TitleLabel : null);
        }
        catch (System.Exception exception) { Debug.LogException(exception, this); }
    }

    protected virtual void OnEnable()
    {
        FindParts();
        ResponsiveCanvas.LayoutChanged += HandleLayoutChanged;
        if (Menu == null) return;
        Menu.MatchStarted += HandleMatchStarted;
        Menu.MatchEnded += HandleMatchEnded;
        Menu.Paused += HandlePaused;
        Menu.Resumed += HandleResumed;
        Menu.ReturnedToMenu += HandleReturnedToMenu;
        Menu.ControllersSynced += HandleControllersSynced;
    }

    protected virtual void OnDisable()
    {
        ResponsiveCanvas.LayoutChanged -= HandleLayoutChanged;
        if (Menu != null)
        {
            Menu.MatchStarted -= HandleMatchStarted;
            Menu.MatchEnded -= HandleMatchEnded;
            Menu.Paused -= HandlePaused;
            Menu.Resumed -= HandleResumed;
            Menu.ReturnedToMenu -= HandleReturnedToMenu;
            Menu.ControllersSynced -= HandleControllersSynced;
        }
        Shader.SetGlobalFloat(CrowdExcitementId, 0f);
    }

    protected virtual void Start()
    {
        audioSettings.PlayMusic(audioSettings.menuMusic);
        audioSettings.SetAmbience(audioSettings.ambienceMenuVolume);
    }

    protected virtual void Update()
    {
        float dt = Time.unscaledDeltaTime;
        audioSettings.Tick(dt);

        hud.ApplyPendingOutlines();
        hud.UpdateStatus();
        if (Menu != null)
        {
            if (hud.UpdateCountdown(Menu.RemainingSeconds, InMatch))
                audioSettings.PlayTick(Menu.RemainingSeconds <= 3f);
            hud.UpdateTimerBadge(Menu.RemainingSeconds, Menu.MatchDuration, InMatch);
            hud.AnimateMenu(Menu.PromptLabel, !InMatch);
        }

        float target = audioSettings.CheerLevel * crowdExcitementScale;
        crowdExcitement = Mathf.Lerp(crowdExcitement, target, 1f - Mathf.Exp(-4f * dt));
        Shader.SetGlobalFloat(CrowdExcitementId, crowdExcitement);
    }

    // ---- Menu flow (override to change; call base to keep the default feel) ----

    protected virtual void OnMatchStarted()
    {
        audioSettings.PlayMusic(audioSettings.matchMusic);
        audioSettings.SetAmbience(audioSettings.ambienceBetweenPointsVolume);
        audioSettings.Cheer(audioSettings.matchStartCheers, 0.8f, 0.8f);
        int target = Minigame != null ? Minigame.PointsToWin : 0;
        hud.Callout(startCallout, target > 0 ? SafeFormat(startCalloutTarget, target) : null, accent);
        if (Effects) hud.Flash(text, 0.2f);
        audioSettings.PlayUiWhoosh();
        RumbleBoth(0.3f, 0.3f, 0.12f);
        EnsureShake();
    }

    /// <summary>The result panel shows the outcome and score, so this only adds sound, light and rumble.</summary>
    protected virtual void OnMatchEnded(MatchOutcome outcome, int playerScore, int opponentScore)
    {
        hud.HideForResults();
        audioSettings.SetAmbience(audioSettings.ambienceBetweenPointsVolume);
        switch (outcome)
        {
            case MatchOutcome.Victory:
                Celebrate(1f);
                break;
            case MatchOutcome.Defeat:
                audioSettings.Cheer(audioSettings.defeatCrowd, 0.6f, 1.5f);
                break;
            case MatchOutcome.Draw:
                audioSettings.Cheer(audioSettings.playerPointCheers, 0.8f, 1.2f);
                break;
            default:
                // Score attack: celebrate whatever the player got.
                Celebrate(0.8f);
                break;
        }
    }

    protected virtual void OnPaused()
    {
        audioSettings.SetPaused(true);
        hud.HideTransient();
    }

    protected virtual void OnResumed() => audioSettings.SetPaused(false);

    protected virtual void OnReturnedToMenu()
    {
        audioSettings.SetPaused(false);
        audioSettings.PlayMusic(audioSettings.menuMusic);
        audioSettings.SetAmbience(audioSettings.ambienceMenuVolume);
        hud.HideTransient();
        audioSettings.PlayUiWhoosh();
    }

    /// <summary>Both controllers just finished syncing: a buzz in each hand confirms it.</summary>
    protected virtual void OnControllersSynced()
    {
        audioSettings.PlayUiWhoosh();
        RumbleBoth(0.35f, 0.3f, 0.15f);
    }

    private void HandleMatchStarted() { InMatch = true; OnMatchStarted(); }
    private void HandleMatchEnded(int player, int rival)
    {
        InMatch = false;
        OnMatchEnded(Menu != null ? Menu.LastOutcome : MatchOutcome.Finished, player, rival);
    }
    private void HandlePaused() => OnPaused();
    private void HandleResumed() => OnResumed();
    private void HandleReturnedToMenu() { InMatch = false; OnReturnedToMenu(); }
    private void HandleControllersSynced() => OnControllersSynced();

    private void HandleLayoutChanged(ResponsiveCanvas canvas, ResponsiveCanvas.Orientation orientation)
    {
        if (canvas != null && canvas.transform.IsChildOf(transform))
            hud.RefreshLayout();
    }

    // ---- Feedback helpers for gameplay events ----

    /// <summary>
    /// The player struck something (ball, enemy, target): hit sound, sparks, camera shake and a rumble
    /// in the hand that struck. <paramref name="power"/> goes from 0 (soft) to 1 (full power).
    /// </summary>
    protected void HitFeedback(Vector3 contact, Vector3 direction, float power, bool rightHand = true) =>
        HitFeedback(contact, direction, power, rightHand ? RightController : LeftController, shakeCamera: true);

    /// <summary>
    /// Same as above for any player's hand (e.g. player 2 in a versus game). <paramref name="shakeCamera"/>
    /// shakes the main camera (player 1's): leave it off for other players' hits.
    /// </summary>
    protected void HitFeedback(Vector3 contact, Vector3 direction, float power, JoyConCylinderMover hand, bool shakeCamera)
    {
        power = Mathf.Clamp01(power);
        audioSettings.PlayHit(contact, power, byPlayer: true);
        if (Effects) vfx.HitSparks(contact, direction, power);
        if (shakeCamera && cameraShake && Effects && EnsureShake())
        {
            shake.AddTrauma(Mathf.Lerp(hitTrauma.x, hitTrauma.y, power));
            shake.KickFov(hitFovKick * power);
        }
        if (rumble && hand != null)
            hand.Rumble(hitRumble * Mathf.Lerp(0.6f, 1f, power), hitRumble * 0.8f * power,
                hitRumbleDuration * Mathf.Lerp(0.8f, 1.4f, power));
    }

    /// <summary>
    /// Someone scored: score pop, flash, crowd reaction and an optional callout (null hides it).
    /// <paramref name="big"/> picks the bigger crowd reaction for special points.
    /// </summary>
    protected void PointFeedback(bool playerScored, bool big = false, string callout = null, string subline = null)
    {
        hud.SetRally(0);
        hud.HideTransient();
        hud.PunchScore(playerScored ? accent : opponent);
        audioSettings.SetAmbience(audioSettings.ambienceBetweenPointsVolume);
        if (playerScored)
        {
            audioSettings.Cheer(big ? audioSettings.bigRallyCheers : audioSettings.playerPointCheers, 1f, big ? 1.4f : 1f);
            if (Effects) hud.Flash(accent);
            if (callout != null) hud.Callout(callout, subline, PointTextColor(accent));
            RumbleBoth(0.35f, 0.25f, 0.15f);
            if (cameraShake && Effects && EnsureShake()) shake.AddTrauma(0.3f);
        }
        else
        {
            audioSettings.Cheer(audioSettings.opponentPointCheers, 0.55f, 0.7f);
            if (Effects) hud.Flash(opponent, 0.2f);
            if (callout != null) hud.Callout(callout, subline, PointTextColor(opponent), 0.8f);
        }
    }

    /// <summary>Big win moment: victory cheers, flash, confetti, rumble and shake. <paramref name="strength"/> 0-1.</summary>
    protected void Celebrate(float strength = 1f)
    {
        strength = Mathf.Clamp01(strength);
        audioSettings.Cheer(audioSettings.victoryCheers, strength, 2.5f * strength);
        if (Effects) hud.Flash(accent, 0.5f * strength, 0.35f);
        Confetti();
        RumbleBoth(0.5f * strength, 0.4f * strength, 0.35f);
        if (cameraShake && Effects && EnsureShake()) shake.AddTrauma(0.4f * strength);
    }

    /// <summary>Confetti in front of the camera.</summary>
    protected void Confetti()
    {
        if (!Effects) return;
        Camera camera = GetCamera();
        if (camera == null) return;
        Transform view = camera.transform;
        Vector3 forward = Vector3.ProjectOnPlane(view.forward, Vector3.up).normalized;
        if (forward.sqrMagnitude < 0.01f) forward = Vector3.forward;
        vfx.Confetti(view.position + forward * 3.5f + Vector3.down * 1.2f, Vector3.up);
    }

    /// <summary>Adds camera shake (0-1), if shake and effects are on.</summary>
    protected void Shake(float trauma)
    {
        if (cameraShake && Effects && EnsureShake()) shake.AddTrauma(trauma);
    }

    /// <summary>Rumbles one controller, if rumble is on.</summary>
    protected void Rumble(JoyConCylinderMover controller, float low, float high, float duration)
    {
        if (rumble && controller != null) controller.Rumble(low, high, duration);
    }

    protected void RumbleBoth(float low, float high, float duration)
    {
        Rumble(LeftController, low, high, duration);
        Rumble(RightController, low, high, duration);
    }

    protected bool EnsureShake()
    {
        if (shake != null) return true;
        shake = CameraShake.For(GetCamera());
        return shake != null;
    }

    protected Camera GetCamera()
    {
        if (cachedCamera == null || !cachedCamera.isActiveAndEnabled)
            cachedCamera = Camera.main;
        return cachedCamera;
    }

    // ---- Internals ----

    private void FindParts()
    {
        if (Minigame == null) Minigame = GetComponent<MinigameBehaviour>();
        if (Menu == null) Menu = GetComponent<MinigameStartMenu>();
        if (LeftController != null && RightController != null) return;
        foreach (JoyConCylinderMover controller in GetComponentsInChildren<JoyConCylinderMover>(true))
        {
            if (controller.IsLeftController) LeftController = controller;
            else RightController = controller;
        }
    }

    /// <summary>The HUD's canvas. Read from the hierarchy, because Graphic.canvas is null while the HUD is hidden.</summary>
    private Canvas FindRootCanvas()
    {
        TMP_Text anchor = ScoreLabel != null ? ScoreLabel : Menu != null ? Menu.TitleLabel : null;
        Canvas found = anchor != null ? anchor.GetComponentInParent<Canvas>(true) : null;
        if (found == null)
            found = GetComponentInChildren<Canvas>(true);
        return found != null ? found.rootCanvas : null;
    }

    private static string SafeFormat(string format, object value)
    {
        if (string.IsNullOrEmpty(format)) return null;
        try { return string.Format(format, value); }
        catch (System.FormatException) { return format; }
    }
}
