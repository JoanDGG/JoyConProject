using UnityEngine;

/// <summary>
/// Shrinks a full-screen panel to the screen's safe area, so phone notches, rounded corners and
/// home bars never cover text or buttons. Put it on a panel stretched to its parent (anchors 0..1);
/// on screens without a cutout (PCs, most TVs) it does nothing.
/// </summary>
[ExecuteAlways]
[RequireComponent(typeof(RectTransform))]
public sealed class SafeAreaPanel : MonoBehaviour
{
    [Tooltip("Extra margin inside the safe area, as a fraction of the screen (0.02 = 2%).")]
    [SerializeField, Range(0f, 0.1f)] private float extraMargin;

    private RectTransform rect;
    private Rect lastSafeArea;
    private Vector2Int lastScreen;
    private float lastMargin = -1f;

    private void OnEnable()
    {
        rect = (RectTransform)transform;
        lastMargin = -1f;
        Refresh();
    }

    private void Update() => Refresh();

    private void Refresh()
    {
        Rect safe = Screen.safeArea;
        var screen = new Vector2Int(Screen.width, Screen.height);
        if (safe == lastSafeArea && screen == lastScreen && Mathf.Approximately(extraMargin, lastMargin)) return;
        lastSafeArea = safe;
        lastScreen = screen;
        lastMargin = extraMargin;
        if (screen.x <= 0 || screen.y <= 0) return;

        Vector2 min = new Vector2(safe.xMin / screen.x, safe.yMin / screen.y);
        Vector2 max = new Vector2(safe.xMax / screen.x, safe.yMax / screen.y);
        min += Vector2.one * extraMargin;
        max -= Vector2.one * extraMargin;
        rect.anchorMin = min;
        rect.anchorMax = max;
        rect.offsetMin = rect.offsetMax = Vector2.zero;
    }
}
