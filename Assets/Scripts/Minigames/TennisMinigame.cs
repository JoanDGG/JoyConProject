using UnityEngine;
using TMPro;

/// <summary>
/// Arcade tennis rally. Place the ball and racket anchors in the prefab, then assign them here.
/// The ball is simulated in a court-aligned X/Z plane so the minigame needs no physics setup.
/// </summary>
public sealed class TennisMinigame : MinigameBehaviour
{
    [System.Serializable]
    private sealed class RacketHitArea
    {
        public bool enabled = true;
        [Tooltip("Position offset from the racket point, in local coordinates.")]
        public Vector3 localOffset;
        [Tooltip("Local axis pointing out from this side of the racket.")]
        public Vector3 frontLocalAxis = Vector3.up;
        [Tooltip("Half-size of the oriented collision box, in meters.")]
        public Vector3 halfExtents = new Vector3(0.45f, 0.55f, 0.15f);
        [Tooltip("Scales the outgoing ball velocity for this racket face. 1 is normal power, 1.2 is 20% more, 0.8 is 20% less.")]
        [Min(0f)] public float shotPowerMultiplier = 1f;
    }

    [Header("Scene references")]
    [SerializeField] private Transform player;
    [SerializeField] private Transform opponent;
    [SerializeField] private Transform ball;
    [SerializeField] private Transform playerRacketPoint;
    [SerializeField] private Transform opponentRacketPoint;

    /// <summary>Which of the player's hands hold a racket.</summary>
    public enum RacketHands { Right, Left, Both }

    [Header("Racket hands")]
    [Tooltip("Default hands that hold a racket. Players can change it in the waiting menu; their choice is remembered.")]
    [SerializeField] private RacketHands racketHands = RacketHands.Right;
    [Tooltip("Optional contact point on the left hand. Empty: one is created at runtime on the left controller, " +
             "at the same offset the right racket point has on the right controller.")]
    [SerializeField] private Transform leftRacketPoint;

    [Header("Player racket hit areas")]
    [SerializeField] private RacketHitArea forehandHitArea = new RacketHitArea
    {
        frontLocalAxis = Vector3.up,
        halfExtents = new Vector3(0.45f, 0.55f, 0.15f)
    };
    [SerializeField] private RacketHitArea backhandHitArea = new RacketHitArea
    {
        frontLocalAxis = Vector3.down,
        halfExtents = new Vector3(0.45f, 0.55f, 0.15f)
    };

    [Header("Court (world coordinates)")]
    [SerializeField] private float netZ = 0f;
    [SerializeField, Min(1f)] private float halfCourtWidth = 4.1f;
    [SerializeField, Min(1f)] private float nearBaselineZ = -8f;
    [SerializeField, Min(1f)] private float farBaselineZ = 8f;
    [SerializeField] private float ballGroundY = 0.15f;
    [Tooltip("How far past the lines the ball may leave the court area before the point is called.")]
    [SerializeField, Min(0.1f)] private float outMargin = 1.5f;
    [Tooltip("A bounce this close outside a line still counts as in (the ball touched the line).")]
    [SerializeField, Min(0f)] private float lineTolerance = 0.1f;

    [Header("Net")]
    [Tooltip("Who loses the point when their shot hits the net. Off: the ball passes through the net as before.")]
    [SerializeField] private NetRule netRule = NetRule.OpponentOnly;
    [Tooltip("World height of the top of the net (the court's Net object is 1.1 m tall).")]
    [SerializeField, Min(0f)] private float netTopY = 1.1f;

    [Header("Opponent mistakes")]
    [Tooltip("Chance (0-1) that an opponent return is a mistake: long, wide, or into the net when the net rule covers the opponent.")]
    [SerializeField, Range(0f, 1f)] private float opponentErrorChance = 0.1f;
    [Tooltip("Extra mistake chance per hit in the current rally, so long rallies end sooner.")]
    [SerializeField, Range(0f, 0.2f)] private float opponentErrorPerRallyHit = 0.015f;
    [SerializeField, Range(0f, 1f)] private float maxOpponentErrorChance = 0.35f;

    [Header("Point messages")]
    [SerializeField] private string netByPlayerText = "Red: punto para el rival";
    [SerializeField] private string netByOpponentText = "¡Red! Punto para ti";
    [SerializeField] private string outByPlayerText = "Fuera: punto para el rival";
    [SerializeField] private string outByOpponentText = "¡Fuera! Punto para ti";
    [SerializeField] private string doubleBounceOnPlayerSideText = "Dos botes: punto para el rival";
    [SerializeField] private string doubleBounceOnOpponentSideText = "Dos botes: punto para ti";
    [SerializeField] private string winnerByPlayerText = "¡Punto para ti!";
    [SerializeField] private string winnerByOpponentText = "Punto para el rival";

    [Header("Player and opponent")]
    [SerializeField, Min(0f)] private float playerSpeed = 6f;
    [SerializeField, Min(0f)] private float opponentSpeed = 4.5f;
    [SerializeField, Min(0.1f)] private float hitRadius = 1.25f;
    [SerializeField, Min(1)] private int pointsToWin = 5;

