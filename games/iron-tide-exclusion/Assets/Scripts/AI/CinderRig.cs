using System;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// The owner moves the ground pivot and drives attack intent. All eight non-leg
/// shell and jaw controls, the thorax and head, and six two-link chains share
/// one imported skin. No root motion and no dependence on camera visibility.
/// </summary>
[DisallowMultipleComponent, DefaultExecutionOrder(75)]
public sealed class CinderRig : MonoBehaviour
{
    const int FirstLeg = 10, JointCount = FirstLeg + 18;
    const float Stride = .426f, Flight = .46f;
    const float Strike = .09f, Recovery = .34f, Collapse = .70f;
    static readonly int Threat = Shader.PropertyToID("_Threat");
    static readonly int Vital = Shader.PropertyToID("_Vital");
    static readonly int Pulse = Shader.PropertyToID("_Pulse");

    [SerializeField] SkinnedMeshRenderer surface;
    [SerializeField] Transform[] joints;
    [SerializeField] Vector3[] bind;
    [SerializeField] Quaternion[] axes;
    [SerializeField] Transform thorax, head, mouth;
    public Transform Thorax => thorax;
    public Transform Head => head;
    public Transform Mouth => mouth;
    public bool IsDead { get; private set; }
    public bool Bound => surface && thorax && head && mouth && joints?.Length == JointCount
        && bind?.Length == JointCount && axes?.Length == JointCount;

    // LF, LM, LH, RF, RM, RH. Even and odd members span opposing tripods.
    struct Foot
    {
        public Vector3 rest, pole, previous, pivot, origin, point, normal, contact;
        public float femur, shin, lift;
        public bool flying;
    }
    readonly Foot[] feet = new Foot[6];
    bool initialized;
    float casting, strikeAge = Recovery, strikeCast, flinch, fallen, clock, phase, gait, refresh;
    float incline, bank, heave;
    Vector3 lastPosition;
    Quaternion lastFacing;
    MaterialPropertyBlock state;
    internal int SupportCount { get; private set; }
    internal float Phase => phase;
    internal Vector3 FootContact(int leg) => feet[leg].contact;
    internal bool Planted(int leg) => !feet[leg].flying;

#if UNITY_EDITOR
    public void Author(SkinnedMeshRenderer skin)
    {
        surface = skin;
        joints = new Transform[JointCount];
        bind = new Vector3[JointCount];
        axes = new Quaternion[JointCount];
        var bones = surface.bones;
        void Attach(int index, string name)
        {
            var part = Array.Find(bones, item => item && item.name == name);
            if (!part) throw new InvalidOperationException("Missing Cinder joint " + name);
            joints[index] = part;
            bind[index] = transform.InverseTransformPoint(part.position);
            axes[index] = Quaternion.Inverse(transform.rotation) * part.rotation;
        }
        Attach(0, "Coelom");
        Attach(1, "Cephalon");
        Attach(2, "MandibleL");
        Attach(3, "MandibleR");
        int plate = 4;
        foreach (var part in new[] { "Front", "Middle", "Rear" })
        {
            Attach(plate++, part + "L");
            Attach(plate++, part + "R");
        }
        int chain = FirstLeg;
        foreach (var leg in new[] { "LF", "LM", "LH", "RF", "RM", "RH" })
        {
            Attach(chain++, "Coxa" + leg);
            Attach(chain++, "Tibia" + leg);
            Attach(chain++, "Claw" + leg);
        }
        // Convert the FBX basis exactly once. Gameplay sees metre-space, +Z
        // sockets even when the FBX armature has a non-identity parent.
        Transform Socket(int index, string label, Vector3 p)
        {
            var socket = new GameObject(label).transform;
            socket.SetPositionAndRotation(transform.TransformPoint(p), transform.rotation);
            socket.SetParent(joints[index], true);
            return socket;
        }
        thorax = Socket(0, "Thorax", bind[0]);
        head = Socket(1, "Head", bind[1]);
        mouth = Socket(1, "Mouth", new Vector3(0, .223f, .636f));
        for (int i = 0; i < 6; i++)
        {
            Vector3 tip = bind[FirstLeg + i * 3 + 2] - RestToe(i);
            if (tip.magnitude < .076f || tip.magnitude > .101f || tip.y < .078f)
                throw new InvalidOperationException($"Cinder leg {i} axis or scale mismatch {tip:F4}");
        }
        if ((bind[0] - new Vector3(0, .491f, 0)).sqrMagnitude > .000001f ||
            (bind[1] - new Vector3(0, .302f, .532f)).sqrMagnitude > .000001f)
            throw new InvalidOperationException($"Cinder bind mismatch {bind[0]:F4} {bind[1]:F4}");
    }
#endif

