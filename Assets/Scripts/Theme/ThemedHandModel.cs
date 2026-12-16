using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Swaps what a controller looks like in the player's hand (the Joy-Con built from primitives) for
/// the theme's model, e.g. a sponsor's phone. Put it on the controller object (the one that moves,
/// e.g. "JoyConRight (Racket Hand)"). The model takes the controller body's place: same center,
/// its top toward <see cref="topMarker"/>, its front (screen) toward <see cref="faceMarker"/> and
/// as long as the body × <see cref="lengthScale"/>. Gameplay doesn't change: the racket still hits
/// from the same contact point.
/// <para>
/// Model convention: the prefab's top points to +Y, its front (screen) to +Z, it is centered on its
/// origin and 1 unit long. Tools > Theme > Brand Kit prepares phones like that automatically.
/// </para>
/// Applies in Play mode only; a theme without the key keeps the controller as it is.
/// </summary>
[DisallowMultipleComponent]
public sealed class ThemedHandModel : ThemeTarget
{
    private const string SpawnedSuffix = " (theme)";

    [ThemeKey(ThemeKind.Model)] public string modelKey = "Hands/Model";
    [Tooltip("The controller's main body: the model takes its place, size and direction.")]
    public Renderer fitTo;
    [Tooltip("A part on the controller's face (e.g. a button): the model's front faces the same way.")]
    public Transform faceMarker;
    [Tooltip("A part toward the controller's top: the model's top points that way.")]
    public Transform topMarker;
    [Tooltip("Or a part toward the controller's bottom (e.g. the arm holding it): the model's top points away from it.")]
    public Transform bottomMarker;
    [Tooltip("Model length ÷ controller body length.")]
    [Min(0.1f)] public float lengthScale = 1.15f;
    [Tooltip("Extra offset, in model lengths (x = across, y = along, z = out of the front).")]
    public Vector3 offset;
    [Tooltip("Extra turn around the model's length, in degrees.")]
    public float roll;
    [Tooltip("Turn the front the other way (e.g. the screen toward the player instead of away).")]
    public bool flipFront;
    [Tooltip("The controller's own parts, hidden while the model is shown.")]
    public Renderer[] hide = new Renderer[0];

    private readonly List<Renderer> hidden = new List<Renderer>();

    public override bool PreviewInEditMode => false;

    /// <summary>The model shown now, or null (no theme model).</summary>
    public GameObject Model { get; private set; }

    public override void Apply(GameTheme theme)
    {
        if (!Application.isPlaying || theme == null) return;
        RemoveModels();
        theme.TryGetModel(modelKey, out GameObject themeModel);
        // The player's own device (Player Characters > Held Devices), else the theme's.
        PlayerRig owner = GetComponentInParent<PlayerRig>();
        int playerIndex = owner != null ? owner.PlayerIndex : -1;
        GameObject prefab = HeldDevices.ModelFor(playerIndex, themeModel);
        bool replace = fitTo != null && prefab != null;
        if (replace)
        {
            Model = Instantiate(prefab, transform, false);
            Model.name = prefab.name + SpawnedSuffix;
            SetLayer(Model.transform, fitTo.gameObject.layer);
            Fit(Model.transform);
            HeldDevices.Paint(Model, playerIndex);
        }
        SetHidden(replace);
        // A hand not in use hides everything in it, the new model included.
        PlayerRig rig = GetComponentInParent<PlayerRig>();
        if (rig != null) rig.RefreshHandVisibility();
    }

    public override IEnumerable<(ThemeKind kind, string key)> UsedKeys()
    {
        if (!string.IsNullOrEmpty(modelKey)) yield return (ThemeKind.Model, modelKey);
    }

    /// <summary>Places a model (convention above) over the controller body.</summary>
    public void Fit(Transform model)
    {
        if (model == null || fitTo == null) return;
        MeshFilter filter = fitTo.GetComponent<MeshFilter>();
        Bounds bounds = filter != null && filter.sharedMesh != null ? filter.sharedMesh.bounds : new Bounds(Vector3.zero, Vector3.one);

        // The body's three axes, measured in this object's space (its parents may scale unevenly).
        Matrix4x4 toHere = transform.worldToLocalMatrix * fitTo.transform.localToWorldMatrix;
        Vector3 center = toHere.MultiplyPoint3x4(bounds.center);
        Vector3[] axes =
        {
            toHere.MultiplyVector(new Vector3(bounds.size.x, 0f, 0f)),
            toHere.MultiplyVector(new Vector3(0f, bounds.size.y, 0f)),
            toHere.MultiplyVector(new Vector3(0f, 0f, bounds.size.z)),
        };
        int longest = 0, thinnest = 0;
        for (int i = 1; i < 3; i++)
        {
            if (axes[i].sqrMagnitude > axes[longest].sqrMagnitude) longest = i;
            if (axes[i].sqrMagnitude < axes[thinnest].sqrMagnitude) thinnest = i;
        }
        if (thinnest == longest) thinnest = (longest + 1) % 3;
        float length = axes[longest].magnitude;
        Vector3 up = axes[longest].normalized;
        Vector3 front = axes[thinnest].normalized;
        if (topMarker != null && Vector3.Dot(transform.InverseTransformPoint(topMarker.position) - center, up) < 0f) up = -up;
        else if (topMarker == null && bottomMarker != null &&
                 Vector3.Dot(transform.InverseTransformPoint(bottomMarker.position) - center, up) > 0f) up = -up;
        if (faceMarker != null && Vector3.Dot(transform.InverseTransformPoint(faceMarker.position) - center, front) < 0f) front = -front;
        if (flipFront) front = -front;
        front = Vector3.ProjectOnPlane(front, up);
        if (front.sqrMagnitude < 1e-6f) front = Vector3.Cross(up, Vector3.right);

        Quaternion rotation = Quaternion.LookRotation(front.normalized, up) * Quaternion.Euler(0f, 0f, roll);
        float size = Mathf.Max(0.0001f, length * lengthScale);
        model.localRotation = rotation;
        model.localScale = Vector3.one * size;
        model.localPosition = center + rotation * (offset * size);
    }

    /// <summary>Whether this renderer is one of the controller's parts hidden behind the model.</summary>
    public bool IsHiding(Renderer part) => hidden.Contains(part);

    private void SetHidden(bool hide)
    {
        if (hide)
        {
            hidden.Clear();
            foreach (Renderer part in this.hide)
                if (part != null)
                {
                    part.enabled = false;
                    hidden.Add(part);
                }
            return;
        }
        foreach (Renderer part in hidden)
            if (part != null) part.enabled = true;
        hidden.Clear();
    }

    // A copied rig (player 2 and up) arrives with player 1's model already inside: replace it.
    private void RemoveModels()
    {
        for (int i = transform.childCount - 1; i >= 0; i--)
        {
            Transform child = transform.GetChild(i);
            if (child.name.EndsWith(SpawnedSuffix)) Destroy(child.gameObject);
        }
        Model = null;
        SetHidden(false);
        // A copy also arrives with the parts already hidden.
        if (fitTo != null) fitTo.enabled = true;
        foreach (Renderer part in hide)
            if (part != null) part.enabled = true;
    }

    private static void SetLayer(Transform root, int layer)
    {
        root.gameObject.layer = layer;
        for (int i = 0; i < root.childCount; i++) SetLayer(root.GetChild(i), layer);
    }
}
