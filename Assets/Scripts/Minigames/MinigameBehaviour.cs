using System;
using UnityEngine;

/// <summary>How a match ended, from the player's point of view.</summary>
public enum MatchOutcome { Victory, Defeat, Draw, Finished }

/// <summary>How many play, chosen in the start menu: one player, several each on their own, or two teams.</summary>
public enum PlayerMode { Solo, Multiplayer, Teams }

/// <summary>
/// Base lifecycle shared by all minigame scenes. The virtual members below are optional hooks
/// used by <see cref="MinigameStartMenu"/> and <see cref="MinigamePolishDirector"/>; a minigame
/// overrides only the ones it needs.
/// </summary>
public abstract class MinigameBehaviour : MonoBehaviour
{
    public event Action<MinigameResult> Ended;
    private bool hasEnded;

    public void Begin(IMinigameContext context) => OnBegin(context);
    public void Restart(IMinigameContext context)
    {
        hasEnded = false;
        OnBegin(context);
    }

    public void Tick(IMinigameContext context, float deltaTime)
    {
        if (!hasEnded) OnTick(context, deltaTime);
    }

    protected virtual void OnBegin(IMinigameContext context) { }
    protected abstract void OnTick(IMinigameContext context, float deltaTime);

    protected void Finish(int score, string message = "")
    {
        if (hasEnded) return;
        hasEnded = true;
        Ended?.Invoke(new MinigameResult(score, true, message));
    }

    // ---- Optional hooks for the shared menu and polish ------------------------------------------

    /// <summary>Called once when the start menu wakes up, before the first match.</summary>
    public virtual void PrepareForMenus() { }

    /// <summary>Put the scene back in its menu state (after a match, before the next one).</summary>
    public virtual void ResetForMenu() { }

    /// <summary>Show or hide the in-match HUD (score, timer...).</summary>
    public virtual void SetHudVisible(bool visible) { }

    /// <summary>The primary button (A) was pressed during the match, e.g. to serve or throw.</summary>
    public virtual void OnPrimaryButton() { }

    /// <summary>
    /// A player pressed the primary button (A) during the match (index from 0). Used when the minigame
    /// has a <see cref="MinigamePlayers"/>; by default player 1's press calls <see cref="OnPrimaryButton()"/>.
    /// </summary>
    public virtual void OnPrimaryButton(int player)
    {
        if (player == 0) OnPrimaryButton();
    }

    /// <summary>Points of one player (index from 0) for the multiplayer result. Player 1 uses <see cref="PlayerScore"/>.</summary>
    public virtual int ScoreOf(IMinigameContext context, int player) =>
        player == 0 ? PlayerScore(context) : context != null ? context.ScoreOf(player) : 0;

    /// <summary>True while the match clock should stand still (e.g. waiting for a serve).</summary>
    public virtual bool IsClockPaused => false;

    /// <summary>
    /// Asked every frame once the match clock has run out: return true to keep playing a little longer (e.g. to
    /// finish the point in play, or a sudden-death point when tied). The match ends on time once it returns false.
    /// </summary>
    public virtual bool KeepPlayingAfterTime(IMinigameContext context) => false;

    /// <summary>Points that win the match; 0 = no points target (shown as {0} in the how-to-play text).</summary>
    public virtual int PointsToWin => 0;

    /// <summary>True for player-versus-opponent games (the result shows "player — opponent").</summary>
    public virtual bool HasOpponent => false;

    /// <summary>The player's score. By default the score added through <see cref="IMinigameContext.AddScore"/>.</summary>
    public virtual int PlayerScore(IMinigameContext context) => context != null ? context.Score : 0;

    public virtual int OpponentScore => 0;

    // ---- Optional hooks for the "1 or 2 players" option of the start menu -----------------------

    /// <summary>
    /// The first-person rig of player 1 (e.g. the First Person Player). When it is set and the start
    /// menu's <i>Offer Player Count</i> is on, the menu copies it for player 2 and up. null = no option.
    /// </summary>
    public virtual Transform FirstPersonPlayer => null;

    /// <summary>Object whose look the player bodies copy (e.g. the AI opponent). null = a capsule.</summary>
    public virtual Transform PlayerBodyTemplate => null;

    /// <summary>
    /// Where player <paramref name="playerIndex"/> (from 1) starts in the several-players mode. Return
    /// false to place them in a row next to player 1.
    /// </summary>
    public virtual bool TryGetSpawnPose(int playerIndex, out Vector3 position, out Quaternion rotation)
    {
        position = default;
        rotation = Quaternion.identity;
        return false;
    }

    /// <summary>Last touches on a copied rig for player <paramref name="playerIndex"/> (from 1), right after it is made.</summary>
    public virtual void ConfigureCopiedRig(PlayerRig rig, int playerIndex) { }

    /// <summary>
    /// The start menu switched between one player (false: a pair of controllers) and several players
    /// (true: one controller each, their own view). Applies from the next match.
    /// </summary>
    public virtual void SetMultiplayerMode(bool multiplayer) { }

    /// <summary>
    /// The start menu's player count option chose a mode: one player, several players each on their
    /// own, or two teams (<see cref="PlayerRoster"/> teams). Applies from the next match. By default
    /// it calls <see cref="SetMultiplayerMode"/> (teams count as several players).
    /// </summary>
    public virtual void SetPlayerMode(PlayerMode mode) => SetMultiplayerMode(mode != PlayerMode.Solo);

    /// <summary>Victory/defeat/draw for opponent games (by score); "Finished" for score-attack games.</summary>
    public virtual MatchOutcome Outcome(IMinigameContext context)
    {
        if (!HasOpponent) return MatchOutcome.Finished;
        int player = PlayerScore(context);
        return player > OpponentScore ? MatchOutcome.Victory
            : player < OpponentScore ? MatchOutcome.Defeat
            : MatchOutcome.Draw;
    }
}
