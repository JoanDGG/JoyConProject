using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using UnityEngine;

/// <summary>
/// Calls into the native ZapBoxBLE plugin (Assets/Plugins/x86_64/ZapBoxBLE.dll, source in
/// Native/ZapBoxBLE), which scans for ZapBox controllers over Bluetooth LE and connects to them.
/// </summary>
internal static class ZapBoxNative
{
    private const string Library = "ZapBoxBLE";

    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    public struct State
    {
        public ulong address;
        public int connected;
        public int firmware;
        public int connectionInterval;
        public uint samples;
        public uint packets;
        public int buttons;
        public int trigger;
        public int stickX;
        public int stickY;
        public float accelX, accelY, accelZ;
        public float gyroX, gyroY, gyroZ;
    }

    [DllImport(Library)] public static extern int ZB_Start();
    [DllImport(Library)] public static extern void ZB_Stop();
    [DllImport(Library)] public static extern int ZB_SlotCount();
    [DllImport(Library)] public static extern int ZB_ReadSlot(int index, out State state);
    [DllImport(Library)] public static extern int ZB_GetStatus(byte[] buffer, int capacity);
    [DllImport(Library)] public static extern void ZB_SetWantedCount(int count);
    [DllImport(Library)] public static extern void ZB_Release(ulong address);
    [DllImport(Library)] public static extern void ZB_ClearReleased();
}

/// <summary>
/// A ZapBox controller (IMU, thumbstick, trigger, A/B/Menu/Grip). Its readings are converted to
/// Joy-Con sensor axes through <see cref="ZapBoxSettings"/>. No rumble.
///
/// Button mapping (by position, see <see cref="MotionButton"/>):
/// Right = A, Down = B, Up = trigger, Left = grip, Plus and Minus = Menu.
/// Holding the thumbstick click swaps the hands (handled by <see cref="ZapBoxProvider"/>).
/// </summary>
public sealed class ZapBoxDevice : MotionDevice
{
    private const int ButtonA = 0x01, ButtonB = 0x02, ButtonMenu = 0x04, ButtonGrip = 0x08, ButtonStick = 0x10;
    private const int VirtualTrigger = 0x20;

    private ZapBoxNative.State state;
    private bool present;
    private bool leftHand;
    private int buttons, previousButtons;
    private Vector2 stick;
    private float trigger;

    // Per-controller calibration learnt while playing.
    private bool calibrated;
    private int stickCentreX, stickCentreY;
    private int stickMinX, stickMaxX, stickMinY, stickMaxY;
    private int triggerMin, triggerMax;

    // Link quality, measured over one-second windows.
    private uint windowPackets, windowSamples;
    private float windowStart = -1f;

    public ZapBoxDevice(ulong address)
    {
        Address = address;
        uniqueId = "ZapBox-" + address.ToString("X12");
    }

    private readonly string uniqueId;

    public ulong Address { get; }
    public override string UniqueId => uniqueId;
    /// <summary>±2000 dps range (see ZapBoxBLE.cpp).</summary>
    public override float GyroRange => 2000f;
    /// <summary>Bluetooth packets received per second (0 until measured).</summary>
    public float PacketsPerSecond { get; private set; }
    /// <summary>IMU samples received per second (0 until measured).</summary>
    public float SamplesPerSecond { get; private set; }
    /// <summary>Seconds this controller has been connected (unscaled time).</summary>
    public float ConnectedSeconds => IsConnected && connectedSince >= 0f ? Time.unscaledTime - connectedSince : 0f;
    private float connectedSince = -1f;
    /// <summary>Firmware version as (major &lt;&lt; 8) | minor.</summary>
    public int Firmware => state.firmware;
    /// <summary>Negotiated BLE connection interval in milliseconds (0 if unknown).</summary>
    public float ConnectionIntervalMs => state.connectionInterval * 1.25f;
    public bool StickClickHeld => IsConnected && (buttons & ButtonStick) != 0;

    public override ControllerFamily Family => ControllerFamily.ZapBox;
    public override bool IsConnected => present && state.connected != 0;
    public override string DisplayName => $"ZapBox {Address & 0xFFFF:X4}";
    public override bool IsLeftHand => leftHand;

