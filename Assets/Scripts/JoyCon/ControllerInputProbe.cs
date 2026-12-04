using System.Text;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

/// <summary>
/// Drop this component on any active GameObject to inspect connected gamepads
/// in the Game view and log button presses in the Console.
/// </summary>
public sealed class ControllerInputProbe : MonoBehaviour
{
    [SerializeField] private bool logButtonPresses = true;
    [SerializeField] private bool showInGameView = true;

    private readonly StringBuilder displayText = new StringBuilder(1024);

    private void Update()
    {
        if (!JoyConDebugSettings.Enabled || (!showInGameView && !logButtonPresses))
        {
            displayText.Clear();
            return;
        }

        displayText.Clear();
        displayText.AppendLine("Controller Input Probe");
        displayText.AppendLine("Connect a controller. Press buttons to see Console logs.");

        int joyconCount = 0;
        foreach (InputDevice device in InputSystem.devices)
        {
            if (!IsJoyCon(device))
                continue;

            joyconCount++;
            AppendDevice(device);
        }

        if (joyconCount == 0)
            displayText.AppendLine("No Joy-Cons detected. Expected device name: Nintendo Wireless Gamepad.");
    }

    private void AppendDevice(InputDevice device)
    {
        displayText.AppendLine();
        displayText.AppendLine($"{device.displayName}  [{device.layout}]  {device.description.interfaceName}");

        foreach (InputControl control in device.allControls)
        {
            if (control is ButtonControl button)
            {
                if (button.wasPressedThisFrame)
                {
                    displayText.AppendLine($"  Pressed: {button.displayName} [{button.path}]");
                    if (logButtonPresses && JoyConDebugSettings.Enabled)
                        Debug.Log($"[{device.displayName}] Pressed {button.displayName} ({button.path})", this);
                }
                continue;
            }

            if (control is Vector2Control vector2)
                displayText.AppendLine($"  {control.displayName}: {vector2.ReadValue()} [{control.path}]");
            else if (control is Vector3Control vector3)
                displayText.AppendLine($"  {control.displayName}: {vector3.ReadValue()} [{control.path}]");
            else if (control is AxisControl axis && Mathf.Abs(axis.ReadValue()) > 0.05f)
                displayText.AppendLine($"  {control.displayName}: {axis.ReadValue():0.00} [{control.path}]");
        }
    }

    private static bool IsJoyCon(InputDevice device)
    {
        string name = device.displayName;
        return name.Contains("Wireless", System.StringComparison.OrdinalIgnoreCase)
            || name.Contains("Joy-Con", System.StringComparison.OrdinalIgnoreCase);
    }

    private void OnGUI()
    {
        if (!showInGameView || !JoyConDebugSettings.Enabled)
            return;

        GUI.Box(new Rect(12, 12, 560, 300), GUIContent.none);
        GUI.Label(new Rect(22, 20, 540, 284), displayText.ToString());
    }
}
