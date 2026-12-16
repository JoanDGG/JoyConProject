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
    /// <summary>
    /// The own camera looks out of the player's eyes (true) or from behind them (false, see
    /// <see cref="PlayerCameraView"/>). In first person it only draws the body's shadow and draws the
    /// own-camera-only parts; from behind it draws the body like any other camera.
    /// </summary>
    public bool FirstPersonView { get; set; } = true;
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

    /// <summary>Adds body renderers this player's own camera does not draw (only their shadow).</summary>
    public void AddHiddenFromOwnCamera(params Renderer[] renderers)
    {
        RestoreOwnCameraHiding();
        var all = new List<Renderer>();
        if (hiddenFromOwnCamera != null)
            foreach (Renderer renderer in hiddenFromOwnCamera)
                if (renderer != null) all.Add(renderer);
        if (renderers != null)
            foreach (Renderer renderer in renderers)
                if (renderer != null && !all.Contains(renderer)) all.Add(renderer);
        hiddenFromOwnCamera = all.ToArray();
    }

    /// <summary>Lets this player's own camera draw these renderers again.</summary>
    public void RemoveHiddenFromOwnCamera(params Renderer[] renderers)
    {
        if (hiddenFromOwnCamera == null || renderers == null) return;
        RestoreOwnCameraHiding();
        var kept = new List<Renderer>();
        foreach (Renderer renderer in hiddenFromOwnCamera)
            if (renderer != null && System.Array.IndexOf(renderers, renderer) < 0) kept.Add(renderer);
        hiddenFromOwnCamera = kept.ToArray();
    }

    /// <summary>
    /// Renderers only this player's own camera draws, e.g. the controllers' stand-in forearms when the
    /// others see a character's real arms. No arguments = none. Without an own camera they always show.
    /// </summary>
    public void SetOwnCameraOnly(params Renderer[] renderers)
    {
        ShowOwnCameraOnlyParts();
        ownCameraOnly = renderers ?? System.Array.Empty<Renderer>();
    }

    // ---- Own body hidden from the own camera (built-in render pipeline callbacks) ----------------

    private UnityEngine.Rendering.ShadowCastingMode[] savedShadowModes;
    private bool hidingNow;
    private Renderer[] ownCameraOnly = System.Array.Empty<Renderer>();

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
        ShowOwnCameraOnlyParts();
    }

    private void ShowOwnCameraOnlyParts()
    {
        foreach (Renderer renderer in ownCameraOnly)
            if (renderer != null) renderer.forceRenderingOff = false;
    }

    private void HideBodyForOwnCamera(Camera camera)
    {
        if (camera == null) return;
        bool firstPerson = camera == ownCamera && FirstPersonView;
        if (ownCamera != null)
            foreach (Renderer renderer in ownCameraOnly)
                if (renderer != null) renderer.forceRenderingOff = !firstPerson;
        if (hidingNow || !firstPerson || hiddenFromOwnCamera == null || hiddenFromOwnCamera.Length == 0)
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
        ShowOwnCameraOnlyParts();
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
        // The model in the hand was picked before this rig knew its player: use this player's own device.
        GameTheme theme = GameTheme.Active;
        if (theme != null && HeldDevices.Offered)
            foreach (ThemedHandModel hand in GetComponentsInChildren<ThemedHandModel>(true)) hand.Apply(theme);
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

    /// <summary>
    /// One hand's controller: whether this player uses it, is connected, its calibration (0..1, 1 = done or not
    /// needed) and whether it moved during calibration a moment ago.
    /// </summary>
    public bool HandState(bool leftHand, bool requireCalibration, out bool connected, out float progress, out bool shaken)
    {
        connected = shaken = false;
        progress = 0f;
        Player player = Player;
        if (player == null || !player.HasHand(leftHand)) return false;
        Collect();
        foreach (JoyConCylinderMover mover in movers)
        {
            if (mover.IsLeftController != leftHand) continue;
            connected = mover.IsConnected;
            progress = !connected ? 0f : requireCalibration ? mover.GyroCalibrationProgress : 1f;
            shaken = connected && ((requireCalibration && mover.IsCalibrationShaken) || mover.IsBeingMoved);
            return true;
        }
        return false;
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
            bool visible = IsHandInUse(mover);
            if (handVisible.TryGetValue(mover, out bool current) && current == visible) continue;
            handVisible[mover] = visible;
            // Parts a theme model replaces (e.g. the Joy-Con under a phone) stay hidden.
            mover.TryGetComponent(out ThemedHandModel skin);
            foreach (Renderer renderer in mover.GetComponentsInChildren<Renderer>(true))
                renderer.enabled = visible && (skin == null || !skin.IsHiding(renderer));
            // World-space UI in the hand (e.g. a phone's screen made with a Canvas) is not a Renderer.
            foreach (Canvas canvas in mover.GetComponentsInChildren<Canvas>(true))
                canvas.enabled = visible;
        }
    }

    /// <summary>
    /// The player holds this hand's controller: always with a pair of controllers, only their own hand
    /// with one controller. True while the rig has no player yet.
    /// </summary>
    public bool IsHandInUse(JoyConCylinderMover mover)
    {
        if (mover == null) return false;
        Player player = Player;
        return player == null || PlayerRoster.Setup == ControllerSetup.Pair || player.HasHand(mover.IsLeftController);
    }

    /// <summary>Re-applies which hands show on the next frame, e.g. after a model was added to a hand.</summary>
    public void RefreshHandVisibility() => handVisible.Clear();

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
