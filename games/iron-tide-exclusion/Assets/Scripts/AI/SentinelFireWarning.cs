using System.Collections.Generic;
using UnityEngine;

/// <summary>A single observed attack, not an enemy tracker. Read again after each combat update.</summary>
public readonly struct SentinelFireWarning
{
    public readonly EnemyAI Actor;
    public readonly int Sequence;
    public readonly EnemyType Type;
    public readonly Vector3 Source, Direction;
    public readonly float Remaining, Progress;
    public readonly bool AimLocked, Offscreen;

    internal SentinelFireWarning(EnemyAI actor, int sequence, EnemyType type, Camera view, Vector3 source,
        float duration, float elapsed, float hold, float lockSeconds)
    {
        Actor = actor;
        Sequence = sequence;
        Type = type;
        Source = source;
        Direction = (source - view.transform.position).normalized;
        float charge = Mathf.Max(0f, duration - elapsed);
        Remaining = charge + Mathf.Max(0f, hold);
        Progress = Mathf.Clamp01(elapsed / duration);
        // A reaction to being hit pauses an already locked aim, even if the total ETA exceeds 200 ms.
        AimLocked = charge <= lockSeconds;
        Vector3 projected = view.WorldToViewportPoint(source);
        Offscreen = projected.z <= view.nearClipPlane || projected.z > view.farClipPlane ||
                    projected.x <= 0f || projected.x >= 1f || projected.y <= 0f || projected.y >= 1f;
    }

    // At most a handful of simultaneous warnings. Keep ties stable without allocating a sort delegate.
    internal void AppendSorted(List<SentinelFireWarning> output)
    {
        int index = output.Count;
        while (index > 0 && output[index - 1].Remaining > Remaining) index--;
        output.Insert(index, this);
    }
}
