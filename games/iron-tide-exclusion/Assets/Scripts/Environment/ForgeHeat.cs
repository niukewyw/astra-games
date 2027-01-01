using System;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>One visible vent crossing in the smelting yard. The two paths
/// outside the yellow rails and the whole raised gallery remain cold.</summary>
[DisallowMultipleComponent]
public sealed class ForgeHeat : MonoBehaviour
{
    public enum Stage { Cold, Warning, Venting }
    public const float IdleSeconds = 9.1f;
    public const float WarningSeconds = 2.4f;
    public const float CycleSeconds = IdleSeconds + WarningSeconds + 2.1f;
    private static readonly int Emission = Shader.PropertyToID("_EmissionColor");
    private static readonly int Rate = Shader.PropertyToID("_Rate");
    [SerializeField] private Transform bridge, traveler, impact;
    [SerializeField] private MeshRenderer panel;
    [SerializeField] private MeshRenderer[] flow;
    private MaterialPropertyBlock paint;
    private ParticleSystem sparks;
    private Vector3 carriage;
    private float clock, shift, nextHit, nearby;
    private bool reduced;
    private Stage announced;

    public Stage Current { get; private set; }
    public Transform Bridge => bridge;
    public Transform Traveler => traveler;
    public int DamageCount { get; private set; }
    public static Stage Phase(float seconds)
    {
        float p = Mathf.Repeat(seconds, CycleSeconds);
        return p < IdleSeconds ? Stage.Cold : p < IdleSeconds + WarningSeconds ? Stage.Warning : Stage.Venting;
    }

    public static bool Exposed(Vector3 feet) => Mathf.Abs(feet.x) <= 1.015f &&
        Mathf.Abs(feet.z) <= 1.29f && feet.y >= -.19f && feet.y < 1.52f;

#if UNITY_EDITOR
    public void Author(Transform crossing, Transform trolley, Transform pour, MeshRenderer strips, MeshRenderer[] metal)
    {
        if (!crossing || !trolley || !pour || !strips || metal == null || metal.Length < 2)
            throw new InvalidOperationException("Incomplete Forge heat rig");
        bridge = crossing;
        traveler = trolley;
        impact = pour;
        panel = strips;
        flow = metal;
    }
#endif

    private void Awake()
    {
        if (!panel || !traveler || !bridge || !impact || flow == null)
        {
            enabled = false;
            return;
        }
        carriage = transform.InverseTransformPoint(traveler.position);
        paint = new MaterialPropertyBlock();
        MakeSparks();
        Motion(GameSettings.Current.reducedMotion);
        Paint();
    }

    private void MakeSparks()
    {
        var sprite = Resources.Load<Material>("RuntimeSprites");
        if (!sprite || !SystemInfo.supportsInstancing && Application.isBatchMode) return;
        var source = new GameObject("Metal spatter");
        source.transform.SetParent(impact, false);
        source.transform.localPosition = new Vector3(0, .037f, 0);
        source.transform.localRotation = Quaternion.Euler(-90f, 0, 0);
        sparks = source.AddComponent<ParticleSystem>();
        sparks.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = sparks.main;
        main.loop = true;
        main.playOnAwake = false;
        main.maxParticles = 31;
        main.startSpeed = new ParticleSystem.MinMaxCurve(1.13f, 2.85f);
        main.startLifetime = new ParticleSystem.MinMaxCurve(.16f, .47f);
        main.startSize = new ParticleSystem.MinMaxCurve(.007f, .022f);
        main.startColor = new Color(1f, .698f, .13f, .86f);
        main.gravityModifier = .84f;
        var shape = sparks.shape;
        shape.shapeType = ParticleSystemShapeType.Cone;
        shape.radius = .274f;
        shape.angle = 52f;
        var emission = sparks.emission;
        emission.rateOverTime = 24f;
        var trail = source.GetComponent<ParticleSystemRenderer>();
        trail.sharedMaterial = sprite;
        trail.shadowCastingMode = ShadowCastingMode.Off;
        trail.receiveShadows = false;
        trail.renderMode = ParticleSystemRenderMode.Stretch;
        trail.velocityScale = .017f;
        trail.lengthScale = 2.6f;
    }

    private void Motion(bool calm)
    {
        reduced = calm;
        if (sparks)
        {
            if (calm) sparks.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            else sparks.Play();
        }
        paint.Clear();
        paint.SetFloat(Rate, calm ? .126f : 1f);
        foreach (var surface in flow) if (surface) surface.SetPropertyBlock(paint);
    }

    private void Paint()
    {
        Color color = new Color(.24f, .143f, .011f);
        if (Current == Stage.Warning)
            color = new Color(1.71f, .521f, .018f) * (reduced ? 1f : 1f + .32f * Mathf.Sin(clock * 8f));
        if (Current == Stage.Venting) color = new Color(3.64f, .116f, .006f);
        paint.Clear();
        paint.SetColor(Emission, color);
        panel.SetPropertyBlock(paint);
    }

    private void Update()
    {
        if (Time.deltaTime <= 0 || MissionDirector.IsGameOver || ProductMenuController.IsPaused) return;
        if (GameSettings.Current.reducedMotion != reduced) Motion(GameSettings.Current.reducedMotion);
        if (!reduced)
        {
            // Along the actual inclined track, including its small elevation change.
            shift = Mathf.Repeat(shift + Time.deltaTime, 29f);
            float t = Mathf.SmoothStep(0f, 1f, Mathf.PingPong((shift - 4f) / 12.5f, 1f));
            if (shift < 4f) t = 0f;
            traveler.position = transform.TransformPoint(carriage + new Vector3(7.45f, .579f, -9.38f) * (.183f * t));
        }
        clock = Mathf.Repeat(clock + Time.deltaTime, CycleSeconds);
        var before = Current;
        Current = Phase(clock);
        if (before != Current || Current == Stage.Warning && !reduced) Paint();
        if (Current == Stage.Cold)
        {
            nearby = 0f;
            announced = Stage.Cold;
            return;
        }
        var player = PlayerController.Instance;
        if (!player) return;
        var feet = bridge.InverseTransformPoint(player.transform.position);
        if (feet.sqrMagnitude > 81f)
        {
            nearby = 0f;
            return;
        }
        nearby += Time.deltaTime;
        if (announced != Current)
        {
            announced = Current;
            bool release = Current == Stage.Venting;
            var grating = bridge.position + Vector3.up * .21f;
            HUDController.Instance?.Caption(release ? "热桥正在排压" : "热桥即将排压", grating, 1.6f, 2);
            AudioFeedback.Instance?.BridgePressure(grating, release);
        }
        // Give a player arriving mid-release a short reaction interval too.
        if (Current != Stage.Venting || nearby < .64f || Time.time < nextHit || !Exposed(feet)) return;
        if (player.ApplyDamage(new DamageInfo(7f, player.transform.position + Vector3.up, Vector3.up, gameObject)))
        {
            nextHit = Time.time + .81f;
            DamageCount++;
            HUDController.Instance?.ShowMessage("热桥排压  ·  退至黄线外", 1.24f);
        }
    }
}
