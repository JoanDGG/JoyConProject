using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.InputSystem.Switch;
using UnityEngine.Events;

/// <summary>
/// Moves the cylinder with the selected Joy-Con stick and tests gyro rotation.
/// </summary>
public sealed class JoyConCylinderMover : MonoBehaviour
{
    [System.Serializable]
    public sealed class TapHoldEvents
    {
        public UnityEvent OnTap = new UnityEvent();
        public UnityEvent OnHold = new UnityEvent();
        public UnityEvent OnRelease = new UnityEvent();
    }

    private struct ButtonPressTracker
    {
        public bool IsDown;
        public bool HoldInvoked;
        public float PressedAt;
    }

    private enum GyroRotationMode
    {
        Disabled,
        AngularVelocity,
        FollowOrientation
    }

    private enum MovementInputSource
    {
        None,
        Stick,
        TiltFromAccelerometer,
        AccelerometerTranslation
    }

    private enum JoystickSource
    {
        MoveStick,
        TurnStick
    }

    private enum AccelerationAxis
    {
        X,
        Y,
        Z
    }

    [Header("Settings")]
    [SerializeField] private bool isLeftJoyCon = true;
    [Tooltip("Turn off to let a separate movement component own this transform.")]
    [SerializeField] private bool driveMovement = true;
    [Tooltip("Turn off to let a separate rotation component own this transform.")]
    [SerializeField] private bool driveRotation = true;
    [Tooltip("Turn off to let a separate visual component own the joystick mesh.")]
    [SerializeField] private bool driveJoystickVisual = true;

    [Header("Additional stick target")]
    [Tooltip("Optional transform to move horizontally with this Joy-Con stick, independently from this controller's sensor movement.")]
    [SerializeField] private Transform stickMovementTarget;
    [SerializeField, Min(0f)] private float stickTargetMoveSpeed = 6f;
    [SerializeField] private Vector2 stickTargetHorizontalBounds = new Vector2(-4f, 4f);

    [Header("Movement")]
    [SerializeField] private MovementInputSource movementInputSource = MovementInputSource.Stick;
    [SerializeField] private float moveSpeed = 3f;
    [SerializeField] private float deadzone = 0.15f;
    [Tooltip("Joy-Con tilt angle, relative to the recentered pose, that reaches the movement bounds.")]
    [SerializeField, Min(1f)] private float tiltRangeDegrees = 25f;
    [Tooltip("How quickly the object follows the tilt target. Lower values are smoother but add more lag.")]
    [SerializeField, Min(0.1f)] private float tiltPositionSmoothing = 9f;
    [Tooltip("Ignore linear acceleration smaller than this value, in g.")]
    [SerializeField, Min(0f)] private float accelerationDeadzone = 0.03f;
    [SerializeField, Min(0f)] private float translationSensitivity = 5f;
    [Tooltip("Optional gentle return to the initial position while the Joy-Con is at rest. 0 disables auto-centering.")]
    [SerializeField, Min(0f)] private float forceReturnToCenter = 5f;
    [Tooltip("How quickly movement velocity slows after the Joy-Con stops accelerating.")]
    [SerializeField, Min(0f)] private float movementDamping = 3f;
    [SerializeField, Min(0.1f)] private float maxTranslationSpeed = 3f;
    [Tooltip("When acceleration and rotation both stay below their thresholds, hold the current position and stop residual drift.")]
    [SerializeField, Min(0f)] private float stationaryResetDuration = 0.2f;
    [SerializeField, Min(0f)] private float stationaryGyroThreshold = 3f;
    [Tooltip("Accelerometer magnitude must be within this many g of rest gravity to count as 'held still'. Independent from Acceleration Deadzone.")]
    [SerializeField, Min(0.005f)] private float stationaryAccelThreshold = 0.03f;
    [Tooltip("Which Joy-Con sensor axis drives vertical movement in Accelerometer Translation mode.")]
    [SerializeField] private AccelerationAxis verticalMovementAxis = AccelerationAxis.Y;
    [SerializeField, Min(0f)] private float verticalMovementLimit = 3f;

    [Header("Sensor fusion (shared by rotation and translation)")]
    [Tooltip("Drive the model rotation from the fused orientation (gyro + gravity correction) instead of raw gyro integration.")]
    [SerializeField] private bool useFusedOrientation = true;
    [Tooltip("How quickly gravity pulls pitch/roll back to the truth while the Joy-Con isn't accelerating. 0 = gyro only.")]
    [SerializeField, Min(0f)] private float tiltCorrectionRate = 1.5f;
    [Tooltip("Gravity correction fades out when the accelerometer magnitude differs from its rest value by this many g.")]
    [SerializeField, Min(0.01f)] private float tiltTrustWindow = 0.12f;
    [Tooltip("Flip this if 'Linear accel' in the debug readout changes while you only ROTATE the Joy-Con in place.")]
    [SerializeField] private bool flipFusionRotationDirection = false;
    [Tooltip("Accelerometer Translation moves only up/down, using gravity to define 'up' (no axis picking needed).")]
    [SerializeField] private bool verticalOnlyMovement = true;
    [Tooltip("Extra gain applied only to vertical movement. Increase this to make lifting the Joy-Con move the model farther.")]
    [SerializeField, Min(0f)] private float verticalMovementGain = 2.5f;
    [Tooltip("Maximum camera-local vertical travel from the hand's starting height when configured as a first-person controller.")]
    [SerializeField, Min(0.05f)] private float firstPersonVerticalRange = 0.3f;

    [Header("Sensor sanity checks")]
    [Tooltip("During calibration only accelerometer samples whose magnitude (in g) is inside this range count as 'at rest'. Anything else restarts the quiet timer.")]
    [SerializeField] private Vector2 restGravityRange = new Vector2(0.8f, 1.2f);
    [Tooltip("Accelerometer samples above this magnitude (g) are treated as corrupt and ignored.")]
    [SerializeField, Min(1f)] private float maxPlausibleAccel = 16f;
    [Tooltip("Gyro samples above this magnitude (deg/s) are treated as corrupt and ignored.")]
    [SerializeField, Min(1f)] private float maxPlausibleGyro = 4000f;

    [Header("Joystick visual (spring-loaded lever)")]
    [Tooltip("Child transform that tilts like a real joystick shaft. Leave empty to disable.")]
    [SerializeField] private Transform joystickVisual;
    [SerializeField] private JoystickSource joystickSource = JoystickSource.MoveStick;
    [Tooltip("Tilt of the shaft at full stick deflection, in degrees.")]
    [SerializeField, Range(1f, 45f)] private float joystickMaxTiltDegrees = 25f;
    [Tooltip("Spring stiffness pulling the shaft toward the stick input. Higher = snappier.")]
    [SerializeField, Min(1f)] private float joystickStiffness = 350f;
    [Tooltip("0.3-0.5 gives a small springy rebound on release like a real stick; 1 = no rebound.")]
    [SerializeField, Range(0.05f, 2f)] private float joystickDampingRatio = 0.4f;
    [SerializeField] private bool joystickInvertX = false;
    [SerializeField] private bool joystickInvertY = false;

