using UnityEngine;

/// <summary>
/// A small photo studio far below the scene for menus: a character with its own camera and lights,
/// rendered into a texture (show it with a RawImage). Only this camera sees the character (it lives on an
/// unused layer). Used by <see cref="CharacterCustomizer"/>.
/// </summary>
public sealed class CharacterPreviewStage
{
    private static readonly Vector3 StageOrigin = new Vector3(0f, -2000f, 0f);
    private const float FieldOfView = 24f;

    private readonly GameObject root;
    private readonly Camera camera;
    private readonly int layer;
    private GameObject model;
    private GameObject device;
    // The device stands to one side of the character, out of its shot.
    private static readonly Vector3 DeviceSpot = new Vector3(8f, 1f, 0f);
    private const float DeviceLength = 1f;
    private RenderTexture texture;
    private float height = 1.8f, middle = 0.9f;

    /// <summary>The character's turn, in degrees (0 = facing the camera).</summary>
    public float Yaw { get; set; }
    /// <summary>How close the camera is: 0 = the whole body, 1 = head and shoulders.</summary>
    public float Zoom { get; set; }
    /// <summary>What the camera sees (null until <see cref="Resize"/>).</summary>
    public RenderTexture Texture => texture;
    /// <summary>The character shown now, or null.</summary>
    public GameObject Model => model;
    /// <summary>Frame the held device (<see cref="ShowDevice"/>) instead of the character.</summary>
    public bool DeviceMode { get; set; }

    public CharacterPreviewStage(string name)
    {
        layer = UnusedLayer();
        root = new GameObject(name);
        root.transform.position = StageOrigin;

        var cameraObject = new GameObject("Preview Camera");
        cameraObject.transform.SetParent(root.transform, false);
        camera = cameraObject.AddComponent<Camera>();
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = new Color(0f, 0f, 0f, 0f);
        camera.cullingMask = 1 << layer;
        camera.fieldOfView = FieldOfView;
        camera.nearClipPlane = 0.05f;
        camera.farClipPlane = 30f;
        camera.allowHDR = false;
        camera.depth = -50f;
        camera.enabled = false;

        // Key light from the front right and a softer one from behind, for the outline.
        AddLight("Key Light", new Vector3(28f, -30f, 0f), new Color(1f, 0.97f, 0.92f), 1.15f);
        AddLight("Rim Light", new Vector3(20f, 150f, 0f), new Color(0.75f, 0.85f, 1f), 0.6f);
    }

    private void AddLight(string name, Vector3 euler, Color color, float intensity)
    {
        var lightObject = new GameObject(name);
        lightObject.transform.SetParent(root.transform, false);
        lightObject.transform.rotation = Quaternion.Euler(euler);
        Light light = lightObject.AddComponent<Light>();
        light.type = LightType.Directional;
        light.color = color;
        light.intensity = intensity;
        light.shadows = LightShadows.None;
        light.cullingMask = 1 << layer;
        light.renderMode = LightRenderMode.ForcePixel;
    }

