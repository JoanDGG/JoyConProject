using UnityEngine;

/// <summary>Builds a playable tennis test scene at runtime, including the Joy-Con input source.</summary>
public sealed class TennisSceneSetup : MonoBehaviour
{
    [SerializeField, Min(10f)] private float matchDuration = 60f;
    [SerializeField] private bool showDebugs;
    [SerializeField] private bool useLeftJoyCon = true;
    [SerializeField] private GameObject joyConLeftPrefab;
    [SerializeField] private GameObject joyConRightPrefab;

    private sealed class TennisContext : IMinigameContext
    {
        private readonly JoyConInputSource input;
        public float RemainingSeconds { get; set; }
        private readonly PlayerScores scores = new PlayerScores();
        public int Score => scores[0];
        public bool IsComplete { get; private set; }
        public string ResultMessage { get; private set; }
        public VirtualControllerState Controller => input != null ? input.State : default;

        public TennisContext(JoyConInputSource source, float duration)
        {
            input = source;
            RemainingSeconds = duration;
        }

        public void AddScore(int amount) => scores.Add(0, amount);
        public int ScoreOf(int player) => scores[player];
        public void AddScore(int player, int amount) => scores.Add(player, amount);
        public void Complete(string message = "")
        {
            IsComplete = true;
            ResultMessage = message;
        }
    }

    private JoyConInputSource input;
    private TennisMinigame tennis;
    private TennisContext context;
    private JoyConCylinderMover leftControllerMover;
    private JoyConCylinderMover rightControllerMover;

    private void Awake()
    {
        JoyConDebugSettings.SetEnabled(showDebugs);
        ConfigureLight();
        input = new GameObject("Joy-Con Input (Left)").AddComponent<JoyConInputSource>();
        input.ConfigureDevice(useLeftJoyCon);
        input.gameObject.name = useLeftJoyCon ? "Joy-Con Input (Left)" : "Joy-Con Input (Right)";
        tennis = BuildCourtAndMatch(out Transform player, out Transform opponent,
            out Transform ball, out Transform opponentRacketPoint);
        Transform cameraTransform = ConfigureCamera(player);
        Transform playerRacketPoint = SpawnFirstPersonControllers(cameraTransform, player);
        tennis.Configure(player, opponent, ball, playerRacketPoint, opponentRacketPoint);
        tennis.ConfigurePlayerStickMovement(false);
        context = new TennisContext(input, matchDuration);
        tennis.Ended += OnMatchEnded;
        tennis.Begin(context);
    }

    private void Update()
    {
        if (tennis == null || context == null || context.IsComplete) return;
        context.RemainingSeconds = Mathf.Max(0f, context.RemainingSeconds - Time.deltaTime);
        tennis.Tick(context, Time.deltaTime);
        if (context.RemainingSeconds <= 0f && !context.IsComplete)
            context.Complete("Se acabó el tiempo");
    }

    private void OnMatchEnded(MinigameResult result) => context.Complete(result.Message);

