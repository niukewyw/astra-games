#if TIDE_QA
using System;
using UnityEngine;
using UnityEngine.Rendering;

// Instrumented close range, not a playthrough. No aim setters, weapon test actions,
// reload grants or teleport. The CC, posture, optics, cooldown and pellets are live.
[DefaultExecutionOrder(2400)]
public sealed class RuntimeAimProbe : MonoBehaviour, IDamageable
{
    private readonly struct Trial
    {
        public readonly string name;
        public readonly int rounds;
        public readonly float floorPitch;
        public readonly bool ads, crouch, counter, heavy, blocked, high;
        public Trial(string name, int rounds = 1, bool ads = false, bool crouch = false,
            bool counter = false, bool heavy = false, bool blocked = false, bool high = false, float floorPitch = 0)
        {
            this.name = name;
            this.rounds = rounds;
            this.ads = ads;
            this.crouch = crouch;
            this.counter = counter;
            this.heavy = heavy;
            this.blocked = blocked;
            this.high = high;
            this.floorPitch = floorPitch;
        }
    }

    private static readonly Trial[] Plan = {
        new Trial("p7"), new Trial("p7-ads", ads:true), new Trial("p7-braced", crouch:true),
        new Trial("p7-both", ads:true, crouch:true), new Trial("p7-stream", 12),
        new Trial("p7-counter", counter:true), new Trial("p7-cover", blocked:true),
        new Trial("p7-limit", high:true),
        new Trial("p7-floor", floorPitch:86f), new Trial("p7-floor-partial", floorPitch:85.92f),
        new Trial("b9", heavy:true), new Trial("b9-both", heavy:true, ads:true, crouch:true),
        new Trial("b9-cover", heavy:true, blocked:true)
    };

    private const float AimLimit = -85.84f;
    private readonly float[] launch = new float[12];
    private readonly float[] peaks = new float[Plan.Length];
    private PlayerController player;
    private WeaponSystem weapon;
    private Camera world;
    private Transform sight;
    private Collider target, cover;
    private int index, errors, samples, trialSamples, fireCount, lastShots, hitStart, hits, pellets, shadowed;
    private int firedFrame = -1, inFrame, hz, adsSamples, triggerSamples, centered, quiet;
    private float began, elapsed, previousPitch, previousYaw, heading, targetPitch, maxRise, maxSpeed, maxYaw;
    private float hand, highestError, maxRayError, maxSightError, smallestStep, height, minRise, counterAt;
    private float lastSightDrift, lastDt, wallStart, peakAt, minimumGap, clipped, lateralError;
    private bool recording, complete;
    private Vector3 startPosition;
    private Trial Current => Plan[index];
    private Ray Center => world.ViewportPointToRay(new Vector3(.5f,.5f,0));

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Install()
    {
        if (Array.IndexOf(Environment.GetCommandLineArgs(), "-aimprobe") >= 0)
            new GameObject("Aim recovery trial").AddComponent<RuntimeAimProbe>();
    }

    private static void Check(bool ok, string reason)
    {
        if (!ok) throw new InvalidOperationException(reason);
    }

    private void Start()
    {
        Application.logMessageReceived += OnLog;
        try
        {
            var args = Environment.GetCommandLineArgs();
            Check(!Array.Exists(args,a => ProductMenuController.IsDiagnostic(a) && a != "-aimprobe"),"One diagnostic at a time.");
            int key = Array.IndexOf(args,"-probeTargetFps");
            hz = key < 0 ? 120 : int.Parse(args[key+1]);
            Check(hz == 60 || hz == 120, "Select 60 or 120 FPS.");
            Application.targetFrameRate = hz;
            Time.captureDeltaTime=1f/hz;
            player = PlayerController.Instance;
            Check(MissionSession.IsAutomated && MissionSession.MissionId == MissionSession.StationId &&
                MissionSession.Mode==ArenaMode.Sweep && player &&
                player.ProbeInput == null && player.PlayerCamera, "Fresh station deployment required.");
            world = player.PlayerCamera;
            weapon = player.GetComponentInChildren<WeaponSystem>();
            Check(weapon && weapon.Shots == 0 && weapon.CurrentSlot == 0 && weapon.RoundsIn(0) == 30 &&
                weapon.RoundsIn(1) == 8 && weapon.ReserveIn(0) == 120 && weapon.ReserveIn(1) == 32 &&
                !GameSettings.Current.reducedMotion, "Unexpected weapons or settings.");
            // A pursuing hunter must not replace the measuring surface. Leave
            // the original player, static cover, hit layers and shot path intact.
            foreach(var unit in PatrolFixtures.All())unit.gameObject.SetActive(false);
            target = Panel("Instrumented target",ShotTrace.AppendageLayer,true);
            cover = Panel("Solid test shield",8,false);
            heading = player.Yaw;
            startPosition = player.transform.position;
            wallStart = Time.realtimeSinceStartup;
            player.SetProbeProtection(45);
            player.ProbeInput = InputFrame;
            Begin();
            Debug.Log($"AIM_SETUP control=OperatorInput protection=45 grants=0 saves=False teleport=False target=appendage wall=8 hz={hz} graphics={SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null} size={Screen.width}x{Screen.height}");
        }
        catch (Exception ex) { Fail(ex); }
    }

