#if TIDE_QA
using System;
using System.Collections.Generic;
using UnityEngine;

// Opt in alongside an existing route. No targeting, pose or input writes.
// Compare the last displayed charge, the actual attack decision and the
// recoil frame separately. A moved target after the lock is a legitimate miss.
[DefaultExecutionOrder(110)]
internal sealed class SentinelBoreAudit : MonoBehaviour
{
    private static readonly bool Enabled=Array.IndexOf(Environment.GetCommandLineArgs(),"-boreaudit")>=0;
    private readonly List<Trace> traces=new List<Trace>(12);
    private string mission;
    private bool done;
    private int samples, unbound, alerts, cancelled, crossAlerts, clippedAlerts, hiddenAlerts;
    private int shots, hits, crossShots, saturated, outside, blocked, hiddenHits, early, missedBarrel, wrongSocket;
    private float worst, biggestShift;
    private int steps, frameCues, hurtCount;
    private readonly Pacing pacing=new Pacing();

    internal static Trace Register(EnemyAI actor,PlayerController player)
    {
        if(!Enabled || !MissionSession.IsAutomated || !MissionSession.Playing || !MissionDirector.Instance)return null;
        var owner=MissionDirector.Instance;
        if(!owner.TryGetComponent<SentinelBoreAudit>(out var report))
        {
            report=owner.gameObject.AddComponent<SentinelBoreAudit>();
            report.mission=MissionSession.MissionId;
            report.pacing.Bind(player);
            Debug.Log($"BORE_BEGIN mission={report.mission} difficulty={MissionSession.Difficulty} routeUnchanged=True");
        }
        var trace=new Trace(report,actor,player);
        report.traces.Add(trace);
        return trace;
    }

    private void LateUpdate()
    {
        if(done || Time.deltaTime<=0f)return;
        frameCues=0;
        foreach(var trace in traces)trace.Tick();
        pacing.Sample(Time.time,Time.deltaTime,frameCues,shots,hurtCount);
        if(MissionDirector.IsGameOver)Report();
    }
    private void OnApplicationQuit()=>Report();
    private void OnDestroy()=>Report();

    private void Report()
    {
        if(done)return;
        done=true;
        foreach(var trace in traces)trace.Report();
        pacing.Report(mission);
        Debug.Log(FormattableString.Invariant($"BORE_SUMMARY mission={mission} actors={traces.Count} samples={samples} unbound={unbound} alerts={alerts} cancelled={cancelled} crossing={crossAlerts} pitchLimited={clippedAlerts} laneBlocked={hiddenAlerts} shots={shots} hits={hits} crossShots={crossShots} saturated={saturated} offAxis={outside} blocked={blocked} blockedHits={hiddenHits} shortCue={early} axisMissHits={missedBarrel} socketChanges={wrongSocket} maxAxisError={worst:F2} maxLockShiftMm={biggestShift*1000:F2} steps={steps}"));
    }

    private enum First { Empty, Player, Own, Friendly, Solid }
    private struct Sample
    {
        internal float demand, servo, bodyYaw, yaw, error;
        internal bool blocked, shoulder, inside, lens;
        internal First centre, bore;
        internal bool Limited=>Mathf.Abs(demand)>27.25f && Mathf.Abs(servo)>=26.60f;
    }

    // Sample only observable attack cues, real shots and actual health changes
    // on the registered sentinels. Puzzle shots, vents and scripted bosses
    // don't silently inflate this pressure measure. Interactions are inputs.
    private sealed class Pacing
    {
        private const float BreakSeconds=2f;
        private PlayerController player;
        private WeaponSystem weapon;
        private float lastThreat=-1f, longestBreak, warningSeconds, stackedSeconds, elapsed;
        private int previousShots, previousHits, previousPulses;
        private int windows, peak, interactions, interactionsAtRisk, pulses, pulsesAtRisk, reloads, reloadsAtRisk;
        private bool reloading, pressuredReload;

