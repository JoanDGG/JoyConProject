using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Building blocks for turning a one-player first-person rig into several players: copy the First
/// Person Player for players 2 and up, give each player a body the others can see, and color their
/// controllers. <see cref="MinigameStartMenu"/> uses them for its "1 or 2 players" option; call them
/// yourself for a custom setup.
/// </summary>
public static class PlayerRigBuilder
{
    /// <summary>Name of the controller shell mesh in each hand of the First Person Player (takes the player color).</summary>
    public const string ControllerBodyName = "Body";
    /// <summary>Name of the body object <see cref="CreateBody"/> adds under a player's root.</summary>
    public const string PlayerBodyName = "Player Body";

    /// <summary>The <see cref="PlayerRig"/> on <paramref name="root"/>, added if missing, with its own camera set.</summary>
    public static PlayerRig EnsureRig(Transform root)
    {
        if (root == null) return null;
        PlayerRig rig = root.GetComponent<PlayerRig>();
        if (rig == null) rig = root.gameObject.AddComponent<PlayerRig>();
        if (rig.OwnCamera == null) rig.SetOwnCamera(root.GetComponentInChildren<Camera>(true));
        return rig;
    }

    /// <summary>
    /// A copy of a player's rig (e.g. the First Person Player) for another player: same parent, its own
    /// camera (untagged, so <c>Camera.main</c> stays player 1's), no second AudioListener, and its
    /// controllers and body in its player color.
    /// </summary>
    public static PlayerRig CopyRig(Transform root)
    {
        if (root == null) return null;
        GameObject copy = Object.Instantiate(root.gameObject, root.parent);
        copy.name = root.name;
        foreach (AudioListener listener in copy.GetComponentsInChildren<AudioListener>(true))
            Object.Destroy(listener);
        Camera camera = copy.GetComponentInChildren<Camera>(true);
        if (camera != null && camera.CompareTag("MainCamera")) camera.tag = "Untagged";
        PlayerRig rig = copy.GetComponent<PlayerRig>();
        if (rig == null) rig = copy.AddComponent<PlayerRig>();
        rig.SetOwnCamera(camera);
        rig.SetColorRenderers(ColorRenderers(copy.transform));
        return rig;
    }

    /// <summary>What takes a player's color: the controller shell of every hand and the player's body.</summary>
    public static Renderer[] ColorRenderers(Transform root)
    {
        var renderers = new List<Renderer>();
        if (root == null) return renderers.ToArray();
        foreach (JoyConCylinderMover hand in root.GetComponentsInChildren<JoyConCylinderMover>(true))
            foreach (Renderer renderer in hand.GetComponentsInChildren<Renderer>(true))
                if (renderer.name == ControllerBodyName) renderers.Add(renderer);
        Transform body = root.Find(PlayerBodyName);
        if (body != null && body.TryGetComponent(out Renderer bodyRenderer)) renderers.Add(bodyRenderer);
        return renderers.ToArray();
    }

    /// <summary>
    /// Colors a player's controllers and body in their player color, or (<paramref name="tinted"/> false)
    /// gives them back their own materials, e.g. player 1's red and blue Joy-Cons when playing alone.
    /// </summary>
    public static void SetTinted(PlayerRig rig, bool tinted)
    {
        if (rig == null) return;
        Renderer[] renderers = ColorRenderers(rig.transform);
        if (tinted)
        {
            rig.SetColorRenderers(renderers);
            return;
        }
        rig.SetColorRenderers();
        foreach (Renderer renderer in renderers) renderer.SetPropertyBlock(null);
    }

    /// <summary>
    /// A body under the player's camera so the other players see where they are (the player's own
    /// camera only shows its shadow: <see cref="PlayerRig.SetHiddenFromOwnCamera"/>). It copies
    /// <paramref name="template"/>'s mesh, materials, size and height (e.g. an AI opponent) or, without
    /// one, is a 1.8 m capsule standing on the rig's ground. Returns the existing body if there is one.
    /// </summary>
    public static Renderer CreateBody(Transform root, Camera view, Transform template = null)
    {
        if (root == null) return null;
        Transform existing = root.Find(PlayerBodyName);
        if (existing != null) return existing.GetComponent<Renderer>();

        MeshFilter templateMesh = template != null ? template.GetComponent<MeshFilter>() : null;
        Renderer templateRenderer = template != null ? template.GetComponent<Renderer>() : null;
        bool copyTemplate = templateMesh != null && templateRenderer != null;
        GameObject body;
        if (copyTemplate)
        {
            body = new GameObject(PlayerBodyName);
            body.AddComponent<MeshFilter>().sharedMesh = templateMesh.sharedMesh;
            body.AddComponent<MeshRenderer>().sharedMaterials = templateRenderer.sharedMaterials;
        }
        else
        {
            body = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            body.name = PlayerBodyName;
            Object.Destroy(body.GetComponent<Collider>());
        }

        Transform bodyTransform = body.transform;
        bodyTransform.SetParent(root, false);
        Vector3 size = copyTemplate ? template.lossyScale : new Vector3(0.75f, 0.9f, 0.55f);
        float centerHeight = copyTemplate ? template.position.y : root.position.y + 0.9f;
        Vector3 standing = view != null ? view.transform.position : root.position;
        bodyTransform.SetPositionAndRotation(new Vector3(standing.x, centerHeight, standing.z), root.rotation);
        Vector3 parentScale = root.lossyScale;
        bodyTransform.localScale = new Vector3(
            size.x / Mathf.Max(0.0001f, parentScale.x),
            size.y / Mathf.Max(0.0001f, parentScale.y),
            size.z / Mathf.Max(0.0001f, parentScale.z));
        return body.GetComponent<Renderer>();
    }

    /// <summary>
    /// A player's stick with a dead zone: 0 inside it, then rescaled from 0 to 1 so movement starts
    /// smoothly. Safe with disconnected controllers and bad readings (returns zero).
    /// </summary>
    public static Vector2 StickWithDeadzone(MotionDevice device, float deadzone = 0.2f)
    {
        if (device == null || !device.IsConnected || !device.HasPrimaryStick) return Vector2.zero;
        Vector2 stick = device.PrimaryStick;
        float magnitude = stick.magnitude;
        if (!float.IsFinite(magnitude) || magnitude <= deadzone) return Vector2.zero;
        float scaled = Mathf.InverseLerp(deadzone, 1f, Mathf.Min(1f, magnitude));
        return stick / magnitude * scaled;
    }
}
