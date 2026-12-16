using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Makes a humanoid character the body of a player. It stands under the player's camera, walks with
/// the player's movement (the Animator's walk/strafe blend) and reaches for the hand controllers with
/// IK, so its hands close around the Joy-Con (or the theme's phone) and follow every swing.
/// <see cref="PlayerAvatar"/> adds it to the character it spawns; add it to a character prefab yourself
/// to tune that character. Its Animator Controller needs <b>IK Pass</b> on in the base layer.
/// With a <b>stand-in</b> (e.g. an AI opponent's capsule, see <see cref="CharacterStandIn"/>) it follows
/// that object instead and its hands hold the targets it is given.
/// </summary>
[DefaultExecutionOrder(1000)] // After the controllers and the minigame moved the player this frame.
[RequireComponent(typeof(Animator))]
[DisallowMultipleComponent]
public class PlayerCharacterDriver : MonoBehaviour
{
    [Header("Placement")]
    [Tooltip("The rig this character is the body of. Empty = the PlayerRig above it.")]
    [SerializeField] private PlayerRig rig;
    [Tooltip("Where the player's eyes are (their camera). Empty = the rig's own camera, or the rig itself.")]
    [SerializeField] private Transform eyes;
    [Tooltip("Scales the character so its eyes are at the camera's height (the hands are placed for that height).")]
    [SerializeField] private bool matchEyeHeight = true;
    [Tooltip("Eyes above the head bone, in meters of the unscaled character.")]
    [SerializeField] private float eyesAboveHeadBone = 0.08f;
    [Tooltip("The body steps forward (up to this, in meters) when the controllers are further ahead than its arms " +
             "reach. The player's own camera never shows the body, only its shadow.")]
    [SerializeField, Range(0f, 1f)] private float maxStepForward = 0.45f;
    [Tooltip("How fast the body turns to where the player looks (degrees per second).")]
    [SerializeField, Min(0f)] private float turnSpeed = 360f;

    [Header("Stand-in (characters that are not players)")]
    [Tooltip("Follow this object instead of a player (e.g. an AI opponent's capsule): stand where it stands, face " +
             "where it faces. Empty = a player's character.")]
    [SerializeField] private Transform standIn;
    [Tooltip("What the stand-in's left hand holds like a controller (empty = the hand plays the animation).")]
    [SerializeField] private Transform leftHandTarget;
    [Tooltip("What the stand-in's right hand holds like a controller (empty = the hand plays the animation).")]
    [SerializeField] private Transform rightHandTarget;
    [Tooltip("What the head looks at (e.g. the ball). Empty = where the player or the stand-in looks.")]
    [SerializeField] private Transform lookAt;

    [Header("Walking (Animator parameters)")]
    [Tooltip("Float: -1 left .. 1 right. Empty = not used.")]
    [SerializeField] private string sidewaysParameter = "Hor";
    [Tooltip("Float: -1 back .. 1 forward. Empty = not used.")]
    [SerializeField] private string forwardParameter = "Vert";
    [Tooltip("Float: 0 walk .. 1 run. Empty = not used.")]
    [SerializeField] private string runParameter = "State";
    [Tooltip("Speed (m/s) that plays the full walk animation.")]
    [SerializeField, Min(0.1f)] private float walkSpeed = 1.4f;
    [Tooltip("Speed (m/s) at which the character fully runs.")]
    [SerializeField, Min(0.1f)] private float runSpeed = 3.5f;
    [Tooltip("How quickly the walk animation follows the player's speed.")]
    [SerializeField, Min(0.1f)] private float walkSmoothing = 8f;