        internal void Bind(PlayerController value)
        {
            player=value;
            weapon=player.GetComponentInChildren<WeaponSystem>();
        }

        internal void Sample(float now,float dt,int warnings,int fired,int hurt)
        {
            if(!weapon || !player)return;
            elapsed+=dt;
            if(warnings>0 || fired!=previousShots || hurt!=previousHits)
            {
                if(lastThreat<0f || now-lastThreat>BreakSeconds)
                {
                    if(lastThreat>=0f)longestBreak=Mathf.Max(longestBreak,now-lastThreat);
                    ++windows;
                }
                lastThreat=now;
            }
            previousShots=fired;
            previousHits=hurt;
            peak=Mathf.Max(peak,warnings);
            if(warnings>0)warningSeconds+=dt;
            if(warnings>1)stackedSeconds+=dt;
            if(player.Frame.Has(OperatorAction.Interact))
            {
                ++interactions;
                if(warnings>0)++interactionsAtRisk;
            }
            if(weapon.PulseCount>previousPulses)
            {
                pulses+=weapon.PulseCount-previousPulses;
                if(warnings>0)pulsesAtRisk+=weapon.PulseCount-previousPulses;
            }
            previousPulses=weapon.PulseCount;
            if(weapon.Reloading && !reloading) { ++reloads; pressuredReload=false; }
            reloading=weapon.Reloading;
            if(reloading && warnings>0 && !pressuredReload) { ++reloadsAtRisk; pressuredReload=true; }
        }

        internal void Report(string mission)
        {
            Debug.Log(FormattableString.Invariant($"BORE_PACING mission={mission} observedS={elapsed:F2} windows={windows} breakThresholdS={BreakSeconds:F1} longestBreakS={longestBreak:F2} cueS={warningSeconds:F3} simultaneousS={stackedSeconds:F3} peakCues={peak} interactInputs={interactions} duringCue={interactionsAtRisk} pulses={pulses} pulsesInCue={pulsesAtRisk} reloads={reloads} reloadsInCue={reloadsAtRisk}"));
        }
    }

    internal sealed class Trace
    {
        private readonly SentinelBoreAudit log;
        private readonly SentinelMovementAudit motion=new SentinelMovementAudit();
        private readonly EnemyAI actor;
        private readonly PlayerController player;
        private readonly string id;
        private readonly Dictionary<Transform,Vector3> axes=new Dictionary<Transform,Vector3>(3);
        private SentinelPose pose;
        private bool missing, charging, locked, fired, direct, crossed, pitchClip, badLane;
        private int sequence, notices, seen, crossSeen, blockedSight, steepSight, impactCount;
        private int farSamples, blockedInRange;
        private float nearest=float.PositiveInfinity, farthest, weaponRange, lastHealth;
        private float began, firstVisible, firstLock, cue, offscreen, gap, drift, demand, maxYaw, maxSlope, maxAxis;
        private Transform barrel;
        private Sample previous, pre;
        private Vector3 fixedPoint, aim, endPoint;
        private Vector3 Eye=>actor.EyeCluster;
        private const int Mask=Physics.DefaultRaycastLayers;
        private const QueryTriggerInteraction Ignore=QueryTriggerInteraction.Ignore;

        internal Trace(SentinelBoreAudit audit,EnemyAI owner,PlayerController target)
        {
            log=audit; actor=owner; player=target; id=owner.name;
            lastHealth=owner.CurrentHealth;
            // The visual is instantiated before EnemyAI.Initialize. Capture its
            // rest basis before bind and before the first animated LateUpdate.
            foreach(var t in actor.GetComponentsInChildren<Transform>(true))
                if(t.name=="Muzzle" || t.name=="MuzzleL" || t.name=="MuzzleR")
                    axes[t]=t.InverseTransformDirection(actor.transform.forward);
        }

