using TMPro;
using UnityEngine;

/// <summary>
/// Which character each player plays as (Resources/PlayerCharacters). <see cref="PlayerAvatar"/> spawns
/// player 1 the first character, player 2 the second, and so on. Players who made their own character in
/// the main menu (<see cref="CharacterLooks"/>) get it on top of theirs: the parts in <see cref="PartSlots"/>
/// and their shirt.
/// </summary>
[CreateAssetMenu(menuName = "JoyCon Party/Player Characters", fileName = ResourcePath)]
public class PlayerCharacters : ScriptableObject
{
    public const string ResourcePath = "PlayerCharacters";

    [Tooltip("Off = players have no character (minigames that offer bodies use a capsule).")]
    [SerializeField] private bool showCharacters = true;
    [Tooltip("Humanoid characters, in player order. With fewer characters than players they repeat.")]
    [SerializeField] private GameObject[] characters;
    [Tooltip("Animator Controller every character uses. Its base layer needs IK Pass on so the hands can hold the " +
             "controllers. Empty = each character's own controller.")]
    [SerializeField] private RuntimeAnimatorController animatorController;

    [Header("Shirts")]
    [Tooltip("Shirt designs in player order (player 1 the first...); they repeat when there are fewer. Empty = the " +
             "characters keep their own shirts.")]
    [SerializeField] private ShirtDesign[] shirts;
    [Tooltip("In team games: the shirt of each team (team 1 the first...). Empty = the player shirts above.")]
    [SerializeField] private ShirtDesign[] teamShirts;
    [Tooltip("Names of the character parts that are the shirt (e.g. the kit's Outerwear). Their models need " +
             "Read/Write on in the import settings.")]
    [SerializeField] private string[] shirtParts = DefaultShirtParts;
    [Tooltip("Font of the shirt numbers. Empty = TextMesh Pro's default font.")]
    [SerializeField] private TMP_FontAsset numberFont;
    [Tooltip("The Character Shirt shader (referenced here so builds include it).")]
    [SerializeField] private Shader shirtShader;
    [Tooltip("The Character See-Through shader: the player's own character uses it so it can turn see-through when it hides the ball (third person).")]
    [SerializeField] private Shader seeThroughShader;

    /// <summary>One part of the character players can change (hair, hat, shirt model...).</summary>
    [System.Serializable]
    public class PartSlot
    {
        [Tooltip("Shown in the customization menu.")]
        public string label;
        [Tooltip("Name of the character's part, its renderer (e.g. Hairstyle).")]
        public string part;
        [Tooltip("Players may leave this part off.")]
        public bool allowNone;
        [Tooltip("Shown in the customization menu. Off = every player keeps the character's own part (Random doesn't touch it).")]
        public bool show = true;
        [Tooltip("The models that can go on this part (the kit's part models, which share its skeleton).")]
        public GameObject[] variants;

        [System.NonSerialized] private Mesh[] meshes;

        public int Count => variants != null ? variants.Length : 0;

        /// <summary>The mesh of variant <paramref name="index"/>, or null.</summary>
        public Mesh MeshAt(int index)
        {
            if (index < 0 || index >= Count) return null;
            if (meshes == null || meshes.Length != Count) meshes = new Mesh[Count];
            if (meshes[index] == null && variants[index] != null)
            {
                SkinnedMeshRenderer skinned = variants[index].GetComponentInChildren<SkinnedMeshRenderer>(true);
                if (skinned != null) meshes[index] = skinned.sharedMesh;
                else if (variants[index].TryGetComponent(out MeshFilter filter)) meshes[index] = filter.sharedMesh;
            }
            return meshes[index];
        }

        /// <summary>Which variant has <paramref name="mesh"/>, or -1.</summary>
        public int IndexOf(Mesh mesh)
        {
            if (mesh == null) return -1;
            for (int i = 0; i < Count; i++)
                if (MeshAt(i) == mesh) return i;
            return -1;
        }
    }

    /// <summary>A color of the customization menu's palette.</summary>
    [System.Serializable]
    public struct NamedColor
    {
        public string name;
        public Color color;
        public NamedColor(string name, Color color) { this.name = name; this.color = color; }
    }

    /// <summary>A logo players can put on their shirt: an image, or a theme sprite (the client's logo).</summary>
    [System.Serializable]
    public class LogoOption
    {
        public string label;
        [Tooltip("An image (transparency works best). Empty = the theme sprite below.")]
        public Texture2D image;
        [Tooltip("Theme sprite key, e.g. UI/Logo.")]
        public string themeKey;
    }

    /// <summary>
    /// Something players hold in the game (a phone, a racket...), offered in the customization menu with its colors.
    /// Shown in the player's hand in every minigame that shows the theme's hand model (Hands/Model).
    /// </summary>
    [System.Serializable]
    public class HeldDevice
    {
        public string name = "Teléfono";
        [Tooltip("The model, made like the theme's hand model: top toward +Y, front (screen) toward +Z, centered on its " +
                 "origin and 1 unit long (Tools > Theme > Brand Kit prepares phones like that). Empty = the theme's " +
                 "Hands/Model, so a theme change still swaps it.")]
        public GameObject prefab;
        [Tooltip("The model's materials the color replaces (e.g. its back and frame), matched by material or by name. " +
                 "Put every material any color uses here, so a model painted in one of them can be repainted.")]
        public Material[] colorMaterials = new Material[0];
        [Tooltip("The colors players can pick, in menu order. The first is the default.")]
        public DeviceColor[] colors = new DeviceColor[0];

