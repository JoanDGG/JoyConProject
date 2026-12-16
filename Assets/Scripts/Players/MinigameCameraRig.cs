using System.Collections.Generic;
using Cinemachine;
using UnityEngine;

/// <summary>
/// Applies the camera layout that <see cref="MinigamePlayers"/> picks for the current number of
/// players, using Cinemachine:
/// <list type="bullet">
/// <item><b>One player / Turn based</b>: full screen on the active player. A rig with its own
/// first-person camera uses it; otherwise a camera follows the rig's view target.</item>
/// <item><b>Shared screen</b>: one camera that moves and zooms so every player stays on screen
/// (Cinemachine target group + framing). It keeps the main camera's viewing angle.</item>
/// <item><b>Split screen</b>: one view per player (2 = halves, 3-4 = quarters; with 3 players the
/// spare quarter can show the shared view).</item>
/// <item><b>Split screen per team</b>: one view per team, each framing its team's players.</item>
/// </list>
/// Split views need the layers "Camera P1" to "Camera P4" (added automatically in the Editor), so
/// each view's Cinemachine brain only sees its own virtual camera.
/// <para>Add it next to <see cref="MinigamePlayers"/>. Runs on unscaled time (works while paused).</para>
/// </summary>
[DisallowMultipleComponent]
public sealed class MinigameCameraRig : MonoBehaviour
{
    public const int MaxViews = 4;
    public const string ViewLayerPrefix = "Camera P";

    [Tooltip("World camera used for shared, turn-based and team views. Empty = the main camera, unless " +
             "it belongs to a player's rig (then a new camera is created at its pose).")]
    [SerializeField] private Camera mainCamera;

    [Header("Shared screen")]
    [Tooltip("Part of the screen the group of players fills (0-1).")]
    [SerializeField, Range(0.2f, 1f)] private float sharedFramingSize = 0.7f;
    [Tooltip("Closest and farthest the shared camera may get to the players (meters).")]
    [SerializeField] private Vector2 sharedDistanceRange = new Vector2(5f, 40f);
    [Tooltip("Seconds the shared camera takes to catch up when players move.")]
    [SerializeField, Min(0f)] private float sharedDamping = 0.6f;

    [Header("Following one player")]
    [Tooltip("Camera position relative to the player, measured along the main camera's facing (x right, y up, z forward).")]
    [SerializeField] private Vector3 followOffset = new Vector3(0f, 3.5f, -6f);
    [Tooltip("Point the camera aims at, relative to the player's view target.")]
    [SerializeField] private Vector3 followLookOffset = new Vector3(0f, 1f, 0f);
    [SerializeField, Min(0f)] private float followDamping = 0.4f;

    [Header("Split screen")]
    [Tooltip("Two views side by side (true) or one above the other (false).")]
    [SerializeField] private bool splitSideBySide = true;
    [Tooltip("With 3 players, show the shared view in the spare quarter (otherwise it stays black).")]
    [SerializeField] private bool overviewInSpareQuarter = true;
    [Tooltip("Width of the black line between views (fraction of the screen).")]
    [SerializeField, Range(0f, 0.02f)] private float dividerWidth = 0.003f;
    [Tooltip("Write each player's name, in their color, in a corner of their view, so everyone knows which part of the screen is theirs.")]
    [SerializeField] private bool showPlayerNames = true;
    [Tooltip("Mirror the split left ↔ right: player 1 gets the right half (or the top-right quarter), player 2 the left. " +
             "Matches players sitting with player 1 on the right. The lobby cards follow the same order.")]
    [SerializeField] private bool playerOneOnRight;

    [Header("Screen area names (lobby)")]
    [SerializeField] private string leftName = "izquierda";
    [SerializeField] private string rightName = "derecha";
    [SerializeField] private string topName = "arriba";
    [SerializeField] private string bottomName = "abajo";

    [Header("Transitions")]
    [Tooltip("Seconds of the blend when the turn passes to another player.")]
    [SerializeField, Min(0f)] private float blendSeconds = 0.8f;