    [Header("Hands (IK)")]
    [SerializeField] private bool handIK = true;
    [Tooltip("How much the hands go to the controllers (0 = they play the animation).")]
    [SerializeField, Range(0f, 1f)] private float handWeight = 1f;
    [Tooltip("How much the hands turn to hold the controllers.")]
    [SerializeField, Range(0f, 1f)] private float gripRotationWeight = 1f;
    [Tooltip("Where the hand closes on the controller, in meters from its bottom: x to its right, y up along it, " +
             "z away from its face (buttons or screen).")]
    [SerializeField] private Vector3 gripPoint = new Vector3(0f, 0.06f, 0f);
    [Tooltip("Turns the left hand's grip (degrees, in the controller's axes).")]
    [SerializeField] private Vector3 leftGripTurn;
    [Tooltip("Turns the right hand's grip (degrees, in the controller's axes).")]
    [SerializeField] private Vector3 rightGripTurn;
    [Tooltip("How much the fingers close around the controller.")]
    [SerializeField, Range(0f, 1f)] private float fingerCurl = 0.8f;
    [Tooltip("Where the elbows point from the shoulder, in meters: x out to the side, y up, z forward.")]
    [SerializeField] private Vector3 elbowHint = new Vector3(0.35f, -0.45f, -0.2f);
    [Tooltip("How fast a hand goes to its controller or back to the animation (weight per second).")]
    [SerializeField, Min(0.1f)] private float handBlendSpeed = 4f;

    [Header("Head")]
    [Tooltip("How much the head follows where the player looks.")]
    [SerializeField, Range(0f, 1f)] private float lookWeight = 0.6f;

    private const float TeleportSpeed = 15f;
    private const float MaxFingerBend = 70f;
    private static readonly HumanBodyBones[] LeftFingers =
    {
        HumanBodyBones.LeftIndexProximal, HumanBodyBones.LeftIndexIntermediate, HumanBodyBones.LeftIndexDistal,
        HumanBodyBones.LeftMiddleProximal, HumanBodyBones.LeftMiddleIntermediate, HumanBodyBones.LeftMiddleDistal,
        HumanBodyBones.LeftRingProximal, HumanBodyBones.LeftRingIntermediate, HumanBodyBones.LeftRingDistal,
        HumanBodyBones.LeftLittleProximal, HumanBodyBones.LeftLittleIntermediate, HumanBodyBones.LeftLittleDistal,
    };
    private static readonly HumanBodyBones[] RightFingers =
    {
        HumanBodyBones.RightIndexProximal, HumanBodyBones.RightIndexIntermediate, HumanBodyBones.RightIndexDistal,
        HumanBodyBones.RightMiddleProximal, HumanBodyBones.RightMiddleIntermediate, HumanBodyBones.RightMiddleDistal,
        HumanBodyBones.RightRingProximal, HumanBodyBones.RightRingIntermediate, HumanBodyBones.RightRingDistal,
        HumanBodyBones.RightLittleProximal, HumanBodyBones.RightLittleIntermediate, HumanBodyBones.RightLittleDistal,
    };

    /// <summary>One arm: its bones, how its hand bone is oriented, and the controller it reaches for.</summary>
    private sealed class Arm
    {
        public bool Left;
        public AvatarIKGoal Goal;
        public AvatarIKHint Hint;
        public Transform Upper, Lower, Hand;
        public Transform[] Fingers;
        public Transform[] Thumb;
        public Vector3 KnucklePoint;            // Middle knuckle, in the hand bone's space.
        public Quaternion HandFrameInverse;     // Hand bone space -> (fingers forward, thumb up).
        public Vector3 PalmLocal;               // Palm normal, in the hand bone's space.
        public Vector3 ThumbLocal;              // Thumb side, in the hand bone's space.
        public JoyConCylinderMover Controller;  // A player's controller (null for a stand-in).
        public Transform Target;                // What the hand holds.
        public float Weight;
        public bool HasTarget;
        public Vector3 WristTarget;
        public Quaternion HandTarget;
    }

    private Animator animator;
    private Arm[] arms;
    private Transform head;
    private float eyeHeight = 1.6f;
    private Vector3 baseScale;
    private readonly HashSet<string> parameters = new HashSet<string>();
    private RuntimeAnimatorController parametersOf;
    private bool placed;
    private Vector3 lastEyes;
    private Vector3 velocity;
    private Vector2 walkAxis;
    private float run;
    private float stepForward;
    private float stepVelocity;
    private float standInFootOffset;

    /// <summary>The rig whose player this character is.</summary>
    public PlayerRig Rig => rig;

