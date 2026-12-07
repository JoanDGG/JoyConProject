using UnityEngine;

/// <summary>
/// Pooled particle effects for the match: one particle system per effect, reused with Emit(),
/// never instantiated per event. Textures and materials are generated at startup.
/// </summary>
[System.Serializable]
public sealed class MinigameVfx
{
    public bool hitSparks = true;
    [Min(0)] public int sparksMin = 10;
    [Min(0)] public int sparksMax = 28;
    public bool bounceMarks = true;
    [Tooltip("Soft blob shadow under the ball: makes its height and landing spot much easier to read.")]
    public bool ballShadow = true;
    [Range(0f, 1f)] public float shadowOpacity = 0.45f;
    public bool victoryConfetti = true;

    private Transform root;
    private ParticleSystem sparks, flash, dust, ring, confetti;
    private Transform shadow;
    private Material shadowMaterial;
    private Color shadowColor;

    public void Build(Transform host, Color accent, Color light, Color court, Color[] confettiColors)
    {
        root = new GameObject("Minigame VFX").transform;
        root.SetParent(host, false);

        Texture2D dot = CreateRadialTexture(64, ring: false);
        Texture2D ringTexture = CreateRadialTexture(128, ring: true);
        Texture2D square = CreateSquareTexture();
        Material additive = CreateMaterial(dot, additive: true);
        Material soft = CreateMaterial(dot, additive: false);
        Material ringMaterial = CreateMaterial(ringTexture, additive: false);
        Material confettiMaterial = CreateMaterial(square, additive: false);

        sparks = CreateSystem("Hit Sparks", additive, 300);
        var main = sparks.main;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.18f, 0.42f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(3f, 9f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.025f, 0.06f);
        main.startColor = new ParticleSystem.MinMaxGradient(Color.white, accent);
        main.gravityModifier = 0.8f;
        var shape = sparks.shape;
        shape.enabled = true;
        shape.shapeType = ParticleSystemShapeType.Cone;
        shape.angle = 38f;
        shape.radius = 0.04f;
        SetFadeOut(sparks, Color.white, accent);
        SetShrink(sparks, 1f, 0f);
        var sparkRenderer = sparks.GetComponent<ParticleSystemRenderer>();
        sparkRenderer.renderMode = ParticleSystemRenderMode.Stretch;
        sparkRenderer.velocityScale = 0.045f;
        sparkRenderer.lengthScale = 1.5f;

        flash = CreateSystem("Hit Flash", additive, 10);
        main = flash.main;
        main.startLifetime = 0.12f;
        main.startSpeed = 0f;
        main.startSize = 0.55f;
        main.startColor = Color.Lerp(Color.white, accent, 0.35f);
        SetFadeOut(flash, Color.white, accent);
        SetShrink(flash, 0.6f, 1.4f);

        dust = CreateSystem("Bounce Dust", soft, 120);
        main = dust.main;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.35f, 0.6f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.3f, 1.2f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.07f, 0.16f);
        Color dustColor = Color.Lerp(court, light, 0.65f);
        dustColor.a = 0.55f;
        main.startColor = dustColor;
        main.gravityModifier = -0.03f;
        shape = dust.shape;
        shape.enabled = true;
        shape.shapeType = ParticleSystemShapeType.Cone;
        shape.angle = 70f;
        shape.radius = 0.05f;
        SetFadeOut(dust, Color.white, Color.white);
        SetShrink(dust, 1f, 1.6f);

        ring = CreateSystem("Bounce Ring", ringMaterial, 20);
        main = ring.main;
        main.startLifetime = 0.55f;
        main.startSpeed = 0f;
        main.startSize = 0.85f;
        main.startRotation3D = true;
        main.startRotationX = Mathf.PI * 0.5f;
        Color ringColor = light;
        ringColor.a = 0.8f;
        main.startColor = ringColor;
        SetFadeOut(ring, Color.white, Color.white);
        SetShrink(ring, 0.35f, 1f);
        ring.GetComponent<ParticleSystemRenderer>().alignment = ParticleSystemRenderSpace.World;

