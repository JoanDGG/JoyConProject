using System.Collections.Generic;
using UnityEngine;

/// <summary>Which controllers the player wants to use. Auto picks whichever pair is connected.</summary>
public enum ControllerPreference { Auto, JoyCon, ZapBox, Simulated }

/// <summary>
/// The one place gameplay asks for a hand's controller. Holds a provider per controller family and
/// decides which family is active. In Auto (the default) it follows the player: pressing any button
/// on another family's controller switches to it, and when the active family loses a hand the family
/// with more hands connected takes over. Controllers can connect at any time; providers keep looking.
/// A fixed choice (selector button) lasts for this session only, so it never blocks auto-detection later.
/// </summary>
public static class ControllerHub
{
    // Old builds saved a fixed choice here; it is cleared so a past choice can't block Auto.
    private const string LegacyPreferenceKey = "Controllers.Preference";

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
        ManualHandAssignment = false;
        preference = ControllerPreference.Auto;
        if (PlayerPrefs.HasKey(LegacyPreferenceKey)) PlayerPrefs.DeleteKey(LegacyPreferenceKey);
        Register(new JoyConProvider());
#if UNITY_EDITOR_WIN || UNITY_STANDALONE_WIN
        Register(new ZapBoxProvider());
#endif
        // Keyboard/gamepad stand-ins (Editor and Development builds). Registered last: real controllers win ties.
        if (SimulatedControllerSettings.Instance.EnabledHere)
            Register(new SimulatedControllerProvider());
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
            refreshedFrame = -1;
            Refresh();
            Changed?.Invoke();
        }
    }

    public static ControllerFamily ActiveFamily
    {
        get { Refresh(); return activeFamily; }
    }

    /// <summary>
    /// True while <see cref="PlayerRoster"/> decides which hand holds each controller (multiplayer).
    /// Providers then stop assigning hands themselves.
    /// </summary>
    public static bool ManualHandAssignment { get; set; }

    /// <summary>Reads every provider for this frame (safe to call more than once per frame).</summary>
    public static void Tick() => Refresh();

    /// <summary>Fills the list with every connected controller of every family (multiplayer). Does not allocate.</summary>
    public static void GetConnectedDevices(List<MotionDevice> results)
    {
        results.Clear();
        Refresh();
        foreach (IMotionDeviceProvider provider in providers)
        {
            IReadOnlyList<MotionDevice> devices = provider.Devices;
            for (int i = 0; i < devices.Count; i++)
                if (devices[i] != null && devices[i].IsConnected) results.Add(devices[i]);
        }
    }

    /// <summary>How many controllers per family the game wants connected (ZapBox scanning stops at that count).</summary>
    public static void SetWantedControllers(int count)
    {
        foreach (IMotionDeviceProvider provider in providers)
            provider.SetWantedCount(count);
    }

    /// <summary>How many controllers of one family the game wants connected (0 = stop looking for more).</summary>
    public static void SetWantedControllers(ControllerFamily family, int count) => Find(family)?.SetWantedCount(count);

    /// <summary>
    /// Disconnects a controller nobody holds (ZapBox; Joy-Cons stay) and keeps it away until
    /// <see cref="ClearReleasedControllers"/>. Its Bluetooth traffic would delay the controllers in use.
    /// </summary>
    public static void ReleaseController(MotionDevice device)
    {
        if (device != null) Find(device.Family)?.Release(device);
    }

    /// <summary>Lets every released controller connect again.</summary>
    public static void ClearReleasedControllers()
    {
        foreach (IMotionDeviceProvider provider in providers)
            provider.ClearReleased();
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
        ControllerFamily.Simulated => "Teclado/Mando",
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
        IMotionDeviceProvider pressed;
        if (preference != ControllerPreference.Auto)
        {
            if (Find(ToFamily(preference)) != null)
                next = ToFamily(preference);
        }
        else if ((pressed = ProviderWithButtonPressed()) != null
                 && (ConnectedHands(pressed) == 2 || ConnectedHands(pressed) >= ConnectedHands(Find(activeFamily))))
        {
            // The player picked up other controllers and pressed a button: use those.
            next = pressed.Family;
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

    /// <summary>True when a family other than the active one has a controller connected (Auto would switch on a button press).</summary>
    public static bool OtherFamilyConnected
    {
        get
        {
            Refresh();
            foreach (IMotionDeviceProvider provider in providers)
                if (provider.Family != activeFamily && ConnectedHands(provider) > 0) return true;
            return false;
        }
    }

    /// <summary>A non-active family whose controller had a button pressed this frame, or null.</summary>
    private static IMotionDeviceProvider ProviderWithButtonPressed()
    {
        foreach (IMotionDeviceProvider provider in providers)
        {
            if (provider.Family == activeFamily) continue;
            if (AnyButtonPressed(provider.GetDevice(true)) || AnyButtonPressed(provider.GetDevice(false)))
                return provider;
        }
        return null;
    }

    private static readonly MotionButton[] AllButtons = (MotionButton[])System.Enum.GetValues(typeof(MotionButton));

    private static bool AnyButtonPressed(MotionDevice device)
    {
        if (device == null || !device.IsConnected) return false;
        foreach (MotionButton button in AllButtons)
            if (device.WasPressedThisFrame(button)) return true;
        return false;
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

    /// <summary>The family a fixed preference picks (Auto: Joy-Con).</summary>
    public static ControllerFamily ToFamily(ControllerPreference value) => value switch
    {
        ControllerPreference.ZapBox => ControllerFamily.ZapBox,
        ControllerPreference.Simulated => ControllerFamily.Simulated,
        _ => ControllerFamily.JoyCon,
    };

    private static ControllerPreference ToPreference(ControllerFamily family) => family switch
    {
        ControllerFamily.ZapBox => ControllerPreference.ZapBox,
        ControllerFamily.Simulated => ControllerPreference.Simulated,
        _ => ControllerPreference.JoyCon,
    };
}