    public override Vector3 AngularVelocity =>
        ZapBoxSettings.Instance.ToJoyCon(new Vector3(state.gyroX, state.gyroY, state.gyroZ), leftHand);
    public override Vector3 Acceleration =>
        ZapBoxSettings.Instance.ToJoyCon(new Vector3(state.accelX, state.accelY, state.accelZ), leftHand);

    public override bool HasPrimaryStick => true;
    public override Vector2 PrimaryStick => IsConnected ? SafeStick(stick) : Vector2.zero;
    /// <summary>Analog trigger, 0 (released) to 1 (fully pulled).</summary>
    public float Trigger => IsConnected ? trigger : 0f;

    public override bool IsPressed(MotionButton button) => IsConnected && (buttons & Mask(button)) != 0;
    public override bool WasPressedThisFrame(MotionButton button) =>
        IsConnected && (buttons & Mask(button)) != 0 && (previousButtons & Mask(button)) == 0;
    public override bool WasReleasedThisFrame(MotionButton button) =>
        IsConnected && (buttons & Mask(button)) == 0 && (previousButtons & Mask(button)) != 0;

    internal void SetHand(bool left) => leftHand = left;

    /// <summary>ZapBoxes are identical: the player decides which hand holds each one.</summary>
    public override bool HandIsFixed => false;
    public override void AssignHand(bool left) => leftHand = left;

    internal void MarkGone()
    {
        present = false;
        previousButtons = buttons = 0;
        connectedSince = -1f;
        windowStart = -1f;
    }

    /// <summary>Takes this frame's snapshot from the plugin.</summary>
    internal void Apply(in ZapBoxNative.State snapshot)
    {
        state = snapshot;
        present = true;
        previousButtons = buttons;
        if (snapshot.connected == 0 || snapshot.packets == 0)
        {
            buttons = 0;
            connectedSince = -1f;
            windowStart = -1f;
            return;
        }

        float now = Time.unscaledTime;
        if (connectedSince < 0f) connectedSince = now;
        if (windowStart < 0f || snapshot.packets < windowPackets)
        {
            windowStart = now;
            windowPackets = snapshot.packets;
            windowSamples = snapshot.samples;
        }
        else if (now - windowStart >= 1f)
        {
            float span = now - windowStart;
            PacketsPerSecond = (snapshot.packets - windowPackets) / span;
            SamplesPerSecond = (snapshot.samples - windowSamples) / span;
            windowStart = now;
            windowPackets = snapshot.packets;
            windowSamples = snapshot.samples;
        }

        if (!calibrated)
        {
            // First packet: assume the stick and trigger are at rest.
            calibrated = true;
            stickCentreX = snapshot.stickX;
            stickCentreY = snapshot.stickY;
            stickMinX = stickMaxX = snapshot.stickX;
            stickMinY = stickMaxY = snapshot.stickY;
            triggerMin = Mathf.Min(snapshot.trigger, 0x40);
            triggerMax = triggerMin + 0x40;
        }

        ZapBoxSettings settings = ZapBoxSettings.Instance;
        stickMinX = Mathf.Min(stickMinX, snapshot.stickX);
        stickMaxX = Mathf.Max(stickMaxX, snapshot.stickX);
        stickMinY = Mathf.Min(stickMinY, snapshot.stickY);
        stickMaxY = Mathf.Max(stickMaxY, snapshot.stickY);
        // The raw X axis is lowest when pushed right, so it is inverted.
        float x = -Axis(snapshot.stickX, stickCentreX, stickMinX, stickMaxX, settings.defaultStickRange);
        float y = Axis(snapshot.stickY, stickCentreY, stickMinY, stickMaxY, settings.defaultStickRange);
        Vector2 raw = Vector2.ClampMagnitude(new Vector2(x, y), 1f);
        float magnitude = raw.magnitude;
        stick = magnitude <= settings.stickDeadzone
            ? Vector2.zero
            : raw * ((magnitude - settings.stickDeadzone) / (1f - settings.stickDeadzone) / magnitude);

        triggerMin = Mathf.Min(triggerMin, snapshot.trigger);
        triggerMax = Mathf.Max(triggerMax, snapshot.trigger);
        trigger = Mathf.Clamp01((snapshot.trigger - triggerMin) / (float)Mathf.Max(1, triggerMax - triggerMin));

        bool triggerWasDown = (previousButtons & VirtualTrigger) != 0;
        float threshold = triggerWasDown ? settings.triggerPressThreshold - 0.1f : settings.triggerPressThreshold;
        buttons = (snapshot.buttons & 0x1F) | (trigger >= threshold ? VirtualTrigger : 0);
    }

