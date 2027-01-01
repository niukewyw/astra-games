#if TIDE_QA
using System;
using System.Collections;
using System.IO;
using UnityEngine;

// Two isolated firefights on the station. Actor placement and player aim are
// controlled, but shots, damage, maneuver selection and signals use production code.
[DefaultExecutionOrder(180)]
public sealed class SentinelWithdrawalProbe : MonoBehaviour
{
    private PlayerController player;
    private WeaponSystem gun;
    private EnemyAI actor;
    private string stage = "setup", folder;
    private int errors, cases, photos;
    private float deadline, previousStep;
    private bool done;
    private int Shots => actor.PlayerImpactsForProbe + actor.MissedShotsForProbe;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Install()
    {
        if (Array.IndexOf(Environment.GetCommandLineArgs(), "-withdrawprobe") >= 0)
            new GameObject("Damaged guardian verification").AddComponent<SentinelWithdrawalProbe>();
    }

    private void OnEnable() => Application.logMessageReceived += Observe;
    private void OnDisable() => Application.logMessageReceived -= Observe;
    private void Observe(string message, string trace, LogType type)
    {
        if (type is LogType.Error or LogType.Exception or LogType.Assert) ++errors;
    }

    private IEnumerator Start()
    {
        previousStep = Time.captureDeltaTime;
        deadline = Time.realtimeSinceStartup + 28f;
        var run = Exercise();
        while (!done)
        {
            bool more;
            try { more = run.MoveNext(); }
            catch (Exception error) { Finish(false, error.ToString()); yield break; }
            if (!more || errors > 0)
            {
                Finish(!more && cases == 2 && errors == 0 && (!Captured || photos == 6), "incomplete cases or errors");
                yield break;
            }
            yield return run.Current;
        }
    }

    private void Update()
    {
        if (!done && deadline > 0f && Time.realtimeSinceStartup > deadline) Finish(false, "watchdog");
    }

    private void Finish(bool ok, string reason)
    {
        if (done) return;
        done = true;
        if (Captured) Time.captureDeltaTime = previousStep;
        if (ok) Debug.Log($"WITHDRAWPROBE_PASS cases={cases} shots={gun.Shots} hp={player.CurrentHealth:F1} frames={photos} errors=0");
        else Debug.LogError($"WITHDRAWPROBE_FAIL stage={stage} cases={cases} errors={errors} reason={reason}");
        Application.Quit(ok ? 0 : 59);
    }

    private bool Captured => folder != null;
    private void Photograph(string beat)
    {
        var texture = ReviewRenderBudget.Read(out var pixels, out var method);
        try
        {
            Require(texture && pixels.Useful && texture.width == Screen.width && texture.height == Screen.height,
                $"empty backbuffer source={method} range={pixels} {CaptureSurface.Context}");
            string id = $"{++photos:D2}-{beat}.png";
            File.WriteAllBytes(Path.Combine(folder, id), texture.EncodeToPNG());
            Debug.Log($"WITHDRAW_FRAME file={id} age={actor.BraceAge:F3} pose={actor.GetComponent<SentinelPose>().Brace:F3} pos={actor.transform.position:F2} source={method} range={pixels}");
        }
        finally { if (texture) Destroy(texture); }
    }

