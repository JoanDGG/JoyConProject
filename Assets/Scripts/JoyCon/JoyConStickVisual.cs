using UnityEngine;

/// <summary>Animates a joystick mesh from virtual stick input.</summary>
public sealed class JoyConStickVisual : MonoBehaviour
{
    [SerializeField] private JoyConInputSource input;
    [SerializeField] private Transform stick;
    [SerializeField] private bool useTurnStick;
    [SerializeField, Range(1f, 45f)] private float maxTiltDegrees = 25f;
    [SerializeField, Min(1f)] private float stiffness = 350f;
    [SerializeField, Range(0.05f, 2f)] private float dampingRatio = 0.4f;
    [SerializeField] private bool invertX;
    [SerializeField] private bool invertY;

    private Vector2 tilt;
    private Vector2 velocity;
    private Quaternion baseLocalRotation;

    private void Awake()
    {
        if (stick != null) baseLocalRotation = stick.localRotation;
    }

    private void Update()
    {
        if (input == null || stick == null) return;
        VirtualControllerState state = input.State;
        Vector2 value = useTurnStick ? state.Turn : state.Move;
        if (invertX) value.x = -value.x;
        if (invertY) value.y = -value.y;
        Vector2 target = value * maxTiltDegrees;
        float damping = 2f * dampingRatio * Mathf.Sqrt(stiffness);
        velocity += (target - tilt) * (stiffness * Time.deltaTime);
        velocity *= Mathf.Exp(-damping * Time.deltaTime);
        tilt += velocity * Time.deltaTime;
        stick.localRotation = baseLocalRotation * Quaternion.Euler(tilt.y, 0f, -tilt.x);
    }
}
