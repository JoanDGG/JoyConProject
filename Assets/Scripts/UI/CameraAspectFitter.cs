using UnityEngine;

/// <summary>
/// Keeps the 3D view framed on any screen shape. Unity keeps the vertical field of view fixed, so
/// narrower screens (4:3, portrait phones) lose the sides of the scene. This widens the vertical
/// FOV just enough to keep the horizontal view of the design aspect, up to a limit so portrait
/// screens don't get a fish-eye look. Wider screens (21:9) simply see more at the sides.
/// </summary>
[ExecuteAlways]
[RequireComponent(typeof(Camera))]
public sealed class CameraAspectFitter : MonoBehaviour
{
    [Tooltip("Vertical field of view at the design aspect.")]
    [SerializeField, Range(10f, 120f)] private float designVerticalFov = 55f;
    [Tooltip("Width / height the scene was framed for.")]
    [SerializeField] private float designAspect = 16f / 9f;
    [Tooltip("How much of the lost width to win back on narrower screens. 1 = keep the full width.")]
    [SerializeField, Range(0f, 1f)] private float keepWidth = 0.85f;
    [Tooltip("Never go above this vertical FOV (portrait phones would otherwise look distorted).")]
    [SerializeField, Range(30f, 140f)] private float maxVerticalFov = 95f;
    [Tooltip("Take Design Vertical Fov from the camera when the component is added.")]
    [SerializeField, HideInInspector] private bool initialized;

    private Camera cachedCamera;

    private void Reset()
    {
        cachedCamera = GetComponent<Camera>();
        designVerticalFov = cachedCamera.fieldOfView;
        initialized = true;
    }

    private void OnEnable()
    {
        cachedCamera = GetComponent<Camera>();
        if (!initialized)
        {
            designVerticalFov = cachedCamera.fieldOfView;
            initialized = true;
        }
    }

    private void OnDisable()
    {
        if (cachedCamera != null) cachedCamera.fieldOfView = designVerticalFov;
    }

    // Runs before CameraShake (OnPreCull), which adds its FOV kick on top and restores after rendering.
    private void LateUpdate()
    {
        if (cachedCamera == null) return;
        cachedCamera.fieldOfView = FovFor(cachedCamera.aspect);
    }

    public float FovFor(float aspect)
    {
        if (aspect <= 0f || aspect >= designAspect) return designVerticalFov;
        float designHalf = designVerticalFov * 0.5f * Mathf.Deg2Rad;
        // Vertical FOV that shows the same width as the design aspect.
        float fullFit = 2f * Mathf.Atan(Mathf.Tan(designHalf) * designAspect / aspect) * Mathf.Rad2Deg;
        float fov = Mathf.Lerp(designVerticalFov, fullFit, keepWidth);
        return Mathf.Min(fov, Mathf.Max(designVerticalFov, maxVerticalFov));
    }
}
