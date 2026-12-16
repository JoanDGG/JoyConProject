using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Something the players must always see, e.g. the ball. While a player's own character stands between
/// their third-person camera and it, the character turns see-through in that player's view
/// (<see cref="PlayerCameraView"/>). Only counts while one of its renderers is showing.
/// </summary>
[DisallowMultipleComponent]
public sealed class SeeThroughTarget : MonoBehaviour
{
    [Tooltip("Its radius (meters): the character turns see-through when it hides any part of it.")]
    [Min(0f)] public float radius = 0.1f;

    private static readonly List<SeeThroughTarget> all = new List<SeeThroughTarget>();
    private Renderer[] renderers;

    /// <summary>Every enabled target.</summary>
    public static IReadOnlyList<SeeThroughTarget> All => all;

    /// <summary>Whether it is on screen now (a renderer showing, or it has none).</summary>
    public bool IsShowing
    {
        get
        {
            if (renderers == null || renderers.Length == 0) return true;
            foreach (Renderer renderer in renderers)
                if (renderer != null && renderer.enabled && renderer.gameObject.activeInHierarchy) return true;
            return false;
        }
    }

    private void OnEnable()
    {
        renderers = GetComponentsInChildren<Renderer>(true);
        if (!all.Contains(this)) all.Add(this);
    }

    private void OnDisable() => all.Remove(this);

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() => all.Clear();
}