    private IEnumerator Exercise()
    {
        var args = Environment.GetCommandLineArgs();
        int frames = Array.IndexOf(args, "-withdrawframes");
        if (frames >= 0)
        {
            Require(SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null &&
                frames + 1 < args.Length && System.Text.RegularExpressions.Regex.IsMatch(args[frames + 1], @"\A[a-zA-Z0-9_-]{1,48}\z"),
                "window and frame label required");
            folder = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "Evidence", "Sentinels", args[frames + 1]));
            Directory.CreateDirectory(folder);
            Time.captureDeltaTime = 1f / 60f;
            deadline += 85f;
        }
        player = FindAnyObjectByType<PlayerController>();
        gun = FindAnyObjectByType<WeaponSystem>();
        var roster = PatrolFixtures.All();
        var guards = PatrolFixtures.Rifles(roster,EnemyType.Guardian);
        var barricade = GameObject.Find("WestCover")?.GetComponent<BoxCollider>();
        Require(MissionSession.IsAutomated && MissionSession.Playing && MissionSession.MissionId == MissionSession.StationId &&
            MissionSession.Difficulty == "standard" && player && gun && gun.CurrentSlot == 0 && gun.Shots == 0 &&
            barricade && guards.Length == 2 && PatrolFixtures.Station(roster) && RuntimeNavMeshBuilder.Instance.IsBuilt, "station fixture unavailable");
        for (int i = 0; i < roster.Length; i++) Park(roster[i], i);
        player.enabled = gun.enabled = false;
        while (player.ProtectionSeconds > 0f) yield return null;
        for (int i = 0; i < guards.Length; ++i)
        {
            actor = guards[i];
            var run = Fight(barricade.bounds, i == 0);
            while (run.MoveNext()) yield return run.Current;
            Park(actor, Array.IndexOf(roster, actor));
            ++cases;
            yield return null;
        }
    }

    private IEnumerator Fight(Bounds wall, bool cover)
    {
        var expected = cover ? WithdrawalRoute.Cover : WithdrawalRoute.Backstep;
        var start = cover ? new Vector3(wall.min.x - .72f, 1f, wall.max.z + .85f) : new Vector3(-6f,1f,-3f);
        var feet = cover ? new Vector3(wall.max.x + 6f, -.08f, start.z) : new Vector3(-6f,-.08f,-10.5f);
        var forward = cover ? Vector3.right : Vector3.back;
        var nav = actor.GetComponent<NavMeshMovementAgent>();
        var pose = actor.GetComponent<SentinelPose>();
        var lamp = Array.Find(actor.GetComponentsInChildren<MeshRenderer>(true), m => m.name == "Beacon_Mesh");
        var block = new MaterialPropertyBlock();
        Require(nav && pose && lamp && actor.CurrentHealth == actor.MaxHealth, "missing live rig");
        player.ReturnToFloor(feet, cover ? -90f : 0f, 0f);
        actor.transform.SetPositionAndRotation(start, Quaternion.LookRotation(forward));
        nav.enabled = actor.enabled = true;
        var camera = player.PlayerCamera;
        camera.transform.LookAt(actor.transform.position + Vector3.up * .12f);
        Physics.SyncTransforms();
        start = actor.transform.position;
        float hp = player.CurrentHealth, end = Time.time + 6f;
        var profile = actor.TuningForProbe;
        stage = expected + " recognition";
        while (!actor.HasLineOfSight)
        {
            Require(Time.time < end && Shots == 0, "missing first observation");
            yield return null;
        }
        int initialSequence = 0;
        if (cover)
        {
            SentinelFireWarning cue;
            while (!actor.TryGetFireWarning(camera, out cue) || cue.Remaining > .40f)
            {
                Require(Time.time < end && Shots == 0, "missing initial charge");
                yield return null;
            }
            initialSequence = cue.Sequence;
            if (Captured) { ReviewRenderBudget.Request(); yield return new WaitForEndOfFrame(); Photograph("initial"); }
        }
        Fire();
        float due = Time.time + .15f;
        while (Time.time < due || (cover && (!actor.TryGetFireWarning(camera, out var locked) ||
            !locked.AimLocked || locked.Remaining > .16f)))
        {
            Require(Time.time < end && Shots == 0 && actor.BraceAge < 0f, "light hit triggered escape or charge ended");
            yield return null;
        }
        Vector3 mark = actor.AimPoint;
        Fire();
        Require(actor.CurrentHealth > 0 && actor.CurrentHealth <= actor.MaxHealth * .5f, "damage threshold missed");
        if (cover)
        {
            stage = "retained lock";
            while (Shots == 0)
            {
                Require(Time.time < end && actor.TryGetFireWarning(camera, out var cue) && cue.Sequence == initialSequence &&
                    cue.AimLocked && Vector3.Distance(actor.AimPoint, mark) < .001f && actor.BraceAge < 0f,
                    "wound rewound or redirected a locked shot");
                yield return null;
            }
            Require(actor.DamageEventsForProbe == 1 && actor.RetainedWindupsForProbe == 1, "expected retained attack");
        }
        else Require(!actor.IsWindingUp && Shots == 0, "late preemptive hit");

        stage = expected + " travel";
        bool seen = false, amber = false, hidden = false, peeked = false;
        float maxTravel = 0f, back = 0f, peakBrace = 0f, hiddenTime = 0f, slide = 0f, ground = 0f;
        end = Time.time + 5f;
        SentinelFireWarning fresh;
        while (!actor.TryGetFireWarning(camera, out fresh))
        {
            Require(Time.time < end && Shots == (cover ? 1 : 0) && nav.IsUsingNavMesh && nav.FailedPaths == 0 &&
                actor.RecoveryCount == 0, $"attack without cue or route failed {actor.transform.position:F3}");
            if (pose.LastFootSlide > Mathf.Max(.002f, slide) || pose.LastGroundError > Mathf.Max(.002f, ground))
                Debug.Log($"WITHDRAW_TREAD time={Time.time:F3} pos={actor.transform.position:F4} yaw={actor.transform.eulerAngles.y:F2} age={actor.BraceAge:F3} peek={actor.PeekingForProbe} slide={pose.LastFootSlide:F5} ground={pose.LastGroundError:F5} {pose.SupportForProbe}");
            slide = Mathf.Max(slide, pose.LastFootSlide);
            ground = Mathf.Max(ground, pose.LastGroundError);
            if (actor.WithdrawalForProbe != WithdrawalRoute.None)
            {
                Require(actor.WithdrawalForProbe == expected && !actor.IsWindingUp, $"unexpected route {actor.WithdrawalForProbe}");
                seen = true;
                var delta = SentinelTactics.Flat(actor.transform.position - start);
                maxTravel = Mathf.Max(maxTravel, delta.magnitude);
                back = Mathf.Max(back, -Vector3.Dot(delta, forward));
                peakBrace = Mathf.Max(peakBrace, pose.Brace);
                if (!amber && actor.BraceAge > .25f && pose.Brace > .65f)
                {
                    lamp.GetPropertyBlock(block);
                    var tint = block.GetColor("_EmissionColor");
                    Require(tint.r > 4f && tint.g > 2.5f && tint.b < .3f, $"chest signal absent {tint}");
                    amber = true;
                    if (Captured) { ReviewRenderBudget.Request(); yield return new WaitForEndOfFrame(); Photograph(expected + "-tuck"); }
                }
                if (actor.ShelteredForProbe && !actor.HasLineOfSight && Physics.Linecast(
                    actor.transform.position + Vector3.up * EnemyAI.EyeOffset, camera.transform.position,
                    RuntimeNavMeshBuilder.GeometryMask, QueryTriggerInteraction.Ignore))
                {
                    hiddenTime += Time.deltaTime;
                    if (!hidden && Captured) { ReviewRenderBudget.Request(); yield return new WaitForEndOfFrame(); Photograph("sheltered"); }
                    hidden = true;
                }
                if (hidden && actor.PeekingForProbe) peeked = true;
            }
            yield return null;
        }
        Require(seen && amber && peakBrace > .85f && maxTravel > .9f && slide < .003f && ground < .003f &&
            (cover ? hidden && peeked && hiddenTime > .4f : back > 1f && !hidden && !peeked),
            $"unverified retreat {expected} seen={seen} amber={amber} peak={peakBrace:F3} travel={maxTravel:F3} back={back:F3} hidden={hiddenTime:F3} peek={peeked} slide={slide:F5} ground={ground:F5}");
        Require(actor.HasLineOfSight && fresh.Sequence == initialSequence + 1 &&
            fresh.Remaining >= profile.WindupSeconds - .015f, "missing full renewed charge");
        stage = expected + " resumption";
        float began = Time.time;
        bool photographed = false;
        while (Shots == (cover ? 1 : 0))
        {
            Require(Time.time < end && actor.BraceAge < 0f && actor.TryGetFireWarning(camera, out var cue) &&
                cue.Sequence == fresh.Sequence, "charge interrupted or hidden");
            if (Captured && !photographed && Time.time - began > .38f)
            {
                ReviewRenderBudget.Request();
                yield return new WaitForEndOfFrame();
                Photograph(expected + "-return");
                photographed = true;
            }
            yield return null;
        }
        float warning = Time.time - began, lost = hp - player.CurrentHealth;
        Require(warning >= profile.WindupSeconds - .015f && actor.PlayerImpactsForProbe == Shots &&
            Mathf.Abs(lost - profile.Damage * Shots) < .01f && pose.Brace < .02f, "bad resumed shot timing or damage");
        Debug.Log(FormattableString.Invariant($"WITHDRAW_CASE route={expected} hp={actor.CurrentHealth:F1} first={initialSequence} fresh={fresh.Sequence} travelM={maxTravel:F3} backM={back:F3} hiddenS={hiddenTime:F3} peek={peeked} brace={peakBrace:F3} slideMm={slide*1000:F3} groundMm={ground*1000:F3} amber={amber} warningMs={warning*1000:F1} paid={lost:F1}"));
        yield return null;
    }

    private void Fire()
    {
        int hits = gun.Hits;
        float before = actor.CurrentHealth;
        player.PlayerCamera.transform.LookAt(actor.transform.position + Vector3.up * .12f);
        Physics.SyncTransforms();
        Require(gun.TryFireForTest() && gun.Hits == hits + 1 && actor.CurrentHealth < before, "round missed");
    }

    private static void Park(EnemyAI guard, int id)
    {
        guard.enabled = false;
        guard.GetComponent<NavMeshMovementAgent>().enabled = false;
        guard.transform.position = new Vector3(15f, 1f, -4f + id * 2.5f);
    }

    private static void Require(bool condition, string reason)
    {
        if (!condition) throw new InvalidOperationException(reason);
    }
}
#endif