    /// <summary>Makes the texture <paramref name="width"/> x <paramref name="height"/> pixels (if it isn't already).</summary>
    public void Resize(int width, int height)
    {
        width = Mathf.Clamp(width, 64, 2048);
        height = Mathf.Clamp(height, 64, 2048);
        if (texture != null && texture.width == width && texture.height == height) return;
        ReleaseTexture();
        texture = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB)
        {
            name = "Character Preview",
            antiAliasing = QualitySettings.antiAliasing > 1 ? QualitySettings.antiAliasing : 4,
        };
        texture.Create();
        camera.targetTexture = texture;
        camera.aspect = width / (float)height;
    }

    /// <summary>
    /// Shows <paramref name="prefab"/> with <paramref name="look"/>'s parts and <paramref name="shirt"/>
    /// (null = the model's own), with player <paramref name="playerIndex"/>'s number and color.
    /// </summary>
    public void Show(GameObject prefab, CharacterLook look, ShirtDesign shirt, int playerIndex)
    {
        Clear();
        if (prefab == null) return;
        model = PlayerAvatar.SpawnModel(prefab, root.transform, "Preview Character", true, null, animator =>
        {
            CharacterLooks.ApplyParts(animator.gameObject, look);
        });
        if (model == null) return;
        SetLayer(model.transform, layer);
        CharacterShirt.Dress(model, shirt, playerIndex);
        Measure();
        Place();
    }

    /// <summary>Puts <paramref name="shirt"/> on the character shown (e.g. after a color change).</summary>
    public void Dress(ShirtDesign shirt, int playerIndex)
    {
        if (model != null) CharacterShirt.Dress(model, shirt, playerIndex);
    }

    /// <summary>
    /// Puts <paramref name="prefab"/> (a hand model: top +Y, screen +Z, 1 unit long) on the stand, then lets
    /// <paramref name="paint"/> color it. Shown while <see cref="DeviceMode"/> is on.
    /// </summary>
    public void ShowDevice(GameObject prefab, System.Action<GameObject> paint = null)
    {
        ClearDevice();
        if (prefab == null) return;
        device = Object.Instantiate(prefab, root.transform, false);
        device.name = "Preview Device";
        device.transform.localPosition = DeviceSpot;
        device.transform.localScale = Vector3.one * DeviceLength;
        foreach (Collider collider in device.GetComponentsInChildren<Collider>(true)) collider.enabled = false;
        SetLayer(device.transform, layer);
        paint?.Invoke(device);
    }

    /// <summary>The device shown, or null.</summary>
    public GameObject Device => device;

    /// <summary>Removes the device.</summary>
    public void ClearDevice()
    {
        if (device != null)
        {
            device.SetActive(false);
            Object.Destroy(device);
        }
        device = null;
    }

    /// <summary>Removes the character.</summary>
    public void Clear()
    {
        if (model != null)
        {
            model.SetActive(false);
            Object.Destroy(model);
        }
        model = null;
    }

    /// <summary>Turns the character and frames it; call every frame while shown.</summary>
    public void Tick()
    {
        bool visible = (DeviceMode ? device != null : model != null) && texture != null;
        camera.enabled = visible;
        if (!visible) return;
        Place();
    }

    private void Place()
    {
        if (DeviceMode)
        {
            PlaceDevice();
            return;
        }
        if (model == null) return;
        model.transform.localRotation = Quaternion.Euler(0f, 180f + Yaw, 0f);
        // Whole body, or head and shoulders when zoomed in.
        float zoom = Mathf.Clamp01(Zoom);
        float frameHeight = Mathf.Lerp(height * 1.12f, height * 0.42f, zoom);
        float centerY = Mathf.Lerp(middle, height * 0.86f, zoom);
        float halfFov = camera.fieldOfView * 0.5f * Mathf.Deg2Rad;
        // Wide enough for the arms too on narrow pictures.
        float halfWidth = Mathf.Max(frameHeight * 0.5f, 0.55f * Mathf.Lerp(1f, 0.6f, zoom) / Mathf.Max(0.2f, camera.aspect));
        float distance = Mathf.Max(frameHeight * 0.5f, halfWidth) / Mathf.Tan(halfFov);
        Transform cameraTransform = camera.transform;
        cameraTransform.localPosition = new Vector3(0f, centerY + frameHeight * 0.06f, -distance);
        cameraTransform.LookAt(root.transform.TransformPoint(new Vector3(0f, centerY, 0f)));
    }

    /// <summary>The device, turning, a little tilted back, filling the picture.</summary>
    private void PlaceDevice()
    {
        if (device == null) return;
        device.transform.localRotation = Quaternion.AngleAxis(8f, Vector3.right) * Quaternion.Euler(0f, 180f + Yaw, 0f);
        float frameHeight = DeviceLength * 1.3f;
        float halfFov = camera.fieldOfView * 0.5f * Mathf.Deg2Rad;
        float halfWidth = Mathf.Max(frameHeight * 0.5f, DeviceLength * 0.42f / Mathf.Max(0.2f, camera.aspect));
        float distance = halfWidth / Mathf.Tan(halfFov);
        Transform cameraTransform = camera.transform;
        cameraTransform.localPosition = DeviceSpot + new Vector3(0f, frameHeight * 0.08f, -distance);
        cameraTransform.LookAt(root.transform.TransformPoint(DeviceSpot));
    }

    /// <summary>The character's height, from its parts' meshes as modelled (standing).</summary>
    private void Measure()
    {
        height = 1.8f;
        middle = 0.9f;
        float bottom = float.MaxValue, top = float.MinValue;
        Matrix4x4 toCharacter = model.transform.worldToLocalMatrix;
        foreach (SkinnedMeshRenderer renderer in model.GetComponentsInChildren<SkinnedMeshRenderer>())
        {
            if (!renderer.enabled || renderer.sharedMesh == null || renderer.sharedMesh.vertexCount == 0) continue;
            Bounds bounds = renderer.sharedMesh.bounds;
            Matrix4x4 matrix = toCharacter * renderer.transform.localToWorldMatrix;
            for (int corner = 0; corner < 8; corner++)
            {
                Vector3 point = bounds.center + Vector3.Scale(bounds.extents,
                    new Vector3((corner & 1) == 0 ? -1f : 1f, (corner & 2) == 0 ? -1f : 1f, (corner & 4) == 0 ? -1f : 1f));
                float y = matrix.MultiplyPoint3x4(point).y * model.transform.lossyScale.y;
                bottom = Mathf.Min(bottom, y);
                top = Mathf.Max(top, y);
            }
        }
        if (top - bottom < 0.3f || top > 10f) return;
        bottom = Mathf.Min(0f, bottom);
        height = top - bottom;
        middle = (top + bottom) * 0.5f;
    }

    /// <summary>Removes the stage and frees its texture.</summary>
    public void Dispose()
    {
        Clear();
        ClearDevice();
        ReleaseTexture();
        if (root != null) Object.Destroy(root);
    }

    private void ReleaseTexture()
    {
        if (texture == null) return;
        if (camera != null) camera.targetTexture = null;
        texture.Release();
        Object.Destroy(texture);
        texture = null;
    }

    private static void SetLayer(Transform transform, int layer)
    {
        transform.gameObject.layer = layer;
        foreach (Transform child in transform) SetLayer(child, layer);
    }

    /// <summary>A layer with no name (so nothing else in the scene uses it), counting down from 30.</summary>
    private static int UnusedLayer()
    {
        // 31 is left to the shirt numbers' one-off camera.
        for (int layer = 30; layer >= 8; layer--)
            if (string.IsNullOrEmpty(LayerMask.LayerToName(layer))) return layer;
        return 30;
    }
}