    private Collider Panel(string label, int layer, bool trigger)
    {
        // These two surfaces measure rays only. Keep the player viewport clear.
        var panel = new GameObject(label);
        // WeaponSystem resolves IDamageable on parents. Only the rear sensor may inherit this receiver.
        if (trigger) panel.transform.SetParent(transform,false);
        panel.layer = layer;
        panel.transform.localScale = new Vector3(.92f,.92f,.06f);
        var contact = panel.AddComponent<BoxCollider>();
        contact.isTrigger = trigger;
        panel.SetActive(false);
        return contact;
    }

    private void Begin()
    {
        recording = false;
        cover.gameObject.SetActive(false);
        target.gameObject.SetActive(false);
        began = Time.time;
        targetPitch = Current.high ? AimLimit : Current.floorPitch;
        trialSamples = fireCount = hits = 0;
        quiet = 0;
        elapsed = hand = highestError = maxRise = maxSpeed = maxYaw = maxSightError = lastSightDrift = 0;
        peakAt = minRise = clipped = lateralError = 0;
        minimumGap = smallestStep = counterAt = 1000;
        hitStart = weapon.Hits;
    }

    private OperatorInput InputFrame()
    {
        if (complete) return default;
        var task = Current;
        var action = (task.ads ? OperatorAction.Aim : 0) | (task.crouch ? OperatorAction.Crouch : 0);
        var look = Vector2.zero;
        if (!recording)
        {
            if (task.heavy != weapon.Profile.Heavy && !weapon.Drawing) action |= OperatorAction.ChangeWeapon;
            look = Vector2.ClampMagnitude(new Vector2(Mathf.DeltaAngle(player.Yaw,heading), player.Pitch-targetPitch),
                420f*Time.deltaTime);
        }
        else
        {
            if (fireCount < task.rounds) action |= OperatorAction.Fire;
            if (task.floorPitch > 0 && fireCount == 1 && elapsed == 0 && Time.deltaTime > 0)
            {
                look.y = -1f; // Exactly one input on the first frame after the kick.
                counterAt = Time.deltaTime;
            }
            else if (task.counter && fireCount == 1 && elapsed < .045f)
            {
                look.y = -4.5f * Mathf.Min(.045f-elapsed,Time.deltaTime);
                counterAt = Mathf.Min(counterAt,elapsed+Time.deltaTime);
            }
        }
        return new OperatorInput(Vector2.zero,look,action);
    }

