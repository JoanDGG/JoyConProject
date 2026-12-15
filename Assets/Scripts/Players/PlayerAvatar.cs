using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Gives a player rig (e.g. the First Person Player) a character: the one <see cref="PlayerCharacters"/>
/// picks for the rig's player, spawned under the rig with a <see cref="PlayerCharacterDriver"/> that
/// walks it and puts its hands on the controllers. The player's own camera only shows its shadow; the
/// other players and the shared cameras see the whole character. Copies of the rig (players 2 and up)
/// swap player 1's character for their own.
/// </summary>
[DisallowMultipleComponent]
public class PlayerAvatar : MonoBehaviour
{
    /// <summary>Name of the character object under the rig.</summary>
    public const string CharacterName = "Player Character";

    [Tooltip("Character for this rig whoever plays it. Empty = the one Resources/PlayerCharacters gives the player.")]
    [SerializeField] private GameObject characterOverride;
    [Tooltip("Parts of the hand controllers only the player's own camera shows (the stand-in forearm): the others " +
             "see the character's arm instead.")]
    [SerializeField] private string[] firstPersonOnlyParts = { "Arm" };
    [Tooltip("Scripts removed from the spawned character, because they would move it on their own (e.g. the " +
             "character kit's controller). Matched by class name, removed in this order.")]
    [SerializeField] private string[] removeScripts = { "MovePlayerInput", "CharacterMover", "ThirdPersonCamera", "PlayerCamera" };
    [Tooltip("Shirt for this rig whoever plays it. Empty = the one Resources/PlayerCharacters gives the player (or team).")]
    [SerializeField] private ShirtDesign shirtOverride;

    private PlayerRig rig;
    private ShirtDesign wornShirt;
    private int wornBy = -1;
    private GameObject spawnedFrom;
    private int spawnedLookOf = -1;
    private int spawnedLookVersion = -1;
    private PlayerCharacterDriver character;
    private Renderer[] bodyRenderers;
    private bool started;

    /// <summary>The spawned character, or null.</summary>
    public PlayerCharacterDriver Character => character;

    /// <summary>The spawned character's renderers, or null.</summary>
    public Renderer[] BodyRenderers => bodyRenderers;

    // ---- See-through (PlayerCameraView turns the own character see-through when it hides the ball) ----

    private readonly Dictionary<Material, Material> seeThroughMaterials = new Dictionary<Material, Material>();

    /// <summary>
    /// Gives the character's opaque Standard materials the Character See-Through shader (same look), so
    /// it can dither. Cheap once done; call it again after its materials change (e.g. a new shirt).
    /// </summary>
    public void PrepareSeeThrough()
    {
        if (bodyRenderers == null) return;
        PlayerCharacters settings = PlayerCharacters.Active;
        Shader shader = settings != null && settings.SeeThroughShader != null ? settings.SeeThroughShader
                        : Shader.Find("JoyConParty/Character See-Through");
        if (shader == null) return;
        foreach (Renderer renderer in bodyRenderers)
        {
            if (renderer == null) continue;
            Material[] materials = renderer.sharedMaterials;
            bool changed = false;
            for (int i = 0; i < materials.Length; i++)
            {
                Material source = materials[i];
                if (source == null || source.shader == shader) continue;
                if (!seeThroughMaterials.TryGetValue(source, out Material copy))
                {
                    copy = SeeThroughCopy(source, shader);
                    seeThroughMaterials[source] = copy; // null = leave this one as it is (e.g. glass, shirt)
                }
                if (copy == null) continue;
                materials[i] = copy;
                changed = true;
            }
            if (changed) renderer.sharedMaterials = materials;
        }
    }

    private static Material SeeThroughCopy(Material source, Shader shader)
    {
        // Only opaque Standard: the shirt has its own see-through, transparent parts stay as they are.
        if (source.shader == null || source.shader.name != "Standard") return null;
        if (source.HasProperty("_Mode") && source.GetFloat("_Mode") > 0.5f) return null;
        var copy = new Material(source) { name = source.name + " (see-through)", hideFlags = HideFlags.DontSave };
        copy.shader = shader;
        if (!source.IsKeywordEnabled("_EMISSION")) copy.SetColor("_EmissionColor", Color.black);
        return copy;
    }