    [Header("Ball")]
    [SerializeField, Min(0f)] private float gravity = 9.8f;
    [SerializeField, Min(0.1f)] private float serveSpeed = 8f;
    [SerializeField, Min(0f)] private float hitSpeed = 10f;
    [SerializeField, Min(0f)] private float hitLift = 4f;
    [Tooltip("How strongly the racket's contact point changes shot direction and power.")]
    [SerializeField, Range(0f, 1.5f)] private float racketSwingInfluence = 0.65f;
    [Tooltip("How strongly an off-center contact sends the ball sideways.")]
    [SerializeField, Range(0f, 1.5f)] private float racketPlacementInfluence = 0.6f;
    [SerializeField, Min(0.1f)] private float maxRacketSwingSpeed = 8f;
    [SerializeField, Range(0f, 1f)] private float bounceRetention = 0.72f;
    [SerializeField, Min(0f)] private float pointPause = 0.8f;

    [Header("HUD references")]
    [Tooltip("Optional child object that contains the in-game score UI.")]
    [SerializeField] private GameObject hudRoot;
    [SerializeField] private TMP_Text hudTitleLabel;
    [SerializeField] private TMP_Text scoreLabel;
    [SerializeField] private TMP_Text statusLabel;
    [SerializeField] private TMP_Text remainingTimeLabel;

    [Header("HUD text")]
    [SerializeField] private string hudTitle = "TENIS ARCADE";
    [SerializeField] private string playerDisplayName = "Tú";
    [SerializeField] private string opponentDisplayName = "Rival";
    [SerializeField] private string remainingTimePrefix = "Tiempo";

    /// <summary>The player's racket hit the ball: contact position, outgoing direction, shot power 0-1.</summary>
    public event System.Action<Vector3, Vector3, float> PlayerHitBall;
    /// <summary>The opponent hit the ball: contact position, outgoing direction.</summary>
    public event System.Action<Vector3, Vector3> OpponentHitBall;
    /// <summary>The ball touched the court: position, true when it landed on the player's half.</summary>
    public event System.Action<Vector3, bool> BallBounced;
    public enum NetRule { Off, OpponentOnly, BothPlayers }

    /// <summary>A shot hit the net and lost the point: contact position, true when the player hit it.</summary>
    public event System.Action<Vector3, bool> BallHitNet;
    /// <summary>A serve was launched from this position.</summary>
    public event System.Action<Vector3> ServeLaunched;
    /// <summary>A point ended: true when the player won it, and how many hits the rally had.</summary>
    public event System.Action<bool, int> PointScored;

    public int PlayerPoints => playerPoints;
    public int OpponentPoints => opponentPoints;
    public override int PointsToWin => pointsToWin;
    public override bool HasOpponent => true;
    public override int PlayerScore(IMinigameContext minigameContext) => playerPoints;
    public override int OpponentScore => opponentPoints;
    public override bool IsClockPaused => TimerPausedUntilNextServe;
    /// <summary>Hits by either side since the last serve.</summary>
    public int RallyHits { get; private set; }
    /// <summary>True when either side needs one more point to win.</summary>
    public bool IsMatchPoint => Mathf.Max(playerPoints, opponentPoints) == pointsToWin - 1;
    public bool IsBallInPlay => ball != null && !waitingForServe && pointPauseRemaining <= 0f;
    public Transform Ball => ball;
    public Vector3 BallVelocity => ballVelocity;
    public float BallGroundY => ballGroundY;
    /// <summary>Speed of the player's fastest racket this tick (m/s), for swing feedback.</summary>
    public float PlayerRacketSpeed => FastestRacket != null ? FastestRacket.velocity.magnitude : 0f;
    /// <summary>Position of the player's fastest racket this tick, for the swing sound.</summary>
    public Vector3 PlayerRacketPosition => FastestRacket != null && FastestRacket.point != null
        ? FastestRacket.point.position : transform.position;
    /// <summary>True when the player's last hit was made with the left hand.</summary>
    public bool LastHitByLeftHand { get; private set; }
    /// <summary>Which hands hold a racket now.</summary>
    public RacketHands CurrentRacketHands => CurrentRacketHandsLoaded();
    /// <summary>The racket hands changed (menu choice).</summary>
    public event System.Action RacketHandsChanged;

    private const string RacketHandsKey = "Tennis.RacketHands";

    /// <summary>One of the player's rackets and its motion this tick.</summary>
    private sealed class PlayerRacket
    {
        public Transform point;
        public bool leftHand;
        public RacketHitArea forehand, backhand;
        public Vector3 previousPosition, tickStartPosition, velocity;
        public bool motionInitialized, hitLocked;
    }

    private readonly System.Collections.Generic.List<PlayerRacket> playerRackets =
        new System.Collections.Generic.List<PlayerRacket>();
    private bool racketHandsLoaded;

    private PlayerRacket FastestRacket
    {
        get
        {
            PlayerRacket fastest = null;
            foreach (PlayerRacket racket in playerRackets)
                if (fastest == null || racket.velocity.sqrMagnitude > fastest.velocity.sqrMagnitude)
                    fastest = racket;
            return fastest;
        }
    }

    /// <summary>Chooses which hands hold a racket and remembers it for next time.</summary>
    public void SetRacketHands(RacketHands hands)
    {
        racketHandsLoaded = true;
        PlayerPrefs.SetInt(RacketHandsKey, (int)hands);
        if (hands == racketHands && playerRackets.Count > 0) return;
        racketHands = hands;
        BuildPlayerRackets();
        RacketHandsChanged?.Invoke();
    }