        private First Cast(Vector3 origin,Vector3 direction,float range,out float distance)
        {
            distance=float.PositiveInfinity;
            if(!Physics.Raycast(origin,direction,out var hit,range,Mask,Ignore))return First.Empty;
            distance=hit.distance;
            if(hit.collider.GetComponentInParent<PlayerController>()==player)return First.Player;
            var guard=hit.collider.GetComponentInParent<EnemyAI>();
            return !guard ? First.Solid : guard==actor ? First.Own : First.Friendly;
        }

        private static float Elevation(Vector3 v)=>Mathf.Atan2(v.y,Mathf.Sqrt(v.x*v.x+v.z*v.z))*Mathf.Rad2Deg;
        private static float Yaw(Vector3 v)=>Mathf.Atan2(v.x,v.z)*Mathf.Rad2Deg;

        private Sample Measure(Transform socket,Vector3 target)
        {
            var body=actor.transform;
            Vector3 origin=socket.position, delta=target-origin;
            Vector3 axis=socket.TransformDirection(axes[socket]).normalized;
            float range=actor.TuningForProbe.WeaponRange;
            var sample=new Sample {
                bodyYaw=Yaw(body.InverseTransformDirection(target-Eye)),
                yaw=Yaw(body.InverseTransformDirection(delta)),
                demand=Elevation(delta),
                servo=Elevation(axis),
                error=Vector3.Angle(axis,delta),
                centre=Cast(origin,delta.normalized,range,out float first),
                bore=Cast(origin,axis,range,out _),
                shoulder=Physics.Linecast(Eye,origin,Mask,Ignore),
                inside=Physics.CheckSphere(origin,.025f,Mask,Ignore),
                lens=pose.EyeFocus && Physics.Linecast(pose.EyeFocus.position,target,RuntimeNavMeshBuilder.GeometryMask,Ignore)
            };
            sample.blocked=sample.inside || sample.shoulder || (sample.centre!=First.Player && first<delta.magnitude-.025f);
            return sample;
        }

        private bool Ready()
        {
            if(!pose && actor)pose=actor.GetComponent<SentinelPose>();
            if(pose && pose.Bound && pose.ChargingMuzzle && axes.ContainsKey(pose.ChargingMuzzle))return true;
            if(!missing) { missing=true; ++log.unbound; Debug.Log($"BORE_UNBOUND id={id}"); }
            return false;
        }

        // Called on an accepted firing ray before damage, kickback and
        // post-shot retargeting. Resolve the charged barrel, not last shot's.
        internal void Fired(Vector3 lockedAim,Vector3 hitPoint,bool playerHit)
        {
            if(!Ready())return;
            aim=lockedAim;
            endPoint=hitPoint;
            direct=playerHit;
            barrel=pose.ChargingMuzzle;
            pre=Measure(barrel,aim);
            impactCount=actor.DamageEventsForProbe;
            fired=true;
        }

        internal void Screen(Vector3 shelter,Vector3 peek,Vector3 mark)
        {
            Debug.Log(FormattableString.Invariant($"BORE_SCREEN mission={log.mission} id={id} eye={Eye:F2} mark={mark:F2} range={Vector3.Distance(Eye,mark):F2} retreat={shelter:F2} peek={peek:F2}"));
        }

        internal void Withdraw(WithdrawalRoute route,Vector3 goal,Vector3 peek,Vector3 mark)
        {
            Debug.Log(FormattableString.Invariant($"BORE_WITHDRAW mission={log.mission} id={id} route={route} hp={actor.CurrentHealth:F1} eye={Eye:F2} mark={mark:F2} goal={goal:F2} peek={peek:F2}"));
        }

        internal void Deployment(Vector3 goal,float stops,float ready)
        {
            Debug.Log(FormattableString.Invariant($"BORE_DEPLOY mission={log.mission} id={id} from={actor.transform.position:F2} to={goal:F2} at={Time.time:F3} stopBy={stops:F3} ready={ready:F3}"));
        }

        internal void Step(Vector3 goal)
        {
            ++log.steps;
            Debug.Log(FormattableString.Invariant($"BORE_STEP mission={log.mission} id={id} from={actor.transform.position:F2} to={goal:F2}"));
        }

