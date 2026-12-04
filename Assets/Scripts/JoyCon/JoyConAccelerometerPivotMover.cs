using UnityEngine;

/// <summary>
/// Moves a target horizontally from this Joy-Con's accelerometer tilt.
/// Add one instance per hand and assign each instance its own controller and target transform.
/// </summary>
public sealed class JoyConAccelerometerPivotMover : MonoBehaviour
{
    private enum LateralTiltAxis
    {
        GravityX,
        GravityZ
    }

    [Header("References")]
    [SerializeField] private JoyConCylinderMover sourceController;
    [SerializeField] private Transform targetPivot;
    [SerializeField] private bool waitForGyroCalibration = true;

    [Header("Horizontal tilt movement")]
    [Tooltip("GravityX detects side-to-side roll (commonly rotation around the physical Z axis). GravityZ selects the alternate tilt plane.")]
    [SerializeField] private LateralTiltAxis lateralTiltAxis = LateralTiltAxis.GravityX;
    [Tooltip("Tilt angle from neutral that reaches the maximum horizontal offset.")]
    [SerializeField, Min(1f)] private float tiltRangeDegrees = 25f;
    [SerializeField, Min(0f)] private float tiltDeadzoneDegrees = 3f;
    [Tooltip("Maximum local X offset from the pivot's starting position, in meters.")]
    [SerializeField, Min(0f)] private float maxHorizontalOffset = 0.45f;
    [SerializeField, Min(0.1f)] private float response = 8f;
    [SerializeField] private bool invertDirection;

    private Vector3 originLocalPosition;
    private Vector3 startingLocalPosition;
    private float neutralTilt;
    private float smoothedOffset;
    private bool neutralCaptured;

    private void Start()
    {
        if (sourceController == null)
            sourceController = GetComponent<JoyConCylinderMover>();
        if (targetPivot == null)
            targetPivot = transform;
        originLocalPosition = targetPivot.localPosition;
        startingLocalPosition = originLocalPosition;
    }

    private void LateUpdate()
    {
        if (targetPivot == null)
            return;

        bool controllerReady = sourceController != null
            && sourceController.IsConnected
            && (!waitForGyroCalibration || sourceController.IsGyroCalibrated);

        if (!controllerReady || !sourceController.TryReadAccelerometerTiltAngles(out Vector2 tilt))
        {
            neutralCaptured = false;
            ApplyOffset(0f);
            return;
        }

        float currentTilt = lateralTiltAxis == LateralTiltAxis.GravityX ? tilt.x : tilt.y;
        if (!neutralCaptured)
        {
            neutralTilt = currentTilt;
            neutralCaptured = true;
            return;
        }

        float tiltDelta = Mathf.DeltaAngle(neutralTilt, currentTilt);
        if (invertDirection)
            tiltDelta = -tiltDelta;

        float deadzone = Mathf.Clamp(tiltDeadzoneDegrees, 0f, Mathf.Max(0f, tiltRangeDegrees - 0.1f));
        float usableRange = Mathf.Max(0.1f, tiltRangeDegrees - deadzone);
        float magnitude = Mathf.Max(0f, Mathf.Abs(tiltDelta) - deadzone);
        float normalizedTilt = Mathf.Clamp(magnitude / usableRange, 0f, 1f) * Mathf.Sign(tiltDelta);
        ApplyOffset(normalizedTilt * maxHorizontalOffset);
    }

    /// <summary>Uses the current hand position as its new neutral lateral position.</summary>
    public void RecenterFromCurrentPose()
    {
        if (targetPivot == null)
            return;

        startingLocalPosition = targetPivot.localPosition;
        smoothedOffset = 0f;
        neutralCaptured = false;
    }

    /// <summary>Restores the horizontal target to its authored prefab/scene position before capturing a new neutral pose.</summary>
    public void ResetToOrigin()
    {
        if (targetPivot == null)
            return;

        Vector3 localPosition = targetPivot.localPosition;
        localPosition.x = originLocalPosition.x;
        targetPivot.localPosition = localPosition;
        startingLocalPosition = originLocalPosition;
        smoothedOffset = 0f;
        neutralCaptured = false;
    }

    private void ApplyOffset(float targetOffset)
    {
        float blend = 1f - Mathf.Exp(-Mathf.Max(0.1f, response) * Time.deltaTime);
        smoothedOffset = Mathf.Lerp(smoothedOffset, targetOffset, blend);

        Vector3 localPosition = targetPivot.localPosition;
        localPosition.x = startingLocalPosition.x + smoothedOffset;
        targetPivot.localPosition = localPosition;
    }
}
