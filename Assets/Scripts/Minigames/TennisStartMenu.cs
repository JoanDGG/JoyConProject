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
    [SerializeField] private string racketHandsText = "Raqueta: <b>{0}</b>  ·  {1} para cambiar";
    [SerializeField] private string rightHandName = "mano derecha";
    [SerializeField] private string leftHandName = "mano izquierda";
    [SerializeField] private string bothHandsName = "¡las dos manos!";

    private TennisMinigame tennis;

    private TennisMinigame Tennis => tennis != null ? tennis : tennis = GetComponent<TennisMinigame>();

    // Keeps the choice saved before the option moved to the shared menu.
    protected override string PlayerCountPrefsKey => "Tennis.Players";

    // ---- Racket hands (one player) -----------------------------------------------------------------

    protected override bool UpdateMenuOptions()
    {
        if (MultiplayerModeChosen || LeftController == null || !LeftController.WasFaceButtonPressedThisFrame(racketHandsButton))
            return false;
        Tennis.CycleRacketHands();
        return true;
    }

    protected override string MenuOptionsText
    {
        get
        {
            if (MultiplayerModeChosen) return null;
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

    private void Reset()
    {
        menuTitle = "PARTIDA DE TENIS";
        howToPlayText =
            "<size=120%><b>CÓMO JUGAR</b></size>\n" +
            "Mueve el Joy-Con derecho como una raqueta para devolver la pelota\n" +
            "Presiona <b>A</b> para sacar  ·  <b>+</b> para pausar\n" +
            "Gana quien llegue primero a <b>{0}</b> puntos en <b>{1}</b> segundos";
    }
}
