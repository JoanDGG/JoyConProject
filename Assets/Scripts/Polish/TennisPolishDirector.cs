using UnityEngine;

/// <summary>
/// Game-feel layer for the tennis match. Listens to <see cref="TennisMinigame"/> and
/// <see cref="TennisStartMenu"/> events and answers each one with sound, particles, UI motion,
/// camera shake, Joy-Con rumble and crowd reactions. Gameplay code knows nothing about it, so it
/// can be removed or disabled without touching the match.
/// </summary>
[RequireComponent(typeof(TennisMinigame))]
public sealed class TennisPolishDirector : MonoBehaviour
{
    [Header("Palette (from the court, ball and stand colors)")]
    [SerializeField] private Color ballAccent = new Color(0.78f, 0.93f, 0.17f, 1f);
    [SerializeField] private Color courtBlue = new Color(0.2f, 0.4f, 0.6f, 1f);
    [SerializeField] private Color lineWhite = new Color(0.97f, 0.97f, 0.92f, 1f);
    [SerializeField] private Color navy = new Color(0.04f, 0.08f, 0.18f, 1f);
    [SerializeField] private Color opponentRed = new Color(1f, 0.38f, 0.32f, 1f);

    [Header("Systems")]
    [SerializeField] private TennisAudio audioSettings = new TennisAudio();
    [SerializeField] private TennisVfx vfx = new TennisVfx();
    [SerializeField] private TennisHudFx hud = new TennisHudFx();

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
    [SerializeField, Min(1)] private int bigRallyHits = 5;

    private static readonly int CrowdExcitementId = Shader.PropertyToID("_CrowdExcitement");

    private TennisMinigame tennis;
    private TennisStartMenu menu;
    private JoyConCylinderMover leftController;
    private JoyConCylinderMover rightController;
    private CameraShake shake;
    private Camera cachedCamera;
    private float crowdExcitement;
    private bool matchPointAnnounced;
    private bool inMatch;

    private void Awake()
    {
        tennis = GetComponent<TennisMinigame>();
        menu = GetComponent<TennisStartMenu>();
        foreach (JoyConCylinderMover controller in GetComponentsInChildren<JoyConCylinderMover>(true))
        {
            if (controller.IsLeftController) leftController = controller;
            else rightController = controller;
        }

        // Each system is built on its own, so one failure can't silence the others.
        try { audioSettings.Build(transform); }
        catch (System.Exception exception) { Debug.LogException(exception, this); }

        try
        {
            vfx.Build(transform, ballAccent, lineWhite, courtBlue,
                new[] { ballAccent, lineWhite, courtBlue, opponentRed });
        }
        catch (System.Exception exception) { Debug.LogException(exception, this); }

        try
        {
            Canvas canvas = FindRootCanvas();
            TMPro.TMP_FontAsset font = tennis.ScoreLabel != null ? tennis.ScoreLabel.font : null;
            hud.Build(this, canvas, font, navy, lineWhite, ballAccent);
            hud.StyleHudLabels(tennis.ScoreLabel, tennis.RemainingTimeLabel, tennis.StatusLabel,
                menu != null ? menu.TitleLabel : null);
        }
        catch (System.Exception exception) { Debug.LogException(exception, this); }
    }

    /// <summary>The HUD's canvas. Read from the hierarchy, because Graphic.canvas is null while the HUD is hidden.</summary>
    private Canvas FindRootCanvas()
    {
        Transform start = tennis.ScoreLabel != null ? tennis.ScoreLabel.transform : null;
        Canvas found = start != null ? start.GetComponentInParent<Canvas>(true) : null;
        if (found == null)
            found = GetComponentInChildren<Canvas>(true);
        return found != null ? found.rootCanvas : null;
    }

    private void OnEnable()
    {
        if (tennis == null) tennis = GetComponent<TennisMinigame>();
        if (menu == null) menu = GetComponent<TennisStartMenu>();
        tennis.PlayerHitBall += HandlePlayerHit;
        tennis.OpponentHitBall += HandleOpponentHit;
        tennis.BallBounced += HandleBounce;
        tennis.BallHitNet += HandleNet;
        tennis.ServeLaunched += HandleServe;
        tennis.PointScored += HandlePoint;
        if (menu != null)
        {
            menu.MatchStarted += HandleMatchStarted;
            menu.MatchEnded += HandleMatchEnded;
            menu.Paused += HandlePaused;
            menu.Resumed += HandleResumed;
            menu.ReturnedToMenu += HandleReturnedToMenu;
            menu.ControllersSynced += HandleControllersSynced;
        }
    }

    private void OnDisable()
    {
        tennis.PlayerHitBall -= HandlePlayerHit;
        tennis.OpponentHitBall -= HandleOpponentHit;
        tennis.BallBounced -= HandleBounce;
        tennis.BallHitNet -= HandleNet;
        tennis.ServeLaunched -= HandleServe;
        tennis.PointScored -= HandlePoint;
        if (menu != null)
        {
            menu.MatchStarted -= HandleMatchStarted;
            menu.MatchEnded -= HandleMatchEnded;
            menu.Paused -= HandlePaused;
            menu.Resumed -= HandleResumed;
            menu.ReturnedToMenu -= HandleReturnedToMenu;
            menu.ControllersSynced -= HandleControllersSynced;
        }
        Shader.SetGlobalFloat(CrowdExcitementId, 0f);
    }

