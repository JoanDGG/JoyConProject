using System.Collections.Generic;
using TMPro;
using UnityEngine;

/// <summary>
/// Teaches that the stick moves you: in front of each player, on the court, two arrows slide out to the left
/// and right around the word "STICK", in their color. Each player's hint goes away once they have moved a
/// few meters (Learned Distance) and comes back at the next match (new people at an event).
/// <see cref="TennisPolishDirector"/> adds it.
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(TennisMinigame))]
public sealed class TennisMoveHint : MonoBehaviour
{
    [SerializeField] private string label = "Stick";
    [Tooltip("Meters a player moves with the stick before their hint goes away.")]
    [SerializeField, Min(0.1f)] private float learnedDistance = 2.5f;
    [Tooltip("How far in front of the player (meters) the hint lies on the court.")]
    [SerializeField, Min(0f)] private float distanceAhead = 1.8f;
    [Tooltip("Arrow size (meters).")]
    [SerializeField, Min(0.05f)] private float arrowSize = 0.45f;
    [Tooltip("Gap (meters) between the two arrows.")]
    [SerializeField, Min(0f)] private float spread = 1.1f;
    [Tooltip("Also lay the arrows on the court in front of the player (seen best in third person). The on-screen hint " +
             "(TennisPolishDirector > Move Hint On Screen) shows in every view.")]
    [SerializeField] private bool groundHint = false;

    /// <summary>The color of a player's hint (set by the director; white by default).</summary>
    public System.Func<int, Color> ColorOf;

    private sealed class Hint
    {
        public Transform root;
        public SpriteRenderer left, right;
        public TextMeshPro text;
        public Vector3 lastPosition;
        public bool tracking;
        public float moved;
        public bool showing;
    }

    private TennisMinigame tennis;
    private readonly Dictionary<int, Hint> hints = new Dictionary<int, Hint>();

    private void Awake() => tennis = GetComponent<TennisMinigame>();

    /// <summary>Meters this player has moved this match (sideways and forward/back).</summary>
    public float MovedDistance(int playerIndex) => hints.TryGetValue(playerIndex, out Hint hint) ? hint.moved : 0f;

    /// <summary>This player still needs the hint (match running, has not moved enough yet).</summary>
    public bool IsHinting(int playerIndex) => hints.TryGetValue(playerIndex, out Hint hint) && hint.showing;

    /// <summary>Everyone sees their hint again (call at the start of each match).</summary>
    public void ResetLearning()
    {
        foreach (Hint hint in hints.Values)
        {
            hint.moved = 0f;
            hint.tracking = false;
        }
    }

    private void LateUpdate()
    {
        bool running = tennis != null && tennis.IsMatchRunning;
        foreach (Hint hint in hints.Values)
        {
            hint.root.gameObject.SetActive(false);
            hint.showing = false;
        }
        if (!running) return;
        for (int side = 0; side < 2; side++)
            foreach (int index in tennis.PlayersOnSide(side))
                UpdateHint(index, side);
    }

    private void UpdateHint(int index, int side)
    {
        Transform player = tennis.PlayerRootOf(index);
        if (player == null) return;
        if (!hints.TryGetValue(index, out Hint hint)) hints[index] = hint = Build(index);

        // Learning: count how far they walked (sideways and forward/back) this match.
        Vector3 position = player.position;
        if (hint.tracking)
        {
            Vector3 step = position - hint.lastPosition;
            step.y = 0f;
            // Ignore teleports (placed at a new spot between matches).
            if (step.magnitude < 1.5f) hint.moved += step.magnitude;
        }
        hint.lastPosition = position;
        hint.tracking = true;
        if (hint.moved >= learnedDistance) return;
        hint.showing = true;
        if (!groundHint) return;

        hint.root.gameObject.SetActive(true);
        float facing = side == 0 ? 1f : -1f;
        Vector3 forward = new Vector3(0f, 0f, facing);
        Vector3 right = new Vector3(facing, 0f, 0f);
        float radius = tennis.Ball != null ? 0.5f * tennis.Ball.lossyScale.y : 0f;
        Vector3 center = new Vector3(position.x, tennis.BallGroundY - radius + 0.03f, position.z) + forward * distanceAhead;
        hint.root.position = center;

        // Arrows slide outward and fade, over and over.
        float cycle = Mathf.Repeat(Time.time * 1.3f, 1f);
        float slide = Mathf.SmoothStep(0f, 1f, cycle) * 0.35f;
        float alpha = Mathf.Sin(cycle * Mathf.PI);
        Color color = ColorOf != null ? ColorOf(index) : Color.white;
        PlaceArrow(hint.left, -right, spread * 0.5f + slide, color, alpha);
        PlaceArrow(hint.right, right, spread * 0.5f + slide, color, alpha);
        // Lying on the court, readable from behind the player.
        hint.text.transform.rotation = Quaternion.LookRotation(Vector3.down, forward);
        hint.text.color = new Color(color.r, color.g, color.b, 0.8f + 0.2f * Mathf.Sin(Time.time * 4f));
    }

    private void PlaceArrow(SpriteRenderer arrow, Vector3 direction, float distance, Color color, float alpha)
    {
        arrow.transform.localPosition = direction * distance;
        // The sprite points down (-y): lay it flat with its tip toward the direction.
        arrow.transform.rotation = Quaternion.LookRotation(Vector3.down, -direction);
        arrow.transform.localScale = Vector3.one * arrowSize;
        arrow.color = new Color(color.r, color.g, color.b, Mathf.Lerp(0.35f, 1f, alpha));
    }

    private Hint Build(int index)
    {
        var hint = new Hint { root = new GameObject($"Move Hint {index + 1}").transform };
        hint.root.SetParent(transform, false);
        hint.left = NewArrow("Left", hint.root);
        hint.right = NewArrow("Right", hint.root);
        hint.text = new GameObject("Label").AddComponent<TextMeshPro>();
        hint.text.transform.SetParent(hint.root, false);
        if (WorldPopups.Font != null) hint.text.font = WorldPopups.Font;
        hint.text.text = label;
        hint.text.fontSize = 3.2f;
        hint.text.fontStyle = FontStyles.Bold | FontStyles.UpperCase;
        hint.text.alignment = TextAlignmentOptions.Center;
        hint.text.enableWordWrapping = false;
        hint.text.rectTransform.sizeDelta = new Vector2(3f, 1f);
        hint.text.outlineWidth = 0.25f;
        hint.text.outlineColor = WorldPopups.OutlineColor;
        return hint;
    }

    private static SpriteRenderer NewArrow(string name, Transform parent)
    {
        SpriteRenderer arrow = new GameObject(name).AddComponent<SpriteRenderer>();
        arrow.transform.SetParent(parent, false);
        arrow.sprite = RoundedSprites.ArrowDown();
        arrow.sortingOrder = 4;
        arrow.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        return arrow;
    }
}
