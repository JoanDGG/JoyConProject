using UnityEngine;

/// <summary>
/// Trauma-based camera shake plus a small field-of-view kick, applied for rendering only.
/// The camera's pose is saved right before culling, shaken, and restored to the exact saved
/// values right after rendering, so no script ever sees the offset and nothing can accumulate:
/// the camera can't slowly drift or tilt over a match.
/// Built-in render pipeline (OnPreCull / OnPostRender on the camera).
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(Camera))]
public sealed class CameraShake : MonoBehaviour
{
    [SerializeField] private bool shakeEnabled = true;
    [Tooltip("Largest positional offset at full trauma (meters).")]
    [SerializeField, Min(0f)] private float maxOffset = 0.02f;
    [Tooltip("Largest rotation offset at full trauma (degrees).")]
    [SerializeField, Min(0f)] private float maxAngle = 1.5f;
    [Tooltip("How fast trauma fades (per second).")]
    [SerializeField, Min(0.01f)] private float traumaDecay = 3f;
    [SerializeField, Min(0.1f)] private float frequency = 28f;
    [Tooltip("How fast a field-of-view kick settles back (per second).")]
    [SerializeField, Min(0.1f)] private float fovReturnRate = 10f;

    private Camera cachedCamera;
    private float trauma;
    private float fovKick;
    private float seed;

    // Exact pose before the render-only offset; restored after rendering.
    private bool offsetApplied;
    private Vector3 savedLocalPosition;
    private Quaternion savedLocalRotation;
    private float savedFov;

    public bool ShakeEnabled
    {
        get => shakeEnabled;
        set => shakeEnabled = value;
    }

    /// <summary>Gets (or adds) the shake component on a camera.</summary>
    public static CameraShake For(Camera camera)
    {
        if (camera == null)
            return null;
        CameraShake shake = camera.GetComponent<CameraShake>();
        return shake != null ? shake : camera.gameObject.AddComponent<CameraShake>();
    }

    /// <summary>Adds trauma (0-1). The visible shake scales with trauma squared, so small hits stay subtle.</summary>
    public void AddTrauma(float amount) => trauma = Mathf.Clamp01(trauma + Mathf.Max(0f, amount));

    /// <summary>Briefly widens the field of view by this many degrees.</summary>
    public void KickFov(float degrees) => fovKick = Mathf.Max(fovKick, degrees);

    private void Awake()
    {
        cachedCamera = GetComponent<Camera>();
        seed = Random.value * 100f;
    }

    private void LateUpdate()
    {
        float dt = Time.unscaledDeltaTime;
        trauma = Mathf.Max(0f, trauma - traumaDecay * dt);
        fovKick = Mathf.Lerp(fovKick, 0f, 1f - Mathf.Exp(-fovReturnRate * dt));
    }

    private void OnPreCull()
    {
        Restore(); // In case a previous render was interrupted.
        if (!shakeEnabled || Time.timeScale <= 0f)
            return;
        bool shaking = trauma > 0f;
        bool kicking = fovKick > 0.01f;
        if (!shaking && !kicking)
            return;

        savedLocalPosition = transform.localPosition;
        savedLocalRotation = transform.localRotation;
        savedFov = cachedCamera.fieldOfView;
        offsetApplied = true;

        if (shaking)
        {
            float shake = trauma * trauma;
            float time = Time.unscaledTime * frequency;
            Vector3 noise = new Vector3(
                Mathf.PerlinNoise(seed, time) * 2f - 1f,
                Mathf.PerlinNoise(seed + 17f, time) * 2f - 1f,
                Mathf.PerlinNoise(seed + 31f, time) * 2f - 1f);
            transform.localPosition = savedLocalPosition + noise * (maxOffset * shake);
            transform.localRotation = savedLocalRotation * Quaternion.Euler(
                noise.y * maxAngle * shake,
                noise.x * maxAngle * shake,
                noise.z * maxAngle * 0.5f * shake);
        }
        if (kicking)
            cachedCamera.fieldOfView = savedFov + fovKick;
    }

    private void OnPostRender() => Restore();

    private void OnDisable() => Restore();

    private void Restore()
    {
        if (!offsetApplied)
            return;
        offsetApplied = false;
        transform.localPosition = savedLocalPosition;
        transform.localRotation = savedLocalRotation;
        cachedCamera.fieldOfView = savedFov;
    }
}
