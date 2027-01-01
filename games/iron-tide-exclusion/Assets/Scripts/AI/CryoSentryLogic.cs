using UnityEngine;

// Only a successful physical observation can supply a target. In particular
// a remembered hit may steer the head, but never grants firing permission.
internal readonly struct CryoObservation
{
    internal readonly bool Visible, ClearMuzzle, Aligned, Crouched, Sprinting;
    internal readonly Vector3 Point;
    internal readonly float Speed;

    internal CryoObservation(Vector3 point, bool clearMuzzle, bool aligned, float speed, bool crouched, bool sprinting)
    {
        Visible = true;
        Point = point;
        ClearMuzzle = clearMuzzle;
        Aligned = aligned;
        Speed = speed;
        Crouched = crouched;
        Sprinting = sprinting;
    }

    internal float RecognitionSeconds => Crouched ? 1.85f :
        Speed < .6f ? .70f : Sprinting && Speed > 5f ? .21f : .43f;
}

internal enum CryoAction { None, Charge, Fire }

// Pure, scaled-time controller. No scene searches, random phase, camera lookups
// or navigation agent. A hitch cannot consume a whole warning or lock frame.
internal sealed class CryoSentryLogic
{
    internal const float ThresholdZ = CryoRecovery.Threshold;
    internal const float Range = 18f;
    internal const float HalfHorizontal = 15f, HalfVertical = 27f;
    internal const float JamSeconds = 3.4f, LockSeconds = .28f, MemorySeconds = 1.85f;
    internal const float SweepLimit = 52f, SweepSpeed = 34f;
    private static readonly float HorizontalSlope = Mathf.Tan(HalfHorizontal * Mathf.Deg2Rad);
    private static readonly float VerticalSlope = Mathf.Tan(HalfVertical * Mathf.Deg2Rad);
    private readonly Vector3 forward;
    private readonly float scanY, warning;
    private float yaw, turn, memory, cooling, jam, charge;
    private Vector3 lastContact;
    internal bool Disabled { get; private set; }
    internal bool Alerted => memory > 0f;
    internal bool Jammed => jam > 0f;
    internal bool IsCharging { get; private set; }
    internal bool Locked => IsCharging && Remaining <= LockSeconds;
    internal float Remaining => IsCharging ? Mathf.Max(0f, warning - charge) : 0f;
    internal float Charge01 => IsCharging ? Mathf.Clamp01(charge / warning) : 0f;
    internal int WarningSequence { get; private set; }
    internal float Detection01 { get; private set; }
    internal Vector3 AimPoint { get; private set; }
    internal bool HasLineOfSight { get; private set; }
    internal float Damage { get; }

    internal CryoSentryLogic(Vector3 pivot, Vector3 axis, float floorY, bool reverse, string difficulty)
    {
        forward = Vector3.ProjectOnPlane(axis, Vector3.up).normalized;
        scanY = floorY + 1.25f;
        turn = reverse ? -1 : 1;
        yaw = -turn * 34f;
        warning = difficulty == "casual" ? 1.08f : difficulty == "veteran" ? .84f : .94f;
        Damage = difficulty == "casual" ? 4f : difficulty == "veteran" ? 9f : 7f;
        Sweep(pivot, 0f);
    }

    internal static bool Inside(bool gateOpen, bool entryReady, float playerZ)
        => gateOpen && entryReady && playerZ > ThresholdZ && float.IsFinite(playerZ);

    // The oval is evaluated in the real eye's frame, including lag in the model's turn.
    internal static bool InCone(Vector3 eye, Quaternion orientation, Vector3 point)
    {
        Vector3 offset = point - eye;
        if (offset.sqrMagnitude > Range * Range) return false;
        Vector3 local = Quaternion.Inverse(orientation) * offset;
        if (local.z <= .01f) return false;
        float across = local.x / HorizontalSlope, above = local.y / VerticalSlope;
        return across * across + above * above <= local.z * local.z;
    }

    internal void Disturb(Vector3 origin)
    {
        if (Disabled || IsCharging || Jammed || (HasLineOfSight && Detection01 >= 1f)) return;
        lastContact = origin;
        memory = MemorySeconds;
        Detection01 = Mathf.Max(Detection01, .55f);
        AimPoint = lastContact;
    }

    internal void Divert(Vector3 decoy)
    {
        if (Disabled) return;
        StandDown();
        AimPoint = decoy;
        jam = JamSeconds;
        cooling = jam + .30f;
    }

    internal void Disable()
    {
        Disabled = true;
        PowerDown();
    }

    internal void PowerDown()
    {
        cooling = jam = 0;
        StandDown();
    }

    internal void StandDown()
    {
        IsCharging = false;
        HasLineOfSight = false;
        charge = memory = Detection01 = 0f;
        lastContact = default;
    }

    internal CryoAction Tick(float elapsed, Vector3 pivot, bool active, CryoObservation sight)
    {
        if (Disabled || !(elapsed > 0f) || !float.IsFinite(elapsed)) return CryoAction.None;
        float step = Mathf.Min(elapsed, .05f);
        cooling = Mathf.Max(0, cooling - elapsed);
        if (Jammed)
        {
            jam = Mathf.Max(0f, jam - elapsed);
            if (Jammed) return CryoAction.None;
            cooling = Mathf.Max(cooling, .30f);
            // A sample obtained during interference is never consumed on release.
            sight = default;
        }
        if (!active)
        {
            StandDown();
            Sweep(pivot, step);
            return CryoAction.None;
        }
        HasLineOfSight = sight.Visible;
        if (sight.Visible)
        {
            Detection01 = Mathf.Min(1f, Detection01 + step / sight.RecognitionSeconds);
            if (Detection01 >= 1f)
            {
                memory = MemorySeconds;
                if (!Locked) lastContact = sight.Point;
            }
        }
        else
        {
            memory = Mathf.Max(0f, memory - elapsed);
            Detection01 = Mathf.Max(0f, Detection01 - elapsed * 1.2f);
        }

        if (IsCharging && (!sight.Visible || !sight.ClearMuzzle))
        {
            IsCharging = false;
            charge = 0;
            cooling = .35f;
        }
        if (!Alerted)
        {
            Sweep(pivot, step);
            return CryoAction.None;
        }
        if (!Locked) AimPoint = lastContact;
        if (!sight.Visible || !sight.ClearMuzzle || Detection01 < 1f || cooling > 0f)
            return CryoAction.None;

        if (!IsCharging)
        {
            if (!sight.Aligned) return CryoAction.None;
            IsCharging = true;
            ++WarningSequence;
            charge = 0f;
            return CryoAction.Charge;
        }
        charge += step;
        if (charge < warning) return CryoAction.None;
        IsCharging = false;
        charge = 0;
        cooling = 1.45f;
        return CryoAction.Fire;
    }

    private void Sweep(Vector3 pivot, float step)
    {
        yaw += turn * SweepSpeed * step;
        if (Mathf.Abs(yaw) >= SweepLimit)
        {
            yaw = turn * SweepLimit;
            turn = -turn;
        }
        Vector3 target = pivot + Quaternion.AngleAxis(yaw, Vector3.up) * forward * 7.5f;
        target.y = scanY;
        AimPoint = target;
    }
}
