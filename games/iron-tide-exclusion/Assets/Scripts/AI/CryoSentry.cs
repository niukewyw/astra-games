using System;
using UnityEngine;

// A ceiling inspection head. The station controls both doors and owns all HUD
// and sound cues. No registration in the walking patrol or reinforcement roster.
[DisallowMultipleComponent, DefaultExecutionOrder(40)]
public sealed class CryoSentry : MonoBehaviour, IDamageable
{
    internal const int SightLayers = Physics.DefaultRaycastLayers & ~(1 << 30);
    private const float CollapseSeconds = 1.65f;
    private MissionDirector mission;
    private ICryoHead pose;
    private CryoSentryLogic logic;
    private CryoSentryTarget casing, left, right;
    private float hitAt = -10f, downAt;
    private bool restored, settled;

    public Transform Model { get; set; }
    public Func<bool> EntryReady { get; set; }
    public string Id { get; private set; }
    public float FloorDistance { get; private set; }
    public bool Bound => logic != null;
    public bool Disabled => Bound && logic.Disabled;
    public bool PoweredDown { get; private set; }
    public bool Alerted => Bound && logic.Alerted;
    public bool Jammed => Bound && logic.Jammed;
    public bool Vulnerable => CanEngage(PlayerController.Instance);
    public bool HasLineOfSight => Bound && logic.HasLineOfSight;
    public bool IsCharging => Bound && logic.IsCharging;
    public bool Locked => Bound && logic.Locked;
    public float Charge01 => Bound ? logic.Charge01 : 0f;
    public float Detection01 => Bound ? logic.Detection01 : 0f;
    public float Remaining => Bound ? logic.Remaining : 0f;
    public int WarningSequence => Bound ? logic.WarningSequence : 0;
    public Vector3 AimPoint => Bound ? logic.AimPoint : transform.position;
    public Vector3 Source => Bound ? pose.EyeFocus.position : transform.position;
    public Vector3 WeakLeft => Bound ? pose.WeakL.position : transform.position;
    public Vector3 WeakRight => Bound ? pose.WeakR.position : transform.position;
    public Vector3 WeakPoint => WeakLeft;
    public float Health { get; private set; }
    public float MaxHealth => 100f;
    public float Hit01 => Mathf.Clamp01(1f - (Time.time - hitAt) / .16f);
    public float DisabledSeconds => !Disabled ? 0f : restored ? CollapseSeconds : Time.time - downAt;
    public int ShotCount { get; private set; }
    public Vector3 LastShotOrigin { get; private set; }
    public Vector3 LastShotEnd { get; private set; }
    public bool LastShotHit { get; private set; }
    public bool LastShotPaid { get; private set; }
    public Vector3 LastImpactPoint { get; private set; }
    public Vector3 LastImpactDirection { get; private set; }
    public bool LastHitWeak { get; private set; }

    public event Action<CryoSentry> Charging, Fired, Struck, DestroyedByPlayer;

    public void Bind(MissionDirector mission, string id, Vector3 stationForward, float floorDistance) =>
        BindHead(mission, id, stationForward, floorDistance, GetComponent<ICryoHead>());

    internal void BindHead(MissionDirector mission, string id, Vector3 stationForward, float floorDistance, ICryoHead head)
    {
        if (Bound) throw new InvalidOperationException("R04 was already bound.");
        if (!mission || string.IsNullOrWhiteSpace(id) || !Finite(stationForward) ||
            Vector3.ProjectOnPlane(stationForward, Vector3.up).sqrMagnitude < .001f ||
            !float.IsFinite(floorDistance) || floorDistance <= 0f)
            throw new ArgumentException("Invalid R04 station, identity, heading or mounting height.");

        this.mission = mission;
        Id = id;
        FloorDistance = floorDistance;
        pose = head;
        if (pose == null) throw new InvalidOperationException("Missing ICryoHead on " + id);
        if (!Model) Model = transform.childCount > 0 ? transform.GetChild(0) : transform;
        pose.Bind(Model, floorDistance);
        if (!pose.Head || !pose.EyeFocus || !pose.Muzzle || !pose.WeakL || !pose.WeakR)
            throw new InvalidOperationException("Missing R04 shooting anchors on " + id);

        logic = new CryoSentryLogic(pose.Head.position, stationForward, transform.position.y - floorDistance,
            (id[id.Length - 1] & 1) != 0, MissionSession.Difficulty);
        Health = MaxHealth;
        casing = CryoSentryTarget.Attach(this, pose.Head, false);
        left = CryoSentryTarget.Attach(this, pose.WeakL, true);
        right = CryoSentryTarget.Attach(this, pose.WeakR, true);
        if (mission.Cleared(id)) Retire(true);
        else if (mission.SentriesOffline) { PowerDown(); return; }
        else SetTargets(isActiveAndEnabled);
        Drive();
    }