    private static float Axis(int raw, int centre, int min, int max, int defaultRange)
    {
        int delta = raw - centre;
        int range = delta >= 0 ? Mathf.Max(defaultRange, max - centre) : Mathf.Max(defaultRange, centre - min);
        return Mathf.Clamp(delta / (float)range, -1f, 1f);
    }

    private static int Mask(MotionButton button) => button switch
    {
        MotionButton.Right => ButtonA,
        MotionButton.Down => ButtonB,
        MotionButton.Up => VirtualTrigger,
        MotionButton.Left => ButtonGrip,
        _ => ButtonMenu, // Plus and Minus
    };
}

/// <summary>
/// Finds ZapBox controllers through the native plugin and assigns them to hands. The first one
/// to connect becomes the right hand. In the sync window, pressing A picks the right hand;
/// anywhere, holding a thumbstick click swaps the hands. The choice is remembered per controller.
/// </summary>
public sealed class ZapBoxProvider : IMotionDeviceProvider
{
    private const string RightHandKey = "ZapBox.RightHand";

    private readonly Dictionary<ulong, ZapBoxDevice> devices = new Dictionary<ulong, ZapBoxDevice>();
    private readonly List<ZapBoxDevice> connectionOrder = new List<ZapBoxDevice>();
    private readonly HashSet<ZapBoxDevice> seen = new HashSet<ZapBoxDevice>();
    private readonly List<MotionDevice> deviceList = new List<MotionDevice>();
    private int wantedCount = 2;
    private bool wantedCountUnsupported;
    private ZapBoxDevice left, right;
    private bool started, unavailable;
    private int slotCount;
    private float stickHeldSince = -1f;
    private bool swapLatched;
    private static readonly byte[] statusBuffer = new byte[1024];

    public ControllerFamily Family => ControllerFamily.ZapBox;

    /// <summary>Raised after the player swaps which controller is the left/right hand.</summary>
    public static event Action HandsSwapped;

    /// <summary>The plugin's last status line (scanning, connected, errors), for debug display.</summary>
    public static string Status
    {
        get
        {
            try
            {
                int length = ZapBoxNative.ZB_GetStatus(statusBuffer, statusBuffer.Length);
                return System.Text.Encoding.UTF8.GetString(statusBuffer, 0, Mathf.Max(0, length));
            }
            catch (Exception) { return "ZapBox plugin unavailable"; }
        }
    }

    /// <summary>
    /// Stops the plugin's scanner and disconnects every ZapBox. A connected ZapBox stops advertising, so
    /// another program (e.g. a build while the Editor is open) can only find it once this process lets go.
    /// The next Play session starts the scanner again. Outside Play mode only (Editor).
    /// </summary>
    public static bool StopScanner()
    {
        try
        {
            ZapBoxNative.ZB_Stop();
            return true;
        }
        catch (Exception exception) when (exception is DllNotFoundException || exception is EntryPointNotFoundException)
        {
            return false;
        }
    }

    public MotionDevice GetDevice(bool leftHand) => leftHand ? left : right;
    public IReadOnlyList<MotionDevice> Devices => deviceList;

    /// <summary>
    /// How many ZapBoxes to keep scanning for (0-8; 0 = stop scanning). Scanning delays the connected controllers'
    /// packets, so the plugin stops once this many are connected and resumes if one drops.
    /// </summary>
    public void SetWantedCount(int count)
    {
        count = Mathf.Clamp(count, 0, 8);
        if (count == wantedCount) return;
        wantedCount = count;
        if (started) ApplyWantedCount();
    }

    private void ApplyWantedCount()
    {
        if (wantedCountUnsupported) { WarnOldPlugin(); return; }
        try { ZapBoxNative.ZB_SetWantedCount(wantedCount); }
        catch (EntryPointNotFoundException)
        {
            wantedCountUnsupported = true;
            WarnOldPlugin();
        }
    }