        confetti = CreateSystem("Confetti", confettiMaterial, 400);
        main = confetti.main;
        main.startLifetime = new ParticleSystem.MinMaxCurve(2.4f, 3.4f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(3.5f, 7f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.05f, 0.11f);
        main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        main.gravityModifier = 0.45f;
        main.startColor = new ParticleSystem.MinMaxGradient(CreatePaletteGradient(confettiColors))
        {
            mode = ParticleSystemGradientMode.RandomColor
        };
        shape = confetti.shape;
        shape.enabled = true;
        shape.shapeType = ParticleSystemShapeType.Cone;
        shape.angle = 32f;
        shape.radius = 0.4f;
        var spin = confetti.rotationOverLifetime;
        spin.enabled = true;
        spin.z = new ParticleSystem.MinMaxCurve(-6f, 6f);
        var drag = confetti.limitVelocityOverLifetime;
        drag.enabled = true;
        drag.limit = 100f;
        drag.dampen = 0f;
        drag.drag = 0.9f;
        SetFadeOut(confetti, Color.white, Color.white, fadeStart: 0.75f);

        shadowColor = new Color(0.02f, 0.04f, 0.1f, 1f);
        GameObject shadowObject = GameObject.CreatePrimitive(PrimitiveType.Quad);
        shadowObject.name = "Ball Shadow";
        Object.Destroy(shadowObject.GetComponent<Collider>());
        shadow = shadowObject.transform;
        shadow.SetParent(root, false);
        shadow.rotation = Quaternion.Euler(90f, 0f, 0f);
        MeshRenderer shadowRenderer = shadowObject.GetComponent<MeshRenderer>();
        shadowRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        shadowRenderer.receiveShadows = false;
        shadowMaterial = CreateMaterial(dot, additive: false);
        shadowRenderer.sharedMaterial = shadowMaterial;
        shadowObject.SetActive(false);
    }

    public void HitSparks(Vector3 position, Vector3 direction, float power)
    {
        if (!hitSparks || sparks == null)
            return;
        Transform t = sparks.transform;
        t.position = position;
        t.rotation = Quaternion.LookRotation(direction.sqrMagnitude > 0.0001f ? direction : Vector3.forward);
        sparks.Emit(Mathf.RoundToInt(Mathf.Lerp(sparksMin, sparksMax, power)));
        flash.transform.position = position;
        var parameters = new ParticleSystem.EmitParams { startSize = Mathf.Lerp(0.35f, 0.75f, power) };
        flash.Emit(parameters, 1);
    }

    public void Bounce(Vector3 ballPosition, float surfaceY, float strength)
    {
        if (!bounceMarks || dust == null)
            return;
        Vector3 ground = new Vector3(ballPosition.x, surfaceY + 0.02f, ballPosition.z);
        dust.transform.SetPositionAndRotation(ground, Quaternion.LookRotation(Vector3.up));
        dust.Emit(Mathf.RoundToInt(Mathf.Lerp(4f, 10f, strength)));
        ring.transform.position = ground;
        ring.Emit(1);
    }

    public void Confetti(Vector3 position, Vector3 up)
    {
        if (!victoryConfetti || confetti == null)
            return;
        confetti.transform.SetPositionAndRotation(position, Quaternion.LookRotation(up));
        confetti.Emit(140);
    }

