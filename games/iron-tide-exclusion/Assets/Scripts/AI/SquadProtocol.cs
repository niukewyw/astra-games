using UnityEngine;

public enum SquadFormation { Escort, Crossfire }
public enum SentinelRole { Independent, Leader, LeftEscort, RightEscort, Support, LeftWing, RightWing }

// Immutable observation, deliberately without an actor/target reference or live velocity.
public readonly struct SentinelSighting
{
    public const float DeliveryDelay = .32f;
    public const float Lifetime = 3.2f;
    public readonly Vector3 Position;
    public readonly float ObservedAt;
    public readonly float ExpiresAt;

    public SentinelSighting(Vector3 position, float observedAt)
    {
        Position = position;
        ObservedAt = observedAt;
        ExpiresAt = observedAt + Lifetime;
    }

    public bool Available(float now) => now >= ObservedAt + DeliveryDelay && now < ExpiresAt &&
        float.IsFinite(Position.x) && float.IsFinite(Position.y) && float.IsFinite(Position.z);
}

// Give the player separate warnings. A cancelled attack still consumes its reservation.
public struct SquadFireWindow
{
    public const float Recovery = .32f;
    public float ReadyAt { get; private set; }

    public bool TryReserve(float now, float windupSeconds)
    {
        if (!float.IsFinite(now) || !float.IsFinite(windupSeconds) || windupSeconds <= 0 || now < ReadyAt)
            return false;
        ReadyAt = now + windupSeconds + Recovery;
        return true;
    }
}