    /// <summary>Right → Left → Both → Right.</summary>
    public void CycleRacketHands() => SetRacketHands((RacketHands)(((int)CurrentRacketHandsLoaded() + 1) % 3));

    private RacketHands CurrentRacketHandsLoaded()
    {
        if (!racketHandsLoaded)
        {
            racketHandsLoaded = true;
            if (PlayerPrefs.HasKey(RacketHandsKey))
                racketHands = (RacketHands)Mathf.Clamp(PlayerPrefs.GetInt(RacketHandsKey), 0, 2);
        }
        return racketHands;
    }

    private void BuildPlayerRackets()
    {
        CurrentRacketHandsLoaded();
        playerRackets.Clear();
        if (racketHands != RacketHands.Left && playerRacketPoint != null)
            playerRackets.Add(new PlayerRacket { point = playerRacketPoint, forehand = forehandHitArea, backhand = backhandHitArea });
        if (racketHands != RacketHands.Right)
        {
            Transform left = EnsureLeftRacketPoint();
            if (left != null)
                playerRackets.Add(new PlayerRacket
                {
                    point = left,
                    leftHand = true,
                    // A left-handed swing uses the mirrored faces.
                    forehand = Mirrored(forehandHitArea),
                    backhand = Mirrored(backhandHitArea),
                });
            else if (playerRacketPoint != null)
                playerRackets.Add(new PlayerRacket { point = playerRacketPoint, forehand = forehandHitArea, backhand = backhandHitArea });
        }
    }

    private static RacketHitArea Mirrored(RacketHitArea area)
    {
        if (area == null) return null;
        return new RacketHitArea
        {
            enabled = area.enabled,
            localOffset = new Vector3(-area.localOffset.x, area.localOffset.y, area.localOffset.z),
            frontLocalAxis = new Vector3(-area.frontLocalAxis.x, area.frontLocalAxis.y, area.frontLocalAxis.z),
            halfExtents = area.halfExtents,
            shotPowerMultiplier = area.shotPowerMultiplier,
        };
    }

    /// <summary>The left hand's contact point: the assigned one, or one made like the right hand's.</summary>
    private Transform EnsureLeftRacketPoint()
    {
        if (leftRacketPoint != null || playerRacketPoint == null) return leftRacketPoint;
        JoyConCylinderMover rightHand = playerRacketPoint.GetComponentInParent<JoyConCylinderMover>();
        JoyConCylinderMover leftHand = null;
        Transform searchRoot = rightHand != null && rightHand.transform.parent != null ? rightHand.transform.parent : transform;
        foreach (JoyConCylinderMover mover in searchRoot.GetComponentsInChildren<JoyConCylinderMover>(true))
            if (mover.IsLeftController) { leftHand = mover; break; }
        if (leftHand == null || rightHand == null)
        {
            Debug.LogWarning("TennisMinigame: no left controller found for the left racket; using the right one.", this);
            return null;
        }

        leftRacketPoint = new GameObject("Left Racket Contact Point").transform;
        leftRacketPoint.SetParent(leftHand.transform, false);
        // Same pose relative to its hand as the right racket point (both hands share the model layout).
        Transform reference = playerRacketPoint;
        Vector3 localPosition = rightHand.transform.InverseTransformPoint(reference.position);
        Quaternion localRotation = Quaternion.Inverse(rightHand.transform.rotation) * reference.rotation;
        leftRacketPoint.localPosition = Vector3.Scale(localPosition,
            Divide(rightHand.transform.lossyScale, leftHand.transform.lossyScale));
        leftRacketPoint.localRotation = localRotation;
        return leftRacketPoint;
    }

    private static Vector3 Divide(Vector3 a, Vector3 b) => new Vector3(
        Mathf.Approximately(b.x, 0f) ? 1f : a.x / b.x,
        Mathf.Approximately(b.y, 0f) ? 1f : a.y / b.y,
        Mathf.Approximately(b.z, 0f) ? 1f : a.z / b.z);

    private IMinigameContext context;
    private Vector3 ballVelocity;
    private Vector3 playerStart;
    private Vector3 opponentStart;
    private float pointPauseRemaining;
    // Rally state for line calls: who hit last, whether the ball has already landed in on the
    // receiver's side, and whether it bounced on the hitter's own side.
    private bool lastHitByPlayer;
    private bool receiverSideBounced;
    private bool hitterSideBounced;
    private bool opponentHitLocked;
    private bool waitingForServe;
    private bool serveRequested;
    private Vector3 previousBallPosition;
    private Transform cachedBallRendererRoot;
    private Renderer[] ballRenderers;
    private bool[] ballRendererInitialStates;
    private int playerPoints;
    private int opponentPoints;
    private string status = "¡Saca!";
    private bool movePlayerFromContextStick = true;
    private bool showHud = true;
    public bool TimerPausedUntilNextServe { get; private set; }
    private int lastHudPlayerPoints = int.MinValue;
    private int lastHudOpponentPoints = int.MinValue;
    private int lastHudRemainingSeconds = int.MinValue;
    private string lastHudStatus;

    private void Awake()
    {
        SetBallVisible(false);
    }

