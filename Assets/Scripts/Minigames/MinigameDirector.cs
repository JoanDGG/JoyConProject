using System;
using UnityEngine;

/// <summary>Owns round timing, score, and scene-prefab lifecycle. Add definitions to its list in the Inspector.</summary>
public sealed class MinigameDirector : MonoBehaviour, IMinigameContext
{
    [SerializeField] private JoyConInputSource controller;
    [SerializeField] private MinigameDefinition[] playlist;
    [SerializeField] private bool shufflePlaylist = true;
    [SerializeField] private bool loopPlaylist = true;

    public event Action<MinigameDefinition> MinigameStarted;
    public event Action<MinigameDefinition, MinigameResult> MinigameEnded;

    public float RemainingSeconds { get; private set; }
    public int Score { get; private set; }
    public VirtualControllerState Controller => controller != null
        ? controller.State
        : default;

    private int nextIndex;
    private MinigameBehaviour activeMinigame;
    private MinigameDefinition activeDefinition;
    private GameObject activeInstance;
    private bool roundEnded;

    private void Start() => StartNext();

    private void Update()
    {
        if (activeMinigame == null || roundEnded) return;
        RemainingSeconds = Mathf.Max(0f, RemainingSeconds - Time.deltaTime);
        activeMinigame.Tick(this, Time.deltaTime);
        if (RemainingSeconds <= 0f) EndRound("Tiempo agotado");
    }

    public void AddScore(int amount) => Score = Mathf.Max(0, Score + amount);
    public void Complete(string message = "") => EndRound(message);

    public void StartNext()
    {
        if (playlist == null || playlist.Length == 0)
        {
            Debug.LogWarning("MinigameDirector has no minigame definitions.", this);
            return;
        }
        if (nextIndex >= playlist.Length)
        {
            if (!loopPlaylist) return;
            nextIndex = 0;
        }
        int index = shufflePlaylist ? UnityEngine.Random.Range(0, playlist.Length) : nextIndex;
        nextIndex++;
        StartMinigame(playlist[index]);
    }

    public void StartMinigame(MinigameDefinition definition)
    {
        StopActive();
        if (definition == null || definition.ScenePrefab == null)
        {
            Debug.LogError("Minigame definition or scene prefab is missing.", this);
            return;
        }
        activeDefinition = definition;
        activeInstance = Instantiate(definition.ScenePrefab, transform);
        activeMinigame = activeInstance.GetComponentInChildren<MinigameBehaviour>();
        if (activeMinigame == null)
        {
            Debug.LogError($"{definition.DisplayName} prefab needs a MinigameBehaviour.", activeInstance);
            StopActive();
            return;
        }
        Score = 0;
        RemainingSeconds = definition.DurationSeconds;
        roundEnded = false;
        activeMinigame.Ended += HandleMinigameEnded;
        activeMinigame.Begin(this);
        MinigameStarted?.Invoke(definition);
    }

    private void HandleMinigameEnded(MinigameResult result)
    {
        Score = Mathf.Max(0, result.Score);
        EndRound(result.Message);
    }

    private void EndRound(string message)
    {
        if (roundEnded || activeMinigame == null) return;
        roundEnded = true;
        var result = new MinigameResult(Score, true, message);
        MinigameEnded?.Invoke(activeDefinition, result);
        StopActive();
    }

    private void StopActive()
    {
        if (activeMinigame != null) activeMinigame.Ended -= HandleMinigameEnded;
        if (activeInstance != null) Destroy(activeInstance);
        activeMinigame = null;
        activeDefinition = null;
        activeInstance = null;
    }
}
