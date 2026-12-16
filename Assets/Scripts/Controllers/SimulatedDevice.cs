using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

/// <summary>
/// A development stand-in for one Joy-Con, driven by the keyboard and mouse or by a gamepad
/// (<see cref="SimulatedControllerProvider"/>). It keeps a virtual hand pose and reports the gyroscope and
/// accelerometer readings a real Joy-Con in that pose would give, in the Joy-Con's own sensor axes, so the
/// motion code (sensor fusion, calibration, arm model, racket swings) runs exactly as with real hardware.
///
/// Rest pose: the controller held upright, buttons facing the player. Left Joy-Con sensor axes there:
/// +X up, +Y left, +Z toward the player; right Joy-Con: +X up, +Y right, +Z toward the screen
/// (the same conventions <see cref="ZapBoxSettings"/> maps ZapBoxes to). The accelerometer reads +1 g
/// along "up" at rest. No rumble; no linear acceleration (motion bursts from shaking are not simulated).
/// </summary>
public sealed class SimulatedDevice : MotionDevice
{
    // Each sensor axis expressed in Unity's axes (x right, y up, z toward the screen) at the rest pose.
    private static readonly Vector3[] LeftSensorAxes = { Vector3.up, Vector3.left, Vector3.back };
    private static readonly Vector3[] RightSensorAxes = { Vector3.up, Vector3.right, Vector3.forward };

    private readonly bool leftHand;
    private readonly Vector3[] sensorAxes;
    private readonly string displayName;
    private readonly string uniqueId;
    private readonly string[] buttonNames;

    private bool connected;
    private int buttons, previousButtons;
    private Vector2 stick;
    private bool movedThisFrame;

    // The hand's turn from its rest pose (Unity axes): aim (pointing or dragging), roll around its own
    // forward axis and the swing on top make the target; the pose follows it at the gyro's top speed.
    private Quaternion aim = Quaternion.identity;
    private float roll;
    private Quaternion pose = Quaternion.identity;
    private Quaternion sensorPose = Quaternion.identity;
    private Vector3 angularVelocity;
    private Vector3 acceleration;

    // Scripted swing (key, click or trigger).
    private bool swinging;
    private float swingTime, swingSign, swingAngle;

    internal SimulatedDevice(bool leftHand, string displayName, string uniqueId, string[] buttonNames, bool isGamepad)
    {
        IsGamepad = isGamepad;
        this.leftHand = leftHand;
        sensorAxes = leftHand ? LeftSensorAxes : RightSensorAxes;
        this.displayName = displayName;
        this.uniqueId = uniqueId;
        this.buttonNames = buttonNames;
        acceleration = ToSensorAxes(Vector3.up);
    }

    public override ControllerFamily Family => ControllerFamily.Simulated;
    public override bool IsConnected => connected;
    public override string DisplayName => displayName;
    public override bool IsLeftHand => leftHand;
    public override string UniqueId => uniqueId;
    public override float GyroRange => 2000f;
    /// <summary>The simulated gyro is exact: the motion code must not "correct" drift that is not there.</summary>
    public override bool HasDriftFreeGyro => true;

    public override Vector3 AngularVelocity => connected ? angularVelocity : Vector3.zero;
    public override Vector3 Acceleration => acceleration;

    public override bool HasPrimaryStick => true;
    public override Vector2 PrimaryStick => connected ? stick : Vector2.zero;

    public override bool IsPressed(MotionButton button) => connected && (buttons & Mask(button)) != 0;
    public override bool WasPressedThisFrame(MotionButton button) =>
        connected && (buttons & Mask(button)) != 0 && (previousButtons & Mask(button)) == 0;
    public override bool WasReleasedThisFrame(MotionButton button) =>
        connected && (buttons & Mask(button)) == 0 && (previousButtons & Mask(button)) != 0;

    /// <summary>The key or gamepad button that acts as this <see cref="MotionButton"/>, for on-screen prompts.</summary>
    public string ButtonName(MotionButton button) => buttonNames[(int)button];
    /// <summary>Driven by a gamepad (false: by the keyboard and mouse).</summary>
    public bool IsGamepad { get; }

    private static int Mask(MotionButton button) => 1 << (int)button;

    // ---- Driven by the provider, once per frame ------------------------------------------------