        internal void Tick()
        {
            if(!actor || missing)return;
            if(actor.CurrentHealth<lastHealth)++log.hurtCount;
            lastHealth=actor.CurrentHealth;
            motion.Tick(actor,player ? player.PlayerCamera : null);
            if(fired)Resolve();
            bool live=actor.isActiveAndEnabled && actor.State!=EnemyState.Dead;
            if(charging && (!live || !actor.IsWindingUp || actor.WarningSequenceForProbe!=sequence))
                Cancel(live ? "reset":"retired");
            // Keep health, motion and any unexpected gun event under audit.
            // A K-12 has no resting bore to sample between rushes.
            if(actor.Archetype==DroneRole.Ram && !actor.IsWindingUp)return;
            if(!live || !actor.HasLineOfSight || !Ready())return;
            var target=actor.AimPoint;
            var s=Measure(pose.ChargingMuzzle,target);
            ++seen; ++log.samples;
            float range=Vector3.Distance(Eye,target);
            nearest=Mathf.Min(nearest,range);
            farthest=Mathf.Max(farthest,range);
            weaponRange=actor.TuningForProbe.WeaponRange;
            if(range>weaponRange)++farSamples;
            else if(s.blocked)++blockedInRange;
            if(SentinelTactics.AcrossDecks(actor.transform.position,target) && ++crossSeen==1)
                Debug.Log(FormattableString.Invariant($"BORE_DECK mission={log.mission} id={id} eye={Eye:F2} observed={target:F2} range={range:F2} limit={weaponRange:F2} covered={s.blocked}"));
            if(s.blocked)++blockedSight;
            if(Mathf.Abs(s.demand)>27.25f)++steepSight;
            maxSlope=Mathf.Max(maxSlope,Mathf.Abs(s.demand));
            if(!actor.IsWindingUp)return;
            if(!charging)
            {
                charging=true;
                sequence=actor.WarningSequenceForProbe;
                ++notices; ++log.alerts;
                began=Time.time;
                firstVisible=firstLock=-1;
                cue=offscreen=gap=drift=demand=maxAxis=maxYaw=0;
                crossed=pitchClip=badLane=locked=false;
            }
            if(actor.TryGetFireWarning(player.PlayerCamera,out var warning))
            {
                ++log.frameCues;
                if(firstVisible<0f)firstVisible=Time.time;
                cue+=Time.deltaTime;
                if(warning.Offscreen)offscreen+=Time.deltaTime;
            }
            else
            {
                if(gap<=0)
                {
                    var source=pose.ChargingMuzzle.position;
                    var dir=target-source;
                    string first=Physics.Raycast(source,dir.normalized,out var h,weaponRange,Mask,Ignore)?
                        h.collider.name.Replace(' ','_'):"none";
                    Debug.Log(FormattableString.Invariant($"BORE_GAP mission={log.mission} id={id} seq={sequence} now={Time.time:F3} fixedAim={actor.AttackWindup01:F3} mark={dir.magnitude:F3} first={first} range={h.distance:F3} cover={s.blocked} housing={s.shoulder} lens={s.lens} yaw={s.yaw:F1} pitch={s.demand:F1} state={actor.State}"));
                }
                gap+=Time.deltaTime;
            }
            if(actor.TuningForProbe.WindupSeconds*(1f-actor.AttackWindup01)<=.20f)
            {
                if(!locked) { firstLock=Time.time; fixedPoint=target; locked=true; }
                drift=Mathf.Max(drift,Vector3.Distance(fixedPoint,target));
            }
            if(!crossed && SentinelTactics.AcrossDecks(actor.transform.position,target))
            { crossed=true; ++log.crossAlerts; }
            if(!pitchClip && s.Limited) {pitchClip=true; ++log.clippedAlerts;}
            if(!badLane && s.blocked) {badLane=true; ++log.hiddenAlerts;}
            demand=Mathf.Max(demand,Mathf.Abs(s.demand));
            maxAxis=Mathf.Max(maxAxis,s.error);
            maxYaw=Mathf.Max(maxYaw,Mathf.Abs(s.bodyYaw));
            previous=s;
        }