    [Header("Rotation")]
    [SerializeField] private bool rotateWithStick = false;
    [SerializeField] private bool rotateWithGyroscope = true;
    [SerializeField] private GyroRotationMode gyroRotationMode = GyroRotationMode.AngularVelocity;
    [SerializeField] private float stickTurnSpeed = 100f;
    [Tooltip("Multiplier applied to gyro angular velocity. SwitchControllerInput reports degrees/sec.")]
    [SerializeField] private float gyroSensitivity = 1f;
    [Tooltip("Ignore small corrected gyro readings after bias subtraction.")]
    [SerializeField] private float gyroDeadzone = 0.08f;
    [Tooltip("Invert the Joy-Con gyro's sensor X reading before mapping it to cylinder rotation.")]
    [SerializeField] private bool invertGyroXAxis = true;
    [Tooltip("Invert the Joy-Con gyro's sensor Y reading before mapping it to cylinder rotation.")]
    [SerializeField] private bool invertGyroYAxis = false;
    [Tooltip("Invert the Joy-Con gyro's sensor Z reading before mapping it to cylinder rotation.")]
    [SerializeField] private bool invertGyroZAxis = false;
    [Tooltip("Swap the Joy-Con gyro's X and Y readings before mapping them to cylinder rotation.")]
    [SerializeField] private bool swapGyroYAxisAndZAxis = false;

    [Header("Smoothing")]
    [Tooltip("Low-pass response for gyro input. Lower values are smoother but add more lag.")]
    [SerializeField, Min(0.1f)] private float gyroInputSmoothing = 12f;
    [Tooltip("How quickly the cylinder follows its target rotation. Lower values are smoother but add more lag.")]
    [SerializeField, Min(0.1f)] private float rotationSmoothing = 20f;

    [Header("Automatic gyro drift calibration")]
    [SerializeField] private bool autoCalibrateGyroOnConnect = true;
    [Tooltip("Keep the Joy-Con still for this long while it measures gyro bias.")]
    [SerializeField] private float calibrationDuration = 2f;
    [Tooltip("If gyro motion exceeds this rate while calibrating, the quiet interval restarts.")]
    [SerializeField] private float calibrationMotionThreshold = 8f;

    [Header("D-pad and +/- button events")]
    [Tooltip("A press shorter than this fires Tap on release; a longer press fires Hold once while held.")]
    [SerializeField, Min(0f)] private float buttonHoldDuration = 0.05f;
    [SerializeField] private TapHoldEvents dpadUp = new TapHoldEvents();
    [SerializeField] private TapHoldEvents dpadDown = new TapHoldEvents();
    [SerializeField] private TapHoldEvents dpadLeft = new TapHoldEvents();
    [SerializeField] private TapHoldEvents dpadRight = new TapHoldEvents();
    [SerializeField] private TapHoldEvents minusButton = new TapHoldEvents();
    [SerializeField] private TapHoldEvents plusButton = new TapHoldEvents();

    [Header("Movement bounds")]
    [SerializeField] private bool keepInsideBounds = true;
    [SerializeField] private Vector2 bounds = new Vector2(4f, 3f);
    [SerializeField] private bool showGyroReadout = true;

    private SwitchControllerHID joyCon;
    private Vector2Control moveStick;
    private Vector2Control turnStick;
    private Vector3Control gyro;
    private Vector3Control acceleration;
    private Vector3Control packageOrientation;
    private Vector2 neutralTilt;
    private Vector2 filteredTilt;
    private Vector3 tiltOriginPosition;
    private bool tiltReferenceCaptured;
    private Vector3 referenceGravityAcceleration;
    private Vector3 translationVelocity;
    private Vector3 translationOriginPosition;
    private Vector3 translationOriginLocalPosition;
    private bool translationLocalOriginCaptured;
    private bool firstPersonHandMode;
    private Quaternion sensorToReferenceRotation = Quaternion.identity;
    private float stationaryTime;
    private Quaternion fusedOrientation = Quaternion.identity;
    private bool fusionReady;
    private Vector2 joystickTilt;
    private Vector2 joystickTiltVelocity;
    private Quaternion joystickBaseLocalRotation = Quaternion.identity;
    private bool joystickBaseCaptured;
    private bool verticalBrakeHold;
    private int verticalBrakeDirection;
    private float verticalBrakeHoldTime;
    private float verticalBrakeReleaseTime;
    private Vector3 calibrationAccelSum;
    private Vector3 lastLinearAcceleration;
    private bool accelerometerPoseReferenceReady;
    private ButtonControl dpadUpControl;
    private ButtonControl dpadDownControl;
    private ButtonControl dpadLeftControl;
    private ButtonControl dpadRightControl;
    private ButtonControl minusButtonControl;
    private ButtonControl plusButtonControl;

    private Vector3 gyroBias;
    private Vector3 calibrationSum;
    private Vector3 lastRawGyro;
    private Vector3 lastCorrectedGyro;
    private Vector3 filteredGyro;
    private Vector3 integratedGyroAngles;
    private Quaternion orientationStartRotation;
    private Quaternion targetRotation;
    private float calibrationQuietTime;
    private int calibrationSampleCount;
    private bool calibrationActive;
    private bool gyroBiasCalibrated;
    private bool warnedNoMoveStick;
    private bool warnedNoSecondStick;
    private bool warnedNoGyro;
    private GyroRotationMode lastRotationMode;
    private bool rotationModeInitialized;
    private bool gyroFilterInitialized;
    private ButtonPressTracker dpadUpTracker;
    private ButtonPressTracker dpadDownTracker;
    private ButtonPressTracker dpadLeftTracker;
    private ButtonPressTracker dpadRightTracker;
    private ButtonPressTracker minusButtonTracker;
    private ButtonPressTracker plusButtonTracker;

    public bool IsConnected => joyCon != null && joyCon.added;
    public bool IsLeftController => isLeftJoyCon;
    public bool IsGyroCalibrated => !autoCalibrateGyroOnConnect || gyroBiasCalibrated;
    public bool IsGyroCalibrationActive => calibrationActive;
    public float GyroCalibrationProgress => IsGyroCalibrated
        ? 1f
        : calibrationActive
            ? Mathf.Clamp01(calibrationQuietTime / Mathf.Max(0.01f, calibrationDuration))
            : 0f;
    public float GyroCalibrationSecondsRemaining => calibrationActive
        ? Mathf.Max(0f, calibrationDuration - calibrationQuietTime)
        : Mathf.Max(0f, calibrationDuration);
    public string ConnectedDeviceName => IsConnected ? joyCon.displayName : "disconnected";
    /// <summary>The right Joy-Con's A face button is reported as the east button.</summary>
    public bool AButtonPressedThisFrame => !isLeftJoyCon && dpadRightControl != null
        && dpadRightControl.wasPressedThisFrame;