    /// <summary>The layout was (re)applied: player count, turn or teams changed.</summary>
    public event System.Action LayoutApplied;

    private MinigamePlayers players;
    private Transform root;
    private CinemachineTargetGroup sharedGroup;
    private CinemachineVirtualCamera sharedCamera;
    private readonly List<CinemachineVirtualCamera> followCameras = new List<CinemachineVirtualCamera>();
    private readonly List<CinemachineTargetGroup> teamGroups = new List<CinemachineTargetGroup>();
    private readonly List<CinemachineVirtualCamera> teamCameras = new List<CinemachineVirtualCamera>();
    private readonly Camera[] views = new Camera[MaxViews];
    private Camera background;
    private readonly int[] viewLayers = new int[MaxViews];
    private int viewLayerMask;
    private bool layersReady, warnedLayers, initialized;
    private Quaternion facing = Quaternion.identity;
    private readonly Rect[] playerRects = new Rect[PlayerRoster.MaxSupportedPlayers];
    private readonly Camera[] playerCameras = new Camera[PlayerRoster.MaxSupportedPlayers];
    private int appliedCount = -1, appliedActive = -1;
    private CameraLayout appliedLayout;

    /// <summary>The layout in use right now.</summary>
    public CameraLayout CurrentLayout { get; private set; }

    /// <summary>The screen area (viewport, 0-1) where this player is seen. Full screen unless split.</summary>
    public Rect ViewportOf(int player) => player >= 0 && player < playerRects.Length && playerRects[player].width > 0f
        ? playerRects[player] : new Rect(0f, 0f, 1f, 1f);

    /// <summary>The camera that shows this player (for world-to-screen, per-player HUDs...).</summary>
    public Camera CameraOf(int player) => player >= 0 && player < playerCameras.Length && playerCameras[player] != null
        ? playerCameras[player] : mainCamera;

    private void Start()
    {
        players = GetComponent<MinigamePlayers>();
        if (players == null)
        {
            Debug.LogWarning($"{name}: MinigameCameraRig needs a MinigamePlayers on the same object.", this);
            enabled = false;
            return;
        }
        players.EnsureConfigured();
        players.RigsChanged += Apply;
        players.TurnChanged += HandleTurnChanged;
        PlayerRoster.Changed += Apply;
        Apply();
    }

    private void OnDestroy()
    {
        if (players != null)
        {
            players.RigsChanged -= Apply;
            players.TurnChanged -= HandleTurnChanged;
        }
        PlayerRoster.Changed -= Apply;
    }

    private void HandleTurnChanged(int player) => Apply();

    private void LateUpdate()
    {
        // Safety net: re-apply if something changed without an event (e.g. a rig was destroyed).
        if (players != null && (players.PlayerCount != appliedCount || players.ActivePlayer != appliedActive))
            Apply();
    }

    // ---- Layout ----------------------------------------------------------------------------------

