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
    int Score { get; }
    VirtualControllerState Controller { get; }
    void AddScore(int amount);
    void Complete(string message = "");
}