    /// <summary>Returns a read-only snapshot for gameplay systems, without exposing Input System controls.</summary>
    public VirtualControllerState ReadControllerState()
    {
        bool connected = joyCon != null && joyCon.added;
        Vector2 move = connected && moveStick != null ? ApplyDeadzone(moveStick.ReadValue(), deadzone) : Vector2.zero;
        Vector2 turn = connected && turnStick != null ? ApplyDeadzone(turnStick.ReadValue(), deadzone) : Vector2.zero;
        Vector3 angularVelocity = connected && gyro != null
            ? (gyroBiasCalibrated ? lastCorrectedGyro : gyro.ReadValue())
            : Vector3.zero;
        Vector3 accel = connected && acceleration != null ? acceleration.ReadValue() : Vector3.zero;
        return new VirtualControllerState(move, turn, angularVelocity, accel, connected);
    }

    /// <summary>Allows scene rigs to hide the legacy diagnostic overlay while retaining sensor-driven motion.</summary>
    public void SetDebugReadout(bool visible) => showGyroReadout = visible;

    /// <summary>Lets a parented first-person hand inherit camera movement and rotation without world-space recentering or clamping.</summary>
    public void ConfigureForFirstPersonHand()
    {
        firstPersonHandMode = true;
        forceReturnToCenter = 0f;
        keepInsideBounds = false;
        rotationModeInitialized = false;
    }

    /// <summary>Routes this Joy-Con's stick X axis to another transform while this object keeps using IMU movement/rotation.</summary>
    public void ConfigureStickMovementTarget(Transform target, float speed, float minX, float maxX)
    {
        stickMovementTarget = target;
        stickTargetMoveSpeed = Mathf.Max(0f, speed);
        stickTargetHorizontalBounds = new Vector2(Mathf.Min(minX, maxX), Mathf.Max(minX, maxX));
    }

    private void Update()
    {
        if (joyCon == null || !joyCon.added)
        {
            RefreshDevices();
            if (joyCon == null)
                return;
        }

        if (!rotationModeInitialized)
        {
            targetRotation = GetDrivenRotation();
            orientationStartRotation = GetDrivenRotation();
            lastRotationMode = gyroRotationMode;
            rotationModeInitialized = true;
        }

        ProcessJoyConButtons();
        if (driveJoystickVisual)
            UpdateJoystickVisual();
        UpdateStickMovementTarget();

        bool applyGyroRotation = driveRotation && rotateWithGyroscope && !rotateWithStick;
        if (applyGyroRotation || !driveRotation || movementInputSource == MovementInputSource.AccelerometerTranslation)
            UpdateGyroscope(applyGyroRotation);

        if (driveMovement && movementInputSource == MovementInputSource.Stick && moveStick != null)
        {
            Vector2 input = ApplyDeadzone(moveStick.ReadValue(), deadzone);
            transform.position += new Vector3(input.x, 0f, input.y) * (moveSpeed * Time.deltaTime);
        }
        else if (driveMovement && movementInputSource == MovementInputSource.Stick)
        {
            WarnOnce(ref warnedNoMoveStick, $"No stick control found on {joyCon.displayName}.");
        }
        else if (driveMovement && movementInputSource == MovementInputSource.TiltFromAccelerometer)
        {
            UpdateTiltMovement();
        }
        else if (driveMovement)
        {
            UpdateAccelerometerTranslation();
        }


        if (driveMovement && keepInsideBounds && movementInputSource == MovementInputSource.Stick)
        {
            Vector3 position = transform.position;
            position.x = Mathf.Clamp(position.x, -bounds.x, bounds.x);
            position.z = Mathf.Clamp(position.z, -bounds.y, bounds.y);
            transform.position = position;
        }

        if (driveRotation && rotateWithGyroscope && rotateWithStick)
        {
            WarnOnce(ref warnedNoSecondStick, $"Both rotation modes are enabled on {joyCon.displayName}. Stick rotation will be ignored.");
            return;
        }

        if (driveRotation && rotateWithStick)
        {
            if (turnStick != null)
            {
                Vector2 turn = ApplyDeadzone(turnStick.ReadValue(), deadzone);
                Quaternion stickRotation = Quaternion.Euler(-turn.y * stickTurnSpeed * Time.deltaTime,
                    turn.x * stickTurnSpeed * Time.deltaTime, 0f);
                targetRotation = stickRotation * targetRotation;
                SmoothRotation();
            }
            else
            {
                WarnOnce(ref warnedNoSecondStick, $"No second stick control found on {joyCon.displayName}.");
            }
        }
    }

    private void UpdateStickMovementTarget()
    {
        if (stickMovementTarget == null || moveStick == null)
            return;

        Vector2 input = ApplyDeadzone(moveStick.ReadValue(), deadzone);
        Vector3 position = stickMovementTarget.position;
        position.x += input.x * stickTargetMoveSpeed * Time.deltaTime;
        position.x = Mathf.Clamp(position.x, stickTargetHorizontalBounds.x, stickTargetHorizontalBounds.y);
        stickMovementTarget.position = position;
    }

