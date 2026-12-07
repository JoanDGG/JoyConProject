using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Makes a Canvas work on any screen shape: 16:9, 21:9, 4:3, phones and tablets in portrait.
///
/// 1. Drives the CanvasScaler: "Expand" mode with a landscape reference (1920x1080) or a
///    portrait one (1080x1920), so the canvas is always at least that big on both axes and
///    nothing authored inside that area is ever cut off.
/// 2. Keeps a landscape and a portrait layout (anchors, pivot, position, size, scale) for each
///    listed RectTransform and applies the one that matches the screen.
///
/// Editing: switch the Game view between a landscape and a portrait resolution and move things
/// as usual. In edit mode, the layout you leave is saved for that orientation before the other
/// one is applied, so each orientation remembers its own edits. Rects not in the list are shared
/// by both orientations (use anchors/stretching for those).
/// </summary>
[ExecuteAlways]
[DisallowMultipleComponent]
[RequireComponent(typeof(CanvasScaler))]
public sealed class ResponsiveCanvas : MonoBehaviour
{
    public enum Orientation { Landscape, Portrait }
    public enum PreviewMode { Auto, Landscape, Portrait }

    [Serializable]
    public struct RectLayout
    {
        public Vector2 anchorMin;
        public Vector2 anchorMax;
        public Vector2 pivot;
        public Vector2 anchoredPosition;
        public Vector2 sizeDelta;
        public Vector3 localScale;

        public static RectLayout Capture(RectTransform rect) => new RectLayout
        {
            anchorMin = rect.anchorMin,
            anchorMax = rect.anchorMax,
            pivot = rect.pivot,
            anchoredPosition = rect.anchoredPosition,
            sizeDelta = rect.sizeDelta,
            localScale = rect.localScale,
        };

        public void ApplyTo(RectTransform rect)
        {
            rect.anchorMin = anchorMin;
            rect.anchorMax = anchorMax;
            rect.pivot = pivot;
            rect.anchoredPosition = anchoredPosition;
            rect.sizeDelta = sizeDelta;
            rect.localScale = localScale == Vector3.zero ? Vector3.one : localScale;
        }
    }

    [Serializable]
    public sealed class Entry
    {
        public RectTransform target;
        public RectLayout landscape;
        [Tooltip("Off: this rect uses its landscape layout in portrait too.")]
        public bool hasPortrait;
        public RectLayout portrait;
    }

    [Header("Scaling")]
    [SerializeField] private Vector2 landscapeReference = new Vector2(1920f, 1080f);
    [SerializeField] private Vector2 portraitReference = new Vector2(1080f, 1920f);
    [Tooltip("Screens narrower than this aspect (width / height) use the portrait layout. 1 = square.")]
    [SerializeField, Range(0.5f, 1.5f)] private float portraitBelowAspect = 1f;

    [Header("Layouts")]
    [Tooltip("Force an orientation to preview or edit it in any Game view size.")]
    [SerializeField] private PreviewMode preview = PreviewMode.Auto;
    [SerializeField] private List<Entry> entries = new List<Entry>();

    /// <summary>A canvas switched orientation (also raised once at start). Rects are already moved.</summary>
    public static event Action<ResponsiveCanvas, Orientation> LayoutChanged;

    private CanvasScaler scaler;
    private bool hasApplied;
    private Orientation applied;

    public Orientation Current => applied;
    public IReadOnlyList<Entry> Entries => entries;

    /// <summary>The orientation the current screen (or preview setting) calls for.</summary>
    public Orientation Wanted
    {
        get
        {
            if (preview == PreviewMode.Landscape) return Orientation.Landscape;
            if (preview == PreviewMode.Portrait) return Orientation.Portrait;
            // The root canvas rect always has the screen's (or Game view's) shape, also in edit
            // mode, where Screen.width can report the size of whichever Editor window repainted last.
            Rect area = ((RectTransform)transform).rect;
            if (area.width <= 0f || area.height <= 0f) return hasApplied ? applied : Orientation.Landscape;
            return area.width / area.height < portraitBelowAspect ? Orientation.Portrait : Orientation.Landscape;
        }
    }

    private void OnEnable()
    {
        scaler = GetComponent<CanvasScaler>();
        hasApplied = false;
        Refresh();
    }

    private void Update() => Refresh();

    /// <summary>Applies the wanted orientation if it changed.</summary>
    public void Refresh(bool force = false)
    {
        Orientation wanted = Wanted;
        if (!force && hasApplied && wanted == applied) return;

        // In the Editor, keep the edits made to the orientation we are leaving.
        if (!Application.isPlaying && hasApplied && wanted != applied)
        {
            CaptureInto(applied);
#if UNITY_EDITOR
            UnityEditor.EditorUtility.SetDirty(this);
            if (UnityEditor.PrefabUtility.IsPartOfPrefabInstance(this))
                UnityEditor.PrefabUtility.RecordPrefabInstancePropertyModifications(this);
#endif
        }

        Apply(wanted);
    }

    private void Apply(Orientation orientation)
    {
        if (scaler == null) scaler = GetComponent<CanvasScaler>();
        if (scaler != null)
        {
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            scaler.referenceResolution = orientation == Orientation.Portrait ? portraitReference : landscapeReference;
        }

        foreach (Entry entry in entries)
        {
            if (entry?.target == null) continue;
            RectLayout layout = orientation == Orientation.Portrait && entry.hasPortrait ? entry.portrait : entry.landscape;
            layout.ApplyTo(entry.target);
        }

        applied = orientation;
        hasApplied = true;
        LayoutChanged?.Invoke(this, orientation);
    }

    /// <summary>Stores every listed rect's current layout as this orientation's layout.</summary>
    public void CaptureInto(Orientation orientation)
    {
        foreach (Entry entry in entries)
        {
            if (entry?.target == null) continue;
            RectLayout layout = RectLayout.Capture(entry.target);
            if (orientation == Orientation.Portrait)
            {
                entry.portrait = layout;
                entry.hasPortrait = true;
            }
            else entry.landscape = layout;
        }
    }

    /// <summary>Adds a rect, using its current layout for both orientations until edited.</summary>
    public bool Add(RectTransform rect)
    {
        if (rect == null || entries.Exists(e => e.target == rect)) return false;
        RectLayout layout = RectLayout.Capture(rect);
        entries.Add(new Entry { target = rect, landscape = layout, portrait = layout, hasPortrait = false });
        return true;
    }

    public void SetPreview(PreviewMode mode)
    {
        preview = mode;
        Refresh();
    }
}