    public void Windup(float normalized)
    {
        if (!IsDead) casting = Mathf.Clamp01(normalized);
    }
    public void Relax() { casting = 0; }
    public void Bite()
    {
        if (IsDead) return;
        strikeAge = 0;
        strikeCast = casting;
        casting = 0;
    }
    public void Flinch()
    {
        if (!IsDead) flinch = 1;
    }
    public void Die()
    {
        if (IsDead) return;
        IsDead = true;
        fallen = 0;
        flinch = 0;
    }
    void OnEnable() { initialized = false; }
    void LateUpdate()
    {
        if (Time.deltaTime > 0 && !ProductMenuController.IsPaused) Advance(Time.deltaTime);
    }

    static Vector3 RestToe(int i)
    {
        float side = i < 3 ? -1 : 1;
        switch (i % 3)
        {
            case 0: return new Vector3(.404f * side, 0, .619f);
            case 1: return new Vector3(.485f * side, 0, -.094f);
            default: return new Vector3(.484f * side, 0, -.492f);
        }
    }
    static float Ease(float f)
    {
        f = Mathf.Clamp01(f);
        return f * f * (3 - 2 * f);
    }
    void Place(int index, Vector3 point, Quaternion rotation)
    {
        joints[index].SetPositionAndRotation(transform.TransformPoint(point),
            transform.rotation * rotation * axes[index]);
    }