    private void Arm()
    {
        if (Time.time - began > 2) throw new InvalidOperationException("Could not acquire posture or sight.");
        if (Time.time - began < .42f || weapon.Drawing || Current.heavy != weapon.Profile.Heavy ||
            Mathf.Abs(targetPitch-player.Pitch) > .001f || Mathf.Abs(Mathf.DeltaAngle(player.Yaw,heading)) > .001f) return;
        Check(player.Grounded && player.IsCrouched == Current.crouch && weapon.Aiming == Current.ads &&
            weapon.Rig.AimAmount == (Current.ads ? 1 : 0), "Posture mismatch.");
        height = world.transform.position.y - player.transform.position.y;
        Check(Mathf.Abs(height-(Current.crouch?.97f:1.62f)) < .025f,"Wrong eye height.");
        Check(weapon.Profile.projectiles == (Current.heavy ? 9 : 1) &&
            Mathf.Abs(weapon.Profile.recoil-(Current.heavy?1.95f:1f)) < .001f,"Weapon profile changed.");
        sight = Array.Find(weapon.Rig.GetComponentsInChildren<Transform>(true),t => t.name == "Reticle");
        Check(sight && sight.gameObject.activeSelf == Current.ads && (!Current.ads || weapon.Rig.SightAligned),
            "Sight not centered before fire.");
        var ray = Center;
        // The normal 1.8 m sensor would be under the station floor at +86 degrees.
        float distance = Current.floorPitch > 0 ? .96f : 1.8f;
        target.transform.SetPositionAndRotation(ray.GetPoint(distance), world.transform.rotation);
        cover.transform.SetPositionAndRotation(ray.GetPoint(1.08f), world.transform.rotation);
        target.gameObject.SetActive(true);
        Physics.SyncTransforms();
        Check(ShotTrace.Cast(ray,3,out var open) && open.collider == target, $"Target not exposed. contact={open.collider?.name} origin={ray.origin:F3} distance={open.distance:F3}");
        if (Current.blocked)
        {
            cover.gameObject.SetActive(true);
            Physics.SyncTransforms();
            Check(cover.GetComponentInParent<IDamageable>() == null && ReferenceEquals(target.GetComponentInParent<IDamageable>(),this) &&
                Physics.Raycast(ray,out var wall,2,1<<8,QueryTriggerInteraction.Ignore) &&
                wall.collider == cover && wall.distance < open.distance && ShotTrace.Cast(ray,3,out var first) &&
                first.collider == cover,"Shield did not occlude target.");
        }
        previousYaw = player.Yaw;
        previousPitch = player.Pitch;
        recording = true;
    }

    // Called by the production pellet loop before the kick. Never throw into weapon gameplay.
    public bool ApplyDamage(DamageInfo damage)
    {
        if (!recording || complete || damage.Source != player.gameObject) return false;
        if (firedFrame != Time.frameCount) { firedFrame = Time.frameCount; inFrame = 0; }
        if (inFrame++ == 0)
        {
            var ray = Center;
            float error = Vector3.Distance(damage.Direction,ray.direction);
            maxRayError = Mathf.Max(maxRayError,error);
            if (error < .0001f && damage.Amount > 0 && target.Raycast(ray,out var check,3f) &&
                Vector3.Distance(damage.Point,check.point) < .002f) ++centered;
        }
        ++hits;
        ++pellets;
        return true;
    }

