#if UNITY_EDITOR || TIDE_QA
using System;
using System.Collections.Generic;
using UnityEngine;

// Correlate the controller's visible-target scan with actual frame timing, panel focus,
// ADS framing and damage. The route never consumes these observations.
internal sealed class RuntimeWarningTrace
{
    [Flags]
    private enum Sample { None = 0, Start = 1, Scan = 2, Target = 4, Fire = 8, Hit = 16, Focus = 32,
        Leg = 64, Visible = 128, Readback = 256, Stall = 512, Turn = 1024 }

    private struct Point
    {
        public int frame, leg, shots, hits, mask, scan;
        public float time, hp, yaw, pitch, fov, dt, angle, readback;
        public bool focus, paused;
        public Collider target;
        public Sample events;
    }

    private readonly List<Point> records = new List<Point>(384);
    private readonly float started;
    private readonly PlayerController player;
    private readonly Camera view;
    private readonly WeaponSystem weapon;
    private readonly Collider[] initial = new Collider[4];
    private readonly int width, height;
    private readonly float aspect;
    private Vector3 previous;
    private Point last;
    private int frames, unfocused, changes, hitches, scans, reads, turnFrames;
    private float peakFrame, peakTurn, peakRead, peakAfterRead, read;
    // Observe the original four independently of the driver's decisions. The initial
    // ray isolates fixed geometry, visibleABCD includes framing and other actors.
    private sealed class Opening
    {
        internal readonly EnemyAI guard;
        internal readonly string id, blocker;
        internal readonly Vector3 start;
        internal int visible = -1, chosen = -1, spotted = -1, hit = -1, killed = -1;
        internal bool shielded;

        internal Opening(EnemyAI actor, Collider body, Vector3 eye)
        {
            guard = actor;
            id = actor.name;
            start = actor.transform.position;
            blocker = Physics.Linecast(eye, body.bounds.center + Vector3.up * .12f, out var wall,
                RuntimeNavMeshBuilder.GeometryMask, QueryTriggerInteraction.Ignore)
                ? wall.collider.name.Replace(' ', '_') : "none";
        }

        internal void Observe(int ms, bool inFrame, bool selected, bool protectedPilot)
        {
            if (killed >= 0 || !guard) return;
            if (inFrame && visible < 0) visible = ms;
            if (selected && chosen < 0) chosen = ms;
            if (guard.HasLineOfSight && spotted < 0) spotted = ms;
            if (guard.CurrentHealth < guard.MaxHealth && hit < 0) hit = ms;
            if (guard.State != EnemyState.Dead) return;
            killed = ms;
            shielded = protectedPilot;
        }

        internal void Report() => Debug.Log(FormattableString.Invariant($"ROUTE_OPENING id={id} x={start.x:F2} z={start.z:F2} cover={blocker} visibleMs={visible} chosenMs={chosen} spottedMs={spotted} hitMs={hit} killedMs={killed} protectedKill={shielded}"));
    }

    private readonly Opening[] opening = new Opening[4];
    private bool scanned;

    public RuntimeWarningTrace(float epoch, PlayerController pilot, WeaponSystem gun, EnemyAI[] guards)
    {
        player = pilot;
        view = pilot.PlayerCamera;
        weapon = gun;
        started = epoch;
        previous = view.transform.forward;
        width = Screen.width;
        height = Screen.height;
        aspect = view.aspect;
        foreach (var guard in guards)
        {
            int slot = guard.name switch { "Sentinel_A" => 0, "Sentinel_B" => 1, "Sentinel_C" => 2, "Sentinel_D" => 3, _ => -1 };
            if (slot < 0) continue;
            initial[slot] = guard.MainHitVolume;
            if (initial[slot]) opening[slot] = new Opening(guard, initial[slot], view.transform.position);
        }
    }

    public void Scan() => scanned = true;
    public void Readback(double elapsed)
    {
        reads++;
        read = (float)(1000 * elapsed);
        peakRead = Mathf.Max(peakRead, read);
    }