    private void UpdateGyroscope(bool applyRotation)
    {
        if (gyro == null)
        {
            WarnOnce(ref warnedNoGyro, $"No angularVelocity control was initialized for {joyCon.displayName}.");
            return;
        }

        lastRawGyro = gyro.ReadValue();

        if (autoCalibrateGyroOnConnect && !gyroBiasCalibrated && !calibrationActive && IsImuReady())
            BeginGyroCalibration();

        if (calibrationActive)
        {
            CollectGyroCalibrationSample();
            return;
        }

        Vector3 correctedRate = lastRawGyro - gyroBias;
        if (swapGyroYAxisAndZAxis)
        {
            float y = correctedRate.y;
            correctedRate.y = correctedRate.z;
            correctedRate.z = y;
        }
        if (invertGyroXAxis)
            correctedRate.x = -correctedRate.x;
        if (invertGyroYAxis)
            correctedRate.y = -correctedRate.y;
        if (invertGyroZAxis)
            correctedRate.z = -correctedRate.z;

        float inputBlend = 1f - Mathf.Exp(-gyroInputSmoothing * Time.deltaTime);
        if (!gyroFilterInitialized)
        {
            filteredGyro = correctedRate;
            gyroFilterInitialized = true;
        }
        else
        {
            filteredGyro = Vector3.Lerp(filteredGyro, correctedRate, inputBlend);
        }
        lastCorrectedGyro = ApplyDeadzone(filteredGyro, gyroDeadzone);

        // Fusion uses the raw, bias-corrected gyro (no display axis flips, no smoothing,
        // no deadzone) so cosmetic tweaks to the model rotation can't corrupt the physics.
        UpdateFusedOrientation(lastRawGyro - gyroBias, Time.deltaTime);

        if (!applyRotation)
            return;

        if (useFusedOrientation)
        {
            if (fusionReady)
            {
                targetRotation = orientationStartRotation * MapFusedToModel(fusedOrientation);
                SmoothRotation();
            }
            return;
        }

        if (!rotationModeInitialized || lastRotationMode != gyroRotationMode)
        {
            lastRotationMode = gyroRotationMode;
            rotationModeInitialized = true;
            orientationStartRotation = GetDrivenRotation();
            integratedGyroAngles = Vector3.zero;
            targetRotation = GetDrivenRotation();
            gyroFilterInitialized = false;
        }

        // The package exposes rates in degrees/sec. Map sensor axes to the
        // cylinder's pitch, yaw, and roll axes.
        Vector3 angularStep = new Vector3(-lastCorrectedGyro.y,
            lastCorrectedGyro.x, lastCorrectedGyro.z) * (gyroSensitivity * Time.deltaTime);

        if (gyroRotationMode == GyroRotationMode.FollowOrientation)
        {
            integratedGyroAngles += angularStep;
            targetRotation = orientationStartRotation * Quaternion.Euler(integratedGyroAngles);
        }
        else
        {
            targetRotation = Quaternion.Euler(angularStep) * targetRotation;
        }

        SmoothRotation();
    }

    private void UpdateTiltMovement()
    {
        if (acceleration == null)
        {
            WarnOnce(ref warnedNoMoveStick, $"No accelerometer control was initialized for {joyCon.displayName}.");
            return;
        }

        Vector3 accelerationValue = acceleration.ReadValue();
        if (!IsFinite(accelerationValue) || accelerationValue.sqrMagnitude < 0.1f)
            return; // Wait until the Joy-Con IMU has started reporting data.

        Vector2 currentTilt = GetTiltAngles(accelerationValue);
        if (!IsFinite(currentTilt))
            return;

        if (!tiltReferenceCaptured)
        {
            CaptureTiltReference(currentTilt);
            return;
        }

        float smoothing = IsFinite(tiltPositionSmoothing) ? Mathf.Max(0.1f, tiltPositionSmoothing) : 8f;
        float blend = 1f - Mathf.Exp(-smoothing * Time.deltaTime);
        filteredTilt = Vector2.Lerp(filteredTilt, currentTilt, blend);
        Vector2 tiltDelta = filteredTilt - neutralTilt;
        float range = IsFinite(tiltRangeDegrees) ? Mathf.Max(1f, Mathf.Abs(tiltRangeDegrees)) : 25f;
        float boundX = IsFinite(bounds.x) ? Mathf.Abs(bounds.x) : 4f;
        float boundY = IsFinite(bounds.y) ? Mathf.Abs(bounds.y) : 3f;
        Vector3 targetPosition = tiltOriginPosition + new Vector3(
            Mathf.Clamp(tiltDelta.x / range, -1f, 1f) * boundX,
            0f,
            Mathf.Clamp(tiltDelta.y / range, -1f, 1f) * boundY);

        if (keepInsideBounds)
        {
            targetPosition.x = Mathf.Clamp(targetPosition.x, tiltOriginPosition.x - boundX, tiltOriginPosition.x + boundX);
            targetPosition.z = Mathf.Clamp(targetPosition.z, tiltOriginPosition.z - boundY, tiltOriginPosition.z + boundY);
        }

        if (!IsFinite(targetPosition))
            return;

        if (!IsFinite(transform.position))
            transform.position = tiltOriginPosition;
        transform.position = Vector3.Lerp(transform.position, targetPosition, blend);
    }