        public int ColorCount => colors != null ? colors.Length : 0;
    }

    /// <summary>One color of a <see cref="HeldDevice"/>.</summary>
    [System.Serializable]
    public class DeviceColor
    {
        public string name;
        [Tooltip("Shown next to the name in the menu. Without a material below, the Color Materials are tinted this color.")]
        public Color swatch = Color.white;
        [Tooltip("Optional: a material of your own that replaces the Color Materials as it is (e.g. one made for this color).")]
        public Material material;
    }

    [Header("Held device (phone, racket...)")]
    [Tooltip("What players can hold in the game, and its colors, offered in the customization menu (Customizer Options > " +
             "Held Device). Empty = everyone holds the theme's Hands/Model as it is.")]
    [SerializeField] private HeldDevice[] heldDevices = new HeldDevice[0];
    [Tooltip("The menu header above the device rows.")]
    [SerializeField] private string heldDeviceHeader = "Teléfono";

    [Header("Customization (main menu)")]
    [Tooltip("Players can make their own character and shirt in the main menu.")]
    [SerializeField] private bool allowCustomization = true;
    [Tooltip("How many players can save their own character.")]
    [SerializeField, Range(1, PlayerRoster.MaxSupportedPlayers)] private int customizablePlayers = 4;
    [Tooltip("Parts players can change, in menu order. Every character above must have these parts (the kit's " +
             "saved characters all do).")]
    [SerializeField] private PartSlot[] partSlots;
    [Tooltip("Colors players can pick for their shirt and number.")]
    [SerializeField] private NamedColor[] shirtColors = DefaultShirtColors;
    [Tooltip("Tileable images players can pick as their shirt's pattern (Wrap Mode: Repeat; light areas take the " +
             "pattern color).")]
    [SerializeField] private Texture2D[] patternTextures;
    [Tooltip("Logos players can put on the chest and the back.")]
    [SerializeField] private LogoOption[] logoOptions =
    {
        new LogoOption { label = "Logo de la marca", themeKey = "UI/Logo" },
        new LogoOption { label = "Logo ancho", themeKey = "UI/LogoWide" },
    };
    [Tooltip("In team games, players wear their own shirt instead of their team's (on: teams are harder to tell apart).")]
    [SerializeField] private bool customShirtsInTeams;
    [Tooltip("Which options the customization menu shows. A hidden option always keeps the default of the character " +
             "and shirt above (also on looks saved before it was hidden), e.g. hide the logos to keep the brand's. Parts " +
             "have their own Show switch in Part Slots.")]
    [SerializeField] private CustomizerOptions customizerOptions = new CustomizerOptions();

    /// <summary>Which options the customization menu shows (hidden ones keep the default).</summary>
    [System.Serializable]
    public class CustomizerOptions
    {
        [Tooltip("The row to switch between players.")] public bool playerSelect = true;
        [Tooltip("The shirt presets (the Shirts list above).")] public bool shirtPresets = true;
        [Tooltip("Shirt style: original, plain, stripes, squares... (off also keeps the pattern texture).")] public bool style = true;
        public bool patternSize = true;
        public bool mainColor = true;
        public bool patternColor = true;
        [Tooltip("Whether there is a number and which.")] public bool number = true;
        public bool numberColor = true;
        public bool numberOnChest = true;
        public bool chestLogo = true;
        public bool backLogo = true;
        [Tooltip("The held device's model and color (Held Devices above).")] public bool heldDevice = true;
        [Tooltip("The Random button.")] public bool randomButton = true;
        [Tooltip("The Reset button.")] public bool resetButton = true;
    }

    /// <summary>The palette used when the settings have none.</summary>
    public static readonly NamedColor[] DefaultShirtColors =
    {
        new NamedColor("Blanco", Color.white),
        new NamedColor("Negro", new Color(0.08f, 0.08f, 0.09f)),
        new NamedColor("Gris", new Color(0.55f, 0.57f, 0.6f)),
        new NamedColor("Azul marino", new Color(0.106f, 0.231f, 0.447f)),
        new NamedColor("Azul", new Color(0.137f, 0.592f, 0.835f)),
        new NamedColor("Celeste", new Color(0.55f, 0.82f, 0.96f)),
        new NamedColor("Rojo", new Color(0.86f, 0.16f, 0.18f)),
        new NamedColor("Naranja", new Color(0.97f, 0.55f, 0.12f)),
        new NamedColor("Amarillo", new Color(0.98f, 0.84f, 0.18f)),
        new NamedColor("Verde", new Color(0.18f, 0.66f, 0.32f)),
        new NamedColor("Morado", new Color(0.49f, 0.27f, 0.72f)),
        new NamedColor("Rosa", new Color(0.95f, 0.45f, 0.68f)),
    };