    internal void SetConnected(bool value)
    {
        if (connected == value) return;
        connected = value;
        // A (re)connected controller starts at rest, like a real one being picked up. The input that
        // woke it this frame (a swing key, the mouse) still applies.
        pose = sensorPose = Quaternion.identity;
        angularVelocity = Vector3.zero;
        acceleration = ToSensorAxes(Vector3.up);
        if (!value)
        {
            aim = Quaternion.identity;
            roll = 0f;
            swinging = false;
            swingAngle = 0f;
            buttons = previousButtons = 0;
        }
    }

    internal void BeginFrame()
    {
        previousButtons = buttons;
        buttons = 0;
        stick = Vector2.zero;
        movedThisFrame = false;
    }

    internal void Press(MotionButton button) => buttons |= Mask(button);

    internal void SetStick(Vector2 value) => stick = Vector2.ClampMagnitude(value, 1f);

    /// <summary>Turns the hand by this much around the world's up axis (yaw, + = to the right) and right axis (pitch, + = top away from the player).</summary>
    internal void Turn(float yawDegrees, float pitchDegrees)
    {
        movedThisFrame = true;
        if (yawDegrees == 0f && pitchDegrees == 0f) return;
        aim = Quaternion.AngleAxis(yawDegrees, Vector3.up) * Quaternion.AngleAxis(pitchDegrees, Vector3.right) * aim;
    }

    /// <summary>Points the hand this far from rest (absolute yaw and pitch, signs as for <see cref="Turn"/>).</summary>
    internal void PointAt(float yawDegrees, float pitchDegrees)
    {
        movedThisFrame = true;
        aim = Quaternion.AngleAxis(yawDegrees, Vector3.up) * Quaternion.AngleAxis(pitchDegrees, Vector3.right);
    }

    /// <summary>Keeps the hand where it is this frame (an aim button is held) instead of drifting back to rest.</summary>
    internal void Hold() => movedThisFrame = true;

    /// <summary>Rolls the hand around its own forward axis (+ = top to the left).</summary>
    internal void Roll(float degrees)
    {
        movedThisFrame = true;
        roll = Mathf.Clamp(roll + degrees, -170f, 170f);
    }

    /// <summary>Back to the rest pose (still limited by the top turn speed).</summary>
    internal void Recenter()
    {
        aim = Quaternion.identity;
        roll = 0f;
        swinging = false;
        swingAngle = 0f;
        movedThisFrame = true;
    }

    /// <summary>A quick wind-up and strike around the up axis. Forehand: right hand winds up to the right.</summary>
    internal void StartSwing(bool backhand)
    {
        swinging = true;
        swingTime = 0f;
        bool windUpRight = leftHand ? backhand : !backhand;
        swingSign = windUpRight ? 1f : -1f;
    }

    /// <summary>Applies this frame's motion and works out the sensor readings for it.</summary>
    internal void EndFrame(float dt, SimulatedControllerSettings settings)
    {
        if (!connected) return;

        if (swinging)
        {
            swingTime += dt / Mathf.Max(0.05f, settings.swingSeconds);
            swingAngle = SwingCurve(Mathf.Clamp01(swingTime), settings) * swingSign;
            if (swingTime >= 1f) swinging = false;
        }
        else if (swingAngle != 0f)
        {
            // After the follow-through the hand comes back from the swing quickly.
            swingAngle = Mathf.MoveTowards(swingAngle, 0f, 360f * dt);
        }

        if (!movedThisFrame && settings.returnToRestSpeed > 0f)
        {
            float blend = 1f - Mathf.Exp(-settings.returnToRestSpeed * dt);
            aim = Quaternion.Slerp(aim, Quaternion.identity, blend);
            roll = Mathf.Lerp(roll, 0f, blend);
        }

        Quaternion target = Quaternion.AngleAxis(swingAngle, Vector3.up) * aim * Quaternion.AngleAxis(roll, Vector3.forward);
        // A real gyro tops out: faster turns catch up over the next frames.
        pose = Quaternion.RotateTowards(pose, target, settings.maxTurnDegreesPerSecond * dt);

        Quaternion nextSensorPose = ToSensorRotation(pose);
        Quaternion step = Quaternion.Inverse(sensorPose) * nextSensorPose;
        sensorPose = nextSensorPose;
        step.ToAngleAxis(out float stepAngle, out Vector3 axis);
        if (stepAngle > 180f) stepAngle -= 360f;
        angularVelocity = Mathf.Abs(stepAngle) > 1e-4f && IsFinite(axis) && dt > 0f
            ? axis.normalized * (stepAngle / dt)
            : Vector3.zero;

        // Gravity as the accelerometer sees it: the world's up axis in the hand's own axes.
        acceleration = ToSensorAxes(Quaternion.Inverse(pose) * Vector3.up);
    }