    private void UpdateAccelerometerTranslation()
    {
        if (acceleration == null)
        {
            WarnOnce(ref warnedNoMoveStick, $"No accelerometer control was initialized for {joyCon.displayName}.");
            return;
        }

        Vector3 accelerationValue = acceleration.ReadValue();
        if (!IsFinite(accelerationValue) || accelerationValue.sqrMagnitude < 0.1f)
            return;

        if (calibrationActive || !fusionReady)
            return;

        if (!accelerometerPoseReferenceReady)
        {
            translationOriginPosition = IsFinite(transform.position) ? transform.position : Vector3.zero;
            CaptureTranslationLocalOrigin();
            translationVelocity = Vector3.zero;
            stationaryTime = 0f;
            accelerometerPoseReferenceReady = true;
            return;
        }

        float dt = Mathf.Max(0f, Time.deltaTime);
        if (dt <= 0f)
            return;

        // lastLinearAcceleration was computed in UpdateFusedOrientation from the SAME
        // orientation that drives the model, so gravity is removed in the frame the model
        // is actually rotating in. Units: g, positive = along the rest-pose "up".
        float accelerationThreshold = IsFinite(accelerationDeadzone) ? Mathf.Max(0f, accelerationDeadzone) : 0.01f;
        Vector3 movementAcceleration = verticalOnlyMovement
            ? Vector3.up * Vector3.Dot(lastLinearAcceleration, referenceGravityAcceleration.normalized)
            : MapAccelerationToWorldAxes(lastLinearAcceleration);
        // Vertical mode applies its own (motion-aware) deadzone during integration so the
        // braking half of a lift is integrated as faithfully as the accelerating half.
        Vector3 rawMovementAcceleration = movementAcceleration;
        if (!verticalOnlyMovement && movementAcceleration.magnitude < accelerationThreshold)
            movementAcceleration = Vector3.zero;

        // Stationary detection that doesn't depend on the orientation estimate: at rest the
        // accelerometer magnitude equals the rest-pose gravity magnitude, whatever the tilt.
        float gyroThreshold = IsFinite(stationaryGyroThreshold) ? Mathf.Max(0f, stationaryGyroThreshold) : 2f;
        float magnitudeError = Mathf.Abs(accelerationValue.magnitude - referenceGravityAcceleration.magnitude);
        float rawGyroRate = (lastRawGyro - gyroBias).magnitude;
        float stationaryAccel = IsFinite(stationaryAccelThreshold) ? Mathf.Max(0.005f, stationaryAccelThreshold) : 0.03f;
        if (magnitudeError < stationaryAccel && rawGyroRate < gyroThreshold)
        {
            stationaryTime += dt;
            float resetDuration = IsFinite(stationaryResetDuration) ? Mathf.Max(0f, stationaryResetDuration) : 0.05f;
            if (stationaryTime >= resetDuration)
            {
                // Hold the current virtual position once the controller settles.
                // Discarding the residual fused-acceleration signal here prevents
                // gravity-correction noise from pulling the model back afterward.
                movementAcceleration = Vector3.zero;
                rawMovementAcceleration = Vector3.zero;
                translationVelocity = Vector3.zero;
                verticalBrakeHold = false;
                verticalBrakeDirection = 0;
                verticalBrakeHoldTime = 0f;
                verticalBrakeReleaseTime = 0f;
            }
        }
        else
        {
            stationaryTime = 0f;
        }

        float sensitivity = IsFinite(translationSensitivity) ? Mathf.Max(0f, translationSensitivity) : 0.5f;
        float verticalGain = verticalOnlyMovement && IsFinite(verticalMovementGain)
            ? Mathf.Max(0f, verticalMovementGain)
            : 1f;
        float accelerationScale = 9.81f * sensitivity * verticalGain;
        float rawVerticalAccel = 0f;
        if (verticalOnlyMovement)
        {
            // Lifting = an acceleration lobe, stopping = an opposite braking lobe. Integrated
            // symmetrically they cancel and the object stays where you left it. Three things
            // used to break that symmetry:
            //  1) the deadzone clipped the gentle lift but not the sharper stop
            //  2) damping shrank the velocity before the braking lobe arrived
            //  3) stop detection was too strict, so a leftover downward velocity never reset
            rawVerticalAccel = rawMovementAcceleration.y;
            bool moving = Mathf.Abs(translationVelocity.y) > 0.03f;
            float effectiveAccel = (moving || Mathf.Abs(rawVerticalAccel) >= accelerationThreshold)
                ? rawVerticalAccel
                : 0f;
            float dv = effectiveAccel * accelerationScale * dt;

            // When the velocity reaches zero under an opposite acceleration lobe,
            // treat it as braking. Hold the position briefly so noisy samples around
            // zero cannot immediately turn that same stop into motion in reverse.
            if (verticalBrakeHold)
            {
                verticalBrakeHoldTime += dt;
                bool quietLobe = Mathf.Abs(rawVerticalAccel) < accelerationThreshold * 0.25f;
                bool pushedInOriginalDirection = rawVerticalAccel * verticalBrakeDirection > accelerationThreshold;
                if (quietLobe)
                    verticalBrakeReleaseTime += dt;
                else
                    verticalBrakeReleaseTime = 0f;

                if (verticalBrakeReleaseTime >= 0.08f || pushedInOriginalDirection || verticalBrakeHoldTime >= 0.35f)
                {
                    verticalBrakeHold = false;
                    verticalBrakeDirection = 0;
                    verticalBrakeHoldTime = 0f;
                    verticalBrakeReleaseTime = 0f;
                }
                else
                {
                    dv = 0f;
                }
            }

            if (!verticalBrakeHold)
            {
                float velocity = translationVelocity.y;
                bool braking = Mathf.Abs(velocity) > 0.03f && dv * velocity < 0f;
                if (braking && (velocity + dv) * velocity <= 0f)
                {
                    dv = -velocity;
                    verticalBrakeHold = true;
                    verticalBrakeDirection = velocity > 0f ? 1 : -1;
                    verticalBrakeHoldTime = 0f;
                    verticalBrakeReleaseTime = 0f;
                }
            }

            translationVelocity.y += dv;
        }
        else
        {
            translationVelocity += movementAcceleration * (accelerationScale * dt);
        }

        float damping = IsFinite(movementDamping) ? Mathf.Max(0f, movementDamping) : 2f;
        // Don't bleed velocity while the hand is actively accelerating/braking; damping is
        // only for the quiet moments in between.
        if (verticalOnlyMovement && Mathf.Abs(rawVerticalAccel) > accelerationThreshold)
            damping *= 0.2f;
        translationVelocity *= Mathf.Exp(-damping * dt);
        float speedLimit = IsFinite(maxTranslationSpeed) ? Mathf.Max(0.1f, maxTranslationSpeed) : 3f;
        translationVelocity = Vector3.ClampMagnitude(translationVelocity, speedLimit);

        Vector3 currentPosition = IsFinite(transform.position) ? transform.position : translationOriginPosition;
        Vector3 targetPosition = currentPosition + translationVelocity * dt;
        float centerReturn = IsFinite(forceReturnToCenter) ? Mathf.Max(0f, forceReturnToCenter) : 0f;
        if (centerReturn > 0f && stationaryTime >= stationaryResetDuration)
        {
            float returnBlend = 1f - Mathf.Exp(-centerReturn * dt);
            targetPosition = Vector3.Lerp(targetPosition, translationOriginPosition, returnBlend);
        }
        if (keepInsideBounds)
        {
            float boundX = IsFinite(bounds.x) ? Mathf.Abs(bounds.x) : 4f;
            float boundY = IsFinite(bounds.y) ? Mathf.Abs(bounds.y) : 3f;
            float boundVertical = IsFinite(verticalMovementLimit) ? Mathf.Abs(verticalMovementLimit) : 3f;
            float unclampedX = targetPosition.x;
            float unclampedY = targetPosition.y;
            float unclampedZ = targetPosition.z;
            targetPosition.x = Mathf.Clamp(targetPosition.x, translationOriginPosition.x - boundX, translationOriginPosition.x + boundX);
            targetPosition.y = Mathf.Clamp(targetPosition.y, translationOriginPosition.y - boundVertical, translationOriginPosition.y + boundVertical);
            targetPosition.z = Mathf.Clamp(targetPosition.z, translationOriginPosition.z - boundY, translationOriginPosition.z + boundY);
            if (!Mathf.Approximately(unclampedX, targetPosition.x)) translationVelocity.x = 0f;
            if (!Mathf.Approximately(unclampedY, targetPosition.y)) translationVelocity.y = 0f;
            if (!Mathf.Approximately(unclampedZ, targetPosition.z)) translationVelocity.z = 0f;
        }

        if (firstPersonHandMode && transform.parent != null && translationLocalOriginCaptured)
        {
            Vector3 localTarget = transform.parent.InverseTransformPoint(targetPosition);
            float verticalRange = IsFinite(firstPersonVerticalRange)
                ? Mathf.Max(0.05f, firstPersonVerticalRange)
                : 0.3f;
            float minimumY = translationOriginLocalPosition.y - verticalRange;
            float maximumY = translationOriginLocalPosition.y + verticalRange;
            float clampedY = Mathf.Clamp(localTarget.y, minimumY, maximumY);
            if (!Mathf.Approximately(localTarget.y, clampedY))
            {
                localTarget.y = clampedY;
                translationVelocity = Vector3.zero;
                verticalBrakeHold = false;
                verticalBrakeDirection = 0;
                verticalBrakeHoldTime = 0f;
                verticalBrakeReleaseTime = 0f;
                targetPosition = transform.parent.TransformPoint(localTarget);
            }
        }

        if (IsFinite(targetPosition))
            transform.position = targetPosition;
    }

