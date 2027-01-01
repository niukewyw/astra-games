#if UNITY_EDITOR || TIDE_QA
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

// Optional post-render observer. It has no reference to the driver's input, target or route.
// Capture once per selected frame. Defer PNG encoding and disk writes until the route has ended.
internal sealed class RuntimeWarningPictures : IDisposable
{
    private static readonly string[] Labels = {
        "01-inside", "02-outside", "03-double", "04-hit", "05-turn", "06-before-cancel", "07-cancelled"
    };

    private sealed class Frame
    {
        internal Texture2D image;
        internal EnemyAI guard;
        internal string id, caption;
        internal int sequence, shots, tick, live, outside, locked;
        internal float yaw, at, hp;
        internal Vector2[] centers;
        internal void Release()
        {
            if (image) Object.Destroy(image);
            image = null;
        }
    }

    private readonly PlayerController player;
    private readonly RuntimeWarningTrace timing;
    private readonly CombatEncounter encounter;
    private readonly Camera eye;
    private readonly string folder;
    private readonly float epoch;
    private readonly List<SentinelFireWarning> warnings = new List<SentinelFireWarning>(12);
    private readonly Frame[] pictures = new Frame[Labels.Length];
    private readonly VisualElement[] marks = new VisualElement[16];
    private VisualElement root, injury, captions;
    private Label caption;
    private Frame pending;
    private int samples, mismatch, overlap, peakOutside, stable, lastLive = -1, lastOutside = -1, shotFrame = -1;
    private float lastHp, lostHp, hitAt = -1, turnDegrees, cancelledAt = -1;
    private bool done;
    private string problem;