        private void Cancel(string reason)
        {
            charging=false;
            ++log.cancelled;
            Debug.Log(FormattableString.Invariant($"BORE_CANCEL mission={log.mission} id={id} seq={sequence} reason={reason} cue={cue:F3} gap={gap:F3} cross={crossed} maxPitch={demand:F2} maxBodyYaw={maxYaw:F2} maxError={maxAxis:F2} limited={pitchClip} blocked={badLane} locked={locked}"));
        }

        private void Resolve()
        {
            fired=false;
            ++log.shots;
            if(direct)++log.hits;
            bool cross=SentinelTactics.AcrossDecks(actor.transform.position,aim);
            if(cross)++log.crossShots;
            if(pre.Limited)++log.saturated;
            if(pre.error>3f)++log.outside;
            if(pre.blocked)++log.blocked;
            if(direct && pre.blocked)++log.hiddenHits;
            if(direct && pre.bore!=First.Player)++log.missedBarrel;
            bool exchanged=pose.Muzzle!=barrel;
            bool originCover=Physics.Linecast(actor.LastShotOrigin,endPoint,out var screen,Mask,Ignore) &&
                screen.collider.GetComponentInParent<PlayerController>()!=player;
            string surface=originCover ? screen.collider.name.Replace(' ','_') : "clear";
            if(exchanged)++log.wrongSocket;
            var final=Measure(barrel,aim);
            float postAngle=Vector3.Angle(barrel.TransformDirection(axes[barrel]),endPoint-barrel.position);
            float age=charging?Time.time-began:0f;
            float shown=charging && firstVisible>=0 ? Time.time-firstVisible : 0f;
            float fixedAge=charging && locked?Time.time-firstLock:0f;
            float shift=charging && locked?Mathf.Max(drift,Vector3.Distance(fixedPoint,aim)):0f;
            log.worst=Mathf.Max(log.worst,pre.error);
            log.biggestShift=Mathf.Max(log.biggestShift,shift);
            if(!charging || shown+.02f<actor.TuningForProbe.WindupSeconds || cue+.02f<actor.TuningForProbe.WindupSeconds)
                ++log.early;
            Debug.Log(FormattableString.Invariant($"BORE_SHOT mission={log.mission} id={id} seq={sequence} type={actor.Type} barrel={barrel.name} eyeHit={direct} damaged={actor.DamageEventsForProbe>impactCount} cross={cross} age={age:F3} required={actor.TuningForProbe.WindupSeconds:F3} cue={cue:F3} shown={shown:F3} offscreen={offscreen:F3} gap={gap:F3} lock={fixedAge:F3} shiftMm={shift*1000:F2} bodyYaw={pre.bodyYaw:F2} mountYaw={pre.yaw:F2} pitch={pre.demand:F2} actual={pre.servo:F2} limited={pre.Limited} lastError={previous.error:F2} preError={pre.error:F2} postError={postAngle:F2} eyeCover={pre.lens} shoulder={pre.shoulder} inside={pre.inside} lane={pre.centre} bore={pre.bore} blocked={pre.blocked} postBlocked={final.blocked} tracer={surface} swapped={exchanged}"));
            charging=false;
        }

        internal void Report()
        {
            if(charging)Cancel("ended");
            motion.Report(log.mission,id);
            if(seen>0) Debug.Log(FormattableString.Invariant($"BORE_RANGE mission={log.mission} id={id} min={nearest:F2} max={farthest:F2} limit={weaponRange:F2} beyond={farSamples} within={seen-farSamples} coveredWithin={blockedInRange}"));
            Debug.Log(FormattableString.Invariant($"BORE_ACTOR mission={log.mission} id={id} samples={seen} cross={crossSeen} steep={steepSight} peakDemand={maxSlope:F2} covered={blockedSight} warnings={notices}"));
        }
    }
}
#endif
