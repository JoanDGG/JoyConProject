using TMPro;
using UnityEngine;

/// <summary>
/// Tennis version of <see cref="MinigamePolishDirector"/>. The base class handles the menu flow
/// (music, start callout, pause, result, rumble on sync); this adds the tennis moments: hits,
/// bounces, the net, serves, points, rallies, match point, racket swooshes and the ball shadow.
/// </summary>
[RequireComponent(typeof(TennisMinigame))]
public sealed class TennisPolishDirector : MinigamePolishDirector
{
    [Header("Tennis")]
    [Tooltip("Rally length (hits) that gets the bigger crowd reaction.")]
    [SerializeField, Min(1)] private int bigRallyHits = 5;

    [Header("World pop-ups")]
    [Tooltip("\"+1\" (and why: out, net...) pops up in the world where each point ends, in the winner's color.")]
    [SerializeField] private bool pointPopups = true;
    [Tooltip("Big hits (power 0-1 at least this) pop a word at the racket. 1 = never.")]
    [SerializeField, Range(0f, 1f)] private float bigHitPopupPower = 0.75f;
    [SerializeField] private string[] bigHitWords = { "Â¡Zas!", "Â¡Boom!", "Â¡Potente!", "Â¡Toma!" };
    [Tooltip("Big-hit words pop on the hitter's screen (visible in first person too) instead of in the world at the racket.")]
    [SerializeField] private bool bigHitOnScreen = true;
    [Header("Ball speed")]
    [Tooltip("After each player hit, the ball's speed shows small in the bottom-left corner.")]
    [SerializeField] private bool showHitSpeed = true;
    [Tooltip("{0} = speed. Rich text is fine.")]
    [SerializeField] private string hitSpeedFormat = "<size=55%><alpha=#B0>VELOCIDAD</size><alpha=#FF>\n{0} <size=60%>km/h</size>";
    [Tooltip("km/h shown per unit/second of ball speed (3.6 = the court is in real meters). Raise it to make shots " +
             "read faster than they move.")]
    [SerializeField, Min(0.1f)] private float speedToKmh = 6f;
    [Tooltip("Show who serves: an arrow over their head and a ring at their feet (TennisServeIndicator).")]
    [SerializeField] private bool serveIndicator = true;
    [Tooltip("A ring on the court under the ball, wider the higher it flies (TennisBallMarker).")]
    [SerializeField] private bool ballMarker = true;
    [Tooltip("Arrows and \"STICK\" on the court in front of each player until they have moved a little (TennisMoveHint).")]
    [SerializeField] private bool moveHint = true;
    [Tooltip("The move hint also shows on each player's screen (a capsule with \"STICK\" and arrows, low in the middle " +
             "of their view), so it is seen in first person too.")]
    [SerializeField] private bool moveHintOnScreen = false;
    [Tooltip("A small line in the bottom-right corner of each player's view says which button switches the camera and " +
             "the view in use (it pops when they switch). {0} = button, {1} = view name.")]
    [SerializeField] private bool cameraHint = false;
    [SerializeField] private string cameraHintFormat = "<b>{0}</b>  Cámara · {1}";
    [SerializeField] private string firstPersonName = "1ª persona";
    [SerializeField] private string thirdPersonName = "3ª persona";
    [SerializeField] private string moveHintLabel = "Stick";
    [Tooltip("Height of the on-screen move hint in the player's view (0 = bottom, 1 = top).")]
    [SerializeField, Range(0f, 1f)] private float moveHintScreenHeight = 0.2f;
    [Header("Intro tips")]
    [Tooltip("At the start of each match, each player sees small animated tips in the middle of their view (the stick " +
             "moving, the camera button being pressed) that fade out on their own.")]
    [SerializeField] private bool introTips = true;
    [SerializeField, Min(0.5f)] private float introTipsSeconds = 5f;
    [Tooltip("Fade a player's intro tips out as soon as they start playing: when they move (Intro Hide After Meters) " +
             "or the serve is hit, so they don't cover the game. Off = they always stay their full time.")]
    [SerializeField] private bool introHideOnPlay = true;
    [SerializeField, Min(0.05f)] private float introHideAfterMeters = 0.6f;
    [SerializeField] private string introMoveLabel = "Muévete";
    [SerializeField] private string introCameraLabel = "Cámara";
    [Tooltip("\"Último punto\" / \"Punto de oro\" in the palette's Primary color (off = Accent).")]
    [SerializeField] private bool overtimeInPrimary = true;