    /// <summary>Re-applies the layout for the current players, turn and teams.</summary>
    public void Apply()
    {
        if (players == null || !isActiveAndEnabled) return;
        if (!initialized) Initialize();

        int count = players.PlayerCount;
        CameraLayout layout = players.CurrentLayout;
        if ((layout == CameraLayout.SplitScreen || layout == CameraLayout.SplitByTeam) && !layersReady)
        {
            if (!warnedLayers)
            {
                warnedLayers = true;
                Debug.LogWarning($"Split screen needs the layers '{ViewLayerPrefix}1' to '{ViewLayerPrefix}{MaxViews}' " +
                                 "(Project Settings > Tags and Layers). Using the shared screen instead.", this);
            }
            layout = CameraLayout.SharedScreen;
        }
        if (layout == CameraLayout.SplitScreen && count > MaxViews)
            layout = players.TeamCount > 1 ? CameraLayout.SplitByTeam : CameraLayout.SharedScreen;

        bool layoutChanged = layout != appliedLayout || count != appliedCount;
        appliedLayout = layout;
        appliedCount = count;
        appliedActive = players.ActivePlayer;
        CurrentLayout = layout;

        for (int i = 0; i < playerRects.Length; i++)
        {
            playerRects[i] = new Rect(0f, 0f, 1f, 1f);
            playerCameras[i] = null;
        }
        UpdateGroups();
        DisableAllViews();

        switch (layout)
        {
            case CameraLayout.SharedScreen: ApplyShared(); break;
            case CameraLayout.TurnBased: ApplyTurnBased(); break;
            case CameraLayout.SplitScreen: ApplySplit(count); break;
            case CameraLayout.SplitByTeam: ApplyTeams(); break;
        }
        // A new layout starts straight on its cameras; blends are only for turns within a layout.
        if (layoutChanged) SnapLiveCameras();
        if (layoutChanged && layout == CameraLayout.SplitScreen) LogSplit(count);
        LayoutApplied?.Invoke();
    }

    /// <summary>Which camera shows which player where (to check split screens in the Console).</summary>
    private void LogSplit(int count)
    {
        var text = new System.Text.StringBuilder($"{name}: split screen for {count} players.");
        for (int i = 0; i < count && i < MaxViews; i++)
        {
            Rect rect = playerRects[i];
            string side = count == 2 && splitSideBySide ? (rect.x < 0.25f ? "left" : "right")
                : count == 2 ? (rect.y > 0.25f ? "top" : "bottom")
                : $"x {rect.x:0.##}, y {rect.y:0.##}";
            Camera camera = playerCameras[i];
            text.Append($"\n  {PlayerRoster.NameOf(i)} ({side}): camera '{(camera != null ? camera.name : "none")}'" +
                        $" of rig '{(players.RigOf(i) != null ? players.RigOf(i).name : "none")}'");
        }
        Debug.Log(text.ToString(), this);
    }

    private GUIStyle nameStyle;

    // Player names on split views. IMGUI keeps it free of any canvas setup; it draws over everything.
    private void OnGUI()
    {
        if (!showPlayerNames || players == null || Event.current.type != EventType.Repaint) return;
        if (CurrentLayout != CameraLayout.SplitScreen || players.PlayerCount < 2) return;
        nameStyle ??= new GUIStyle(GUI.skin.label) { richText = true, fontStyle = FontStyle.Bold };
        nameStyle.fontSize = Mathf.Max(12, Mathf.RoundToInt(Screen.height * 0.03f));
        float margin = Screen.height * 0.015f;
        for (int i = 0; i < players.PlayerCount && i < MaxViews; i++)
        {
            Rect view = playerRects[i];
            // Viewport rects start at the bottom; GUI starts at the top.
            var screen = new Rect(view.x * Screen.width, (1f - view.yMax) * Screen.height,
                view.width * Screen.width, view.height * Screen.height);
            string label = PlayerRoster.NameOf(i);
            Vector2 size = nameStyle.CalcSize(new GUIContent(label));
            var box = new Rect(screen.x + margin, screen.y + margin, size.x + margin * 2f, size.y + margin * 0.5f);
            Color previous = GUI.color;
            GUI.color = new Color(0f, 0f, 0f, 0.55f);
            GUI.DrawTexture(box, Texture2D.whiteTexture);
            GUI.color = PlayerRoster.ColorOf(i);
            GUI.Label(new Rect(box.x + margin, box.y + margin * 0.25f, size.x, size.y), label, nameStyle);
            GUI.color = previous;
        }
    }

    private void ApplyShared()
    {
        Camera view = UseView(0, new Rect(0f, 0f, 1f, 1f));
        ShowVirtualCamera(sharedCamera, 0, 20);
        for (int i = 0; i < players.PlayerCount; i++) playerCameras[i] = view;
    }