    private void CaptureTranslationLocalOrigin()
    {
        translationLocalOriginCaptured = transform.parent != null;
        if (translationLocalOriginCaptured)
            translationOriginLocalPosition = transform.localPosition;
    }

    /// <summary>
    /// Complementary filter. The gyro is integrated in the sensor's own frame, and gravity
    /// gently corrects pitch/roll, but ONLY while the accelerometer magnitude is close to its
    /// rest value. During an up/down move the magnitude changes, so the correction switches
    /// itself off and hand acceleration is never mistaken for tilt.
    /// </summary>
    private void UpdateFusedOrientation(Vector3 gyroDegPerSec, float dt)
    {
        if (acceleration == null || dt <= 0f)
            return;

        Vector3 accel = acceleration.ReadValue();
        if (!IsFinite(accel) || accel.sqrMagnitude < 0.1f || accel.magnitude > maxPlausibleAccel
            || !IsFinite(gyroDegPerSec) || gyroDegPerSec.magnitude > maxPlausibleGyro)
            return; // corrupt or not-yet-valid IMU sample

        if (!fusionReady)
        {
            if (accel.magnitude < restGravityRange.x || accel.magnitude > restGravityRange.y)
                return; // don't latch a bad sample as the reference gravity
            fusedOrientation = Quaternion.identity;
            referenceGravityAcceleration = accel;
            fusionReady = true;
            return;
        }

        // 1) Integrate the gyro (body-frame rates => post-multiply).
        float angle = gyroDegPerSec.magnitude * dt;
        if (angle > 0.0001f)
        {
            if (flipFusionRotationDirection)
                angle = -angle;
            fusedOrientation = fusedOrientation * Quaternion.AngleAxis(angle, gyroDegPerSec.normalized);
        }

        // 2) Gravity correction, trusted only when |accel| is close to the rest value.
        float error = Mathf.Abs(accel.magnitude - referenceGravityAcceleration.magnitude);
        float trust = Mathf.Clamp01(1f - error / tiltTrustWindow);
        if (trust > 0f && tiltCorrectionRate > 0f)
        {
            Vector3 measuredUp = fusedOrientation * accel;
            Quaternion correction = Quaternion.FromToRotation(measuredUp, referenceGravityAcceleration);
            float blend = 1f - Mathf.Exp(-tiltCorrectionRate * trust * dt);
            fusedOrientation = Quaternion.Slerp(Quaternion.identity, correction, blend) * fusedOrientation;
        }

        fusedOrientation = Quaternion.Normalize(fusedOrientation);

        // Acceleration caused by the hand: rotate into the reference frame, remove gravity.
        lastLinearAcceleration = fusedOrientation * accel - referenceGravityAcceleration;

        if (!IsFinite(lastLinearAcceleration) || !IsFinite(fusedOrientation.w))
        {
            fusedOrientation = Quaternion.identity;
            lastLinearAcceleration = Vector3.zero;
        }
    }

    /// <summary>
    /// Applies the same axis mapping/inversions as the old rate mapping to the quaternion's
    /// vector part, so the model's rotation keeps the axis conventions you already tuned.
    /// </summary>
    private Quaternion MapFusedToModel(Quaternion q)
    {
        Vector3 v = new Vector3(q.x, q.y, q.z);
        if (swapGyroYAxisAndZAxis)
        {
            float t = v.y;
            v.y = v.z;
            v.z = t;
        }
        if (invertGyroXAxis) v.x = -v.x;
        if (invertGyroYAxis) v.y = -v.y;
        if (invertGyroZAxis) v.z = -v.z;
        v = new Vector3(-v.y, v.x, v.z);
        return new Quaternion(v.x, v.y, v.z, q.w);
    }

    private Vector3 MapAccelerationToWorldAxes(Vector3 value)
    {
        switch (verticalMovementAxis)
        {
            case AccelerationAxis.X:
                return new Vector3(value.y, value.x, value.z);
            case AccelerationAxis.Z:
                return new Vector3(value.x, value.z, value.y);
            default:
                return value;
        }
    }

    private static Vector2 GetTiltAngles(Vector3 gravity)
    {
        float xTilt = Mathf.Atan2(gravity.x, Mathf.Sqrt(gravity.y * gravity.y + gravity.z * gravity.z)) * Mathf.Rad2Deg;
        float yTilt = Mathf.Atan2(gravity.z, Mathf.Sqrt(gravity.x * gravity.x + gravity.y * gravity.y)) * Mathf.Rad2Deg;
        return new Vector2(xTilt, yTilt);
    }

    private static bool IsFinite(float value)
    {
        return !float.IsNaN(value) && !float.IsInfinity(value);
    }

    private static bool IsFinite(Vector2 value)
    {
        return IsFinite(value.x) && IsFinite(value.y);
    }

    private static bool IsFinite(Vector3 value)
    {
        return IsFinite(value.x) && IsFinite(value.y) && IsFinite(value.z);
    }

    [ContextMenu("Recenter tilt to current Joy-Con pose")]
    private void RecenterTiltToCurrentPose()
    {
        if (acceleration == null)
        {
            Debug.LogWarning("Wait until the Joy-Con IMU is reporting data before recentering tilt.", this);
            return;
        }

        Vector3 accelerationValue = acceleration.ReadValue();
        if (!IsFinite(accelerationValue) || accelerationValue.sqrMagnitude < 0.1f)
        {
            Debug.LogWarning("Wait until the Joy-Con IMU is reporting finite data before recentering tilt.", this);
            return;
        }

        CaptureTiltReference(GetTiltAngles(accelerationValue));
    }

    [ContextMenu("Recenter accelerometer translation (hold Joy-Con still)")]
    private void RecenterAccelerometerTranslation()
    {
        if (acceleration == null)
        {
            Debug.LogWarning("Connect the selected Joy-Con before recentering accelerometer translation.", this);
            return;
        }

        Vector3 accelerationValue = acceleration.ReadValue();
        if (!IsFinite(accelerationValue) || accelerationValue.sqrMagnitude < 0.1f)
        {
            Debug.LogWarning("Wait until the Joy-Con IMU is reporting data before recentering accelerometer translation.", this);
            return;
        }

        fusedOrientation = Quaternion.identity;
        referenceGravityAcceleration = accelerationValue;
        fusionReady = true;
        translationOriginPosition = IsFinite(transform.position) ? transform.position : Vector3.zero;
        CaptureTranslationLocalOrigin();
        translationVelocity = Vector3.zero;
        stationaryTime = 0f;
        accelerometerPoseReferenceReady = true;
        Debug.Log("Accelerometer translation recentered. Hold the Joy-Con still briefly.", this);
    }

