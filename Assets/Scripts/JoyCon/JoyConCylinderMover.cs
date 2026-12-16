using UnityEngine;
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
        AccelerometerTranslation,
        /// <summary>Position from rotation around a virtual elbow, plus short, self-returning motion bursts.</summary>
        ArmModel
    }

    [System.Serializable]
    public sealed class MotionGestureEvents
    {
        public UnityEvent OnLift = new UnityEvent();
        public UnityEvent OnDrop = new UnityEvent();
        public UnityEvent OnSwipeLeft = new UnityEvent();
        public UnityEvent OnSwipeRight = new UnityEvent();
        public UnityEvent OnPush = new UnityEvent();
        public UnityEvent OnPull = new UnityEvent();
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
    [Tooltip("Which player holds this controller (0 = player 1). Set by PlayerRig in multiplayer games.")]
    [SerializeField, Min(0)] private int playerIndex;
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

    [Header("Arm model (Movement Input Source = Arm Model)")]
    [Tooltip("Virtual elbow position, relative to the hand's rest position, in the parent's local space (meters). The hand orbits this point as the Joy-Con rotates.")]
    [SerializeField] private Vector3 armPivotOffset = new Vector3(0f, -0.15f, -0.3f);
    [Tooltip("How much of the Joy-Con's rotation swings the arm. 1 = the whole forearm rotates with the controller, lower values leave part of it to the wrist.")]
    [SerializeField, Range(0f, 1f)] private float armRotationInfluence = 0.7f;

    [Header("Arm model motion bursts")]
    [Tooltip("Scale of the hand-acceleration offset per parent axis: X = sideways, Y = up/down, Z = forward/back. 0 disables an axis.")]
    [SerializeField] private Vector3 motionGain = new Vector3(1f, 1f, 1f);
    [Tooltip("Hand acceleration below this (g) is ignored.")]
    [SerializeField, Min(0f)] private float motionDeadzone = 0.06f;
    [Tooltip("Rotation rate (deg/s) where motion bursts start fading out, because turning the Joy-Con also produces acceleration.")]
    [SerializeField, Min(0f)] private float motionRotationGateStart = 60f;
    [Tooltip("Rotation rate (deg/s) where motion bursts are fully ignored. Fast swings are carried by the arm model instead.")]
    [SerializeField, Min(1f)] private float motionRotationGateEnd = 240f;
    [Tooltip("How quickly the burst velocity fades (1/s). Higher = shorter, snappier bursts.")]
    [SerializeField, Min(0f)] private float motionVelocityDecay = 4f;
    [Tooltip("How quickly the hand springs back to the arm-model pose (1/s). This is what keeps drift from building up.")]
    [SerializeField, Min(0f)] private float motionReturnRate = 3f;
    [Tooltip("Maximum burst offset from the arm-model pose per parent axis (meters).")]
    [SerializeField] private Vector3 motionRange = new Vector3(0.2f, 0.25f, 0.2f);

    [Header("Motion gestures")]
    [Tooltip("Burst speed (m/s) along one axis that fires a gesture event.")]
    [SerializeField, Min(0.05f)] private float gestureSpeedThreshold = 0.5f;
    [Tooltip("Minimum time between two gestures from this Joy-Con (s).")]
    [SerializeField, Min(0f)] private float gestureCooldown = 0.4f;
    [SerializeField] private MotionGestureEvents motionGestures = new MotionGestureEvents();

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
    [Tooltip("Follow speed used during fast turns (1/s). Higher than Rotation Smoothing = less lag on swings while slow, " +
             "precise moves stay smooth. Set it equal to Rotation Smoothing to turn this off.")]
    [SerializeField, Min(0.1f)] private float fastRotationSmoothing = 60f;
    [Tooltip("Turn speed (deg/s) at which Fast Rotation Smoothing fully applies; slower turns blend between the two.")]
    [SerializeField, Min(1f)] private float fastRotationSpeed = 400f;

    [Header("Automatic gyro drift calibration")]
    [SerializeField] private bool autoCalibrateGyroOnConnect = true;
    [Tooltip("Keep the Joy-Con still for this long while it measures gyro bias.")]
    [SerializeField] private float calibrationDuration = 2f;
    [Tooltip("If gyro motion exceeds this rate while calibrating, the quiet interval restarts.")]
    [SerializeField] private float calibrationMotionThreshold = 8f;
    [Tooltip("Accelerometer direction (sensor axes) of gravity in the neutral playing pose: tip pointing forward, " +
             "buttons up (as it lies face up on a table). Zero = automatic: +Z on a left Joy-Con, -Z on a right one " +
             "(ZapBoxes are mapped to the same axes). Read it from the debug readout (Raw accel) if a controller differs.")]
    [SerializeField] private Vector3 heldGravityAxis = Vector3.zero;

    private Vector3 HeldGravity => heldGravityAxis.sqrMagnitude > 0.01f
        ? heldGravityAxis.normalized
        : isLeftJoyCon ? Vector3.forward : Vector3.back;
    [Tooltip("If calibration ends this many degrees away from the held pose (e.g. lying on a table), the virtual " +
             "controller starts from the real tilt instead of treating that pose as neutral, so the axes stay right " +
             "once it is picked up. 180 = always treat the calibration pose as neutral (old behavior).")]
    [SerializeField, Range(10f, 180f)] private float absoluteTiltAbove = 45f;

    [Header("Drift compensation")]
    [Tooltip("Scale applied to the gyro before sensor fusion, for Joy-Cons with no value saved in ControllerTuning (other controllers use 1 until tuned). " +
             "Every physical controller differs a little: in Play mode, use the component menu (⋮) 'Gyro scale: reset 360° test', " +
             "turn the controller exactly one full turn flat on a table, then 'Gyro scale: save from 360° test'. " +
             "That value is stored for that controller (by serial) and wins over this one.")]
    [SerializeField, Range(0.5f, 1.5f)] private float gyroScale = 1f;
    [Tooltip("The gyro has a top speed (about 2000 deg/s). A faster swing loses part of the turn, which would stay as an offset. " +
             "After that happens, gravity correction runs this many times faster until the controller settles.")]
    [SerializeField, Min(1f)] private float clipTiltCorrectionBoost = 5f;
    [Tooltip("After the gyro hit its top speed, while the controller is held still the turn around gravity is pulled back to the " +
             "calibrated forward pose at this rate (1/s) until it is back in line. 0 = off.")]
    [SerializeField, Min(0f)] private float clipYawRecoveryRate = 2f;
    [Tooltip("Seconds of stillness after which the clip recovery above ends.")]
    [SerializeField, Min(0.1f)] private float clipRecoveryStillSeconds = 1.5f;
    [Tooltip("How quickly the gyro bias keeps tracking the sensor while the Joy-Con is held still (1/s). Compensates warm-up drift. 0 = only the initial calibration.")]
    [SerializeField, Min(0f)] private float biasAdaptRate = 0.3f;
    [Tooltip("Bias adaptation may move at most this far (deg/s) from the value measured at calibration, so a very slow deliberate turn can never be absorbed as bias.")]
    [SerializeField, Min(0f)] private float maxBiasAdaptation = 2f;
    [Tooltip("The Joy-Con must stay still this long before bias adaptation and yaw recentering kick in.")]
    [SerializeField, Min(0f)] private float stillnessDelay = 0.5f;
    [Tooltip("While held still, slowly pulls the yaw (turn around gravity) back to the calibrated forward pose (1/s). Joy-Cons have no compass, so this is the only yaw correction. 0 = off.")]
    [SerializeField, Min(0f)] private float yawRecenterRate = 0f;
    [Tooltip("Yaw recentering (and the clip recovery above) only pulls back turns smaller than this many degrees: small " +
             "drift. A bigger turn is a player holding the racket that way on purpose (e.g. standing sideways, tennis-style) " +
             "and is left alone. 180 = always pull back.")]
    [SerializeField, Range(5f, 180f)] private float yawRecenterMaxAngle = 180f;
    [Tooltip("Upper limit for one frame's sensor time step, so a frame hitch can't integrate a stale gyro sample for too long.")]
    [SerializeField, Min(0.005f)] private float maxSensorDeltaTime = 0.1f;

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

    /// <summary>The controller for this hand, from <see cref="ControllerHub"/> (Joy-Con, ZapBox, ...).</summary>
    private MotionDevice device;
    private Vector2 neutralTilt;
    private Vector2 filteredTilt;
    private Vector3 tiltOriginPosition;
    private bool tiltReferenceCaptured;
    private Vector3 referenceGravityAcceleration;
    private Vector3 translationVelocity;
    private Vector3 translationOriginPosition;
    private Vector3 translationOriginLocalPosition;
    private Vector3 initialLocalPosition;
    private Quaternion initialLocalRotation;
    private bool translationLocalOriginCaptured;
    private bool initialPoseCaptured;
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

    private Vector3 gyroBias;
    private bool armReferenceReady;
    private Vector3 armOriginLocalPosition;
    private Quaternion armStartLocalRotation = Quaternion.identity;
    private Vector3 armPosition;
    private Vector3 motionOffset;
    private Vector3 motionVelocity;
    private Vector3 lastMotionAcceleration;
    private float lastGestureTime = float.NegativeInfinity;
    private bool gestureArmed = true;
    private Vector3 calibratedGyroBias;
    private Vector3 stillAccelReference;
    private float imuStillTime;
    private float measuredYawDegrees;
    private bool clipRecoveryActive;
    private int gyroClipCount;
    private string tunedControllerId;
    private float tunedGyroScale = -1f;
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

    public bool IsConnected => device != null && device.IsConnected;
    /// <summary>Which kind of controller drives this hand.</summary>
    public ControllerFamily? DeviceFamily => device?.Family;
    public bool IsLeftController => isLeftJoyCon;
    /// <summary>Which player holds this controller (0 = player 1). Changing it rebinds the controller.</summary>
    public int PlayerIndex
    {
        get => playerIndex;
        set => playerIndex = Mathf.Max(0, value);
    }
    /// <summary>This player holds a controller in this hand (false for the free hand of a single-controller player).</summary>
    public bool HasAssignedController => PlayerRoster.GetDevice(playerIndex, isLeftJoyCon) != null;
    public bool IsGyroCalibrated => gyroBiasCalibrated;
    public bool IsGyroCalibrationActive => calibrationActive;
    /// <summary>The controller moved during calibration a moment ago (which restarts it): "hold it still".</summary>
    public bool IsCalibrationShaken => calibrationActive && Time.unscaledTime - lastCalibrationShake < 0.25f;
    /// <summary>The controller is being turned right now (e.g. shaken to find it in the lobby).</summary>
    public bool IsBeingMoved => IsConnected && Time.unscaledTime - lastMotionTime < 0.2f;
    private float lastMotionTime = -10f;
    [Tooltip("Turn speed (degrees per second) that counts as moving the controller on purpose, e.g. to see which " +
             "picture shakes in the lobby.")]
    [SerializeField, Min(1f)] private float identifyMotionThreshold = 90f;
    private float lastCalibrationShake = -10f;
    public float GyroCalibrationProgress => IsGyroCalibrated
        ? 1f
        : calibrationActive
            ? Mathf.Clamp01(calibrationQuietTime / Mathf.Max(0.01f, calibrationDuration))
            : 0f;
    public float GyroCalibrationSecondsRemaining => calibrationActive
        ? Mathf.Max(0f, calibrationDuration - calibrationQuietTime)
        : Mathf.Max(0f, calibrationDuration);
    public string ConnectedDeviceName => IsConnected ? device.DisplayName : "disconnected";

    /// <summary>True while the sensor fusion is tracking (connected, calibrated, not calibrating).</summary>
    public bool IsTrackingPose => IsConnected && fusionReady && gyroBiasCalibrated && !calibrationActive;
    /// <summary>
    /// How far (degrees, 0-180) the virtual controller is turned around gravity from the calibrated
    /// forward pose. The gyro alone tracks this turn, so a large value held for a while usually means
    /// the virtual controller drifted out of sync with the real one.
    /// </summary>
    public float YawOffsetDegrees
    {
        get
        {
            if (!fusionReady || referenceGravityAcceleration.sqrMagnitude < 0.1f) return 0f;
            Vector3 up = referenceGravityAcceleration.normalized;
            float twist = Vector3.Dot(new Vector3(fusedOrientation.x, fusedOrientation.y, fusedOrientation.z), up);
            return 2f * Mathf.Atan2(Mathf.Abs(twist), Mathf.Abs(fusedOrientation.w)) * Mathf.Rad2Deg;
        }
    }
    /// <summary>Seconds the controller has been held still (0 while moving).</summary>
    public float StillSeconds => imuStillTime;
    /// <summary>True while a soft realign (after a clipped swing or <see cref="RequestRealign"/>) is pending.</summary>
    public bool IsRealigning => clipRecoveryActive;

    /// <summary>
    /// Soft resync: the next time the controller is held still, its turn is pulled back to the forward
    /// pose quickly and its tilt re-matched to gravity. No calibration pause, no button needed.
    /// </summary>
    public void RequestRealign()
    {
        if (IsTrackingPose) clipRecoveryActive = true;
    }
    /// <summary>Arm Model mode: the hand position from rotation alone, in the parent's local space.</summary>
    public Vector3 ArmModelLocalPosition => armPosition;
    /// <summary>Arm Model mode: the current motion-burst offset on top of the arm pose (X side, Y up, Z forward, meters).</summary>
    public Vector3 MotionOffset => motionOffset;
    /// <summary>Arm Model mode: the current motion-burst velocity (X side, Y up, Z forward, m/s).</summary>
    public Vector3 MotionVelocity => motionVelocity;
    /// <summary>Arm Model mode: lift / drop / swipe / push / pull events, for listeners added from code.</summary>
    public MotionGestureEvents MotionGestures => motionGestures;
    public bool PlusButtonPressedThisFrame => IsConnected && device.WasPressedThisFrame(MotionButton.Plus);
    public bool MinusButtonPressedThisFrame => IsConnected && device.WasPressedThisFrame(MotionButton.Minus);

    private void Start()
    {
        CaptureInitialPose();
    }

    private void CaptureInitialPose()
    {
        initialLocalPosition = transform.localPosition;
        initialLocalRotation = transform.localRotation;
        initialPoseCaptured = true;
    }

    /// <summary>Reads gravity-based tilt angles for other movement components without taking ownership of this controller's transform.</summary>
    public bool TryReadAccelerometerTiltAngles(out Vector2 tiltAngles)
    {
        tiltAngles = Vector2.zero;
        if (!IsConnected || device == null)
            return false;

        Vector3 sample = device.Acceleration;
        if (!IsFinite(sample) || sample.sqrMagnitude < 0.1f)
            return false;

        tiltAngles = GetTiltAngles(sample);
        return IsFinite(tiltAngles);
    }

    /// <summary>The right controller's confirm button (A on the right Joy-Con, the Right position).</summary>
    public bool AButtonPressedThisFrame => !isLeftJoyCon && IsConnected && device.WasPressedThisFrame(MotionButton.Right);

    /// <summary>The right controller's back button (X on the right Joy-Con, the Up position).</summary>
    public bool XButtonPressedThisFrame => !isLeftJoyCon && IsConnected && device.WasPressedThisFrame(MotionButton.Up);

    /// <summary>The four face buttons by position. Right Joy-Con: Up = X, Down = B, Left = Y, Right = A. Left Joy-Con: the arrows.</summary>
    public enum FaceButton { Up, Down, Left, Right }

    /// <summary>True on the frame a face button goes down, whatever the script order.</summary>
    public bool WasFaceButtonPressedThisFrame(FaceButton button)
    {
        if (!IsConnected)
            return false;
        MotionButton motionButton = button switch
        {
            FaceButton.Up => MotionButton.Up,
            FaceButton.Down => MotionButton.Down,
            FaceButton.Left => MotionButton.Left,
            _ => MotionButton.Right,
        };
        return device.WasPressedThisFrame(motionButton);
    }

    /// <summary>Returns a read-only snapshot for gameplay systems, without exposing Input System controls.</summary>
    public VirtualControllerState ReadControllerState()
    {
        bool connected = IsConnected;
        Vector2 move = connected && (device != null && device.HasPrimaryStick) ? ApplyDeadzone(device.PrimaryStick, deadzone) : Vector2.zero;
        Vector2 turn = connected && (device != null && device.HasSecondaryStick) ? ApplyDeadzone(device.SecondaryStick, deadzone) : Vector2.zero;
        Vector3 angularVelocity = connected && device != null
            ? (gyroBiasCalibrated ? lastCorrectedGyro : device.AngularVelocity)
            : Vector3.zero;
        Vector3 accel = connected && device != null ? device.Acceleration : Vector3.zero;
        return new VirtualControllerState(move, turn, angularVelocity, accel, connected);
    }

    private bool rumbleActive;
    private float rumbleStopTime;

    /// <summary>Whether a <see cref="Rumble"/> pulse is still playing on this controller.</summary>
    public bool IsRumbling => rumbleActive;

    /// <summary>
    /// Plays an HD rumble pulse on this Joy-Con. Amplitudes are 0-1 (kept at 0.8 or below for the
    /// motor's sake); low band ≈ thump, high band ≈ buzz. Runs on unscaled time.
    /// </summary>
    public void Rumble(float lowBandAmplitude, float highBandAmplitude, float duration,
        float lowBandFrequency = 160f, float highBandFrequency = 320f)
    {
        if (!IsConnected || duration <= 0f)
            return;

        if (!device.SupportsRumble)
            return;

        float low = Mathf.Clamp(lowBandAmplitude, 0f, 0.8f);
        float high = Mathf.Clamp(highBandAmplitude, 0f, 0.8f);
        device.Rumble(low, high, lowBandFrequency, highBandFrequency);
        rumbleActive = true;
        rumbleStopTime = Mathf.Max(rumbleStopTime, Time.unscaledTime + duration);
    }

    private void UpdateRumble()
    {
        if (!rumbleActive || Time.unscaledTime < rumbleStopTime)
            return;
        StopRumble();
    }

    private void StopRumble()
    {
        rumbleActive = false;
        rumbleStopTime = 0f;
        if (IsConnected)
            device.StopRumble();
    }

    private void OnDisable()
    {
        if (rumbleActive)
            StopRumble();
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

    /// <summary>
    /// Off: the stick no longer moves the <see cref="ConfigureStickMovementTarget">stick target</see>
    /// (e.g. when a minigame moves the player itself from whichever controller they hold).
    /// </summary>
    public bool StickMovesTarget { get; set; } = true;

    /// <summary>Routes this Joy-Con's stick X axis to another transform while this object keeps using IMU movement/rotation.</summary>
    public void ConfigureStickMovementTarget(Transform target, float speed, float minX, float maxX)
    {
        stickMovementTarget = target;
        stickTargetMoveSpeed = Mathf.Max(0f, speed);
        stickTargetHorizontalBounds = new Vector2(Mathf.Min(minX, maxX), Mathf.Max(minX, maxX));
    }

    /// <summary>Restores the authored local pose, then calibrates gyro and movement references from the current physical pose.</summary>
    public bool RecalibrateControlPose()
    {
        if (!IsConnected || device == null || device == null)
            return false;

        if (!initialPoseCaptured)
            CaptureInitialPose();

        transform.localPosition = initialLocalPosition;
        transform.localRotation = initialLocalRotation;
        targetRotation = GetDrivenRotation();
        orientationStartRotation = GetDrivenRotation();
        integratedGyroAngles = Vector3.zero;
        translationVelocity = Vector3.zero;
        stationaryTime = 0f;
        verticalBrakeHold = false;
        verticalBrakeDirection = 0;
        verticalBrakeHoldTime = 0f;
        verticalBrakeReleaseTime = 0f;
        tiltReferenceCaptured = false;
        accelerometerPoseReferenceReady = false;
        BeginGyroCalibration();
        return true;
    }

    private void Update()
    {
        // Rebind when the controller drops out or the player switches controller family.
        MotionDevice current = PlayerRoster.GetDevice(playerIndex, isLeftJoyCon);
        if (device == null || !device.IsConnected || current != device)
        {
            RefreshDevices(current);
            if (device == null)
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
        UpdateRumble();
        if (driveJoystickVisual)
            UpdateJoystickVisual();
        UpdateStickMovementTarget();

        bool applyGyroRotation = driveRotation && rotateWithGyroscope && !rotateWithStick;
        if (applyGyroRotation || !driveRotation
            || movementInputSource == MovementInputSource.AccelerometerTranslation
            || movementInputSource == MovementInputSource.ArmModel)
            UpdateGyroscope(applyGyroRotation);

        if (driveMovement && movementInputSource == MovementInputSource.Stick && (device != null && device.HasPrimaryStick))
        {
            Vector2 input = ApplyDeadzone(device.PrimaryStick, deadzone);
            transform.position += new Vector3(input.x, 0f, input.y) * (moveSpeed * Time.deltaTime);
        }
        else if (driveMovement && movementInputSource == MovementInputSource.Stick)
        {
            WarnOnce(ref warnedNoMoveStick, $"No stick control found on {device.DisplayName}.");
        }
        else if (driveMovement && movementInputSource == MovementInputSource.TiltFromAccelerometer)
        {
            UpdateTiltMovement();
        }
        else if (driveMovement && movementInputSource == MovementInputSource.ArmModel)
        {
            UpdateArmModelMovement();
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
            WarnOnce(ref warnedNoSecondStick, $"Both rotation modes are enabled on {device.DisplayName}. Stick rotation will be ignored.");
            return;
        }

        if (driveRotation && rotateWithStick)
        {
            if ((device != null && device.HasSecondaryStick))
            {
                Vector2 turn = ApplyDeadzone(device.SecondaryStick, deadzone);
                Quaternion stickRotation = Quaternion.Euler(-turn.y * stickTurnSpeed * Time.deltaTime,
                    turn.x * stickTurnSpeed * Time.deltaTime, 0f);
                targetRotation = stickRotation * targetRotation;
                SmoothRotation();
            }
            else
            {
                WarnOnce(ref warnedNoSecondStick, $"No second stick control found on {device.DisplayName}.");
            }
        }
    }

    private void UpdateStickMovementTarget()
    {
        if (!StickMovesTarget || stickMovementTarget == null || (device == null || !device.HasPrimaryStick))
            return;

        Vector2 input = ApplyDeadzone(device.PrimaryStick, deadzone);
        Vector3 position = stickMovementTarget.position;
        position.x += input.x * stickTargetMoveSpeed * Time.deltaTime;
        position.x = Mathf.Clamp(position.x, stickTargetHorizontalBounds.x, stickTargetHorizontalBounds.y);
        stickMovementTarget.position = position;
    }

    private void UpdateGyroscope(bool applyRotation)
    {
        if (device == null)
        {
            WarnOnce(ref warnedNoGyro, $"No angularVelocity control was initialized for {device.DisplayName}.");
            return;
        }

        lastRawGyro = device.AngularVelocity;
        // Turned on purpose (well above sensor drift): lets menus show which controller this is.
        if (IsFinite(lastRawGyro) && (lastRawGyro - gyroBias).magnitude > identifyMotionThreshold) lastMotionTime = Time.unscaledTime;

        if (autoCalibrateGyroOnConnect && !gyroBiasCalibrated && !calibrationActive && IsImuReady())
            BeginGyroCalibration();

        if (calibrationActive)
        {
            CollectGyroCalibrationSample();
            return;
        }

        // Sensor time is unscaled: pausing the game (timeScale 0) must not stop tracking
        // the physical controller, or the virtual pose falls out of sync while paused.
        float dt = SensorDeltaTime;
        UpdateStillnessAndBias(dt);
        UpdateClipRecovery();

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

        float inputBlend = 1f - Mathf.Exp(-gyroInputSmoothing * dt);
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
        UpdateFusedOrientation((lastRawGyro - gyroBias) * GyroScaleInUse, dt);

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
            lastCorrectedGyro.x, lastCorrectedGyro.z) * (gyroSensitivity * dt);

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

    private float SensorDeltaTime => Mathf.Clamp(Time.unscaledDeltaTime, 0f, Mathf.Max(0.005f, maxSensorDeltaTime));

    /// <summary>
    /// The gyro scale for the controller in this hand: the value saved for that physical controller
    /// in <see cref="ControllerTuning"/> if there is one, otherwise this component's Gyro Scale.
    /// </summary>
    private float GyroScaleInUse
    {
        get
        {
            string id = device != null ? device.UniqueId : null;
            if (!ReferenceEquals(id, tunedControllerId))
            {
                tunedControllerId = id;
                tunedGyroScale = ControllerTuning.Instance.TryGetGyroScale(id, out float saved) ? saved : -1f;
            }
            if (tunedGyroScale > 0f) return tunedGyroScale;
            // The hand's value was tuned on a Joy-Con; other families use their datasheet scale until tuned.
            return device == null || device.Family == ControllerFamily.JoyCon ? gyroScale : 1f;
        }
    }

    /// <summary>
    /// A reading at the gyro's top speed means the real swing was faster and part of the turn was
    /// lost. Start a recovery that ends once the controller has rested long enough to be re-aligned.
    /// </summary>
    private void UpdateClipRecovery()
    {
        float range = device != null ? device.GyroRange : 0f;
        if (range > 0f)
        {
            float limit = range * 0.97f;
            if (Mathf.Abs(lastRawGyro.x) >= limit || Mathf.Abs(lastRawGyro.y) >= limit || Mathf.Abs(lastRawGyro.z) >= limit)
            {
                if (!clipRecoveryActive) gyroClipCount++;
                clipRecoveryActive = true;
                return;
            }
        }
        if (clipRecoveryActive && imuStillTime >= stillnessDelay + clipRecoveryStillSeconds)
            clipRecoveryActive = false;
    }

    /// <summary>
    /// Tracks whether the Joy-Con is held still (gyro quiet, gravity magnitude AND direction
    /// steady) and, while it is, lets the gyro bias follow the sensor's warm-up drift.
    /// </summary>
    private void UpdateStillnessAndBias(float dt)
    {
        if (device == null || dt <= 0f || !gyroBiasCalibrated)
        {
            imuStillTime = 0f;
            return;
        }

        Vector3 accel = device.Acceleration;
        if (!IsFinite(accel) || !IsFinite(lastRawGyro) || referenceGravityAcceleration.sqrMagnitude < 0.1f)
        {
            imuStillTime = 0f;
            return;
        }

        float gyroLimit = Mathf.Max(0f, stationaryGyroThreshold);
        float accelLimit = Mathf.Max(0.005f, stationaryAccelThreshold);
        bool quietGyro = (lastRawGyro - gyroBias).magnitude < gyroLimit;
        bool restMagnitude = Mathf.Abs(accel.magnitude - referenceGravityAcceleration.magnitude) < accelLimit;

        if (!quietGyro || !restMagnitude)
        {
            imuStillTime = 0f;
            return;
        }

        if (imuStillTime <= 0f)
            stillAccelReference = accel;

        // A slow tilt keeps the gyro under the threshold but turns the gravity vector:
        // that's motion, not bias. (Pure yaw is caught by the bias clamp instead.)
        if ((accel - stillAccelReference).magnitude > accelLimit)
        {
            imuStillTime = 0f;
            return;
        }

        imuStillTime += dt;
        if (imuStillTime < stillnessDelay || biasAdaptRate <= 0f || device.HasDriftFreeGyro)
            return;

        float blend = 1f - Mathf.Exp(-biasAdaptRate * dt);
        Vector3 adapted = Vector3.Lerp(gyroBias, lastRawGyro, blend);
        Vector3 offset = Vector3.ClampMagnitude(adapted - calibratedGyroBias, Mathf.Max(0f, maxBiasAdaptation));
        gyroBias = calibratedGyroBias + offset;
    }

    private void UpdateTiltMovement()
    {
        if (device == null)
        {
            WarnOnce(ref warnedNoMoveStick, $"No accelerometer control was initialized for {device.DisplayName}.");
            return;
        }

        Vector3 accelerationValue = device.Acceleration;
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
        if (device == null)
        {
            WarnOnce(ref warnedNoMoveStick, $"No accelerometer control was initialized for {device.DisplayName}.");
            return;
        }

        Vector3 accelerationValue = device.Acceleration;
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

        float dt = SensorDeltaTime;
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

    /// <summary>
    /// Arm model: the hand orbits a virtual elbow as the Joy-Con rotates, so position can never
    /// disagree with rotation and has no drift of its own. Real hand acceleration adds a short
    /// burst on top that springs back to the arm pose, so double-integration drift can't build up.
    /// </summary>
    private void UpdateArmModelMovement()
    {
        if (calibrationActive || !fusionReady || !gyroBiasCalibrated)
            return;

        if (!armReferenceReady)
        {
            CaptureArmReference();
            return;
        }

        float dt = SensorDeltaTime;
        if (dt <= 0f)
            return;

        // 1) Arm pose from the visible rotation (same rotation the player sees and the racket uses).
        //    Rotating the forearm vector around itself (wrist roll) leaves it unchanged, so roll
        //    turns the hand in place instead of swinging it.
        Vector3 pivot = armOriginLocalPosition + armPivotOffset;
        Vector3 forearm = -armPivotOffset;
        Quaternion delta = transform.localRotation * Quaternion.Inverse(armStartLocalRotation);
        Quaternion armSwing = Quaternion.Slerp(Quaternion.identity, delta, Mathf.Clamp01(armRotationInfluence));
        armPosition = pivot + armSwing * forearm;

        // 2) Hand acceleration (gravity already removed by the fusion) mapped into the parent's
        //    space through the same axis mapping the model rotation uses: X side, Y up, Z forward.
        Vector3 parentAcceleration = armStartLocalRotation * MapReferenceVectorToModel(lastLinearAcceleration);

        // Turning the Joy-Con accelerates the sensor too (it sits away from the wrist), so bursts
        // fade out as the rotation rate rises; swings are already carried by the arm pose.
        float rotationRate = ((lastRawGyro - gyroBias) * GyroScaleInUse).magnitude;
        float gateEnd = Mathf.Max(motionRotationGateEnd, motionRotationGateStart + 1f);
        float gate = 1f - Mathf.InverseLerp(motionRotationGateStart, gateEnd, rotationRate);

        float magnitude = parentAcceleration.magnitude;
        Vector3 acceleration = magnitude > motionDeadzone && IsFinite(parentAcceleration)
            ? parentAcceleration * ((magnitude - motionDeadzone) / magnitude)
            : Vector3.zero;
        acceleration = Vector3.Scale(acceleration, motionGain) * (gate * 9.81f);
        lastMotionAcceleration = acceleration;

        // 3) Leaky integration: velocity fades, offset springs back to the arm pose.
        motionVelocity += acceleration * dt;
        motionVelocity *= Mathf.Exp(-Mathf.Max(0f, motionVelocityDecay) * dt);
        if (imuStillTime > 0.1f)
            motionVelocity = Vector3.zero;

        motionOffset += motionVelocity * dt;
        motionOffset *= Mathf.Exp(-Mathf.Max(0f, motionReturnRate) * dt);
        motionOffset = ClampMotionAxis(motionOffset, ref motionVelocity);
        if (!IsFinite(motionOffset) || !IsFinite(motionVelocity))
        {
            motionOffset = Vector3.zero;
            motionVelocity = Vector3.zero;
        }

        DetectMotionGesture();

        Vector3 localTarget = armPosition + motionOffset;
        if (IsFinite(localTarget))
            transform.localPosition = localTarget;
    }

    private void CaptureArmReference()
    {
        armOriginLocalPosition = initialPoseCaptured ? initialLocalPosition : transform.localPosition;
        armStartLocalRotation = transform.localRotation;
        armPosition = armOriginLocalPosition;
        ResetMotionBurst();
        armReferenceReady = true;
    }

    private void ResetMotionBurst()
    {
        motionOffset = Vector3.zero;
        motionVelocity = Vector3.zero;
        lastMotionAcceleration = Vector3.zero;
        gestureArmed = true;
    }

    private Vector3 ClampMotionAxis(Vector3 offset, ref Vector3 velocity)
    {
        Vector3 range = new Vector3(Mathf.Abs(motionRange.x), Mathf.Abs(motionRange.y), Mathf.Abs(motionRange.z));
        for (int axis = 0; axis < 3; axis++)
        {
            float clamped = Mathf.Clamp(offset[axis], -range[axis], range[axis]);
            if (!Mathf.Approximately(clamped, offset[axis]) && velocity[axis] * offset[axis] > 0f)
                velocity[axis] = 0f;
            offset[axis] = clamped;
        }
        return offset;
    }

    /// <summary>Fires one gesture per burst, on the axis with the highest burst speed.</summary>
    private void DetectMotionGesture()
    {
        float threshold = Mathf.Max(0.05f, gestureSpeedThreshold);
        Vector3 v = motionVelocity;
        Vector3 absolute = new Vector3(Mathf.Abs(v.x), Mathf.Abs(v.y), Mathf.Abs(v.z));
        float peak = Mathf.Max(absolute.x, Mathf.Max(absolute.y, absolute.z));

        if (!gestureArmed)
        {
            if (peak < threshold * 0.5f)
                gestureArmed = true;
            return;
        }

        if (peak < threshold || Time.unscaledTime - lastGestureTime < gestureCooldown || motionGestures == null)
            return;

        gestureArmed = false;
        lastGestureTime = Time.unscaledTime;
        string gesture;
        if (peak == absolute.y)
        {
            gesture = v.y > 0f ? "Lift" : "Drop";
            (v.y > 0f ? motionGestures.OnLift : motionGestures.OnDrop)?.Invoke();
        }
        else if (peak == absolute.x)
        {
            gesture = v.x > 0f ? "Swipe right" : "Swipe left";
            (v.x > 0f ? motionGestures.OnSwipeRight : motionGestures.OnSwipeLeft)?.Invoke();
        }
        else
        {
            gesture = v.z > 0f ? "Push" : "Pull";
            (v.z > 0f ? motionGestures.OnPush : motionGestures.OnPull)?.Invoke();
        }
        DebugLog($"{ConnectedDeviceName}: {gesture} gesture ({peak:F2} m/s)");
    }

    /// <summary>
    /// Maps a vector from the fusion's reference frame into the model's frame with the same
    /// axis swaps/inversions as <see cref="MapFusedToModel"/>, so motion directions match what
    /// the player sees the model do.
    /// </summary>
    private Vector3 MapReferenceVectorToModel(Vector3 v)
    {
        if (swapGyroYAxisAndZAxis)
        {
            float t = v.y;
            v.y = v.z;
            v.z = t;
        }
        if (invertGyroXAxis) v.x = -v.x;
        if (invertGyroYAxis) v.y = -v.y;
        if (invertGyroZAxis) v.z = -v.z;
        return new Vector3(-v.y, v.x, v.z);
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
        if (device == null || dt <= 0f)
            return;

        Vector3 accel = device.Acceleration;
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

        Vector3 up = referenceGravityAcceleration.normalized;

        // Turn around gravity, accumulated for the gyroScale 360° test in the debug readout.
        float yawRate = Vector3.Dot(fusedOrientation * gyroDegPerSec, up);
        measuredYawDegrees += (flipFusionRotationDirection ? -yawRate : yawRate) * dt;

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
        float tiltRate = tiltCorrectionRate * (clipRecoveryActive ? Mathf.Max(1f, clipTiltCorrectionBoost) : 1f);
        if (trust > 0f && tiltRate > 0f)
        {
            Vector3 measuredUp = fusedOrientation * accel;
            Quaternion correction = Quaternion.FromToRotation(measuredUp, referenceGravityAcceleration);
            float blend = 1f - Mathf.Exp(-tiltRate * trust * dt);
            fusedOrientation = Quaternion.Slerp(Quaternion.identity, correction, blend) * fusedOrientation;
        }

        // 3) Yaw has no absolute reference (no magnetometer). While the Joy-Con rests, pull
        //    the twist around gravity back toward the calibrated forward pose; faster right after
        //    a swing went past the gyro's top speed, because that turn is known to be off.
        float recenterRate = clipRecoveryActive ? Mathf.Max(yawRecenterRate, clipYawRecoveryRate) : yawRecenterRate;
        // No drift to pull back (only an explicit realign, e.g. from the misalignment warning).
        if (device != null && device.HasDriftFreeGyro && !clipRecoveryActive) recenterRate = 0f;
        if (recenterRate > 0f && imuStillTime >= stillnessDelay)
        {
            Vector3 vectorPart = new Vector3(fusedOrientation.x, fusedOrientation.y, fusedOrientation.z);
            Vector3 twistAxisPart = Vector3.Dot(vectorPart, up) * up;
            Quaternion twist = new Quaternion(twistAxisPart.x, twistAxisPart.y, twistAxisPart.z, fusedOrientation.w);
            float twistLength = Mathf.Sqrt(twistAxisPart.sqrMagnitude + twist.w * twist.w);
            if (twistLength > 0.001f)
            {
                twist = new Quaternion(twist.x / twistLength, twist.y / twistLength, twist.z / twistLength, twist.w / twistLength);
                // Only small drift: a big held turn is the player's stance (Yaw Recenter Max Angle).
                float twistDegrees = 2f * Mathf.Acos(Mathf.Clamp01(Mathf.Abs(twist.w))) * Mathf.Rad2Deg;
                float yawBlend = twistDegrees <= yawRecenterMaxAngle ? 1f - Mathf.Exp(-recenterRate * dt) : 0f;
                fusedOrientation = Quaternion.Slerp(Quaternion.identity, Quaternion.Inverse(twist), yawBlend) * fusedOrientation;
            }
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
        if (device == null)
        {
            DebugWarning("Wait until the Joy-Con IMU is reporting data before recentering tilt.");
            return;
        }

        Vector3 accelerationValue = device.Acceleration;
        if (!IsFinite(accelerationValue) || accelerationValue.sqrMagnitude < 0.1f)
        {
            DebugWarning("Wait until the Joy-Con IMU is reporting finite data before recentering tilt.");
            return;
        }

        CaptureTiltReference(GetTiltAngles(accelerationValue));
    }

    [ContextMenu("Recenter accelerometer translation (hold Joy-Con still)")]
    private void RecenterAccelerometerTranslation()
    {
        if (device == null)
        {
            DebugWarning("Connect the selected Joy-Con before recentering accelerometer translation.");
            return;
        }

        Vector3 accelerationValue = device.Acceleration;
        if (!IsFinite(accelerationValue) || accelerationValue.sqrMagnitude < 0.1f)
        {
            DebugWarning("Wait until the Joy-Con IMU is reporting data before recentering accelerometer translation.");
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
        DebugLog("Accelerometer translation recentered. Hold the Joy-Con still briefly.");
    }

    private void CaptureTiltReference(Vector2 tilt)
    {
        if (!IsFinite(tilt))
            return;

        neutralTilt = tilt;
        filteredTilt = tilt;
        tiltOriginPosition = IsFinite(transform.position) ? transform.position : Vector3.zero;
        tiltReferenceCaptured = true;
        DebugLog("Tilt movement recentered to the Joy-Con's current pose.");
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

        bool useMoveStick = joystickSource == JoystickSource.MoveStick;
        Vector2 target = Vector2.zero;
        if (device != null && (useMoveStick ? device.HasPrimaryStick : device.HasSecondaryStick))
        {
            Vector2 raw = useMoveStick ? device.PrimaryStick : device.SecondaryStick;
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
        ProcessButton(MotionButton.Up, dpadUp, ref dpadUpTracker, "D-pad Up");
        ProcessButton(MotionButton.Down, dpadDown, ref dpadDownTracker, "D-pad Down");
        ProcessButton(MotionButton.Left, dpadLeft, ref dpadLeftTracker, "D-pad Left");
        ProcessButton(MotionButton.Right, dpadRight, ref dpadRightTracker, "D-pad Right");
        ProcessButton(MotionButton.Minus, minusButton, ref minusButtonTracker, "Minus");
        ProcessButton(MotionButton.Plus, plusButton, ref plusButtonTracker, "Plus");
    }

    private void ProcessButton(MotionButton button, TapHoldEvents events,
        ref ButtonPressTracker tracker, string buttonName)
    {
        if (device == null || events == null)
            return;

        bool isPressed = device.IsPressed(button);
        if (device.WasPressedThisFrame(button) || (isPressed && !tracker.IsDown))
        {
            tracker.IsDown = true;
            tracker.HoldInvoked = false;
            tracker.PressedAt = Time.unscaledTime;
        }

        if (tracker.IsDown && isPressed && !tracker.HoldInvoked
            && Time.unscaledTime - tracker.PressedAt >= buttonHoldDuration)
        {
            tracker.HoldInvoked = true;
            events.OnHold?.Invoke();
            DebugLog($"{device.DisplayName}: {buttonName} Hold");
        }

        if (device.WasReleasedThisFrame(button) || (!isPressed && tracker.IsDown))
        {
            if (!tracker.HoldInvoked)
            {
                events.OnTap?.Invoke();
                DebugLog($"{device.DisplayName}: {buttonName} Tap");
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
        // Slow moves get the full smoothing (no jitter); fast swings follow tighter (less lag).
        float speed = device != null && gyroBiasCalibrated ? (lastRawGyro - gyroBias).magnitude : 0f;
        float fast = Mathf.Clamp01(speed / Mathf.Max(1f, fastRotationSpeed));
        float rate = Mathf.Lerp(rotationSmoothing, Mathf.Max(rotationSmoothing, fastRotationSmoothing), fast);
        float blend = 1f - Mathf.Exp(-rate * SensorDeltaTime);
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
        return device != null && device.Acceleration.sqrMagnitude > 0.1f;
    }

    private void BeginGyroCalibration()
    {
        gyroBias = Vector3.zero;
        calibratedGyroBias = Vector3.zero;
        imuStillTime = 0f;
        armReferenceReady = false;
        ResetMotionBurst();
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
        clipRecoveryActive = false;
        sensorToReferenceRotation = Quaternion.identity;
        accelerometerPoseReferenceReady = false;
        translationVelocity = Vector3.zero;
        stationaryTime = 0f;
        DebugLog("Gyro drift calibration started. Hold the selected Joy-Con still.");
    }

    private void CollectGyroCalibrationSample()
    {
        if (!IsImuReady())
            return;

        Vector3 restAccel = device.Acceleration;
        bool badSample = !IsFinite(restAccel) || !IsFinite(lastRawGyro)
            || restAccel.magnitude < restGravityRange.x || restAccel.magnitude > restGravityRange.y;

        if (badSample || lastRawGyro.magnitude > calibrationMotionThreshold)
        {
            // Require one continuous quiet interval so deliberate movement
            // cannot be mistaken for stationary sensor bias.
            if (!badSample) lastCalibrationShake = Time.unscaledTime;
            calibrationSum = Vector3.zero;
            calibrationAccelSum = Vector3.zero;
            calibrationQuietTime = 0f;
            calibrationSampleCount = 0;
            return;
        }

        calibrationSum += lastRawGyro;
        calibrationAccelSum += device.Acceleration;
        calibrationSampleCount++;
        calibrationQuietTime += Time.unscaledDeltaTime;

        if (calibrationQuietTime < calibrationDuration || calibrationSampleCount == 0)
            return;

        gyroBias = calibrationSum / calibrationSampleCount;
        calibratedGyroBias = gyroBias;
        imuStillTime = 0f;
        measuredYawDegrees = 0f;
        gyroBiasCalibrated = true;
        // Averaged rest-pose gravity vector = the reference "up" for the fused orientation.
        Vector3 measuredGravity = calibrationAccelSum / calibrationSampleCount;
        referenceGravityAcceleration = measuredGravity;
        fusedOrientation = Quaternion.identity;
        // Calibrated far from the playing pose (e.g. face down on a table, or standing up): the pose it lay in
        // would become "neutral" and every turn afterwards would land on swapped or inverted axes. Start
        // from the real tilt instead, measured against the held pose's gravity, so picking it up tilts the
        // virtual controller up too. (Which way it pointed on the table is fixed by the yaw recentering.)
        Vector3 heldGravity = HeldGravity;
        if (Vector3.Angle(measuredGravity, heldGravity) > absoluteTiltAbove)
        {
            referenceGravityAcceleration = heldGravity * measuredGravity.magnitude;
            fusedOrientation = Quaternion.FromToRotation(measuredGravity, referenceGravityAcceleration);
            DebugLog($"Calibrated {Vector3.Angle(measuredGravity, heldGravity):F0}° away from the held pose " +
                     "(e.g. lying down): starting from the measured tilt.");
        }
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
        DebugLog($"Gyro drift calibration complete. Bias: {gyroBias:F3} deg/s from {calibrationSampleCount} samples.");
    }

    [ContextMenu("Gyro scale: reset 360° test (zeroes 'Yaw turned')")]
    private void ResetMeasuredYaw()
    {
        measuredYawDegrees = 0f;
        Debug.Log($"Gyro scale test: now turn {DescribeController()} exactly one full turn flat on a table, " +
                  "then use 'Gyro scale: save from 360° test'.", this);
    }

    /// <summary>
    /// After one (or more) full turns flat on a table, stores the scale that makes the virtual turn
    /// match for this physical controller. It then follows the controller to either hand.
    /// </summary>
    [ContextMenu("Gyro scale: save from 360° test (this controller)")]
    private void SaveGyroScaleFromYawTest()
    {
        string id = device != null ? device.UniqueId : null;
        if (id == null)
        {
            Debug.LogWarning("Gyro scale test: the controller is not connected, or its serial number has not been read yet. Try again in a few seconds.", this);
            return;
        }
        float turned = Mathf.Abs(measuredYawDegrees);
        if (turned < 180f)
        {
            Debug.LogWarning($"Gyro scale test: 'Yaw turned' is only {turned:0}°. Reset the test, turn the controller exactly one full turn flat on a table, then save.", this);
            return;
        }
        int turns = Mathf.Max(1, Mathf.RoundToInt(turned / 360f));
        float current = GyroScaleInUse;
        float scale = Mathf.Clamp(current * turns * 360f / turned, 0.5f, 1.5f);
        ControllerTuning.Instance.SetGyroScale(id, scale);
        tunedControllerId = null; // reload on next read
        measuredYawDegrees = 0f;
        Debug.Log($"Gyro scale for {DescribeController()} saved: {scale:0.000} (was {current:0.000}; measured {turned:0.0}° for {turns * 360}°).", this);
    }

    [ContextMenu("Gyro scale: forget saved value (this controller)")]
    private void ClearSavedGyroScale()
    {
        string id = device != null ? device.UniqueId : null;
        if (id == null) return;
        ControllerTuning.Instance.ClearGyroScale(id);
        tunedControllerId = null;
        Debug.Log($"Gyro scale for {DescribeController()} forgotten; using the default ({GyroScaleInUse:0.000}).", this);
    }

    private string DescribeController() =>
        device == null ? "the controller" : device.UniqueId != null ? $"{device.DisplayName} [{device.UniqueId}]" : device.DisplayName;

    [ContextMenu("Recalibrate gyro bias (hold Joy-Con still)")]
    private void RecalibrateGyroBias()
    {
        if (device == null)
        {
            DebugWarning("Connect the selected Joy-Con before recalibrating gyro bias.");
            return;
        }

        BeginGyroCalibration();
    }

    private void RefreshDevices(MotionDevice candidate)
    {
        if (device != null && device != candidate && rumbleActive)
            StopRumble();
        device = null;
        tiltReferenceCaptured = false;
        accelerometerPoseReferenceReady = false;
        armReferenceReady = false;
        sensorToReferenceRotation = Quaternion.identity;
        translationVelocity = Vector3.zero;
        stationaryTime = 0f;
        calibrationActive = false;
        gyroBiasCalibrated = false;
        fusionReady = false;

        if (candidate == null || !candidate.IsConnected)
        {
            WarnOnce(ref warnedNoGyro, $"No {(isLeftJoyCon ? "left" : "right")} {ControllerHub.FamilyName(ControllerHub.ActiveFamily)} connected yet.");
            return;
        }

        device = candidate;
        BindImuControls();
    }

    private void BindImuControls()
    {
        ResetButtonTrackers();
        warnedNoGyro = false;
        warnedNoMoveStick = false;
        gyroBias = Vector3.zero;
        calibratedGyroBias = Vector3.zero;
        imuStillTime = 0f;
        if (!autoCalibrateGyroOnConnect)
            gyroBiasCalibrated = true;

        DebugLog($"Using {device.DisplayName}; waiting for IMU data to calibrate gyro bias.");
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
        if (warned || !JoyConDebugSettings.Enabled)
            return;
        Debug.LogWarning(message, this);
        warned = true;
    }

    private void DebugLog(string message)
    {
        if (JoyConDebugSettings.Enabled)
            Debug.Log(message, this);
    }

    private void DebugWarning(string message)
    {
        if (JoyConDebugSettings.Enabled)
            Debug.LogWarning(message, this);
    }

    private void OnGUI()
    {
        if (!showGyroReadout || !JoyConDebugSettings.Enabled)
            return;

        string calibrationStatus = calibrationActive
            ? $"Calibrating: keep still ({Mathf.Min(calibrationQuietTime, calibrationDuration):0.0}/{calibrationDuration:0.0}s)"
            : gyroBiasCalibrated ? $"Bias: {gyroBias:F2} deg/s" : "Waiting for IMU data";
        string status = device == null
            ? $"Waiting for the {(isLeftJoyCon ? "left" : "right")} {ControllerHub.FamilyName(ControllerHub.ActiveFamily)}"
            : $"{device.DisplayName} | {gyroRotationMode}\n{calibrationStatus}\nRaw gyro: {lastRawGyro:F2}   Corrected: {lastCorrectedGyro:F2}\nDriver orientation: {(device.DriverOrientation.HasValue ? device.DriverOrientation.Value.ToString("F1") : "unavailable")}\nLinear accel (g, gravity removed): {lastLinearAcceleration:F2}\nRaw accel: {(device != null ? device.Acceleration.ToString("F3") : "n/a")}   Ref gravity: {referenceGravityAcceleration:F3}\nYaw turned: {measuredYawDegrees:F1} deg   Still: {imuStillTime:0.0}s   Bias drift: {(gyroBias - calibratedGyroBias).magnitude:F2} deg/s\nMotion accel: {lastMotionAcceleration:F2} m/s2   Burst offset: {motionOffset:F2} m" +
              $"\nGyro scale: {GyroScaleInUse:0.000} ({(tunedGyroScale > 0f ? "saved for " + device.UniqueId : device.Family == ControllerFamily.JoyCon ? "hand default" : "untuned")})   " +
              $"Top-speed hits: {gyroClipCount}{(clipRecoveryActive ? " (re-aligning)" : "")}";

        GUI.Box(new Rect(12f, 12f, 500f, 196f), GUIContent.none);
        GUI.Label(new Rect(22f, 20f, 480f, 184f), status);
    }
}
