using System.Collections;
using UnityEngine;

/// <summary>
/// Fades a UI panel in and out instead of hard-cutting it. Added on demand by <see cref="SetVisible"/>;
/// runs on unscaled time so panels still animate while the game is paused.
/// </summary>
[DisallowMultipleComponent]
public sealed class UIPanelFader : MonoBehaviour
{
    [SerializeField, Min(0f)] private float fadeInDuration = 0.25f;
    [SerializeField, Min(0f)] private float fadeOutDuration = 0.18f;
    [Tooltip("Scale the panel starts from when it appears.")]
    [SerializeField, Range(0.5f, 1f)] private float appearScale = 0.94f;

    private CanvasGroup canvasGroup;
    private Coroutine running;
    private bool targetVisible;
    private bool initialized;
    private Vector3 baseScale = Vector3.one;

    /// <summary>Shows or hides a panel with a fade. Calling it again with the same state does nothing.</summary>
    public static void SetVisible(GameObject panel, bool visible)
    {
        if (panel == null)
            return;
        UIPanelFader fader = panel.GetComponent<UIPanelFader>();
        if (fader == null)
            fader = panel.AddComponent<UIPanelFader>();
        fader.SetTarget(visible);
    }

    private void Initialize()
    {
        if (initialized)
            return;
        initialized = true;
        canvasGroup = GetComponent<CanvasGroup>();
        if (canvasGroup == null)
            canvasGroup = gameObject.AddComponent<CanvasGroup>();
        baseScale = transform.localScale;
        targetVisible = gameObject.activeSelf;
    }

    private void SetTarget(bool visible)
    {
        bool firstCall = !initialized;
        Initialize();
        if (!firstCall && targetVisible == visible)
            return;
        if (firstCall)
        {
            // The first call is the boot-time setup: snap, don't animate.
            targetVisible = visible;
            ApplyFinalState();
            return;
        }

        targetVisible = visible;
        if (running != null)
        {
            StopCoroutine(running);
            running = null;
        }

        if (visible)
            gameObject.SetActive(true);

        // A panel under an inactive parent can't run coroutines: snap to the final state.
        if (!gameObject.activeInHierarchy)
        {
            ApplyFinalState();
            return;
        }

        running = StartCoroutine(visible ? FadeIn() : FadeOut());
    }

    private void OnDisable()
    {
        // The object can be deactivated mid-fade by other code; make sure it isn't left half-faded.
        running = null;
        if (canvasGroup != null && targetVisible)
        {
            canvasGroup.alpha = 1f;
            transform.localScale = baseScale;
        }
    }

    private IEnumerator FadeIn()
    {
        canvasGroup.blocksRaycasts = true;
        canvasGroup.interactable = true;
        float startAlpha = canvasGroup.alpha >= 0.999f ? 0f : canvasGroup.alpha;
        yield return Ease.Tween(fadeInDuration, t =>
        {
            canvasGroup.alpha = Mathf.Lerp(startAlpha, 1f, t);
            transform.localScale = baseScale * Mathf.LerpUnclamped(appearScale, 1f, t);
        }, Ease.OutCubic);
        running = null;
    }

    private IEnumerator FadeOut()
    {
        canvasGroup.blocksRaycasts = false;
        canvasGroup.interactable = false;
        float startAlpha = canvasGroup.alpha;
        yield return Ease.Tween(fadeOutDuration, t =>
        {
            canvasGroup.alpha = Mathf.Lerp(startAlpha, 0f, t);
        }, Ease.OutCubic);
        running = null;
        ApplyFinalState();
    }

    private void ApplyFinalState()
    {
        canvasGroup.alpha = targetVisible ? 1f : 0f;
        canvasGroup.blocksRaycasts = targetVisible;
        canvasGroup.interactable = targetVisible;
        transform.localScale = baseScale;
        if (gameObject.activeSelf != targetVisible)
            gameObject.SetActive(targetVisible);
    }
}