    private void Observe()
    {
        var task = Current;
        float dt = Time.deltaTime;
        if (dt <= 0) return;
        ++samples;
        ++trialSamples;
        if (fireCount > 0) elapsed += dt;
        float rise = targetPitch-player.Pitch;
        float drift = Mathf.DeltaAngle(heading,player.Yaw);
        float speed = new Vector2(Mathf.DeltaAngle(previousYaw,player.Yaw),player.Pitch-previousPitch).magnitude / dt;
        Check(float.IsFinite(speed) && float.IsFinite(rise) && player.IsCrouched == task.crouch &&
            weapon.Aiming == task.ads && !weapon.Drawing && !weapon.Reloading && player.Frame.Move.sqrMagnitude == 0,
            "Nonfinite angular movement or invalid firing posture.");
        float speedLimit = task.heavy ? 60 : 36;
        Check(speed < speedLimit, "Angular velocity outside impulse limit.");
        maxSpeed = Mathf.Max(maxSpeed,speed);
        maxYaw = Mathf.Max(maxYaw,Mathf.Abs(drift));
        if (rise > maxRise) { maxRise = rise; peakAt = elapsed; }
        minRise = Mathf.Min(minRise,rise);
        hand += player.Frame.LookDegrees.y;
        smallestStep = Mathf.Min(smallestStep,dt);
        lastDt = Mathf.Max(lastDt,dt);
        previousPitch = player.Pitch;
        previousYaw = player.Yaw;
        var center = Center;
        var expectedRay = Quaternion.Euler(player.Pitch,player.Yaw,0)*Vector3.forward;
        Check(Vector3.Distance(expectedRay,center.direction)<.0001f &&
            Vector3.Distance(world.transform.forward,center.direction)<.0001f &&
            Vector3.Distance(world.transform.forward,weapon.Rig.Optics.transform.forward)<.0001f,"Camera rays disagree.");
        Check(ShotTrace.Cast(center,3,out var first) && first.collider == (task.blocked ? cover : target),
            "Unexpected first contact while recovering.");
        if (task.ads)
        {
            ++adsSamples;
            var point = weapon.Rig.Optics.WorldToViewportPoint(sight.position);
            float deviation = new Vector2(point.x-.5f,point.y-.5f).magnitude;
            Check(sight.gameObject.activeSelf && point.z>0 && deviation<.085f,"Optical mark lost.");
            maxSightError = Mathf.Max(maxSightError,deviation);
            if (!weapon.Rig.SightAligned) lastSightDrift = elapsed;
        }
        if (weapon.Shots != lastShots)
        {
            Check(weapon.Shots == lastShots + 1 && player.Frame.Has(OperatorAction.Fire) && fireCount < task.rounds &&
                weapon.LastFireTime == Time.time, "Illegal firing transition.");
            if (fireCount == 0)
                Check(Mathf.Abs(rise)<.001f && Mathf.Abs(drift)<.001f, "Camera jumped on trigger frame.");
            else
            {
                float gap = elapsed-launch[fireCount-1];
                minimumGap = Mathf.Min(minimumGap,gap);
                Check(gap >= weapon.Profile.interval-.0002f, "Cooldown violated.");
            }
            launch[fireCount++] = elapsed;
            lastShots = weapon.Shots;
            if (task.blocked)
            {
                Check(hits==0 && weapon.Hits==hitStart,"Damage leaked through cover.");
                ++shadowed;
            }
            else Check(firedFrame==Time.frameCount && inFrame==weapon.Profile.projectiles &&
                hits==fireCount*weapon.Profile.projectiles && weapon.Hits==hitStart+fireCount,"Unexpected pellet count.");
            ++triggerSamples;
        }
        if (fireCount == 0) throw new InvalidOperationException("No first shot.");
        // Closed-form superposition at actual trigger times. The counter trial pays
        // off 0.2025 degrees during the rise, the limit trial can only rise 0.16.
        double expected = 0, expectedYaw = 0;
        double strength = .58*weapon.Profile.recoil*(task.crouch?.84:1)*(task.ads?.64:1);
        for (int i=0; i<fireCount; ++i)
        {
            double age = 18.0*(elapsed-launch[i]);
            double displacement = strength * age * Math.Exp(1-age);
            expected += displacement;
            expectedYaw += displacement * ((i&3) switch { 0=>.14, 1=>-.24, 2=>-.11, _=>.21 });
        }
        if (task.high) clipped = Mathf.Max(clipped,(float)expected-.16f);
        // At the downward stop a -1 degree input can move the camera only by
        // 0 or 0.08 degrees. The rejected part must leave the spring intact.
        float correction = task.floorPitch > 0 ? Mathf.Max(hand,task.floorPitch-86f) : hand;
        float predicted = Mathf.Max(0,(float)expected+correction-clipped);
        highestError = Mathf.Max(highestError,Mathf.Abs(rise-predicted));
        lateralError = Mathf.Max(lateralError,Mathf.Abs(drift-(float)expectedYaw));
        if (fireCount == task.rounds && elapsed-launch[fireCount-1] >= .88f)
        {
            if (Mathf.Abs(rise)<.004f && Mathf.Abs(drift)<.004f && (!task.ads || weapon.Rig.SightAligned)) ++quiet;
            else quiet = 0;
            if (quiet >= 3) { EndTrial(); return; }
        }
        Check(elapsed < 4 && elapsed-launch[fireCount-1] < 1.1f, "Did not return to the original point.");
    }

