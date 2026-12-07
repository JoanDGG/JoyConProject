using UnityEngine;

/// <summary>
/// Music, crowd and sound effects for a minigame. Every volume fades instead of cutting,
/// on unscaled time, so pausing (timeScale 0) still ducks and muffles smoothly.
/// Volumes go through one static gain layer (music / crowd / SFX), ready for a settings menu.
/// </summary>
[System.Serializable]
public sealed class MinigameAudio
{
    [Header("Music")]
    public AudioClip menuMusic;
    public AudioClip matchMusic;
    [Range(0f, 1f)] public float musicVolume = 0.4f;
    [Min(0.05f)] public float musicCrossfade = 1.5f;
    [Tooltip("Music is muffled to this cutoff (Hz) while paused.")]
    [Min(200f)] public float pausedLowPassCutoff = 900f;

    [Header("Crowd")]
    [Tooltip("Looping crowd room tone under everything.")]
    public AudioClip crowdAmbience;
    [Range(0f, 1f)] public float ambienceMenuVolume = 0.3f;
    [Tooltip("Crowds go quiet while play is on (like tennis).")]
    [Range(0f, 1f)] public float ambienceRallyVolume = 0.12f;
    [Range(0f, 1f)] public float ambienceBetweenPointsVolume = 0.35f;
    [Range(0f, 1f)] public float cheerVolume = 0.85f;
    [Tooltip("How long a cheer plays at full volume before fading out (s).")]
    [Min(0.1f)] public float cheerHold = 3f;
    [Min(0.05f)] public float cheerFade = 1.5f;
    public AudioClip[] playerPointCheers;
    [Tooltip("Bigger cheers for a player point that ends a long rally.")]
    public AudioClip[] bigRallyCheers;
    [Tooltip("Polite applause when the opponent scores.")]
    public AudioClip[] opponentPointCheers;
    public AudioClip[] matchStartCheers;
    [Tooltip("Rhythmic crowd building tension at match point.")]
    public AudioClip[] matchPointCheers;
    public AudioClip[] victoryCheers;
    public AudioClip[] defeatCrowd;

    [Header("Sound effects")]
    public AudioClip ballHit;
    public AudioClip ballBounce;
    public AudioClip racketSwoosh;
    [Range(0f, 1f)] public float sfxVolume = 1f;
    [Range(0f, 0.3f)] public float pitchVariation = 0.06f;
    [Tooltip("Racket speed (m/s) that counts as a swing for the swoosh.")]
    [Min(0.1f)] public float swingSpeedThreshold = 3.2f;
    [Min(0f)] public float swingCooldown = 0.35f;

    /// <summary>Static gain layer: multiply every music / crowd / SFX source through these.</summary>
    public static float MusicGain = 1f, CrowdGain = 1f, SfxGain = 1f;

    private sealed class Fader
    {
        public AudioSource Source;
        public float Target;
        public float Rate = 1f;

        public void Tick(float dt, float gain)
        {
            if (Source == null) return;
            float next = Mathf.MoveTowards(Source.volume, Target * gain, Rate * dt);
            Source.volume = next;
            if (next <= 0.0001f && Target <= 0f && Source.isPlaying)
                Source.Stop();
        }
    }

    private Transform root;
    private Fader musicA, musicB, ambience, cheerA, cheerB;
    private AudioLowPassFilter lowPassA, lowPassB;
    private bool musicAActive;
    private float cheerReleaseA, cheerReleaseB;
    private AudioClip lastCheer;
    private AudioSource ui;
    private AudioSource[] pool;
    private int poolIndex;
    private AudioClip tickClip;
    private float ambienceTarget;
    private bool paused;
    private float lastSwingTime = float.NegativeInfinity;
    private bool swingArmed = true;

    /// <summary>0-1 loudness of the current cheer, used to animate the crowd.</summary>
    public float CheerLevel
    {
        get
        {
            float level = Mathf.Max(cheerA?.Source != null ? cheerA.Source.volume : 0f,
                cheerB?.Source != null ? cheerB.Source.volume : 0f);
            return cheerVolume > 0f ? Mathf.Clamp01(level / (cheerVolume * Mathf.Max(0.01f, CrowdGain))) : 0f;
        }
    }

