using UnityEngine;

/// <summary>
/// Publishes filtered, gameplay-ready input from one hand's motion controller (Joy-Con, ZapBox...),
/// for the player set in <see cref="PlayerIndex"/> (see <see cref="PlayerRoster"/>). No scene object is moved here.
/// </summary>
public sealed class JoyConInputSource : MonoBehaviour
{
    [Header("Device")]
    [SerializeField] private bool useLeftJoyCon = true;
    [Tooltip("Which player holds this controller (0 = player 1).")]
    [SerializeField, Min(0)] private int playerIndex;
    [SerializeField, Range(0f, 0.9f)] private float stickDeadzone = 0.15f;

    [Header("Gyroscope calibration")]
    [SerializeField] private bool calibrateGyroOnConnect = true;
    [SerializeField, Min(0.1f)] private float calibrationDuration = 2f;
    [SerializeField, Min(0f)] private float calibrationMotionThreshold = 8f;
    [SerializeField] private Vector2 restGravityRange = new Vector2(0.8f, 1.2f);

    public VirtualControllerState State { get; private set; }
    public bool IsCalibrating { get; private set; }
    public bool IsConnected => device != null && device.IsConnected;
    public string DeviceName => device != null ? device.DisplayName : "No controller";

    private MotionDevice device;
    private Vector3 gyroBias;
    private Vector3 calibrationSum;
    private int calibrationSamples;
    private float quietTime;
    private bool calibrated;

    public void ConfigureDevice(bool leftJoyCon)
    {
        useLeftJoyCon = leftJoyCon;
        device = null;
    }

    /// <summary>Which player holds this controller (0 = player 1).</summary>
    public int PlayerIndex
    {
        get => playerIndex;
        set { playerIndex = Mathf.Max(0, value); device = null; }
    }

    private void Update()
    {
        MotionDevice current = PlayerRoster.GetDevice(playerIndex, useLeftJoyCon);
        if (device == null || !device.IsConnected || current != device) RefreshDevice(current);
        if (device == null)
        {
            State = default;
            return;
        }

        Vector2 move = device.HasPrimaryStick ? Deadzone(device.PrimaryStick) : Vector2.zero;
        Vector2 turn = device.HasSecondaryStick ? Deadzone(device.SecondaryStick) : Vector2.zero;
        Vector3 rawGyro = device.AngularVelocity;
        Vector3 accel = device.Acceleration;
        UpdateCalibration(rawGyro, accel);
        Vector3 correctedGyro = calibrated ? rawGyro - gyroBias : rawGyro;
        State = new VirtualControllerState(move, turn, correctedGyro, accel, true);
    }

    public void RecalibrateGyro()
    {
        calibrated = false;
        IsCalibrating = true;
        gyroBias = Vector3.zero;
        calibrationSum = Vector3.zero;
        calibrationSamples = 0;
        quietTime = 0f;
    }

    private void RefreshDevice(MotionDevice candidate)
    {
        device = candidate != null && candidate.IsConnected ? candidate : null;
        State = default;
        IsCalibrating = false;
        calibrated = false;
        if (device == null) return;

        if (!calibrateGyroOnConnect) calibrated = true;
        else RecalibrateGyro();
        if (JoyConDebugSettings.Enabled)
            Debug.Log($"JoyConInputSource connected to {device.DisplayName}.", this);
    }

    private void UpdateCalibration(Vector3 rawGyro, Vector3 accel)
    {
        if (!calibrateGyroOnConnect || calibrated) return;
        IsCalibrating = true;
        bool atRest = accel.magnitude >= restGravityRange.x && accel.magnitude <= restGravityRange.y;
        bool quiet = rawGyro.magnitude <= calibrationMotionThreshold;
        if (!atRest || !quiet)
        {
            calibrationSum = Vector3.zero;
            calibrationSamples = 0;
            quietTime = 0f;
            return;
        }

        calibrationSum += rawGyro;
        calibrationSamples++;
        quietTime += Time.unscaledDeltaTime;
        if (quietTime < calibrationDuration || calibrationSamples == 0) return;

        gyroBias = calibrationSum / calibrationSamples;
        calibrated = true;
        IsCalibrating = false;
    }

    private Vector2 Deadzone(Vector2 value) =>
        value.magnitude < stickDeadzone ? Vector2.zero : Vector2.ClampMagnitude(value, 1f);
}
