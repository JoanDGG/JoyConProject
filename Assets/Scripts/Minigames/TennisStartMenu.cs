using UnityEngine;

/// <summary>
/// Tennis version of the shared <see cref="MinigameStartMenu"/>. All the menu flow lives in the base
/// class; this only requires <see cref="TennisMinigame"/> and gives new instances the tennis texts.
/// </summary>
[RequireComponent(typeof(TennisMinigame))]
public sealed class TennisStartMenu : MinigameStartMenu
{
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
