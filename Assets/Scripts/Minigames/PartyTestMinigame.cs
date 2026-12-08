using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Test minigame for multiplayer setups and camera layouts: every player is a colored capsule moved
/// with the stick (A = dash) that collects coins. It builds its arena, avatars and UI in code, so it
/// only needs an empty scene with a camera: use Tools > Minigames > Create Party Test, then change
/// the player count, controllers, teams and camera layouts on <see cref="MinigamePlayers"/>.
/// <para>Turn based: only the player whose turn it is moves; the turn passes on a coin or after a while.</para>
/// </summary>
[DefaultExecutionOrder(-100)] // builds the UI before the start menu wakes up
[RequireComponent(typeof(MinigamePlayers), typeof(MinigameCameraRig), typeof(MinigameStartMenu))]
public sealed class PartyTestMinigame : MinigameBehaviour
{
    [SerializeField, Min(4f)] private float arenaSize = 18f;
    [SerializeField, Min(0.5f)] private float moveSpeed = 6f;
    [SerializeField, Min(0.5f)] private float dashSpeed = 16f;
    [SerializeField, Min(0.05f)] private float dashSeconds = 0.2f;
    [SerializeField, Min(1)] private int coinCount = 3;
    [Tooltip("Turn based: seconds before the turn passes on its own.")]
    [SerializeField, Min(1f)] private float turnSeconds = 8f;
    [SerializeField] private string turnText = "Turno de {0}";

    private MinigamePlayers players;
    private MinigameCameraRig cameras;
    private MinigameStartMenu menu;
    private Transform arena;
    private readonly List<Transform> coins = new List<Transform>();
    private readonly Dictionary<PlayerRig, float> dashUntil = new Dictionary<PlayerRig, float>();
    private TMP_Text hudLabel;
    private GameObject hud;
    private IMinigameContext context;
    private float turnTimer;
    private bool matchRunning;

    private void Awake()
    {
        players = GetComponent<MinigamePlayers>();
        cameras = GetComponent<MinigameCameraRig>();
        menu = GetComponent<MinigameStartMenu>();
        players.RigFactory = CreateAvatar;
        BuildArena();
        BuildUi();
    }

    // ---- Minigame hooks --------------------------------------------------------------------------

    protected override void OnBegin(IMinigameContext matchContext)
    {
        context = matchContext;
        matchRunning = true;
        turnTimer = turnSeconds;
        players.SetActivePlayer(0);
        PlaceAvatars();
        foreach (Transform coin in coins) PlaceCoin(coin);
    }

    protected override void OnTick(IMinigameContext matchContext, float deltaTime)
    {
        context = matchContext;
        bool turnBased = IsTurnBased;
        for (int i = 0; i < players.PlayerCount; i++)
        {
            PlayerRig rig = players.RigOf(i);
            if (rig == null || (turnBased && i != players.ActivePlayer)) continue;
            foreach (Transform coin in coins)
            {
                if (Vector3.Distance(Flat(rig.transform.position), Flat(coin.position)) > 1.1f) continue;
                context.AddScore(i, 1);
                PlaceCoin(coin);
                if (turnBased) PassTurn();
            }
        }

        if (turnBased)
        {
            turnTimer -= deltaTime;
            if (turnTimer <= 0f) PassTurn();
        }
        RefreshHud();
    }

    public override void ResetForMenu()
    {
        matchRunning = false;
        PlaceAvatars();
    }

    public override void SetHudVisible(bool visible)
    {
        if (hud != null) hud.SetActive(visible);
    }

    // ---- Movement (also in the lobby, to try the cameras) ----------------------------------------

    private void Update()
    {
        if (menu != null && (menu.IsPaused || menu.IsSyncWindowOpen)) return;
        bool turnBased = matchRunning && IsTurnBased;
        for (int i = 0; i < players.PlayerCount; i++)
        {
            if (turnBased && i != players.ActivePlayer) continue;
            Player player = PlayerRoster.Get(i);
            PlayerRig rig = players.RigOf(i);
            if (player == null || rig == null) continue;
            Move(player, rig, i);
        }
    }

