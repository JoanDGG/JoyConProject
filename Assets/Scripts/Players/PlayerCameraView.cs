using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// <summary>
/// Lets each player switch their own camera between first person (out of their eyes) and third person
/// (behind and above their character). It only changes this player's view: the other players keep
/// theirs, and every camera still sees every character. The player presses <see cref="toggleButton"/>
/// (Y on the Joy-Con, Grip on ZapBox) during the game; the choice is remembered per player number.
/// <para>
/// The camera object (and the hands under it) stays where it is: only the view it renders from moves,
/// so the controllers, the hits and the character's hands work exactly the same in both views.
/// </para>
/// </summary>
[DefaultExecutionOrder(2000)] // After the rig, the character and any camera code moved things this frame.
[DisallowMultipleComponent]
public class PlayerCameraView : MonoBehaviour
{
    public enum View { FirstPerson, ThirdPerson }

    [Tooltip("The view a player starts with until they change it.")]
    [SerializeField] private View defaultView = View.FirstPerson;
    [Tooltip("Players may switch views with Toggle Button.")]
    [SerializeField] private bool allowToggle = true;
    [Tooltip("The button that switches views (on either of the player's controllers). Y on the Joy-Con, Grip on ZapBox.")]
    [SerializeField] private JoyConCylinderMover.FaceButton toggleButton = JoyConCylinderMover.FaceButton.Left;
    [Tooltip("Only while the game is being played (not in the menus or the lobby, where the button may do something else).")]
    [SerializeField] private bool onlyDuringMatch = true;
    [Tooltip("Remember each player's choice between games (by player number).")]
    [SerializeField] private bool rememberChoice = true;

    [Header("Third person")]
    [Tooltip("How far behind the eyes the camera goes (meters).")]
    [SerializeField, Min(0.3f)] private float distance = 2.4f;
    [Tooltip("How far above the eyes (meters).")]
    [SerializeField] private float height = 0.55f;
    [Tooltip("How far to the side (meters, + = right shoulder), so the character does not hide what is ahead.")]
    [SerializeField] private float sideOffset = 0.35f;
    [Tooltip("The camera looks at this point ahead of the eyes (meters ahead, meters up).")]
    [SerializeField] private Vector2 lookAhead = new Vector2(4f, -0.4f);
    [Tooltip("Seconds to move between the two views.")]
    [SerializeField, Min(0.01f)] private float transitionTime = 0.35f;
    [Tooltip("Walls and other colliders push the camera closer so it never goes through them.")]
    [SerializeField] private bool avoidWalls = true;
    [SerializeField] private LayerMask wallLayers = ~0;

    [Header("See-through crowd (third person)")]
    [Tooltip("Spectators the camera is inside of, or that stand between it and the player, dissolve in a dither " +
             "pattern (the Crowd/Instanced Spectator shader).")]
    [SerializeField] private bool seeThroughCrowd = true;
    [Tooltip("Spectators closer than x meters to the camera are hidden; farther than y, fully shown.")]
    [SerializeField] private Vector2 crowdFadeDistance = new Vector2(0.8f, 2.2f);
    [Tooltip("Radius (meters) of the clear tube from the camera to the player's character.")]
    [SerializeField, Min(0.05f)] private float crowdFadeRadius = 1.5f;

    [Header("See-through player (third person)")]
    [Tooltip("The player's own character turns see-through (a dither) while it hides the ball, or anything else " +
             "with a SeeThroughTarget, from their third-person camera. Only in their own view: the others see them solid.")]
    [SerializeField] private bool seeThroughSelf = true;
    [Tooltip("How see-through it gets: 0 = solid, 1 = invisible.")]
    [SerializeField, Range(0f, 1f)] private float selfSeeThrough = 0.65f;
    [Tooltip("Radius (meters) of the body, from the feet to the top of the head, when telling whether it hides the ball.")]
    [SerializeField, Min(0.05f)] private float selfRadius = 0.4f;
    [Tooltip("Seconds to fade in and out.")]
    [SerializeField, Min(0.01f)] private float selfFadeTime = 0.12f;

    private const string PrefsKey = "PlayerCameraView.P";
    private static readonly int SeeThroughId = Shader.PropertyToID("_SeeThrough");
    private static MaterialPropertyBlock seeThroughBlock;
    private static readonly RaycastHit[] Hits = new RaycastHit[16];
    private static readonly int CrowdFadeEyeId = Shader.PropertyToID("_CrowdFadeEye");
    private static readonly int CrowdFadeTargetId = Shader.PropertyToID("_CrowdFadeTarget");
    private static readonly int CrowdFadeNearId = Shader.PropertyToID("_CrowdFadeNear");
    private static readonly System.Collections.Generic.List<PlayerCameraView> Views =
        new System.Collections.Generic.List<PlayerCameraView>();

