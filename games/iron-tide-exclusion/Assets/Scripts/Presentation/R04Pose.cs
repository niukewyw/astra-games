using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Camera-independent carriage motion. CryoSentry supplies all gameplay decisions, including
/// sweep direction, diversion and lock. The rail stays attached when the optical head drops.
/// </summary>
[ExecuteAlways, DisallowMultipleComponent]
public sealed class R04Pose : MonoBehaviour, ICryoHead, ICryoStandby
{
    public Transform Head { get; private set; }
    public Transform EyeFocus { get; private set; }
    public Transform Muzzle { get; private set; }
    public Transform WeakL { get; private set; }
    public Transform WeakR { get; private set; }
    public bool Bound => model && Head;
    public bool Settled { get; private set; }
    public bool PoweredDown { get; private set; }
    public bool ConeActive => sweep != null && sweep.Active;
    public float ConeRange => sweep?.ForwardClearance ?? 0f;
    public float VentOpen { get; private set; }
    public float Recoil { get; private set; }
    public float Yaw { get; private set; }
    public float Pitch { get; private set; }
    public float GroundClearance { get; private set; }

    const float MaxYaw = 105f, MinPitch = -18f, MaxPitch = 62f;
    const float FallSeconds = 1.65f;
    // Stable plane found by the three supporting vertices of the detached head.
    // See Tools/Sentinels/R04/rest.py and Evidence/Sentinels/R04/R04_landing.json.
    const float RestPitch = -9.5409f, RestRoll = 141.417f, RestHeight = .48575f;
    static readonly int Emission = Shader.PropertyToID("_EmissionColor");
    static readonly int ColorId = Shader.PropertyToID("_Color");

    Transform model, muzzlePin;
    Joint turn, carriage, emitter, iris, left, right, tail;
    R04Sweep sweep;
    Group[] groups;
    MaterialPropertyBlock block;
    float floor, clock, heat, release, startPitch, startYaw, startVent, startIris, shotAge = 1f;
    bool hasPose;
    Vector3 bore;

    // FBX axes and intermediary scale are captured only at binding.
    sealed class Joint
    {
        internal readonly Transform Node;
        internal readonly Vector3 Rest;
        readonly Vector3 home, forward;
        readonly Quaternion before, basis;
        internal Joint(Transform node, Transform space)
        {
            Node = node;
            Rest = space.InverseTransformPoint(node.position);
            home = node.localPosition;
            forward = node.parent.InverseTransformVector(space.TransformVector(Vector3.forward));
            basis = Quaternion.Inverse(space.rotation) * node.rotation;
            before = node.localRotation * Quaternion.Inverse(basis);
        }
        internal void Rotate(float pitch, float yaw, float roll) =>
            Node.localRotation = before * Quaternion.Euler(pitch, yaw, roll) * basis;
        internal void Slide(float depth) => Node.localPosition = home + forward * depth;
        internal Quaternion Facing => Node.rotation * Quaternion.Inverse(basis);
    }

    enum Surface { Shell, Lens, Capacitor, Vent, Bore }
    sealed class Group
    {
        internal readonly List<MeshRenderer> Parts = new List<MeshRenderer>(12);
        internal Color Glow, Albedo;
    }

    public void Bind(Transform source, float floorDistance)=>Mount(source,floorDistance,false);

    internal void MountDisplay(Transform source)=>Mount(source,3,true);
    internal void ShowDisplay(Vector3 target,float charge,float dt)
        =>Sample(target,.85f,charge,0,0,dt);

