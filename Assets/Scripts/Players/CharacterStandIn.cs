using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Shows a character in place of an object that stands for a person, such as the tennis AI opponent's
/// capsule. The capsule keeps moving and playing (it just isn't drawn), and the character follows it:
/// it strafes as it moves, watches <see cref="LookAt"/> (e.g. the ball) and holds the theme's controller
/// model (e.g. the client's phone) in its right hand. The game drives the arm with <see cref="WindUp"/>
/// and <see cref="Swing"/>. The character comes from Resources/PlayerCharacters
/// (<see cref="PlayerCharacters"/>) unless one is set here.
/// </summary>
[DisallowMultipleComponent]
public class CharacterStandIn : ThemeTarget
{
    /// <summary>Added to this object's name for the character's.</summary>
    public const string CharacterSuffix = " (Character)";
    private const string HeldItemName = "Held Item";

    [Tooltip("Character to show. Empty = the PlayerCharacters character at Character Index.")]
    [SerializeField] private GameObject characterOverride;
    [Tooltip("Which PlayerCharacters character to show (0 = player 1's). One the players don't use looks different.")]
    [SerializeField, Min(0)] private int characterIndex = 1;
    [Tooltip("Shirt to wear. Empty = the PlayerCharacters shirt at Character Index (its number as that player's).")]
    [SerializeField] private ShirtDesign shirtOverride;
    [Tooltip("Stop drawing this object's own renderers (e.g. the capsule) while the character shows.")]
    [SerializeField] private bool hideStandIn = true;
    [Tooltip("What the character looks at (e.g. the ball). Empty = where this object faces.")]
    [SerializeField] private Transform lookAt;

    [Header("Held item (right hand)")]
    [SerializeField] private bool holdInRightHand = true;
    [Tooltip("Theme model the hand holds: the players' controller model (e.g. the client's phone). If the theme has " +
             "none, the hand is closed around nothing.")]
    [SerializeField] private string heldModelKey = "Hands/Model";
    [Tooltip("Length of the held model, in meters.")]
    [SerializeField, Min(0.01f)] private float heldModelLength = 0.2f;
    [Tooltip("Where the held item rests, in meters from the character's feet: x right, y up, z forward.")]
    [SerializeField] private Vector3 restPosition = new Vector3(0.32f, 0.95f, 0.35f);
    [Tooltip("How the held item rests (degrees). At zero it points up, its face toward the character.")]
    [SerializeField] private Vector3 restRotation = new Vector3(25f, 0f, -15f);
    [Tooltip("Optional: moved to the held item's head when the character appears, so the game hits from where the " +
             "item is (e.g. the tennis opponent's racket point).")]
    [SerializeField] private Transform contactPoint;

    [Header("Swing")]
    [Tooltip("What the arm swings around, in meters from the feet (about the right shoulder).")]
    [SerializeField] private Vector3 swingPivot = new Vector3(0.18f, 1.3f, 0f);
    [Tooltip("How far back the item goes at full wind-up (degrees around the pivot).")]
    [SerializeField] private float windUpAngle = 70f;
    [Tooltip("How far across the body the swing follows through (degrees).")]
    [SerializeField] private float followThroughAngle = 80f;
    [Tooltip("Seconds of a swing, from the hit back to rest.")]
    [SerializeField, Min(0.05f)] private float swingTime = 0.45f;

    private PlayerCharacterDriver character;
    private Transform heldItem;
    private GameObject heldModel;
    private GameObject heldModelPrefab;
    private bool heldModelKnown;
    private readonly List<Renderer> hiddenRenderers = new List<Renderer>();
    private float angle;
    private float swingFrom;
    private float swingClock = -1f;

    /// <summary>The character shown, or null (no character available).</summary>
    public PlayerCharacterDriver Character => character;
    /// <summary>What the right hand holds (moves with the swing), or null.</summary>
    public Transform HeldItem => heldItem;
    /// <summary>What the character looks at.</summary>
    public Transform LookAt => lookAt;
    /// <summary>0 = held at rest, 1 = fully wound up for a swing. Ignored while swinging.</summary>
    public float WindUp { get; set; }

    public override bool PreviewInEditMode => false;

    /// <summary>Makes the character look at <paramref name="target"/> (null = where this object faces).</summary>
    public void SetLookAt(Transform target)
    {
        lookAt = target;
        if (character != null) character.SetLookAt(target);
    }

    /// <summary>
    /// Dresses the character in <paramref name="design"/> (null = the PlayerCharacters shirt at Character Index,
    /// or the character's own shirt if there are none).
    /// </summary>
    public void SetShirt(ShirtDesign design)
    {
        shirtOverride = design;
        if (character == null) return;
        PlayerCharacters settings = PlayerCharacters.Active;
        ShirtDesign shirt = design != null ? design : settings != null ? settings.ShirtAt(characterIndex) : null;
        CharacterShirt.Dress(character.gameObject, shirt, characterIndex);
    }

    /// <summary>Swings the held item through, from where it is now, and back to rest.</summary>
    public void Swing()
    {
        swingFrom = angle;
        swingClock = 0f;
    }

    protected override void Awake()
    {
        if (Application.isPlaying) Spawn();
        base.Awake();
    }