    public void Configure(Transform playerTransform, Transform opponentTransform, Transform ballTransform,
        Transform playerRacket, Transform opponentRacket)
    {
        player = playerTransform;
        opponent = opponentTransform;
        ball = ballTransform;
        playerRacketPoint = playerRacket;
        opponentRacketPoint = opponentRacket;
    }

    public void ConfigurePlayerStickMovement(bool enabled) => movePlayerFromContextStick = enabled;
    public override void SetHudVisible(bool visible)
    {
        showHud = visible;
        RefreshHudUI();
    }

    public TMP_Text ScoreLabel => scoreLabel;
    public TMP_Text StatusLabel => statusLabel;
    public TMP_Text RemainingTimeLabel => remainingTimeLabel;

    public override void ResetForMenu()
    {
        Debug.Log("Resetting TennisMinigame for menu");
        showHud = false;
        waitingForServe = false;
        serveRequested = false;
        pointPauseRemaining = 0f;
        TimerPausedUntilNextServe = false;
        ballVelocity = Vector3.zero;
        SetBallVisible(false);
        RefreshHudUI();
    }

    /// <summary>Requests a manual serve; ignored during rallies and point pauses.</summary>
    public void RequestServe()
    {
        if (waitingForServe && context != null)
            serveRequested = true;
    }

    /// <summary>UnityEvent bridge for the right Joy-Con A button's manual serve.</summary>
    public override void PrepareForMenus() => ConfigurePlayerStickMovement(false);
    public override void OnPrimaryButton() => HandleServeButtonPressed();

    public void HandleServeButtonPressed()
    {
        RequestServe();
    }

    protected override void OnBegin(IMinigameContext minigameContext)
    {
        context = minigameContext;
        TimerPausedUntilNextServe = false;
        if (!ValidateReferences())
        {
            Debug.LogError("TennisMinigame needs Player, Opponent, Ball, and both racket points assigned.", this);
            context.Complete("Configuración de tenis incompleta");
            return;
        }

        playerStart = player.position;
        opponentStart = opponent.position;
        playerPoints = 0;
        opponentPoints = 0;
        RallyHits = 0;
        lastHudPlayerPoints = int.MinValue;
        lastHudOpponentPoints = int.MinValue;
        lastHudRemainingSeconds = int.MinValue;
        lastHudStatus = null;
        BuildPlayerRackets();
        PrepareServe();
        previousBallPosition = ball.position;
        RefreshHudUI();
    }

    protected override void OnTick(IMinigameContext minigameContext, float deltaTime)
    {
        if (context == null || ball == null) return;
        UpdatePlayerRacketMotion(deltaTime);
        if (pointPauseRemaining > 0f)
        {
            pointPauseRemaining -= deltaTime;
            if (pointPauseRemaining <= 0f) PrepareServe();
            RefreshHudUI();
            return;
        }

        if (waitingForServe)
        {
            if (serveRequested)
                LaunchServe();
            previousBallPosition = ball.position;
            RefreshHudUI();
            return;
        }

        if (movePlayerFromContextStick)
            MovePlayer(minigameContext.Controller.Move, deltaTime);
        MoveOpponent(deltaTime);
        previousBallPosition = ball.position;
        SimulateBall(deltaTime);
        foreach (PlayerRacket racket in playerRackets)
            CheckRacketHit(racket.point, playerSide: true, racket);
        CheckRacketHit(opponentRacketPoint, playerSide: false, null);
        CheckOutOfBounds();
        RefreshHudUI();
    }

    private bool ValidateReferences()
    {
        return player != null && opponent != null && ball != null
            && playerRacketPoint != null && opponentRacketPoint != null;
    }

    private void UpdatePlayerRacketMotion(float deltaTime)
    {
        foreach (PlayerRacket racket in playerRackets)
        {
            if (racket.point == null || deltaTime <= 0f)
            {
                racket.velocity = Vector3.zero;
                continue;
            }

            Vector3 currentPosition = racket.point.position;
            if (!racket.motionInitialized)
            {
                racket.previousPosition = currentPosition;
                racket.tickStartPosition = currentPosition;
                racket.motionInitialized = true;
                racket.velocity = Vector3.zero;
                continue;
            }

            racket.tickStartPosition = racket.previousPosition;
            racket.velocity = Vector3.ClampMagnitude(
                (currentPosition - racket.previousPosition) / deltaTime,
                maxRacketSwingSpeed);
            racket.previousPosition = currentPosition;
        }
    }

    private void MovePlayer(Vector2 input, float deltaTime)
    {
        Vector3 position = player.position;
        position.x += input.x * playerSpeed * deltaTime;
        position.x = Mathf.Clamp(position.x, -halfCourtWidth, halfCourtWidth);
        position.z = playerStart.z;
        player.position = position;
    }

    private void MoveOpponent(float deltaTime)
    {
        Vector3 position = opponent.position;
        float targetX = Mathf.Clamp(ball.position.x, -halfCourtWidth, halfCourtWidth);
        position.x = Mathf.MoveTowards(position.x, targetX, opponentSpeed * deltaTime);
        position.z = opponentStart.z;
        opponent.position = position;
    }

