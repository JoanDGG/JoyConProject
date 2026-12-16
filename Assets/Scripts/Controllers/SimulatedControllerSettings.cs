using UnityEngine;

/// <summary>
/// Tuning for the simulated controllers (keyboard + mouse and Xbox/PlayStation gamepads standing in for
/// Joy-Con pairs, for development). Lives at Resources/SimulatedControllerSettings; defaults are used if
/// the asset is missing. Create one with Assets > Create > Controllers > Simulated Controller Settings.
/// </summary>
[CreateAssetMenu(fileName = "SimulatedControllerSettings", menuName = "Controllers/Simulated Controller Settings")]
public sealed class SimulatedControllerSettings : ScriptableObject
{
    [Header("Availability")]
    [Tooltip("Simulated controllers in the Editor.")]
    public bool enableInEditor = true;
    [Tooltip("Simulated controllers in Development builds (for testers without motion controllers).")]
    public bool enableInDevelopmentBuilds = true;
    [Tooltip("Simulated controllers in release builds too. Normally off: a keyboard press would take over from the real controllers.")]
    public bool enableInReleaseBuilds = false;

    /// <summary>How the mouse turns the hand.</summary>
    public enum MouseMode
    {
        /// <summary>The hand points where the cursor is (screen centre = rest). Clicks swing.</summary>
        PointAtCursor,
        /// <summary>Dragging turns the hand (right button: aim, left button: fast).</summary>
        DragToTurn,
    }

    [Header("Keyboard and mouse")]
    [Tooltip("How many controller pairs the keyboard can drive, one at a time (1-8 select, Tab cycles). " +
             "Lets one person join and test several players.")]
    [Range(1, 8)] public int keyboardPairs = 4;
    [Tooltip("Point At Cursor: the hand follows the cursor, moving the mouse fast swings. Drag To Turn: hold a mouse button and drag.")]
    public MouseMode mouseMode = MouseMode.PointAtCursor;
    [Tooltip("Point At Cursor: how far the hand turns left/right with the cursor at the screen edge, degrees.")]
    [Range(10f, 90f)] public float pointYawDegrees = 65f;
    [Tooltip("Point At Cursor: how far the hand tips with the cursor at the top/bottom edge, degrees.")]
    [Range(0f, 90f)] public float pointPitchDegrees = 45f;
    [Tooltip("Degrees the hand turns per pixel while dragging with the right mouse button (aim).")]
    [Range(0.02f, 2f)] public float aimDegreesPerPixel = 0.25f;
    [Tooltip("Degrees the hand turns per pixel while dragging with the left mouse button (swing).")]
    [Range(0.1f, 5f)] public float swingDegreesPerPixel = 1.2f;
    [Tooltip("Degrees the hand rolls per mouse-wheel notch.")]
    [Range(1f, 45f)] public float rollDegreesPerNotch = 10f;
    [Tooltip("Mouse up tips the top of the controller back toward the player instead of away.")]
    public bool invertMouseY;

    [Header("Gamepads")]
    [Tooltip("Each Xbox/PlayStation/generic gamepad becomes its own controller pair (left half = left hand).")]
    public bool useGamepads = true;
    [Tooltip("Degrees per second the hand turns with the stick while the shoulder button is held (aim).")]
    [Range(30f, 720f)] public float stickAimDegreesPerSecond = 180f;

    [Header("Motion")]
    [Tooltip("Without aim or swing input the hand drifts back to its rest pose (like relaxing the arm). 0 = stays where it was left.")]
    [Range(0f, 20f)] public float returnToRestSpeed = 3f;
    [Tooltip("Seconds a key/trigger swing takes (wind-up plus strike).")]
    [Range(0.1f, 1f)] public float swingSeconds = 0.3f;
    [Tooltip("Wind-up angle of a key/trigger swing, degrees.")]
    [Range(0f, 120f)] public float swingWindUpDegrees = 60f;
    [Tooltip("Follow-through angle of a key/trigger swing, degrees.")]
    [Range(10f, 160f)] public float swingStrikeDegrees = 80f;
    [Tooltip("Fastest turn the simulated gyro reports (deg/s). Kept below the real gyro's limit so the motion code never sees a clipped reading.")]
    [Range(200f, 1900f)] public float maxTurnDegreesPerSecond = 1800f;

    [Header("Overlay")]
    [Tooltip("Shows which pair the keyboard drives, in a corner of the screen, once a simulated controller is used. F1 shows every key.")]
    public bool showOverlay = true;

    private static SimulatedControllerSettings cached;

    public static SimulatedControllerSettings Instance
    {
        get
        {
            if (cached == null)
            {
                cached = Resources.Load<SimulatedControllerSettings>("SimulatedControllerSettings");
                if (cached == null)
                {
                    cached = CreateInstance<SimulatedControllerSettings>();
                    cached.hideFlags = HideFlags.DontSave;
                }
            }
            return cached;
        }
    }

    /// <summary>Simulated controllers are on in this build (Editor, Development or release, per the toggles).</summary>
    public bool EnabledHere
    {
        get
        {
#if UNITY_EDITOR
            return enableInEditor;
#else
            return Debug.isDebugBuild ? enableInDevelopmentBuilds : enableInReleaseBuilds;
#endif
        }
    }
}
