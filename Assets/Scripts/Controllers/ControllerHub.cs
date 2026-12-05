using System.Collections.Generic;
using UnityEngine;

/// <summary>Which controllers the player wants to use. Auto picks whichever pair is connected.</summary>
public enum ControllerPreference { Auto, JoyCon, ZapBox }

/// <summary>
/// The one place gameplay asks for a hand's controller. Holds a provider per controller family,
/// decides which family is active (the player's choice, or automatically the family with the
/// most hands connected) and saves the choice between sessions.
/// </summary>
public static class ControllerHub
{
    private const string PreferenceKey = "Controllers.Preference";

    private static readonly List<IMotionDeviceProvider> providers = new List<IMotionDeviceProvider>();
    private static ControllerPreference preference;
    private static ControllerFamily activeFamily;
    private static int refreshedFrame = -1;

    /// <summary>The preference or the active family changed.</summary>
    public static event System.Action Changed;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Initialize()
    {
        // Static state can survive between Play sessions when domain reload is off.
        providers.Clear();
        Changed = null;
        refreshedFrame = -1;
        preference = (ControllerPreference)PlayerPrefs.GetInt(PreferenceKey, (int)ControllerPreference.Auto);
        Register(new JoyConProvider());
#if UNITY_EDITOR_WIN || UNITY_STANDALONE_WIN
        Register(new ZapBoxProvider());
#endif
        activeFamily = ToFamily(preference);
    }

    /// <summary>Adds a controller family. Call before the first scene loads (e.g. from a RuntimeInitializeOnLoadMethod).</summary>
    public static void Register(IMotionDeviceProvider provider)
    {
        if (provider == null || Find(provider.Family) != null) return;
        providers.Add(provider);
    }

    /// <summary>Families that have a provider, in registration order.</summary>
    public static IEnumerable<ControllerFamily> AvailableFamilies
    {
        get { foreach (IMotionDeviceProvider provider in providers) yield return provider.Family; }
    }

    public static bool HasChoice => providers.Count > 1;

    public static ControllerPreference Preference
    {
        get => preference;
        set
        {
            if (preference == value) return;
            preference = value;
            PlayerPrefs.SetInt(PreferenceKey, (int)value);
            refreshedFrame = -1;
            Refresh();
            Changed?.Invoke();
        }
    }

    public static ControllerFamily ActiveFamily
    {
        get { Refresh(); return activeFamily; }
    }

    /// <summary>The active family's controller for this hand, or null.</summary>
    public static MotionDevice GetDevice(bool leftHand)
    {
        Refresh();
        IMotionDeviceProvider provider = Find(activeFamily);
        return provider?.GetDevice(leftHand);
    }

    /// <summary>Steps Auto → each available family → Auto.</summary>
    public static void CyclePreference()
    {
        var options = new List<ControllerPreference> { ControllerPreference.Auto };
        foreach (IMotionDeviceProvider provider in providers)
            options.Add(ToPreference(provider.Family));
        int index = options.IndexOf(preference);
        Preference = options[(index + 1) % options.Count];
    }

    public static string FamilyName(ControllerFamily family) => family switch
    {
        ControllerFamily.ZapBox => "ZapBox",
        _ => "Joy-Con",
    };

    private static void Refresh()
    {
        //Debug.Log(ZapBoxProvider.Status);
        if (refreshedFrame == Time.frameCount || providers.Count == 0) return;
        refreshedFrame = Time.frameCount;
        foreach (IMotionDeviceProvider provider in providers)
            provider.Tick();

        // A family saved from an earlier session may have no provider in this build.
        if (Find(activeFamily) == null)
            activeFamily = providers[0].Family;

        ControllerFamily next = activeFamily;
        if (preference != ControllerPreference.Auto)
        {
            if (Find(ToFamily(preference)) != null)
                next = ToFamily(preference);
        }
        else if (ConnectedHands(Find(activeFamily)) < 2)
        {
            // Auto: keep the current family while it has a full pair; otherwise switch to the
            // family with more hands connected (ties keep the current one).
            int best = ConnectedHands(Find(activeFamily));
            foreach (IMotionDeviceProvider provider in providers)
            {
                int hands = ConnectedHands(provider);
                if (hands > best)
                {
                    best = hands;
                    next = provider.Family;
                }
            }
        }

        if (next != activeFamily)
        {
            activeFamily = next;
            Changed?.Invoke();
        }
    }

    private static int ConnectedHands(IMotionDeviceProvider provider)
    {
        if (provider == null) return 0;
        int count = 0;
        MotionDevice left = provider.GetDevice(true);
        MotionDevice right = provider.GetDevice(false);
        if (left != null && left.IsConnected) count++;
        if (right != null && right.IsConnected) count++;
        return count;
    }

    private static IMotionDeviceProvider Find(ControllerFamily family)
    {
        foreach (IMotionDeviceProvider provider in providers)
            if (provider.Family == family) return provider;
        return null;
    }

    private static ControllerFamily ToFamily(ControllerPreference value) =>
        value == ControllerPreference.ZapBox ? ControllerFamily.ZapBox : ControllerFamily.JoyCon;

    private static ControllerPreference ToPreference(ControllerFamily family) =>
        family == ControllerFamily.ZapBox ? ControllerPreference.ZapBox : ControllerPreference.JoyCon;
}