    /// <summary>Sets the rig and eyes (for characters spawned in code). Null eyes = the rig's own camera.</summary>
    public void Setup(PlayerRig playerRig, Transform playerEyes)
    {
        rig = playerRig;
        eyes = playerEyes;
        standIn = null;
        FindControllers();
        placed = false;
    }

    /// <summary>
    /// Makes this a stand-in's character (for characters spawned in code): it follows <paramref name="body"/>,
    /// its hands hold <paramref name="left"/> and <paramref name="right"/> (null = animation) and it looks at
    /// <paramref name="look"/> (null = where the stand-in faces).
    /// </summary>
    public void SetupStandIn(Transform body, Transform left, Transform right, Transform look)
    {
        rig = null;
        eyes = null;
        standIn = body;
        leftHandTarget = left;
        rightHandTarget = right;
        lookAt = look;
        MeasureStandIn();
        FindControllers();
        placed = false;
    }

    /// <summary>What the head looks at (null = where the player or stand-in looks).</summary>
    public void SetLookAt(Transform target) => lookAt = target;

    /// <summary>Where the stand-in's feet are: the bottom of its renderers.</summary>
    private void MeasureStandIn()
    {
        standInFootOffset = 0f;
        if (standIn == null) return;
        bool found = false;
        float bottom = 0f;
        foreach (Renderer part in standIn.GetComponentsInChildren<Renderer>(true))
        {
            // From the local bounds: a hidden renderer's world bounds may be empty.
            Bounds local = part.localBounds;
            for (int corner = 0; corner < 8; corner++)
            {
                Vector3 point = local.center + Vector3.Scale(local.extents, new Vector3(
                    (corner & 1) == 0 ? -1f : 1f, (corner & 2) == 0 ? -1f : 1f, (corner & 4) == 0 ? -1f : 1f));
                float y = part.transform.TransformPoint(point).y;
                bottom = found ? Mathf.Min(bottom, y) : y;
                found = true;
            }
        }
        if (found) standInFootOffset = Mathf.Max(0f, standIn.position.y - bottom);
    }

    private void Awake()
    {
        animator = GetComponent<Animator>();
        baseScale = transform.localScale;
        if (rig == null && standIn == null) rig = GetComponentInParent<PlayerRig>();
        if (standIn != null) MeasureStandIn();
        if (!animator.isHuman)
        {
            Debug.LogWarning($"{name}: the character is not Humanoid (Rig > Animation Type), so its hands cannot " +
                             "hold the controllers.", this);
            return;
        }
        head = animator.GetBoneTransform(HumanBodyBones.Head);
        if (head != null)
            eyeHeight = Mathf.Max(0.3f, (head.position.y - transform.position.y) / Mathf.Max(0.0001f, transform.lossyScale.y)
                                        + eyesAboveHeadBone);
        arms = new[] { CreateArm(true), CreateArm(false) };
        FindControllers();
    }