    private TennisMinigame BuildCourtAndMatch(out Transform player, out Transform opponent,
        out Transform ball, out Transform opponentRacketPoint)
    {
        const float halfWidth = 4.1f;
        const float nearBaseline = -8f;
        const float farBaseline = 8f;

        GameObject courtRoot = new GameObject("Tennis Court");
        CreatePrimitive(PrimitiveType.Plane, "Court Surface", courtRoot.transform,
            new Vector3(0f, 0f, 0f), new Vector3(0.82f, 1f, 1.6f), new Color(0.12f, 0.42f, 0.25f));
        CreateCourtLines(courtRoot.transform, halfWidth, nearBaseline, farBaseline);
        CreatePrimitive(PrimitiveType.Cube, "Net", courtRoot.transform,
            new Vector3(0f, 0.55f, 0f), new Vector3(8.3f, 1.1f, 0.12f), new Color(0.88f, 0.9f, 0.82f));

        GameObject matchRoot = new GameObject("Tennis Match");
        GameObject playerObject = new GameObject("First Person Player");
        playerObject.transform.SetParent(matchRoot.transform, true);
        playerObject.transform.position = new Vector3(0f, 0f, -7.1f);
        player = playerObject.transform;
        opponent = CreatePrimitive(PrimitiveType.Capsule, "Opponent", matchRoot.transform,
            new Vector3(0f, 0.9f, 7.1f), new Vector3(0.75f, 0.9f, 0.55f), new Color(0.9f, 0.25f, 0.2f)).transform;
        opponent.rotation = Quaternion.Euler(0f, 180f, 0f);

        opponentRacketPoint = CreateAnchor("Opponent Racket Point", opponent, new Vector3(0f, 0.1f, 0.65f));
        ball = CreatePrimitive(PrimitiveType.Sphere, "Tennis Ball", matchRoot.transform,
            new Vector3(0f, 0.35f, -6.8f), Vector3.one * 0.32f, new Color(0.86f, 0.95f, 0.18f)).transform;

        TennisMinigame game = matchRoot.AddComponent<TennisMinigame>();
        return game;
    }

    private Transform SpawnFirstPersonControllers(Transform cameraTransform, Transform playerRoot)
    {
        Transform left = SpawnController(joyConLeftPrefab, "JoyConLeft (Hand)", cameraTransform,
            new Vector3(-0.34f, -0.34f, 0.72f), useLeftJoyCon ? playerRoot : null);
        Transform right = SpawnController(joyConRightPrefab, "JoyConRight (Racket Hand)", cameraTransform,
            new Vector3(0.34f, -0.34f, 0.72f), useLeftJoyCon ? null : playerRoot);

        if (left == null || right == null)
        {
            Debug.LogError("Assign both JoyConLeft and JoyConRight prefabs to Tennis Scene Setup.", this);
            return CreateAnchor("Fallback Racket Point", cameraTransform, new Vector3(0.4f, -0.1f, 1.1f));
        }

        Transform racketPoint = CreateAnchor("Racket Contact Point", right, new Vector3(0f, 0.45f, 0f));
        return racketPoint;
    }

    private Transform SpawnController(GameObject prefab, string instanceName,
        Transform cameraTransform, Vector3 localPosition, Transform stickMovementTarget)
    {
        if (prefab == null) return null;
        GameObject instance = Instantiate(prefab, cameraTransform, false);
        instance.name = instanceName;
        instance.transform.localPosition = localPosition;
        instance.transform.localRotation = Quaternion.identity;
        instance.transform.localScale = Vector3.one * 0.14f;
        JoyConCylinderMover mover = instance.GetComponent<JoyConCylinderMover>();
        if (mover != null)
        {
            mover.SetDebugReadout(false);
            mover.ConfigureForFirstPersonHand();
            if (stickMovementTarget != null)
                mover.ConfigureStickMovementTarget(stickMovementTarget, 6f, -4.1f, 4.1f);
            if (instanceName.StartsWith("JoyConLeft")) leftControllerMover = mover;
            else rightControllerMover = mover;
        }
        return instance.transform;
    }

    private void CreateCourtLines(Transform parent, float halfWidth, float nearBaseline, float farBaseline)
    {
        Color line = new Color(0.93f, 0.95f, 0.88f);
        CreatePrimitive(PrimitiveType.Cube, "Near Baseline", parent,
            new Vector3(0f, 0.025f, nearBaseline), new Vector3(halfWidth * 2f, 0.035f, 0.08f), line);
        CreatePrimitive(PrimitiveType.Cube, "Far Baseline", parent,
            new Vector3(0f, 0.025f, farBaseline), new Vector3(halfWidth * 2f, 0.035f, 0.08f), line);
        CreatePrimitive(PrimitiveType.Cube, "Left Sideline", parent,
            new Vector3(-halfWidth, 0.025f, 0f), new Vector3(0.08f, 0.035f, farBaseline - nearBaseline), line);
        CreatePrimitive(PrimitiveType.Cube, "Right Sideline", parent,
            new Vector3(halfWidth, 0.025f, 0f), new Vector3(0.08f, 0.035f, farBaseline - nearBaseline), line);
        CreatePrimitive(PrimitiveType.Cube, "Center Service Line", parent,
            new Vector3(0f, 0.03f, 0f), new Vector3(0.06f, 0.04f, farBaseline - nearBaseline), line);
    }

