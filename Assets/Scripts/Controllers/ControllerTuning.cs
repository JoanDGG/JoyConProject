using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Tuning measured for each physical controller (by serial number or Bluetooth address), so it
/// follows the controller instead of the hand it is used in. Lives at Resources/ControllerTuning.
/// <para>
/// Values saved in the Editor go into the asset and ship with the build. Values saved in a build
/// are kept on that PC (PlayerPrefs) and win over the asset.
/// </para>
/// </summary>
[CreateAssetMenu(fileName = "ControllerTuning", menuName = "Controllers/Controller Tuning")]
public sealed class ControllerTuning : ScriptableObject
{
    [System.Serializable]
    public struct Entry
    {
        [Tooltip("Serial number (Joy-Con) or ZapBox-<address>, as shown in the controller's debug readout.")]
        public string controllerId;
        [Tooltip("Gyro scale for this controller (360 / 'Yaw turned' after one full turn on a table).")]
        [Range(0.5f, 1.5f)] public float gyroScale;
    }

    [Tooltip("Filled by the 'Gyro scale: save from 360° test' command on JoyConCylinderMover (component menu ⋮, in Play mode).")]
    [SerializeField] private List<Entry> controllers = new List<Entry>();

    private const string PrefsPrefix = "ControllerTuning.GyroScale.";
    private static ControllerTuning cached;

    public static ControllerTuning Instance
    {
        get
        {
            if (cached == null)
            {
                cached = Resources.Load<ControllerTuning>("ControllerTuning");
                if (cached == null)
                {
                    cached = CreateInstance<ControllerTuning>();
                    cached.hideFlags = HideFlags.DontSave;
                }
            }
            return cached;
        }
    }

    /// <summary>The gyro scale saved for this controller, if any.</summary>
    public bool TryGetGyroScale(string controllerId, out float scale)
    {
        scale = 1f;
        if (string.IsNullOrEmpty(controllerId)) return false;
#if !UNITY_EDITOR
        if (PlayerPrefs.HasKey(PrefsPrefix + controllerId))
        {
            scale = PlayerPrefs.GetFloat(PrefsPrefix + controllerId, 1f);
            return true;
        }
#endif
        int index = IndexOf(controllerId);
        if (index < 0) return false;
        scale = controllers[index].gyroScale;
        return scale > 0f;
    }

    /// <summary>Remembers a gyro scale for this controller (asset in the Editor, PlayerPrefs in a build).</summary>
    public void SetGyroScale(string controllerId, float scale)
    {
        if (string.IsNullOrEmpty(controllerId)) return;
#if UNITY_EDITOR
        int index = IndexOf(controllerId);
        Entry entry = new Entry { controllerId = controllerId, gyroScale = scale };
        if (index >= 0) controllers[index] = entry;
        else controllers.Add(entry);
        SaveAsset();
#else
        PlayerPrefs.SetFloat(PrefsPrefix + controllerId, scale);
        PlayerPrefs.Save();
#endif
    }

    /// <summary>Forgets this controller's gyro scale, so the hand's own setting applies again.</summary>
    public void ClearGyroScale(string controllerId)
    {
        if (string.IsNullOrEmpty(controllerId)) return;
#if UNITY_EDITOR
        int index = IndexOf(controllerId);
        if (index >= 0)
        {
            controllers.RemoveAt(index);
            SaveAsset();
        }
#else
        PlayerPrefs.DeleteKey(PrefsPrefix + controllerId);
        PlayerPrefs.Save();
#endif
    }

    private int IndexOf(string controllerId)
    {
        for (int i = 0; i < controllers.Count; i++)
            if (controllers[i].controllerId == controllerId) return i;
        return -1;
    }

#if UNITY_EDITOR
    private void SaveAsset()
    {
        if (!UnityEditor.EditorUtility.IsPersistent(this))
        {
            Debug.LogWarning("ControllerTuning: no asset at Resources/ControllerTuning, so the value lasts only for this session.");
            return;
        }
        UnityEditor.EditorUtility.SetDirty(this);
        UnityEditor.AssetDatabase.SaveAssetIfDirty(this);
    }
#endif
}