    private void Spawn()
    {
        GameObject prefab = characterOverride;
        if (prefab == null && PlayerCharacters.Active != null) prefab = PlayerCharacters.Active.CharacterFor(characterIndex);
        if (prefab == null) return;

        Transform parent = transform.parent;
        character = PlayerAvatar.SpawnCharacter(prefab, parent, name + CharacterSuffix, characterOverride == null, null,
            driver =>
            {
                if (holdInRightHand)
                {
                    heldItem = new GameObject(HeldItemName).transform;
                    heldItem.SetParent(driver.transform, false);
                    PoseHeldItem();
                }
                driver.SetupStandIn(transform, null, heldItem, lookAt);
            });
        if (character == null) return;

        if (hideStandIn)
            foreach (Renderer part in GetComponentsInChildren<Renderer>(true))
                if (part.enabled)
                {
                    part.enabled = false;
                    hiddenRenderers.Add(part);
                }
        BuildHeldModel();
        PlaceContactPoint();
        SetShirt(shirtOverride);
        character.gameObject.SetActive(isActiveAndEnabled);
    }

    protected override void OnEnable()
    {
        base.OnEnable();
        if (character != null) character.gameObject.SetActive(true);
    }

    protected override void OnDisable()
    {
        base.OnDisable();
        // E.g. the tennis opponent stepping aside for player 2: the character goes with it.
        if (character != null) character.gameObject.SetActive(false);
    }

    private void OnDestroy()
    {
        if (character != null) Destroy(character.gameObject);
        foreach (Renderer part in hiddenRenderers)
            if (part != null) part.enabled = true;
    }

    private void Update()
    {
        if (heldItem == null) return;
        if (swingClock >= 0f)
        {
            swingClock += Time.deltaTime;
            float t = swingClock / swingTime;
            const float hitShare = 0.35f; // Quick through the ball, then slowly back.
            if (t < hitShare) angle = Mathf.Lerp(swingFrom, -followThroughAngle, 1f - Mathf.Pow(1f - t / hitShare, 2f));
            else if (t < 1f) angle = Mathf.Lerp(-followThroughAngle, 0f, Mathf.SmoothStep(0f, 1f, (t - hitShare) / (1f - hitShare)));
            else
            {
                angle = 0f;
                swingClock = -1f;
            }
        }
        else angle = Mathf.MoveTowards(angle, windUpAngle * Mathf.Clamp01(WindUp), windUpAngle * 3f * Time.deltaTime);
        PoseHeldItem();
    }

    /// <summary>Rest pose turned by the swing angle around the pivot (positive = back, negative = across).</summary>
    private void PoseHeldItem()
    {
        if (heldItem == null) return;
        Quaternion turn = Quaternion.AngleAxis(angle, Vector3.up);
        heldItem.localPosition = swingPivot + turn * (restPosition - swingPivot);
        heldItem.localRotation = turn * Quaternion.Euler(restRotation);
    }

    /// <summary>Puts the contact point where the held item's head is at rest, on this object.</summary>
    private void PlaceContactPoint()
    {
        if (contactPoint == null || heldItem == null) return;
        Vector3 forward = Vector3.ProjectOnPlane(transform.forward, Vector3.up);
        if (forward.sqrMagnitude < 0.0001f) return;
        Quaternion facing = Quaternion.LookRotation(forward.normalized, Vector3.up);
        Vector3 feet = transform.position;
        foreach (Renderer part in GetComponentsInChildren<Renderer>(true))
            feet.y = Mathf.Min(feet.y, BottomOf(part));
        Vector3 head = restPosition + Quaternion.Euler(restRotation) * new Vector3(0f, heldModelLength * 0.75f, 0f);
        contactPoint.position = feet + facing * head;
    }

    private static float BottomOf(Renderer part)
    {
        Bounds local = part.localBounds;
        float bottom = float.MaxValue;
        for (int corner = 0; corner < 8; corner++)
        {
            Vector3 point = local.center + Vector3.Scale(local.extents, new Vector3(
                (corner & 1) == 0 ? -1f : 1f, (corner & 2) == 0 ? -1f : 1f, (corner & 4) == 0 ? -1f : 1f));
            bottom = Mathf.Min(bottom, part.transform.TransformPoint(point).y);
        }
        return bottom;
    }

    // ---- Theme: the held model --------------------------------------------------------------------

    public override void Apply(GameTheme theme)
    {
        if (!Application.isPlaying || theme == null) return;
        heldModelKnown = true;
        GameObject themeModel = !string.IsNullOrEmpty(heldModelKey) && theme.TryGetModel(heldModelKey, out GameObject prefab)
            ? prefab : null;
        // The default device (Player Characters > Held Devices), else the theme's model.
        heldModelPrefab = themeModel != null ? HeldDevices.ModelFor(-1, themeModel) : null;
        BuildHeldModel();
    }

    public override IEnumerable<(ThemeKind kind, string key)> UsedKeys()
    {
        if (!string.IsNullOrEmpty(heldModelKey)) yield return (ThemeKind.Model, heldModelKey);
    }

    /// <summary>The theme's model in the hand: 1 unit long, top +Y, screen +Z (turned to face the character).</summary>
    private void BuildHeldModel()
    {
        if (heldItem == null) return;
        if (!heldModelKnown && GameTheme.Active != null)
        {
            Apply(GameTheme.Active);
            return;
        }
        if (heldModel != null) Destroy(heldModel);
        heldModel = null;
        if (heldModelPrefab == null) return;
        heldModel = Instantiate(heldModelPrefab, heldItem, false);
        HeldDevices.Paint(heldModel, -1);
        heldModel.name = heldModelPrefab.name;
        heldModel.transform.localPosition = new Vector3(0f, heldModelLength * 0.5f - 0.02f, 0f);
        heldModel.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
        heldModel.transform.localScale = Vector3.one * heldModelLength;
        foreach (Collider collider in heldModel.GetComponentsInChildren<Collider>(true)) collider.enabled = false;
    }
}