    /// <summary>Keeps the blob shadow under the ball, smaller and fainter the higher the ball is.</summary>
    public void UpdateShadow(Transform ball, bool visible, float surfaceY)
    {
        if (shadow == null)
            return;
        bool show = ballShadow && visible && ball != null;
        if (shadow.gameObject.activeSelf != show)
            shadow.gameObject.SetActive(show);
        if (!show)
            return;

        float radius = 0.5f * Mathf.Max(ball.lossyScale.x, Mathf.Max(ball.lossyScale.y, ball.lossyScale.z));
        float height = Mathf.Max(0f, ball.position.y - radius - surfaceY);
        float closeness = 1f / (1f + height * 0.6f);
        shadow.position = new Vector3(ball.position.x, surfaceY + 0.012f, ball.position.z);
        shadow.localScale = Vector3.one * (radius * 2.6f * Mathf.Lerp(0.6f, 1f, closeness));
        Color color = shadowColor;
        color.a = shadowOpacity * closeness;
        shadowMaterial.color = color;
    }

    private ParticleSystem CreateSystem(string name, Material material, int maxParticles)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(root, false);
        ParticleSystem system = go.AddComponent<ParticleSystem>();
        system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = system.main;
        main.playOnAwake = false;
        main.loop = true;
        main.duration = 1f;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = maxParticles;
        main.scalingMode = ParticleSystemScalingMode.Hierarchy;
        var emission = system.emission;
        emission.rateOverTime = 0f;
        var shape = system.shape;
        shape.enabled = false;
        var renderer = go.GetComponent<ParticleSystemRenderer>();
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        system.Play();
        return system;
    }

    private static void SetFadeOut(ParticleSystem system, Color start, Color end, float fadeStart = 0.35f)
    {
        var color = system.colorOverLifetime;
        color.enabled = true;
        Gradient gradient = new Gradient();
        gradient.SetKeys(
            new[] { new GradientColorKey(start, 0f), new GradientColorKey(end, 1f) },
            new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, fadeStart), new GradientAlphaKey(0f, 1f) });
        color.color = gradient;
    }

    private static void SetShrink(ParticleSystem system, float from, float to)
    {
        var size = system.sizeOverLifetime;
        size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, from, 1f, to));
    }

    private static Gradient CreatePaletteGradient(Color[] colors)
    {
        if (colors == null || colors.Length == 0)
            colors = new[] { Color.white };
        int count = Mathf.Min(colors.Length, 8);
        GradientColorKey[] keys = new GradientColorKey[count];
        for (int i = 0; i < count; i++)
            keys[i] = new GradientColorKey(colors[i], count == 1 ? 0f : i / (float)(count - 1));
        Gradient gradient = new Gradient { mode = GradientMode.Fixed };
        gradient.SetKeys(keys, new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 1f) });
        return gradient;
    }

    private static Material CreateMaterial(Texture texture, bool additive)
    {
        // Additive particles glow; falls back to alpha blending if the shader was stripped from a build.
        Shader shader = additive ? Shader.Find("Legacy Shaders/Particles/Additive") : null;
        if (shader == null)
            shader = Shader.Find("Sprites/Default");
        Material material = new Material(shader) { mainTexture = texture };
        return material;
    }

    private static Texture2D CreateRadialTexture(int size, bool ring)
    {
        Texture2D texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
        {
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Bilinear
        };
        Color32[] pixels = new Color32[size * size];
        float half = (size - 1) * 0.5f;
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float r = Mathf.Sqrt((x - half) * (x - half) + (y - half) * (y - half)) / half;
                float alpha = ring
                    ? Mathf.Clamp01(1f - Mathf.Abs(r - 0.82f) / 0.1f)
                    : Mathf.Clamp01(1f - r) * Mathf.Clamp01(1f - r);
                pixels[y * size + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(alpha * 255f));
            }
        }
        texture.SetPixels32(pixels);
        texture.Apply(false, true);
        return texture;
    }

    private static Texture2D CreateSquareTexture()
    {
        Texture2D texture = new Texture2D(4, 4, TextureFormat.RGBA32, false)
        {
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Point
        };
        Color32[] pixels = new Color32[16];
        for (int i = 0; i < pixels.Length; i++)
            pixels[i] = new Color32(255, 255, 255, 255);
        texture.SetPixels32(pixels);
        texture.Apply(false, true);
        return texture;
    }
}
