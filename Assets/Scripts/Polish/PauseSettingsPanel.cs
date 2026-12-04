using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Sound and visual-effects switches for the pause menu. Each toggle mirrors
/// <see cref="GameFeelSettings"/> both ways, so a Joy-Con shortcut and a mouse click stay in sync.
/// </summary>
[DisallowMultipleComponent]
public sealed class PauseSettingsPanel : MonoBehaviour
{
    [SerializeField] private Toggle audioToggle;
    [SerializeField] private Toggle effectsToggle;
    [SerializeField] private TMP_Text audioLabel;
    [SerializeField] private TMP_Text effectsLabel;

    [Header("Text")]
    [SerializeField] private string audioName = "Sonido";
    [SerializeField] private string effectsName = "Efectos visuales";
    [SerializeField] private string onText = "Activado";
    [SerializeField] private string offText = "Silenciado";
    [SerializeField] private Color hintColor = new Color(0.62f, 0.7f, 0.82f, 1f);

    private string audioHint;
    private string effectsHint;

    /// <summary>Shows which Joy-Con button flips each switch.</summary>
    public void SetButtonHints(string audioButton, string effectsButton)
    {
        audioHint = audioButton;
        effectsHint = effectsButton;
        Refresh();
    }

    private void OnEnable()
    {
        GameFeelSettings.Changed += Refresh;
        if (audioToggle != null) audioToggle.onValueChanged.AddListener(OnAudioToggled);
        if (effectsToggle != null) effectsToggle.onValueChanged.AddListener(OnEffectsToggled);
        Refresh();
    }

    private void OnDisable()
    {
        GameFeelSettings.Changed -= Refresh;
        if (audioToggle != null) audioToggle.onValueChanged.RemoveListener(OnAudioToggled);
        if (effectsToggle != null) effectsToggle.onValueChanged.RemoveListener(OnEffectsToggled);
    }

    // Toggle "on" means the feature is on, i.e. not muted.
    private static void OnAudioToggled(bool isOn) => GameFeelSettings.AudioMuted = !isOn;
    private static void OnEffectsToggled(bool isOn) => GameFeelSettings.EffectsMuted = !isOn;

    private void Refresh()
    {
        bool audioOn = !GameFeelSettings.AudioMuted;
        bool effectsOn = GameFeelSettings.EffectsEnabled;
        if (audioToggle != null) audioToggle.SetIsOnWithoutNotify(audioOn);
        if (effectsToggle != null) effectsToggle.SetIsOnWithoutNotify(effectsOn);
        SetLabel(audioLabel, audioName, audioOn, audioHint);
        SetLabel(effectsLabel, effectsName, effectsOn, effectsHint);
    }

    private void SetLabel(TMP_Text label, string name, bool on, string hint)
    {
        if (label == null) return;
        string hex = ColorUtility.ToHtmlStringRGB(hintColor);
        string button = string.IsNullOrEmpty(hint) ? string.Empty : $"  ·  {hint}";
        label.text = $"{name}\n<size=65%><color=#{hex}>{(on ? onText : offText)}{button}</color></size>";
    }
}
