#if UNITY_EDITOR || TIDE_QA
using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

// Simulated reaction to the same coarse, screen-edge sectors shown to a player.
// No enemy, true bearing, impact time, health or weapon data is supplied to the driver.
internal sealed class RuntimePeripheralResponse
{
    internal const float Reaction = .34f;
    private const float StepSeconds = .405f;
    private readonly Transform pilot;
    private readonly CharacterController capsule;
    private readonly float epoch;
    private readonly HashSet<int> consumed = new HashSet<int>();
    private readonly List<Step> steps = new List<Step>(16);
    private int sector, token, presentedAt, calls, cancellations, unavailable, blocked;
    private float seenAt, cooldown;
    private bool pending, moving, closed;
    private Step active;

    private struct Step
    {
        public float cueAt, began, travel, peak;
        public int sector, firstFrame, inputFrame, inputs;
        public Vector3 origin, axis;
    }

    internal RuntimePeripheralResponse(PlayerController player, float started)
    {
        pilot = player.transform;
        capsule = player.GetComponent<CharacterController>();
        epoch = started;
    }

    internal static Vector3 Lateral(int sector, float yaw, Vector3 preferred)
    {
        Vector3 axis = Quaternion.Euler(0, yaw + 45f * sector, 0) * Vector3.right;
        return Vector3.Dot(axis, preferred) >= 0 ? axis : -axis;
    }

    // The ground and wall checks use static level colliders only. Never check
    // another guard to choose a direction or read an undisplayed aim point.
    private bool CanStep(Vector3 axis)
    {
        var foot = pilot.position;
        float r = capsule.radius;
        var lower = foot + Vector3.up * (r + .075f);
        var upper = foot + Vector3.up * (capsule.height - r);
        const int mask = RuntimeNavMeshBuilder.GeometryMask;
        if (Physics.CapsuleCast(lower, upper, r, axis, 1.55f, mask, QueryTriggerInteraction.Ignore)) return false;
        var landing = foot + axis * 1.55f + Vector3.up * .32f;
        return Physics.Raycast(landing, Vector3.down, out var floor, .67f, mask, QueryTriggerInteraction.Ignore) &&
               floor.normal.y >= .75f;
    }

    public IEnumerator ObservePanel()
    {
        var rendered = new WaitForEndOfFrame();
        while (!closed)
        {
            yield return rendered;
            if (closed || MissionDirector.IsGameOver) yield break;
            var hud = HUDController.Instance;
            if (!hud) { unavailable++; continue; }
            bool current = false;
            for (int i = 0; i < hud.PeripheralWarnings; ++i)
            {
                if (!hud.TryPeripheralBearing(i, out int bearing, out int key) || bearing < 0 || bearing > 7)
                {
                    unavailable++;
                    continue;
                }
                if (moving || Time.time < cooldown || consumed.Contains(key)) continue;
                if (pending && token != key) continue;
                if (!pending)
                {
                    pending = true;
                    token = key;
                    seenAt = Time.time;
                    presentedAt = Time.frameCount;
                    calls++;
                }
                sector = bearing;
                current = true;
            }
            if (!current && pending) { pending = false; cancellations++; }
            if (moving) TrackMotion();
        }
    }

    public void Apply(Vector3 routeOffset, float lookX, bool interacting, ref Vector2 move)
    {
        if (interacting || closed) return;
        float now = Time.time;
        if (moving && now >= active.began + StepSeconds) TrackMotion();
        if (!moving)
        {
            if (!pending || now < seenAt + Reaction || Time.frameCount <= presentedAt) return;
            var axis = Lateral(sector, pilot.eulerAngles.y, routeOffset);
            consumed.Add(token);
            pending = false;
            if (!CanStep(axis))
            {
                if (!CanStep(-axis)) { blocked++; return; }
                axis = -axis;
            }
            active = new Step {
                cueAt = seenAt, began = now, sector = sector, firstFrame = presentedAt,
                inputFrame = Time.frameCount, origin = pilot.position, axis = axis
            };
            moving = true;
            cooldown = now + 1.15f;
        }
        // Only the movement stick is overridden. Keep the route's actual aiming,
        // reaction delay, missed shots, pauses and weapon cooldowns intact.
        var local = Quaternion.Euler(0, -(pilot.eulerAngles.y + lookX), 0) * active.axis;
        move = new Vector2(local.x, local.z);
        active.inputs++;
    }

    private void TrackMotion()
    {
        active.travel = Vector3.Dot(pilot.position - active.origin, active.axis);
        active.peak = Mathf.Max(active.peak, active.travel);
        if (!closed && Time.time < active.began + StepSeconds) return;
        steps.Add(active);
        moving = false;
    }

    public bool Report()
    {
        closed = true;
        if (moving) TrackMotion();
        int completed = 0, invalid = unavailable;
        foreach (var item in steps)
        {
            float elapsed = item.began - item.cueAt;
            if (item.firstFrame >= item.inputFrame || elapsed < Reaction - .0001f || item.inputs < 1) invalid++;
            if (item.inputs >= 3 && item.peak >= .45f) completed++;
            Debug.Log(FormattableString.Invariant($"RESPONSE_STEP at={item.began-epoch:F3} sector={item.sector} firstFrame={item.firstFrame} inputFrame={item.inputFrame} delayMs={elapsed*1000:F2} inputs={item.inputs} peakM={item.peak:F3} endM={item.travel:F3}"));
        }
        int waiting = pending ? 1 : 0;
        if (calls != cancellations + blocked + steps.Count + waiting) ++invalid;
        bool valid = completed > 0 && invalid == 0;
        Debug.Log($"RESPONSE_TOTAL source=PeripheralHUD sectors=8 human=False cues={calls} cancelled={cancellations} blocked={blocked} pending={waiting} steps={steps.Count} moved={completed} invalid={invalid} valid={valid}");
        return valid;
    }
}
#endif
