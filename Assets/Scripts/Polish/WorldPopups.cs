using System.Collections.Generic;
using TMPro;
using UnityEngine;

/// <summary>
/// Pop-up text in the world: "+1" where a point was won, "¡ZAS!" on a big hit... It pops in with a bounce,
/// floats up, wobbles and fades, and faces every camera (<see cref="WorldBillboard"/>). Call
/// <see cref="Show"/> from anywhere; the popups are pooled and live in the active scene.
/// </summary>
public static class WorldPopups
{
    /// <summary>Font for new popups (empty = TextMesh Pro's default).</summary>
    public static TMP_FontAsset Font;
    /// <summary>Outline color, so the text reads over the bright court.</summary>
    public static Color OutlineColor = new Color(0.04f, 0.06f, 0.12f, 1f);

    private static Runner runner;

    /// <summary>
    /// Shows <paramref name="text"/> at <paramref name="position"/>. <paramref name="size"/> is the letter height
    /// in meters (it grows with distance to stay readable), <paramref name="subline"/> a smaller line under it.
    /// </summary>
    public static void Show(string text, Vector3 position, Color color, float size = 0.6f, float duration = 1.2f,
        string subline = null, Color? sublineColor = null)
    {
        if (string.IsNullOrEmpty(text) && string.IsNullOrEmpty(subline)) return;
        if (runner == null)
        {
            var host = new GameObject("World Popups");
            runner = host.AddComponent<Runner>();
        }
        runner.Spawn(text, position, color, size, Mathf.Max(0.2f, duration), subline, sublineColor ?? Color.white);
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        runner = null;
        Font = null;
    }

    private sealed class Popup
    {
        public GameObject root;
        public Transform content;
        public TextMeshPro main, sub;
        public Vector3 start;
        public float age, duration, rise, wobble;
        public Color color, subColor;
    }

    private sealed class Runner : MonoBehaviour
    {
        private readonly List<Popup> active = new List<Popup>();
        private readonly Stack<Popup> pool = new Stack<Popup>();

        public void Spawn(string text, Vector3 position, Color color, float size, float duration, string subline, Color subColor)
        {
            Popup popup = pool.Count > 0 ? pool.Pop() : Create();
            popup.root.SetActive(true);
            popup.root.transform.position = position;
            popup.root.GetComponent<WorldBillboard>().baseScale = size;
            popup.start = position;
            popup.age = 0f;
            popup.duration = duration;
            popup.rise = Random.Range(0.55f, 0.8f);
            popup.wobble = Random.Range(0f, 10f);
            popup.color = color;
            popup.subColor = subColor;
            popup.main.text = text ?? "";
            popup.main.gameObject.SetActive(!string.IsNullOrEmpty(text));
            popup.sub.text = subline ?? "";
            popup.sub.gameObject.SetActive(!string.IsNullOrEmpty(subline));
            Apply(popup);
            active.Add(popup);
        }

        private Popup Create()
        {
            var popup = new Popup { root = new GameObject("Popup") };
            popup.root.transform.SetParent(transform, false);
            popup.content = new GameObject("Content").transform;
            popup.content.SetParent(popup.root.transform, false);
            popup.main = NewText("Main", popup.content, 10f, new Vector3(0f, 0f, 0f));
            popup.sub = NewText("Subline", popup.content, 4.5f, new Vector3(0f, -0.85f, 0f));
            WorldBillboard billboard = popup.root.AddComponent<WorldBillboard>();
            billboard.referenceDistance = 6f;
            billboard.maxGrowth = 2.2f;
            billboard.RefreshRenderers();
            return popup;
        }

        private static TextMeshPro NewText(string name, Transform parent, float fontSize, Vector3 position)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = position;
            TextMeshPro text = go.AddComponent<TextMeshPro>();
            if (Font != null) text.font = Font;
            // TextMesh Pro (3D): font size 10 is about one meter tall; the root's scale sets the real size.
            text.fontSize = fontSize;
            text.fontStyle = FontStyles.Bold | FontStyles.UpperCase;
            text.alignment = TextAlignmentOptions.Center;
            text.enableWordWrapping = false;
            text.rectTransform.sizeDelta = new Vector2(12f, 2f);
            text.outlineWidth = 0.25f;
            text.outlineColor = OutlineColor;
            return text;
        }

        private void Update()
        {
            for (int i = active.Count - 1; i >= 0; i--)
            {
                Popup popup = active[i];
                popup.age += Time.deltaTime;
                if (popup.age >= popup.duration || popup.root == null)
                {
                    if (popup.root != null)
                    {
                        popup.root.SetActive(false);
                        pool.Push(popup);
                    }
                    active.RemoveAt(i);
                    continue;
                }
                Apply(popup);
            }
        }

        private static void Apply(Popup popup)
        {
            float t = popup.age / popup.duration;
            // Pop in with an overshoot, hold, then shrink a little while fading out.
            float pop = popup.age < 0.22f ? BackOut(popup.age / 0.22f) : 1f;
            float fade = t > 0.65f ? 1f - (t - 0.65f) / 0.35f : 1f;
            float scale = pop * Mathf.Lerp(0.85f, 1f, fade);
            popup.content.localScale = Vector3.one * Mathf.Max(0.001f, scale);
            popup.content.localRotation = Quaternion.Euler(0f, 0f, Mathf.Sin(popup.age * 9f + popup.wobble) * 6f * (1f - t));
            // Floats up, fast at first.
            popup.root.transform.position = popup.start + Vector3.up * (popup.rise * (1f - (1f - t) * (1f - t)));
            Color main = popup.color;
            main.a *= fade;
            popup.main.color = main;
            Color sub = popup.subColor;
            sub.a *= fade;
            popup.sub.color = sub;
        }

        private static float BackOut(float x)
        {
            const float c1 = 2.2f, c3 = c1 + 1f;
            x = Mathf.Clamp01(x) - 1f;
            return 1f + c3 * x * x * x + c1 * x * x;
        }

        private void OnDestroy()
        {
            if (runner == this) runner = null;
        }
    }
}