    private void ApplyTurnBased()
    {
        int active = players.ActivePlayer;
        PlayerRig rig = players.RigOf(active);
        if (rig != null && rig.OwnCamera != null)
        {
            // First-person turn: the active player's own camera, full screen.
            UseOwnCamera(rig.OwnCamera, new Rect(0f, 0f, 1f, 1f));
            for (int i = 0; i < players.PlayerCount; i++) playerCameras[i] = rig.OwnCamera;
            return;
        }

        Camera view = UseView(0, new Rect(0f, 0f, 1f, 1f));
        for (int i = 0; i < players.PlayerCount; i++)
        {
            CinemachineVirtualCamera follow = FollowCamera(i);
            if (follow == null) continue;
            // Every player's camera stays live so the brain blends from the last turn to the new one.
            ShowVirtualCamera(follow, 0, i == active ? 20 : 10);
            playerCameras[i] = view;
        }
    }

    private void ApplySplit(int count)
    {
        Rect[] rects = SplitRects(count);
        for (int i = 0; i < count && i < MaxViews; i++)
        {
            playerRects[i] = rects[i];
            PlayerRig rig = players.RigOf(i);
            if (rig != null && rig.OwnCamera != null)
            {
                UseOwnCamera(rig.OwnCamera, rects[i]);
                playerCameras[i] = rig.OwnCamera;
                continue;
            }
            playerCameras[i] = UseView(i, rects[i]);
            ShowVirtualCamera(FollowCamera(i), i, 20);
        }
        if (count == 3 && overviewInSpareQuarter)
        {
            UseView(3, rects[3]);
            ShowVirtualCamera(sharedCamera, 3, 20);
        }
        EnableBackground(true);
    }

    private void ApplyTeams()
    {
        int teams = Mathf.Clamp(players.TeamCount, 1, MaxViews);
        Rect[] rects = SplitRects(teams);
        for (int team = 0; team < teams; team++)
        {
            Camera view = UseView(team, rects[team]);
            ShowVirtualCamera(TeamCamera(team), team, 20);
            for (int i = 0; i < players.PlayerCount; i++)
            {
                Player player = PlayerRoster.Get(i);
                if (player == null || player.Team != team) continue;
                playerRects[i] = rects[team];
                playerCameras[i] = view;
            }
        }
        if (teams == 3 && overviewInSpareQuarter)
        {
            UseView(3, rects[3]);
            ShowVirtualCamera(sharedCamera, 3, 20);
        }
        EnableBackground(teams > 1);
    }

    /// <summary>Screen areas for 1-4 views: halves for 2, quarters for 3-4 (player 1 top left).</summary>
    private Rect[] SplitRects(int count)
    {
        float g = dividerWidth * 0.5f;
        if (count <= 1) return new[] { new Rect(0f, 0f, 1f, 1f), default, default, default };
        Rect[] rects;
        if (count == 2)
        {
            rects = splitSideBySide
                ? new[] { new Rect(0f, 0f, 0.5f - g, 1f), new Rect(0.5f + g, 0f, 0.5f - g, 1f), default, default }
                : new[] { new Rect(0f, 0.5f + g, 1f, 0.5f - g), new Rect(0f, 0f, 1f, 0.5f - g), default, default };
        }
        else
        {
            rects = new[]
            {
                new Rect(0f, 0.5f + g, 0.5f - g, 0.5f - g), new Rect(0.5f + g, 0.5f + g, 0.5f - g, 0.5f - g),
                new Rect(0f, 0f, 0.5f - g, 0.5f - g), new Rect(0.5f + g, 0f, 0.5f - g, 0.5f - g),
            };
        }
        if (playerOneOnRight)
            for (int i = 0; i < rects.Length; i++)
                if (rects[i].width > 0f) rects[i].x = 1f - rects[i].x - rects[i].width;
        return rects;
    }

