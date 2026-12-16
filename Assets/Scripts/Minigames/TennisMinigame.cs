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

    /// <summary>How the AI opponent plays at one difficulty level.</summary>
    [System.Serializable]
    public sealed class DifficultyLevel
    {
        [Tooltip("Shown on the start menu.")]
        public string name = "Normal";
        [Tooltip("Emoji shown before the name on the start menu (from TMP's EmojiOne set: 😊 😁 😅 😎 😍 😂 ...). " +
                 "Empty = picked by the level's place in the list.")]
        public string icon = "";
        [Tooltip("Color of the name on the start menu. Fully transparent = picked by the level's place in the list " +
                 "(green, yellow, orange, red).")]
        public Color color = Color.clear;
        [Tooltip("Times the AI's running speed (Opponent Speed).")]
        [Min(0.1f)] public float speed = 1f;
        [Tooltip("Seconds it waits after the ball comes its way before it starts running, like a person reacting.")]
        [Min(0f)] public float reaction = 0.12f;
        [Tooltip("0 = runs after where the ball is; 1 = runs to where the ball will be.")]
        [Range(0f, 1f)] public float anticipation = 0.3f;
        [Tooltip("0 = returns the ball toward the player; 1 = aims for the open court, away from them.")]
        [Range(0f, 1f)] public float aim = 0.25f;
        [Tooltip("Times its shot speed (flatter, faster balls).")]
        [Range(0.5f, 2f)] public float pace = 1f;
        [Tooltip("0 = every shot the same length; 1 = mixes short balls, deep balls and the odd lob.")]
        [Range(0f, 1f)] public float variety = 0.35f;
        [Tooltip("Times its mistake chance (Opponent Mistakes).")]
        [Min(0f)] public float mistakes = 1f;
    }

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

    [Header("Forward and back movement")]
    [Tooltip("The stick's up/down moves the players toward the net and back, besides left and right.")]
    [SerializeField] private bool forwardBackMovement = true;
    [Tooltip("How far (meters) players can step in from where they start, toward the net.")]
    [SerializeField, Min(0f)] private float forwardReach = 3f;
    [Tooltip("How far (meters) players can step back from where they start.")]
    [SerializeField, Min(0f)] private float backReach = 1.5f;
    [Tooltip("Forward/back speed, as a share of the sideways speed (Player Speed).")]
    [SerializeField, Range(0.1f, 1.5f)] private float forwardBackSpeed = 0.75f;
    [Tooltip("Between points everyone walks back to their starting line, so every serve starts the same.")]
    [SerializeField] private bool backToLineBetweenPoints = true;

    [Header("Difficulty (against the AI)")]
    [Tooltip("Levels players pick on the start menu (saved). The AI never sends a ball the player couldn't reach " +
             "running at Fair Reach of their speed, and keeps its good shots inside the lines and over the net.")]
    [SerializeField] private DifficultyLevel[] difficultyLevels =
    {
        new DifficultyLevel { name = "Fácil", speed = 0.8f, reaction = 0.25f, anticipation = 0f, aim = 0f, pace = 0.85f, variety = 0.15f, mistakes = 1.6f },
        new DifficultyLevel { name = "Normal", speed = 1f, reaction = 0.12f, anticipation = 0.3f, aim = 0.25f, pace = 1f, variety = 0.35f, mistakes = 1f },
        new DifficultyLevel { name = "Difícil", speed = 1.25f, reaction = 0.06f, anticipation = 0.65f, aim = 0.6f, pace = 1.15f, variety = 0.7f, mistakes = 0.6f },
        new DifficultyLevel { name = "Experto", speed = 1.5f, reaction = 0.02f, anticipation = 0.9f, aim = 0.85f, pace = 1.3f, variety = 1f, mistakes = 0.35f },
    };
    [Tooltip("Level used until a player picks one (0 = the first).")]
    [SerializeField, Min(0)] private int defaultDifficulty = 1;
    [Tooltip("Fairness: the AI aims only where the player gets in time running at this share of Player Speed " +
             "(lower = easier to reach every ball).")]
    [SerializeField, Range(0.3f, 1f)] private float fairReach = 0.7f;
    [Tooltip("Fairness: the AI's good shots land at least this far (meters) inside the lines.")]
    [SerializeField, Min(0f)] private float aiLineMargin = 0.6f;
    [Tooltip("Fairness: when the player trails by this many points the AI eases off (0 = never).")]
    [SerializeField, Min(0)] private int catchUpGap = 2;
    [Tooltip("How much it eases off then (1 = plays like the easiest settings).")]
    [SerializeField, Range(0f, 1f)] private float catchUpEase = 0.5f;

    [Header("Shot assist (players)")]
    [Tooltip("Steers the players' shots into the court: 0 = the ball goes exactly where the swing sends it; " +
             "1 = every shot lands inside the lines (it keeps the direction the player chose as much as it can).")]
    [SerializeField, Range(0f, 1f)] private float shotAssist = 0.75f;
    [Tooltip("Assisted shots land at least this far (meters) inside the lines.")]
    [SerializeField, Min(0f)] private float assistLineMargin = 0.5f;
    [Tooltip("Players' shots always clear the net (with the arc a bit higher when needed).")]
    [SerializeField] private bool assistOverNet = true;
    [Tooltip("Slowest and fastest player shot (meters per second along the court): soft taps still reach the other " +
             "side and wild swings don't fly off.")]
    [SerializeField] private Vector2 playerShotSpeedRange = new Vector2(8f, 16f);
    [Tooltip("Against the AI: nudges your shots toward the open side of the court, away from the rival " +
             "(0 = off, 1 = as far from it as the lines allow).")]
    [SerializeField, Range(0f, 1f)] private float aimAwayFromRival = 0.3f;
    [Tooltip("Also help players in versus and teams (the same for everyone).")]
    [SerializeField] private bool assistInVersus = true;
    [Tooltip("Grows the racket hit areas so the ball connects more easily (1 = their exact size).")]
    [SerializeField, Range(1f, 2f)] private float hitAreaForgiveness = 1.3f;

    [Header("When time runs out")]
    [Tooltip("End Now: the match ends when the clock hits 0. Finish Point: the point in play (or the next one, if " +
             "nobody is playing one) is played to the end, then the match ends. Sudden Death If Tied: only when the " +
             "score is level, the next point decides the match.")]
    [SerializeField] private TimeUpRule timeUpRule = TimeUpRule.FinishPoint;
    [Tooltip("Finish Point: no extra point when, as the clock runs out, one side leads by at least this many points (the " +
             "winner is clear). 0 = always play it.")]
    [SerializeField, Min(0)] private int clearLead = 3;
    [Tooltip("Shown (callout and timer) when the clock runs out with Finish Point.")]
    [SerializeField] private string lastPointText = "¡Último punto!";
    [Tooltip("Shown when the clock runs out tied with Sudden Death If Tied.")]
    [SerializeField] private string suddenDeathText = "¡Punto de oro!";
    [Tooltip("What the timer shows meanwhile (short).")]
    [SerializeField] private string overtimeTimerText = "¡Ya!";

    [Header("Opponent mistakes")]
    [Tooltip("Chance (0-1) that an opponent return is a mistake: long, wide, or into the net when the net rule covers the opponent.")]
    [SerializeField, Range(0f, 1f)] private float opponentErrorChance = 0.1f;
    [Tooltip("Extra mistake chance per hit in the current rally, so long rallies end sooner.")]
    [SerializeField, Range(0f, 0.2f)] private float opponentErrorPerRallyHit = 0.015f;
    [SerializeField, Range(0f, 1f)] private float maxOpponentErrorChance = 0.35f;

    [Header("Point messages")]
    [SerializeField] private string netByPlayerText = "Red";
    [SerializeField] private string netByOpponentText = "¡Punto!";
    [SerializeField] private string outByPlayerText = "Fuera";
    [SerializeField] private string outByOpponentText = "¡Punto!";
    [SerializeField] private string doubleBounceOnPlayerSideText = "Dos botes";
    [SerializeField] private string doubleBounceOnOpponentSideText = "¡Punto!";
    [SerializeField] private string winnerByPlayerText = "¡Punto!";
    [SerializeField] private string winnerByOpponentText = "Punto rival";
    [Tooltip("Status while waiting for the player to serve (one player).")]
    [SerializeField] private string serveText = "<b>A</b> para sacar";
    [Tooltip("Status during a rally. Empty = nothing on screen, so the player watches the ball.")]
    [SerializeField] private string rallyText = "";
    [Tooltip("Status after the player's good shot (one player). Empty = nothing.")]
    [SerializeField] private string goodShotText = "";
    [Tooltip("Status when the rival returns the ball. Empty = nothing.")]
    [SerializeField] private string opponentReturnText = "";

    [Header("Player and opponent")]
    [SerializeField, Min(0f)] private float playerSpeed = 6f;
    [SerializeField, Min(0f)] private float opponentSpeed = 4.5f;
    [SerializeField, Min(0.1f)] private float hitRadius = 1.25f;
    [SerializeField, Min(1)] private int pointsToWin = 5;
    [Tooltip("Diagnostic: in versus, log to the Console every time a player starts or stops moving with " +
             "the stick: the stick value, seconds since the last point, whether that controller was " +
             "rumbling, and how far the player moved.")]
    [SerializeField] private bool logVersusMovement;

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
    [Tooltip("Title over the score. Empty = hidden.")]
    [SerializeField] private string hudTitle = "";
    [SerializeField] private string playerDisplayName = "Tú";
    [SerializeField] private string opponentDisplayName = "Rival";
    [Tooltip("Text before the clock (e.g. \"Tiempo\"). Empty = only the clock.")]
    [SerializeField] private string remainingTimePrefix = "";

    [Header("Two players (versus)")]
    [Tooltip("{0} = why the point ended (net, out...), {1} = the player who wins it.")]
    [SerializeField] private string versusPointText = "{0} · Punto {1}";
    [Tooltip("The receiver could not return the ball. {0} = the player who wins the point.")]
    [SerializeField] private string versusWinnerText = "¡Punto {0}!";
    [SerializeField] private string netReasonText = "Red";
    [SerializeField] private string outReasonText = "Fuera";
    [SerializeField] private string doubleBounceReasonText = "Dos botes";
    [Tooltip("{0} = the player who serves.")]
    [SerializeField] private string versusServeText = "Saca {0} · <b>A</b>";
    [Tooltip("{0} = the player who hit.")]
    [SerializeField] private string versusGoodShotText = "";
    [Tooltip("{0} = the winner.")]
    [SerializeField] private string versusMatchWinnerText = "¡Gana {0}!";

    [Header("Teams (e.g. 2 against 2)")]
    [Tooltip("Partners split their side's width in lanes, one each; they may go this far (m) into the " +
             "partner's lane. Larger = more freedom, more chance to get in each other's way.")]
    [SerializeField, Min(0f)] private float teamLaneOverlap = 0.6f;
    [Tooltip("In teams, the serve status also says the team. {0} = player who serves, {1} = their team.")]
    [SerializeField] private string teamServeText = "Saca {0} · <b>A</b>";

    /// <summary>The player's racket hit the ball: contact position, outgoing direction, shot power 0-1.</summary>
    public event System.Action<Vector3, Vector3, float> PlayerHitBall;
    /// <summary>The opponent hit the ball: contact position, outgoing direction.</summary>
    public event System.Action<Vector3, Vector3> OpponentHitBall;
    /// <summary>The ball touched the court: position, true when it landed on the player's half.</summary>
    public event System.Action<Vector3, bool> BallBounced;
    public enum NetRule { Off, OpponentOnly, BothPlayers }

    /// <summary>What happens when the match clock runs out.</summary>
    public enum TimeUpRule { EndNow, FinishPoint, SuddenDeathIfTied }

    /// <summary>A shot hit the net and lost the point: contact position, true when the player hit it.</summary>
    public event System.Action<Vector3, bool> BallHitNet;
    /// <summary>A serve was launched from this position.</summary>
    public event System.Action<Vector3> ServeLaunched;
    /// <summary>A point ended: true when the player won it, and how many hits the rally had.</summary>
    public event System.Action<bool, int> PointScored;
    /// <summary>The next point is ready and waits for this player's serve (0 = player 1 / the near side against the AI).</summary>
    public event System.Action<int> ServeReady;

    /// <summary>Waiting for <see cref="ServerIndex"/> to serve (the ball is not in play yet).</summary>
    public bool IsWaitingForServe => matchRunning && waitingForServe && pointPauseRemaining <= 0f;
    /// <summary>The root of a player's rig (player 1 = the First Person Player), or null.</summary>
    public Transform PlayerRootOf(int playerIndex) => RootOf(playerIndex);
    /// <summary>The players on a side (0 = near, 1 = far; against the AI: player 1 alone on the near side).</summary>
    public System.Collections.Generic.IReadOnlyList<int> PlayersOnSide(int side) => sideMembers[Mathf.Clamp(side, 0, 1)];
    /// <summary>True while a match is being played (from its start until it ends).</summary>
    public bool IsMatchRunning => matchRunning;
    /// <summary>Why the last point ended, short (\"Red\", \"Fuera\", \"Dos botes\"), or empty for a winner.</summary>
    public string LastPointReasonText => lastPointReason switch
    {
        PointReason.Net => netReasonText,
        PointReason.Out => outReasonText,
        PointReason.DoubleBounce => doubleBounceReasonText,
        _ => "",
    };
    private PointReason lastPointReason = PointReason.Winner;

    /// <summary>Points of the near-side player (player 1).</summary>
    public int PlayerPoints => playerPoints;
    /// <summary>Points of the far side: the AI opponent, or player 2 in a versus match.</summary>
    public int OpponentPoints => opponentPoints;
    public override int PointsToWin => pointsToWin;
    // In a versus match the shared result screen ranks both players instead of "you vs rival".
    public override bool HasOpponent => !versus;
    public override int PlayerScore(IMinigameContext minigameContext) => playerPoints;
    // In teams each point is credited to one player of the winning side (see AwardPoint), so the result
    // screen's team totals (the sum of their players) are the team's points.
    public override int ScoreOf(IMinigameContext minigameContext, int playerIndex) =>
        teams ? (minigameContext != null ? minigameContext.ScoreOf(playerIndex) : 0)
        : playerIndex == 0 ? playerPoints : versus && playerIndex == 1 ? opponentPoints : 0;

    /// <summary>
    /// The match running now has people on both sides: player 1 against player 2, or two teams
    /// (<see cref="IsTeams"/>). Side 0 is the near side (player 1's), side 1 the far side.
    /// </summary>
    public bool IsVersus => versus;
    /// <summary>The side that serves the next point (0 = near, 1 = far).</summary>
    public int ServingSide => servingNear ? 0 : 1;
    /// <summary>The match running now is two teams (e.g. 2 against 2).</summary>
    public bool IsTeams => teams;
    /// <summary>The next match has people on both sides (chosen in the waiting menu).</summary>
    public bool VersusRequested => requestedMode != PlayerMode.Solo;

    /// <summary>Side of a player in this match: 0 near, 1 far, -1 not playing.</summary>
    public int SideOf(int playerIndex)
    {
        for (int side = 0; side < 2; side++)
            if (sideMembers[side].Contains(playerIndex)) return side;
        return -1;
    }

    /// <summary>The players on one side (0 near, 1 far), in seat order.</summary>
    public System.Collections.Generic.IReadOnlyList<int> MembersOf(int side) => sideMembers[Mathf.Clamp(side, 0, 1)];

    /// <summary>A side's name: the team ("Equipo A"), the player in a 1 against 1, or "Tú"/"Rival" against the AI.</summary>
    public string SideLabel(int side)
    {
        side = Mathf.Clamp(side, 0, 1);
        if (teams && Players != null) return Players.TeamName(TeamOfSide(side));
        return SideName(side);
    }

    /// <summary>A side's color: the team's, or the player's.</summary>
    public Color SideColor(int side)
    {
        side = Mathf.Clamp(side, 0, 1);
        if (teams && Players != null) return Players.TeamColor(TeamOfSide(side));
        return PlayerRoster.ColorOf(side);
    }

    /// <summary>The racket hands of every player on one side (for rumble).</summary>
    public System.Collections.Generic.IEnumerable<JoyConCylinderMover> RacketHandsOfSide(int side)
    {
        foreach (PlayerRacket racket in playerRackets)
            if (racket.hand != null && (racket.farSide ? 1 : 0) == side) yield return racket.hand;
    }

    private int TeamOfSide(int side) => side == 0 ? nearTeam : 1 - nearTeam;
    /// <summary>Player who made the last hit (0 = near side, 1 = far side in versus).</summary>
    public int LastHitterIndex { get; private set; }
    /// <summary>The hand controller holding the racket of the last hit, for rumble.</summary>
    public JoyConCylinderMover LastHitHand { get; private set; }
    /// <summary>
    /// Player who serves the next point (always 0 against the AI). The serve alternates sides every
    /// point and, in teams, goes round each side's players: A1, B1, A2, B2...
    /// </summary>
    public int ServerIndex
    {
        get
        {
            int side = servingNear ? 0 : 1;
            System.Collections.Generic.List<int> members = sideMembers[side];
            if (!versus || members.Count == 0) return side == 0 || !versus ? 0 : 1;
            return members[sideServeTurns[side] % members.Count];
        }
    }
    /// <summary>The near-side player's root (the First Person Player).</summary>
    public Transform PlayerRoot => player;
    /// <summary>The AI opponent's body (its look is reused for the players' bodies in versus).</summary>
    public Transform OpponentRoot => opponent;
    public float NetZ => netZ;

    /// <summary>Display name: "Tú"/"Rival" against the AI, the player names in versus.</summary>
    public string SideName(int playerIndex) => versus ? PlayerRoster.NameOf(playerIndex)
        : playerIndex == 0 ? playerDisplayName : opponentDisplayName;

    /// <summary>The hand controller holding this player's racket (the first one with two rackets).</summary>
    public JoyConCylinderMover RacketHandOf(int playerIndex)
    {
        foreach (PlayerRacket racket in playerRackets)
            if (racket.playerIndex == playerIndex && racket.hand != null) return racket.hand;
        return null;
    }

    /// <summary>
    /// Asks for a two-player match (player 2 on the far side instead of the AI). It is used from the
    /// next match on, when two players joined (<see cref="MinigamePlayers"/>) and player 2 has a rig.
    /// </summary>
    public void SetVersus(bool twoPlayers) => SetPlayerMode(twoPlayers ? PlayerMode.Multiplayer : PlayerMode.Solo);

    // ---- Player count option of the start menu -----------------------------------------------------

    public override Transform FirstPersonPlayer => player;
    /// <summary>The players' bodies copy the AI opponent's look.</summary>
    public override Transform PlayerBodyTemplate => opponent;
    public override void SetMultiplayerMode(bool multiplayer) => SetVersus(multiplayer);

    /// <summary>
    /// Solo: player 1 against the AI. Multiplayer: player 1 against player 2. Teams: the lobby's two
    /// teams face each other, player 1's team on the near side, partners side by side.
    /// </summary>
    public override void SetPlayerMode(PlayerMode mode)
    {
        requestedMode = mode;
        bool people = mode != PlayerMode.Solo;
        ApplyOpponentVisibility(people);
        SetHandStickMovement(!people && !OneControllerEach);
        WatchRoster(people);
        // Players see where they will stand while they join and pick teams.
        if (!matchRunning) ArrangeSides(mode);
        lastHudPlayerPoints = int.MinValue;
        RefreshHudUI();
    }

    /// <summary>Player 2 stands where player 1 does, mirrored across the net, facing them.</summary>
    public override bool TryGetSpawnPose(int playerIndex, out Vector3 position, out Quaternion rotation)
    {
        if (playerIndex != 1 || player == null) return base.TryGetSpawnPose(playerIndex, out position, out rotation);
        Vector3 near = player.position;
        position = new Vector3(-near.x, near.y, 2f * netZ - near.z);
        rotation = Quaternion.Euler(0f, 180f, 0f) * player.rotation;
        return true;
    }

    /// <summary>
    /// The match moves player 2 from whichever controller they hold (<see cref="MoveVersusPlayers"/>), not
    /// the copied left hand's stick target, which would also slide the wrong way on the far side.
    /// </summary>
    public override void ConfigureCopiedRig(PlayerRig rig, int playerIndex)
    {
        foreach (JoyConCylinderMover hand in rig.GetComponentsInChildren<JoyConCylinderMover>(true))
            hand.StickMovesTarget = false;
    }
    public override int OpponentScore => opponentPoints;
    public override bool IsClockPaused => TimerPausedUntilNextServe;

    /// <summary>Fired once when the clock runs out and the match goes on (Time Up Rule); the text to announce.</summary>
    public event System.Action<string> OvertimeStarted;
    /// <summary>The clock ran out and the match goes on until a point is scored.</summary>
    public bool InOvertime => overtime;

    private bool overtime;
    private int pointsAtOvertime;

    /// <summary>Overtime's point has been scored: the match ends once its point pause is over.</summary>
    private bool OvertimeDecided => overtime && playerPoints + opponentPoints != pointsAtOvertime;

    /// <summary>Time Up Rule: plays on after the clock (the point in play, or a deciding point when tied).</summary>
    public override bool KeepPlayingAfterTime(IMinigameContext minigameContext)
    {
        if (!matchRunning || timeUpRule == TimeUpRule.EndNow) return false;
        if (!overtime)
        {
            if (timeUpRule == TimeUpRule.SuddenDeathIfTied && playerPoints != opponentPoints) return false;
            if (timeUpRule == TimeUpRule.FinishPoint && clearLead > 0 && Mathf.Abs(playerPoints - opponentPoints) >= clearLead)
                return false;
            overtime = true;
            pointsAtOvertime = playerPoints + opponentPoints;
            lastHudRemainingSeconds = int.MinValue;
            OvertimeStarted?.Invoke(timeUpRule == TimeUpRule.SuddenDeathIfTied ? suddenDeathText : lastPointText);
            RefreshHudUI();
            return true;
        }
        // Still playing it, or showing the point that decided it.
        return !OvertimeDecided || pointPauseRemaining > 0f;
    }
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
    private const string DifficultyKey = "Tennis.Difficulty";
    private int difficultyIndex = -1;

    // ---- Difficulty (against the AI) ----------------------------------------------------------------

    /// <summary>The chosen level (0 = the first in Difficulty Levels); remembered between sessions.</summary>
    public int DifficultyIndex
    {
        get
        {
            int count = difficultyLevels != null ? difficultyLevels.Length : 0;
            if (count == 0) return 0;
            if (difficultyIndex < 0) difficultyIndex = PlayerPrefs.GetInt(DifficultyKey, defaultDifficulty);
            return difficultyIndex = Mathf.Clamp(difficultyIndex, 0, count - 1);
        }
    }

    /// <summary>The chosen level's settings (a default Normal when none are set).</summary>
    public DifficultyLevel Difficulty =>
        difficultyLevels != null && difficultyLevels.Length > 0 ? difficultyLevels[DifficultyIndex] : fallbackDifficulty;

    private static readonly DifficultyLevel fallbackDifficulty = new DifficultyLevel();

    private static readonly string[] autoDifficultyIcons = { "\U0001F60A", "\U0001F601", "\U0001F605", "\U0001F60E" };
    private static readonly Color[] autoDifficultyColors =
    {
        new Color(0.45f, 0.9f, 0.4f), new Color(1f, 0.85f, 0.25f), new Color(1f, 0.55f, 0.2f), new Color(1f, 0.32f, 0.32f)
    };

    /// <summary>The chosen level's emoji and color (its own, or by its place in the list: easy = green... hard = red).</summary>
    public void DifficultyLook(out string icon, out Color color)
    {
        int count = difficultyLevels != null ? difficultyLevels.Length : 0;
        DifficultyLevel level = Difficulty;
        // Spread the automatic looks over the list, so 3 or 5 levels still go from green to red.
        int slot = count <= 1 ? 1 : Mathf.RoundToInt(DifficultyIndex * (autoDifficultyColors.Length - 1f) / (count - 1f));
        icon = string.IsNullOrEmpty(level.icon) ? autoDifficultyIcons[slot] : level.icon;
        color = level.color.a > 0f ? level.color : autoDifficultyColors[slot];
    }

    /// <summary>The chosen level for menus: emoji and name in its color (rich text).</summary>
    public string DifficultyLabel
    {
        get
        {
            DifficultyLook(out string icon, out Color color);
            return $"{icon} <color=#{ColorUtility.ToHtmlStringRGB(color)}>{Difficulty.name}</color>";
        }
    }
    public event System.Action DifficultyChanged;

    public void SetDifficulty(int index)
    {
        int count = difficultyLevels != null ? difficultyLevels.Length : 0;
        if (count == 0) return;
        difficultyIndex = ((index % count) + count) % count;
        PlayerPrefs.SetInt(DifficultyKey, difficultyIndex);
        DifficultyChanged?.Invoke();
    }

    public void CycleDifficulty() => SetDifficulty(DifficultyIndex + 1);

    /// <summary>
    /// The level as the AI plays it right now: when the player trails by Catch Up Gap points it eases off
    /// toward gentler settings (never harder than chosen).
    /// </summary>
    private DifficultyLevel EffectiveDifficulty()
    {
        DifficultyLevel level = Difficulty;
        float ease = catchUpGap > 0 && opponentPoints - playerPoints >= catchUpGap ? catchUpEase : 0f;
        if (ease <= 0f) return level;
        easedDifficulty.name = level.name;
        easedDifficulty.speed = Mathf.Lerp(level.speed, Mathf.Min(level.speed, 0.85f), ease);
        easedDifficulty.reaction = Mathf.Lerp(level.reaction, Mathf.Max(level.reaction, 0.2f), ease);
        easedDifficulty.anticipation = level.anticipation * (1f - ease);
        easedDifficulty.aim = level.aim * (1f - ease);
        easedDifficulty.pace = Mathf.Lerp(level.pace, Mathf.Min(level.pace, 0.9f), ease);
        easedDifficulty.variety = level.variety * (1f - ease);
        easedDifficulty.mistakes = Mathf.Lerp(level.mistakes, Mathf.Max(level.mistakes, 1.5f), ease);
        return easedDifficulty;
    }

    private readonly DifficultyLevel easedDifficulty = new DifficultyLevel();

    /// <summary>
    /// Each player holds one controller (versus, teams, or 1 player with the "one controller" choice): the
    /// match moves them from that controller's stick and their racket is in the hand holding it.
    /// </summary>
    public bool OneControllerEach => PlayerRoster.Setup == ControllerSetup.Single && Players != null;

    /// <summary>One of the player's rackets and its motion this tick.</summary>
    private sealed class PlayerRacket
    {
        public Transform point;
        public JoyConCylinderMover hand;
        public int playerIndex;
        // Far side (player 2 in versus): it hits balls that travel toward +z and sends them back toward -z.
        public bool farSide;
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
        if (versus || OneControllerEach)
        {
            BuildVersusRackets();
            return;
        }
        if (racketHands != RacketHands.Left && playerRacketPoint != null)
            playerRackets.Add(NewRacket(playerRacketPoint, leftHand: false, playerIndex: 0, farSide: false));
        if (racketHands != RacketHands.Right)
        {
            Transform left = EnsureLeftRacketPoint();
            if (left != null)
                playerRackets.Add(NewRacket(left, leftHand: true, playerIndex: 0, farSide: false));
            else if (playerRacketPoint != null)
                playerRackets.Add(NewRacket(playerRacketPoint, leftHand: false, playerIndex: 0, farSide: false));
        }
    }

    /// <summary>One racket per player on either side, on the hand that holds their controller.</summary>
    private void BuildVersusRackets()
    {
        for (int side = 0; side < 2; side++)
            foreach (int i in sideMembers[side])
            {
                PlayerRig rig = Players != null ? Players.RigOf(i) : null;
                if (rig == null) continue;
                Player owner = PlayerRoster.Get(i);
                bool left = owner != null && !owner.HasHand(false) && owner.HasHand(true);
                Transform point = RacketPointOf(rig.transform, left);
                if (point == null && left)
                {
                    left = false;
                    point = RacketPointOf(rig.transform, false);
                }
                if (point != null) playerRackets.Add(NewRacket(point, left, i, farSide: side == 1));
            }
    }

    // ---- Sides and where everyone stands -----------------------------------------------------------

    /// <summary>
    /// Who plays on each side: player 1 alone (against the AI), player 1 and player 2, or the players
    /// of each team (player 1's team on the near side).
    /// </summary>
    private void RefreshSides(PlayerMode mode)
    {
        sideMembers[0].Clear();
        sideMembers[1].Clear();
        Player first = PlayerRoster.Get(0);
        nearTeam = first != null ? Mathf.Clamp(first.Team, 0, 1) : 0;
        if (mode == PlayerMode.Teams)
        {
            for (int i = 0; i < PlayerRoster.Count; i++)
            {
                if (RootOf(i) == null) continue;
                Player member = PlayerRoster.Get(i);
                sideMembers[member != null && member.Team == nearTeam ? 0 : 1].Add(i);
            }
            return;
        }
        sideMembers[0].Add(0);
        if (mode == PlayerMode.Multiplayer && RootOf(1) != null) sideMembers[1].Add(1);
    }

    /// <summary>The root of a player's rig: player 1's is the First Person Player.</summary>
    private Transform RootOf(int playerIndex)
    {
        if (playerIndex == 0) return player;
        PlayerRig rig = Players != null ? Players.RigOf(playerIndex) : null;
        return rig != null ? rig.transform : null;
    }

    /// <summary>
    /// Puts every player where they play: player 1 where the First Person Player was placed in the scene
    /// and player 2 mirrored across the net; in teams, each side's players share the width in lanes
    /// (left to right from their own point of view, in seat order). Also sets the lanes they can move in.
    /// </summary>
    private void ArrangeSides(PlayerMode mode)
    {
        if (player == null) return;
        if (!homeCaptured)
        {
            homeCaptured = true;
            homePosition = player.position;
            homeRotation = player.rotation;
        }
        RefreshSides(mode);
        sideZ[0] = homePosition.z;
        sideZ[1] = 2f * netZ - homePosition.z;

        for (int side = 0; side < 2; side++)
        {
            System.Collections.Generic.List<int> members = sideMembers[side];
            int count = members.Count;
            // Looking from the far side, its players' right is world -x.
            float toWorld = side == 0 ? 1f : -1f;
            Quaternion rotation = side == 0 ? homeRotation : Quaternion.Euler(0f, 180f, 0f) * homeRotation;
            for (int k = 0; k < count; k++)
            {
                int index = members[k];
                Transform root = RootOf(index);
                if (root == null || index >= laneMin.Length) continue;
                float x;
                if (count == 1)
                {
                    x = toWorld * homePosition.x;
                    laneMin[index] = -halfCourtWidth;
                    laneMax[index] = halfCourtWidth;
                }
                else
                {
                    float width = 2f * halfCourtWidth / count;
                    float from = -halfCourtWidth + width * k - teamLaneOverlap;
                    float to = -halfCourtWidth + width * (k + 1) + teamLaneOverlap;
                    x = toWorld * (-halfCourtWidth + width * (k + 0.5f));
                    laneMin[index] = Mathf.Max(-halfCourtWidth, Mathf.Min(toWorld * from, toWorld * to));
                    laneMax[index] = Mathf.Min(halfCourtWidth, Mathf.Max(toWorld * from, toWorld * to));
                }
                root.SetPositionAndRotation(new Vector3(x, homePosition.y, sideZ[side]), rotation);
            }
        }
    }

    /// <summary>While people play, joining, leaving and team changes move them to their place (between matches).</summary>
    private void WatchRoster(bool watch)
    {
        if (watch == watchingRoster) return;
        watchingRoster = watch;
        if (watch)
        {
            PlayerRoster.Changed += OnPlayersChanged;
            if (Players != null) Players.RigsChanged += OnPlayersChanged;
        }
        else
        {
            PlayerRoster.Changed -= OnPlayersChanged;
            if (Players != null) Players.RigsChanged -= OnPlayersChanged;
        }
    }

    private void OnPlayersChanged()
    {
        if (!matchRunning && this != null) ArrangeSides(requestedMode);
    }

    private void OnDestroy() => WatchRoster(false);

    private PlayerRacket NewRacket(Transform point, bool leftHand, int playerIndex, bool farSide) => new PlayerRacket
    {
        point = point,
        hand = point != null ? point.GetComponentInParent<JoyConCylinderMover>() : null,
        playerIndex = playerIndex,
        farSide = farSide,
        leftHand = leftHand,
        // A left-handed swing uses the mirrored faces.
        forehand = leftHand ? Mirrored(forehandHitArea) : forehandHitArea,
        backhand = leftHand ? Mirrored(backhandHitArea) : backhandHitArea,
    };

    /// <summary>
    /// A rig's racket contact point for one hand. Player 1's rig uses the assigned points; a copy of it
    /// (player 2) uses the object at the same place in its hierarchy.
    /// </summary>
    private Transform RacketPointOf(Transform rigRoot, bool leftHand)
    {
        if (rigRoot == player) return leftHand ? EnsureLeftRacketPoint() : playerRacketPoint;
        Transform right = Counterpart(rigRoot, playerRacketPoint);
        if (!leftHand) return right;
        if (copiedLeftPoints.TryGetValue(rigRoot, out Transform cached) && cached != null) return cached;
        Transform left = Counterpart(rigRoot, leftRacketPoint);
        if (left == null) left = CreateLeftRacketPoint(right, rigRoot);
        copiedLeftPoints[rigRoot] = left;
        return left;
    }

    /// <summary>The object in <paramref name="copyRoot"/> at the path <paramref name="reference"/> has under the player root.</summary>
    private Transform Counterpart(Transform copyRoot, Transform reference)
    {
        if (copyRoot == null || reference == null || player == null || !reference.IsChildOf(player)) return null;
        if (reference == player) return copyRoot;
        string path = reference.name;
        for (Transform parent = reference.parent; parent != null && parent != player; parent = parent.parent)
            path = parent.name + "/" + path;
        return copyRoot.Find(path);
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
        leftRacketPoint = CreateLeftRacketPoint(playerRacketPoint, null);
        return leftRacketPoint;
    }

    private const string LeftRacketPointName = "Left Racket Contact Point";

    /// <summary>A contact point on the left hand at the same pose the right point has on the right hand.</summary>
    private Transform CreateLeftRacketPoint(Transform rightPoint, Transform rigRoot)
    {
        if (rightPoint == null) return null;
        JoyConCylinderMover rightHand = rightPoint.GetComponentInParent<JoyConCylinderMover>();
        JoyConCylinderMover leftHand = null;
        Transform searchRoot = rigRoot != null ? rigRoot
            : rightHand != null && rightHand.transform.parent != null ? rightHand.transform.parent : transform;
        foreach (JoyConCylinderMover mover in searchRoot.GetComponentsInChildren<JoyConCylinderMover>(true))
            if (mover.IsLeftController) { leftHand = mover; break; }
        if (leftHand == null || rightHand == null)
        {
            Debug.LogWarning("TennisMinigame: no left controller found for the left racket; using the right one.", this);
            return null;
        }

        // A copied rig may already carry one (copied from player 1's).
        Transform existing = leftHand.transform.Find(LeftRacketPointName);
        if (existing != null) return existing;

        Transform point = new GameObject(LeftRacketPointName).transform;
        point.SetParent(leftHand.transform, false);
        // Same pose relative to its hand as the right racket point (both hands share the model layout).
        Vector3 localPosition = rightHand.transform.InverseTransformPoint(rightPoint.position);
        Quaternion localRotation = Quaternion.Inverse(rightHand.transform.rotation) * rightPoint.rotation;
        point.localPosition = Vector3.Scale(localPosition,
            Divide(rightHand.transform.lossyScale, leftHand.transform.lossyScale));
        point.localRotation = localRotation;
        return point;
    }

    private static Vector3 Divide(Vector3 a, Vector3 b) => new Vector3(
        Mathf.Approximately(b.x, 0f) ? 1f : a.x / b.x,
        Mathf.Approximately(b.y, 0f) ? 1f : a.y / b.y,
        Mathf.Approximately(b.z, 0f) ? 1f : a.z / b.z);

    private IMinigameContext context;
    private Vector3 ballVelocity;
    private Vector3 playerStart;
    private Vector3 opponentStart;
    private CharacterStandIn opponentStandIn;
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
    private bool lastHudVersus;
    // Versus: people play the far side instead of the AI (player 2, or a team).
    private bool versus;
    private bool teams;
    private PlayerMode requestedMode;
    private bool matchRunning;
    private bool watchingRoster;
    private int nearTeam;
    private readonly System.Collections.Generic.List<int>[] sideMembers =
        { new System.Collections.Generic.List<int>(), new System.Collections.Generic.List<int>() };
    private readonly int[] sideServeTurns = new int[2];
    private readonly int[] lastHitterOfSide = { -1, -1 };
    private readonly float[] sideZ = new float[2];
    private readonly float[] laneMin = new float[PlayerRoster.MaxSupportedPlayers];
    private readonly float[] laneMax = new float[PlayerRoster.MaxSupportedPlayers];
    private bool homeCaptured;
    private Vector3 homePosition;
    private Quaternion homeRotation;
    private bool servingNear = true;
    private MinigamePlayers players;
    private readonly System.Collections.Generic.Dictionary<Transform, Transform> copiedLeftPoints =
        new System.Collections.Generic.Dictionary<Transform, Transform>();

    private MinigamePlayers Players => players != null ? players : players = GetComponent<MinigamePlayers>();

    private enum PointReason { Net, Out, DoubleBounce, Winner }

    private void Awake()
    {
        SetBallVisible(false);
    }

    /// <summary>The AI opponent stands aside while player 2 plays the far side.</summary>
    private void ApplyOpponentVisibility(bool twoPlayers)
    {
        if (opponent != null && opponent.gameObject.activeSelf == twoPlayers)
            opponent.gameObject.SetActive(!twoPlayers);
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
        // The First Person Player's X button is also wired here (UnityEvent in the prefab): a press
        // during a match (or its pause) would hide the HUD and freeze the ball, so it is ignored then.
        MinigameStartMenu menu = GetComponent<MinigameStartMenu>();
        if (menu != null && (menu.IsMatchRunning || menu.IsPaused)) return;
        Debug.Log("Resetting TennisMinigame for menu");
        showHud = false;
        waitingForServe = false;
        serveRequested = false;
        pointPauseRemaining = 0f;
        TimerPausedUntilNextServe = false;
        overtime = false;
        ballVelocity = Vector3.zero;
        SetBallVisible(false);
        matchRunning = false;
        ApplyOpponentVisibility(VersusRequested);
        SetHandStickMovement(!VersusRequested && !OneControllerEach);
        ArrangeSides(requestedMode);
        RefreshHudUI();
    }

    /// <summary>Requests a manual serve; ignored during rallies and point pauses.</summary>
    public void RequestServe()
    {
        if (waitingForServe && context != null)
            serveRequested = true;
    }

    public override void PrepareForMenus() => ConfigurePlayerStickMovement(false);
    public override void OnPrimaryButton() => RequestServe();

    /// <summary>In versus only the player who has the serve can serve.</summary>
    public override void OnPrimaryButton(int playerIndex)
    {
        if (playerIndex == (versus ? ServerIndex : 0)) RequestServe();
    }

    /// <summary>
    /// UnityEvent bridge for the right Joy-Con A button's manual serve (wired in the First Person Player).
    /// Ignored in versus: every copy of the hands calls it, so the start menu's per-player
    /// <see cref="OnPrimaryButton(int)"/> decides who may serve instead.
    /// </summary>
    public void HandleServeButtonPressed()
    {
        if (!versus) RequestServe();
    }

    protected override void OnBegin(IMinigameContext minigameContext)
    {
        context = minigameContext;
        TimerPausedUntilNextServe = false;
        overtime = false;
        if (!ValidateReferences())
        {
            Debug.LogError("TennisMinigame needs Player, Opponent, Ball, and both racket points assigned.", this);
            context.Complete("Configuración de tenis incompleta");
            return;
        }

        // Everyone to their place; people on the far side only if someone is there.
        PlayerMode mode = Players != null ? requestedMode : PlayerMode.Solo;
        ArrangeSides(mode);
        versus = mode != PlayerMode.Solo && sideMembers[1].Count > 0;
        teams = versus && mode == PlayerMode.Teams;
        if (mode != PlayerMode.Solo && !versus)
        {
            Debug.LogWarning("TennisMinigame: nobody is on the far side (player 2 has no rig, or every player is in " +
                             "one team); playing against the AI.", this);
            ArrangeSides(PlayerMode.Solo);
        }
        matchRunning = true;
        ApplyOpponentVisibility(versus);
        SetHandStickMovement(!versus && !OneControllerEach);
        servingNear = true;
        sideServeTurns[0] = sideServeTurns[1] = 0;
        LastHitterIndex = 0;
        LastHitHand = null;
        playerStart = player.position;
        opponentStart = opponent.position;
        // A character standing in for the AI opponent watches the ball and swings when it hits.
        opponentStandIn = opponent.GetComponent<CharacterStandIn>();
        if (opponentStandIn != null && opponentStandIn.LookAt == null) opponentStandIn.SetLookAt(ball);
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
        if (opponentStandIn != null) opponentStandIn.WindUp = versus ? 0f : OpponentWindUp();
        UpdatePlayerRacketMotion(deltaTime);
        // Versus: each player moves with the stick of the one controller they hold (also while serving).
        if (versus || OneControllerEach) MoveVersusPlayers(deltaTime);
        else MoveSoloDepth(deltaTime);
        if (pointPauseRemaining > 0f)
        {
            pointPauseRemaining -= deltaTime;
            // After the last point of overtime there is no next serve: the match is ending.
            if (pointPauseRemaining <= 0f && !OvertimeDecided) PrepareServe();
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

        if (movePlayerFromContextStick && !versus)
            MovePlayer(minigameContext.Controller.Move, deltaTime);
        if (!versus) MoveOpponent(deltaTime);
        previousBallPosition = ball.position;
        SimulateBall(deltaTime);
        foreach (PlayerRacket racket in playerRackets)
            CheckPlayerRacketHit(racket);
        if (!versus) CheckOpponentHit();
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
        if (!forwardBackMovement) position.z = playerStart.z;
        player.position = position;
    }

    /// <summary>
    /// Versus: each player slides along their baseline with the stick of the controller they hold
    /// (right or left). The hands' own stick target (the left Joy-Con moving the player in 1 player
    /// mode) is switched off meanwhile: see <see cref="SetHandStickMovement"/>.
    /// </summary>
    private void MoveVersusPlayers(float deltaTime)
    {
        for (int side = 0; side < 2; side++)
            foreach (int i in sideMembers[side])
            {
                Transform root = RootOf(i);
                MotionDevice device = PlayerRoster.Get(i)?.Primary;
                if (root == null || !float.IsFinite(root.position.x)) continue;
                bool hasStick = device != null && device.IsConnected && device.HasPrimaryStick;
                Vector2 stick = hasStick ? PlayerRigBuilder.StickWithDeadzone(device, VersusStickDeadzone) : Vector2.zero;
                bool moving = stick.x != 0f;
                if (logVersusMovement && hasStick && i < versusMoving.Length) LogVersusMovement(i, moving, device.PrimaryStick, root.position.x);
                Vector3 position = root.position;
                // The far side faces the other way: their right is world -x.
                float sideways = (side == 0 ? 1f : -1f) * stick.x;
                // In teams each partner keeps to their lane (the whole width when alone on their side).
                if (moving) position.x = Mathf.Clamp(position.x + sideways * playerSpeed * deltaTime, laneMin[i], laneMax[i]);
                position.z = DepthStep(side, position.z, stick.y, deltaTime);
                if (position != root.position) root.position = position;
            }
    }

    /// <summary>
    /// 1 player with a pair: the left Joy-Con's stick already slides them sideways (its stick target);
    /// this adds its up/down, toward the net and back.
    /// </summary>
    private void MoveSoloDepth(float deltaTime)
    {
        if (player == null) return;
        Player first = PlayerRoster.Get(0);
        MotionDevice device = first != null ? first.Left ?? first.Primary : null;
        bool hasStick = device != null && device.IsConnected && device.HasPrimaryStick;
        float stickY = hasStick ? PlayerRigBuilder.StickWithDeadzone(device, VersusStickDeadzone).y : 0f;
        Vector3 position = player.position;
        position.z = DepthStep(0, position.z, stickY, deltaTime);
        if (position != player.position) player.position = position;
    }

    /// <summary>
    /// Where a player on <paramref name="side"/> stands toward the net or back after this frame: stick up steps
    /// toward the net (within Forward Reach / Back Reach of their starting line). Between points and while
    /// waiting for the serve they walk back to the line instead (Back To Line Between Points).
    /// </summary>
    private float DepthStep(int side, float z, float stickY, float deltaTime)
    {
        float line = sideZ[side];
        if (!forwardBackMovement) return line;
        float towardNet = side == 0 ? 1f : -1f;
        bool betweenPoints = matchRunning && (waitingForServe || pointPauseRemaining > 0f);
        float speed = playerSpeed * forwardBackSpeed;
        if (backToLineBetweenPoints && (betweenPoints || !matchRunning))
            return Mathf.MoveTowards(z, line, speed * deltaTime);
        // Measured from the line toward the net: never closer than a meter to it.
        float depth = (z - line) * towardNet + stickY * speed * deltaTime;
        float maxForward = Mathf.Min(forwardReach, Mathf.Abs(netZ - line) - 1f);
        depth = Mathf.Clamp(depth, -backReach, Mathf.Max(0f, maxForward));
        return line + depth * towardNet;
    }

    private const float VersusStickDeadzone = 0.2f;

    private readonly bool[] versusMoving = new bool[PlayerRoster.MaxSupportedPlayers];
    private readonly float[] versusMoveStartX = new float[PlayerRoster.MaxSupportedPlayers];
    private float lastPointTime = float.NegativeInfinity;

    private void LogVersusMovement(int i, bool moving, Vector2 stick, float x)
    {
        if (moving == versusMoving[i]) return;
        versusMoving[i] = moving;
        string who = PlayerRoster.NameOf(i);
        if (!moving)
        {
            Debug.Log($"[Tennis] {who} stops: moved {x - versusMoveStartX[i]:+0.00;-0.00;0.00} m along world X.");
            return;
        }
        versusMoveStartX[i] = x;
        JoyConCylinderMover hand = RacketHandOf(i);
        float sincePoint = Time.time - lastPointTime;
        Debug.Log($"[Tennis] {who} starts moving: stick ({stick.x:F2}, {stick.y:F2}), " +
                  (float.IsFinite(sincePoint) ? $"{sincePoint:F2} s after the last point" : "no point yet") +
                  $", {(pointPauseRemaining > 0f ? "between points" : waitingForServe ? "waiting for the serve" : "in play")}" +
                  $", controller rumbling: {(hand != null && hand.IsRumbling ? "yes" : "no")}.");
    }

    /// <summary>
    /// Turns the hands' stick target on or off in every player rig (player 1's left Joy-Con moves the
    /// player in 1 player mode; in versus the match moves both players instead).
    /// </summary>
    public void SetHandStickMovement(bool enabled)
    {
        if (player != null)
            foreach (JoyConCylinderMover hand in player.GetComponentsInChildren<JoyConCylinderMover>(true))
                hand.StickMovesTarget = enabled;
        if (Players == null) return;
        foreach (PlayerRig rig in Players.Rigs)
            if (rig != null)
                foreach (JoyConCylinderMover hand in rig.Movers) hand.StickMovesTarget = enabled;
    }

    private void MoveOpponent(float deltaTime)
    {
        Vector3 position = opponent.position;
        // Lines up its racket (not its body) with the ball: a character holds it to one side.
        float racketOffset = opponentRacketPoint != null ? opponentRacketPoint.position.x - position.x : 0f;
        DifficultyLevel level = EffectiveDifficulty();
        // It reacts like a person: a moment passes before it runs after a ball coming its way.
        bool coming = ballVelocity.z > 0.1f;
        if (coming && !ballWasComing) opponentReactionLeft = level.reaction;
        ballWasComing = coming;
        float ballX = ball.position.x;
        float racketZ = opponentRacketPoint != null ? opponentRacketPoint.position.z : position.z;
        if (coming && level.anticipation > 0f && ball.position.z < racketZ)
        {
            // Better players run to where the ball will be, not where it is.
            float arrival = (racketZ - ball.position.z) / ballVelocity.z;
            ballX = Mathf.Lerp(ballX, ball.position.x + ballVelocity.x * arrival, level.anticipation);
        }
        float targetX = Mathf.Clamp(ballX - racketOffset, -halfCourtWidth, halfCourtWidth);
        if (opponentReactionLeft > 0f) opponentReactionLeft -= deltaTime;
        else position.x = Mathf.MoveTowards(position.x, targetX, opponentSpeed * level.speed * deltaTime);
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
                AwardPoint(toPlayer: !lastHitByPlayer, IsInsideCourt(position) ? PointReason.DoubleBounce : PointReason.Out);
            else
                hitterSideBounced = true;
            return;
        }

        if (receiverSideBounced)
        {
            AwardPoint(toPlayer: lastHitByPlayer, PointReason.DoubleBounce);
            return;
        }
        if (!IsInsideCourt(position))
        {
            AwardPoint(toPlayer: !lastHitByPlayer, PointReason.Out);
            return;
        }
        receiverSideBounced = true;
    }

    /// <summary>True (and the point is awarded) when the ball crossed the net plane below the net top.</summary>
    private bool CheckNet()
    {
        // In versus both players are held to the same rule ("Opponent Only" counts for both).
        bool applies = netRule == NetRule.BothPlayers
            || (netRule == NetRule.OpponentOnly && (versus || !lastHitByPlayer));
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
        AwardPoint(toPlayer: !byPlayer, PointReason.Net);
        return true;
    }

    private float BallRadius => ball == null ? 0f
        : 0.5f * Mathf.Max(ball.lossyScale.x, Mathf.Max(ball.lossyScale.y, ball.lossyScale.z));

    /// <summary>Rolls whether this opponent return is a mistake (grows with rally length).</summary>
    private bool RollOpponentError()
    {
        float chance = Mathf.Min(maxOpponentErrorChance,
            opponentErrorChance + opponentErrorPerRallyHit * RallyHits) * EffectiveDifficulty().mistakes;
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

    /// <summary>The status line for a point won by the near side (<paramref name="toPlayer"/>) or the far side.</summary>
    private string PointMessage(bool toPlayer, PointReason reason)
    {
        if (versus)
        {
            string winner = SideLabel(toPlayer ? 0 : 1);
            if (reason == PointReason.Winner) return SafeFormat(versusWinnerText, winner);
            string why = reason == PointReason.Net ? netReasonText
                : reason == PointReason.Out ? outReasonText
                : doubleBounceReasonText;
            return SafeFormat(versusPointText, why, winner);
        }
        return reason switch
        {
            PointReason.Net => toPlayer ? netByOpponentText : netByPlayerText,
            PointReason.Out => toPlayer ? outByOpponentText : outByPlayerText,
            PointReason.DoubleBounce => toPlayer ? doubleBounceOnOpponentSideText : doubleBounceOnPlayerSideText,
            _ => toPlayer ? winnerByPlayerText : winnerByOpponentText,
        };
    }

    private static string SafeFormat(string format, params object[] values)
    {
        try { return string.Format(format, values); }
        catch (System.FormatException) { return format; }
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

    /// <summary>A player's racket (either side in versus) against the ball.</summary>
    private void CheckPlayerRacketHit(PlayerRacket racket)
    {
        if (pointPauseRemaining > 0f || racket.point == null) return;
        if (racket.hitLocked)
        {
            if (!IsBallInPlayerRacketArea(racket)) racket.hitLocked = false;
            return;
        }

        bool near = !racket.farSide;
        bool ballOnExpectedSide = near ? ball.position.z < netZ : ball.position.z >= netZ;
        bool movingTowardRacket = near ? ballVelocity.z < 0f : ballVelocity.z > 0f;
        if (!ballOnExpectedSide || !movingTowardRacket
            || !TryGetPlayerRacketHitArea(racket, out RacketHitArea activeHitArea))
            return;

        racket.hitLocked = true;
        LastHitByLeftHand = racket.leftHand;
        LastHitterIndex = racket.playerIndex;
        lastHitterOfSide[near ? 0 : 1] = racket.playerIndex;
        LastHitHand = racket.hand;
        status = versus ? SafeFormat(versusGoodShotText, SideName(racket.playerIndex)) : goodShotText;
        Vector3 contact = ball.position;
        BeginShot(byPlayer: near);
        LaunchPlayerBall(racket, activeHitArea);
        AssistPlayerShot(racket.farSide);
        RallyHits++;
        float power = Mathf.Clamp01(ballVelocity.magnitude / Mathf.Max(0.1f, hitSpeed * 1.8f));
        PlayerHitBall?.Invoke(contact, ballVelocity.normalized, power);
    }

    /// <summary>The AI opponent's racket against the ball.</summary>
    private void CheckOpponentHit()
    {
        if (pointPauseRemaining > 0f || opponentRacketPoint == null) return;
        float distance = Vector3.Distance(ball.position, opponentRacketPoint.position);
        if (opponentHitLocked)
        {
            if (distance > hitRadius * 1.6f) opponentHitLocked = false;
            return;
        }
        if (ball.position.z < netZ || ballVelocity.z <= 0f || distance > hitRadius)
            return;

        opponentHitLocked = true;
        LastHitterIndex = 1;
        LastHitHand = null;
        status = opponentReturnText;
        LaunchOpponentShot();
        if (RollOpponentError())
            LaunchOpponentError();
        RallyHits++;
        if (opponentStandIn != null) opponentStandIn.Swing();
        OpponentHitBall?.Invoke(ball.position, ballVelocity.normalized);
    }

    /// <summary>0..1: how far the AI opponent's character winds up as the ball comes to it.</summary>
    private float OpponentWindUp()
    {
        if (!IsBallInPlay || waitingForServe || opponentRacketPoint == null) return 0f;
        bool coming = Vector3.Dot(ballVelocity, opponent.forward) < 0f && ball.position.z > netZ - 2f;
        if (!coming) return 0f;
        return Mathf.InverseLerp(6f, 2f, Vector3.Distance(ball.position, opponentRacketPoint.position));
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
        // Hit Area Forgiveness grows the box (the thin depth a bit more, so quick swings don't slip past).
        float grow = Mathf.Max(1f, hitAreaForgiveness);
        Vector3 expandedHalfExtents = new Vector3(
            Mathf.Max(0.01f, hitArea.halfExtents.x) * grow + ballRadius,
            Mathf.Max(0.01f, hitArea.halfExtents.y) * grow + ballRadius,
            Mathf.Max(0.01f, hitArea.halfExtents.z) * (1f + (grow - 1f) * 2f) + ballRadius);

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

    private float opponentReactionLeft;
    private bool ballWasComing;

    /// <summary>
    /// The AI's return, shaped by the difficulty: how fast and flat (pace), how long or short (variety) and how
    /// far from the player (aim). Fair by construction: it always clears the net, lands inside the lines (by AI
    /// Line Margin) and reaches the player's line no farther from them than they can run in time (Fair Reach).
    /// </summary>
    private void LaunchOpponentShot()
    {
        BeginShot(byPlayer: false);
        DifficultyLevel level = EffectiveDifficulty();
        Vector3 start = ball.position;
        Vector3 me = player != null ? player.position : new Vector3(0f, 0f, nearBaselineZ + 1f);
        float pace = Mathf.Max(0.3f, level.pace);
        float limit = Mathf.Max(0.5f, halfCourtWidth - aiLineMargin);

        // Length: from just past the net to near the baseline.
        float depth = Mathf.Clamp01(0.4f + Random.Range(-0.4f, 0.6f) * level.variety);
        float landingZ = Mathf.Lerp(netZ - 2.5f, nearBaselineZ + aiLineMargin, depth);
        bool lob = Random.value < 0.12f * level.variety;
        float lift = lob ? hitLift * 1.7f : hitLift / pace * Random.Range(1f - 0.2f * level.variety, 1f + 0.2f * level.variety);
        // Raise the arc until it clears the net comfortably and isn't absurdly fast.
        float maxSpeed = hitSpeed * pace * 1.4f;
        float flight = 1f, vz = -hitSpeed;
        for (int i = 0; i < 16; i++)
        {
            flight = FlightTime(start.y, lift);
            vz = (landingZ - start.z) / flight;
            float atNet = (netZ - start.z) / vz;
            float heightAtNet = start.y + lift * atNet - 0.5f * gravity * atNet * atNet;
            if (heightAtNet - BallRadius > netTopY + 0.25f && Mathf.Abs(vz) <= maxSpeed) break;
            lift += 0.4f;
        }

        // Sideways: toward the player, or into the open court the higher the aim.
        float toPlayer = Mathf.Max(0.2f, (me.z - start.z) / vz);
        float reach = playerSpeed * fairReach * toPlayer + hitRadius * 0.8f;
        float openSide = Mathf.Abs(me.x) < 0.5f ? (Random.value < 0.5f ? -1f : 1f) : -Mathf.Sign(me.x);
        float straight = me.x + Random.Range(-0.8f, 0.8f);
        float wanted = Mathf.Lerp(straight, openSide * limit, level.aim * Random.Range(0.5f, 1f));
        wanted = Mathf.Clamp(wanted, me.x - reach, me.x + reach);
        float vx = (wanted - start.x) / toPlayer;
        float landingX = start.x + vx * flight;
        if (Mathf.Abs(landingX) > limit) vx = (Mathf.Clamp(landingX, -limit, limit) - start.x) / flight;
        ballVelocity = new Vector3(vx, lift, vz);
    }

    /// <summary>
    /// Shot assist: looks where the player's shot would land and steers it into the other court (Shot Assist,
    /// Assist Line Margin), over the net (Assist Over Net), at a sensible speed (Player Shot Speed Range) and,
    /// against the AI, a little toward the open side (Aim Away From Rival). The direction the player chose is
    /// kept as much as possible: a shot to the left still goes left, just inside the line.
    /// </summary>
    private void AssistPlayerShot(bool fromFarSide)
    {
        if (versus && !assistInVersus) return;
        Vector3 start = ball.position;
        Vector3 velocity = ballVelocity;
        float toward = fromFarSide ? -1f : 1f;
        float baseline = fromFarSide ? nearBaselineZ : farBaselineZ;

        // Speed along the court, kept in range (and always toward the other side).
        Vector2 flat = new Vector2(velocity.x, velocity.z);
        if (flat.y * toward < 0.5f) flat.y = toward * Mathf.Max(0.5f, Mathf.Abs(flat.y));
        float minSpeed = Mathf.Max(1f, Mathf.Min(playerShotSpeedRange.x, playerShotSpeedRange.y));
        float maxSpeed = Mathf.Max(minSpeed, playerShotSpeedRange.y);
        float speed = Mathf.Clamp(flat.magnitude, minSpeed, maxSpeed);
        flat = flat.normalized * speed;

        // Where it would land as hit.
        float naturalTime = FlightTime(start.y, velocity.y);
        Vector2 natural = new Vector2(start.x + flat.x * naturalTime, start.z + flat.y * naturalTime);

        // Where it should land: inside the lines, past the service area's front, short of the baseline.
        float sideLimit = Mathf.Max(0.3f, halfCourtWidth - assistLineMargin);
        float nearest = Mathf.Min(2f, Mathf.Abs(baseline - netZ) * 0.3f);
        float farthest = Mathf.Max(nearest + 0.5f, Mathf.Abs(baseline - netZ) - assistLineMargin);
        float depth = Mathf.Clamp((natural.y - netZ) * toward, nearest, farthest);
        Vector2 inside = new Vector2(Mathf.Clamp(natural.x, -sideLimit, sideLimit), netZ + depth * toward);
        if (!versus && aimAwayFromRival > 0f && opponent != null)
        {
            // Toward the side of the court the rival is farther from.
            float open = opponent.position.x >= 0f ? -sideLimit : sideLimit;
            inside.x = Mathf.Lerp(inside.x, open, aimAwayFromRival * 0.5f);
        }
        Vector2 target = Vector2.Lerp(natural, inside, shotAssist);
        bool landsIn = Mathf.Abs(natural.x) <= sideLimit && (natural.y - netZ) * toward >= nearest
                       && (natural.y - netZ) * toward <= farthest;
        bool nudged = !versus && aimAwayFromRival > 0f && shotAssist > 0f;
        // A good shot at a sensible speed that clears the net flies exactly as hit.
        if (landsIn && !nudged && Mathf.Approximately(speed, new Vector2(velocity.x, velocity.z).magnitude)
            && (!assistOverNet || ClearsNet(start, velocity))) return;
        if (landsIn && !nudged) target = natural;

        // Fly there at that speed: the flight time sets the arc; lengthen it until the ball clears the net.
        float distance = Vector2.Distance(new Vector2(start.x, start.z), target);
        float time = Mathf.Max(0.25f, distance / speed);
        float drop = start.y - ballGroundY;
        float lift = 0f;
        for (int i = 0; i < 20; i++)
        {
            lift = (0.5f * gravity * time * time - drop) / time;
            float vz = (target.y - start.z) / time;
            if (!assistOverNet || Mathf.Abs(vz) < 0.01f) break;
            float atNet = (netZ - start.z) / vz;
            if (atNet <= 0f || atNet >= time) break;
            float heightAtNet = start.y + lift * atNet - 0.5f * gravity * atNet * atNet;
            if (heightAtNet - BallRadius > netTopY + 0.2f) break;
            time *= 1.1f;
        }
        Vector3 assisted = new Vector3((target.x - start.x) / time, lift, (target.y - start.z) / time);
        ballVelocity = assisted;
    }

    /// <summary>True when a ball launched from <paramref name="start"/> at <paramref name="velocity"/> passes over the net.</summary>
    private bool ClearsNet(Vector3 start, Vector3 velocity)
    {
        if (Mathf.Abs(velocity.z) < 0.01f) return false;
        float atNet = (netZ - start.z) / velocity.z;
        if (atNet <= 0f) return true;
        float height = start.y + velocity.y * atNet - 0.5f * gravity * atNet * atNet;
        return height - BallRadius > netTopY + 0.1f;
    }

    /// <summary>Seconds a ball launched upward at <paramref name="lift"/> from <paramref name="height"/> takes to reach the court.</summary>
    private float FlightTime(float height, float lift)
    {
        float drop = Mathf.Max(0f, height - ballGroundY);
        return Mathf.Max(0.1f, (lift + Mathf.Sqrt(lift * lift + 2f * gravity * drop)) / Mathf.Max(0.01f, gravity));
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

        // The ball always goes toward the other side: +z from the near side, -z from the far side.
        float towardOtherSide = racket.farSide ? -1f : 1f;
        Vector3 shotForward = (areaRotation * Vector3.forward).normalized;
        if (shotForward.sqrMagnitude < 0.0001f)
            shotForward = Vector3.forward * towardOtherSide;
        if (shotForward.z * towardOtherSide < 0f)
            shotForward = -shotForward;

        Vector3 swing = Vector3.ClampMagnitude(racket.velocity, maxRacketSwingSpeed);
        ballVelocity = shotForward * hitSpeed;
        // Off-center contact sends the ball toward the hitter's own left or right (mirrored on the far side).
        ballVelocity.x += placement * towardOtherSide * hitSpeed * racketPlacementInfluence
            + swing.x * racketSwingInfluence;
        ballVelocity.y = Mathf.Max(0.5f, ballVelocity.y + hitLift
            - verticalPlacement * hitLift * 0.3f + swing.y * racketSwingInfluence);
        ballVelocity.z = towardOtherSide * Mathf.Max(hitSpeed * 0.25f,
            towardOtherSide * (ballVelocity.z + swing.z * racketSwingInfluence));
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
                AwardPoint(toPlayer: lastHitByPlayer, PointReason.Winner);
            else
                AwardPoint(toPlayer: !lastHitByPlayer, PointReason.Out);
        }
    }

    /// <summary>A point for the near side (<paramref name="toPlayer"/>: player 1) or the far side (AI or player 2).</summary>
    private void AwardPoint(bool toPlayer, PointReason reason)
    {
        if (pointPauseRemaining > 0f) return;
        lastPointTime = Time.time;
        int winningSide = toPlayer ? 0 : 1;
        if (toPlayer) playerPoints++;
        else opponentPoints++;
        if (toPlayer || versus)
        {
            // The point goes to one player of the winning side: the last of them to hit, or the first of
            // them (1 against 1: always that player). Team totals then equal the team's points.
            context.AddScore(PointCreditOf(winningSide), 1);
            TimerPausedUntilNextServe = true;
        }
        lastPointReason = reason;
        status = PointMessage(toPlayer, reason);
        // Versus: the serve alternates sides every point, and goes round each side's players.
        if (versus)
        {
            sideServeTurns[servingNear ? 0 : 1]++;
            servingNear = !servingNear;
        }
        pointPauseRemaining = pointPause;
        foreach (PlayerRacket racket in playerRackets) racket.hitLocked = false;
        opponentHitLocked = false;
        SetBallVisible(false);
        PointScored?.Invoke(toPlayer, RallyHits);

        if (playerPoints >= pointsToWin)
        {
            matchRunning = false;
            Finish(context.Score, versus ? SafeFormat(versusMatchWinnerText, SideLabel(0)) : "¡Ganaste el partido!");
        }
        else if (opponentPoints >= pointsToWin)
        {
            matchRunning = false;
            Finish(context.Score, versus ? SafeFormat(versusMatchWinnerText, SideLabel(1)) : "El rival ganó el partido");
        }
    }

    /// <summary>The player of <paramref name="side"/> credited with a point it won.</summary>
    private int PointCreditOf(int side)
    {
        System.Collections.Generic.List<int> members = sideMembers[side];
        int last = lastHitterOfSide[side];
        if (last >= 0 && members.Contains(last)) return last;
        return members.Count > 0 ? members[0] : side;
    }

    private void PrepareServe()
    {
        pointPauseRemaining = 0f;
        BeginShot(byPlayer: servingNear);
        foreach (PlayerRacket racket in playerRackets) racket.hitLocked = false;
        opponentHitLocked = false;
        serveRequested = false;
        waitingForServe = true;
        ballVelocity = Vector3.zero;
        SetBallVisible(false);
        previousBallPosition = ball.position;
        lastHitterOfSide[0] = lastHitterOfSide[1] = -1;
        // The server's name in their color, so it reads at a glance who serves.
        string server = Colored(SideName(ServerIndex), PlayerRoster.ColorOf(ServerIndex));
        status = teams ? SafeFormat(teamServeText, server, SideLabel(servingNear ? 0 : 1))
            : versus ? SafeFormat(versusServeText, server)
            : serveText;
        ServeReady?.Invoke(ServerIndex);
    }

    private void LaunchServe()
    {
        TimerPausedUntilNextServe = false;
        waitingForServe = false;
        serveRequested = false;
        // The far side serves toward -z.
        int serverIndex = ServerIndex;
        Transform server = versus ? RootOf(serverIndex) : player;
        bool near = servingNear || server == null;
        if (server == null) server = player;
        Vector3 servePosition = server.position;
        servePosition.x = Mathf.Clamp(servePosition.x, -halfCourtWidth, halfCourtWidth);
        servePosition.y = ballGroundY + 1.5f;
        servePosition.z = near
            ? Mathf.Clamp(server.position.z + 0.45f, nearBaselineZ + 0.2f, netZ - 0.5f)
            : Mathf.Clamp(server.position.z - 0.45f, netZ + 0.5f, farBaselineZ - 0.2f);
        ball.position = servePosition;
        previousBallPosition = ball.position;
        SetBallVisible(true);
        BeginShot(byPlayer: near);
        LastHitterIndex = versus ? serverIndex : 0;
        lastHitterOfSide[near ? 0 : 1] = LastHitterIndex;
        ballVelocity = new Vector3(Random.Range(-1.5f, 1.5f), hitLift, near ? serveSpeed : -serveSpeed);
        RallyHits = 0;
        status = rallyText;
        ServeLaunched?.Invoke(servePosition);
    }

    private void SetBallVisible(bool visible)
    {
        if (ball == null)
            return;

        if (cachedBallRendererRoot != ball)
        {
            cachedBallRendererRoot = ball;
            // Players in third person see through their own character when it hides the ball.
            if (!ball.TryGetComponent(out SeeThroughTarget _)) ball.gameObject.AddComponent<SeeThroughTarget>();
            ballRenderers = ball.GetComponentsInChildren<Renderer>(true);
            ballRendererInitialStates = new bool[ballRenderers.Length];
            for (int i = 0; i < ballRenderers.Length; i++)
                ballRendererInitialStates[i] = ballRenderers[i].enabled;
        }

        for (int i = 0; i < ballRenderers.Length; i++)
            ballRenderers[i].enabled = visible && ballRendererInitialStates[i];
    }

    private static string Colored(string text, Color color) =>
        $"<color=#{ColorUtility.ToHtmlStringRGB(color)}>{text}</color>";

    private void RefreshHudUI()
    {
        if (hudRoot != null)
            UIPanelFader.SetVisible(hudRoot, showHud);

        if (hudTitleLabel != null)
        {
            bool showTitle = !string.IsNullOrEmpty(hudTitle);
            if (hudTitleLabel.gameObject.activeSelf != showTitle) hudTitleLabel.gameObject.SetActive(showTitle);
            if (showTitle && hudTitleLabel.text != hudTitle) hudTitleLabel.text = hudTitle;
        }
        if (scoreLabel != null
            && (lastHudPlayerPoints != playerPoints || lastHudOpponentPoints != opponentPoints || lastHudVersus != versus))
        {
            string near = versus ? Colored(SideLabel(0), SideColor(0)) : playerDisplayName;
            string far = versus ? Colored(SideLabel(1), SideColor(1)) : opponentDisplayName;
            scoreLabel.text = $"{near}  {playerPoints}   —   {opponentPoints}  {far}";
            lastHudPlayerPoints = playerPoints;
            lastHudOpponentPoints = opponentPoints;
            lastHudVersus = versus;
        }
        if (statusLabel != null && lastHudStatus != status)
        {
            statusLabel.text = status;
            lastHudStatus = status;
        }
        if (remainingTimeLabel != null)
        {
            if (overtime)
            {
                if (remainingTimeLabel.text != overtimeTimerText) remainingTimeLabel.text = overtimeTimerText;
                lastHudRemainingSeconds = int.MinValue;
                return;
            }
            int totalSeconds = Mathf.CeilToInt(Mathf.Max(0f, context != null ? context.RemainingSeconds : 0f));
            if (lastHudRemainingSeconds != totalSeconds)
            {
                remainingTimeLabel.text = $"{remainingTimePrefix} {totalSeconds / 60}:{totalSeconds % 60:00}".Trim();
                lastHudRemainingSeconds = totalSeconds;
            }
        }
    }
}