    private static bool Finite(Vector3 point) =>
        float.IsFinite(point.x) && float.IsFinite(point.y) && float.IsFinite(point.z);

    private bool CanEngage(PlayerController pilot)
    {
        if (!Bound || Disabled || PoweredDown || !isActiveAndEnabled || !mission || mission.SentriesOffline || MissionDirector.IsGameOver ||
            ProductMenuController.IsPaused || !pilot || !pilot.PlayerCamera || pilot.CurrentHealth <= 0f ||
            mission.Cleared(Id)) return false;
        bool gate = mission.RouteGateOpened;
        return CryoSentryLogic.Inside(gate, gate && (EntryReady == null || EntryReady()), pilot.transform.position.z);
    }

    private void Update() => Advance(Time.deltaTime);

    internal void Advance(float elapsed)
    {
        if (!Bound || !mission || !isActiveAndEnabled || PoweredDown) return;
        // Dropping breaker power stops a pending shot even on a paused frame.
        if (!Disabled && mission.Cleared(Id)) Retire(true);
        if (!Disabled && mission.SentriesOffline) { PowerDown(); return; }
        if (MissionDirector.IsGameOver || ProductMenuController.IsPaused ||
            !(elapsed > 0) || !float.IsFinite(elapsed)) return;
        if (Disabled) { if (!settled) Drive(); return; }

        var pilot = PlayerController.Instance;
        bool active = CanEngage(pilot);
        var sight = active && !Jammed ? Observe(pilot) : default;
        var action = logic.Tick(elapsed, pose.Head.position, active, sight);
        Drive();
        if (action == CryoAction.Charge) Charging?.Invoke(this);
        if (action == CryoAction.Fire && CanEngage(pilot) && pose.OnTarget(AimPoint, 6f)) Shoot(pilot);
    }

    private void Drive()
    {
        float collapse = Mathf.Clamp01(DisabledSeconds / CollapseSeconds);
        pose.Drive(AimPoint, Jammed || Disabled ? 0f : Detection01, Charge01, Hit01, collapse);
        settled = collapse >= 1f;
    }

    private CryoObservation Observe(PlayerController pilot)
    {
        var eye = pose.EyeFocus;
        var point = pilot.PlayerCamera.transform.position;
        bool visible = Sees(eye, point, pilot);
        bool clear = visible && FirstIsPilot(pose.Muzzle.position, point, pilot);
        if (!clear)
        {
            // A moving capsule's upper arc can be visible from the eye but
            // missed from the offset muzzle. A replacement sample must itself
            // be inside the cone and be the first hit from BOTH origins.
            var chest = pilot.transform.position + Vector3.up * (pilot.IsCrouched ? .78f : 1.18f);
            if (Sees(eye, chest, pilot))
            {
                clear = FirstIsPilot(pose.Muzzle.position, chest, pilot);
                if (!visible || clear) point = chest;
            }
            else if (!visible) return default;
        }
        // When locked, logic only uses the fresh sample for permission.
        // The shot still traces the original frozen point against real cover.
        return new CryoObservation(point, clear, pose.OnTarget(point, 5f),
            pilot.PlanarVelocity.magnitude, pilot.IsCrouched, pilot.IsSprinting);
    }

    internal static bool Sees(Transform eye, Vector3 target, PlayerController pilot) =>
        CryoSentryLogic.InCone(eye.position, eye.rotation, target) && FirstIsPilot(eye.position, target, pilot);