    private void EndTrial()
    {
        var task = Current;
        peaks[index] = maxRise;
        float expected = .58f*weapon.Profile.recoil*(task.ads?.64f:1)*(task.crouch?.84f:1);
        if (task.floorPitch > 0)
        {
            float available = 86f-task.floorPitch;
            expected -= available;
            Debug.Log(FormattableString.Invariant($"AIM_BOUNDARY id={task.name} start={task.floorPitch:F4} requested={hand:F4} available={available:F4} firstDt={counterAt:F5} end={player.Pitch:F4}"));
            Check(hand == -1 && counterAt > 0 && counterAt < .056f &&
                Mathf.Abs(player.Pitch-task.floorPitch) < .004f, "Clamped manual input consumed recoil return.");
        }
        bool envelope = task.high ? maxRise > .12f && maxRise < .162f :
            task.counter ? hand < -.19f && hand > -.21f && counterAt < .056f && maxRise > .1f && maxRise < peaks[0]-.1f :
            task.rounds > 1 ? maxRise > .68f && maxRise < .96f && minimumGap < .20f :
            maxRise >= expected*.92f && maxRise <= expected*1.01f && peakAt >= .028f && peakAt <= .095f;
        bool good = envelope && minRise > -.005f && highestError < .003f && maxSpeed > .25f &&
            lateralError < .005f && maxYaw > .025f && maxYaw < .36f && trialSamples >= 20 && (!task.ads || lastSightDrift < (task.heavy?.38f:.18f));
        Debug.Log(FormattableString.Invariant($"AIM_TRIAL id={task.name} shots={fireCount} pellets={hits} height={height:F3} ads={task.ads} braced={task.crouch} blocked={task.blocked} samples={trialSamples} rise={maxRise:F4} peakAt={peakAt:F4} low={minRise:F4} yaw={maxYaw:F4} speed={maxSpeed:F3} hand={hand:F4} error={highestError:F5} yawError={lateralError:F5} reticle={maxSightError:F5} driftUntil={lastSightDrift:F4} minDt={smallestStep:F5} settled={quiet} valid={good}"));
        Check(good,"Incorrect trajectory, spring peak or return.");
        ++index;
        if (index < Plan.Length) { Begin(); return; }
        Check(triggerSamples == 24 && weapon.Shots == 24 && weapon.Hits == 22 && centered == 22 && shadowed == 2 &&
            pellets == 38 && weapon.RoundsIn(0)==9 && weapon.RoundsIn(1)==5 && weapon.ReserveIn(0)==120 &&
            weapon.ReserveIn(1)==32 && adsSamples>60 && errors==0, "Final inventory or first hit mismatch.");
        complete = true;
        player.ProbeInput = null;
        Debug.Log(FormattableString.Invariant($"AIMPROBE_PASS trials={index} hz={hz} samples={samples} adsSamples={adsSamples} shots={weapon.Shots} hits={weapon.Hits} centered={centered} pellets={pellets} blocked={shadowed} primary=9 secondary=5 lower=2 maxRayError={maxRayError:F6} maxDt={lastDt:F5} returned=True errors=0"));
        Application.Quit(0);
    }

    private void LateUpdate()
    {
        if (complete) return;
        try
        {
            Check(errors==0 && Time.realtimeSinceStartup-wallStart < 35 && player && weapon && !MissionDirector.IsGameOver &&
                player.CurrentHealth==100 && player.ProtectionSeconds>0 &&
                Vector3.Distance(player.transform.position,startPosition)<.35f, "Runtime errors, deadline or interrupted fixture.");
            if (recording) Observe(); else Arm();
        }
        catch (Exception ex) { Fail(ex); }
    }

    private void Fail(Exception ex)
    {
        complete = true;
        try { Debug.LogError($"AIMPROBE_FAIL trial={index} samples={trialSamples} shots={lastShots} rise={maxRise:F4} yaw={maxYaw:F4} speed={maxSpeed:F3} reticle={maxSightError:F5} error={highestError:F5} yawError={lateralError:F5} ex={ex}"); }
        finally { Application.Quit(39); }
    }

    private void OnLog(string text,string trace,LogType type)
    {
        if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert) ++errors;
    }

    private void OnDestroy()
    {
        Application.logMessageReceived -= OnLog;
        if (cover) Destroy(cover.gameObject);
        if (player && player.ProbeInput == InputFrame) player.ProbeInput = null;
    }
}
#endif