    // Called after the owner advances along its actual path, including knockback
    // and turning. Kept separate from LateUpdate for deterministic offline tests.
    internal void Advance(float dt)
    {
        if (!Bound || dt <= 0 || (IsDead && fallen >= Collapse)) return;
        bool reduced = Application.isPlaying && GameSettings.Current.reducedMotion;
        bool reset = !initialized || (transform.position - lastPosition).sqrMagnitude > .25f ||
                     Quaternion.Angle(lastFacing, transform.rotation) > 64;
        if (reset)
        {
            InitializeChains();
            phase = gait = incline = bank = heave = 0;
            initialized = true;
            lastPosition = transform.position;
            lastFacing = transform.rotation;
        }
        Vector3 delta = transform.position - lastPosition;
        delta.y = 0;
        float travel = delta.magnitude + Quaternion.Angle(lastFacing, transform.rotation) * Mathf.Deg2Rad * .48f;
        bool moving = !IsDead && travel > .00002f;
        float step = moving ? Mathf.Min(.42f, travel / Stride) : 0;
        phase = Mathf.Repeat(phase + step, 1);
        clock += dt;
        refresh -= dt;
        gait = Mathf.MoveTowards(gait, moving ? Mathf.Clamp01(travel / dt * 1.9f) : 0, dt * 10);
        strikeAge = Mathf.Min(Recovery, strikeAge + dt);
        if (IsDead) fallen = Mathf.Min(Collapse, fallen + dt);
        flinch = Mathf.Max(0, flinch - dt * 6.25f);
        float fold = Ease(fallen / Collapse);
        float open = Mathf.Max(casting, strikeCast * (1 - Ease(strikeAge / .117f))) * (1 - fold);
        float bite = (strikeAge < Strike ? Ease(strikeAge / Strike) :
            1 - Ease((strikeAge - Strike) / (Recovery - Strike))) * (1 - fold);
        bool sample = reset || moving || refresh <= 0 || IsDead ||
                      Mathf.Abs(lastPosition.y - transform.position.y) > .0002f;
        // A lunge skims the ground. The full walking arc would drive a
        // raised knee into the shield when the body drops over the claws.
        float swingHeight = (1 - fold) * (1 - .76f * Mathf.Max(open, bite));
        PrepareFeet(dt, moving, step, reset, sample, fold, swingHeight);
        if (sample) refresh = .129f;
        lastPosition = transform.position;
        lastFacing = transform.rotation;

        float intensity = reduced ? .31f : 1;
        float breath = Mathf.Sin(clock * 4.8f) * (1 - gait) * (1 - open) * (1 - fold) * intensity;
        float sway = Mathf.Sin((phase + .12f) * Mathf.PI * 2) * gait * intensity;
        float recoil = flinch * flinch * intensity;
        var centre = bind[0] + new Vector3(.012f * sway,
            heave + .005f * breath + .009f * Mathf.Cos(phase * Mathf.PI * 4) * gait * intensity
            - .042f * open - .051f * bite - .175f * fold - .014f * recoil,
            -.037f * open + .112f * bite - .036f * recoil);
        var shell = Quaternion.Euler(incline + .9f * sway - 3.6f * open + 2.7f * bite - 5 * fold, 0,
            bank - 2.8f * sway + fold + 4 * recoil);
        Place(0, centre, shell);
        var face = centre + shell * (bind[1] - bind[0] + new Vector3(0, .066f * open + .049f * fold,
            .084f * open + .056f * bite - .018f * fold));
        var look = shell * Quaternion.Euler(-19 * open + 5.5f * bite - 11 * fold + 4 * recoil, 0, 0);
        Place(1, face, look);
        for (int i = 0; i < 2; i++)
        {
            int sign = i == 0 ? -1 : 1;
            Vector3 hinge = face + look * (bind[i + 2] - bind[1]);
            var jaw = look * Quaternion.Euler(-31 * open - 19 * fold, sign * (37 * open - 9 * bite - 4.2f * fold), 0);
            if (bite > 0)
            {
                ref var front = ref feet[i * 3];
                Vector3 plane = front.point - Vector3.up * (front.lift * swingHeight + .001f * fold);
                Vector3 normal = transform.InverseTransformDirection(front.normal);
                Vector3 tip = new Vector3(sign * .044f, .135f, .607f) - bind[i + 2];
                jaw = ClearFang(jaw, tip, hinge - plane, normal);
            }
            Place(i + 2, hinge, jaw);
            Plate(4 + i, sign, centre, shell, open, .058f, 16, -14);
            Plate(6 + i, sign, centre, shell, open, .038f, 18, -4);
            Plate(8 + i, sign, centre, shell, open, .024f, 12, 1.8f);
        }
        for (int i = 0; i < 6; i++) Solve(i, ref feet[i], centre, shell, fold);
        if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) return;
        state ??= new MaterialPropertyBlock();
        surface.GetPropertyBlock(state);
        state.SetFloat(Threat, Mathf.Max(open, bite));
        state.SetFloat(Pulse, .07f * breath + .35f * recoil);
        state.SetFloat(Vital, 1 - Ease(fallen / .49f));
        surface.SetPropertyBlock(state);
    }

    // Reuse the same-side front claw's plane. Sweep the rigid canine around
    // its own hinge without lifting the weak point or the mouth socket.
    static Quaternion ClearFang(Quaternion jaw, Vector3 tip, Vector3 hinge, Vector3 normal)
    {
        Vector3 arm = jaw * tip;
        float rise = .004f - Vector3.Dot(hinge + arm, normal);
        if (rise <= 0) return jaw;
        float depth = Vector3.Dot(arm, normal);
        Vector3 tangent = arm - depth * normal;
        // A step edge can put the sampled foot on another surface.
        depth += Mathf.Min(rise, .026f);
        float span = arm.sqrMagnitude - depth * depth;
        if (span <= 0 || tangent.sqrMagnitude < .000001f) return jaw;
        Vector3 target = depth * normal + Mathf.Sqrt(span / tangent.sqrMagnitude) * tangent;
        return Quaternion.FromToRotation(arm, target) * jaw;
    }

    void Plate(int index, int sign, Vector3 centre, Quaternion shell, float amount,
               float lift, float roll, float pitch)
    {
        lift *= amount;
        // Lift and part the brow. A standing operator looking down must still
        // see the row of amber eyes as the jaws open below the armour.
        bool brow = index < 6;
        Vector3 p = bind[index] - bind[0] +
            new Vector3(sign * lift * (brow ? 1.12f : .48f), lift, brow ? -.042f * amount : 0);
        var hinge = Quaternion.AngleAxis(sign * roll * amount, Vector3.forward) *
                    Quaternion.AngleAxis(pitch * amount, Vector3.right);
        Place(index, centre + shell * p, shell * hinge);
    }

    void InitializeChains()
    {
        for (int i = 0; i < 6; i++)
        {
            int index = FirstLeg + i * 3;
            Vector3 a = bind[index], b = bind[index + 1], c = bind[index + 2];
            Vector3 rest = RestToe(i), anchor = transform.TransformPoint(rest);
            feet[i] = new Foot
            {
                rest = rest, previous = anchor, pivot = anchor, origin = anchor, normal = Vector3.up,
                pole = Vector3.ProjectOnPlane(b - a, c - a), femur = (b - a).magnitude, shin = (c - b).magnitude
            };
        }
    }

    // During stance the contact is world-fixed. In swing the next contact leads
    // each foot's own velocity, making the inside tripod take a shorter corner.
    void PrepareFeet(float dt, bool moving, float step, bool reset, bool sample, float fold, float swingHeight)
    {
        float along = 0, across = 0, height = 0;
        SupportCount = 0;
        for (int i = 0; i < 6; i++)
        {
            ref Foot foot = ref feet[i];
            Vector3 rest = transform.TransformPoint(foot.rest);
            Vector3 flow = rest - foot.previous;
            flow.y = 0;
            foot.previous = rest;
            Vector3 lead = moving ? Vector3.ClampMagnitude(flow * (.265f / step), .124f) : Vector3.zero;
            float t = Mathf.Repeat(phase + (i % 2) * .5f, 1);
            bool fly = moving && t < Flight;
            if (fly)
            {
                if (!foot.flying) foot.origin = foot.pivot;
                float u = t / Flight;
                foot.pivot = Vector3.Lerp(foot.origin, rest + lead, Ease(u));
                float arc = Mathf.Sin(Mathf.PI * u);
                foot.lift = .076f * arc * arc;
            }
            else
            {
                if (moving && foot.flying) foot.pivot = rest + lead;
                // A stop settles only the airborne tripod. The supporting feet
                // retain their world position until the next real stride.
                foot.lift = moving ? 0 : Mathf.MoveTowards(foot.lift, 0, dt * .96f);
                if (foot.lift == 0) SupportCount++;
            }
            foot.flying = fly || foot.lift > 0;
            Vector3 local = transform.InverseTransformPoint(foot.pivot);
            local.y = 0;
            local = foot.rest + Vector3.ClampMagnitude(local - foot.rest, .146f);
            if (fold > 0)
            {
                // Slide the legs under the overlapping lower plates slightly
                // before the weight drops. Move the contact uphill with grade.
                int slot = i % 3;
                float width = slot == 0 ? .194f : slot == 1 ? .286f : .226f;
                var folded = new Vector3(i < 3 ? -width : width, 0,
                    slot == 0 ? .41f : slot == 1 ? -.092f : -.338f);
                Vector3 normal = transform.InverseTransformDirection(foot.normal);
                folded.x -= .165f * normal.x;
                folded.z -= .165f * normal.z;
                local = Vector3.Lerp(local, folded, fold + .6f * fold * (1 - fold));
            }
            Vector3 probe = transform.TransformPoint(local);
            if (sample)
            {
                float y = probe.y;
                foot.normal = Vector3.up;
                if (Physics.Raycast(probe + .39f * Vector3.up, Vector3.down, out var hit,
                    .83f, RuntimeNavMeshBuilder.GeometryMask, QueryTriggerInteraction.Ignore) &&
                    hit.normal.y > .64f && Mathf.Abs(hit.point.y - probe.y) <= .36f)
                {
                    y = hit.point.y;
                    foot.normal = hit.normal;
                }
                foot.pivot.y = y;
            }
            probe.y = foot.pivot.y;
            foot.point = transform.InverseTransformPoint(probe);
            float h = foot.point.y;
            along += i % 3 == 0 ? h : i % 3 == 2 ? -h : 0;
            across += i < 3 ? -h : h;
            height += h;
            foot.point.y += foot.lift * swingHeight + .001f * fold;
        }
        float k = reset ? 1 : 1 - Mathf.Exp(-dt * 23);
        float pitch = -Mathf.Atan(along / 2.222f) * Mathf.Rad2Deg;
        float roll = Mathf.Atan(across / 2.746f) * Mathf.Rad2Deg;
        incline = Mathf.Lerp(incline, Mathf.Clamp(pitch, -26, 26), k);
        bank = Mathf.Lerp(bank, Mathf.Clamp(roll, -25, 25), k);
        heave = Mathf.Lerp(heave, Mathf.Clamp(height / 6, -.15f, .15f), k);
    }

    // Intersect the reachable sphere with the support plane. Truncating in
    // world XZ alone would sink the claw into a cross-slope at a long stride.
    internal static Vector3 SupportedReach(Vector3 desired, Vector3 normal, float radius)
    {
        if (desired.sqrMagnitude <= radius * radius) return desired;
        if (normal.sqrMagnitude < .0001f) normal = Vector3.up;
        else normal.Normalize();
        float depth = Vector3.Dot(desired, normal);
        Vector3 tangent = desired - depth * normal;
        float limit = Mathf.Sqrt(Mathf.Max(0, radius * radius - depth * depth));
        return Mathf.Clamp(depth, -radius, radius) * normal + Vector3.ClampMagnitude(tangent, limit);
    }

    // Solve in the authored metric frame. The hook is its own rigid segment.
    // Its rotation follows the substrate, so a planted tip stays on the slope.
    void Solve(int i, ref Foot foot, Vector3 centre, Quaternion shell, float fold)
    {
        int index = FirstLeg + i * 3;
        Vector3 a = bind[index], b = bind[index + 1], c = bind[index + 2];
        Vector3 start = centre + shell * (a - bind[0]);
        var groundNormal = transform.InverseTransformDirection(foot.normal);
        var sole = Quaternion.FromToRotation(Vector3.up, groundNormal);
        var claw = sole * Quaternion.AngleAxis((i % 3 == 0 ? 13 : -10) * foot.lift / .076f - 23 * fold, Vector3.right);
        Vector3 offset = claw * (foot.rest - c);
        Vector3 reach = foot.point - offset - start;
        float far = foot.femur + foot.shin - .0001f;
        reach = SupportedReach(reach, groundNormal, far);
        float d = Mathf.Clamp(reach.magnitude, Mathf.Abs(foot.femur - foot.shin) + .0001f, far);
        Vector3 axis = reach.sqrMagnitude < .000001f ? Vector3.down : reach.normalized;
        var pole = Vector3.ProjectOnPlane(foot.pole, axis);
        if (pole.sqrMagnitude < .0000001f) pole = Vector3.ProjectOnPlane(Vector3.up, axis);
        float along = .5f * (d * d + foot.femur * foot.femur - foot.shin * foot.shin) / d;
        float lift = Mathf.Sqrt(Mathf.Max(0, foot.femur * foot.femur - along * along));
        Vector3 knee = start + axis * along + pole.normalized * lift;
        Vector3 ankle = start + axis * d;
        // The lower shields overhang the three sockets by different amounts.
        // When the femur rises, pivot it about the solved knee and let the
        // root slide inside its soft collar. Never displace the planted claw.
        Vector3 upper = knee - start;
        Vector3 dorsal = shell * Vector3.up;
        float freeRise = i % 3 == 0 ? .033f : i % 3 == 1 ? .058f : .042f;
        float tuck = Mathf.Clamp((Vector3.Dot(upper, dorsal) - freeRise) * .57f, 0, .064f);
        var swing = Quaternion.FromToRotation(b - a, upper + dorsal * tuck);
        Place(index, tuck > 0 ? knee - swing * (b - a) : start, swing);
        Place(index + 1, knee, Quaternion.FromToRotation(c - b, ankle - knee));
        Place(index + 2, ankle, claw);
        foot.contact = transform.TransformPoint(ankle + offset);
    }
}