    public void Build(Transform host)
    {
        root = new GameObject("Minigame Audio").transform;
        root.SetParent(host, false);

        musicA = new Fader { Source = CreateSource("Music A", loop: true) };
        musicB = new Fader { Source = CreateSource("Music B", loop: true) };
        lowPassA = musicA.Source.gameObject.AddComponent<AudioLowPassFilter>();
        lowPassB = musicB.Source.gameObject.AddComponent<AudioLowPassFilter>();
        lowPassA.cutoffFrequency = lowPassB.cutoffFrequency = 22000f;
        ambience = new Fader { Source = CreateSource("Crowd Ambience", loop: true), Rate = 0.4f };
        cheerA = new Fader { Source = CreateSource("Cheer A", loop: false) };
        cheerB = new Fader { Source = CreateSource("Cheer B", loop: false) };
        ui = CreateSource("UI", loop: false);

        pool = new AudioSource[8];
        for (int i = 0; i < pool.Length; i++)
        {
            pool[i] = CreateSource($"SFX {i}", loop: false);
            pool[i].spatialBlend = 1f;
            pool[i].rolloffMode = AudioRolloffMode.Linear;
            pool[i].minDistance = 4f;
            pool[i].maxDistance = 45f;
            pool[i].dopplerLevel = 0f;
        }

        tickClip = SynthesizeTick();
        if (crowdAmbience != null)
        {
            ambience.Source.clip = crowdAmbience;
            ambience.Source.volume = 0f;
            ambience.Source.time = Random.Range(0f, crowdAmbience.length * 0.5f);
            ambience.Source.Play();
        }
    }

    private AudioSource CreateSource(string name, bool loop)
    {
        AudioSource source = new GameObject(name).AddComponent<AudioSource>();
        source.transform.SetParent(root, false);
        source.playOnAwake = false;
        source.loop = loop;
        source.spatialBlend = 0f;
        source.volume = 0f;
        return source;
    }

    /// <summary>Call every frame with unscaled delta time.</summary>
    public void Tick(float dt)
    {
        float musicRate = musicVolume / musicCrossfade;
        musicA.Rate = musicB.Rate = Mathf.Max(0.01f, musicRate);
        musicA.Target = musicAActive && musicA.Source.clip != null ? musicVolume * (paused ? 0.55f : 1f) : 0f;
        musicB.Target = !musicAActive && musicB.Source.clip != null ? musicVolume * (paused ? 0.55f : 1f) : 0f;
        musicA.Tick(dt, MusicGain);
        musicB.Tick(dt, MusicGain);

        float cutoff = paused ? pausedLowPassCutoff : 22000f;
        float blend = 1f - Mathf.Exp(-6f * dt);
        lowPassA.cutoffFrequency = Mathf.Lerp(lowPassA.cutoffFrequency, cutoff, blend);
        lowPassB.cutoffFrequency = lowPassA.cutoffFrequency;

        ambience.Target = ambienceTarget * (paused ? 0.6f : 1f);
        ambience.Tick(dt, CrowdGain);

        float now = Time.unscaledTime;
        cheerA.Rate = cheerB.Rate = cheerVolume / Mathf.Max(0.05f, cheerFade);
        if (now >= cheerReleaseA) cheerA.Target = 0f;
        if (now >= cheerReleaseB) cheerB.Target = 0f;
        cheerA.Tick(dt, CrowdGain);
        cheerB.Tick(dt, CrowdGain);
    }

    public void PlayMusic(AudioClip clip)
    {
        Fader active = musicAActive ? musicA : musicB;
        if (clip == null || (active.Source.clip == clip && active.Source.isPlaying))
            return;
        musicAActive = !musicAActive;
        Fader next = musicAActive ? musicA : musicB;
        next.Source.Stop();
        next.Source.clip = clip;
        next.Source.volume = 0f;
        next.Source.Play();
    }

    public void SetPaused(bool isPaused) => paused = isPaused;

    public void SetAmbience(float volume) => ambienceTarget = Mathf.Clamp01(volume);

    /// <summary>Plays a random crowd clip from the set (never the same one twice in a row).</summary>
    public void Cheer(AudioClip[] options, float volumeScale = 1f, float holdScale = 1f)
    {
        AudioClip clip = Pick(options);
        if (clip == null)
            return;

        // Use the quieter cheer source so the current cheer fades out under the new one.
        bool useA = cheerA.Source.volume <= cheerB.Source.volume;
        Fader fader = useA ? cheerA : cheerB;
        fader.Source.Stop();
        fader.Source.clip = clip;
        fader.Source.volume = 0f;
        fader.Source.Play();
        fader.Target = cheerVolume * Mathf.Clamp01(volumeScale);
        // Fade the new cheer in quickly, out slowly.
        fader.Source.volume = fader.Target * CrowdGain * 0.5f;
        float release = Time.unscaledTime + cheerHold * Mathf.Max(0.1f, holdScale);
        if (useA) cheerReleaseA = release; else cheerReleaseB = release;
    }

