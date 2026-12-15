using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// One minigame card of the main menu (the big carousel card or the small one in the bottom strip).
/// Design it freely in its prefab: every reference is optional, and <see cref="Bind"/> fills in the
/// minigame's name, players, description, picture and accent color.
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(RectTransform))]
public sealed class MinigameCardView : MonoBehaviour
{
    [Header("Texts")]
    [SerializeField] private TMP_Text nameLabel;
    [SerializeField] private TMP_Text playersLabel;
    [Tooltip("Players line when the minigame says which controllers it uses. {0} = players (\"1-2 jugadores\"), {1} = controllers.")]
    [SerializeField] private string playersAndControllersFormat = "{0}   ·   {1}";
    [SerializeField] private TMP_Text descriptionLabel;

    [Header("Picture")]
    [Tooltip("Shows the minigame's thumbnail. An AspectRatioFitter on it is set to the picture's shape.")]
    [SerializeField] private Image picture;
    [Tooltip("Shown instead of the picture when the minigame has no thumbnail.")]
    [SerializeField] private GameObject placeholder;
    [Tooltip("Writes the minigame's name on the placeholder.")]
    [SerializeField] private TMP_Text placeholderLabel;

    [Header("Accent color")]
    [Tooltip("Take the minigame's accent color (keeping their own alpha).")]
    [SerializeField] private Graphic[] accentGraphics;
    [Tooltip("Take a darker version of the accent color (keeping their own alpha).")]
    [SerializeField] private Graphic[] darkAccentGraphics;
    [SerializeField, Range(0f, 1f)] private float darkAmount = 0.55f;

    [Header("States")]
    [Tooltip("Shown only on the selected card (e.g. a frame).")]
    [SerializeField] private GameObject selectedHighlight;
    [Tooltip("Faded out on the cards beside the selected one (e.g. players and description). Optional.")]
    [SerializeField] private CanvasGroup details;
    [Tooltip("Shown when the minigame's scene is missing from Build Settings, or the minigame is coming soon.")]
    [SerializeField] private GameObject notInBuildBadge;
    [Tooltip("The badge's text for a coming-soon minigame (its own text is kept for a missing scene).")]
    [SerializeField] private string comingSoonText = "Próximamente";
    [Tooltip("Clicking the card selects it (or plays it when it is already selected).")]
    [SerializeField] private Button button;
    [Tooltip("Flashes when the minigame is picked (e.g. a white image over the card, transparent). Optional.")]
    [SerializeField] private Graphic flash;
    [SerializeField, Range(0f, 1f)] private float flashAlpha = 0.6f;

    [Header("Shape")]
    [Tooltip("Rounded corners, as a share of the card's height (0 = square). The card clips everything inside " +
             "it to that shape, and the selected frame and the badge are rounded to match.")]
    [SerializeField, Range(0f, 0.5f)] private float cornerRoundness = 0.06f;

    /// <summary>The card was clicked.</summary>
    public event Action Clicked;

    public RectTransform Rect => (RectTransform)transform;
    public MinigameDefinition Minigame { get; private set; }

    private CanvasGroup group;

    /// <summary>Fades and blocks clicks on the whole card (added if the prefab has none).</summary>
    public CanvasGroup Group
    {
        get
        {
            if (group == null) group = GetComponent<CanvasGroup>();
            if (group == null) group = gameObject.AddComponent<CanvasGroup>();
            return group;
        }
    }

    private void Awake()
    {
        RoundCorners();
        SetFlash(0f);
        if (button != null)
        {
            // The main menu reads the controllers itself; UI navigation would fight it.
            button.navigation = new Navigation { mode = Navigation.Mode.None };
            button.onClick.AddListener(() => Clicked?.Invoke());
        }
    }

    public void Bind(MinigameDefinition minigame, bool playable)
    {
        Minigame = minigame;
        if (minigame == null) return;
        name = minigame.DisplayName;
        SetText(nameLabel, minigame.DisplayName);
        SetText(placeholderLabel, minigame.DisplayName.ToUpperInvariant());
        SetText(descriptionLabel, minigame.Description ?? "");
        string players = minigame.PlayersText;
        if (!string.IsNullOrEmpty(minigame.ControllersText))
        {
            try { players = string.Format(playersAndControllersFormat, minigame.PlayersText, minigame.ControllersText); }
            catch (FormatException) { players = $"{minigame.PlayersText}   ·   {minigame.ControllersText}"; }
        }
        SetText(playersLabel, players);

        bool hasPicture = minigame.Thumbnail != null;
        if (picture != null)
        {
            picture.sprite = minigame.Thumbnail;
            picture.gameObject.SetActive(hasPicture);
            AspectRatioFitter fitter = picture.GetComponent<AspectRatioFitter>();
            if (fitter != null && hasPicture && minigame.Thumbnail.rect.height > 0f)
                fitter.aspectRatio = minigame.Thumbnail.rect.width / minigame.Thumbnail.rect.height;
        }
        if (placeholder != null) placeholder.SetActive(!hasPicture);

        Color accent = minigame.AccentColor;
        Tint(accentGraphics, accent);
        Tint(darkAccentGraphics, new Color(accent.r * (1f - darkAmount), accent.g * (1f - darkAmount), accent.b * (1f - darkAmount)));

        if (notInBuildBadge != null)
        {
            notInBuildBadge.SetActive(!playable);
            TMP_Text badgeLabel = notInBuildBadge.GetComponentInChildren<TMP_Text>(true);
            if (badgeLabel != null)
            {
                if (missingSceneText == null) missingSceneText = badgeLabel.text;
                badgeLabel.SetText(minigame.ComingSoon ? comingSoonText : missingSceneText);
            }
        }
        SetSelected(false);
    }