    void Mount(Transform source,float floorDistance,bool display)
    {
        if (!source || source.parent != transform || !float.IsFinite(floorDistance) || floorDistance < 1.65f)
            throw new ArgumentException("R04 requires a direct model child and a clear landing surface");
        if (Bound)
        {
            if (model != source || !Mathf.Approximately(floor, floorDistance))
                throw new InvalidOperationException("R04 cannot be rebound to another mount");
            return;
        }
        model = source;
        floor = floorDistance;
        var nodes = model.GetComponentsInChildren<Transform>(true);
        Transform Pin(string key) => Array.Find(nodes, t => t.name == key)
            ?? throw new InvalidOperationException("Missing R04 anchor " + key);
        turn = new Joint(Pin("Traverse"), model);
        carriage = new Joint(Pin("Head"), model);
        emitter = new Joint(Pin("Emitter"), model);
        iris = new Joint(Pin("Iris"), model);
        tail = new Joint(Pin("Breakaway"), model);
        left = new Joint(Pin("RadiatorL"), model);
        right = new Joint(Pin("RadiatorR"), model);
        muzzlePin = Pin("Muzzle");
        groups = new Group[5];
        for (int i = 0; i < groups.Length; ++i) groups[i] = new Group();
        foreach (var part in carriage.Node.GetComponentsInChildren<MeshRenderer>(true))
        {
            string key = part.transform.parent.name;
            Surface surface;
            switch (key)
            {
                case "Eye": surface = Surface.Lens; break;
                case "WeakL": case "WeakR": surface = Surface.Capacitor; break;
                case "Thermal": surface = Surface.Vent; break;
                case "Emitter": surface = Surface.Bore; break;
                default: surface = Surface.Shell; break;
            }
            groups[(int)surface].Parts.Add(part);
        }
        foreach (var group in groups)
            if (group.Parts.Count == 0) throw new InvalidOperationException("R04 missing a surface group");
        block = new MaterialPropertyBlock();
        // Gameplay children use unit-scale, forward-facing frames even when the underlying
        // import has an axis conversion. No colliders or damage scripts are generated here.
        Head = NewMount("R04 head frame", model, carriage.Rest);
        Transform Mount(string key) => NewMount("R04 " + key, Head,
            model.InverseTransformPoint(Pin(key).position) - carriage.Rest);
        EyeFocus = Mount("EyeFocus");
        WeakL = Mount("WeakL");
        WeakR = Mount("WeakR");
        Muzzle = Mount("Muzzle");
        bore = Muzzle.localPosition;
        if(!display)sweep = new R04Sweep(EyeFocus);
        Paint(0f, 0f, 0f, 0f);
    }

    static Transform NewMount(string label, Transform owner, Vector3 at)
    {
        var socket = new GameObject(label).transform;
        socket.SetParent(owner, false);
        socket.localPosition = at;
        return socket;
    }

    public bool OnTarget(Vector3 point, float toleranceDeg)
    {
        if (!Bound || PoweredDown || release > 0f || !float.IsFinite(toleranceDeg) || toleranceDeg < 0f) return false;
        var d = EyeFocus.InverseTransformDirection(point - EyeFocus.position);
        if (d.sqrMagnitude < .000001f || d.z <= 0f) return false;
        return Mathf.Atan2(Mathf.Sqrt(d.x * d.x + d.y * d.y), d.z) * Mathf.Rad2Deg <= toleranceDeg + .0001f;
    }

    public void Drive(Vector3 targetWorld, float alert01, float heat01, float impact01, float collapse01)
    {
        if (!Bound || PoweredDown || !isActiveAndEnabled || Settled) return;
        // Loading a checkpoint can instantiate an already landed wreck during pause.
        if (Time.timeScale <= 0f && (hasPose || collapse01 < 1f)) return;
        Sample(targetWorld, alert01, heat01, impact01, collapse01, Time.deltaTime);
    }

#if UNITY_EDITOR || TIDE_QA
    public void DriveForProbe(Vector3 target, float alert, float charge, float impact, float collapse, float dt)
    {
        if (!Bound || PoweredDown || !isActiveAndEnabled || Settled || dt <= 0f) return;
        Sample(target, alert, charge, impact, collapse, dt);
    }
#endif