    private void SimulateBall(float deltaTime)
    {
        ballVelocity.y -= gravity * deltaTime;
        ball.position += ballVelocity * deltaTime;
        if (CheckNet())
            return;

        if (ball.position.y <= ballGroundY)
        {
            Vector3 position = ball.position;
            position.y = ballGroundY;
            ball.position = position;
            BallBounced?.Invoke(position, position.z < netZ);
            JudgeBounce(position);
            ballVelocity.y = Mathf.Abs(ballVelocity.y) * bounceRetention;
        }
    }

    /// <summary>
    /// Tennis line calls. The first bounce on the receiver's side must land inside the lines,
    /// otherwise the hitter loses the point; once it has landed in, a second bounce (anywhere)
    /// wins the point for the hitter. Bouncing outside the lines on the hitter's own side, or
    /// twice on it, also loses the point for the hitter.
    /// </summary>
    private void JudgeBounce(Vector3 position)
    {
        bool onPlayerSide = position.z < netZ;
        bool onHitterSide = onPlayerSide == lastHitByPlayer;

        if (onHitterSide)
        {
            if (!IsInsideCourt(position) || hitterSideBounced)
                AwardPoint(toPlayer: !lastHitByPlayer, LosingMessage(@out: !IsInsideCourt(position)));
            else
                hitterSideBounced = true;
            return;
        }

        if (receiverSideBounced)
        {
            AwardPoint(toPlayer: lastHitByPlayer,
                lastHitByPlayer ? doubleBounceOnOpponentSideText : doubleBounceOnPlayerSideText);
            return;
        }
        if (!IsInsideCourt(position))
        {
            AwardPoint(toPlayer: !lastHitByPlayer, LosingMessage(@out: true));
            return;
        }
        receiverSideBounced = true;
    }

    /// <summary>True (and the point is awarded) when the ball crossed the net plane below the net top.</summary>
    private bool CheckNet()
    {
        bool applies = netRule == NetRule.BothPlayers || (netRule == NetRule.OpponentOnly && !lastHitByPlayer);
        if (!applies)
            return false;

        Vector3 from = previousBallPosition;
        Vector3 to = ball.position;
        bool crossed = (from.z < netZ) != (to.z < netZ);
        if (!crossed || Mathf.Abs(to.z - from.z) < 0.0001f)
            return false;

        float t = (netZ - from.z) / (to.z - from.z);
        Vector3 crossing = Vector3.Lerp(from, to, t);
        if (crossing.y - BallRadius >= netTopY || Mathf.Abs(crossing.x) > halfCourtWidth + outMargin)
            return false;

        bool byPlayer = lastHitByPlayer;
        ball.position = crossing;
        BallHitNet?.Invoke(crossing, byPlayer);
        AwardPoint(toPlayer: !byPlayer, byPlayer ? netByPlayerText : netByOpponentText);
        return true;
    }

    private float BallRadius => ball == null ? 0f
        : 0.5f * Mathf.Max(ball.lossyScale.x, Mathf.Max(ball.lossyScale.y, ball.lossyScale.z));

    /// <summary>Rolls whether this opponent return is a mistake (grows with rally length).</summary>
    private bool RollOpponentError()
    {
        float chance = Mathf.Min(maxOpponentErrorChance,
            opponentErrorChance + opponentErrorPerRallyHit * RallyHits);
        return chance > 0f && Random.value < chance;
    }

    /// <summary>
    /// An opponent mistake that is certain to lose the point: aimed into the net (when the net
    /// rule covers the opponent), long past the baseline, or wide of a sideline.
    /// </summary>
    private void LaunchOpponentError()
    {
        Vector3 start = ball.position;
        bool netCounts = netRule != NetRule.Off;
        int kind = Random.Range(netCounts ? 0 : 1, 3);

        if (kind == 0)
        {
            // Into the net: arrive at the net plane about halfway up, in 0.5-0.7 s.
            float time = Random.Range(0.5f, 0.7f);
            Vector3 target = new Vector3(
                Mathf.Clamp(start.x + Random.Range(-1f, 1f), -halfCourtWidth + 0.5f, halfCourtWidth - 0.5f),
                Mathf.Max(BallRadius + 0.1f, netTopY * 0.45f), netZ);
            ballVelocity = new Vector3((target.x - start.x) / time,
                (target.y - start.y + 0.5f * gravity * time * time) / time,
                (target.z - start.z) / time);
            return;
        }

        // Long or wide: pick a landing point outside the lines and solve the flight with normal lift.
        Vector3 landing;
        if (kind == 1)
            landing = new Vector3(Random.Range(-halfCourtWidth, halfCourtWidth) * 0.8f, ballGroundY,
                nearBaselineZ - Random.Range(0.6f, 1.2f));
        else
            landing = new Vector3((Random.value < 0.5f ? -1f : 1f) * (halfCourtWidth + Random.Range(0.6f, 1.2f)),
                ballGroundY, Random.Range(nearBaselineZ + 1f, netZ - 2f));

        float lift = hitLift;
        float drop = Mathf.Max(0f, start.y - ballGroundY);
        float flightTime = (lift + Mathf.Sqrt(lift * lift + 2f * gravity * drop)) / Mathf.Max(0.01f, gravity);
        ballVelocity = new Vector3((landing.x - start.x) / flightTime, lift, (landing.z - start.z) / flightTime);
    }

