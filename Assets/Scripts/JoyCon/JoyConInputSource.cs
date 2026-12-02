using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.InputSystem.Switch;

/// <summary>Owns Joy-Con discovery and publishes filtered, gameplay-ready input. No scene object is moved here.</summary>
public sealed class JoyConInputSource : MonoBehaviour
{
    [Header("Device")]
    [SerializeField] private bool useLeftJoyCon = true;
    [SerializeField, Range(0f, 0.9f)] private float stickDeadzone = 0.15f;

    [Header("Gyroscope calibration")]
    [SerializeField] private bool calibrateGyroOnConnect = true;
    [SerializeField, Min(0.1f)] private float calibrationDuration = 2f;
    [SerializeField, Min(0f)] private float calibrationMotionThreshold = 8f;
    [SerializeField] private Vector2 restGravityRange = new Vector2(0.8f, 1.2f);

    public VirtualControllerState State { get; private set; }
    public bool IsCalibrating { get; private set; }
    public bool IsConnected => joyCon != null && joyCon.added;
    public string DeviceName => joyCon != null ? joyCon.displayName : "No Joy-Con";

    private SwitchControllerHID joyCon;
    private Vector2Control moveStick;
    private Vector2Control turnStick;
    private Vector3Control gyro;
    private Vector3Control acceleration;
    private Vector3 gyroBias;
    private Vector3 calibrationSum;
    private int calibrationSamples;
    private float quietTime;
    private bool calibrated;

    public void ConfigureDevice(bool leftJoyCon)
    {
        useLeftJoyCon = leftJoyCon;
        joyCon = null;
    }

    private void Update()
    {
        if (joyCon == null || !joyCon.added) RefreshDevice();
        if (joyCon == null)
        {
            State = default;
            return;
        }

        Vector2 move = ReadDeadzoned(moveStick);
        Vector2 turn = ReadDeadzoned(turnStick);
        Vector3 rawGyro = gyro != null ? gyro.ReadValue() : Vector3.zero;
        Vector3 accel = acceleration != null ? acceleration.ReadValue() : Vector3.zero;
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

    private void RefreshDevice()
    {
        joyCon = null;
        moveStick = null;
        turnStick = null;
        gyro = null;
        acceleration = null;
        State = default;
        IsCalibrating = false;
        calibrated = false;

        foreach (InputDevice device in InputSystem.devices)
        {
            if (useLeftJoyCon && device is SwitchJoyConLHID left)
            {
                joyCon = left;
                moveStick = left.leftStick;
                turnStick = left.rightStick;
                break;
            }
            if (!useLeftJoyCon && device is SwitchJoyConRHID right)
            {
                joyCon = right;
                moveStick = right.rightStick;
                turnStick = right.leftStick;
                break;
            }
        }

        if (joyCon == null) return;
        gyro = joyCon.angularVelocity;
        acceleration = joyCon.acceleration;
        if (!calibrateGyroOnConnect) calibrated = true;
        else RecalibrateGyro();
        Debug.Log($"JoyConInputSource connected to {joyCon.displayName}.", this);
    }

    private void UpdateCalibration(Vector3 rawGyro, Vector3 accel)
    {
        if (!calibrateGyroOnConnect || calibrated || acceleration == null) return;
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

    private Vector2 ReadDeadzoned(Vector2Control control)
    {
        if (control == null) return Vector2.zero;
        Vector2 value = control.ReadValue();
        return value.magnitude < stickDeadzone ? Vector2.zero : Vector2.ClampMagnitude(value, 1f);
    }
}
