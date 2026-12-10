using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The scene object of one player: their hand controllers (<see cref="JoyConCylinderMover"/>s
/// in its children), what the cameras look at, and optionally their own first-person camera.
/// <see cref="MinigamePlayers"/> spawns one per player and calls <see cref="Bind"/>.
/// </summary>
[DisallowMultipleComponent]
public class PlayerRig : MonoBehaviour
{
    [Tooltip("What shared, turn-based and team cameras frame (e.g. the avatar's head). Empty = this object.")]
    [SerializeField] private Transform viewTarget;
    [Tooltip("Rough size of the player for camera framing (meters).")]
    [SerializeField, Min(0.1f)] private float framingRadius = 1f;
    [Tooltip("Optional first-person camera inside this rig. Used full screen when this player plays alone or " +
             "has the turn, and as their view in split screen. Leave empty for third-person games.")]
    [SerializeField] private Camera ownCamera;
    [Tooltip("Renderers tinted with the player's color (cap, shirt, avatar body...).")]
    [SerializeField] private Renderer[] playerColorRenderers;
    [Tooltip("Hide the hand model a single-controller player does not use.")]
    [SerializeField] private bool hideUnusedHand = true;
    [Tooltip("The player's body (avatar): the other players and cameras see it, but this player's own camera " +
             "only gets its shadow, so it never blocks the first-person view.")]
    [SerializeField] private Renderer[] hiddenFromOwnCamera;

    private static readonly int ColorId = Shader.PropertyToID("_Color");
    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

    private readonly List<JoyConCylinderMover> movers = new List<JoyConCylinderMover>();
    private readonly List<JoyConInputSource> inputSources = new List<JoyConInputSource>();
    private readonly Dictionary<JoyConCylinderMover, bool> handVisible = new Dictionary<JoyConCylinderMover, bool>();
    private MaterialPropertyBlock block;
    private bool collected;

    public int PlayerIndex { get; private set; } = -1;
    public Player Player => PlayerRoster.Get(PlayerIndex);
    public Transform ViewTarget => viewTarget != null ? viewTarget : transform;
    public float FramingRadius => framingRadius;
    public Camera OwnCamera => ownCamera;
    public IReadOnlyList<JoyConCylinderMover> Movers { get { Collect(); return movers; } }

    /// <summary>The hand controller for this hand in this rig, or null.</summary>
    public JoyConCylinderMover Hand(bool leftHand)
    {
        Collect();
        foreach (JoyConCylinderMover mover in movers)
            if (mover.IsLeftController == leftHand) return mover;
        return null;
    }

    /// <summary>Sets the renderers tinted with the player's color (for rigs built in code).</summary>
    public void SetColorRenderers(params Renderer[] renderers)
    {
        playerColorRenderers = renderers;
        if (PlayerIndex >= 0) ApplyColor(PlayerRoster.ColorOf(PlayerIndex));
    }

    /// <summary>Sets the rig's own first-person camera (for rigs set up in code). Null = third-person rig.</summary>
    public void SetOwnCamera(Camera camera) => ownCamera = camera;

    /// <summary>Sets the body renderers this player's own camera does not draw (only their shadow), for rigs built in code.</summary>
    public void SetHiddenFromOwnCamera(params Renderer[] renderers)
    {
        RestoreOwnCameraHiding();
        hiddenFromOwnCamera = renderers;
    }

    // ---- Own body hidden from the own camera (built-in render pipeline callbacks) ----------------

    private UnityEngine.Rendering.ShadowCastingMode[] savedShadowModes;
    private bool hidingNow;

    protected virtual void OnEnable()
    {
        Camera.onPreCull += HideBodyForOwnCamera;
        Camera.onPostRender += ShowBodyAfterOwnCamera;
    }

    protected virtual void OnDisable()
    {
        Camera.onPreCull -= HideBodyForOwnCamera;
        Camera.onPostRender -= ShowBodyAfterOwnCamera;
        RestoreOwnCameraHiding();
    }

    private void HideBodyForOwnCamera(Camera camera)
    {
        if (hidingNow || camera == null || camera != ownCamera || hiddenFromOwnCamera == null || hiddenFromOwnCamera.Length == 0)
            return;
        if (savedShadowModes == null || savedShadowModes.Length != hiddenFromOwnCamera.Length)
            savedShadowModes = new UnityEngine.Rendering.ShadowCastingMode[hiddenFromOwnCamera.Length];
        for (int i = 0; i < hiddenFromOwnCamera.Length; i++)
        {
            Renderer body = hiddenFromOwnCamera[i];
            if (body == null) continue;
            savedShadowModes[i] = body.shadowCastingMode;
            body.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly;
        }
        hidingNow = true;
    }

    private void ShowBodyAfterOwnCamera(Camera camera)
    {
        if (camera == ownCamera) RestoreOwnCameraHiding();
    }

    private void RestoreOwnCameraHiding()
    {
        if (!hidingNow) return;
        hidingNow = false;
        if (hiddenFromOwnCamera == null || savedShadowModes == null) return;
        for (int i = 0; i < hiddenFromOwnCamera.Length && i < savedShadowModes.Length; i++)
            if (hiddenFromOwnCamera[i] != null) hiddenFromOwnCamera[i].shadowCastingMode = savedShadowModes[i];
    }

    /// <summary>Sets what the cameras frame and how big the player is (for rigs built in code).</summary>
    public void SetViewTarget(Transform target, float radius)
    {
        viewTarget = target;
        framingRadius = Mathf.Max(0.1f, radius);
    }

    /// <summary>Makes this rig player <paramref name="playerIndex"/>'s (0 = player 1): binds its controllers and color.</summary>
    public virtual void Bind(int playerIndex)
    {
        Collect();
        PlayerIndex = playerIndex;
        foreach (JoyConCylinderMover mover in movers) mover.PlayerIndex = playerIndex;
        foreach (JoyConInputSource source in inputSources) source.PlayerIndex = playerIndex;
        ApplyColor(PlayerRoster.ColorOf(playerIndex));
        name = $"{StripIndex(name)} (P{playerIndex + 1})";
    }

    /// <summary>
    /// Every controller this player holds is connected and, if asked, its gyro calibrated.
    /// A hand the player has no controller for (single-controller setup) is ignored.
    /// </summary>
    public bool IsReady(bool requireCalibration)
    {
        Player player = Player;
        if (player == null || !player.IsConnected) return false;
        Collect();
        foreach (JoyConCylinderMover mover in movers)
        {
            if (!player.HasHand(mover.IsLeftController)) continue;
            if (!mover.IsConnected || (requireCalibration && !mover.IsGyroCalibrated)) return false;
        }
        return true;
    }

    /// <summary>0..1, the slowest gyro calibration among the hands in use (1 when done or not needed).</summary>
    public float CalibrationProgress
    {
        get
        {
            Player player = Player;
            float progress = 1f;
            Collect();
            foreach (JoyConCylinderMover mover in movers)
                if (player != null && player.HasHand(mover.IsLeftController) && mover.IsConnected)
                    progress = Mathf.Min(progress, mover.GyroCalibrationProgress);
            return progress;
        }
    }

    /// <summary>Restarts the gyro calibration of the hands in use (the player must hold them still).</summary>
    public void Recalibrate()
    {
        Collect();
        foreach (JoyConCylinderMover mover in movers)
            if (mover.IsConnected) mover.RecalibrateControlPose();
    }

    protected virtual void LateUpdate()
    {
        if (!hideUnusedHand) return;
        Player player = Player;
        if (player == null) return;
        Collect();
        foreach (JoyConCylinderMover mover in movers)
        {
            bool visible = player.HasHand(mover.IsLeftController) || PlayerRoster.Setup == ControllerSetup.Pair;
            if (handVisible.TryGetValue(mover, out bool current) && current == visible) continue;
            handVisible[mover] = visible;
            // Parts a theme model replaces (e.g. the Joy-Con under a phone) stay hidden.
            mover.TryGetComponent(out ThemedHandModel skin);
            foreach (Renderer renderer in mover.GetComponentsInChildren<Renderer>(true))
                renderer.enabled = visible && (skin == null || !skin.IsHiding(renderer));
        }
    }

    /// <summary>Tints <see cref="playerColorRenderers"/>. Override for custom player looks.</summary>
    protected virtual void ApplyColor(Color color)
    {
        if (playerColorRenderers == null || playerColorRenderers.Length == 0) return;
        block ??= new MaterialPropertyBlock();
        foreach (Renderer renderer in playerColorRenderers)
        {
            if (renderer == null) continue;
            renderer.GetPropertyBlock(block);
            block.SetColor(ColorId, color);
            block.SetColor(BaseColorId, color);
            renderer.SetPropertyBlock(block);
        }
    }

    private void Collect()
    {
        if (collected) return;
        collected = true;
        GetComponentsInChildren(true, movers);
        GetComponentsInChildren(true, inputSources);
    }

    private static string StripIndex(string value)
    {
        int index = value.LastIndexOf(" (P", System.StringComparison.Ordinal);
        return index > 0 ? value.Substring(0, index) : value;
    }
}