    private static float SwingCurve(float t, SimulatedControllerSettings settings)
    {
        const float windUpPart = 0.4f;
        if (t < windUpPart)
            return settings.swingWindUpDegrees * Mathf.SmoothStep(0f, 1f, t / windUpPart);
        return Mathf.Lerp(settings.swingWindUpDegrees, -settings.swingStrikeDegrees,
            Mathf.SmoothStep(0f, 1f, (t - windUpPart) / (1f - windUpPart)));
    }

    private Vector3 ToSensorAxes(Vector3 unityVector) => new Vector3(
        Vector3.Dot(sensorAxes[0], unityVector),
        Vector3.Dot(sensorAxes[1], unityVector),
        Vector3.Dot(sensorAxes[2], unityVector));

    /// <summary>
    /// The same turn written in the sensor's axes. The sensor frame is right-handed and Unity's is
    /// left-handed, so the axis is re-expressed and the angle changes sign.
    /// </summary>
    private Quaternion ToSensorRotation(Quaternion unityRotation)
    {
        Vector3 axis = ToSensorAxes(new Vector3(unityRotation.x, unityRotation.y, unityRotation.z));
        return new Quaternion(-axis.x, -axis.y, -axis.z, unityRotation.w);
    }

    private static bool IsFinite(Vector3 v) =>
        !float.IsNaN(v.x) && !float.IsNaN(v.y) && !float.IsNaN(v.z) &&
        !float.IsInfinity(v.x) && !float.IsInfinity(v.y) && !float.IsInfinity(v.z);
}

/// <summary>
/// Simulated Joy-Con pairs for development, so minigames can be built and tested without motion
/// controllers and with any number of players. On in the Editor and Development builds by default
/// (<see cref="SimulatedControllerSettings"/>).
///
/// <b>Keyboard and mouse</b> drive one pair at a time out of several (1-8 pick a pair, Tab cycles), so one
/// person can join several players. A pair connects the first time one of its keys is pressed;
/// 0 unplugs the selected pair (to test reconnecting). F1 shows every key.
/// <b>Gamepads</b>: each one is its own pair (left half = left hand).
/// </summary>
public sealed class SimulatedControllerProvider : IMotionDeviceProvider
{
    private sealed class Pair
    {
        public SimulatedDevice left, right;
        public Gamepad gamepad;
        public int number;
        public bool Connected => right.IsConnected;

        public void SetConnected(bool value)
        {
            left.SetConnected(value);
            right.SetConnected(value);
        }
    }

    private static readonly string[] KeyboardLeftNames = { "T", "G", "F", "H", "Q", "-" };
    private static readonly string[] KeyboardRightNames = { "I", "K", "J", "Espacio", "-", "Esc" };
    private static readonly string[] PadLeftNames = { "Cruceta arriba", "Cruceta abajo", "Cruceta izquierda", "Cruceta derecha", "Select", "-" };
    private static readonly string[] PadRightNames = { "X", "B", "Y", "A", "-", "Start" };

    private readonly List<Pair> keyboardPairs = new List<Pair>();
    private readonly List<Pair> padPairs = new List<Pair>();
    private readonly Dictionary<Gamepad, Pair> padLookup = new Dictionary<Gamepad, Pair>();
    private readonly List<MotionDevice> devices = new List<MotionDevice>();
    private Pair lastUsed;
    private int focused;
    private bool overlayCreated;

    /// <summary>The running provider (null when simulated controllers are off).</summary>
    public static SimulatedControllerProvider Active { get; private set; }

    public SimulatedControllerProvider()
    {
        Active = this;
        int count = Mathf.Clamp(SimulatedControllerSettings.Instance.keyboardPairs, 1, 8);
        for (int i = 0; i < count; i++)
        {
            int number = i + 1;
            var pair = new Pair
            {
                number = number,
                left = new SimulatedDevice(true, $"Teclado {number} izq.", $"Sim-Keyboard{number}-L", KeyboardLeftNames, false),
                right = new SimulatedDevice(false, $"Teclado {number} der.", $"Sim-Keyboard{number}-R", KeyboardRightNames, false),
            };
            keyboardPairs.Add(pair);
            devices.Add(pair.left);
            devices.Add(pair.right);
        }
    }