    private TennisMinigame tennis;
    private bool matchPointAnnounced;

    private TennisMinigame Tennis => tennis != null ? tennis : tennis = GetComponent<TennisMinigame>();

    protected override TMP_Text ScoreLabel => base.ScoreLabel != null ? base.ScoreLabel : Tennis.ScoreLabel;
    protected override TMP_Text TimerLabel => base.TimerLabel != null ? base.TimerLabel : Tennis.RemainingTimeLabel;
    protected override TMP_Text StatusLabel => base.StatusLabel != null ? base.StatusLabel : Tennis.StatusLabel;

    protected override void Awake()
    {
        base.Awake();
        if (ScoreLabel != null && WorldPopups.Font == null) WorldPopups.Font = ScoreLabel.font;
        if (serveIndicator && !TryGetComponent(out TennisServeIndicator _)) gameObject.AddComponent<TennisServeIndicator>();
        if (ballMarker && !TryGetComponent(out TennisBallMarker _)) gameObject.AddComponent<TennisBallMarker>();
        if (moveHint)
        {
            if (!TryGetComponent(out moveHints)) moveHints = gameObject.AddComponent<TennisMoveHint>();
            moveHints.ColorOf = index => Tennis.IsVersus ? PlayerRoster.ColorOf(index) : Accent;
        }
    }

    protected override void OnEnable()
    {
        base.OnEnable();
        Tennis.ServeReady += HandleServeReady;
        Tennis.OvertimeStarted += HandleOvertime;
        Tennis.PlayerHitBall += HandlePlayerHit;
        Tennis.OpponentHitBall += HandleOpponentHit;
        Tennis.BallBounced += HandleBounce;
        Tennis.BallHitNet += HandleNet;
        Tennis.ServeLaunched += HandleServe;
        Tennis.PointScored += HandlePoint;
    }

    protected override void OnDisable()
    {
        base.OnDisable();
        Tennis.ServeReady -= HandleServeReady;
        Tennis.OvertimeStarted -= HandleOvertime;
        Tennis.PlayerHitBall -= HandlePlayerHit;
        Tennis.OpponentHitBall -= HandleOpponentHit;
        Tennis.BallBounced -= HandleBounce;
        Tennis.BallHitNet -= HandleNet;
        Tennis.ServeLaunched -= HandleServe;
        Tennis.PointScored -= HandlePoint;
    }

    protected override void Update()
    {
        base.Update();
        bool running = Menu == null || Menu.IsMatchRunning;
        if (running && InMatch && Tennis.IsBallInPlay)
            Audio.TrackSwing(Tennis.PlayerRacketSpeed, Tennis.PlayerRacketPosition);
        Vfx.UpdateShadow(Tennis.Ball, InMatch && Tennis.IsBallInPlay, SurfaceY());
        UpdateScoreboard();
        UpdateMoveHints();
        if (introHideOnPlay && moveHints != null)
            for (int side = 0; side < 2; side++)
                foreach (int index in Tennis.PlayersOnSide(side))
                    if (Hud.HasIntroTips(index) && moveHints.MovedDistance(index) >= introHideAfterMeters)
                        Hud.EndIntroTips(index);
        UpdateCameraHints();
    }

    private float introTipsUntil;

    /// <summary>Intro Tips: each player's animated "move with the stick" and "camera button" tips.</summary>
    private void ShowIntroTips()
    {
        introTipsUntil = 0f;
        if (!introTips) return;
        var tips = new System.Collections.Generic.List<MinigameHud.IntroTip>(2);
        for (int side = 0; side < 2; side++)
            foreach (int index in Tennis.PlayersOnSide(side))
            {
                tips.Clear();
                if (moveHint) tips.Add(new MinigameHud.IntroTip(introMoveLabel));
                Transform root = Tennis.PlayerRootOf(index);
                PlayerCameraView view = root != null ? root.GetComponentInChildren<PlayerCameraView>() : null;
                if (view != null && view.AllowsToggle) tips.Add(new MinigameHud.IntroTip(introCameraLabel, view.ToggleButtonLabel));
                if (tips.Count == 0) continue;
                Color color = Tennis.IsVersus ? PlayerRoster.ColorOf(index) : Accent;
                Hud.ShowIntroTips(index, CameraOf(index), color, introTipsSeconds, tips.ToArray());
                introTipsUntil = Time.unscaledTime + introTipsSeconds + 1f;
            }
    }