    /// <summary>The message when the last hitter loses the point.</summary>
    private string LosingMessage(bool @out)
    {
        if (@out) return lastHitByPlayer ? outByPlayerText : outByOpponentText;
        return lastHitByPlayer ? doubleBounceOnPlayerSideText : doubleBounceOnOpponentSideText;
    }

    private bool IsInsideCourt(Vector3 position)
    {
        return Mathf.Abs(position.x) <= halfCourtWidth + lineTolerance
            && position.z >= nearBaselineZ - lineTolerance
            && position.z <= farBaselineZ + lineTolerance;
    }

    /// <summary>A new shot starts: resets the line-call state for this hitter.</summary>
    private void BeginShot(bool byPlayer)
    {
        lastHitByPlayer = byPlayer;
        receiverSideBounced = false;
        hitterSideBounced = false;
    }

    private void CheckRacketHit(Transform racketPoint, bool playerSide, PlayerRacket racket)
    {
        if (pointPauseRemaining > 0f || racketPoint == null) return;
        bool isLocked = playerSide ? racket.hitLocked : opponentHitLocked;
        RacketHitArea activeHitArea = null;
        if (isLocked)
        {
            bool stillOverlapping = playerSide
                ? IsBallInPlayerRacketArea(racket)
                : Vector3.Distance(ball.position, racketPoint.position) <= hitRadius * 1.6f;
            if (!stillOverlapping)
            {
                if (playerSide) racket.hitLocked = false;
                else opponentHitLocked = false;
            }
            return;
        }

        bool ballOnExpectedSide = playerSide ? ball.position.z < netZ : ball.position.z >= netZ;
        bool movingTowardRacket = playerSide ? ballVelocity.z < 0f : ballVelocity.z > 0f;
        bool insideHitArea = playerSide
            ? TryGetPlayerRacketHitArea(racket, out activeHitArea)
            : Vector3.Distance(ball.position, racketPoint.position) <= hitRadius;
        if (!ballOnExpectedSide || !movingTowardRacket
            || !insideHitArea)
            return;

        if (playerSide)
        {
            racket.hitLocked = true;
            LastHitByLeftHand = racket.leftHand;
            status = "¡Buen golpe!";
            Vector3 contact = ball.position;
            BeginShot(byPlayer: true);
            LaunchPlayerBall(racket, activeHitArea);
            RallyHits++;
            float power = Mathf.Clamp01(ballVelocity.magnitude / Mathf.Max(0.1f, hitSpeed * 1.8f));
            PlayerHitBall?.Invoke(contact, ballVelocity.normalized, power);
        }
        else
        {
            opponentHitLocked = true;
            status = "El rival devuelve la pelota";
            LaunchBall(towardFarSide: false, racketPoint.position.x);
            if (RollOpponentError())
                LaunchOpponentError();
            RallyHits++;
            OpponentHitBall?.Invoke(ball.position, ballVelocity.normalized);
        }
    }

    /// <summary>Tests the simulated ball against a front-facing oriented box around a player racket.</summary>
    private bool IsBallInPlayerRacketArea(PlayerRacket racket)
    {
        return IsBallInPlayerRacketArea(racket, racket.forehand)
            || IsBallInPlayerRacketArea(racket, racket.backhand);
    }

    private bool TryGetPlayerRacketHitArea(PlayerRacket racket, out RacketHitArea hitArea)
    {
        if (IsBallInPlayerRacketArea(racket, racket.forehand))
        {
            hitArea = racket.forehand;
            return true;
        }

        if (IsBallInPlayerRacketArea(racket, racket.backhand))
        {
            hitArea = racket.backhand;
            return true;
        }

        hitArea = null;
        return false;
    }

    private bool IsBallInPlayerRacketArea(PlayerRacket racket, RacketHitArea hitArea)
    {
        Transform racketPoint = racket.point;
        if (racketPoint == null || ball == null || hitArea == null || !hitArea.enabled)
            return false;

        GetPlayerRacketAreaFrame(racketPoint, hitArea, out Vector3 areaCenter, out Quaternion areaRotation);

        float ballRadius = 0.5f * Mathf.Max(ball.lossyScale.x,
            Mathf.Max(ball.lossyScale.y, ball.lossyScale.z));
        Quaternion inverseRotation = Quaternion.Inverse(areaRotation);
        Vector3 previousAreaCenter = areaCenter + (racket.tickStartPosition - racketPoint.position);
        Vector3 segmentStart = inverseRotation * (previousBallPosition - previousAreaCenter);
        Vector3 segmentEnd = inverseRotation * (ball.position - areaCenter);
        Vector3 expandedHalfExtents = new Vector3(
            Mathf.Max(0.01f, hitArea.halfExtents.x) + ballRadius,
            Mathf.Max(0.01f, hitArea.halfExtents.y) + ballRadius,
            Mathf.Max(0.01f, hitArea.halfExtents.z) + ballRadius);

        // Sweep the ball's path through the front-facing box so fast rallies don't tunnel between frames.
        return SegmentIntersectsBox(segmentStart, segmentEnd, expandedHalfExtents);
    }

    private static bool SegmentIntersectsBox(Vector3 start, Vector3 end, Vector3 halfExtents)
    {
        Vector3 direction = end - start;
        float minimum = 0f;
        float maximum = 1f;
        return ClipSegmentAxis(start.x, direction.x, halfExtents.x, ref minimum, ref maximum)
            && ClipSegmentAxis(start.y, direction.y, halfExtents.y, ref minimum, ref maximum)
            && ClipSegmentAxis(start.z, direction.z, halfExtents.z, ref minimum, ref maximum);
    }

