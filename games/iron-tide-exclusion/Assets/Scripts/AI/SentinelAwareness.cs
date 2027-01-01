using UnityEngine;

public static class SentinelVision
{
    public const float HalfAngle = 62f;
    private static readonly float HeadingCosine = Mathf.Cos(HalfAngle * Mathf.Deg2Rad);

    // The first solid hit must belong to the intended player. A friendly or a closed gate blocks sight.
    public static bool CanSee(Vector3 eye, Vector3 heading, Vector3 target, float range, PlayerController player)
        => TryObserve(eye, heading, target, range, player, out _);

    // Classification of an interrupted sighting uses only the last visible
    // sample. A guard behind a solid wall cannot cause a lateral clearance.
    internal static bool FriendAtLastSight(Vector3 eye, Vector3 mark, EnemyAI observer)
    {
        if (!Physics.Linecast(eye, mark, out var first, Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Ignore)) return false;
        var body = first.collider.GetComponentInParent<EnemyAI>();
        return body && body != observer && body.State != EnemyState.Dead;
    }

    internal static bool TryObserve(Vector3 eye, Vector3 heading, Vector3 target, float range,
        PlayerController player, out Vector3 observed)
    {
        observed = default;
        if (player == null || range <= 0f) return false;
        Vector3 offset = target - eye;
        if (offset.sqrMagnitude > range * range || offset.sqrMagnitude < 0.0001f) return false;
        Vector3 planar = new Vector3(offset.x, 0f, offset.z);
        if (Vector3.Dot(heading, planar.normalized) < HeadingCosine) return false;
        if (Physics.Raycast(eye, offset.normalized, out var hit, offset.magnitude + .08f,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
        {
            if (hit.collider.GetComponentInParent<PlayerController>() != player) return false;
            observed = target;
            return true;
        }

        // On a CharacterController step a ray to the camera can miss the
        // rounded top of the capsule. A clear but empty ray is insufficient:
        // require a real upper-body hit. A solid first hit above already
        // vetoed sight, so this cannot bypass a closed gate or a teammate.
        Vector3 upperBody = offset - Vector3.up * .30f;
        if (upperBody.sqrMagnitude > range * range || !Physics.Raycast(eye, upperBody.normalized, out hit,
                upperBody.magnitude + .08f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) ||
            hit.collider.GetComponentInParent<PlayerController>() != player) return false;
        observed = eye + upperBody;
        return true;
    }
}

// A level or difficulty preset can supply its own tuning through EnemyAI.Initialize.
[System.Serializable]
public struct SentinelTuning
{
    public float Health, Speed, Hearing, SightRange, WeaponRange;
    public float ReactionSeconds, WindupSeconds, ShotInterval, Damage;

    public static SentinelTuning For(EnemyType type)
    {
        if(type==EnemyType.Mantle)return new SentinelTuning
        {
            Health=94f, Speed=3.45f, Hearing=1.15f, SightRange=21f, WeaponRange=EnemyAI.MantleRange,
            ReactionSeconds=.26f, WindupSeconds=1.12f, ShotInterval=1.85f, Damage=16f
        };
        if(type==EnemyType.Cinder)return new SentinelTuning
        {
            Health=78f, Speed=4.76f, Hearing=1.37f, SightRange=20f, WeaponRange=2.03f,
            ReactionSeconds=.19f, WindupSeconds=.65f, ShotInterval=1.46f, Damage=17f
        };
        bool scout = type == EnemyType.Scout;
        return new SentinelTuning
        {
            Health = scout ? 65f : 130f,
            Speed = scout ? 3.8f : 2.35f,
            Hearing = scout ? 1.25f : 0.95f,
            SightRange = scout ? 24f : 30f,
            WeaponRange = scout ? 20f : 26f,
            ReactionSeconds = scout ? 0.22f : 0.32f,
            WindupSeconds = scout ? 0.46f : 0.68f,
            ShotInterval = scout ? 1.35f : 1.9f,
            Damage = scout ? 6f : 9f
        };
    }

    public static SentinelTuning EliteGuardian()
    {
        // More durable and mobile. Keep ordinary warning, cadence, range and damage.
        var elite = For(EnemyType.Guardian);
        elite.Health = 160f;
        elite.Speed = 2.75f;
        return elite;
    }

    public bool IsValid => Health > 0f && Speed > 0f && Hearing > 0f && SightRange >= WeaponRange &&
        WeaponRange > 0f && ReactionSeconds > 0f && WindupSeconds > 0f && ShotInterval >= WindupSeconds &&
        Damage > 0f && !float.IsInfinity(Health + Speed + Hearing + SightRange + ShotInterval + Damage + ReactionSeconds);

    public float AudibleRange(float radius, float intensity, bool occluded)
    {
        if (radius <= 0f || intensity <= 0f) return 0f;
        return radius * Hearing * Mathf.Lerp(0.55f, 1f, intensity) * (occluded ? 0.5f : 1f);
    }
}

internal enum SentinelSound { Ordinary, QuietStep, Pulse }

// Clock supplied by the caller. Losing sight never refreshes a contact or reveals a new position.
public struct SentinelAwareness
{
    public const float PursuitSeconds = 2.35f;
    public const float MemorySeconds = 8f;
    internal const float ReacquisitionSeconds = .5f;
    private const float CluePrioritySeconds = .75f;
    private bool hasClue;
    private bool visualClue;
    private bool pulseClue;
    private float lastClueAt, seenSince, expiresAt;
    public bool Visible { get; private set; }
    public bool FromRadio { get; private set; }
    public Vector3 Position { get; private set; }
    internal Vector3 ObservedVelocity { get; private set; }
    internal bool SameLane(Vector3 observed, float now) =>
        visualClue && !Visible && now >= lastClueAt && now - lastClueAt <= ReacquisitionSeconds &&
        (observed - Position).sqrMagnitude <= 3f * 3f;
    public bool Remembered(float now) => hasClue && now < expiresAt;
    public bool Pursuing(float now) => visualClue && now - lastClueAt < PursuitSeconds;
    public float Recognition(float now, float delay) => Visible ? Mathf.Clamp01((now - seenSince) / delay) : 0f;

    public void Observe(Vector3 position, float now)
    {
        float elapsed = now - lastClueAt;
        if (!Visible) seenSince = now;
        if (Visible && elapsed > .001f && elapsed <= .25f)
        {
            Vector3 velocity = position - Position;
            velocity.y = 0f;
            velocity /= elapsed;
            // No measured movement means no lead. Do not keep extrapolating
            // old sprint samples after consecutive visual fixes agree.
            float speedSq = velocity.sqrMagnitude;
            ObservedVelocity = speedSq < .01f || speedSq > 9f * 9f
                ? Vector3.zero
                : Vector3.Lerp(ObservedVelocity, velocity, .55f);
        }
        else ObservedVelocity = Vector3.zero;
        hasClue = visualClue = Visible = true;
        FromRadio = pulseClue = false;
        Position = position;
        lastClueAt = now;
        expiresAt = now + MemorySeconds;
    }

    public void LoseSight()
    {
        Visible = false;
        ObservedVelocity = Vector3.zero;
    }

    internal bool Supersedes(SentinelSighting report) => Visible || (hasClue && report.ObservedAt <= lastClueAt);

    public bool Receive(SentinelSighting report, float now)
    {
        if (!report.Available(now) || Supersedes(report) ||
            (visualClue && now - lastClueAt < CluePrioritySeconds)) return false;
        hasClue = FromRadio = true;
        visualClue = pulseClue = false;
        Position = report.Position;
        lastClueAt = report.ObservedAt;
        expiresAt = report.ExpiresAt;
        return true;
    }

    public bool Hear(Vector3 source, float now) => Hear(source, now, SentinelSound.Ordinary);

    internal bool HoldsPulse(float now) => pulseClue && now - lastClueAt < CluePrioritySeconds;

    internal bool Hear(Vector3 source, float now, SentinelSound sound)
    {
        // A sound cannot drag an enemy off a visible target, or overwrite a just-confirmed sighting.
        if (Visible || (visualClue && now - lastClueAt < CluePrioritySeconds)) return false;
        // The operator gets one short, quiet step after a decoy. Sprinting,
        // landing, shooting, a newer squad report or real sight still win.
        if (sound == SentinelSound.QuietStep && HoldsPulse(now)) return false;
        // The broad sound event at the decoy and its direct reveal can arrive
        // in one frame. The direct pulse must still establish that clue's type.
        if (sound != SentinelSound.Pulse && !visualClue && !pulseClue && hasClue && now - lastClueAt < 0.35f &&
            (source - Position).sqrMagnitude < 0.25f)
            return false;
        hasClue = true;
        visualClue = FromRadio = false;
        pulseClue = sound == SentinelSound.Pulse;
        Position = source;
        lastClueAt = now;
        expiresAt = now + MemorySeconds;
        return true;
    }
}

// A brief flinch can extend a warning. It never brings a shot forward or
// refreshes a stale contact. Tuning is fixed for a deployment.
internal readonly struct SentinelResponse
{
    private readonly bool veteran;
    public readonly bool Adaptive;

    public SentinelResponse(string difficulty, bool station)
    {
        veteran = difficulty == "veteran";
        Adaptive = station && (veteran || difficulty == "standard");
    }

    public float Stagger(EnemyType type, bool elite)
    {
        if (!Adaptive) return .24f;
        if (elite) return veteran ? .035f : .045f;
        if (type == EnemyType.Guardian) return veteran ? .045f : .065f;
        return veteran ? .075f : .10f;
    }

    public float Reconfirm(float reaction) =>
        Mathf.Min(reaction, Mathf.Max(.09f, reaction * (veteran ? .45f : .6f)));

    // Low-pass velocity from successive, visible samples only. The lead
    // always stays below one reaction window and is capped in world space.
    public Vector3 Lead(Vector3 velocity) => Adaptive
        ? Vector3.ClampMagnitude(velocity * (veteran ? .16f : .095f), veteran ? .64f : .38f)
        : Vector3.zero;
}
