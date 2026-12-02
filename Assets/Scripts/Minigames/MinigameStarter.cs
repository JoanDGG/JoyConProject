using UnityEngine;

/// <summary>Small example: steer toward a target to score, proving minigames only consume the shared controller API.</summary>
public sealed class MinigameStarter : MinigameBehaviour
{
    [SerializeField] private Transform player;
    [SerializeField] private float moveSpeed = 4f;
    [SerializeField] private float scoreInterval = 1f;
    [SerializeField] private float targetRadius = 1f;
    [SerializeField] private Transform target;
    private float scoreTimer;

    protected override void OnTick(IMinigameContext context, float deltaTime)
    {
        if (player == null || target == null) return;
        Vector2 input = context.Controller.Move;
        player.position += new Vector3(input.x, 0f, input.y) * moveSpeed * deltaTime;
        if (Vector3.Distance(player.position, target.position) <= targetRadius)
        {
            scoreTimer -= deltaTime;
            if (scoreTimer <= 0f)
            {
                context.AddScore(1);
                scoreTimer = scoreInterval;
            }
        }
        else scoreTimer = 0f;
    }
}