    /// <summary>The camera-switch line on each player's view (Camera Hint).</summary>
    private void UpdateCameraHints()
    {
        if (!cameraHint) return;
        for (int side = 0; side < 2; side++)
            foreach (int index in Tennis.PlayersOnSide(side))
            {
                Transform root = Tennis.PlayerRootOf(index);
                PlayerCameraView view = root != null ? root.GetComponentInChildren<PlayerCameraView>() : null;
                bool show = InMatch && view != null && view.CanToggleNow;
                string text = null;
                if (show)
                {
                    string viewName = view.CurrentView == PlayerCameraView.View.FirstPerson ? firstPersonName : thirdPersonName;
                    try { text = string.Format(cameraHintFormat, view.ToggleButtonLabel, viewName); }
                    catch (System.FormatException) { text = cameraHintFormat; }
                }
                Hud.SetViewChip(index, show, text, show ? CameraOf(index) : null);
            }
    }

    /// <summary>The on-screen "STICK" hint for each player who has not moved yet this match (see TennisMoveHint).</summary>
    private void UpdateMoveHints()
    {
        if (moveHints == null || !moveHintOnScreen) return;
        for (int side = 0; side < 2; side++)
            foreach (int index in Tennis.PlayersOnSide(side))
            {
                // After the intro tips, so the two don't show at once.
                bool show = InMatch && moveHints.IsHinting(index) && Time.unscaledTime >= introTipsUntil;
                Color color = Tennis.IsVersus ? PlayerRoster.ColorOf(index) : Accent;
                Hud.SetViewHint(index, show, moveHintLabel, color, show ? CameraOf(index) : null, moveHintScreenHeight);
            }
    }

    /// <summary>The scoreboard (MinigameHud > Scoreboard): one row per side, its color, name, points and the serve.</summary>
    private void UpdateScoreboard()
    {
        HudScoreboard board = Hud.UseScoreboard();
        if (board == null) return;
        bool versus = Tennis.IsVersus;
        for (int side = 0; side < 2; side++)
        {
            string name = versus ? Tennis.SideLabel(side) : Tennis.SideName(side);
            Color color = versus ? Tennis.SideColor(side) : side == 0 ? Accent : Opponent;
            int points = side == 0 ? Tennis.PlayerPoints : Tennis.OpponentPoints;
            board.SetRow(side, name, color, points, InMatch && Tennis.ServingSide == side);
        }
        board.Update(Time.unscaledDeltaTime);
    }

    private TennisMoveHint moveHints;

    protected override void OnMatchStarted()
    {
        if (moveHints != null) moveHints.ResetLearning();
        matchPointAnnounced = false;
        base.OnMatchStarted();
        ShowIntroTips();
    }

    private void HandleServe(Vector3 position)
    {
        if (introHideOnPlay) Hud.EndIntroTips();
        // Real tennis crowds hush when play starts.
        Audio.HushCheers();
        Audio.SetAmbience(Audio.ambienceRallyVolume);
        Hud.SetRally(0);
    }

    /// <summary>The camera of whoever made the last hit (their split-screen view), or the main camera.</summary>
    private Camera HitterCamera() => CameraOf(Tennis.LastHitterIndex);

    /// <summary>A player's own camera (their split-screen view), or the main camera.</summary>
    private Camera CameraOf(int playerIndex)
    {
        Transform root = Tennis.PlayerRootOf(playerIndex);
        PlayerRig rig = root != null ? root.GetComponent<PlayerRig>() : null;
        if (rig != null && rig.OwnCamera != null) return rig.OwnCamera;
        return Camera.main;
    }

    /// <summary>A buzz in the server's racket hand: it's their turn.</summary>
    /// <summary>The clock ran out and the match plays on: announce it.</summary>
    private void HandleOvertime(string text)
    {
        if (string.IsNullOrEmpty(text)) return;
        Hud.Callout(text, null, overtimeInPrimary ? Primary : PointTextColor(Accent));
        if (Effects) Hud.Flash(Accent, 0.25f);
        RumbleBoth(0.3f, 0.45f, 0.2f);
    }

