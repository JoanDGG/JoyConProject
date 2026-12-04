/// <summary>Global switch for optional Joy-Con diagnostic overlays and logs.</summary>
public static class JoyConDebugSettings
{
    public static bool Enabled { get; private set; }

    public static void SetEnabled(bool enabled) => Enabled = enabled;
}