    private int VisibleMask()
    {
        int mask = 0;
        Vector3 eye = view.transform.position;
        for (int i = 0; i < initial.Length; i++)
        {
            var body = initial[i];
            if (!body || !body.enabled) continue;
            var point = body.bounds.center + Vector3.up * .12f;
            var p = view.WorldToViewportPoint(point);
            if (p.z <= 0 || p.x <= 0 || p.y <= 0 || p.x >= 1 || p.y >= 1) continue;
            var delta = point - eye;
            if (Physics.Raycast(eye, delta.normalized, out var hit, delta.magnitude + .05f,
                PlayerController.QueryMask, QueryTriggerInteraction.Ignore) && hit.collider == body) mask |= 1 << i;
        }
        return mask;
    }

    public void Record(int step, Collider contact, bool waiting)
    {
        if (!view || !player || !weapon) return;
        if (scanned) scans++;
        float dt = Time.unscaledDeltaTime * 1000f;
        var forward = view.transform.forward;
        var now = new Point {
            time = Time.time - started, frame = Time.frameCount, leg = step, hp = player.CurrentHealth,
            shots = weapon.Shots, hits = weapon.Hits, yaw = view.transform.eulerAngles.y,
            pitch = Mathf.Asin(Mathf.Clamp(forward.y, -1, 1)) * Mathf.Rad2Deg,
            fov = view.fieldOfView, angle = Vector3.Angle(previous, forward), dt = dt,
            target = contact, focus = Application.isFocused, mask = VisibleMask(), paused = waiting,
            scan = scans, readback = read
        };
        int ms = Mathf.RoundToInt(now.time * 1000f);
        for (int i = 0; i < opening.Length; i++)
            opening[i]?.Observe(ms, (now.mask & (1 << i)) != 0, contact == initial[i], player.ProtectionSeconds > 0);
        if (frames == 0) now.events = Sample.Start;
        if (scanned) now.events |= Sample.Scan;
        if (contact != last.target) now.events |= Sample.Target;
        if (now.shots != last.shots) now.events |= Sample.Fire;
        if (now.hp < last.hp) now.events |= Sample.Hit;
        if (now.leg != last.leg) now.events |= Sample.Leg;
        if (now.mask != last.mask) now.events |= Sample.Visible;
        if (!now.focus) ++unfocused;
        if (frames > 0 && now.focus != last.focus) { ++changes; now.events |= Sample.Focus; }
        if (frames > 0 && dt > 25f) { ++hitches; now.events |= Sample.Stall; }
        if (read > 0) { peakAfterRead = Mathf.Max(peakAfterRead, dt); now.events |= Sample.Readback; }
        bool turning = dt > 0 && now.angle >= .11f * dt;
        if (turning)
        {
            if (turnFrames++ == 0) now.events |= Sample.Turn;
        }
        else
        {
            if (turnFrames >= 4) now.events |= Sample.Turn;
            turnFrames = 0;
        }
        if (now.events != Sample.None) records.Add(now);
        if (frames++ > 0) peakFrame = Mathf.Max(peakFrame, dt);
        peakTurn = Mathf.Max(peakTurn, now.angle);
        previous = forward;
        last = now;
        read = 0;
        scanned = false;
    }

    public void Report()
    {
        foreach (var guard in opening) guard?.Report();
        foreach (var r in records)
        {
            string name = r.target ? r.target.name : "none";
            string events = r.events.ToString().Replace(", ", "+");
            Debug.Log(FormattableString.Invariant($"ROUTE_TIMING at={r.time:F4} frame={r.frame} event={events} dtMs={r.dt:F3} previousReadMs={r.readback:F3} leg={r.leg} focus={r.focus} waiting={r.paused} scan={r.scan} target={name} visibleABCD={r.mask} yaw={r.yaw:F2} pitch={r.pitch:F2} deltaDeg={r.angle:F2} fov={r.fov:F2} shots={r.shots} hits={r.hits} hp={r.hp:F2}"));
        }
        Debug.Log(FormattableString.Invariant($"ROUTE_TIMING_SUMMARY size={width}x{height} aspect={aspect:F5} renderer={SystemInfo.graphicsDeviceType} frames={frames} scans={scans} unfocused={unfocused} focusChanges={changes} over25ms={hitches} maxStepMs={peakFrame:F3} maxTurnDeg={peakTurn:F2} reads={reads} maxReadMs={peakRead:F3} maxAfterReadMs={peakAfterRead:F3}"));
    }
}
#endif