    /// <summary>Starts fading every cheer out now (e.g. the crowd hushes for a serve).</summary>
    public void HushCheers()
    {
        cheerReleaseA = cheerReleaseB = 0f;
    }

    public void PlayHit(Vector3 position, float power, bool byPlayer)
    {
        float volume = Mathf.Lerp(0.55f, 1f, power) * (byPlayer ? 1f : 0.8f);
        float pitch = Mathf.Lerp(0.95f, 1.12f, power);
        PlayAt(ballHit, position, volume, pitch, byPlayer ? 0.25f : 1f);
    }

    public void PlayBounce(Vector3 position, float strength)
    {
        PlayAt(ballBounce, position, Mathf.Lerp(0.35f, 0.9f, Mathf.Clamp01(strength)), 1f, 1f);
    }

    /// <summary>Feeds the racket speed each tick; plays a swoosh on each new fast swing.</summary>
    public void TrackSwing(float racketSpeed, Vector3 racketPosition)
    {
        if (racketSpeed < swingSpeedThreshold * 0.6f)
            swingArmed = true;
        if (!swingArmed || racketSpeed < swingSpeedThreshold
            || Time.unscaledTime - lastSwingTime < swingCooldown)
            return;
        swingArmed = false;
        lastSwingTime = Time.unscaledTime;
        float strength = Mathf.InverseLerp(swingSpeedThreshold, swingSpeedThreshold * 2.2f, racketSpeed);
        PlayAt(racketSwoosh, racketPosition, Mathf.Lerp(0.35f, 0.8f, strength), Mathf.Lerp(0.95f, 1.15f, strength), 0.15f);
    }

    /// <summary>Short synthesized tick for the final-seconds countdown.</summary>
    public void PlayTick(bool urgent)
    {
        if (ui == null || tickClip == null) return;
        ui.pitch = urgent ? 1.35f : 1f;
        ui.PlayOneShot(tickClip, 0.5f * sfxVolume * SfxGain);
    }

    /// <summary>Soft whoosh used by on-screen callouts.</summary>
    public void PlayUiWhoosh()
    {
        if (ui == null || racketSwoosh == null) return;
        ui.pitch = 1.45f;
        ui.PlayOneShot(racketSwoosh, 0.25f * sfxVolume * SfxGain);
    }

    private void PlayAt(AudioClip clip, Vector3 position, float volume, float pitch, float spatialBlend)
    {
        if (clip == null || pool == null)
            return;
        AudioSource source = pool[poolIndex];
        poolIndex = (poolIndex + 1) % pool.Length;
        source.transform.position = position;
        source.spatialBlend = spatialBlend;
        source.pitch = pitch * (1f + Random.Range(-pitchVariation, pitchVariation));
        source.volume = 1f;
        source.PlayOneShot(clip, Mathf.Clamp01(volume) * sfxVolume * SfxGain);
    }

    private AudioClip Pick(AudioClip[] options)
    {
        if (options == null || options.Length == 0)
            return null;
        AudioClip clip = options[Random.Range(0, options.Length)];
        if (clip == lastCheer && options.Length > 1)
            clip = options[(System.Array.IndexOf(options, clip) + 1) % options.Length];
        lastCheer = clip;
        return clip;
    }

    private static AudioClip SynthesizeTick()
    {
        const int sampleRate = 44100;
        int length = Mathf.RoundToInt(sampleRate * 0.045f);
        float[] data = new float[length];
        int fade = Mathf.RoundToInt(sampleRate * 0.005f);
        for (int i = 0; i < length; i++)
        {
            float t = i / (float)sampleRate;
            float envelope = Mathf.Exp(-t * 90f);
            if (i < fade) envelope *= i / (float)fade;
            if (i > length - fade) envelope *= (length - i) / (float)fade;
            data[i] = (Mathf.Sin(2f * Mathf.PI * 1500f * t) * 0.7f
                + Mathf.Sin(2f * Mathf.PI * 3000f * t) * 0.3f) * envelope;
        }
        AudioClip clip = AudioClip.Create("Countdown Tick", length, 1, sampleRate, false);
        clip.SetData(data, 0);
        return clip;
    }
}