    public ControllerFamily Family => ControllerFamily.Simulated;
    public IReadOnlyList<MotionDevice> Devices => devices;

    /// <summary>The keyboard pair the keys drive now (1-based).</summary>
    public int FocusedPairNumber => focused + 1;
    public int KeyboardPairCount => keyboardPairs.Count;
    public bool FocusedPairConnected => keyboardPairs[focused].Connected;
    public MotionDevice FocusedLeft => keyboardPairs[focused].left;
    public MotionDevice FocusedRight => keyboardPairs[focused].right;
    /// <summary>Any simulated controller has been used this session (the overlay shows from then on).</summary>
    public bool AnyUsed { get; private set; }
    /// <summary>F1 toggles the full key list in the overlay.</summary>
    public bool ShowHelp { get; private set; }

    /// <summary>The pair used last (single-player games), or the first connected one.</summary>
    public MotionDevice GetDevice(bool leftHand)
    {
        Pair pair = lastUsed != null && lastUsed.Connected ? lastUsed : FirstConnected();
        return pair == null ? null : leftHand ? pair.left : pair.right;
    }

    public void SetWantedCount(int count) { }
    public void Release(MotionDevice device) { } // no radio to share
    public void ClearReleased() { }

    public void Tick()
    {
        SimulatedControllerSettings settings = SimulatedControllerSettings.Instance;
        float dt = Mathf.Clamp(Time.unscaledDeltaTime, 0.0001f, 0.1f); // same clamp as the motion code

        foreach (Pair pair in keyboardPairs) { pair.left.BeginFrame(); pair.right.BeginFrame(); }
        foreach (Pair pair in padPairs) { pair.left.BeginFrame(); pair.right.BeginFrame(); }

        ReadKeyboard(settings);
        if (settings.useGamepads) ReadGamepads(settings, dt);

        foreach (Pair pair in keyboardPairs) { pair.left.EndFrame(dt, settings); pair.right.EndFrame(dt, settings); }
        foreach (Pair pair in padPairs) { pair.left.EndFrame(dt, settings); pair.right.EndFrame(dt, settings); }

        if (AnyUsed && settings.showOverlay && !overlayCreated)
        {
            overlayCreated = true;
            SimulatedControllerOverlay.Create();
        }
    }

    private Pair FirstConnected()
    {
        foreach (Pair pair in keyboardPairs) if (pair.Connected) return pair;
        foreach (Pair pair in padPairs) if (pair.Connected) return pair;
        return null;
    }

    private void MarkUsed(Pair pair)
    {
        if (!pair.Connected) pair.SetConnected(true);
        lastUsed = pair;
        AnyUsed = true;
    }

    // ---- Keyboard and mouse --------------------------------------------------------------------