    private void CaptureTiltReference(Vector2 tilt)
    {
        if (!IsFinite(tilt))
            return;

        neutralTilt = tilt;
        filteredTilt = tilt;
        tiltOriginPosition = IsFinite(transform.position) ? transform.position : Vector3.zero;
        tiltReferenceCaptured = true;
        Debug.Log("Tilt movement recentered to the Joy-Con's current pose.", this);
    }

    /// <summary>
    /// Tilts a lever like a real joystick shaft: it leans toward the direction the stick is
    /// pushed, is limited by a circular gate, and springs back (with a little rebound) on release.
    /// </summary>
    private void UpdateJoystickVisual()
    {
        if (joystickVisual == null)
            return;

        if (!joystickBaseCaptured)
        {
            joystickBaseLocalRotation = joystickVisual.localRotation;
            joystickBaseCaptured = true;
        }

        Vector2Control stick = joystickSource == JoystickSource.MoveStick ? moveStick : turnStick;
        Vector2 target = Vector2.zero;
        if (stick != null)
        {
            Vector2 raw = stick.ReadValue();
            if (IsFinite(raw))
                target = ApplyDeadzone(raw, deadzone);
        }
        if (joystickInvertX) target.x = -target.x;
        if (joystickInvertY) target.y = -target.y;

        float stiffness = Mathf.Max(1f, joystickStiffness);
        float damping = 2f * Mathf.Clamp(joystickDampingRatio, 0.05f, 2f) * Mathf.Sqrt(stiffness);
        float frameTime = Mathf.Min(Time.deltaTime, 0.05f);
        int steps = Mathf.Max(1, Mathf.CeilToInt(frameTime / 0.004f));
        float h = frameTime / steps;

        for (int i = 0; i < steps; i++)
        {
            Vector2 accel = stiffness * (target - joystickTilt) - damping * joystickTiltVelocity;
            joystickTiltVelocity += accel * h;
            joystickTilt += joystickTiltVelocity * h;

            // Circular gate: the shaft can't lean past the housing, and loses outward speed there.
            if (joystickTilt.magnitude > 1f)
            {
                joystickTilt = joystickTilt.normalized;
                float outward = Vector2.Dot(joystickTiltVelocity, joystickTilt);
                if (outward > 0f)
                    joystickTiltVelocity -= outward * joystickTilt;
            }
        }

        float horizontalAngle = joystickTilt.x * joystickMaxTiltDegrees;
        float verticalAngle = joystickTilt.y * joystickMaxTiltDegrees;
        // Horizontal stick travel rotates around local Y; vertical travel still
        // tilts the shaft around local X.
        Quaternion horizontalTurn = Quaternion.AngleAxis(horizontalAngle, Vector3.up);
        Quaternion verticalTilt = Quaternion.AngleAxis(verticalAngle, Vector3.right);
        Quaternion tilt = horizontalTurn * verticalTilt;

        joystickVisual.localRotation = joystickBaseLocalRotation * tilt;
    }

    private void ProcessJoyConButtons()
    {
        ProcessButton(dpadUpControl, dpadUp, ref dpadUpTracker, "D-pad Up");
        ProcessButton(dpadDownControl, dpadDown, ref dpadDownTracker, "D-pad Down");
        ProcessButton(dpadLeftControl, dpadLeft, ref dpadLeftTracker, "D-pad Left");
        ProcessButton(dpadRightControl, dpadRight, ref dpadRightTracker, "D-pad Right");
        ProcessButton(minusButtonControl, minusButton, ref minusButtonTracker, "Minus");
        ProcessButton(plusButtonControl, plusButton, ref plusButtonTracker, "Plus");
    }

    private void ProcessButton(ButtonControl control, TapHoldEvents events,
        ref ButtonPressTracker tracker, string buttonName)
    {
        if (control == null || events == null)
            return;

        if (control.wasPressedThisFrame || (control.isPressed && !tracker.IsDown))
        {
            tracker.IsDown = true;
            tracker.HoldInvoked = false;
            tracker.PressedAt = Time.unscaledTime;
        }

        if (tracker.IsDown && control.isPressed && !tracker.HoldInvoked
            && Time.unscaledTime - tracker.PressedAt >= buttonHoldDuration)
        {
            tracker.HoldInvoked = true;
            events.OnHold?.Invoke();
            Debug.Log($"{joyCon.displayName}: {buttonName} Hold", this);
        }

        if (control.wasReleasedThisFrame || (!control.isPressed && tracker.IsDown))
        {
            if (!tracker.HoldInvoked)
            {
                events.OnTap?.Invoke();
                Debug.Log($"{joyCon.displayName}: {buttonName} Tap", this);
            }

            events.OnRelease?.Invoke();

            tracker.IsDown = false;
            tracker.HoldInvoked = false;
            tracker.PressedAt = 0f;
        }
    }

    private void ResetButtonTrackers()
    {
        dpadUpTracker = default;
        dpadDownTracker = default;
        dpadLeftTracker = default;
        dpadRightTracker = default;
        minusButtonTracker = default;
        plusButtonTracker = default;
    }

    private void SmoothRotation()
    {
        float blend = 1f - Mathf.Exp(-rotationSmoothing * Time.deltaTime);
        SetDrivenRotation(Quaternion.Slerp(GetDrivenRotation(), targetRotation, blend));
    }

    private Quaternion GetDrivenRotation()
    {
        return firstPersonHandMode && transform.parent != null
            ? transform.localRotation
            : transform.rotation;
    }

    private void SetDrivenRotation(Quaternion rotation)
    {
        if (firstPersonHandMode && transform.parent != null)
            transform.localRotation = rotation;
        else
            transform.rotation = rotation;
    }

    private bool IsImuReady()
    {
        // The package's acceleration control is near zero until IMU reports
        // start arriving; at rest it should include gravity (about 1 g).
        return acceleration != null && acceleration.ReadValue().sqrMagnitude > 0.1f;
    }

    private void BeginGyroCalibration()
    {
        gyroBias = Vector3.zero;
        filteredGyro = Vector3.zero;
        gyroFilterInitialized = false;
        rotationModeInitialized = false;
        calibrationSum = Vector3.zero;
        calibrationAccelSum = Vector3.zero;
        fusionReady = false;
        calibrationQuietTime = 0f;
        calibrationSampleCount = 0;
        calibrationActive = true;
        gyroBiasCalibrated = false;
        sensorToReferenceRotation = Quaternion.identity;
        accelerometerPoseReferenceReady = false;
        translationVelocity = Vector3.zero;
        stationaryTime = 0f;
        Debug.Log("Gyro drift calibration started. Hold the selected Joy-Con still.", this);
    }