    private Arm CreateArm(bool left)
    {
        var arm = new Arm
        {
            Left = left,
            Goal = left ? AvatarIKGoal.LeftHand : AvatarIKGoal.RightHand,
            Hint = left ? AvatarIKHint.LeftElbow : AvatarIKHint.RightElbow,
            Upper = animator.GetBoneTransform(left ? HumanBodyBones.LeftUpperArm : HumanBodyBones.RightUpperArm),
            Lower = animator.GetBoneTransform(left ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm),
            Hand = animator.GetBoneTransform(left ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand),
        };
        if (arm.Hand == null || arm.Lower == null || arm.Upper == null) return null;

        var fingers = new List<Transform>();
        foreach (HumanBodyBones bone in left ? LeftFingers : RightFingers)
        {
            Transform finger = animator.GetBoneTransform(bone);
            if (finger != null) fingers.Add(finger);
        }
        arm.Fingers = fingers.ToArray();
        var thumb = new List<Transform>();
        foreach (HumanBodyBones bone in left
                     ? new[] { HumanBodyBones.LeftThumbIntermediate, HumanBodyBones.LeftThumbDistal }
                     : new[] { HumanBodyBones.RightThumbIntermediate, HumanBodyBones.RightThumbDistal })
        {
            Transform part = animator.GetBoneTransform(bone);
            if (part != null) thumb.Add(part);
        }
        arm.Thumb = thumb.ToArray();

        // The hand's own axes, measured from its bones so any humanoid rig works: wrist to the middle
        // knuckle (fingers) and wrist to the thumb (thumb side). Bones only rotate, so these stay put.
        Transform knuckle = animator.GetBoneTransform(left ? HumanBodyBones.LeftMiddleProximal : HumanBodyBones.RightMiddleProximal);
        if (knuckle == null) knuckle = animator.GetBoneTransform(left ? HumanBodyBones.LeftIndexProximal : HumanBodyBones.RightIndexProximal);
        arm.KnucklePoint = knuckle != null
            ? arm.Hand.InverseTransformPoint(knuckle.position)
            : arm.Hand.InverseTransformPoint(arm.Hand.position + (arm.Hand.position - arm.Lower.position) * 0.4f);
        Transform thumbBase = animator.GetBoneTransform(left ? HumanBodyBones.LeftThumbProximal : HumanBodyBones.RightThumbProximal);
        Vector3 thumbDirection = thumbBase != null
            ? arm.Hand.InverseTransformPoint(thumbBase.position)
            : arm.Hand.InverseTransformDirection(transform.forward);
        Vector3 fingersAxis = arm.KnucklePoint.normalized;
        Vector3 thumbAxis = Vector3.ProjectOnPlane(thumbDirection, fingersAxis).normalized;
        if (thumbAxis.sqrMagnitude < 0.5f) thumbAxis = Vector3.ProjectOnPlane(Vector3.up, fingersAxis).normalized;
        arm.HandFrameInverse = Quaternion.Inverse(Quaternion.LookRotation(fingersAxis, thumbAxis));
        arm.PalmLocal = (left ? Vector3.Cross(thumbAxis, fingersAxis) : Vector3.Cross(fingersAxis, thumbAxis)).normalized;
        arm.ThumbLocal = thumbAxis;
        return arm;
    }

    private void FindControllers()
    {
        if (arms == null) return;
        foreach (Arm arm in arms)
        {
            if (arm == null) continue;
            if (standIn != null)
            {
                arm.Controller = null;
                arm.Target = arm.Left ? leftHandTarget : rightHandTarget;
                continue;
            }
            arm.Controller = rig != null ? rig.Hand(arm.Left) : null;
            if (arm.Controller == null && transform.parent != null)
                foreach (JoyConCylinderMover mover in transform.parent.GetComponentsInChildren<JoyConCylinderMover>(true))
                    if (mover.IsLeftController == arm.Left) { arm.Controller = mover; break; }
            arm.Target = arm.Controller != null ? arm.Controller.transform : null;
        }
    }

    private Transform Eyes
    {
        get
        {
            if (standIn != null) return standIn;
            if (eyes != null) return eyes;
            if (rig != null) return rig.OwnCamera != null ? rig.OwnCamera.transform : rig.ViewTarget;
            return transform.parent != null ? transform.parent : transform;
        }
    }

    private float GroundHeight => standIn != null ? standIn.position.y - standInFootOffset
                                 : rig != null ? rig.transform.position.y
                                 : transform.parent != null ? transform.parent.position.y : transform.position.y;

    // ---- Placement and walking --------------------------------------------------------------------