    private void Start()
    {
        audioSettings.PlayMusic(audioSettings.menuMusic);
        audioSettings.SetAmbience(audioSettings.ambienceMenuVolume);
    }

    private void Update()
    {
        float dt = Time.unscaledDeltaTime;
        audioSettings.Tick(dt);

        bool running = menu == null || menu.IsMatchRunning;
        if (running && inMatch && tennis.IsBallInPlay)
            audioSettings.TrackSwing(tennis.PlayerRacketSpeed, rightController != null ? rightController.transform.position : transform.position);

        Transform ball = tennis.Ball;
        float surfaceY = SurfaceY();
        vfx.UpdateShadow(ball, inMatch && tennis.IsBallInPlay, surfaceY);

        hud.ApplyPendingOutlines();
        hud.UpdateStatus();
        if (menu != null)
        {
            if (hud.UpdateCountdown(menu.RemainingSeconds, inMatch))
                audioSettings.PlayTick(menu.RemainingSeconds <= 3f);
            hud.AnimateMenu(menu.PromptLabel, !inMatch);
        }

        float target = audioSettings.CheerLevel * crowdExcitementScale;
        crowdExcitement = Mathf.Lerp(crowdExcitement, target, 1f - Mathf.Exp(-4f * dt));
        Shader.SetGlobalFloat(CrowdExcitementId, crowdExcitement);
    }

    // ---- Match flow ----

    private void HandleMatchStarted()
    {
        inMatch = true;
        matchPointAnnounced = false;
        audioSettings.PlayMusic(audioSettings.matchMusic);
        audioSettings.SetAmbience(audioSettings.ambienceBetweenPointsVolume);
        audioSettings.Cheer(audioSettings.matchStartCheers, 0.8f, 0.8f);
        hud.Callout("¡A jugar!", $"Primero a {tennis.PointsToWin} puntos", ballAccent);
        if (Effects) hud.Flash(lineWhite, 0.2f);
        audioSettings.PlayUiWhoosh();
        RumbleBoth(0.3f, 0.3f, 0.12f);
        EnsureShake();
    }

    private void HandleServe(Vector3 position)
    {
        // Real tennis crowds hush when play starts.
        audioSettings.HushCheers();
        audioSettings.SetAmbience(audioSettings.ambienceRallyVolume);
        hud.SetRally(0);
    }

    private void HandlePlayerHit(Vector3 contact, Vector3 direction, float power)
    {
        audioSettings.PlayHit(contact, power, byPlayer: true);
        if (Effects) vfx.HitSparks(contact, direction, power);
        if (cameraShake && Effects && EnsureShake())
        {
            shake.AddTrauma(Mathf.Lerp(hitTrauma.x, hitTrauma.y, power));
            shake.KickFov(hitFovKick * power);
        }
        if (rumble && rightController != null)
            rightController.Rumble(hitRumble * Mathf.Lerp(0.6f, 1f, power), hitRumble * 0.8f * power,
                hitRumbleDuration * Mathf.Lerp(0.8f, 1.4f, power));
        OnRallyHit();
    }

    private void HandleOpponentHit(Vector3 contact, Vector3 direction)
    {
        audioSettings.PlayHit(contact, 0.6f, byPlayer: false);
        if (Effects) vfx.HitSparks(contact, direction, 0.35f);
        OnRallyHit();
    }

    private void OnRallyHit()
    {
        int hits = tennis.RallyHits;
        hud.SetRally(hits);
        // A long rally gets the crowd murmuring back in.
        if (hits >= bigRallyHits)
            audioSettings.SetAmbience(Mathf.Lerp(audioSettings.ambienceRallyVolume,
                audioSettings.ambienceBetweenPointsVolume, Mathf.InverseLerp(bigRallyHits, bigRallyHits * 2f, hits)));
        if (hits > 0 && hits % 10 == 0)
            hud.Callout($"¡Rally x{hits}!", null, ballAccent, 0.6f);
    }

    /// <summary>A shot died in the net: a soft thud, and a light buzz when it was the player's shot.</summary>
    private void HandleNet(Vector3 position, bool byPlayer)
    {
        audioSettings.PlayBounce(position, 0.35f);
        if (rumble && byPlayer && rightController != null)
            rightController.Rumble(0.2f, 0.05f, 0.08f);
    }

    private void HandleBounce(Vector3 position, bool onPlayerSide)
    {
        float strength = Mathf.InverseLerp(1f, 8f, Mathf.Abs(tennis.BallVelocity.y));
        audioSettings.PlayBounce(position, strength);
        if (Effects) vfx.Bounce(position, SurfaceY(), strength);
        if (rumble && onPlayerSide && leftController != null)
            leftController.Rumble(0.15f * strength, 0.05f, 0.04f);
    }

