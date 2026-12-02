using UnityEngine;

/// <summary>Moves an object from the virtual stick state. Independent from input discovery and sensor calibration.</summary>
public sealed class JoyConMovementController : MonoBehaviour
{
    [SerializeField] private JoyConInputSource input;
    [SerializeField] private float speed = 3f;
    [SerializeField] private bool useWorldAxes = true;
    [SerializeField] private bool clampPosition;
    [SerializeField] private Vector2 bounds = new Vector2(4f, 3f);

    private void Update()
    {
        if (input == null) return;
        if (!input.State.IsConnected) return;
        Vector2 stick = input.State.Move;
        Vector3 direction = useWorldAxes
            ? new Vector3(stick.x, 0f, stick.y)
            : transform.right * stick.x + transform.forward * stick.y;
        transform.position += direction * (speed * Time.deltaTime);
        if (clampPosition)
        {
            Vector3 position = transform.position;
            position.x = Mathf.Clamp(position.x, -bounds.x, bounds.x);
            position.z = Mathf.Clamp(position.z, -bounds.y, bounds.y);
            transform.position = position;
        }
    }
}