    private bool releaseUnsupported;
    private readonly HashSet<ulong> released = new HashSet<ulong>();

    /// <summary>
    /// Disconnects a ZapBox nobody holds: its packets share the Bluetooth radio with the controllers in use
    /// (Joy-Cons included) and delay them. It stays disconnected until <see cref="ClearReleased"/>.
    /// </summary>
    public void Release(MotionDevice device)
    {
        if (!(device is ZapBoxDevice zapBox) || !started || releaseUnsupported || !released.Add(zapBox.Address)) return;
        try { ZapBoxNative.ZB_Release(zapBox.Address); }
        catch (EntryPointNotFoundException)
        {
            releaseUnsupported = true;
            Debug.LogWarning("The ZapBox plugin in Assets/Plugins is an old build: unused ZapBoxes stay connected during " +
                "matches and can delay the other controllers. Close Unity and copy Native/ZapBoxBLE/obj/ZapBoxBLE.dll " +
                "over Assets/Plugins/x86_64/ZapBoxBLE.dll.");
        }
    }

    public void ClearReleased()
    {
        if (released.Count == 0 || !started) return;
        released.Clear();
        ClearReleasedNative();
    }

    private void ClearReleasedNative()
    {
        if (releaseUnsupported) return;
        try { ZapBoxNative.ZB_ClearReleased(); }
        catch (EntryPointNotFoundException) { releaseUnsupported = true; }
    }

    private bool oldPluginWarned;

    private void WarnOldPlugin()
    {
        if (oldPluginWarned || wantedCount <= 2) return;
        oldPluginWarned = true;
        Debug.LogWarning("The ZapBox plugin in Assets/Plugins is an old build: it connects at most 2 ZapBoxes. " +
            "Close Unity and copy Native/ZapBoxBLE/obj/ZapBoxBLE.dll over Assets/Plugins/x86_64/ZapBoxBLE.dll.");
    }

    public void Tick()
    {
        if (unavailable || !EnsureStarted()) return;

        seen.Clear();
        for (int i = 0; i < slotCount; i++)
        {
            if (ZapBoxNative.ZB_ReadSlot(i, out ZapBoxNative.State state) == 0) continue;
            if (!devices.TryGetValue(state.address, out ZapBoxDevice device))
            {
                device = new ZapBoxDevice(state.address);
                devices.Add(state.address, device);
                deviceList.Add(device);
            }
            bool wasConnected = device.IsConnected;
            device.Apply(state);
            if (device.IsConnected && !wasConnected)
            {
                connectionOrder.Remove(device);
                connectionOrder.Add(device);
            }
            seen.Add(device);
        }
        foreach (ZapBoxDevice device in devices.Values)
            if (!seen.Contains(device)) device.MarkGone();

        // In multiplayer games PlayerRoster decides the hands (ControllerHub.ManualHandAssignment).
        if (!ControllerHub.ManualHandAssignment)
        {
            AssignHands();
            CheckHandAssignment();
            CheckHandSwap();
        }
        LogScanStatus();
        LogLinkQuality();
    }

    private float nextStatusLogTime;
    private readonly HashSet<ZapBoxDevice> linkLogged = new HashSet<ZapBoxDevice>();

    /// <summary>
    /// Once per connection, logs each controller's Bluetooth link: a long interval or a low packet
    /// rate means its input arrives late (Windows chose a slow link, or the radio is busy).
    /// </summary>
    [System.Diagnostics.Conditional("UNITY_EDITOR")]
    private void LogLinkQuality()
    {
        if (!ZapBoxSettings.Instance.logScanStatus) return;
        foreach (ZapBoxDevice device in devices.Values)
        {
            if (!device.IsConnected)
            {
                linkLogged.Remove(device);
                continue;
            }
            if (device.ConnectedSeconds < 4f || linkLogged.Contains(device)) continue;
            linkLogged.Add(device);
            string hand = device == left ? "left" : device == right ? "right" : "unassigned";
            string interval = device.ConnectionIntervalMs > 0f ? $"{device.ConnectionIntervalMs:0.#} ms" : "unknown";
            Debug.Log($"[ZapBox] {device.DisplayName} ({hand} hand): link interval {interval}, " +
                      $"{device.PacketsPerSecond:0} packets/s, {device.SamplesPerSecond:0} IMU samples/s. " +
                      "15 ms (~67 packets/s) is the fastest link Windows gives apps; 30 ms or more feels laggy.");
        }
    }