    private static bool ClipSegmentAxis(float origin, float direction, float extent,
        ref float minimum, ref float maximum)
    {
        if (Mathf.Abs(direction) < 0.00001f)
            return origin >= -extent && origin <= extent;

        float first = (-extent - origin) / direction;
        float second = (extent - origin) / direction;
        if (first > second)
        {
            float swap = first;
            first = second;
            second = swap;
        }

        minimum = Mathf.Max(minimum, first);
        maximum = Mathf.Min(maximum, second);
        return minimum <= maximum;
    }

    private void GetPlayerRacketAreaFrame(Transform racketPoint, RacketHitArea hitArea,
        out Vector3 center, out Quaternion rotation)
    {
        Vector3 localAxis = hitArea.frontLocalAxis.sqrMagnitude > 0.0001f
            ? hitArea.frontLocalAxis.normalized
            : Vector3.up;
        Vector3 front = racketPoint.TransformDirection(localAxis).normalized;
        Vector3 widthAxis = Vector3.ProjectOnPlane(racketPoint.right, front);
        if (widthAxis.sqrMagnitude < 0.0001f)
            widthAxis = Vector3.ProjectOnPlane(racketPoint.forward, front);
        widthAxis.Normalize();
        Vector3 upAxis = Vector3.Cross(front, widthAxis).normalized;
        rotation = Quaternion.LookRotation(front, upAxis);
        center = racketPoint.TransformPoint(hitArea.localOffset) + front * Mathf.Max(0.01f, hitArea.halfExtents.z);
    }

    private void OnDrawGizmosSelected()
    {
        // The lines used for in/out calls; they should sit on the painted court lines.
        Gizmos.color = new Color(1f, 0.9f, 0.2f, 0.9f);
        Vector3 center = new Vector3(0f, ballGroundY, (nearBaselineZ + farBaselineZ) * 0.5f);
        Gizmos.DrawWireCube(center, new Vector3(halfCourtWidth * 2f, 0.01f, farBaselineZ - nearBaselineZ));
        Gizmos.DrawLine(new Vector3(-halfCourtWidth, ballGroundY, netZ), new Vector3(halfCourtWidth, ballGroundY, netZ));

        if (playerRackets.Count > 0)
        {
            foreach (PlayerRacket racket in playerRackets)
            {
                DrawRacketAreaGizmo(racket.point, racket.forehand, new Color(0.2f, 0.8f, 1f, 0.85f));
                DrawRacketAreaGizmo(racket.point, racket.backhand, new Color(1f, 0.45f, 0.15f, 0.85f));
            }
            return;
        }

        if (playerRacketPoint == null)
            return;

        DrawRacketAreaGizmo(playerRacketPoint, forehandHitArea, new Color(0.2f, 0.8f, 1f, 0.85f));
        DrawRacketAreaGizmo(playerRacketPoint, backhandHitArea, new Color(1f, 0.45f, 0.15f, 0.85f));
    }

    private void DrawRacketAreaGizmo(Transform racketPoint, RacketHitArea hitArea, Color color)
    {
        if (hitArea == null || !hitArea.enabled) return;
        GetPlayerRacketAreaFrame(racketPoint, hitArea, out Vector3 center, out Quaternion rotation);
        Matrix4x4 previousMatrix = Gizmos.matrix;
        Gizmos.matrix = Matrix4x4.TRS(center, rotation, Vector3.one);
        Gizmos.color = color;
        Gizmos.DrawWireCube(Vector3.zero, hitArea.halfExtents * 2f);
        Gizmos.matrix = previousMatrix;
    }

    private void LaunchBall(bool towardFarSide, float hitX)
    {
        BeginShot(byPlayer: towardFarSide);
        float side = Mathf.Clamp((ball.position.x - hitX) * 0.35f + Random.Range(-0.2f, 0.2f), -1f, 1f);
        float forward = towardFarSide ? 1f : -1f;
        ballVelocity = new Vector3(side * hitSpeed, hitLift, forward * hitSpeed);
    }

    private void LaunchPlayerBall(PlayerRacket racket, RacketHitArea hitArea)
    {
        GetPlayerRacketAreaFrame(racket.point, hitArea, out Vector3 areaCenter, out Quaternion areaRotation);
        Vector3 contactInArea = Quaternion.Inverse(areaRotation) * (ball.position - areaCenter);
        float placement = Mathf.Clamp(contactInArea.x / Mathf.Max(0.05f, hitArea.halfExtents.x), -1f, 1f);
        float verticalPlacement = Mathf.Clamp(contactInArea.y / Mathf.Max(0.05f, hitArea.halfExtents.y), -1f, 1f);

        Vector3 shotForward = (areaRotation * Vector3.forward).normalized;
        if (shotForward.sqrMagnitude < 0.0001f)
            shotForward = Vector3.forward;
        if (shotForward.z < 0f)
            shotForward = -shotForward;

        Vector3 swing = Vector3.ClampMagnitude(racket.velocity, maxRacketSwingSpeed);
        ballVelocity = shotForward * hitSpeed;
        ballVelocity.x += placement * hitSpeed * racketPlacementInfluence
            + swing.x * racketSwingInfluence;
        ballVelocity.y = Mathf.Max(0.5f, ballVelocity.y + hitLift
            - verticalPlacement * hitLift * 0.3f + swing.y * racketSwingInfluence);
        ballVelocity.z = Mathf.Max(hitSpeed * 0.25f,
            ballVelocity.z + swing.z * racketSwingInfluence);
        ballVelocity *= Mathf.Max(0f, hitArea.shotPowerMultiplier);
    }

