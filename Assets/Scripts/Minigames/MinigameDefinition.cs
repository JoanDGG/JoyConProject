using UnityEngine;

[CreateAssetMenu(menuName = "Minigames/Definition")]
public sealed class MinigameDefinition : ScriptableObject
{
    [SerializeField] private string displayName = "New Minigame";
    [SerializeField, Min(1f)] private float durationSeconds = 30f;
    [SerializeField, Min(0)] private int pointsToWin;
    [SerializeField] private GameObject scenePrefab;

    public string DisplayName => displayName;
    public float DurationSeconds => durationSeconds;
    public int PointsToWin => pointsToWin;
    public GameObject ScenePrefab => scenePrefab;
}