    private void HandleServeReady(int server)
    {
        JoyConCylinderMover hand = Tennis.RacketHandOf(server);
        if (hand == null && !Tennis.IsVersus) hand = RightController != null ? RightController : LeftController;
        Rumble(hand, 0.25f, 0.35f, 0.12f);
    }

    private void HandlePlayerHit(Vector3 contact, Vector3 direction, float power)
    {
        if (showHitSpeed && InMatch)
        {
            int kmh = Mathf.RoundToInt(Tennis.BallVelocity.magnitude * speedToKmh);
            string text;
            try { text = string.Format(hitSpeedFormat, kmh); }
            catch (System.FormatException) { text = kmh + " km/h"; }
            Hud.CornerStat(text, Hud.LightColor);
        }
        if (Effects && power >= bigHitPopupPower && bigHitWords != null && bigHitWords.Length > 0)
        {
            Color color = Tennis.IsVersus ? PlayerRoster.ColorOf(Tennis.LastHitterIndex) : Accent;
            string word = bigHitWords[Random.Range(0, bigHitWords.Length)];
            // On the hitter's screen (seen in first person too), or in the world at the racket.
            if (bigHitOnScreen) Hud.PopOnScreen(word, color, HitterCamera(), contact);
            else WorldPopups.Show(word, contact + Vector3.up * 0.4f, color, 0.35f, 0.7f);
        }
        if (Tennis.IsVersus)
            // Rumble in the hitter's hand; only player 1's hits shake the main camera.
            HitFeedback(contact, direction, power, Tennis.LastHitHand, shakeCamera: Tennis.LastHitterIndex == 0);
        else
            HitFeedback(contact, direction, power, rightHand: !Tennis.LastHitByLeftHand);
        OnRallyHit();
    }

    private void HandleOpponentHit(Vector3 contact, Vector3 direction)
    {
        Audio.PlayHit(contact, 0.6f, byPlayer: false);
        if (Effects) Vfx.HitSparks(contact, direction, 0.35f);
        OnRallyHit();
    }

    private void OnRallyHit()
    {
        int hits = Tennis.RallyHits;
        Hud.SetRally(hits);
        // A long rally gets the crowd murmuring back in.
        if (hits >= bigRallyHits)
            Audio.SetAmbience(Mathf.Lerp(Audio.ambienceRallyVolume, Audio.ambienceBetweenPointsVolume,
                Mathf.InverseLerp(bigRallyHits, bigRallyHits * 2f, hits)));
        if (hits > 0 && hits % 10 == 0)
            Hud.Callout($"¡Rally x{hits}!", null, Accent, 0.6f);
    }

    /// <summary>A shot died in the net: a soft thud, and a light buzz when it was the player's shot.</summary>
    private void HandleNet(Vector3 position, bool byPlayer)
    {
        Audio.PlayBounce(position, 0.35f);
        if (Tennis.IsVersus) Rumble(Tennis.LastHitHand, 0.2f, 0.05f, 0.08f);
        else if (byPlayer) Rumble(Tennis.LastHitByLeftHand ? LeftController : RightController, 0.2f, 0.05f, 0.08f);
    }

    private void HandleBounce(Vector3 position, bool onPlayerSide)
    {
        float strength = Mathf.InverseLerp(1f, 8f, Mathf.Abs(Tennis.BallVelocity.y));
        Audio.PlayBounce(position, strength);
        if (Effects) Vfx.Bounce(position, SurfaceY(), strength);
        if (Tennis.IsVersus)
            foreach (JoyConCylinderMover hand in Tennis.RacketHandsOfSide(onPlayerSide ? 0 : 1))
                Rumble(hand, 0.15f * strength, 0.05f, 0.04f);
        else if (onPlayerSide) Rumble(LeftController, 0.15f * strength, 0.05f, 0.04f);
    }