    /// <summary>The shirt parts used when there are no settings.</summary>
    public static readonly string[] DefaultShirtParts = { "Outerwear", "T_Shirt" };

    private static PlayerCharacters active;
    private static bool loaded;

    /// <summary>The project's settings (Resources/PlayerCharacters), or null if there are none.</summary>
    public static PlayerCharacters Active
    {
        get
        {
            if (!loaded)
            {
                active = Resources.Load<PlayerCharacters>(ResourcePath);
                loaded = true;
            }
            return active;
        }
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        active = null;
        loaded = false;
    }

    public RuntimeAnimatorController AnimatorController => animatorController;
    public string[] ShirtParts => shirtParts != null && shirtParts.Length > 0 ? shirtParts : DefaultShirtParts;
    public TMP_FontAsset NumberFont => numberFont;
    public Shader ShirtShader => shirtShader;
    public Shader SeeThroughShader => seeThroughShader;

    /// <summary>Whether the main menu offers character customization (and there are parts or shirts to change).</summary>
    /// <summary>Which options the customization menu shows.</summary>
    public CustomizerOptions Customizer => customizerOptions ??= new CustomizerOptions();
    public bool AllowsCustomization => allowCustomization && showCharacters && CharacterFor(0) != null;
    /// <summary>How many players can save their own character.</summary>
    public int CustomizablePlayers => Mathf.Max(1, customizablePlayers);
    /// <summary>The parts players can change (never null).</summary>
    public PartSlot[] PartSlots => partSlots ?? System.Array.Empty<PartSlot>();
    /// <summary>The shirt color palette (never empty).</summary>
    public NamedColor[] ShirtColors => shirtColors != null && shirtColors.Length > 0 ? shirtColors : DefaultShirtColors;
    /// <summary>The pattern images players can pick (never null; may hold empty entries).</summary>
    public Texture2D[] PatternTextures => patternTextures ?? System.Array.Empty<Texture2D>();
    /// <summary>What players can hold, and its colors (never null; may hold empty entries).</summary>
    public HeldDevice[] HeldDevices => heldDevices ?? System.Array.Empty<HeldDevice>();
    public string HeldDeviceHeader => string.IsNullOrEmpty(heldDeviceHeader) ? "Dispositivo" : heldDeviceHeader;
    /// <summary>The logos players can pick (never null).</summary>
    public LogoOption[] LogoOptions => logoOptions ?? System.Array.Empty<LogoOption>();
    /// <summary>The ready-made shirts, offered as starting points in the customization menu (never null).</summary>
    public ShirtDesign[] Shirts => shirts ?? System.Array.Empty<ShirtDesign>();

    /// <summary>
    /// The shirt player <paramref name="playerIndex"/> wears: their team's in team games (if there are team
    /// shirts), else their own from the customization menu (<see cref="CharacterLooks"/>), else the player
    /// shirts in order. Null = the character's own shirt.
    /// </summary>
    public ShirtDesign ShirtFor(int playerIndex)
    {
        bool teams = PlayerRoster.TeamCount > 1 && HasAny(teamShirts);
        if (teams && !customShirtsInTeams)
        {
            Player player = PlayerRoster.Get(playerIndex);
            if (player != null) return Pick(teamShirts, player.Team);
        }
        if (CharacterLooks.Has(playerIndex)) return CharacterLooks.DesignFor(playerIndex);
        if (teams)
        {
            Player player = PlayerRoster.Get(playerIndex);
            if (player != null) return Pick(teamShirts, player.Team);
        }
        return Pick(shirts, playerIndex);
    }

    /// <summary>The player shirt at <paramref name="index"/> (repeating), ignoring teams and customization. Null = none.</summary>
    public ShirtDesign ShirtAt(int index) => Pick(shirts, index);

    private static bool HasAny<T>(T[] items) where T : Object
    {
        if (items == null) return false;
        foreach (T item in items)
            if (item != null) return true;
        return false;
    }

    /// <summary>The non-empty item at <paramref name="index"/>, counting only non-empty ones and repeating.</summary>
    private static T Pick<T>(T[] items, int index) where T : Object
    {
        if (items == null) return null;
        int count = 0;
        foreach (T item in items)
            if (item != null) count++;
        if (count == 0) return null;
        int wanted = Mathf.Max(0, index) % count;
        foreach (T item in items)
        {
            if (item == null) continue;
            if (wanted-- == 0) return item;
        }
        return null;
    }

    /// <summary>The character player <paramref name="playerIndex"/> (0 = player 1) plays as, or null for none.</summary>
    public GameObject CharacterFor(int playerIndex)
    {
        if (!showCharacters || characters == null || characters.Length == 0) return null;
        int count = 0;
        foreach (GameObject character in characters)
            if (character != null) count++;
        if (count == 0) return null;
        int wanted = Mathf.Max(0, playerIndex) % count;
        foreach (GameObject character in characters)
        {
            if (character == null) continue;
            if (wanted-- == 0) return character;
        }
        return null;
    }
}