    private void CollectGyroCalibrationSample()
    {
        if (!IsImuReady())
            return;

        Vector3 restAccel = acceleration.ReadValue();
        bool badSample = !IsFinite(restAccel) || !IsFinite(lastRawGyro)
            || restAccel.magnitude < restGravityRange.x || restAccel.magnitude > restGravityRange.y;

        if (badSample || lastRawGyro.magnitude > calibrationMotionThreshold)
        {
            // Require one continuous quiet interval so deliberate movement
            // cannot be mistaken for stationary sensor bias.
            calibrationSum = Vector3.zero;
            calibrationAccelSum = Vector3.zero;
            calibrationQuietTime = 0f;
            calibrationSampleCount = 0;
            return;
        }

        calibrationSum += lastRawGyro;
        calibrationAccelSum += acceleration.ReadValue();
        calibrationSampleCount++;
        calibrationQuietTime += Time.unscaledDeltaTime;

        if (calibrationQuietTime < calibrationDuration || calibrationSampleCount == 0)
            return;

        gyroBias = calibrationSum / calibrationSampleCount;
        gyroBiasCalibrated = true;
        // Averaged rest-pose gravity vector = the reference "up" for the fused orientation.
        referenceGravityAcceleration = calibrationAccelSum / calibrationSampleCount;
        fusedOrientation = Quaternion.identity;
        fusionReady = true;
        calibrationActive = false;
        integratedGyroAngles = Vector3.zero;
        orientationStartRotation = GetDrivenRotation();
        targetRotation = GetDrivenRotation();
        rotationModeInitialized = true;
        lastRotationMode = gyroRotationMode;
        sensorToReferenceRotation = Quaternion.identity;
        accelerometerPoseReferenceReady = false;
        translationVelocity = Vector3.zero;
        stationaryTime = 0f;
        Debug.Log($"Gyro drift calibration complete. Bias: {gyroBias:F3} deg/s from {calibrationSampleCount} samples.", this);
    }

    [ContextMenu("Recalibrate gyro bias (hold Joy-Con still)")]
    private void RecalibrateGyroBias()
    {
        if (gyro == null)
        {
            Debug.LogWarning("Connect the selected Joy-Con before recalibrating gyro bias.", this);
            return;
        }

        BeginGyroCalibration();
    }

    private void RefreshDevices()
    {
        joyCon = null;
        moveStick = null;
        turnStick = null;
        gyro = null;
        acceleration = null;
        packageOrientation = null;
        tiltReferenceCaptured = false;
        accelerometerPoseReferenceReady = false;
        sensorToReferenceRotation = Quaternion.identity;
        translationVelocity = Vector3.zero;
        stationaryTime = 0f;
        calibrationActive = false;
        gyroBiasCalibrated = false;
        fusionReady = false;

        foreach (InputDevice device in InputSystem.devices)
        {
            if (isLeftJoyCon && device is SwitchJoyConLHID leftJoyCon)
            {
                joyCon = leftJoyCon;
                moveStick = joyCon.leftStick;
                turnStick = joyCon.rightStick;
                BindImuControls();
                break;
            }

            if (!isLeftJoyCon && device is SwitchJoyConRHID rightJoyCon)
            {
                joyCon = rightJoyCon;
                moveStick = joyCon.rightStick;
                turnStick = joyCon.leftStick;
                BindImuControls();
                break;
            }
        }

        if (joyCon == null)
            WarnOnce(ref warnedNoGyro, "No SwitchControllerInput Joy-Con layout detected. Check that the package resolved and reconnect the controllers.");
    }

    private void BindImuControls()
    {
        gyro = joyCon.angularVelocity;
        acceleration = joyCon.acceleration;
        packageOrientation = joyCon.orientation;
        if (joyCon is SwitchJoyConRHID)
        {
            // The right Joy-Con has face buttons instead of a physical D-pad.
            // Map them by their positions so the same directional UnityEvents work.
            dpadUpControl = joyCon.buttonNorth;     // X
            dpadRightControl = joyCon.buttonEast;   // A
            dpadDownControl = joyCon.buttonSouth;   // B
            dpadLeftControl = joyCon.buttonWest;    // Y
        }
        else
        {
            dpadUpControl = joyCon.dpad.up;
            dpadDownControl = joyCon.dpad.down;
            dpadLeftControl = joyCon.dpad.left;
            dpadRightControl = joyCon.dpad.right;
        }
        minusButtonControl = joyCon.select;
        plusButtonControl = joyCon.start;
        ResetButtonTrackers();
        warnedNoGyro = false;
        warnedNoMoveStick = false;
        gyroBias = Vector3.zero;
        if (!autoCalibrateGyroOnConnect)
            gyroBiasCalibrated = true;

        Debug.Log($"Using {joyCon.displayName}; waiting for IMU data to calibrate gyro bias.", this);
    }

    private static Vector2 ApplyDeadzone(Vector2 value, float threshold)
    {
        return value.magnitude < threshold ? Vector2.zero : Vector2.ClampMagnitude(value, 1f);
    }

    private static Vector3 ApplyDeadzone(Vector3 value, float threshold)
    {
        return value.magnitude < threshold ? Vector3.zero : value;
    }

    private void WarnOnce(ref bool warned, string message)
    {
        if (warned)
            return;
        Debug.LogWarning(message, this);
        warned = true;
    }

    private void OnGUI()
    {
        if (!showGyroReadout)
            return;

        string calibrationStatus = calibrationActive
            ? $"Calibrating: keep still ({Mathf.Min(calibrationQuietTime, calibrationDuration):0.0}/{calibrationDuration:0.0}s)"
            : gyroBiasCalibrated ? $"Bias: {gyroBias:F2} deg/s" : "Waiting for IMU data";
        string status = joyCon == null
            ? "SwitchControllerInput: waiting for Joy-Con layout"
            : $"{joyCon.displayName} | {gyroRotationMode}\n{calibrationStatus}\nRaw gyro: {lastRawGyro:F2}   Corrected: {lastCorrectedGyro:F2}\nPackage orientation: {(packageOrientation != null ? packageOrientation.ReadValue().ToString("F1") : "unavailable")}\nLinear accel (g, gravity removed): {lastLinearAcceleration:F2}\nRaw accel: {(acceleration != null ? acceleration.ReadValue().ToString("F3") : "n/a")}   Ref gravity: {referenceGravityAcceleration:F3}";

        GUI.Box(new Rect(12f, 12f, 500f, 140f), GUIContent.none);
        GUI.Label(new Rect(22f, 20f, 480f, 128f), status);
    }
}