    /// <summary>
    /// Player 1 gets the right half (or top-right quarter) of split screens. Set it before the match
    /// (e.g. from the minigame's Awake); changing it re-applies the layout.
    /// </summary>
    public bool PlayerOneOnRight
    {
        get => playerOneOnRight;
        set
        {
            if (playerOneOnRight == value) return;
            playerOneOnRight = value;
            if (initialized) Apply();
        }
    }

    /// <summary>
    /// Where this player's view will be with this many players ("izquierda", "arriba derecha"...), or
    /// null when the screen is not split per player. For lobbies, before the match.
    /// </summary>
    public string ScreenAreaName(int player, int playerCount)
    {
        if (players == null) players = GetComponent<MinigamePlayers>();
        if (players == null || playerCount < 2 || playerCount > MaxViews || player < 0 || player >= playerCount) return null;
        if (players.LayoutFor(playerCount) != CameraLayout.SplitScreen) return null;
        Rect rect = SplitRects(playerCount)[player];
        string horizontal = rect.width < 0.75f ? (rect.center.x < 0.5f ? leftName : rightName) : null;
        string vertical = rect.height < 0.75f ? (rect.center.y > 0.5f ? topName : bottomName) : null;
        if (horizontal != null && vertical != null) return $"{vertical} {horizontal}";
        return horizontal ?? vertical;
    }

    // ---- Views (output cameras) ------------------------------------------------------------------

    private void Initialize()
    {
        initialized = true;
        root = new GameObject("Camera Rig (runtime)").transform;
        root.SetParent(transform, false);

        layersReady = true;
        viewLayerMask = 0;
        for (int i = 0; i < MaxViews; i++)
        {
            viewLayers[i] = LayerMask.NameToLayer(ViewLayerPrefix + (i + 1));
            if (viewLayers[i] < 0) layersReady = false;
            else viewLayerMask |= 1 << viewLayers[i];
        }
        if (!layersReady) viewLayers[0] = 0; // single view: any layer works

        if (mainCamera == null) mainCamera = FindWorldCamera();
        facing = Quaternion.Euler(0f, mainCamera.transform.eulerAngles.y, 0f);
        views[0] = mainCamera;

        sharedGroup = NewGroup("Shared Group");
        sharedCamera = NewVirtualCamera("Shared View", mainCamera.transform.position, mainCamera.transform.rotation);
        var framing = sharedCamera.AddCinemachineComponent<CinemachineFramingTransposer>();
        framing.m_GroupFramingMode = CinemachineFramingTransposer.FramingMode.HorizontalAndVertical;
        framing.m_AdjustmentMode = CinemachineFramingTransposer.AdjustmentMode.DollyThenZoom;
        framing.m_GroupFramingSize = sharedFramingSize;
        framing.m_MinimumDistance = sharedDistanceRange.x;
        framing.m_MaximumDistance = Mathf.Max(sharedDistanceRange.x, sharedDistanceRange.y);
        framing.m_MinimumFOV = Mathf.Max(5f, mainCamera.fieldOfView * 0.5f);
        framing.m_MaximumFOV = Mathf.Max(framing.m_MinimumFOV, mainCamera.fieldOfView);
        framing.m_CameraDistance = Mathf.Clamp(10f, framing.m_MinimumDistance, framing.m_MaximumDistance);
        framing.m_XDamping = framing.m_YDamping = framing.m_ZDamping = sharedDamping;
        framing.m_DeadZoneWidth = framing.m_DeadZoneHeight = 0f;
        sharedCamera.Follow = sharedGroup.transform;
    }

    /// <summary>The scene's world camera, or a new one when the main camera is a player's own camera.</summary>
    private Camera FindWorldCamera()
    {
        Camera main = Camera.main;
        bool ownedByRig = main != null && main.GetComponentInParent<PlayerRig>() != null;
        if (main != null && !ownedByRig) return main;

        var created = new GameObject("Shared Camera").AddComponent<Camera>();
        created.transform.SetParent(root, false);
        if (main != null)
        {
            created.CopyFrom(main);
            created.transform.SetPositionAndRotation(main.transform.position, main.transform.rotation);
        }
        else created.transform.SetPositionAndRotation(transform.position + new Vector3(0f, 8f, -10f), Quaternion.Euler(35f, 0f, 0f));
        created.enabled = false;
        return created;
    }

