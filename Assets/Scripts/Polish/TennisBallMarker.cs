using UnityEngine;

/// <summary>
/// A ring on the court right under the ball, wherever it is in the air, so players can read where it is
/// (and where it will come down). The higher the ball, the wider and fainter the ring; as it drops it tightens
/// around a dot and gets solid. <see cref="TennisPolishDirector"/> adds it.
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(TennisMinigame))]
public sealed class TennisBallMarker : MonoBehaviour
{
    [Tooltip("Ring diameter (meters) with the ball on the ground.")]
    [SerializeField, Min(0.05f)] private float groundDiameter = 0.4f;
    [Tooltip("Ring diameter (meters) with the ball at Full Height or higher.")]
    [SerializeField, Min(0.05f)] private float highDiameter = 1.6f;
    [Tooltip("Ball height (meters above the court) that gives the widest ring.")]
    [SerializeField, Min(0.1f)] private float fullHeight = 3f;
    [SerializeField] private Color color = new Color(1f, 1f, 1f, 0.95f);
    [Tooltip("Opacity of the ring with the ball at Full Height (it is fully opaque near the ground).")]
    [SerializeField, Range(0f, 1f)] private float highOpacity = 0.45f;

    private TennisMinigame tennis;
    private Transform marker;
    private SpriteRenderer ring, dot;

    private void Awake()
    {
        tennis = GetComponent<TennisMinigame>();
        marker = new GameObject("Ball Ground Marker").transform;
        marker.SetParent(transform, false);
        // Flat on the court, seen from above.
        marker.rotation = Quaternion.Euler(90f, 0f, 0f);
        ring = NewSprite("Ring", RoundedSprites.Circle(0.18f), 2);
        dot = NewSprite("Dot", RoundedSprites.Circle(), 3);
        marker.gameObject.SetActive(false);
    }

    private SpriteRenderer NewSprite(string name, Sprite sprite, int order)
    {
        SpriteRenderer renderer = new GameObject(name).AddComponent<SpriteRenderer>();
        renderer.transform.SetParent(marker, false);
        renderer.sprite = sprite;
        renderer.sortingOrder = order;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        return renderer;
    }

    private void LateUpdate()
    {
        Transform ball = tennis != null ? tennis.Ball : null;
        bool show = ball != null && tennis.IsBallInPlay;
        if (marker.gameObject.activeSelf != show) marker.gameObject.SetActive(show);
        if (!show) return;

        float radius = 0.5f * ball.lossyScale.y;
        float ground = tennis.BallGroundY - radius;
        float height = Mathf.Max(0f, ball.position.y - radius - ground);
        float t = Mathf.Clamp01(height / fullHeight);
        marker.position = new Vector3(ball.position.x, ground + 0.02f, ball.position.z);
        ring.transform.localScale = Vector3.one * Mathf.Lerp(groundDiameter, highDiameter, t);
        dot.transform.localScale = Vector3.one * groundDiameter * 0.3f;
        Color ringColor = color;
        ringColor.a *= Mathf.Lerp(1f, highOpacity, t);
        ring.color = ringColor;
        dot.color = new Color(color.r, color.g, color.b, color.a * 0.85f);
    }
}