    private void OnDestroy()
    {
        foreach (Material copy in seeThroughMaterials.Values)
            if (copy != null) Destroy(copy);
        seeThroughMaterials.Clear();
    }

    /// <summary>Whether <paramref name="root"/> shows a character (so it needs no other body).</summary>
    public static bool ShowsCharacter(Transform root)
    {
        return root != null && root.TryGetComponent(out PlayerAvatar avatar) && avatar.enabled &&
               avatar.CharacterFor(0) != null;
    }

    /// <summary>Uses this character whoever plays the rig (null = back to Resources/PlayerCharacters).</summary>
    public void SetCharacter(GameObject prefab)
    {
        characterOverride = prefab;
        if (started) Refresh();
    }

    /// <summary>Uses this shirt whoever plays the rig (null = back to Resources/PlayerCharacters).</summary>
    public void SetShirt(ShirtDesign design)
    {
        shirtOverride = design;
        wornBy = -1;
        if (started) Refresh();
    }

    private ShirtDesign ShirtFor(int playerIndex)
    {
        if (shirtOverride != null) return shirtOverride;
        PlayerCharacters settings = PlayerCharacters.Active;
        return settings != null ? settings.ShirtFor(playerIndex) : null;
    }

    private GameObject CharacterFor(int playerIndex)
    {
        if (characterOverride != null) return characterOverride;
        PlayerCharacters settings = PlayerCharacters.Active;
        return settings != null ? settings.CharacterFor(playerIndex) : null;
    }

    private void Start()
    {
        rig = PlayerRigBuilder.EnsureRig(transform);
        started = true;
        Refresh();
    }

    // The rig's player can change (copies are bound after they are made): follow it.
    private void Update() => Refresh();

    private void OnDisable()
    {
        if (rig != null) rig.SetOwnCameraOnly();
    }

    private void OnEnable()
    {
        if (started && character != null) MarkFirstPersonOnlyParts(true);
    }

    private void Refresh()
    {
        int playerIndex = rig != null ? Mathf.Max(0, rig.PlayerIndex) : 0;
        GameObject wanted = CharacterFor(playerIndex);
        // A character the player made in the menu goes on top of theirs (not on a fixed Character Override).
        int lookOf = characterOverride == null && CharacterLooks.Has(playerIndex) ? playerIndex : -1;
        bool lookChanged = lookOf != spawnedLookOf || (lookOf >= 0 && CharacterLooks.Version != spawnedLookVersion);
        if (wanted != spawnedFrom || (wanted != null && character == null) || lookChanged) Spawn(wanted, lookOf);
        if (character == null) return;
        // The shirt follows the player (and their team in team games).
        ShirtDesign shirt = ShirtFor(playerIndex);
        if (shirt == wornShirt && playerIndex == wornBy) return;
        wornShirt = shirt;
        wornBy = playerIndex;
        CharacterShirt.Dress(character.gameObject, shirt, playerIndex);
    }

    private void Spawn(GameObject prefab, int lookOf)
    {
        spawnedLookOf = lookOf;
        spawnedLookVersion = CharacterLooks.Version;
        if (rig != null && bodyRenderers != null) rig.RemoveHiddenFromOwnCamera(bodyRenderers);
        // Ours, or player 1's that came along when this rig was copied.
        for (int i = transform.childCount - 1; i >= 0; i--)
        {
            Transform child = transform.GetChild(i);
            if (child.name != CharacterName) continue;
            child.gameObject.SetActive(false);
            Destroy(child.gameObject);
        }
        character = null;
        bodyRenderers = null;
        spawnedFrom = prefab;
        wornShirt = null;
        wornBy = -1;
        if (prefab == null)
        {
            MarkFirstPersonOnlyParts(false);
            return;
        }

        Transform eyes = rig != null && rig.OwnCamera != null ? rig.OwnCamera.transform : null;
        character = SpawnCharacter(prefab, transform, CharacterName, characterOverride == null, removeScripts,
            driver =>
            {
                if (lookOf >= 0) CharacterLooks.ApplyParts(driver.gameObject, lookOf);
                driver.Setup(rig, eyes);
            });
        if (character == null)
        {
            MarkFirstPersonOnlyParts(false);
            return;
        }
        bodyRenderers = character.GetComponentsInChildren<Renderer>(true);
        if (rig != null) rig.AddHiddenFromOwnCamera(bodyRenderers);
        MarkFirstPersonOnlyParts(true);
    }

