using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Turns this object to face each camera right before that camera renders, so world-space text and icons
/// read straight in every split-screen view and in third person. It can also grow with distance (so it
/// stays readable across the court) and hide from one camera (e.g. a marker over the player's own head
/// in their own first-person view).
/// </summary>
[DisallowMultipleComponent]
public sealed class WorldBillboard : MonoBehaviour
{
    [Tooltip("Size at Reference Distance or closer.")]
    public float baseScale = 1f;
    [Tooltip("Grows past this distance (meters) so it keeps its size on screen. 0 = never grows.")]
    [Min(0f)] public float referenceDistance = 7f;
    [Tooltip("Never grows more than this many times.")]
    [Min(1f)] public float maxGrowth = 2.5f;
    [Tooltip("Not drawn by this camera (optional).")]
    public Camera hiddenFrom;
    [Tooltip("Only hidden from that camera while this is true (e.g. the player is in first person).")]
    public System.Func<bool> hideWhen;

    private static readonly List<WorldBillboard> all = new List<WorldBillboard>();
    private Renderer[] renderers;

    private void OnEnable()
    {
        renderers = GetComponentsInChildren<Renderer>(true);
        if (!all.Contains(this)) all.Add(this);
    }

    private void OnDisable() => all.Remove(this);

    /// <summary>Call after adding or removing renderers under it.</summary>
    public void RefreshRenderers() => renderers = GetComponentsInChildren<Renderer>(true);

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Hook()
    {
        all.Clear();
        Camera.onPreCull -= FaceCamera;
        Camera.onPreCull += FaceCamera;
    }

    private static void FaceCamera(Camera camera)
    {
        if (camera == null || all.Count == 0) return;
        // The view's real pose (third person moves it with a custom view matrix, not the transform).
        Matrix4x4 toWorld = camera.cameraToWorldMatrix;
        Vector3 eye = toWorld.GetColumn(3);
        Vector3 forward = toWorld.MultiplyVector(Vector3.back);
        Vector3 up = toWorld.MultiplyVector(Vector3.up);
        if (forward.sqrMagnitude < 1e-6f) return;
        Quaternion facing = Quaternion.LookRotation(forward, up);
        for (int i = all.Count - 1; i >= 0; i--)
        {
            WorldBillboard billboard = all[i];
            if (billboard == null) { all.RemoveAt(i); continue; }
            Transform t = billboard.transform;
            t.rotation = facing;
            float growth = 1f;
            if (billboard.referenceDistance > 0f)
                growth = Mathf.Clamp(Vector3.Distance(eye, t.position) / billboard.referenceDistance, 1f, billboard.maxGrowth);
            t.localScale = Vector3.one * (billboard.baseScale * growth);
            bool hide = billboard.hiddenFrom != null && billboard.hiddenFrom == camera &&
                        (billboard.hideWhen == null || billboard.hideWhen());
            if (billboard.renderers != null)
                foreach (Renderer renderer in billboard.renderers)
                    if (renderer != null) renderer.forceRenderingOff = hide;
        }
    }
}
