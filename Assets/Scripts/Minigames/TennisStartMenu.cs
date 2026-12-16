using UnityEngine;

/// <summary>
/// Tennis version of the shared <see cref="MinigameStartMenu"/>. All the menu flow lives in the base
/// class, including the "1 or 2 players" option (<i>Offer Player Count</i>: one player with a pair of
/// controllers against the AI, or two players with one controller each, face to face). This adds the
/// <b>racket hands</b> option for one player (right, left or both) and gives new instances the tennis texts.
/// </summary>
[RequireComponent(typeof(TennisMinigame))]
public sealed class TennisStartMenu : MinigameStartMenu
{
    [Header("Racket hands option")]
    [Tooltip("Button on the LEFT controller that cycles the racket hands (right, left, both) on the waiting menu.")]
    [SerializeField] private JoyConCylinderMover.FaceButton racketHandsButton = JoyConCylinderMover.FaceButton.Right;
    [Tooltip("{0} = the current choice, {1} = the button that changes it.")]
    [SerializeField] private string racketHandsText = "Raqueta: <b>{0}</b>   ({1})";
    [SerializeField] private string rightHandName = "derecha";
    [SerializeField] private string leftHandName = "izquierda";
    [SerializeField] private string bothHandsName = "las dos";

    [Header("Difficulty option (against the AI)")]
    [Tooltip("Button (on any of player 1's controllers) that cycles the AI's difficulty on the waiting menu. " +
             "The levels are in TennisMinigame > Difficulty Levels.")]
    [SerializeField] private JoyConCylinderMover.FaceButton difficultyButton = JoyConCylinderMover.FaceButton.Down;
    [Tooltip("{0} = the level's name, {1} = the button that changes it.")]
    [SerializeField] private string difficultyText = "Rival: <b>{0}</b>   ({1})";

    private TennisMinigame tennis;

    private TennisMinigame Tennis => tennis != null ? tennis : tennis = GetComponent<TennisMinigame>();

    // Keeps the choice saved before the option moved to the shared menu.
    protected override string PlayerCountPrefsKey => "Tennis.Players";

    // ---- Racket hands (one player) -----------------------------------------------------------------

    protected override bool UpdateMenuOptions()
    {
        if (MultiplayerModeChosen || SoloOneControllerChosen || LeftController == null
            || !LeftController.WasFaceButtonPressedThisFrame(racketHandsButton))
            return false;
        Tennis.CycleRacketHands();
        return true;
    }

    protected override string MenuOptionsText
    {
        get
        {
            // With one controller the racket is in the hand holding it.
            if (MultiplayerModeChosen || SoloOneControllerChosen) return null;
            string choice = Tennis.CurrentRacketHands switch
            {
                TennisMinigame.RacketHands.Left => leftHandName,
                TennisMinigame.RacketHands.Both => bothHandsName,
                _ => rightHandName,
            };
            try { return string.Format(racketHandsText, choice, DescribeFaceButton(true, racketHandsButton)); }
            catch (System.FormatException) { return racketHandsText; }
        }
    }

    // ---- Waiting-menu cards ----------------------------------------------------------------------------

    [Header("Menu cards")]
    [SerializeField] private string difficultySectionTitle = "Rival";
    [Tooltip("The difficulty card takes the level's color (black or white text on it). Off = the usual card with the name in color.")]
    [SerializeField] private bool colorDifficultyCard = true;
    [SerializeField] private string racketSectionTitle = "Raqueta";

    protected override string DefaultHowToPlayCard =>
        "Mueve el Joy-Con como una raqueta\n" +
        "<b>Stick</b>: moverte por la pista\n" +
        "<b>A</b>: sacar   ·   <b>+</b>: pausa\n" +
        "Gana con <b>{0}</b> puntos";

    protected override void CollectMenuSections(System.Collections.Generic.List<MenuSection> sections)
    {
        base.CollectMenuSections(sections);
        if (MultiplayerModeChosen) return;
        string changeHint = ChangeHint(difficultyButton, bothControllers: true);
        if (colorDifficultyCard)
        {
            // The whole card takes the level's color; the text turns black or white to read on it.
            Tennis.DifficultyLook(out string icon, out Color color);
            sections.Add(new MenuSection(difficultySectionTitle, $"{icon} {Tennis.Difficulty.name}", changeHint, tint: color));
        }
        else sections.Add(new MenuSection(difficultySectionTitle, Tennis.DifficultyLabel, changeHint));
        if (SoloOneControllerChosen) return;
        string hand = Tennis.CurrentRacketHands switch
        {
            TennisMinigame.RacketHands.Left => leftHandName,
            TennisMinigame.RacketHands.Both => bothHandsName,
            _ => rightHandName,
        };
        string capitalized = string.IsNullOrEmpty(hand) ? hand : char.ToUpperInvariant(hand[0]) + hand.Substring(1);
        // The racket option is on the LEFT controller.
        sections.Add(new MenuSection(racketSectionTitle, capitalized,
            FormatChangeHint($"<b>{DescribeFaceButton(true, racketHandsButton)}</b>")));
    }

    // ---- Difficulty (against the AI) ---------------------------------------------------------------
    // A player option, so it also shows (and works) in the lobby of the one-controller choice.

    protected override bool UpdatePlayerOptions()
    {
        bool changed = base.UpdatePlayerOptions();
        if (MultiplayerModeChosen || !DifficultyPressed()) return changed;
        Tennis.CycleDifficulty();
        return true;
    }

    protected override string PlayerOptionsText
    {
        get
        {
            string players = base.PlayerOptionsText;
            if (MultiplayerModeChosen) return players;
            string buttons = $"{DescribeFaceButton(true, difficultyButton)} / {DescribeFaceButton(false, difficultyButton)}";
            string level;
            try { level = string.Format(difficultyText, Tennis.DifficultyLabel, buttons); }
            catch (System.FormatException) { level = difficultyText; }
            return string.IsNullOrEmpty(players) ? level : $"{players}\n{level}";
        }
    }

    private bool DifficultyPressed()
    {
        if (SoloOneControllerChosen)
        {
            Player first = PlayerRoster.Get(0);
            return first != null && !first.JoinedThisFrame && first.WasPressed(ToMotion(difficultyButton));
        }
        return (LeftController != null && LeftController.WasFaceButtonPressedThisFrame(difficultyButton))
            || (RightController != null && RightController.WasFaceButtonPressedThisFrame(difficultyButton));
    }

    private static MotionButton ToMotion(JoyConCylinderMover.FaceButton button) => button switch
    {
        JoyConCylinderMover.FaceButton.Up => MotionButton.Up,
        JoyConCylinderMover.FaceButton.Down => MotionButton.Down,
        JoyConCylinderMover.FaceButton.Left => MotionButton.Left,
        _ => MotionButton.Right,
    };

    private void Reset()
    {
        menuTitle = "PARTIDA DE TENIS";
        howToPlayText =
            "<size=120%><b>CÓMO JUGAR</b></size>\n" +
            "Mueve el Joy-Con como una raqueta\n" +
            "<b>A</b> sacar  ·  <b>+</b> pausa\n" +
            "Gana con <b>{0}</b> puntos";
    }
}