    /// <summary>The kit scripts <see cref="SpawnCharacter"/> removes by default.</summary>
    public static readonly string[] DefaultRemovedScripts = { "MovePlayerInput", "CharacterMover", "ThirdPersonCamera", "PlayerCamera" };

    /// <summary>
    /// Spawns a character under <paramref name="parent"/>, ready to be driven: the scripts that would move it on
    /// their own are removed, its colliders off, its Animator set up (with the shared controller of
    /// <see cref="PlayerCharacters"/> if <paramref name="sharedController"/>) and a <see cref="PlayerCharacterDriver"/>
    /// on it, which <paramref name="configure"/> sets up before the character wakes. Null if it has no Animator.
    /// </summary>
    public static PlayerCharacterDriver SpawnCharacter(GameObject prefab, Transform parent, string objectName,
        bool sharedController, string[] removeScripts, System.Action<PlayerCharacterDriver> configure)
    {
        PlayerCharacterDriver driver = null;
        SpawnModel(prefab, parent, objectName, sharedController, removeScripts, animator =>
        {
            driver = animator.GetComponent<PlayerCharacterDriver>();
            if (driver == null) driver = animator.gameObject.AddComponent<PlayerCharacterDriver>();
            configure?.Invoke(driver);
        });
        return driver;
    }

    /// <summary>
    /// Like <see cref="SpawnCharacter"/>, without a driver: a character that only plays its animations (e.g. a
    /// preview). <paramref name="configure"/> gets its Animator before the character wakes. Null if it has no Animator.
    /// </summary>
    public static GameObject SpawnModel(GameObject prefab, Transform parent, string objectName,
        bool sharedController, string[] removeScripts, System.Action<Animator> configure)
    {
        if (prefab == null) return null;
        // Spawned inactive, so the kit's scripts can go before any of them runs.
        var holder = new GameObject("(spawning character)");
        holder.SetActive(false);
        holder.transform.SetParent(parent, false);
        GameObject instance = Instantiate(prefab, holder.transform);
        instance.name = objectName;
        RemoveOwnMovement(instance, removeScripts ?? DefaultRemovedScripts);

        Animator animator = instance.GetComponentInChildren<Animator>(true);
        if (animator == null)
        {
            Debug.LogWarning($"'{prefab.name}' has no Animator, so it cannot be a character.", prefab);
            Destroy(holder);
            return null;
        }
        PlayerCharacters settings = PlayerCharacters.Active;
        if (sharedController && settings != null && settings.AnimatorController != null)
            animator.runtimeAnimatorController = settings.AnimatorController;
        animator.applyRootMotion = false;
        // A player's own camera only draws its shadow: keep it animating anyway.
        animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        configure?.Invoke(animator);

        instance.transform.SetParent(parent, false);
        instance.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
        Destroy(holder);
        return instance;
    }

    private static void RemoveOwnMovement(GameObject instance, string[] removeScripts)
    {
        foreach (string scriptName in removeScripts)
        {
            if (string.IsNullOrEmpty(scriptName)) continue;
            foreach (MonoBehaviour script in instance.GetComponentsInChildren<MonoBehaviour>(true))
                if (script != null && script.GetType().Name == scriptName) DestroyImmediate(script);
        }
        // Colliders would push the ball and the other players around.
        foreach (Collider collider in instance.GetComponentsInChildren<Collider>(true)) collider.enabled = false;
        foreach (Rigidbody body in instance.GetComponentsInChildren<Rigidbody>(true)) body.isKinematic = true;
    }

    /// <summary>With a character, the controllers' stand-in forearms only show in the player's own view.</summary>
    private void MarkFirstPersonOnlyParts(bool hasCharacter)
    {
        if (rig == null) return;
        if (!hasCharacter || firstPersonOnlyParts == null || firstPersonOnlyParts.Length == 0)
        {
            rig.SetOwnCameraOnly();
            return;
        }
        var parts = new List<Renderer>();
        foreach (JoyConCylinderMover hand in rig.Movers)
            foreach (Renderer renderer in hand.GetComponentsInChildren<Renderer>(true))
                if (System.Array.IndexOf(firstPersonOnlyParts, renderer.name) >= 0) parts.Add(renderer);
        rig.SetOwnCameraOnly(parts.ToArray());
    }
}