    private Camera UseView(int index, Rect rect)
    {
        Camera view = views[index];
        if (view == null)
        {
            view = new GameObject($"View {index + 1}").AddComponent<Camera>();
            view.transform.SetParent(root, false);
            view.CopyFrom(mainCamera);
            views[index] = view;
        }
        if (view.GetComponent<CinemachineBrain>() == null)
        {
            CinemachineBrain brain = view.gameObject.AddComponent<CinemachineBrain>();
            brain.m_IgnoreTimeScale = true;
            brain.m_DefaultBlend = new CinemachineBlendDefinition(CinemachineBlendDefinition.Style.EaseInOut, blendSeconds);
        }
        // Each view's brain only sees the virtual cameras on its own layer.
        int baseMask = mainCamera.cullingMask & ~viewLayerMask;
        view.cullingMask = baseMask | (1 << viewLayers[index]);
        view.rect = rect;
        view.enabled = true;
        return view;
    }

    private void UseOwnCamera(Camera own, Rect rect)
    {
        own.rect = rect;
        own.enabled = true;
    }

    private void DisableAllViews()
    {
        for (int i = 0; i < MaxViews; i++)
            if (views[i] != null) views[i].enabled = false;
        foreach (PlayerRig rig in players.Rigs)
            if (rig != null && rig.OwnCamera != null) rig.OwnCamera.enabled = false;
        EnableBackground(false);

        SetLive(sharedCamera, false);
        foreach (CinemachineVirtualCamera follow in followCameras) SetLive(follow, false);
        foreach (CinemachineVirtualCamera teamCamera in teamCameras) SetLive(teamCamera, false);
    }

    /// <summary>A black camera behind split views, so the gaps and a spare quarter are not left undrawn.</summary>
    private void EnableBackground(bool on)
    {
        if (background == null)
        {
            if (!on) return;
            background = new GameObject("Split Background").AddComponent<Camera>();
            background.transform.SetParent(root, false);
            background.clearFlags = CameraClearFlags.SolidColor;
            background.backgroundColor = Color.black;
            background.cullingMask = 0;
            background.depth = -100f;
        }
        background.enabled = on;
    }

    private void SnapLiveCameras()
    {
        foreach (CinemachineVirtualCameraBase vcam in root.GetComponentsInChildren<CinemachineVirtualCameraBase>())
            vcam.PreviousStateIsValid = false;
    }

    // ---- Virtual cameras -------------------------------------------------------------------------

    private void ShowVirtualCamera(CinemachineVirtualCamera vcam, int viewIndex, int priority)
    {
        if (vcam == null) return;
        vcam.gameObject.layer = viewLayers[viewIndex];
        vcam.Priority = priority;
        SetLive(vcam, true);
    }

    private static void SetLive(CinemachineVirtualCamera vcam, bool live)
    {
        if (vcam != null && vcam.gameObject.activeSelf != live) vcam.gameObject.SetActive(live);
    }

    private CinemachineVirtualCamera FollowCamera(int player)
    {
        PlayerRig rig = players.RigOf(player);
        if (rig == null) return null;
        while (followCameras.Count <= player) followCameras.Add(null);
        CinemachineVirtualCamera vcam = followCameras[player];
        if (vcam == null)
        {
            Vector3 offset = facing * followOffset;
            vcam = NewVirtualCamera($"Follow P{player + 1}", rig.ViewTarget.position + offset,
                Quaternion.LookRotation(-offset.normalized + Vector3.down * 0.0001f));
            var body = vcam.AddCinemachineComponent<CinemachineTransposer>();
            body.m_BindingMode = CinemachineTransposer.BindingMode.WorldSpace;
            body.m_FollowOffset = offset;
            body.m_XDamping = body.m_YDamping = body.m_ZDamping = followDamping;
            var aim = vcam.AddCinemachineComponent<CinemachineComposer>();
            aim.m_TrackedObjectOffset = followLookOffset;
            aim.m_HorizontalDamping = aim.m_VerticalDamping = followDamping;
            followCameras[player] = vcam;
        }
        vcam.Follow = rig.ViewTarget;
        vcam.LookAt = rig.ViewTarget;
        return vcam;
    }

