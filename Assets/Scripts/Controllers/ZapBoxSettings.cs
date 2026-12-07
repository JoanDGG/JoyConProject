using UnityEngine;
using UnityEngine.Serialization;

/// <summary>
/// Tuning for ZapBox controllers. Lives at Resources/ZapBoxSettings so the ZapBox backend can
/// find it without a scene reference; defaults are used if the asset is missing.
/// </summary>
[CreateAssetMenu(fileName = "ZapBoxSettings", menuName = "Controllers/ZapBox Settings")]
public sealed class ZapBoxSettings : ScriptableObject
{
    /// <summary>One of the ZapBox's own sensor axes, with a sign.</summary>
    public enum SensorAxis { PlusX, MinusX, PlusY, MinusY, PlusZ, MinusZ }

    [Header("Axis mapping, left hand (ZapBox -> left Joy-Con)")]
    [Tooltip("ZapBox sensor axes (held upright, marker at the top, stick facing you): +X down, +Y right, +Z toward you. " +
             "Each field picks which ZapBox axis feeds that Joy-Con axis, so the motion code tuned for Joy-Cons works unchanged. " +
             "Applied to both the gyroscope and the accelerometer.")]
    [FormerlySerializedAs("joyConX")] public SensorAxis leftJoyConX = SensorAxis.MinusX;
    [FormerlySerializedAs("joyConY")] public SensorAxis leftJoyConY = SensorAxis.MinusY;
    [FormerlySerializedAs("joyConZ")] public SensorAxis leftJoyConZ = SensorAxis.PlusZ;

    [Header("Axis mapping, right hand (ZapBox -> right Joy-Con)")]
    [Tooltip("The right Joy-Con's sensor sits turned 180° from the left one's, so the right hand needs its own mapping " +
             "(by default the left mapping with Y and Z flipped, matching the right racket's invert settings).")]
    public SensorAxis rightJoyConX = SensorAxis.MinusX;
    public SensorAxis rightJoyConY = SensorAxis.PlusY;
    public SensorAxis rightJoyConZ = SensorAxis.MinusZ;

    [Header("Buttons")]
    [Tooltip("Trigger travel (0-1) that counts as pressed. It releases a bit below this.")]
    [Range(0.1f, 0.95f)] public float triggerPressThreshold = 0.55f;
    [Tooltip("Hold the thumbstick click this long to swap which controller is the left/right hand.")]
    [Min(0.3f)] public float swapHandsHoldSeconds = 1.5f;

    [Header("Diagnostics")]
    [Tooltip("In the Editor, logs the Bluetooth scanner's status to the Console every few seconds while no ZapBox is connected, " +
             "and each controller's link speed (interval, packets per second) a few seconds after it connects.")]
    public bool logScanStatus = true;

    [Header("Thumbstick")]
    [Range(0f, 0.5f)] public float stickDeadzone = 0.15f;
    [Tooltip("Raw distance from centre to full deflection before the controller has reported its real range.")]
    [Range(16, 127)] public int defaultStickRange = 60;

    private static ZapBoxSettings cached;

    public static ZapBoxSettings Instance
    {
        get
        {
            if (cached == null)
            {
                cached = Resources.Load<ZapBoxSettings>("ZapBoxSettings");
                if (cached == null)
                {
                    cached = CreateInstance<ZapBoxSettings>();
                    cached.hideFlags = HideFlags.DontSave;
                }
            }
            return cached;
        }
    }

    /// <summary>Converts a vector in ZapBox sensor axes to the sensor axes of that hand's Joy-Con.</summary>
    public Vector3 ToJoyCon(Vector3 zap, bool leftHand) => leftHand
        ? new Vector3(Pick(zap, leftJoyConX), Pick(zap, leftJoyConY), Pick(zap, leftJoyConZ))
        : new Vector3(Pick(zap, rightJoyConX), Pick(zap, rightJoyConY), Pick(zap, rightJoyConZ));

    private static float Pick(Vector3 v, SensorAxis axis) => axis switch
    {
        SensorAxis.PlusX => v.x,
        SensorAxis.MinusX => -v.x,
        SensorAxis.PlusY => v.y,
        SensorAxis.MinusY => -v.y,
        SensorAxis.PlusZ => v.z,
        _ => -v.z,
    };
}