    private void Update()
    {
        Transform view = Eyes;
        if (view == null || view == transform) return;
        float deltaTime = Time.deltaTime;
        Vector3 forward = Vector3.ProjectOnPlane(view.forward, Vector3.up);
        if (forward.sqrMagnitude < 0.0001f) forward = Vector3.ProjectOnPlane(view.up, Vector3.up);
        forward = forward.sqrMagnitude > 0.0001f ? forward.normalized : transform.forward;
        Vector3 eyesFlat = new Vector3(view.position.x, 0f, view.position.z);

        bool teleported = !placed || deltaTime <= 0f || (eyesFlat - lastEyes).magnitude / deltaTime > TeleportSpeed;
        Vector3 moved = teleported ? Vector3.zero : (eyesFlat - lastEyes) / deltaTime;
        lastEyes = eyesFlat;
        velocity = teleported ? Vector3.zero : Vector3.Lerp(velocity, moved, 1f - Mathf.Exp(-walkSmoothing * deltaTime));

        Quaternion facing = Quaternion.LookRotation(forward, Vector3.up);
        transform.rotation = teleported ? facing : Quaternion.RotateTowards(transform.rotation, facing, turnSpeed * deltaTime);

        float ground = GroundHeight;
        if (matchEyeHeight && standIn == null && view.position.y - ground > 0.5f)
        {
            float scale = Mathf.Clamp((view.position.y - ground) / eyeHeight, 0.5f, 2f);
            Vector3 parentScale = transform.parent != null ? transform.parent.lossyScale : Vector3.one;
            transform.localScale = new Vector3(baseScale.x * scale / Mathf.Max(0.0001f, parentScale.x),
                                               baseScale.y * scale / Mathf.Max(0.0001f, parentScale.y),
                                               baseScale.z * scale / Mathf.Max(0.0001f, parentScale.z));
        }

        float wanted = teleported ? 0f : StepNeededToReach(forward);
        stepForward = teleported ? wanted : Mathf.SmoothDamp(stepForward, wanted, ref stepVelocity, 0.25f);
        transform.position = new Vector3(view.position.x, ground, view.position.z) + forward * stepForward;
        placed = true;

        Animate(deltaTime);
    }

    /// <summary>How far forward the body must stand so both arms reach their controllers.</summary>
    private float StepNeededToReach(Vector3 forward)
    {
        if (arms == null || maxStepForward <= 0f) return 0f;
        float needed = 0f;
        foreach (Arm arm in arms)
        {
            if (arm == null || !arm.HasTarget || arm.Weight <= 0f) continue;
            float reach = 0.95f * (Vector3.Distance(arm.Upper.position, arm.Lower.position) +
                                   Vector3.Distance(arm.Lower.position, arm.Hand.position));
            Vector3 shoulder = arm.Upper.position - forward * stepForward; // Where it is with no step.
            Vector3 toHand = arm.WristTarget - shoulder;
            float along = Vector3.Dot(toHand, forward);
            float across = (toHand - forward * along).magnitude;
            needed = Mathf.Max(needed, along - Mathf.Sqrt(Mathf.Max(0f, reach * reach - across * across)));
        }
        return Mathf.Clamp(needed, 0f, maxStepForward);
    }

    private void Animate(float deltaTime)
    {
        if (animator == null || animator.runtimeAnimatorController == null) return;
        if (parametersOf != animator.runtimeAnimatorController)
        {
            if (!animator.isInitialized) return;
            parametersOf = animator.runtimeAnimatorController;
            parameters.Clear();
            foreach (AnimatorControllerParameter parameter in animator.parameters) parameters.Add(parameter.name);
        }
        Vector3 local = Quaternion.Inverse(transform.rotation) * velocity;
        Vector2 axis = Vector2.ClampMagnitude(new Vector2(local.x, local.z) / walkSpeed, 1f);
        if (axis.sqrMagnitude < 0.01f) axis = Vector2.zero;
        float blend = 1f - Mathf.Exp(-walkSmoothing * deltaTime);
        walkAxis = Vector2.Lerp(walkAxis, axis, blend);
        run = Mathf.Lerp(run, Mathf.InverseLerp(walkSpeed, Mathf.Max(walkSpeed + 0.01f, runSpeed), velocity.magnitude), blend);
        SetFloat(sidewaysParameter, walkAxis.x);
        SetFloat(forwardParameter, walkAxis.y);
        SetFloat(runParameter, run);
    }

    private void SetFloat(string parameter, float value)
    {
        if (!string.IsNullOrEmpty(parameter) && parameters.Contains(parameter)) animator.SetFloat(parameter, value);
    }

    // ---- Hands and head ---------------------------------------------------------------------------

    private bool Holds(Arm arm)
    {
        if (!handIK || arm == null || arm.Target == null || !arm.Target.gameObject.activeInHierarchy) return false;
        if (arm.Controller == null) return true; // A stand-in's hand target.
        return arm.Controller.isActiveAndEnabled && (rig == null || rig.IsHandInUse(arm.Controller));
    }