    private CinemachineVirtualCamera TeamCamera(int team)
    {
        while (teamCameras.Count <= team)
        {
            int index = teamCameras.Count;
            CinemachineTargetGroup group = NewGroup($"Team {index + 1} Group");
            teamGroups.Add(group);
            CinemachineVirtualCamera vcam = NewVirtualCamera($"Team {index + 1} View",
                mainCamera.transform.position, mainCamera.transform.rotation);
            CinemachineFramingTransposer source = sharedCamera.GetCinemachineComponent<CinemachineFramingTransposer>();
            var framing = vcam.AddCinemachineComponent<CinemachineFramingTransposer>();
            framing.m_GroupFramingMode = source.m_GroupFramingMode;
            framing.m_AdjustmentMode = source.m_AdjustmentMode;
            framing.m_GroupFramingSize = source.m_GroupFramingSize;
            framing.m_MinimumDistance = source.m_MinimumDistance;
            framing.m_MaximumDistance = source.m_MaximumDistance;
            framing.m_MinimumFOV = source.m_MinimumFOV;
            framing.m_MaximumFOV = source.m_MaximumFOV;
            framing.m_CameraDistance = source.m_CameraDistance;
            framing.m_XDamping = framing.m_YDamping = framing.m_ZDamping = sharedDamping;
            framing.m_DeadZoneWidth = framing.m_DeadZoneHeight = 0f;
            vcam.Follow = group.transform;
            teamCameras.Add(vcam);
        }
        return teamCameras[team];
    }

    private CinemachineVirtualCamera NewVirtualCamera(string objectName, Vector3 position, Quaternion rotation)
    {
        var go = new GameObject(objectName);
        go.transform.SetParent(root, false);
        go.transform.SetPositionAndRotation(position, rotation);
        go.SetActive(false);
        var vcam = go.AddComponent<CinemachineVirtualCamera>();
        vcam.m_Lens = LensSettings.FromCamera(mainCamera);
        return vcam;
    }

    private CinemachineTargetGroup NewGroup(string objectName)
    {
        var go = new GameObject(objectName);
        go.transform.SetParent(root, false);
        var group = go.AddComponent<CinemachineTargetGroup>();
        group.m_UpdateMethod = CinemachineTargetGroup.UpdateMethod.LateUpdate;
        return group;
    }

    /// <summary>Fills the shared group with every player and each team group with its players.</summary>
    private void UpdateGroups()
    {
        var all = new List<CinemachineTargetGroup.Target>();
        var byTeam = new List<CinemachineTargetGroup.Target>[MaxViews];
        for (int i = 0; i < players.PlayerCount; i++)
        {
            PlayerRig rig = players.RigOf(i);
            if (rig == null) continue;
            var target = new CinemachineTargetGroup.Target { target = rig.ViewTarget, weight = 1f, radius = rig.FramingRadius };
            all.Add(target);
            Player player = PlayerRoster.Get(i);
            int team = player != null ? Mathf.Clamp(player.Team, 0, MaxViews - 1) : 0;
            (byTeam[team] ??= new List<CinemachineTargetGroup.Target>()).Add(target);
        }
        sharedGroup.m_Targets = all.ToArray();
        for (int team = 0; team < Mathf.Min(players.TeamCount, MaxViews); team++)
        {
            TeamCamera(team);
            teamGroups[team].m_Targets = byTeam[team] != null ? byTeam[team].ToArray() : System.Array.Empty<CinemachineTargetGroup.Target>();
        }
    }

}