    void Sample(Vector3 target, float alert, float charge, float impact, float collapse, float elapsed)
    {
        float dt = Mathf.Clamp(elapsed, 0f, .10f);
        clock += dt;
        alert = Mathf.Clamp01(alert);
        charge = Mathf.Clamp01(charge);
        impact = Mathf.Clamp01(impact);
        if (collapse > 0f || release > 0f)
        {
            Fall(Mathf.Max(release, Mathf.Clamp01(collapse)));
            return;
        }
        var delta = model.InverseTransformDirection(target - model.TransformPoint(carriage.Rest));
        float flat = Mathf.Sqrt(delta.x * delta.x + delta.z * delta.z);
        if (delta.sqrMagnitude > .0001f)
        {
            float yaw = flat > .001f ? Mathf.Atan2(delta.x, delta.z) * Mathf.Rad2Deg : Yaw;
            float pitch = -Mathf.Atan2(delta.y, flat) * Mathf.Rad2Deg;
            float maxStep = dt * (105f + 95f * alert);
            yaw = Mathf.Clamp(yaw, -MaxYaw, MaxYaw);
            pitch = Mathf.Clamp(pitch, MinPitch, MaxPitch);
            Yaw = hasPose ? Mathf.MoveTowards(Yaw, yaw, maxStep) : yaw;
            Pitch = hasPose ? Mathf.MoveTowards(Pitch, pitch, maxStep * .83f) : pitch;
        }
        hasPose = true;
        shotAge += dt;
        Recoil = 1f - Mathf.SmoothStep(0f, 1f, shotAge / .17f);
        heat = Mathf.Max(charge, heat - dt * 1.37f);
        VentOpen = Mathf.MoveTowards(VentOpen, Mathf.SmoothStep(0f, 1f, heat), dt * 4.7f);
        float jolt = impact * Mathf.Sin((1f - impact) * 9.1f);
        startPitch = Mathf.Clamp(Pitch - 1.34f * jolt - Recoil * 1.88f, MinPitch, MaxPitch);
        startYaw = Mathf.Clamp(Yaw + .82f * jolt, -MaxYaw, MaxYaw);
        startIris = 5f * Mathf.Sin(clock * 2.37f) + 43f * charge + Recoil * 11f;
        turn.Rotate(0f, startYaw, 0f);
        carriage.Rotate(startPitch, 0f, 0f);
        iris.Rotate(0f, 0f, startIris);
        Aperture();
        AlignSockets();
        Paint(alert, charge, impact, 0f);
        sweep?.Draw(clock, alert, charge);
    }

    void Aperture()
    {
        left.Rotate(34f * VentOpen, 0f, 0f);
        right.Rotate(34f * VentOpen, 0f, 0f);
        emitter.Slide(-.048f * Recoil);
    }

    void AlignSockets()
    {
        Head.SetPositionAndRotation(carriage.Node.position, carriage.Facing);
        Muzzle.position = muzzlePin.position;
    }

    public void Discharge()
    {
        if (!Bound || PoweredDown || release > 0f || Time.timeScale <= 0f || !isActiveAndEnabled) return;
        shotAge = 0f;
        Recoil = heat = 1f;
        emitter.Slide(-.048f);
        Muzzle.localPosition = bore - Vector3.forward * .048f;
        Paint(1f, 1f, 0f, 0f);
    }

    /// <summary>Calibration parks the intact carriage. This also runs on a paused restore.</summary>
    public void PowerDown()
    {
        if (!Bound || PoweredDown || release > 0f) return;
        PoweredDown = true;
        sweep.Hide();
        heat = Recoil = VentOpen = 0f;
        shotAge = 1f;
        // Remove only the recoil offset. The telescope keeps the last mechanical heading.
        iris.Rotate(0f, 0f, 0f);
        Aperture();
        AlignSockets();
        var glass = new Color(.11f, .125f, .135f);
        Apply(Surface.Shell, Color.white, Color.black);
        Apply(Surface.Lens, glass, Color.black);
        Apply(Surface.Capacitor, new Color(.45f, .44f, .43f), Color.black);
        Apply(Surface.Vent, glass, Color.black);
        Apply(Surface.Bore, new Color(.72f, .70f, .68f), Color.black);
    }