    private void OnAnimatorIK(int layerIndex)
    {
        if (layerIndex != 0) return;
        float deltaTime = Time.deltaTime;
        if (arms != null)
        {
            foreach (Arm arm in arms)
            {
                if (arm == null) continue;
                arm.Weight = Mathf.MoveTowards(arm.Weight, Holds(arm) ? handWeight : 0f, handBlendSpeed * deltaTime);
                arm.HasTarget = arm.Weight > 0f && arm.Target != null;
                if (!arm.HasTarget)
                {
                    animator.SetIKPositionWeight(arm.Goal, 0f);
                    animator.SetIKHintPositionWeight(arm.Hint, 0f);
                    continue;
                }
                AimHand(arm);
                animator.SetIKPositionWeight(arm.Goal, arm.Weight);
                animator.SetIKPosition(arm.Goal, arm.WristTarget);
                Vector3 hint = new Vector3(arm.Left ? -elbowHint.x : elbowHint.x, elbowHint.y, elbowHint.z) * transform.lossyScale.y;
                animator.SetIKHintPositionWeight(arm.Hint, arm.Weight);
                animator.SetIKHintPosition(arm.Hint, arm.Upper.position + transform.rotation * hint);
            }
        }

        Transform view = Eyes;
        if (lookWeight > 0f && view != null && view != transform)
        {
            animator.SetLookAtWeight(lookWeight, 0.15f, 0.8f, 1f, 0.5f);
            animator.SetLookAtPosition(lookAt != null ? lookAt.position : view.position + view.forward * 10f);
        }
    }

    /// <summary>Where the wrist must go and how the hand turns so the palm wraps the controller.</summary>
    private void AimHand(Arm arm)
    {
        Transform controller = arm.Target;
        // Racket grip: fingers wrap around the back of the controller (away from its face), thumb up along it,
        // palm against its outer side.
        Quaternion grip = controller.rotation * Quaternion.Euler(arm.Left ? leftGripTurn : rightGripTurn);
        arm.HandTarget = Quaternion.LookRotation(grip * Vector3.forward, grip * Vector3.up) * arm.HandFrameInverse;
        Vector3 fingers = arm.HandTarget * arm.KnucklePoint.normalized;
        Vector3 palm = arm.HandTarget * arm.PalmLocal;
        float handLength = arm.Hand.TransformVector(arm.KnucklePoint).magnitude;
        Vector3 gripCenter = controller.position + controller.rotation * gripPoint;
        arm.WristTarget = gripCenter - fingers * (handLength * 0.55f) - palm * (handLength * 0.3f);
    }

    private void LateUpdate()
    {
        if (arms == null) return;
        foreach (Arm arm in arms)
        {
            if (arm == null || !arm.HasTarget) continue;
            float weight = arm.Weight * gripRotationWeight;
            if (weight <= 0f) continue;
            arm.Hand.rotation = Quaternion.Slerp(arm.Hand.rotation, arm.HandTarget, weight);
            CloseFingers(arm, weight * fingerCurl);
        }
    }

    /// <summary>Bends each finger joint toward the palm (on top of the animation's pose).</summary>
    private static void CloseFingers(Arm arm, float amount)
    {
        if (amount <= 0f) return;
        Vector3 fingers = arm.Hand.TransformDirection(arm.KnucklePoint).normalized;
        Vector3 palm = arm.Hand.TransformDirection(arm.PalmLocal).normalized;
        Quaternion bend = Quaternion.AngleAxis(MaxFingerBend * amount, Vector3.Cross(fingers, palm));
        foreach (Transform joint in arm.Fingers) joint.rotation = bend * joint.rotation;
        Vector3 thumbSide = arm.Hand.TransformDirection(arm.ThumbLocal).normalized;
        Quaternion thumbBend = Quaternion.AngleAxis(MaxFingerBend * 0.4f * amount, Vector3.Cross(thumbSide, palm));
        foreach (Transform joint in arm.Thumb) joint.rotation = thumbBend * joint.rotation;
    }
}