    [System.Diagnostics.Conditional("UNITY_EDITOR")]
    private void LogScanStatus()
    {
        if (!ZapBoxSettings.Instance.logScanStatus || Time.unscaledTime < nextStatusLogTime) return;
        if ((left != null && left.IsConnected) || (right != null && right.IsConnected)) return;
        nextStatusLogTime = Time.unscaledTime + 5f;
        Debug.Log($"[ZapBox] {Status}");
    }

    private bool EnsureStarted()
    {
        if (started) return true;
        try
        {
            ZapBoxNative.ZB_Start();
            slotCount = ZapBoxNative.ZB_SlotCount();
            started = true;
            ApplyWantedCount(); // the plugin may still hold another Play session's count (Editor)
            ClearReleasedNative(); // ...and the controllers it set aside
#if !UNITY_EDITOR
            // In the Editor the scanner keeps running between Play sessions so controllers stay connected.
            Application.quitting += ZapBoxNative.ZB_Stop;
#endif
            return true;
        }
        catch (Exception exception) when (exception is DllNotFoundException || exception is EntryPointNotFoundException)
        {
            unavailable = true;
            Debug.LogWarning($"ZapBox support disabled: the ZapBoxBLE plugin could not be loaded ({exception.Message}).");
            return false;
        }
    }

    private void AssignHands()
    {
        ulong savedRight = ParseAddress(PlayerPrefs.GetString(RightHandKey, ""));
        ZapBoxDevice newRight = null;
        foreach (ZapBoxDevice device in connectionOrder)
            if (device.IsConnected && device.Address == savedRight) newRight = device;
        if (newRight == null && right != null && right.IsConnected) newRight = right;
        if (newRight == null) newRight = FirstConnectedExcept(left != null && left.IsConnected ? left : null);

        ZapBoxDevice newLeft = left != null && left.IsConnected && left != newRight ? left : FirstConnectedExcept(newRight);

        // Keep a disconnected controller in its hand so it comes back to the same hand.
        if (newRight == null && right != newLeft) newRight = right;
        if (newLeft == null && left != newRight) newLeft = left;

        right = newRight;
        left = newLeft;
        right?.SetHand(false);
        left?.SetHand(true);
    }

    private ZapBoxDevice FirstConnectedExcept(ZapBoxDevice excluded)
    {
        foreach (ZapBoxDevice device in connectionOrder)
            if (device.IsConnected && device != excluded) return device;
        return null;
    }

    /// <summary>Holding a thumbstick click swaps the hands (once per hold).</summary>
    private void CheckHandSwap()
    {
        bool held = (left != null && left.StickClickHeld) || (right != null && right.StickClickHeld);
        if (!held)
        {
            stickHeldSince = -1f;
            swapLatched = false;
            return;
        }
        if (stickHeldSince < 0f) stickHeldSince = Time.unscaledTime;
        if (swapLatched || Time.unscaledTime - stickHeldSince < ZapBoxSettings.Instance.swapHandsHoldSeconds) return;

        swapLatched = true;
        SwapHands();
    }

    /// <summary>
    /// While the sync window is open, pressing A on a controller makes it the right hand
    /// (the other one becomes the left). Set by <see cref="JoyConSyncWindow"/>.
    /// </summary>
    public static bool HandAssignmentActive { get; set; }

    private void CheckHandAssignment()
    {
        if (HandAssignmentActive && left != null && left.WasPressedThisFrame(MotionButton.Right))
            SwapHands();
    }

    private void SwapHands()
    {
        (left, right) = (right, left);
        right?.SetHand(false);
        left?.SetHand(true);
        if (right != null) PlayerPrefs.SetString(RightHandKey, right.Address.ToString("X12"));
        else PlayerPrefs.DeleteKey(RightHandKey);
        HandsSwapped?.Invoke();
    }

    private static ulong ParseAddress(string text) =>
        ulong.TryParse(text, System.Globalization.NumberStyles.HexNumber, null, out ulong value) ? value : 0;
}