    void Fall(float value)
    {
        if (release <= 0f)
        {
            startVent = VentOpen;
            sweep.Hide();
        }
        hasPose = true;
        release = value;
        float seconds = value * FallSeconds;
        float travel = Mathf.Max(0f, floor + carriage.Rest.y - RestHeight);
        float duration = Mathf.Clamp(Mathf.Sqrt(2f * travel / 9.81f), .14f, 1.18f);
        float t = Mathf.Clamp01((seconds - .047f) / duration);
        float after = Mathf.Max(0f, seconds - duration - .047f);
        float settle = Mathf.Clamp01(1f - after / .40f);
        float ring = Mathf.Sin(24f * after) * settle * settle;
        float turnAmount = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.19f, 1f, t));
        float yaw = startYaw - 3f * Mathf.Sin(seconds * 16f) * Mathf.Clamp01(1f - seconds * 2f);
        float pitch = Mathf.Lerp(startPitch, RestPitch, turnAmount) + 3f * ring;
        float roll = RestRoll * turnAmount + 5f * ring;
        float drift = .155f * t + .033f * (1f - settle * settle);
        float above = travel * (1f - t * t) + .121f * Mathf.Abs(ring);
        GroundClearance = above;
        var local = carriage.Rest + new Vector3(-drift, above - travel, .079f * t);
        turn.Rotate(0f, yaw, 0f);
        carriage.Rotate(pitch, 18f * turnAmount - 2.1f * ring, roll);
        carriage.Node.position = model.TransformPoint(local);
        float whip = 1f - value;
        tail.Rotate(-10f + 57f * Mathf.Sin(14f * seconds) * whip * whip,
            0f, 15f + 24f * Mathf.Sin(19f * seconds) * whip * whip);
        iris.Rotate(0f, 0f, startIris * (1f - t));
        VentOpen = startVent * (1f - Mathf.SmoothStep(0f, 1f, t));
        Recoil = heat = 0f;
        Aperture();
        AlignSockets();
        Paint(0f, 0f, 0f, value);
        Settled = value >= 1f;
    }

    void Paint(float alert, float charge, float hit, float collapse)
    {
        float glow = Mathf.Clamp01(1f - collapse * 15f);
        float surge = 1f + .12f * Mathf.Sin(clock * 12f) * charge;
        float flash = Mathf.Max(0f, 1f - shotAge / .066f);
        Color baseColor = Color.Lerp(Color.white, new Color(.47f, .42f, .39f),
            Mathf.Clamp01(collapse * 3.6f));
        Color plate = Color.Lerp(baseColor, new Color(1.85f, 1.34f, .92f), hit * hit);
        Color lamp = Color.Lerp(baseColor, new Color(.18f, .16f, .15f), 1f - glow);
        Apply(Surface.Shell, plate, Color.black);
        Apply(Surface.Lens, lamp, new Color(1f, .86f, .79f)
            * ((1.25f + 1.44f * alert + 2.4f * charge + 1.6f * hit) * glow * surge));
        Apply(Surface.Capacitor, plate, Color.white * ((1.19f + .89f * heat + .83f * hit) * glow));
        Apply(Surface.Vent, lamp, new Color(1f, .62f, .32f) * ((.04f + 3.8f * heat) * glow));
        Apply(Surface.Bore, plate, new Color(1f, .84f, .67f) * ((.28f + 4.4f * charge + 6f * flash) * glow));
    }

    void Apply(Surface surface, Color color, Color emission)
    {
        Group group = groups[(int)surface];
        if (color == group.Albedo && emission == group.Glow) return;
        group.Albedo = color;
        group.Glow = emission;
        block.SetColor(ColorId, color);
        block.SetColor(Emission, emission);
        foreach (var part in group.Parts) part.SetPropertyBlock(block);
    }

    void OnDisable() => sweep?.Hide();
    void OnDestroy()
    {
        sweep?.Release();
        if (!Head) return;
        if (Application.isPlaying) Destroy(Head.gameObject);
        else DestroyImmediate(Head.gameObject);
    }
}