    private void CheckOutOfBounds()
    {
        Vector3 position = ball.position;
        if (Mathf.Abs(position.x) > halfCourtWidth + outMargin
            || position.z < nearBaselineZ - outMargin
            || position.z > farBaselineZ + outMargin
            || position.y < ballGroundY - 2f)
        {
            // Left the court area in the air. If it already landed in on the receiver's side,
            // the receiver failed to return it: point to the hitter. Otherwise it flew out.
            if (receiverSideBounced)
                AwardPoint(toPlayer: lastHitByPlayer, lastHitByPlayer ? winnerByPlayerText : winnerByOpponentText);
            else
                AwardPoint(toPlayer: !lastHitByPlayer, LosingMessage(@out: true));
        }
    }

    private void AwardPoint(bool toPlayer, string pointMessage)
    {
        if (pointPauseRemaining > 0f) return;
        if (toPlayer)
        {
            playerPoints++;
            context.AddScore(1);
            TimerPausedUntilNextServe = true;
        }
        else opponentPoints++;
        status = pointMessage;
        pointPauseRemaining = pointPause;
        foreach (PlayerRacket racket in playerRackets) racket.hitLocked = false;
        opponentHitLocked = false;
        SetBallVisible(false);
        PointScored?.Invoke(toPlayer, RallyHits);

        if (playerPoints >= pointsToWin)
            Finish(context.Score, "¡Ganaste el partido!");
        else if (opponentPoints >= pointsToWin)
            Finish(context.Score, "El rival ganó el partido");
    }

    private void PrepareServe()
    {
        pointPauseRemaining = 0f;
        BeginShot(byPlayer: true);
        foreach (PlayerRacket racket in playerRackets) racket.hitLocked = false;
        opponentHitLocked = false;
        serveRequested = false;
        waitingForServe = true;
        ballVelocity = Vector3.zero;
        SetBallVisible(false);
        previousBallPosition = ball.position;
        status = "¡Saca! Presiona A para lanzar la pelota";
    }

    private void LaunchServe()
    {
        TimerPausedUntilNextServe = false;
        waitingForServe = false;
        serveRequested = false;
        Vector3 servePosition = player.position;
        servePosition.x = Mathf.Clamp(servePosition.x, -halfCourtWidth, halfCourtWidth);
        servePosition.y = ballGroundY + 1.5f;
        servePosition.z = Mathf.Clamp(player.position.z + 0.45f, nearBaselineZ + 0.2f, netZ - 0.5f);
        ball.position = servePosition;
        previousBallPosition = ball.position;
        SetBallVisible(true);
        BeginShot(byPlayer: true);
        ballVelocity = new Vector3(Random.Range(-1.5f, 1.5f), hitLift, serveSpeed);
        RallyHits = 0;
        status = "¡Rally! Devuelve la pelota con la raqueta";
        ServeLaunched?.Invoke(servePosition);
    }

    private void SetBallVisible(bool visible)
    {
        if (ball == null)
            return;

        if (cachedBallRendererRoot != ball)
        {
            cachedBallRendererRoot = ball;
            ballRenderers = ball.GetComponentsInChildren<Renderer>(true);
            ballRendererInitialStates = new bool[ballRenderers.Length];
            for (int i = 0; i < ballRenderers.Length; i++)
                ballRendererInitialStates[i] = ballRenderers[i].enabled;
        }

        for (int i = 0; i < ballRenderers.Length; i++)
            ballRenderers[i].enabled = visible && ballRendererInitialStates[i];
    }

    private void RefreshHudUI()
    {
        if (hudRoot != null)
            UIPanelFader.SetVisible(hudRoot, showHud);

        if (hudTitleLabel != null && hudTitleLabel.text != hudTitle)
            hudTitleLabel.text = hudTitle;
        if (scoreLabel != null
            && (lastHudPlayerPoints != playerPoints || lastHudOpponentPoints != opponentPoints))
        {
            scoreLabel.text = $"{playerDisplayName}  {playerPoints}   —   {opponentPoints}  {opponentDisplayName}";
            lastHudPlayerPoints = playerPoints;
            lastHudOpponentPoints = opponentPoints;
        }
        if (statusLabel != null && lastHudStatus != status)
        {
            statusLabel.text = status;
            lastHudStatus = status;
        }
        if (remainingTimeLabel != null)
        {
            int totalSeconds = Mathf.CeilToInt(Mathf.Max(0f, context != null ? context.RemainingSeconds : 0f));
            if (lastHudRemainingSeconds != totalSeconds)
            {
                remainingTimeLabel.text = $"{remainingTimePrefix} {totalSeconds / 60:00}:{totalSeconds % 60:00}".Trim();
                lastHudRemainingSeconds = totalSeconds;
            }
        }
    }
}