    private void ReadKeyboard(SimulatedControllerSettings settings)
    {
        Keyboard keyboard = Keyboard.current;
        if (keyboard == null) return;
        bool shift = keyboard.leftShiftKey.isPressed || keyboard.rightShiftKey.isPressed;

        if (keyboard.f1Key.wasPressedThisFrame) ShowHelp = !ShowHelp;
        for (int i = 0; i < keyboardPairs.Count; i++)
            if (keyboard[(Key)((int)Key.Digit1 + i)].wasPressedThisFrame) focused = i;
        if (keyboard.tabKey.wasPressedThisFrame)
            focused = (focused + (shift ? keyboardPairs.Count - 1 : 1)) % keyboardPairs.Count;

        Pair pair = keyboardPairs[focused];
        if (keyboard.digit0Key.wasPressedThisFrame && pair.Connected)
        {
            pair.SetConnected(false); // "unplugged": any of its keys connects it again
            return;
        }

        bool wake = false;
        SimulatedDevice left = pair.left, right = pair.right;

        left.SetStick(StickFromKeys(keyboard.dKey, keyboard.aKey, keyboard.wKey, keyboard.sKey, ref wake));
        Bind(left, MotionButton.Up, ref wake, keyboard.tKey);
        Bind(left, MotionButton.Down, ref wake, keyboard.gKey);
        Bind(left, MotionButton.Left, ref wake, keyboard.fKey);
        Bind(left, MotionButton.Right, ref wake, keyboard.hKey);
        Bind(left, MotionButton.Minus, ref wake, keyboard.qKey);

        right.SetStick(StickFromKeys(keyboard.rightArrowKey, keyboard.leftArrowKey, keyboard.upArrowKey, keyboard.downArrowKey, ref wake));
        Bind(right, MotionButton.Up, ref wake, keyboard.iKey);
        Bind(right, MotionButton.Down, ref wake, keyboard.kKey, keyboard.backspaceKey);
        Bind(right, MotionButton.Left, ref wake, keyboard.jKey);
        Bind(right, MotionButton.Right, ref wake, keyboard.spaceKey, keyboard.enterKey, keyboard.numpadEnterKey, keyboard.lKey);
        Bind(right, MotionButton.Plus, ref wake, keyboard.escapeKey, keyboard.pKey);

        // Motion goes to the right hand; with Shift, to the left hand.
        SimulatedDevice hand = shift ? left : right;
        if (keyboard.eKey.wasPressedThisFrame) { hand.StartSwing(backhand: false); wake = true; }
        if (keyboard.rKey.wasPressedThisFrame) { hand.StartSwing(backhand: true); wake = true; }
        if (keyboard.cKey.wasPressedThisFrame) { left.Recenter(); right.Recenter(); wake = true; }

        Mouse mouse = Mouse.current;
        if (mouse != null)
        {
            bool aim = mouse.rightButton.isPressed;
            bool swing = mouse.leftButton.isPressed;
            if (mouse.rightButton.wasPressedThisFrame || mouse.leftButton.wasPressedThisFrame) wake = true;
            if (pair.Connected || wake)
            {
                if (settings.mouseMode == SimulatedControllerSettings.MouseMode.PointAtCursor)
                {
                    // The hand points where the cursor is: centre = rest, edges = the configured angles.
                    // Moving the mouse fast swings; left click = forehand, right click = backhand.
                    Vector2 position = mouse.position.ReadValue();
                    if (Application.isFocused && Screen.width > 0 && Screen.height > 0
                        && position.x >= 0f && position.y >= 0f && position.x <= Screen.width && position.y <= Screen.height)
                    {
                        float x = position.x / Screen.width * 2f - 1f;
                        float y = position.y / Screen.height * 2f - 1f;
                        if (settings.invertMouseY) y = -y;
                        hand.PointAt(x * settings.pointYawDegrees, y * settings.pointPitchDegrees);
                    }
                    if (mouse.leftButton.wasPressedThisFrame) hand.StartSwing(backhand: false);
                    if (mouse.rightButton.wasPressedThisFrame) hand.StartSwing(backhand: true);
                }
                else if (aim || swing)
                {
                    hand.Hold();
                    Vector2 delta = mouse.delta.ReadValue();
                    float degrees = swing ? settings.swingDegreesPerPixel : settings.aimDegreesPerPixel;
                    float pitch = (settings.invertMouseY ? -delta.y : delta.y) * degrees;
                    hand.Turn(delta.x * degrees, pitch);
                }
                float scroll = mouse.scroll.ReadValue().y;
                if (Mathf.Abs(scroll) > 0.01f)
                {
                    // Windows reports 120 per notch; other platforms 1.
                    float notches = Mathf.Abs(scroll) >= 60f ? scroll / 120f : scroll;
                    hand.Roll(notches * settings.rollDegreesPerNotch);
                }
            }
        }

        if (wake) MarkUsed(pair);
        else if (pair.Connected && AnyHeld(left, right)) lastUsed = pair;
    }

    private static bool AnyHeld(SimulatedDevice left, SimulatedDevice right) =>
        left.PrimaryStick != Vector2.zero || right.PrimaryStick != Vector2.zero;

    private static Vector2 StickFromKeys(KeyControl right, KeyControl left, KeyControl up, KeyControl down, ref bool wake)
    {
        Vector2 value = Vector2.zero;
        if (right.isPressed) value.x += 1f;
        if (left.isPressed) value.x -= 1f;
        if (up.isPressed) value.y += 1f;
        if (down.isPressed) value.y -= 1f;
        if (right.wasPressedThisFrame || left.wasPressedThisFrame || up.wasPressedThisFrame || down.wasPressedThisFrame)
            wake = true;
        return value.sqrMagnitude > 1f ? value.normalized : value;
    }