    private Vector3 viewPosition, viewTarget;

    private PlayerRig rig;
    private View view;
    private int viewOf = int.MinValue;
    private float blend; // 0 = first person, 1 = third person.
    private bool matrixSet;
    private MinigameStartMenu menu;
    private bool menuSearched;

    /// <summary>This player's view now.</summary>
    public View CurrentView => view;
    /// <summary>The player's view changed (rig, new view).</summary>
    public static event System.Action<PlayerRig, View> ViewChanged;

    /// <summary>Sets this player's view (and remembers it, if Remember Choice).</summary>
    public void SetView(View newView, bool instant = false)
    {
        bool changed = newView != view;
        view = newView;
        if (instant) blend = view == View.ThirdPerson ? 1f : 0f;
        if (rememberChoice) PlayerPrefs.SetInt(PrefsKey + PlayerNumber, (int)view);
        if (changed) ViewChanged?.Invoke(rig, view);
    }

    /// <summary>Players may switch views at all (Allow Toggle).</summary>
    public bool AllowsToggle => allowToggle;

    /// <summary>Players can switch views now (Allow Toggle, and a match is running if Only During Match).</summary>
    public bool CanToggleNow
    {
        get
        {
            if (!allowToggle || !isActiveAndEnabled) return false;
            if (!onlyDuringMatch) return true;
            if (!menuSearched)
            {
                menu = FindFirstObjectByType<MinigameStartMenu>();
                menuSearched = true;
            }
            return menu == null || menu.IsMatchRunning;
        }
    }

    /// <summary>The switch button, short, as it reads on this player's controller ("Y", "flecha izq.", "Grip"...).</summary>
    public string ToggleButtonLabel
    {
        get
        {
            MotionButton button = ToMotionButton(toggleButton);
            Player player = rig != null ? rig.Player ?? PlayerRoster.Get(0) : null;
            MotionDevice device = player?.Primary;
            if (device is SimulatedDevice simulated) return simulated.ButtonName(button);
            if (device != null && device.Family == ControllerFamily.ZapBox)
                return button switch
                {
                    MotionButton.Up => "Gatillo", MotionButton.Down => "B", MotionButton.Left => "Grip", _ => "A",
                };
            // A lone left Joy-Con has arrows where the right one has letters.
            bool leftOnly = device != null && device.IsLeftHand && (player.Right == null);
            return button switch
            {
                MotionButton.Up => leftOnly ? "Flecha arriba" : "X",
                MotionButton.Down => leftOnly ? "Flecha abajo" : "B",
                MotionButton.Left => leftOnly ? "Flecha izq." : "Y",
                _ => leftOnly ? "Flecha der." : "A",
            };
        }
    }

    /// <summary>Switches between first and third person.</summary>
    public void ToggleView() => SetView(view == View.FirstPerson ? View.ThirdPerson : View.FirstPerson);

    private int PlayerNumber => rig != null ? Mathf.Max(0, rig.PlayerIndex) : 0;

    private void Start()
    {
        rig = PlayerRigBuilder.EnsureRig(transform);
        LoadChoice();
    }

    private void OnEnable()
    {
        if (!Views.Contains(this)) Views.Add(this);
    }

