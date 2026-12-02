using UnityEngine;

/// <summary>Rotates an object from stick or gyro state. Independent from device discovery and movement.</summary>
public sealed class JoyConRotationController : MonoBehaviour
{
    [SerializeField] private JoyConInputSource input;
    [SerializeField] private bool useGyroscope = false;
    [SerializeField] private float stickDegreesPerSecond = 100f;
    [SerializeField] private float gyroDegreesPerSecond = 1f;
    [SerializeField] private Vector3 gyroAxisScale = new Vector3(-1f, 1f, 1f);
    [SerializeField, Min(0f)] private float smoothing = 14f;

    private Quaternion targetRotation;

    private void OnEnable() => targetRotation = transform.rotation;

    private void Update()
    {
        if (input == null) return;
        VirtualControllerState state = input.State;
        if (!state.IsConnected) return;
        if (useGyroscope)
        {
            Vector3 rate = Vector3.Scale(state.AngularVelocity, gyroAxisScale) * gyroDegreesPerSecond;
            targetRotation = Quaternion.Euler(rate * Time.deltaTime) * targetRotation;
        }
        else
        {
            Vector2 stick = state.Turn;
            targetRotation = Quaternion.Euler(-stick.y * stickDegreesPerSecond * Time.deltaTime,
                stick.x * stickDegreesPerSecond * Time.deltaTime, 0f) * targetRotation;
        }
        float blend = smoothing <= 0f ? 1f : 1f - Mathf.Exp(-smoothing * Time.deltaTime);
        transform.rotation = Quaternion.Slerp(transform.rotation, targetRotation, blend);
    }
}
