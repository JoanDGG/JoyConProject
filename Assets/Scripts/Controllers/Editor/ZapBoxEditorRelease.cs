using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

/// <summary>
/// The Editor keeps its ZapBoxes connected between Play sessions (so they don't reconnect every time). A
/// connected ZapBox stops advertising, so a build started while the Editor is open would never find them.
/// This lets them go: on every build, and from Tools > ZapBox > Disconnect From Editor.
/// </summary>
public sealed class ZapBoxEditorRelease : IPreprocessBuildWithReport
{
    private const string MenuPath = "Tools/ZapBox/Disconnect From Editor";

    public int callbackOrder => 0;

    public void OnPreprocessBuild(BuildReport report)
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;
        BuildTarget target = report.summary.platform;
        if (target != BuildTarget.StandaloneWindows64 && target != BuildTarget.StandaloneWindows) return;
        if (ZapBoxProvider.StopScanner())
            Debug.Log("[ZapBox] Disconnected the ZapBoxes from the Editor, so the build can connect to them. " +
                      "The next Play session connects them back here.");
    }

    [MenuItem(MenuPath)]
    private static void Disconnect()
    {
        if (ZapBoxProvider.StopScanner())
            Debug.Log("[ZapBox] Disconnected from the Editor: a build (or another program) can connect to them now. " +
                      "Entering Play mode connects them back here.");
        else
            Debug.LogWarning("[ZapBox] The ZapBoxBLE plugin could not be loaded.");
    }

    [MenuItem(MenuPath, true)]
    private static bool CanDisconnect() => !EditorApplication.isPlayingOrWillChangePlaymode;
}
