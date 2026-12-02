using UnityEngine;
using TMPro;

/// <summary>
/// Arcade tennis rally. Place the ball and racket anchors in the prefab, then assign them here.
/// The ball is simulated in a court-aligned X/Z plane so the minigame needs no physics setup.
/// </summary>
public sealed class TennisMinigame : MinigameBehaviour
{
    [Header("Scene references")]
    [SerializeField] private Transform player;
    [SerializeField] private Transform opponent;
    [SerializeField] private Transform ball;
    [SerializeField] private Transform playerRacketPoint;
    [SerializeField] private Transform opponentRacketPoint;

    [Header("Player racket hit area (world meters)")]
    [Tooltip("Local axis on the right Joy-Con that points out through the racket face. The prefab's default hand pose points along local +Y.")]
    [SerializeField] private Vector3 playerRacketFrontLocalAxis = Vector3.up;
    [SerializeField, Min(0.05f)] private float racketAreaHalfWidth = 0.45f;
    [SerializeField, Min(0.05f)] private float racketAreaHalfHeight = 0.55f;
    [SerializeField, Min(0.01f)] private float racketAreaHalfDepth = 0.15f;

    [Header("Court (world coordinates)")]
    [SerializeField] private float netZ = 0f;
    [SerializeField, Min(1f)] private float halfCourtWidth = 4.1f;
    [SerializeField, Min(1f)] private float nearBaselineZ = -8f;
    [SerializeField, Min(1f)] private float farBaselineZ = 8f;
    [SerializeField] private float ballGroundY = 0.15f;
    [SerializeField, Min(0.1f)] private float outMargin = 1.5f;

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

    private IMinigameContext context;
    private Vector3 ballVelocity;
    private Vector3 playerStart;
    private Vector3 opponentStart;
    private float pointPauseRemaining;
    private bool playerSideBounced;
    private bool opponentSideBounced;
    private bool playerHitLocked;
    private bool opponentHitLocked;
    private int playerPoints;
    private int opponentPoints;
    private string status = "¡Saca!";
    private bool movePlayerFromContextStick = true;
    private bool showHud = true;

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
    public void SetHudVisible(bool visible)
    {
        showHud = visible;
        RefreshHudUI();
    }

    protected override void OnBegin(IMinigameContext minigameContext)
    {
        context = minigameContext;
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
        Serve();
        RefreshHudUI();
    }

    protected override void OnTick(IMinigameContext minigameContext, float deltaTime)
    {
        if (context == null || ball == null) return;
        if (pointPauseRemaining > 0f)
        {
            pointPauseRemaining -= deltaTime;
            if (pointPauseRemaining <= 0f) Serve();
            RefreshHudUI();
            return;
        }

        if (movePlayerFromContextStick)
            MovePlayer(minigameContext.Controller.Move, deltaTime);
        MoveOpponent(deltaTime);
        SimulateBall(deltaTime);
        CheckRacketHit(playerRacketPoint, playerSide: true);
        CheckRacketHit(opponentRacketPoint, playerSide: false);
        CheckOutOfBounds();
        RefreshHudUI();
    }

    private bool ValidateReferences()
    {
        return player != null && opponent != null && ball != null
            && playerRacketPoint != null && opponentRacketPoint != null;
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

        if (ball.position.y <= ballGroundY)
        {
            Vector3 position = ball.position;
            position.y = ballGroundY;
            ball.position = position;
            if (ball.position.z < netZ)
            {
                if (playerSideBounced) AwardPoint(toPlayer: false, "Dos botes: punto para el rival");
                else playerSideBounced = true;
            }
            else
            {
                if (opponentSideBounced) AwardPoint(toPlayer: true, "Dos botes: punto para ti");
                else opponentSideBounced = true;
            }
            ballVelocity.y = Mathf.Abs(ballVelocity.y) * bounceRetention;
        }
    }

    private void CheckRacketHit(Transform racketPoint, bool playerSide)
    {
        if (pointPauseRemaining > 0f) return;
        bool isLocked = playerSide ? playerHitLocked : opponentHitLocked;
        if (isLocked)
        {
            bool stillOverlapping = playerSide
                ? IsBallInPlayerRacketArea(racketPoint)
                : Vector3.Distance(ball.position, racketPoint.position) <= hitRadius * 1.6f;
            if (!stillOverlapping)
            {
                if (playerSide) playerHitLocked = false;
                else opponentHitLocked = false;
            }
            return;
        }

        bool ballOnExpectedSide = playerSide ? ball.position.z < netZ : ball.position.z >= netZ;
        bool movingTowardRacket = playerSide ? ballVelocity.z < 0f : ballVelocity.z > 0f;
        bool insideHitArea = playerSide
            ? IsBallInPlayerRacketArea(racketPoint)
            : Vector3.Distance(ball.position, racketPoint.position) <= hitRadius;
        if (!ballOnExpectedSide || !movingTowardRacket
            || !insideHitArea)
            return;

        if (playerSide)
        {
            playerHitLocked = true;
            status = "¡Buen golpe!";
            LaunchBall(towardFarSide: true, racketPoint.position.x);
        }
        else
        {
            opponentHitLocked = true;
            status = "El rival devuelve la pelota";
            LaunchBall(towardFarSide: false, racketPoint.position.x);
        }
    }