    private string missingSceneText;

    private float flashStart = -1f;

    /// <summary>A quick flash over the card (when its minigame is picked).</summary>
    public void Flash()
    {
        if (flash == null) return;
        flashStart = Time.unscaledTime;
        SetFlash(flashAlpha);
    }

    private void Update()
    {
        if (flashStart < 0f) return;
        float fade = Mathf.Exp(-5f * (Time.unscaledTime - flashStart));
        if (fade < 0.01f)
        {
            flashStart = -1f;
            fade = 0f;
        }
        SetFlash(flashAlpha * fade);
    }

    private void SetFlash(float alpha)
    {
        if (flash == null) return;
        Color color = flash.color;
        color.a = alpha;
        flash.color = color;
        flash.raycastTarget = false;
    }

    public void SetSelected(bool selected)
    {
        if (selected && roundedFrame != null && roundedFrameSource != null) roundedFrame.color = roundedFrameSource.color;
        if (selectedHighlight != null && selectedHighlight.activeSelf != selected) selectedHighlight.SetActive(selected);
    }

    /// <summary>1 on the selected card, fading to 0 beside it.</summary>
    public void SetDetailsAlpha(float alpha)
    {
        if (details != null) details.alpha = alpha;
    }

    /// <summary>
    /// Rounds the card (its background Image, which then masks everything inside), swaps the selected
    /// frame's straight bars for one rounded outline of the same color and thickness, and makes the
    /// badge a pill.
    /// </summary>
    private Image roundedFrame;
    private Graphic roundedFrameSource;

    private void RoundCorners()
    {
        float height = Rect.rect.height;
        if (cornerRoundness <= 0f || height <= 0f) return;
        float radius = cornerRoundness * height;

        if (TryGetComponent(out Image background))
        {
            RoundedSprites.Apply(background, radius);
            if (!TryGetComponent(out Mask mask)) mask = gameObject.AddComponent<Mask>();
            mask.showMaskGraphic = true;
        }

        if (selectedHighlight != null)
        {
            Graphic firstBar = null;
            float thickness = 0f;
            foreach (Transform bar in selectedHighlight.transform)
            {
                if (!bar.TryGetComponent(out Graphic graphic) || !(bar is RectTransform barRect)) continue;
                if (firstBar == null)
                {
                    firstBar = graphic;
                    thickness = Mathf.Min(barRect.rect.width, barRect.rect.height);
                }
                graphic.enabled = false;
            }
            if (firstBar != null)
            {
                var frame = new GameObject("Rounded Frame", typeof(RectTransform), typeof(Image));
                var frameRect = (RectTransform)frame.transform;
                frameRect.SetParent(selectedHighlight.transform, false);
                frameRect.anchorMin = Vector2.zero;
                frameRect.anchorMax = Vector2.one;
                frameRect.offsetMin = frameRect.offsetMax = Vector2.zero;
                var image = frame.GetComponent<Image>();
                image.color = firstBar.color;
                roundedFrame = image;
                roundedFrameSource = firstBar;
                image.raycastTarget = false;
                RoundedSprites.Apply(image, radius, Mathf.Max(2f, thickness));
            }
        }

        if (notInBuildBadge != null && notInBuildBadge.TryGetComponent(out Image badge))
            RoundedSprites.Apply(badge, ((RectTransform)notInBuildBadge.transform).rect.height * 0.5f);
    }

    private static void SetText(TMP_Text label, string text)
    {
        if (label != null) label.text = text;
    }

    private static void Tint(Graphic[] graphics, Color color)
    {
        if (graphics == null) return;
        foreach (Graphic graphic in graphics)
        {
            if (graphic == null) continue;
            color.a = graphic.color.a;
            graphic.color = color;
        }
    }

#if UNITY_EDITOR
    /// <summary>Editor builder: wires a freshly built card (Tools > Minigames > Build Main Menu UI).</summary>
    public void EditorWire(TMP_Text name, TMP_Text players, TMP_Text description, Image pictureImage,
        GameObject placeholderObject, TMP_Text placeholderText, Graphic[] accent, Graphic[] darkAccent,
        GameObject highlight, CanvasGroup detailsGroup, GameObject badge, Button clickButton, Graphic flashGraphic)
    {
        nameLabel = name;
        playersLabel = players;
        descriptionLabel = description;
        picture = pictureImage;
        placeholder = placeholderObject;
        placeholderLabel = placeholderText;
        accentGraphics = accent;
        darkAccentGraphics = darkAccent;
        selectedHighlight = highlight;
        details = detailsGroup;
        notInBuildBadge = badge;
        button = clickButton;
        flash = flashGraphic;
    }
#endif
}
