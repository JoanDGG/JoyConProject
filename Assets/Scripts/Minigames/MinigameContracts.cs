using System;
using UnityEngine;

/// <summary>Stable, gameplay-facing snapshot published by JoyConInputSource.</summary>
public readonly struct VirtualControllerState
{
    public readonly Vector2 Move;
    public readonly Vector2 Turn;
    public readonly Vector3 AngularVelocity;
    public readonly Vector3 Acceleration;
    public readonly bool IsConnected;

    public VirtualControllerState(Vector2 move, Vector2 turn, Vector3 angularVelocity,
        Vector3 acceleration, bool isConnected)
    {
        Move = move;
        Turn = turn;
        AngularVelocity = angularVelocity;
        Acceleration = acceleration;
        IsConnected = isConnected;
    }
}

public readonly struct MinigameResult
{
    public readonly int Score;
    public readonly bool Completed;
    public readonly string Message;

    public MinigameResult(int score, bool completed, string message = "")
    {
        Score = score;
        Completed = completed;
        Message = message ?? string.Empty;
    }
}

public interface IMinigameContext
{
    float RemainingSeconds { get; }
    /// <summary>Player 1's points (single-player games).</summary>
    int Score { get; }
    VirtualControllerState Controller { get; }
    /// <summary>Adds points to player 1.</summary>
    void AddScore(int amount);
    /// <summary>Points of one player (index from 0; see <see cref="PlayerRoster"/>).</summary>
    int ScoreOf(int player);
    /// <summary>Adds points to one player (index from 0). Scores never go below 0.</summary>
    void AddScore(int player, int amount);
    void Complete(string message = "");
}

/// <summary>Per-player points, shared by the match contexts.</summary>
public sealed class PlayerScores
{
    private readonly int[] scores = new int[PlayerRoster.MaxSupportedPlayers];

    public int this[int player] => player >= 0 && player < scores.Length ? scores[player] : 0;

    public void Add(int player, int amount)
    {
        if (player < 0 || player >= scores.Length) return;
        scores[player] = Mathf.Max(0, scores[player] + amount);
    }

    public void Clear() => System.Array.Clear(scores, 0, scores.Length);
}

