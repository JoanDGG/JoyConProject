using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Small pop-up that notices when a virtual controller looks out of sync with the real one (turned
/// far from forward, e.g. backwards or sideways, for a while) and asks the player to hold it still.
/// While it is held still, the controller re-aligns itself (soft resync, see
/// <see cref="JoyConCylinderMover.RequestRealign"/>); the pop-up confirms and fades out.
/// <para>
/// <see cref="MinigameStartMenu"/> adds it automatically. It builds its own UI on the minigame's
/// canvas, runs on unscaled time (works while paused) and stays hidden while the sync window is open.
/// </para>
/// </summary>
[DisallowMultipleComponent]
public sealed class ControllerAlignmentWarning : MonoBehaviour
{
    [Header("Detection")]
    [Tooltip("Turn away from forward (degrees) that counts as out of sync. 180 = pointing backwards. Keep it well over 90 so " +
             "players who stand sideways (holding the racket to the side) are not asked to realign.")]
    [SerializeField, Range(30f, 170f)] private float warnAngle = 70f;
    [Tooltip("Seconds the controller must stay that far off before the pop-up appears (a swing passes quickly).")]
    [SerializeField, Min(0f)] private float warnDelay = 1.5f;
    [Tooltip("Turn (degrees) under which the controller counts as aligned again.")]
    [SerializeField, Range(5f, 60f)] private float alignedAngle = 20f;

    [Header("Text")]
    [Tooltip("{0} = which controller (left/right).")]
    [SerializeField] private string misalignedText = "El mando {0} parece desalineado\n<size=75%>Déjalo quieto o apóyalo un momento para reajustarlo</size>";
    [SerializeField] private string realigningText = "Reajustando el mando {0}…\n<size=75%>No lo muevas</size>";
    [SerializeField] private string alignedText = "¡Mando {0} reajustado!";
    [SerializeField] private string leftName = "izquierdo";
    [SerializeField] private string rightName = "derecho";
    [SerializeField] private string bothName = "s";

    [Header("Look")]
    [SerializeField] private Color panelColor = new Color(0.04f, 0.08f, 0.18f, 0.88f);
    [SerializeField] private Color warningColor = new Color(1f, 0.8f, 0.35f, 1f);
    [SerializeField] private Color okColor = new Color(0.78f, 0.93f, 0.17f, 1f);
    [Tooltip("Vertical position of the pop-up on the screen (0 = bottom, 1 = top).")]
    [SerializeField, Range(0f, 1f)] private float screenHeight = 0.7f;

    private sealed class Hand
    {
        public JoyConCylinderMover mover;
        public float offSince = -1f;
        public bool warned;
        public float alignedAt = -1f;
    }

    private readonly List<Hand> hands = new List<Hand>();
    private MinigameStartMenu menu;
    private Canvas canvas;
    private TMP_FontAsset font;
    private RectTransform panel;
    private CanvasGroup group;
    private TMP_Text label;
    private float alpha, targetAlpha;

    /// <summary>Sets up the pop-up on this canvas. Called by <see cref="MinigameStartMenu"/>.</summary>
    public void Initialize(MinigameStartMenu owner, Canvas targetCanvas, TMP_FontAsset textFont)
    {
        menu = owner;
        canvas = targetCanvas != null ? targetCanvas.rootCanvas : null;
        font = textFont;
        CollectHands();
        if (menu != null && menu.Players != null)
        {
            menu.Players.RigsChanged -= CollectHands;
            menu.Players.RigsChanged += CollectHands;
        }
    }

    /// <summary>Watches every hand controller: this object's children and every player's rig.</summary>
    private void CollectHands()
    {
        hands.RemoveAll(hand => hand.mover == null);
        foreach (JoyConCylinderMover mover in GetComponentsInChildren<JoyConCylinderMover>(true)) AddHand(mover);
        if (menu != null && menu.Players != null)
            foreach (PlayerRig rig in menu.Players.Rigs)
                if (rig != null)
                    foreach (JoyConCylinderMover mover in rig.Movers) AddHand(mover);
    }

    private void AddHand(JoyConCylinderMover mover)
    {
        foreach (Hand hand in hands)
            if (hand.mover == mover) return;
        hands.Add(new Hand { mover = mover });
    }

    private void Update()
    {
        if (hands.Count == 0) return;
        if (panel == null && !BuildUi()) return;

        bool suspended = menu != null && menu.IsSyncWindowOpen;
        float now = Time.unscaledTime;
        foreach (Hand hand in hands) UpdateHand(hand, now, suspended);

        // Talk about one player at a time: the first with a misaligned hand, else the first just realigned.
        int player = -1;
        bool warning = false;
        foreach (Hand hand in hands)
        {
            if (hand.mover == null || !hand.warned) continue;
            if (!warning || hand.mover.PlayerIndex < player) player = hand.mover.PlayerIndex;
            warning = true;
        }
        if (!warning)
            foreach (Hand hand in hands)
                if (hand.mover != null && JustAligned(hand, now) && (player < 0 || hand.mover.PlayerIndex < player))
                    player = hand.mover.PlayerIndex;

        bool leftOff = false, rightOff = false, leftJustAligned = false, rightJustAligned = false, holdingStill = false;
        foreach (Hand hand in hands)
        {
            if (hand.mover == null || hand.mover.PlayerIndex != player) continue;
            bool isLeft = hand.mover.IsLeftController;
            if (hand.warned)
            {
                if (isLeft) leftOff = true; else rightOff = true;
                if (hand.mover.StillSeconds > 0.15f) holdingStill = true;
            }
            else if (JustAligned(hand, now))
            {
                if (isLeft) leftJustAligned = true; else rightJustAligned = true;
            }
        }

        if (suspended || player < 0)
        {
            targetAlpha = 0f;
        }
        else if (leftOff || rightOff)
        {
            string side = leftOff && rightOff ? bothName : leftOff ? leftName : rightName;
            SetText(holdingStill ? realigningText : misalignedText, side, warningColor, player);
            targetAlpha = 1f;
        }
        else
        {
            string side = leftJustAligned && rightJustAligned ? bothName : leftJustAligned ? leftName : rightName;
            SetText(alignedText, side, okColor, player);
            targetAlpha = 1f;
        }

        alpha = Mathf.MoveTowards(alpha, targetAlpha, Time.unscaledDeltaTime * 5f);
        group.alpha = alpha;
        float pop = targetAlpha > 0f ? Mathf.Lerp(0.92f, 1f, alpha) : 1f;
        panel.localScale = new Vector3(pop, pop, 1f);
        bool visible = alpha > 0.001f;
        if (panel.gameObject.activeSelf != visible) panel.gameObject.SetActive(visible);
    }

    private static bool JustAligned(Hand hand, float now) => hand.alignedAt >= 0f && now - hand.alignedAt < 1.2f;

    private void UpdateHand(Hand hand, float now, bool suspended)
    {
        if (hand == null || hand.mover == null) return;
        JoyConCylinderMover mover = hand.mover;
        if (suspended || !mover.IsTrackingPose)
        {
            hand.offSince = -1f;
            hand.warned = false;
            return;
        }

        float offset = mover.YawOffsetDegrees;
        if (hand.warned)
        {
            mover.RequestRealign();
            if (offset <= alignedAngle)
            {
                hand.warned = false;
                hand.offSince = -1f;
                hand.alignedAt = now;
            }
            return;
        }

        if (offset >= warnAngle)
        {
            if (hand.offSince < 0f) hand.offSince = now;
            if (now - hand.offSince >= warnDelay)
            {
                hand.warned = true;
                hand.alignedAt = -1f;
                mover.RequestRealign();
            }
        }
        else
        {
            hand.offSince = -1f;
        }
    }

    private void SetText(string format, string side, Color color, int player)
    {
        string text;
        try { text = string.Format(format, side); }
        catch (System.FormatException) { text = format; }
        // With several players, say whose controller it is.
        if (PlayerRoster.IsMultiplayer)
            text = $"<color=#{ColorUtility.ToHtmlStringRGB(PlayerRoster.ColorOf(player))}>{PlayerRoster.NameOf(player)}</color>\n{text}";
        if (label.text != text) label.text = text;
        label.color = color;
    }

    private bool BuildUi()
    {
        if (canvas == null) return false;

        GameObject root = new GameObject("Controller Alignment Warning", typeof(RectTransform), typeof(CanvasGroup), typeof(Image));
        panel = (RectTransform)root.transform;
        panel.SetParent(canvas.transform, false);
        panel.anchorMin = panel.anchorMax = new Vector2(0.5f, screenHeight);
        panel.pivot = new Vector2(0.5f, 0.5f);
        panel.sizeDelta = new Vector2(880f, 170f);
        panel.SetAsLastSibling();

        Image background = root.GetComponent<Image>();
        background.color = panelColor;
        background.raycastTarget = false;

        group = root.GetComponent<CanvasGroup>();
        group.alpha = 0f;
        group.interactable = false;
        group.blocksRaycasts = false;

        GameObject textObject = new GameObject("Text", typeof(RectTransform));
        RectTransform textRect = (RectTransform)textObject.transform;
        textRect.SetParent(panel, false);
        textRect.anchorMin = Vector2.zero;
        textRect.anchorMax = Vector2.one;
        textRect.offsetMin = new Vector2(28f, 14f);
        textRect.offsetMax = new Vector2(-28f, -14f);

        label = textObject.AddComponent<TextMeshProUGUI>();
        if (font != null) label.font = font;
        label.alignment = TextAlignmentOptions.Center;
        label.enableAutoSizing = true;
        label.fontSizeMin = 20f;
        label.fontSizeMax = 46f;
        label.raycastTarget = false;
        label.text = string.Empty;

        root.SetActive(false);
        return true;
    }

    private void OnDisable()
    {
        if (panel != null) panel.gameObject.SetActive(false);
        alpha = targetAlpha = 0f;
    }

    private void OnDestroy()
    {
        if (menu != null && menu.Players != null) menu.Players.RigsChanged -= CollectHands;
        if (panel != null) Destroy(panel.gameObject);
    }
}
