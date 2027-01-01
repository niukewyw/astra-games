using UnityEngine;

// A bearing guides the body while the player is out of sight. It has no
// world-space target, cannot drive a shot and never refreshes visual memory.
internal enum SentinelCue { Friendly, Rifle, Impact }

internal struct SentinelAttention
{
    private float until, priorityUntil;
    private SentinelCue cue;
    internal Vector3 Direction { get; private set; }
    internal bool Active(float now)=>now>=0f && now<until;
    internal bool Urgent(float now)=>Active(now) && cue!=SentinelCue.Friendly;

    internal bool Listen(Vector3 direction,float now,SentinelCue source)
    {
        direction.y=0f;
        float length=direction.sqrMagnitude;
        if(!float.IsFinite(length) || length<.01f || !float.IsFinite(now) || now<0f ||
            (now<priorityUntil && source<cue))return false;
        Direction=direction/Mathf.Sqrt(length);
        cue=source;
        until=now+(source==SentinelCue.Friendly ? .42f : .70f);
        priorityUntil=now+(source==SentinelCue.Impact ? .28f : .20f);
        return true;
    }
}