    internal RuntimeWarningPictures(string label, PlayerController pilot, CombatEncounter owner, RuntimeWarningTrace trace)
    {
        timing = trace;
        Check(MissionSession.IsAutomated && GameSettings.Current.subtitles &&
            SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null, "graphical QA player with captions required");
        Check(Regex.IsMatch(label, @"\A[a-zA-Z0-9_][a-zA-Z0-9_-]{0,62}\z"), "invalid evidence folder name");
        folder = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "Evidence", "Game", label));
        Check(!Directory.Exists(folder), "evidence directory already exists");
        Directory.CreateDirectory(folder);
        player = pilot;
        encounter = owner;
        eye = pilot.PlayerCamera;
        epoch = Time.time;
        lastHp = player.CurrentHealth;
    }

    private static void Check(bool value, string reason)
    {
        if (!value) throw new InvalidOperationException(reason);
    }

    public IEnumerator Observe()
    {
        var end = new WaitForEndOfFrame();
        while (!done)
        {
            yield return end;
            if (done || MissionDirector.IsGameOver) yield break;
            try { Inspect(); }
            catch (Exception ex) { problem = ex.ToString(); yield break; }
        }
    }

    private void Bind(HUDController hud)
    {
        foreach (var panel in hud.GetComponentsInChildren<UIDocument>(true))
        {
            var candidate = panel.rootVisualElement;
            if (candidate?.Q<VisualElement>("windup-0") == null) continue;
            root = candidate;
            for (int i = 0; i < marks.Length; ++i) marks[i] = root.Q<VisualElement>("windup-" + i);
            injury = root.Q<VisualElement>("bearing");
            captions = root.Q<VisualElement>("captions");
            caption = captions?.Q<Label>();
            break;
        }
        Check(root?.panel != null && injury != null && caption != null, "missing visor or caption nodes");
    }

    private static bool Shown(VisualElement element) =>
        element != null && element.style.display.value != DisplayStyle.None && element.visible;

    private static int ShotCount(EnemyAI actor) => actor.PlayerImpactsForProbe + actor.MissedShotsForProbe;
    private float Yaw => eye.transform.eulerAngles.y;

    private Frame Capture(EnemyAI guard = null, int sequence = 0)
    {
        Check(Time.frameCount != shotFrame, "two pictures from the same frame");
        shotFrame = Time.frameCount;
        var bounds = root.worldBound;
        Check(bounds.width > 0 && bounds.height > 0, "empty HUD bounds");
        var frame = new Frame {
            tick = shotFrame, at = Time.time - epoch, yaw = Yaw, hp = player.CurrentHealth,
            guard = guard, id = guard ? guard.name : "none", sequence = sequence, shots = guard ? ShotCount(guard) : 0,
            caption = Shown(captions) ? caption.text.Replace(' ', '_') : "none",
            live = warnings.Count, centers = new Vector2[warnings.Count]
        };
        for (int i = 0; i < warnings.Count; ++i)
        {
            var marker = marks[i].worldBound;
            Check(marker.width > 0 && marker.height > 0 && bounds.Contains(marker.center), "warning outside panel");
            frame.centers[i] = new Vector2((marker.center.x - bounds.xMin) / bounds.width,
                (bounds.yMax - marker.center.y) / bounds.height);
            if (warnings[i].Offscreen) frame.outside++;
            if (warnings[i].AimLocked) frame.locked++;
        }
        double start = Time.realtimeSinceStartupAsDouble;
        frame.image = ScreenCapture.CaptureScreenshotAsTexture();
        timing.Readback(Time.realtimeSinceStartupAsDouble - start);
        Check(frame.image && frame.image.width == Screen.width && frame.image.height == Screen.height, "backbuffer read failed");
        return frame;
    }

    private void Inspect()
    {
        var hud = HUDController.Instance;
        Check(hud && hud.isActiveAndEnabled && eye && eye.enabled, "missing live HUD or camera");
        if (root == null) Bind(hud);
        int live = encounter.CollectFireWarnings(eye, warnings);
        int outside = 0, insideIndex = -1, outsideIndex = -1;
        for (int i = 0; i < live; ++i)
        {
            if (warnings[i].Offscreen)
            {
                outside++;
                if (outsideIndex < 0) outsideIndex = i;
            }
            else if (insideIndex < 0) insideIndex = i;
        }
        samples++;
        peakOutside = Mathf.Max(peakOutside, outside);
        if (outside >= 2) overlap++;
        bool matches = live == hud.LiveWarnings && outside == hud.PeripheralWarnings && live <= marks.Length;
        for (int i = 0; i < marks.Length; ++i) matches &= Shown(marks[i]) == (i < live);
        if (!matches)
        {
            if (++mismatch <= 3)
                Debug.Log($"WARNING_MISMATCH frame={Time.frameCount} live={live} hud={hud.LiveWarnings} outside={outside} peripheral={hud.PeripheralWarnings}");
            stable = 0;
        }
        stable = matches && live == lastLive && outside == lastOutside ? stable + 1 : 0;
        lastLive = live;
        lastOutside = outside;
        if (player.CurrentHealth < lastHp && pictures[3] == null)
        {
            lostHp = lastHp - player.CurrentHealth;
            hitAt = Time.time;
        }
        lastHp = player.CurrentHealth;

        // An alert removed by a shot does not count as a cancellation. Verify the same
        // combatant, no increment to either hit or miss count and complete removal from the live HUD.
        if (pending != null)
        {
            var guard = pending.guard;
            bool reject = !guard || ShotCount(guard) != pending.shots;
            if (!reject && !guard.IsWindingUp)
            {
                if (cancelledAt < 0) cancelledAt = Time.time;
                if (matches && live == 0 && stable >= 2 && Time.time - cancelledAt <= .20f)
                {
                    pictures[6] = Capture(guard, pending.sequence);
                    pictures[5] = pending;
                    pending = null;
                    return;
                }
                reject = Time.time - cancelledAt > .20f;
            }
            if (!reject && guard.IsWindingUp && cancelledAt >= 0) reject = true;
            if (reject) { pending.Release(); pending = null; cancelledAt = -1; }
        }
        if (!matches || stable < 1) return;
        if (pictures[3] == null && hitAt >= 0 && Time.time - hitAt >= .055f &&
            Time.time - hitAt < .33f && Shown(injury) && injury.worldBound.width > 0)
        {
            pictures[3] = Capture();
            return;
        }
        if (live == 0 || !Shown(captions) || string.IsNullOrEmpty(caption.text)) return;
        if (outside >= 2 && pictures[2] == null && warnings[outsideIndex].AimLocked)
        {
            var first = warnings[outsideIndex];
            pictures[2] = Capture(first.Actor, first.Sequence);
            return;
        }
        if (outsideIndex >= 0 && pictures[1] == null && warnings[outsideIndex].Progress >= .07f)
        {
            var first = warnings[outsideIndex];
            pictures[1] = Capture(first.Actor, first.Sequence);
            return;
        }
        if (insideIndex >= 0 && pictures[0] == null && warnings[insideIndex].Progress >= .16f)
        {
            var first = warnings[insideIndex];
            pictures[0] = Capture(first.Actor, first.Sequence);
            return;
        }
        if (insideIndex >= 0 && pictures[1] != null && pictures[4] == null)
        {
            float turn = Mathf.Abs(Mathf.DeltaAngle(pictures[1].yaw, Yaw));
            foreach (var current in warnings)
            {
                if (turn < 30f || current.Offscreen || current.Actor != pictures[1].guard) continue;
                pictures[4] = Capture(current.Actor, current.Sequence);
                turnDegrees = turn;
                return;
            }
        }
        if (pictures[5] == null && pending == null && live == 1 && warnings[0].Remaining >= .025f)
        {
            var candidate = warnings[0];
            pending = Capture(candidate.Actor, candidate.Sequence);
        }
    }

    private static int CountInk(Frame frame, Vector2 center)
    {
        // Check the amber/red ink at the expected marker position. This is a
        // contrast sanity check, not a judgement about legibility or playability.
        var image = frame.image;
        int x = Mathf.RoundToInt(center.x * image.width);
        int y = Mathf.RoundToInt(center.y * image.height);
        int radius = Mathf.Max(12, Mathf.CeilToInt(21f * image.height / 900f));
        int hits = 0;
        for (int u = Mathf.Max(0, x - radius); u <= Mathf.Min(image.width - 1, x + radius); u++)
        for (int v = Mathf.Max(0, y - radius); v <= Mathf.Min(image.height - 1, y + radius); v++)
        {
            Color32 p = image.GetPixel(u, v);
            if (p.r >= 148 && p.r > p.g * 1.15f && p.r > p.b * 1.48f) hits++;
        }
        return hits;
    }

    internal bool Write()
    {
        done = true;
        int count = 0, invalid = 0;
        var stamps = new HashSet<ulong>();
        try
        {
            for (int index = 0; index < pictures.Length; index++)
            {
                var frame = pictures[index];
                if (frame == null) { Debug.Log("WARNING_MISSING label=" + Labels[index]); continue; }
                var image = frame.image;
                int ink = int.MaxValue;
                foreach (var center in frame.centers) ink = Mathf.Min(ink, CountInk(frame, center));
                if (frame.live == 0) ink = 0;
                if (frame.live > 0 && ink < 5) invalid++;
                if (index == 2 && (!frame.caption.Contains(frame.live + "_台") || frame.outside < 2 || frame.locked == 0)) invalid++;
                ulong stamp = 14695981039346656037UL;
                for (int x = 1; x < 96; x++)
                for (int y = 1; y < 54; y++)
                {
                    Color32 pixel = image.GetPixel(x * image.width / 96, y * image.height / 54);
                    stamp = unchecked((stamp ^ (uint)(pixel.r * 257 + pixel.g * 17 + pixel.b)) * 1099511628211UL);
                }
                if (!stamps.Add(stamp)) invalid++;
                var png = image.EncodeToPNG();
                using (var file = new FileStream(Path.Combine(folder, Labels[index] + ".png"), FileMode.CreateNew, FileAccess.Write))
                    file.Write(png, 0, png.Length);
                count++;
                Debug.Log(FormattableString.Invariant($"WARNING_FRAME label={Labels[index]} tick={frame.tick} at={frame.at:F3} id={frame.id} seq={frame.sequence} shots={frame.shots} hp={frame.hp:F2} yaw={frame.yaw:F1} live={frame.live} outside={frame.outside} locked={frame.locked} ink={ink} subtitle={frame.caption} size={image.width}x{image.height} stamp={stamp:X16} bytes={png.Length}"));
            }
            bool sameAttack = pictures[1] != null && pictures[4] != null && pictures[1].sequence == pictures[4].sequence;
            bool valid = problem == null && count == pictures.Length && mismatch == 0 && invalid == 0 && lostHp > 0 &&
                turnDegrees >= 30 && overlap > 0 && pictures[5].shots == pictures[6].shots;
            Debug.Log(FormattableString.Invariant($"WARNING_CAPTURE frames={count} samples={samples} mismatch={mismatch} peakOutside={peakOutside} doubleFrames={overlap} loss={lostHp:F2} turnDeg={turnDegrees:F1} sameAttack={sameAttack} invalid={invalid} valid={valid} folder={folder}"));
            if (problem != null) Debug.LogError("WARNING_CAPTURE_ERROR " + problem);
            return valid;
        }
        catch (Exception ex) { Debug.LogError("WARNING_CAPTURE_ERROR " + ex); return false; }
        finally { Dispose(); }
    }

    public void Dispose()
    {
        done = true;
        pending?.Release();
        foreach (var frame in pictures) frame?.Release();
    }
}
#endif
