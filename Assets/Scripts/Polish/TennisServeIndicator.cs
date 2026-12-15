using TMPro;
using UnityEngine;

/// <summary>
/// Shows who serves while the tennis match waits for the serve: a bouncing arrow with "¡SACA!" over the
/// server's head and a pulsing ring at their feet, in their color, seen from every camera. The server's own
/// first-person camera doesn't draw the arrow (it would sit on their head); they see the ring at their feet.
/// <see cref="TennisPolishDirector"/> adds it.
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(TennisMinigame))]
public sealed class TennisServeIndicator : MonoBehaviour
{
    [Tooltip("Over the server's head.")]
    [SerializeField] private string label = "¡Saca!";
    [Tooltip("Against the AI (one player) the marker shows too.")]
    [SerializeField] private bool showAgainstAI = true;
    [Tooltip("Meters above the eyes.")]
    [SerializeField] private float heightAboveHead = 0.7f;
    [Tooltip("Arrow size (meters).")]
    [SerializeField, Min(0.05f)] private float size = 0.45f;
    [Tooltip("Ring at the server's feet: diameter (meters). 0 = no ring.")]
    [SerializeField, Min(0f)] private float ringDiameter = 1.4f;

    private TennisMinigame tennis;
    private Transform marker, bob, ring;
    private SpriteRenderer arrow, ringRenderer, ringGlow;
    private TextMeshPro text;
    private WorldBillboard billboard;
    private float shownFor;
    private int shownServer = -1;

    private void Awake()
    {
        tennis = GetComponent<TennisMinigame>();
        Build();
        SetVisible(false);
    }

    private void Build()
    {
        marker = new GameObject("Serve Marker").transform;
        marker.SetParent(transform, false);
        bob = new GameObject("Bob").transform;
        bob.SetParent(marker, false);

        arrow = new GameObject("Arrow").AddComponent<SpriteRenderer>();
        arrow.transform.SetParent(bob, false);
        arrow.sprite = RoundedSprites.ArrowDown();
        arrow.sortingOrder = 10;

        text = new GameObject("Label").AddComponent<TextMeshPro>();
        text.transform.SetParent(bob, false);
        text.transform.localPosition = new Vector3(0f, 0.95f, 0f);
        if (WorldPopups.Font != null) text.font = WorldPopups.Font;
        text.fontSize = 5f;
        text.fontStyle = FontStyles.Bold | FontStyles.UpperCase;
        text.alignment = TextAlignmentOptions.Center;
        text.enableWordWrapping = false;
        text.rectTransform.sizeDelta = new Vector2(8f, 1.5f);
        text.outlineWidth = 0.25f;
        text.outlineColor = WorldPopups.OutlineColor;
        text.text = label;

        billboard = marker.gameObject.AddComponent<WorldBillboard>();
        billboard.baseScale = size;
        billboard.referenceDistance = 6f;
        billboard.maxGrowth = 2.5f;
        billboard.RefreshRenderers();

        // Lies flat on the court; not a billboard.
        ring = new GameObject("Serve Ring").transform;
        ring.SetParent(transform, false);
        ring.rotation = Quaternion.Euler(90f, 0f, 0f);
        ringRenderer = new GameObject("Ring").AddComponent<SpriteRenderer>();
        ringRenderer.transform.SetParent(ring, false);
        ringRenderer.sprite = RoundedSprites.Circle(0.22f);
        ringGlow = new GameObject("Glow").AddComponent<SpriteRenderer>();
        ringGlow.transform.SetParent(ring, false);
        ringGlow.sprite = RoundedSprites.Circle();
        ringGlow.sortingOrder = -1;
    }

    private void LateUpdate()
    {
        bool waiting = tennis != null && tennis.IsWaitingForServe && (showAgainstAI || tennis.IsVersus);
        int server = waiting ? tennis.ServerIndex : -1;
        Transform root = waiting ? tennis.PlayerRootOf(server) : null;
        if (root == null)
        {
            SetVisible(false);
            shownServer = -1;
            return;
        }
        if (server != shownServer)
        {
            shownServer = server;
            shownFor = 0f;
            Color color = tennis.IsVersus ? PlayerRoster.ColorOf(server) : new Color(0.78f, 0.93f, 0.17f, 1f);
            arrow.color = color;
            text.color = color;
            ringRenderer.color = color;
            ringGlow.color = new Color(color.r, color.g, color.b, 0.22f);
            PlayerRig rig = root.GetComponent<PlayerRig>();
            billboard.hiddenFrom = rig != null ? rig.OwnCamera : null;
            billboard.hideWhen = rig != null ? () => rig.FirstPersonView : null;
        }
        SetVisible(true);
        shownFor += Time.deltaTime;

        PlayerRig owner = root.GetComponent<PlayerRig>();
        Vector3 head = owner != null && owner.OwnCamera != null ? owner.OwnCamera.transform.position : root.position + Vector3.up * 1.6f;
        marker.position = head + Vector3.up * heightAboveHead;
        // Drops in, then bobs.
        float drop = 1f - Mathf.Clamp01(shownFor / 0.3f);
        bob.localPosition = new Vector3(0f, Mathf.Abs(Mathf.Sin(shownFor * 5f)) * 0.35f + drop * drop * 2.5f, 0f);
        float squash = 1f + Mathf.Sin(shownFor * 10f) * 0.06f;
        bob.localScale = new Vector3(squash, 2f - squash, 1f);

        if (ringDiameter > 0f)
        {
            Vector3 feet = new Vector3(head.x, tennis.BallGroundY + 0.02f, head.z);
            float radius = tennis.Ball != null ? 0.5f * tennis.Ball.lossyScale.y : 0f;
            feet.y -= radius;
            ring.position = feet;
            float pulse = 1f + Mathf.Sin(shownFor * 6f) * 0.08f;
            float grow = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(shownFor / 0.25f));
            ringRenderer.transform.localScale = Vector3.one * (ringDiameter * pulse * grow);
            ringGlow.transform.localScale = Vector3.one * (ringDiameter * 0.95f * grow);
        }
    }

    private void SetVisible(bool visible)
    {
        if (marker != null && marker.gameObject.activeSelf != visible) marker.gameObject.SetActive(visible);
        bool ringVisible = visible && ringDiameter > 0f;
        if (ring != null && ring.gameObject.activeSelf != ringVisible) ring.gameObject.SetActive(ringVisible);
    }
}