    internal static bool FirstIsPilot(Vector3 from, Vector3 point, PlayerController pilot)
    {
        Vector3 delta = point - from;
        // Raycasts do not report a solid containing the emitter. Reject an
        // embedded eye or muzzle too, even at a thin door or turning joint.
        return pilot && Physics.Raycast(from, delta.normalized, out var hit, delta.magnitude + .08f,
            SightLayers, QueryTriggerInteraction.Ignore) && hit.collider.GetComponentInParent<PlayerController>() == pilot &&
            !Physics.CheckSphere(from, .012f, PlayerController.QueryMask, QueryTriggerInteraction.Ignore);
    }

    private void Shoot(PlayerController pilot)
    {
        LastShotOrigin = pose.Muzzle.position;
        Vector3 direction = (AimPoint - LastShotOrigin).normalized;
        float range = CryoSentryLogic.Range;
        if (direction.z < -.0001f)
            range = Mathf.Clamp((LastShotOrigin.z - CryoSentryLogic.ThresholdZ) / -direction.z, 0, range);
        bool contact = Physics.Raycast(LastShotOrigin, direction, out var hit, range, SightLayers,
            QueryTriggerInteraction.Ignore);
        LastShotEnd = contact ? hit.point : LastShotOrigin + direction * range;
        LastShotHit = contact && hit.collider.GetComponentInParent<PlayerController>() == pilot;
        ++ShotCount;
        pose.Discharge();
        LastShotPaid = LastShotHit && pilot.ApplyDamage(new DamageInfo(logic.Damage, LastShotEnd, direction, gameObject));
        Fired?.Invoke(this);
    }

    public bool Pulse(Vector3 origin, Vector3 decoy)
    {
        var pilot = PlayerController.Instance;
        if (!CanEngage(pilot) || Jammed || !Finite(origin) || !Finite(decoy) ||
            origin.z <= CryoSentryLogic.ThresholdZ || (Source - origin).sqrMagnitude > 34f * 34f ||
            Physics.Linecast(pilot.PlayerCamera.transform.position, Source, out _, PlayerController.QueryMask,
                QueryTriggerInteraction.Ignore)) return false;
        logic.Divert(decoy + Vector3.up * 1.12f);
        return true;
    }

    public bool ApplyDamage(DamageInfo damage) => ReceiveHit(damage, false);

    internal bool ReceiveHit(DamageInfo damage, bool weak)
    {
        var pilot = PlayerController.Instance;
        if (!CanEngage(pilot) || damage.Source != pilot.gameObject || !(damage.Amount > 0) ||
            !float.IsFinite(damage.Amount) || !Finite(damage.Point) || !Finite(damage.Direction) ||
            damage.Direction.sqrMagnitude < .0001f) return false;
        LastImpactPoint = damage.Point;
        LastImpactDirection = damage.Direction;
        LastHitWeak = weak;
        hitAt = Time.time;
        float multiplier = weak ? 1.6f : Jammed ? 1f : .55f;
        Health = Mathf.Max(0f, Health - damage.Amount * multiplier);
        if (Health > 0)
        {
            logic.Disturb(pilot.PlayerCamera.transform.position);
            Struck?.Invoke(this);
            return true;
        }
        Retire(false);
        bool fresh = mission.RecordDefeat(Id);
        Struck?.Invoke(this);
        if (fresh) DestroyedByPlayer?.Invoke(this);
        return true;
    }

    private void PowerDown()
    {
        PoweredDown = true;
        logic.PowerDown();
        SetTargets(false);
        if (pose is ICryoStandby standby) standby.PowerDown();
    }

    private void Retire(bool loaded)
    {
        restored = loaded;
        downAt = Time.time;
        Health = 0;
        logic.Disable();
        SetTargets(false);
    }

    private void SetTargets(bool live)
    {
        if (casing) casing.SetLive(live);
        if (left) left.SetLive(live);
        if (right) right.SetLive(live);
    }

    private void OnDisable()
    {
        logic?.StandDown();
        SetTargets(false);
    }

    private void OnEnable() => SetTargets(Bound && !Disabled && !PoweredDown);
}
