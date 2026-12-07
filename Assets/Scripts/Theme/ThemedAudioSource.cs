using System.Collections.Generic;
using UnityEngine;

/// <summary>Gives an AudioSource the theme's clip (e.g. a minigame's own music or a looping ambience).</summary>
[RequireComponent(typeof(AudioSource))]
[DisallowMultipleComponent]
public sealed class ThemedAudioSource : ThemeTarget
{
    [ThemeKey(ThemeKind.Audio)] public string audioKey = "";

    public override void Apply(GameTheme theme)
    {
        AudioSource source = GetComponent<AudioSource>();
        if (source == null || theme == null || !theme.TryGetAudio(audioKey, out AudioClip[] clips)) return;
        AudioClip clip = clips[Random.Range(0, clips.Length)];
        if (source.clip == clip) return;
        bool wasPlaying = Application.isPlaying && source.isPlaying;
        source.clip = clip;
        if (wasPlaying) source.Play();
    }

    public override IEnumerable<(ThemeKind kind, string key)> UsedKeys()
    {
        if (!string.IsNullOrEmpty(audioKey)) yield return (ThemeKind.Audio, audioKey);
    }
}