    private void HandlePoint(bool playerWon, int rallyHits)
    {
        PointPopup(playerWon ? 0 : 1);
        if (Tennis.IsVersus)
        {
            HandleVersusPoint(playerWon ? 0 : 1, rallyHits);
            return;
        }
        bool bigRally = rallyHits >= bigRallyHits;
        bool matchOver = Tennis.PlayerPoints >= Tennis.PointsToWin || Tennis.OpponentPoints >= Tennis.PointsToWin;
        string callout = matchOver ? null : playerWon ? "¡Punto!" : "Punto rival";
        string subline = playerWon && bigRally ? $"Rally de {rallyHits} golpes" : null;
        PointFeedback(playerWon, bigRally, callout, subline);

        if (!matchOver && Tennis.IsMatchPoint && !matchPointAnnounced)
        {
            matchPointAnnounced = true;
            bool playerHasMatchPoint = Tennis.PlayerPoints == Tennis.PointsToWin - 1;
            Audio.Cheer(Audio.matchPointCheers, 0.7f, 1.6f);
            Hud.Callout("Punto de partido", playerHasMatchPoint ? "¡Un punto más para ganar!" : "¡No te rindas!",
                PointTextColor(playerHasMatchPoint ? Accent : Opponent), 1.2f);
        }
    }

    /// <summary>
    /// Versus (1 against 1 or teams): both sides are "the player", so every point is cheered in the
    /// winning side's color (the player's or the team's). <paramref name="winner"/> is the side: 0 near, 1 far.
    /// </summary>
    private void HandleVersusPoint(int winner, int rallyHits)
    {
        bool bigRally = rallyHits >= bigRallyHits;
        bool matchOver = Tennis.PlayerPoints >= Tennis.PointsToWin || Tennis.OpponentPoints >= Tennis.PointsToWin;
        Color color = Tennis.SideColor(winner);
        Hud.SetRally(0);
        Hud.HideTransient();
        Hud.PunchScore(color);
        Audio.SetAmbience(Audio.ambienceBetweenPointsVolume);
        Audio.Cheer(bigRally ? Audio.bigRallyCheers : Audio.playerPointCheers, 1f, bigRally ? 1.4f : 1f);
        if (Effects) Hud.Flash(color, 0.25f);
        if (!matchOver)
            Hud.Callout($"¡Punto para {Tennis.SideLabel(winner)}!", bigRally ? $"Rally de {rallyHits} golpes" : null, PointTextColor(color));
        foreach (JoyConCylinderMover hand in Tennis.RacketHandsOfSide(winner))
            Rumble(hand, 0.35f, 0.25f, 0.15f);

        if (!matchOver && Tennis.IsMatchPoint && !matchPointAnnounced)
        {
            matchPointAnnounced = true;
            bool tied = Tennis.PlayerPoints == Tennis.OpponentPoints;
            int leader = Tennis.PlayerPoints > Tennis.OpponentPoints ? 0 : 1;
            Audio.Cheer(Audio.matchPointCheers, 0.7f, 1.6f);
            Hud.Callout("Punto de partido", tied ? "¡Los dos están a un punto!" : $"{Tennis.SideLabel(leader)} está a un punto",
                PointTextColor(tied ? Accent : Tennis.SideColor(leader)), 1.2f);
        }
    }

    /// <summary>\"+1\" where the point ended, in the winner's color, with why under it.</summary>
    private void PointPopup(int winner)
    {
        if (!pointPopups || Tennis.Ball == null) return;
        Vector3 at = Tennis.Ball.position;
        at.y = Mathf.Max(at.y, Tennis.BallGroundY) + 0.9f;
        Color color = Tennis.IsVersus ? Tennis.SideColor(winner) : winner == 0 ? Accent : Opponent;
        string why = Tennis.LastPointReasonText;
        if (string.IsNullOrEmpty(why)) why = Tennis.IsVersus ? Tennis.SideLabel(winner) : winner == 0 ? "" : Tennis.SideLabel(1);
        WorldPopups.Show("+1", at, PointTextColor(color), 0.7f, 1.4f, why);
        if (Effects) Vfx.HitSparks(at, Vector3.up, 0.9f);
    }

    private float SurfaceY()
    {
        Transform ball = Tennis.Ball;
        if (ball == null) return 0f;
        float radius = 0.5f * Mathf.Max(ball.lossyScale.x, Mathf.Max(ball.lossyScale.y, ball.lossyScale.z));
        return Tennis.BallGroundY - radius;
    }
}
