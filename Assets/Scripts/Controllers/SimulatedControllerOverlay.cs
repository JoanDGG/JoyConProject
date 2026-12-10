using System.Text;
using UnityEngine;

/// <summary>
/// Development overlay for the simulated controllers: which keyboard pair the keys drive and which player
/// holds it; F1 lists every key. Created by <see cref="SimulatedControllerProvider"/> the first time a
/// simulated controller is used; lives across scenes. Plain IMGUI on purpose (debug only, no setup).
/// </summary>
public sealed class SimulatedControllerOverlay : MonoBehaviour
{
    private const string Help =
        "<b>Mandos simulados</b> (F1 oculta)\n" +
        "1-8 / Tab: elegir par del teclado    0: desconectar el par\n" +
        "<b>Mano izquierda</b>  WASD stick · T G F H flechas · Q (−)\n" +
        "<b>Mano derecha</b>  Flechas stick · Espacio/L = A · K/Retroceso = B · I = X · J = Y · Esc/P (+)\n" +
        "<b>Movimiento</b> (mano derecha; con Shift, la izquierda)\n" +
        "{0}\n" +
        "  E: golpe de derecha · R: revés · C: volver a la posición de reposo\n" +
        "<b>Gamepad</b> (cada uno es un par)  Sticks · LB/RB + stick: apuntar · LT/RT: golpe (con LB/RB: revés)\n" +
        "  A confirma · B atrás · Start (+) · Select (−) · L3/R3: reposo";

    private readonly StringBuilder text = new StringBuilder();
    private GUIStyle style;

    public static void Create()
    {
        var host = new GameObject("Simulated Controller Overlay");
        host.hideFlags = HideFlags.HideAndDontSave;
        DontDestroyOnLoad(host);
        host.AddComponent<SimulatedControllerOverlay>();
    }

    private void OnGUI()
    {
        SimulatedControllerProvider provider = SimulatedControllerProvider.Active;
        if (provider == null || !SimulatedControllerSettings.Instance.showOverlay) return;

        if (style == null)
        {
            style = new GUIStyle(GUI.skin.box)
            {
                alignment = TextAnchor.UpperLeft,
                richText = true,
                wordWrap = false,
                padding = new RectOffset(8, 8, 6, 6),
            };
        }
        style.fontSize = Mathf.Max(11, Mathf.RoundToInt(Screen.height / 70f));

        text.Clear();
        text.Append("Teclado → par ").Append(provider.FocusedPairNumber).Append('/').Append(provider.KeyboardPairCount);
        if (!provider.FocusedPairConnected) text.Append(" (pulsa una tecla para conectarlo)");
        else
        {
            Player holder = Holder(provider.FocusedRight) ?? Holder(provider.FocusedLeft);
            if (holder != null) text.Append(" · ").Append(holder.Name);
            else if (PlayerRoster.IsMultiplayer) text.Append(" · sin jugador");
        }
        if (provider.ShowHelp)
        {
            bool point = SimulatedControllerSettings.Instance.mouseMode == SimulatedControllerSettings.MouseMode.PointAtCursor;
            text.Append('\n').AppendFormat(Help, point
                ? "  La mano apunta al cursor (mover rápido = golpe) · Clic izq.: derecha · Clic der.: revés · Rueda: girar"
                : "  Clic derecho + ratón: apuntar · Clic izquierdo + ratón: golpe · Rueda: girar");
        }
        else text.Append("   ·   F1: teclas");

        GUIContent content = new GUIContent(text.ToString());
        Vector2 size = style.CalcSize(content);
        GUI.Box(new Rect(8f, Screen.height - size.y - 8f, size.x, size.y), content, style);
    }

    private static Player Holder(MotionDevice device)
    {
        foreach (Player player in PlayerRoster.Players)
            if (player.Owns(device)) return player;
        return null;
    }
}