    private void Move(Player player, PlayerRig rig, int index)
    {
        Vector2 stick = Vector2.zero;
        stick = StrongerStick(StrongerStick(stick, player.Right), player.Left);
        if (stick.magnitude < 0.15f) stick = Vector2.zero;

        // Push the stick "up" = away from this player's camera.
        Camera view = cameras.CameraOf(index);
        float yaw = view != null ? view.transform.eulerAngles.y : 0f;
        Vector3 direction = Quaternion.Euler(0f, yaw, 0f) * new Vector3(stick.x, 0f, stick.y);

        if (player.ConfirmPressed) dashUntil[rig] = Time.time + dashSeconds;
        bool dashing = dashUntil.TryGetValue(rig, out float until) && Time.time < until;
        float speed = dashing ? dashSpeed : moveSpeed;
        Vector3 forward = dashing && direction.sqrMagnitude < 0.01f ? rig.transform.forward : direction;

        Vector3 position = rig.transform.position + forward * (speed * Time.deltaTime);
        float half = arenaSize * 0.5f - 0.6f;
        Vector3 local = arena.InverseTransformPoint(position);
        local.x = Mathf.Clamp(local.x, -half, half);
        local.z = Mathf.Clamp(local.z, -half, half);
        local.y = 0f;
        rig.transform.position = arena.TransformPoint(local);
        if (direction.sqrMagnitude > 0.01f)
            rig.transform.rotation = Quaternion.Slerp(rig.transform.rotation, Quaternion.LookRotation(direction), Time.deltaTime * 12f);
    }

    private static Vector2 StrongerStick(Vector2 current, MotionDevice device) =>
        device != null && device.IsConnected && device.HasPrimaryStick && device.PrimaryStick.sqrMagnitude > current.sqrMagnitude
            ? device.PrimaryStick : current;

    private bool IsTurnBased => players.PlayerCount > 1 && players.CurrentLayout == CameraLayout.TurnBased;

    private void PassTurn()
    {
        players.NextTurn();
        turnTimer = turnSeconds;
    }

    // ---- World -----------------------------------------------------------------------------------

    private PlayerRig CreateAvatar(int index)
    {
        var avatar = new GameObject("Party Avatar");
        GameObject body = GameObject.CreatePrimitive(PrimitiveType.Capsule);
        body.name = "Body";
        body.transform.SetParent(avatar.transform, false);
        body.transform.localPosition = new Vector3(0f, 1f, 0f);
        Destroy(body.GetComponent<Collider>());
        GameObject nose = GameObject.CreatePrimitive(PrimitiveType.Cube);
        nose.name = "Nose";
        nose.transform.SetParent(avatar.transform, false);
        nose.transform.localPosition = new Vector3(0f, 1.5f, 0.45f);
        nose.transform.localScale = new Vector3(0.3f, 0.2f, 0.3f);
        Destroy(nose.GetComponent<Collider>());

        var head = new GameObject("View Target").transform;
        head.SetParent(avatar.transform, false);
        head.localPosition = new Vector3(0f, 1.2f, 0f);

        PlayerRig rig = avatar.AddComponent<PlayerRig>();
        rig.SetViewTarget(head, 1.2f);
        rig.SetColorRenderers(body.GetComponent<Renderer>(), nose.GetComponent<Renderer>());
        return rig;
    }

    private void PlaceAvatars()
    {
        int count = players.PlayerCount;
        for (int i = 0; i < count; i++)
        {
            PlayerRig rig = players.RigOf(i);
            if (rig == null) continue;
            float angle = (i / (float)Mathf.Max(1, count)) * Mathf.PI * 2f;
            Vector3 local = new Vector3(Mathf.Sin(angle), 0f, -Mathf.Cos(angle)) * (arenaSize * 0.25f);
            rig.transform.position = arena.TransformPoint(local);
            rig.transform.rotation = Quaternion.LookRotation(arena.position - rig.transform.position + Vector3.forward * 0.001f);
        }
    }

    private void BuildArena()
    {
        arena = new GameObject("Party Arena").transform;
        arena.SetParent(transform, false);

        GameObject floor = GameObject.CreatePrimitive(PrimitiveType.Plane);
        floor.name = "Floor";
        floor.transform.SetParent(arena, false);
        floor.transform.localScale = new Vector3(arenaSize / 10f, 1f, arenaSize / 10f);
        Tint(floor, new Color(0.2f, 0.32f, 0.4f));

        for (int side = 0; side < 4; side++)
        {
            GameObject wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            wall.name = "Wall";
            wall.transform.SetParent(arena, false);
            Vector3 normal = Quaternion.Euler(0f, side * 90f, 0f) * Vector3.forward;
            wall.transform.localPosition = normal * (arenaSize * 0.5f) + Vector3.up * 0.4f;
            wall.transform.localRotation = Quaternion.LookRotation(normal);
            wall.transform.localScale = new Vector3(arenaSize, 0.8f, 0.3f);
            Tint(wall, new Color(0.85f, 0.85f, 0.8f));
        }

        for (int i = 0; i < coinCount; i++)
        {
            GameObject coin = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            coin.name = "Coin";
            Destroy(coin.GetComponent<Collider>());
            coin.transform.SetParent(arena, false);
            coin.transform.localScale = new Vector3(0.8f, 0.08f, 0.8f);
            coin.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            Tint(coin, new Color(1f, 0.82f, 0.2f));
            coins.Add(coin.transform);
            PlaceCoin(coin.transform);
        }

        if (FindObjectOfType<Light>() == null)
        {
            var sun = new GameObject("Sun").AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.transform.rotation = Quaternion.Euler(50f, -30f, 0f);
        }
    }

