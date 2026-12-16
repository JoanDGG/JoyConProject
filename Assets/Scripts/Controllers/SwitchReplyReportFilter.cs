using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.InputSystem.Switch;

/// <summary>
/// Works around a bug in the Switch controller package: every rumble command makes the controller
/// answer with a subcommand reply report (0x21). The package reads the reply in its event
/// pre-processor but lets the raw event through, and its <c>OnStateEvent</c> then writes those bytes
/// into the device state as if they were a normal input report. For one update the controls read
/// garbage: on a right Joy-Con the stick jumps to full right, which slid the tennis player sideways
/// after every rumble.
/// <para>
/// Normal reports have already been converted to the device's own state format by the time event
/// listeners run, so any state event still in another format is a reply. This listener marks those
/// as handled, so they never reach the device state. The package still reads the reply first.
/// </para>
/// </summary>
public static class SwitchReplyReportFilter
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Install()
    {
        // Remove first: with domain reload off, the previous play session's listener is still there.
        InputSystem.onEvent -= Filter;
        InputSystem.onEvent += Filter;
    }

    private static void Filter(InputEventPtr eventPtr, InputDevice device)
    {
        if (!(device is SwitchControllerHID controller) || !eventPtr.IsA<StateEvent>()) return;
        // The event's format isn't public; reading a control from it fails exactly when the event is not
        // in the device's own state format (the package maps no other format to its controls).
        if (!controller.buttonSouth.ReadValueFromEvent(eventPtr, out float _))
            eventPtr.handled = true;
    }
}
