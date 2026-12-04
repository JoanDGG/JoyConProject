using UnityEngine;

/// <summary>
/// Player options for sound and visual effects, saved between sessions. Muting audio silences
/// everything through the AudioListener; muting effects turns off particles, screen flashes and
/// camera shake (the HUD text and the ball shadow stay, since they carry game information).
/// </summary>
public static class GameFeelSettings
{
    private const string AudioMutedKey = "GameFeel.AudioMuted";
    private const string EffectsMutedKey = "GameFeel.EffectsMuted";

    private static bool loaded;
    private static bool audioMuted;
    private static bool effectsMuted;

    /// <summary>Raised after either option changes.</summary>
    public static event System.Action Changed;

    public static bool AudioMuted
    {
        get { EnsureLoaded(); return audioMuted; }
        set
        {
            EnsureLoaded();
            if (audioMuted == value) return;
            audioMuted = value;
            PlayerPrefs.SetInt(AudioMutedKey, value ? 1 : 0);
            ApplyAudio();
            Changed?.Invoke();
        }
    }

    public static bool EffectsMuted
    {
        get { EnsureLoaded(); return effectsMuted; }
        set
        {
            EnsureLoaded();
            if (effectsMuted == value) return;
            effectsMuted = value;
            PlayerPrefs.SetInt(EffectsMutedKey, value ? 1 : 0);
            Changed?.Invoke();
        }
    }

    public static bool EffectsEnabled => !EffectsMuted;

    public static void ToggleAudio() => AudioMuted = !AudioMuted;
    public static void ToggleEffects() => EffectsMuted = !EffectsMuted;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void LoadOnStartup()
    {
        // Static state can survive between Play sessions when domain reload is off.
        loaded = false;
        Changed = null;
        EnsureLoaded();
    }

    private static void EnsureLoaded()
    {
        if (loaded) return;
        loaded = true;
        audioMuted = PlayerPrefs.GetInt(AudioMutedKey, 0) == 1;
        effectsMuted = PlayerPrefs.GetInt(EffectsMutedKey, 0) == 1;
        ApplyAudio();
    }

    private static void ApplyAudio() => AudioListener.volume = audioMuted ? 0f : 1f;
}