    private void HandlePoint(bool playerWon, int rallyHits)
    {
        hud.SetRally(0);
        hud.HideTransient();
        hud.PunchScore(playerWon ? ballAccent : opponentRed);
        audioSettings.SetAmbience(audioSettings.ambienceBetweenPointsVolume);

        bool bigRally = rallyHits >= bigRallyHits;
        bool matchOver = tennis.PlayerPoints >= tennis.PointsToWin || tennis.OpponentPoints >= tennis.PointsToWin;
        if (playerWon)
        {
            audioSettings.Cheer(bigRally ? audioSettings.bigRallyCheers : audioSettings.playerPointCheers,
                1f, bigRally ? 1.4f : 1f);
            if (Effects) hud.Flash(ballAccent);
            if (!matchOver)
                hud.Callout("¡Punto!", bigRally ? $"Rally de {rallyHits} golpes" : null, ballAccent);
            RumbleBoth(0.35f, 0.25f, 0.15f);
            if (cameraShake && Effects && EnsureShake()) shake.AddTrauma(0.3f);
        }
        else
        {
            audioSettings.Cheer(audioSettings.opponentPointCheers, 0.55f, 0.7f);
            if (Effects) hud.Flash(opponentRed, 0.2f);
            if (!matchOver)
                hud.Callout("Punto rival", null, opponentRed, 0.8f);
        }

        if (!matchOver && tennis.IsMatchPoint && !matchPointAnnounced)
        {
            matchPointAnnounced = true;
            bool playerHasMatchPoint = tennis.PlayerPoints == tennis.PointsToWin - 1;
            audioSettings.Cheer(audioSettings.matchPointCheers, 0.7f, 1.6f);
            hud.Callout("Punto de partido", playerHasMatchPoint ? "¡Un punto más para ganar!" : "¡No te rindas!",
                playerHasMatchPoint ? ballAccent : opponentRed, 1.2f);
        }
    }

    // The result panel shows the outcome and score (texts set on TennisStartMenu), so no callout here.
    private void HandleMatchEnded(int playerPoints, int opponentPoints)
    {
        inMatch = false;
        hud.HideTransient();
        audioSettings.SetAmbience(audioSettings.ambienceBetweenPointsVolume);
        if (playerPoints > opponentPoints)
        {
            audioSettings.Cheer(audioSettings.victoryCheers, 1f, 2.5f);
            if (Effects) hud.Flash(ballAccent, 0.5f, 0.35f);
            ConfettiBurst();
            RumbleBoth(0.5f, 0.4f, 0.35f);
            if (cameraShake && Effects && EnsureShake()) shake.AddTrauma(0.4f);
        }
        else if (playerPoints < opponentPoints)
        {
            audioSettings.Cheer(audioSettings.defeatCrowd, 0.6f, 1.5f);
        }
        else
        {
            audioSettings.Cheer(audioSettings.playerPointCheers, 0.8f, 1.2f);
        }
    }

    private void HandlePaused()
    {
        audioSettings.SetPaused(true);
        hud.HideTransient();
    }

    private void HandleResumed() => audioSettings.SetPaused(false);

    private void HandleReturnedToMenu()
    {
        inMatch = false;
        audioSettings.SetPaused(false);
        audioSettings.PlayMusic(audioSettings.menuMusic);
        audioSettings.SetAmbience(audioSettings.ambienceMenuVolume);
        hud.HideTransient();
        audioSettings.PlayUiWhoosh();
    }

    /// <summary>Both Joy-Cons just finished syncing: a buzz in each hand confirms it.</summary>
    private void HandleControllersSynced()
    {
        audioSettings.PlayUiWhoosh();
        RumbleBoth(0.35f, 0.3f, 0.15f);
    }

    // ---- Helpers ----

    /// <summary>Visual effects (particles, flashes, shake) are on in the player's settings.</summary>
    private static bool Effects => GameFeelSettings.EffectsEnabled;

    private void ConfettiBurst()
    {
        if (!Effects) return;
        Camera camera = GetCamera();
        if (camera == null) return;
        Transform view = camera.transform;
        Vector3 forward = Vector3.ProjectOnPlane(view.forward, Vector3.up).normalized;
        if (forward.sqrMagnitude < 0.01f) forward = Vector3.forward;
        vfx.Confetti(view.position + forward * 3.5f + Vector3.down * 1.2f, Vector3.up);
    }

    private void RumbleBoth(float low, float high, float duration)
    {
        if (!rumble) return;
        if (leftController != null) leftController.Rumble(low, high, duration);
        if (rightController != null) rightController.Rumble(low, high, duration);
    }

    private bool EnsureShake()
    {
        if (shake != null) return true;
        Camera camera = GetCamera();
        shake = CameraShake.For(camera);
        return shake != null;
    }

    private Camera GetCamera()
    {
        if (cachedCamera == null || !cachedCamera.isActiveAndEnabled)
            cachedCamera = Camera.main;
        return cachedCamera;
    }

    private float SurfaceY()
    {
        Transform ball = tennis.Ball;
        if (ball == null) return 0f;
        float radius = 0.5f * Mathf.Max(ball.lossyScale.x, Mathf.Max(ball.lossyScale.y, ball.lossyScale.z));
        return tennis.BallGroundY - radius;
    }
}
