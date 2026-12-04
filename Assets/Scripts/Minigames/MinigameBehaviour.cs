using System;
using UnityEngine;

/// <summary>Base lifecycle shared by all minigame scenes.</summary>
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
}