    private static Transform CreateAnchor(string name, Transform parent, Vector3 localPosition)
    {
        GameObject anchor = new GameObject(name);
        anchor.transform.SetParent(parent, false);
        anchor.transform.localPosition = localPosition;
        return anchor.transform;
    }

    private static GameObject CreatePrimitive(PrimitiveType type, string name, Transform parent,
        Vector3 position, Vector3 scale, Color color)
    {
        GameObject obj = GameObject.CreatePrimitive(type);
        obj.name = name;
        obj.transform.SetParent(parent, true);
        obj.transform.position = position;
        obj.transform.localScale = scale;
        Collider collider = obj.GetComponent<Collider>();
        if (collider != null) collider.enabled = false;

        Renderer renderer = obj.GetComponent<Renderer>();
        if (renderer != null)
        {
            Material material = renderer.material;
            if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", color);
            if (material.HasProperty("_Color")) material.SetColor("_Color", color);
        }
        return obj;
    }

    private static Transform ConfigureCamera(Transform player)
    {
        Camera camera = Camera.main;
        if (camera == null) camera = FindObjectOfType<Camera>();
        if (camera == null)
        {
            GameObject cameraObject = new GameObject("Main Camera");
            cameraObject.tag = "MainCamera";
            camera = cameraObject.AddComponent<Camera>();
            cameraObject.AddComponent<AudioListener>();
        }
        camera.transform.SetParent(player, false);
        camera.transform.localPosition = new Vector3(0f, 1.65f, 0f);
        camera.transform.localRotation = Quaternion.identity;
        camera.fieldOfView = 55f;
        camera.backgroundColor = new Color(0.12f, 0.22f, 0.32f);
        return camera.transform;
    }

    private static void ConfigureLight()
    {
        Light light = FindObjectOfType<Light>();
        if (light == null) return;
        light.transform.rotation = Quaternion.Euler(50f, -30f, 0f);
        light.intensity = 1.25f;
    }

    private void OnGUI()
    {
        if (!JoyConDebugSettings.Enabled || input == null || context == null) return;
        string controllerStatus = $"Izquierdo: {StatusOf(leftControllerMover)} | Derecho: {StatusOf(rightControllerMover)}";
        if (input.IsCalibrating) controllerStatus += " — quieto para calibrar gyro";
        GUI.Box(new Rect(12f, 108f, 340f, 72f), "CONTROLES");
        GUI.Label(new Rect(26f, 138f, 310f, 24f), controllerStatus);
        string moveStickLabel = useLeftJoyCon ? "Stick izq" : "Stick der";
        GUI.Label(new Rect(26f, 160f, 310f, 20f), $"{moveStickLabel}: muévete | Mueve JoyCon der para golpear");

        if (context.IsComplete)
        {
            GUI.Box(new Rect(Screen.width * 0.5f - 170f, 24f, 340f, 72f), "FIN DE PARTIDA");
            GUI.Label(new Rect(Screen.width * 0.5f - 150f, 56f, 300f, 24f), context.ResultMessage);
        }
        else
        {
            GUI.Label(new Rect(Screen.width - 180f, 20f, 160f, 28f), $"Tiempo: {context.RemainingSeconds:0}");
        }
    }

    private static string StatusOf(JoyConCylinderMover mover)
    {
        return mover != null && mover.IsConnected ? "conectado" : "esperando";
    }
}