    private void OnDisable()
    {
        SetSelfSeeThrough(0f);
        selfFade = 0f;
        Views.Remove(this);
        ResetCamera();
        if (rig != null) rig.FirstPersonView = true;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void HookCameras()
    {
        Views.Clear();
        Camera.onPreCull -= SetCrowdFade;
        Camera.onPreCull += SetCrowdFade;
        Camera.onPostRender -= ClearSelfSeeThrough;
        Camera.onPostRender += ClearSelfSeeThrough;
    }

    // ---- See-through player ------------------------------------------------------------------------

    private float selfFade; // 0 = solid, 1 = as see-through as Self See-Through.
    private PlayerAvatar avatar;
    private bool selfApplied;

    /// <summary>After a player's camera rendered: their character is solid again for the other cameras.</summary>
    private static void ClearSelfSeeThrough(Camera camera)
    {
        foreach (PlayerCameraView view in Views)
            if (view != null && view.selfApplied && view.rig != null && view.rig.OwnCamera == camera)
                view.SetSelfSeeThrough(0f);
    }

    private void SetSelfSeeThrough(float amount)
    {
        if (amount <= 0f && !selfApplied) return;
        Renderer[] body = avatar != null ? avatar.BodyRenderers : null;
        if (body == null)
        {
            selfApplied = false;
            return;
        }
        seeThroughBlock ??= new MaterialPropertyBlock();
        foreach (Renderer renderer in body)
        {
            if (renderer == null) continue;
            renderer.GetPropertyBlock(seeThroughBlock);
            seeThroughBlock.SetFloat(SeeThroughId, amount);
            renderer.SetPropertyBlock(seeThroughBlock);
        }
        selfApplied = amount > 0f;
    }

    /// <summary>Fades the character in or out, depending on whether it hides a target from <paramref name="eye"/>.</summary>
    private void UpdateSelfFade(Vector3 eye, Transform eyes)
    {
        bool hides = false;
        if (seeThroughSelf && SeeThroughTarget.All.Count > 0)
        {
            if (avatar == null) avatar = rig.GetComponentInChildren<PlayerAvatar>();
            if (avatar != null && avatar.Character != null)
            {
                Vector3 feet = avatar.Character.transform.position;
                Vector3 head = eyes.position + Vector3.up * 0.15f;
                hides = HidesATarget(eye, feet, head);
            }
        }
        float before = selfFade;
        selfFade = Mathf.MoveTowards(selfFade, hides ? 1f : 0f, Time.deltaTime / selfFadeTime);
        // Its materials may have changed since (a new character or shirt): make sure they can dither.
        if (before <= 0f && selfFade > 0f && avatar != null) avatar.PrepareSeeThrough();
    }

    private bool HidesATarget(Vector3 eye, Vector3 feet, Vector3 head)
    {
        foreach (SeeThroughTarget target in SeeThroughTarget.All)
        {
            if (target == null || !target.IsShowing) continue;
            Vector3 point = target.transform.position;
            ClosestPoints(eye, point, feet, head, out float along, out Vector3 onSight, out Vector3 onBody);
            // The body is in the line of sight, and in front of the target (not behind or beside it).
            if (along < 0.98f && (onSight - onBody).sqrMagnitude < Sqr(selfRadius + target.radius)) return true;
        }
        return false;
    }

    private static float Sqr(float value) => value * value;

    /// <summary>Closest points between segments a0-a1 and b0-b1; <paramref name="s"/> = where on a (0-1).</summary>
    private static void ClosestPoints(Vector3 a0, Vector3 a1, Vector3 b0, Vector3 b1, out float s,
        out Vector3 onA, out Vector3 onB)
    {
        Vector3 d1 = a1 - a0, d2 = b1 - b0, r = a0 - b0;
        float a = Vector3.Dot(d1, d1), e = Vector3.Dot(d2, d2), f = Vector3.Dot(d2, r);
        float t;
        if (a <= 1e-6f && e <= 1e-6f) { s = t = 0f; }
        else if (a <= 1e-6f) { s = 0f; t = Mathf.Clamp01(f / e); }
        else
        {
            float c = Vector3.Dot(d1, r);
            if (e <= 1e-6f) { t = 0f; s = Mathf.Clamp01(-c / a); }
            else
            {
                float b = Vector3.Dot(d1, d2);
                float denominator = a * e - b * b;
                s = denominator > 1e-6f ? Mathf.Clamp01((b * f - c * e) / denominator) : 0f;
                t = (b * s + f) / e;
                if (t < 0f) { t = 0f; s = Mathf.Clamp01(-c / a); }
                else if (t > 1f) { t = 1f; s = Mathf.Clamp01((b - c) / a); }
            }
        }
        onA = a0 + d1 * s;
        onB = b0 + d2 * t;
    }

    /// <summary>
    /// Right before each camera renders: a player's third-person camera tells the crowd shader where it sees
    /// from and where its player is, so the spectators in the way dissolve; every other camera turns that off.
    /// </summary>
    private static void SetCrowdFade(Camera camera)
    {
        foreach (PlayerCameraView view in Views)
        {
            if (view == null || !view.matrixSet || view.rig == null || view.rig.OwnCamera != camera)
                continue;
            view.SetSelfSeeThrough(Mathf.SmoothStep(0f, 1f, view.selfFade) * view.selfSeeThrough);
            if (!view.seeThroughCrowd) break;
            Vector3 eye = view.viewPosition, target = view.viewTarget;
            Shader.SetGlobalVector(CrowdFadeEyeId, new Vector4(eye.x, eye.y, eye.z, Mathf.SmoothStep(0f, 1f, view.blend)));
            Shader.SetGlobalVector(CrowdFadeTargetId, new Vector4(target.x, target.y, target.z, view.crowdFadeRadius));
            Shader.SetGlobalVector(CrowdFadeNearId, new Vector4(view.crowdFadeDistance.x,
                Mathf.Max(view.crowdFadeDistance.x + 0.01f, view.crowdFadeDistance.y), 0f, 0f));
            return;
        }
        Shader.SetGlobalVector(CrowdFadeEyeId, Vector4.zero);
    }

    /// <summary>The player of a copied rig is known only after it is bound: read their choice then.</summary>
    private void LoadChoice()
    {
        viewOf = PlayerNumber;
        int saved = rememberChoice ? PlayerPrefs.GetInt(PrefsKey + viewOf, (int)defaultView) : (int)defaultView;
        view = saved == (int)View.ThirdPerson ? View.ThirdPerson : View.FirstPerson;
        blend = view == View.ThirdPerson ? 1f : 0f;
    }

    private void Update()
    {
        if (rig == null) return;
        if (viewOf != PlayerNumber) LoadChoice();
        if (allowToggle && TogglePressed()) ToggleView();
    }

    private bool TogglePressed()
    {
        if (onlyDuringMatch)
        {
            if (!menuSearched)
            {
                menu = FindFirstObjectByType<MinigameStartMenu>();
                menuSearched = true;
            }
            if (menu != null && !menu.IsMatchRunning) return false;
        }
        Player player = rig.Player ?? PlayerRoster.Get(0);
        if (player != null && player.WasPressed(ToMotionButton(toggleButton))) return true;
#if ENABLE_INPUT_SYSTEM
        // Keyboard shortcut for testing without controllers: V switches player 1's view.
        if (PlayerNumber == 0 && Keyboard.current != null && Keyboard.current.vKey.wasPressedThisFrame) return true;
#endif
        return false;
    }

    private static MotionButton ToMotionButton(JoyConCylinderMover.FaceButton button) => button switch
    {
        JoyConCylinderMover.FaceButton.Up => MotionButton.Up,
        JoyConCylinderMover.FaceButton.Down => MotionButton.Down,
        JoyConCylinderMover.FaceButton.Left => MotionButton.Left,
        _ => MotionButton.Right,
    };

    private void LateUpdate()
    {
        if (rig == null) return;
        Camera camera = rig.OwnCamera;
        if (camera == null) return;
        float target = view == View.ThirdPerson ? 1f : 0f;
        blend = Mathf.MoveTowards(blend, target, Time.deltaTime / transitionTime);
        // The body shows as soon as the camera starts to leave the eyes.
        rig.FirstPersonView = blend < 0.05f;
        if (blend <= 0f)
        {
            selfFade = 0f;
            ResetCamera();
            return;
        }

        Transform eyes = camera.transform;
        Vector3 forward = Vector3.ProjectOnPlane(eyes.forward, Vector3.up);
        forward = forward.sqrMagnitude > 0.0001f ? forward.normalized : transform.forward;
        Vector3 right = Vector3.Cross(Vector3.up, forward);
        Vector3 behind = eyes.position - forward * distance + Vector3.up * height + right * sideOffset;
        if (avoidWalls) behind = KeepOutOfWalls(eyes.position, behind);
        Vector3 focus = eyes.position + forward * lookAhead.x + Vector3.up * lookAhead.y;
        Quaternion thirdRotation = Quaternion.LookRotation(focus - behind, Vector3.up);

        float t = Mathf.SmoothStep(0f, 1f, blend);
        Vector3 position = Vector3.Lerp(eyes.position, behind, t);
        Quaternion rotation = Quaternion.Slerp(eyes.rotation, thirdRotation, t);
        // Camera space looks down -z.
        camera.worldToCameraMatrix = Matrix4x4.Scale(new Vector3(1f, 1f, -1f)) *
                                     Matrix4x4.TRS(position, rotation, Vector3.one).inverse;
        matrixSet = true;
        // For the see-through crowd: the camera, and the player's chest.
        viewPosition = position;
        viewTarget = eyes.position - Vector3.up * 0.45f;
        UpdateSelfFade(position, eyes);
    }

    /// <summary>Pulls the camera in front of anything between the eyes and where it wants to be (not the player's own parts).</summary>
    private Vector3 KeepOutOfWalls(Vector3 from, Vector3 to)
    {
        Vector3 path = to - from;
        float length = path.magnitude;
        if (length < 0.01f) return to;
        const float radius = 0.2f;
        int count = Physics.SphereCastNonAlloc(from, radius, path / length, Hits, length, wallLayers, QueryTriggerInteraction.Ignore);
        float nearest = length;
        for (int i = 0; i < count; i++)
        {
            Collider hit = Hits[i].collider;
            if (hit == null || hit.transform.IsChildOf(transform) || Hits[i].distance <= 0f) continue;
            nearest = Mathf.Min(nearest, Hits[i].distance);
        }
        return from + path / length * Mathf.Max(0.3f, nearest);
    }

    private void ResetCamera()
    {
        if (!matrixSet) return;
        matrixSet = false;
        if (rig != null && rig.OwnCamera != null) rig.OwnCamera.ResetWorldToCameraMatrix();
    }
}