    /// <summary>Tests the simulated ball against a front-facing oriented box around the right Joy-Con.</summary>
    private bool IsBallInPlayerRacketArea(Transform racketPoint)
    {
        if (racketPoint == null || ball == null)
            return false;

        GetPlayerRacketAreaFrame(racketPoint, out Vector3 areaCenter, out Quaternion areaRotation);
        float ballRadius = 0.5f * Mathf.Max(ball.lossyScale.x,
            Mathf.Max(ball.lossyScale.y, ball.lossyScale.z));
        Vector3 ballInArea = Quaternion.Inverse(areaRotation) * (ball.position - areaCenter);

        // The near face sits at the racket anchor. Requiring the ball to be in front prevents
        // a hit when it passes behind the controller, while radius padding accounts for ball size.
        return ballInArea.z >= -ballRadius
            && ballInArea.z <= racketAreaHalfDepth * 2f + ballRadius
            && Mathf.Abs(ballInArea.x) <= racketAreaHalfWidth + ballRadius
            && Mathf.Abs(ballInArea.y) <= racketAreaHalfHeight + ballRadius;
    }

    private void GetPlayerRacketAreaFrame(Transform racketPoint, out Vector3 center, out Quaternion rotation)
    {
        Vector3 localAxis = playerRacketFrontLocalAxis.sqrMagnitude > 0.0001f
            ? playerRacketFrontLocalAxis.normalized
            : Vector3.up;
        Vector3 front = racketPoint.TransformDirection(localAxis).normalized;
        Vector3 widthAxis = Vector3.ProjectOnPlane(racketPoint.right, front);
        if (widthAxis.sqrMagnitude < 0.0001f)
            widthAxis = Vector3.ProjectOnPlane(racketPoint.forward, front);
        widthAxis.Normalize();
        Vector3 upAxis = Vector3.Cross(front, widthAxis).normalized;
        rotation = Quaternion.LookRotation(front, upAxis);
        center = racketPoint.position + front * racketAreaHalfDepth;
    }

    private void OnDrawGizmosSelected()
    {
        if (playerRacketPoint == null)
            return;

        GetPlayerRacketAreaFrame(playerRacketPoint, out Vector3 center, out Quaternion rotation);
        Matrix4x4 previousMatrix = Gizmos.matrix;
        Gizmos.matrix = Matrix4x4.TRS(center, rotation, Vector3.one);
        Gizmos.color = new Color(0.2f, 0.8f, 1f, 0.85f);
        Gizmos.DrawWireCube(Vector3.zero, new Vector3(
            racketAreaHalfWidth * 2f, racketAreaHalfHeight * 2f, racketAreaHalfDepth * 2f));
        Gizmos.matrix = previousMatrix;
    }

    private void LaunchBall(bool towardFarSide, float hitX)
    {
        playerSideBounced = false;
        opponentSideBounced = false;
        float side = Mathf.Clamp((ball.position.x - hitX) * 0.35f + Random.Range(-0.2f, 0.2f), -1f, 1f);
        float forward = towardFarSide ? 1f : -1f;
        ballVelocity = new Vector3(side * hitSpeed, hitLift, forward * hitSpeed);
    }

    private void CheckOutOfBounds()
    {
        Vector3 position = ball.position;
        if (Mathf.Abs(position.x) > halfCourtWidth + outMargin
            || position.z < nearBaselineZ - outMargin
            || position.z > farBaselineZ + outMargin
            || position.y < ballGroundY - 2f)
        {
            bool playerWinsPoint = position.z >= netZ;
            AwardPoint(playerWinsPoint, playerWinsPoint ? "¡Punto para ti!" : "Punto para el rival");
        }
    }

    private void AwardPoint(bool toPlayer, string pointMessage)
    {
        if (pointPauseRemaining > 0f) return;
        if (toPlayer)
        {
            playerPoints++;
            context.AddScore(1);
        }
        else opponentPoints++;
        status = pointMessage;
        pointPauseRemaining = pointPause;
        playerHitLocked = false;
        opponentHitLocked = false;

        if (playerPoints >= pointsToWin)
            Finish(context.Score, "¡Ganaste el partido!");
        else if (opponentPoints >= pointsToWin)
            Finish(context.Score, "El rival ganó el partido");
    }

    private void Serve()
    {
        pointPauseRemaining = 0f;
        playerSideBounced = false;
        opponentSideBounced = false;
        playerHitLocked = false;
        opponentHitLocked = false;
        ball.position = new Vector3(player.position.x, ballGroundY + 1.5f, nearBaselineZ + 1.2f);
        ballVelocity = new Vector3(Random.Range(-1.5f, 1.5f), hitLift, serveSpeed);
        status = "¡Rally! Muévete con el stick";
    }

    private void RefreshHudUI()
    {
        if (hudRoot != null && hudRoot.activeSelf != showHud)
            hudRoot.SetActive(showHud);

        if (hudTitleLabel != null)
            hudTitleLabel.text = hudTitle;
        if (scoreLabel != null)
            scoreLabel.text = $"{playerDisplayName}  {playerPoints}   —   {opponentPoints}  {opponentDisplayName}";
        if (statusLabel != null)
            statusLabel.text = status;
        if (remainingTimeLabel != null)
        {
            int totalSeconds = Mathf.CeilToInt(Mathf.Max(0f, context != null ? context.RemainingSeconds : 0f));
            remainingTimeLabel.text = $"{remainingTimePrefix} {totalSeconds / 60:00}:{totalSeconds % 60:00}".Trim();
        }
    }
}
