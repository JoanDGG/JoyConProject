using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.InputSystem.Switch;

/// <summary>A Nintendo Joy-Con read through the Switch controller input package.</summary>
public sealed class JoyConDevice : MotionDevice
{
    private readonly SwitchControllerHID hid;
    private readonly bool leftHand;
    private readonly Vector2Control primaryStick;
    private readonly Vector2Control secondaryStick;
    private readonly ButtonControl up, down, left, right, minus, plus;

    public JoyConDevice(SwitchControllerHID device, bool isLeft)
    {
        hid = device;
        leftHand = isLeft;
        primaryStick = isLeft ? device.leftStick : device.rightStick;
        secondaryStick = isLeft ? device.rightStick : device.leftStick;
        if (isLeft)
        {
            up = device.dpad.up;
            down = device.dpad.down;
            left = device.dpad.left;
            right = device.dpad.right;
        }
        else
        {
            // The right Joy-Con has face buttons where the left one has arrows.
            up = device.buttonNorth;    // X
            down = device.buttonSouth;  // B
            left = device.buttonWest;   // Y
            right = device.buttonEast;  // A
        }
        minus = device.select;
        plus = device.start;
    }

    public InputDevice InputDevice => hid;
    public override ControllerFamily Family => ControllerFamily.JoyCon;
    public override bool IsConnected => hid != null && hid.added;
    public override string DisplayName => hid != null ? hid.displayName : "Joy-Con";
    public override bool IsLeftHand => leftHand;

    public override Vector3 AngularVelocity => hid.angularVelocity.ReadValue();
    public override Vector3 Acceleration => hid.acceleration.ReadValue();
    public override Vector3? DriverOrientation => hid.orientation != null ? hid.orientation.ReadValue() : (Vector3?)null;

    /// <summary>The Joy-Con's serial number, read by the input package a moment after connecting.</summary>
    public override string UniqueId
    {
        get
        {
            string serial = hid != null ? hid.SerialNumber : null;
            return string.IsNullOrEmpty(serial) || serial == "N/A" ? null : serial;
        }
    }

    /// <summary>±2000 dps range: the package scales raw int16 readings by 0.070 dps.</summary>
    public override float GyroRange => 32767f * 0.070f;

    public override bool HasPrimaryStick => primaryStick != null;
    public override bool HasSecondaryStick => secondaryStick != null;
    public override Vector2 PrimaryStick => primaryStick != null ? primaryStick.ReadValue() : Vector2.zero;
    public override Vector2 SecondaryStick => secondaryStick != null ? secondaryStick.ReadValue() : Vector2.zero;

    public override bool IsPressed(MotionButton button) => Control(button) is ButtonControl c && c.isPressed;
    public override bool WasPressedThisFrame(MotionButton button) => Control(button) is ButtonControl c && c.wasPressedThisFrame;
    public override bool WasReleasedThisFrame(MotionButton button) => Control(button) is ButtonControl c && c.wasReleasedThisFrame;

    public override bool SupportsRumble => true;

    public override void Rumble(float lowBandAmplitude, float highBandAmplitude,
        float lowBandFrequency, float highBandFrequency)
    {
        if (!IsConnected) return;
        SwitchControllerRumbleProfile profile = SwitchControllerRumbleProfile.CreateNeutral();
        profile.lowBandFrequencyLeft = profile.lowBandFrequencyRight = Mathf.Clamp(lowBandFrequency, 41f, 626f);
        profile.highBandFrequencyLeft = profile.highBandFrequencyRight = Mathf.Clamp(highBandFrequency, 82f, 1253f);
        profile.lowBandAmplitudeLeft = profile.lowBandAmplitudeRight = Mathf.Clamp01(lowBandAmplitude);
        profile.highBandAmplitudeLeft = profile.highBandAmplitudeRight = Mathf.Clamp01(highBandAmplitude);
        hid.Rumble(profile);
    }

    public override void StopRumble()
    {
        if (IsConnected)
            hid.Rumble(SwitchControllerRumbleProfile.CreateNeutral());
    }

    private ButtonControl Control(MotionButton button) => button switch
    {
        MotionButton.Up => up,
        MotionButton.Down => down,
        MotionButton.Left => left,
        MotionButton.Right => right,
        MotionButton.Minus => minus,
        _ => plus,
    };
}

/// <summary>Tracks the left and right Joy-Con among the Input System's devices.</summary>
public sealed class JoyConProvider : IMotionDeviceProvider
{
    private JoyConDevice left;
    private JoyConDevice right;

    public ControllerFamily Family => ControllerFamily.JoyCon;

    public MotionDevice GetDevice(bool leftHand) => leftHand ? left : right;

    public void Tick()
    {
        if (left != null && left.IsConnected && right != null && right.IsConnected)
            return;
        foreach (InputDevice device in InputSystem.devices)
        {
            if ((left == null || !left.IsConnected) && device is SwitchJoyConLHID l && (left == null || left.InputDevice != l))
                left = new JoyConDevice(l, true);
            else if ((right == null || !right.IsConnected) && device is SwitchJoyConRHID r && (right == null || right.InputDevice != r))
                right = new JoyConDevice(r, false);
        }
    }
}