    private void PlaceCoin(Transform coin)
    {
        float half = arenaSize * 0.5f - 1.5f;
        coin.localPosition = new Vector3(Random.Range(-half, half), 0.9f, Random.Range(-half, half));
    }

    private void LateUpdate()
    {
        foreach (Transform coin in coins)
            coin.Rotate(Vector3.forward, 120f * Time.deltaTime, Space.Self);
    }

    private static void Tint(GameObject target, Color color)
    {
        var block = new MaterialPropertyBlock();
        block.SetColor("_Color", color);
        block.SetColor("_BaseColor", color);
        target.GetComponent<Renderer>().SetPropertyBlock(block);
    }

    private static Vector3 Flat(Vector3 value) => new Vector3(value.x, 0f, value.z);

    // ---- UI --------------------------------------------------------------------------------------

    private void BuildUi()
    {
        var canvasObject = new GameObject("Party Test UI", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
        canvasObject.transform.SetParent(transform, false);
        Canvas canvas = canvasObject.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        CanvasScaler scaler = canvasObject.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        TMP_Text title = Label("Title", canvas.transform, new Vector2(0f, 0.9f), new Vector2(1f, 1f), 64f);
        TMP_Text prompt = Label("Prompt", canvas.transform, new Vector2(0f, 0f), new Vector2(1f, 0.08f), 36f);

        var resultPanel = new GameObject("Result Panel", typeof(RectTransform), typeof(Image));
        var resultRect = (RectTransform)resultPanel.transform;
        resultRect.SetParent(canvas.transform, false);
        resultRect.anchorMin = new Vector2(0.25f, 0.15f);
        resultRect.anchorMax = new Vector2(0.75f, 0.85f);
        resultRect.offsetMin = resultRect.offsetMax = Vector2.zero;
        resultPanel.GetComponent<Image>().color = new Color(0.04f, 0.08f, 0.18f, 0.92f);
        TMP_Text result = Label("Result", resultRect, Vector2.zero, Vector2.one, 72f);
        resultPanel.SetActive(false);

        hud = new GameObject("HUD", typeof(RectTransform));
        var hudRect = (RectTransform)hud.transform;
        hudRect.SetParent(canvas.transform, false);
        hudRect.anchorMin = Vector2.zero;
        hudRect.anchorMax = Vector2.one;
        hudRect.offsetMin = hudRect.offsetMax = Vector2.zero;
        hudLabel = Label("Scores", hudRect, new Vector2(0f, 0.92f), new Vector2(1f, 1f), 40f);
        hud.SetActive(false);

        menu.SetRuntimeLabels(title, prompt, result, resultPanel);
    }

    private static TMP_Text Label(string objectName, Transform parent, Vector2 anchorMin, Vector2 anchorMax, float size)
    {
        var rect = (RectTransform)new GameObject(objectName, typeof(RectTransform)).transform;
        rect.SetParent(parent, false);
        rect.anchorMin = anchorMin;
        rect.anchorMax = anchorMax;
        rect.offsetMin = new Vector2(20f, 8f);
        rect.offsetMax = new Vector2(-20f, -8f);
        TextMeshProUGUI text = rect.gameObject.AddComponent<TextMeshProUGUI>();
        text.alignment = TextAlignmentOptions.Center;
        text.enableAutoSizing = true;
        text.fontSizeMin = 18f;
        text.fontSizeMax = size;
        text.raycastTarget = false;
        return text;
    }

    private void RefreshHud()
    {
        if (hudLabel == null || context == null) return;
        var text = new System.Text.StringBuilder();
        for (int i = 0; i < players.PlayerCount; i++)
        {
            Player player = PlayerRoster.Get(i);
            if (player == null) continue;
            text.Append($"<color=#{ColorUtility.ToHtmlStringRGB(player.Color)}>{player.Name}: {context.ScoreOf(i)}</color>   ");
        }
        text.Append($"<alpha=#B0>{Mathf.CeilToInt(menu.RemainingSeconds)} s<alpha=#FF>");
        if (IsTurnBased)
        {
            Player active = players.ActivePlayerInfo;
            if (active != null)
                text.Append($"\n<size=80%><color=#{ColorUtility.ToHtmlStringRGB(active.Color)}>{string.Format(turnText, active.Name)}</color></size>");
        }
        if (hudLabel.text != text.ToString()) hudLabel.text = text.ToString();
    }
}