    private static void Bind(SimulatedDevice device, MotionButton button, ref bool wake,
        ButtonControl a, ButtonControl b = null, ButtonControl c = null, ButtonControl d = null)
    {
        BindOne(device, button, ref wake, a);
        BindOne(device, button, ref wake, b);
        BindOne(device, button, ref wake, c);
        BindOne(device, button, ref wake, d);
    }

    private static void BindOne(SimulatedDevice device, MotionButton button, ref bool wake, ButtonControl control)
    {
        if (control == null) return;
        if (control.isPressed) device.Press(button);
        if (control.wasPressedThisFrame) wake = true;
    }

    // ---- Gamepads ------------------------------------------------------------------------------

    private void ReadGamepads(SimulatedControllerSettings settings, float dt)
    {
        foreach (Pair pair in padPairs)
            if (pair.Connected && (pair.gamepad == null || !pair.gamepad.added))
                pair.SetConnected(false);

        foreach (Gamepad pad in Gamepad.all)
        {
            if (!padLookup.TryGetValue(pad, out Pair pair))
            {
                int number = padPairs.Count + 1;
                string id = string.IsNullOrEmpty(pad.description.serial) ? pad.deviceId.ToString() : pad.description.serial;
                pair = new Pair
                {
                    number = number,
                    gamepad = pad,
                    left = new SimulatedDevice(true, $"Mando {number} izq.", $"Sim-Pad{id}-L", PadLeftNames, true),
                    right = new SimulatedDevice(false, $"Mando {number} der.", $"Sim-Pad{id}-R", PadRightNames, true),
                };
                padLookup.Add(pad, pair);
                padPairs.Add(pair);
                devices.Add(pair.left);
                devices.Add(pair.right);
            }
            ReadGamepad(pad, pair, settings, dt);
        }
    }

    private void ReadGamepad(Gamepad pad, Pair pair, SimulatedControllerSettings settings, float dt)
    {
        bool wake = false;
        float aimStep = settings.stickAimDegreesPerSecond * dt;

        // Left half: stick (or aim with LB held), d-pad, Select; LT swings (with LB: backhand); L3 recenters.
        Vector2 leftStick = pad.leftStick.ReadValue();
        if (pad.leftShoulder.isPressed) { pair.left.Hold(); pair.left.Turn(leftStick.x * aimStep, leftStick.y * aimStep); }
        else pair.left.SetStick(leftStick);
        Bind(pair.left, MotionButton.Up, ref wake, pad.dpad.up);
        Bind(pair.left, MotionButton.Down, ref wake, pad.dpad.down);
        Bind(pair.left, MotionButton.Left, ref wake, pad.dpad.left);
        Bind(pair.left, MotionButton.Right, ref wake, pad.dpad.right);
        Bind(pair.left, MotionButton.Minus, ref wake, pad.selectButton);
        if (pad.leftTrigger.wasPressedThisFrame) { pair.left.StartSwing(pad.leftShoulder.isPressed); wake = true; }
        if (pad.leftStickButton.wasPressedThisFrame) { pair.left.Recenter(); wake = true; }

        // Right half, by label: A confirms (Joy-Con A), B goes back, X/Y as on a Joy-Con; Start = +.
        Vector2 rightStick = pad.rightStick.ReadValue();
        if (pad.rightShoulder.isPressed) { pair.right.Hold(); pair.right.Turn(rightStick.x * aimStep, rightStick.y * aimStep); }
        else pair.right.SetStick(rightStick);
        Bind(pair.right, MotionButton.Right, ref wake, pad.buttonSouth);
        Bind(pair.right, MotionButton.Down, ref wake, pad.buttonEast);
        Bind(pair.right, MotionButton.Up, ref wake, pad.buttonWest);
        Bind(pair.right, MotionButton.Left, ref wake, pad.buttonNorth);
        Bind(pair.right, MotionButton.Plus, ref wake, pad.startButton);
        if (pad.rightTrigger.wasPressedThisFrame) { pair.right.StartSwing(pad.rightShoulder.isPressed); wake = true; }
        if (pad.rightStickButton.wasPressedThisFrame) { pair.right.Recenter(); wake = true; }

        if (pad.leftShoulder.wasPressedThisFrame || pad.rightShoulder.wasPressedThisFrame) wake = true;
        if (wake) MarkUsed(pair);
    }
}
