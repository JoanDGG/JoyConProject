using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Connects a minigame's music, crowd, sound effects and effect palette to the theme, through the
/// <see cref="MinigamePolishDirector"/> on the same object. Put it next to <see cref="ThemeScope"/>
/// on the minigame root so it runs before the polish director builds its systems.
/// Every key is editable; a key the theme doesn't define keeps the prefab's original asset.
/// Subclass it to theme game-specific art (see TennisThemeTarget for the stand banners).
/// </summary>
[DisallowMultipleComponent]
public class MinigameThemeTarget : ThemeTarget
{
    [Header("Music")]
    [ThemeKey(ThemeKind.Audio)] public string menuMusic = "Music/Menu";
    [ThemeKey(ThemeKind.Audio)] public string matchMusic = "Music/Match";

    [Header("Crowd")]
    [ThemeKey(ThemeKind.Audio)] public string crowdAmbience = "Crowd/Ambience";
    [ThemeKey(ThemeKind.Audio)] public string playerPointCheers = "Crowd/PlayerPoint";
    [ThemeKey(ThemeKind.Audio)] public string bigRallyCheers = "Crowd/BigRally";
    [ThemeKey(ThemeKind.Audio)] public string opponentPointCheers = "Crowd/OpponentPoint";
    [ThemeKey(ThemeKind.Audio)] public string matchStartCheers = "Crowd/MatchStart";
    [ThemeKey(ThemeKind.Audio)] public string matchPointCheers = "Crowd/MatchPoint";
    [ThemeKey(ThemeKind.Audio)] public string victoryCheers = "Crowd/Victory";
    [ThemeKey(ThemeKind.Audio)] public string defeatCrowd = "Crowd/Defeat";

    [Header("Sound effects")]
    [ThemeKey(ThemeKind.Audio)] public string ballHit = "SFX/BallHit";
    [ThemeKey(ThemeKind.Audio)] public string ballBounce = "SFX/BallBounce";
    [ThemeKey(ThemeKind.Audio)] public string racketSwoosh = "SFX/Swing";

    [Header("Palette (effects, flashes, HUD outline)")]
    [ThemeKey(ThemeKind.Color)] public string accent = "Accent";
    [ThemeKey(ThemeKind.Color)] public string primary = "Primary";
    [ThemeKey(ThemeKind.Color)] public string text = "Text";
    [ThemeKey(ThemeKind.Color)] public string dark = "Dark";
    [ThemeKey(ThemeKind.Color)] public string opponent = "Opponent";

    public override bool PreviewInEditMode => false;

    public override void Apply(GameTheme theme)
    {
        if (theme == null || !Application.isPlaying) return;

        MinigamePolishDirector director = GetComponent<MinigamePolishDirector>();
        if (director != null)
        {
            MinigameAudio audio = director.AudioSettings;
            Clip(theme, menuMusic, ref audio.menuMusic);
            Clip(theme, matchMusic, ref audio.matchMusic);
            Clip(theme, crowdAmbience, ref audio.crowdAmbience);
            Clips(theme, playerPointCheers, ref audio.playerPointCheers);
            Clips(theme, bigRallyCheers, ref audio.bigRallyCheers);
            Clips(theme, opponentPointCheers, ref audio.opponentPointCheers);
            Clips(theme, matchStartCheers, ref audio.matchStartCheers);
            Clips(theme, matchPointCheers, ref audio.matchPointCheers);
            Clips(theme, victoryCheers, ref audio.victoryCheers);
            Clips(theme, defeatCrowd, ref audio.defeatCrowd);
            Clip(theme, ballHit, ref audio.ballHit);
            Clip(theme, ballBounce, ref audio.ballBounce);
            Clip(theme, racketSwoosh, ref audio.racketSwoosh);

            director.SetPalette(ColorOf(theme, accent), ColorOf(theme, primary), ColorOf(theme, text),
                ColorOf(theme, dark), ColorOf(theme, opponent));
        }

        ApplyExtras(theme);
    }

    /// <summary>Game-specific art (banners, props, skins). Runs in Play mode after audio and palette.</summary>
    protected virtual void ApplyExtras(GameTheme theme) { }

    /// <summary>Keys used by <see cref="ApplyExtras"/>, for Theme Studio's scan.</summary>
    protected virtual IEnumerable<(ThemeKind kind, string key)> ExtraKeys() { yield break; }

    public override IEnumerable<(ThemeKind kind, string key)> UsedKeys()
    {
        foreach (string key in new[] { menuMusic, matchMusic, crowdAmbience, playerPointCheers, bigRallyCheers,
                     opponentPointCheers, matchStartCheers, matchPointCheers, victoryCheers, defeatCrowd,
                     ballHit, ballBounce, racketSwoosh })
            yield return (ThemeKind.Audio, key);
        foreach (string key in new[] { accent, primary, text, dark, opponent })
            yield return (ThemeKind.Color, key);
        foreach ((ThemeKind kind, string key) extra in ExtraKeys())
            yield return extra;
    }

    protected static void Clip(GameTheme theme, string key, ref AudioClip slot)
    {
        if (theme.TryGetClip(key, out AudioClip clip)) slot = clip;
    }

    protected static void Clips(GameTheme theme, string key, ref AudioClip[] slot)
    {
        if (theme.TryGetAudio(key, out AudioClip[] clips)) slot = clips;
    }

    protected static Color? ColorOf(GameTheme theme, string key) =>
        theme.TryGetColor(key, out Color color) ? color : (Color?)null;
}
