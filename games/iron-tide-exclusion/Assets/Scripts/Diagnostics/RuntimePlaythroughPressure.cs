#if TIDE_QA
using System.Collections.Generic;
using UnityEngine;

// Post-decision observer. No samples, including contact or geometry, are
// available to Scan, the navigator, or either trigger and movement policy.
public sealed partial class RuntimePlaythrough
{
    private readonly Dictionary<EnemyAI,PressureActor> roster=new();
    private bool sampling;
    private float observedHp,minHp,hpLost,hpGained,lastMeasure,firstHurt=-1f;
    private int lossSamples;
    private float pressureS,overlapS,zoneS,contestedS,quietZoneS,exposedZoneS;
    private int peakGunners;
    private string segment;
    private float segmentStart,startLost,startGained,startPressure,startZone,startQuiet,startOpposed;
    private int startKills,startShots,startHits,startEnemyShots,startEnemyHits;
    private int gunShots,gunHits,squadBlocked,supportFire;

    internal void SampleVitals()
    {
        if(!sampling || done || !player)return;
        float hp=player.CurrentHealth;
        minHp=Mathf.Min(minHp,hp);
        if(hp<observedHp)
        {
            hpLost+=observedHp-hp;
            ++lossSamples;
            if(firstHurt<0f && mission)firstHurt=Now;
        }
        else hpGained+=hp-observedHp;
        observedHp=hp;
    }

    private void MeasurePressure()
    {
        if(!sampling)
        {
            observedHp=minHp=player.CurrentHealth;
            lastMeasure=Now;
            sampling=true;
            gameObject.AddComponent<RuntimePlaythroughVitals>().Owner=this;
        }
        SampleVitals();
        float dt=Mathf.Max(0f,Now-lastMeasure);
        lastMeasure=Now;
        var encounter=mission.Encounter;
        if(!encounter || !Eye)return;
        for(int i=0;i<encounter.ActorCount;i++)
        {
            var actor=encounter.ActorAt(i);
            if(actor && !roster.ContainsKey(actor))roster.Add(actor,new PressureActor(actor,Now));
        }
        int winding=0;
        bool danger=EnemyAI.IncomingMortar(player);
        gunShots=gunHits=0;
        foreach(var pair in roster)
        {
            var actor=pair.Key;
            var record=pair.Value;
            if(actor)
            {
                record.Observe(actor,player,Eye.transform.position,Now,dt);
                if(!record.dead && actor.isActiveAndEnabled)
                {
                    if(actor.IsWindingUp)++winding;
                    if(actor.SkillWarning.Length>0)danger=true;
                }
            }
            gunShots+=record.shots;
            gunHits+=record.hits;
        }
        peakGunners=Mathf.Max(peakGunners,winding);
        if(winding>1)overlapS+=dt;
        if(winding>0 || danger)pressureS+=dt;
        squadBlocked=encounter.BlockedShots;
        supportFire=encounter.SupportShots;
        if(MissionSession.Mode==ArenaMode.Control && mission.InZone)
        {
            zoneS+=dt;
            if(mission.Contested)contestedS+=dt;
            if(winding>0 || danger)exposedZoneS+=dt;
            else if(!mission.Contested)quietZoneS+=dt;
        }

        string current=MissionSession.Mode switch
        {
            ArenaMode.Survival=>(mission.Resting?"rest":"wave")+mission.Wave,
            ArenaMode.Control=>"zone"+(mission.ActiveArea+1),
            _=>"sweep"
        };
        bool terminal=MissionDirector.IsGameOver;
        if(segment==null || (segment!=current && !terminal))
        {
            if(segment!=null)LogSegment();
            segment=current;
            segmentStart=Now;
            startLost=hpLost;startGained=hpGained;startPressure=pressureS;
            startZone=zoneS;startQuiet=quietZoneS;startOpposed=contestedS;
            startKills=mission.DisabledEnemies;startShots=gun.Shots;startHits=gun.Hits;
            startEnemyShots=gunShots;startEnemyHits=gunHits;
        }
    }

    private void LogSegment()
    {
        if(!mission || !gun || segment==null)return;
        Debug.Log($"BATTLE_STAGE id={segment} start={segmentStart:F2} end={lastMeasure:F2} duration={lastMeasure-segmentStart:F2}"+
            $" hp={observedHp:F1} loss={hpLost-startLost:F1} restored={hpGained-startGained:F1} kills={mission.DisabledEnemies-startKills}"+
            $" shots={gun.Shots-startShots} hits={gun.Hits-startHits} enemyShots={gunShots-startEnemyShots} enemyContacts={gunHits-startEnemyHits}"+
            $" pressureS={pressureS-startPressure:F2} zoneS={zoneS-startZone:F2} contestedS={contestedS-startOpposed:F2} quietZoneS={quietZoneS-startQuiet:F2}");
    }

    private void ReportPressure()
    {
        if(!sampling)return;
        LogSegment();
        int gunners=0,saw=0,ranged=0,confirmed=0,warned=0,fired=0,gone=0,silent=0,preempted=0;
        int tells=0,paid=0,skills=0,skillHits=0,interrupts=0,longWaits=0;
        float applied=0f,wait=0f;
        foreach(var row in roster.Values)
        {
            row.Report();
            skills+=row.skillCues;skillHits+=row.skillHits;interrupts+=row.interrupts;
            tells+=row.warnings;
            paid+=row.paid;
            applied+=row.applied;
            if(!row.gunner)continue;
            ++gunners;
            if(row.saw>=0f)++saw;
            if(row.range>=0f)++ranged;
            if(row.confirmed>=0f)++confirmed;
            if(row.warnings>0)++warned;
            if(row.shots>0)++fired;
            if(row.dead)
            {
                ++gone;
                if(row.shots==0)++silent;
                if(row.warnings==0 && row.skillCues==0)++preempted;
            }
            if(row.longestWait>=2.5f)++longWaits;
            wait=Mathf.Max(wait,row.longestWait);
        }
        Debug.Log($"BATTLE_METRICS {Header} actors={roster.Count} gunners={gunners} saw={saw} ranged={ranged} confirmed={confirmed}"+
            $" warned={warned} fired={fired} deadGunners={gone} deadNoShot={silent} deadNoCue={preempted}"+
            $" warnings={tells} shots={gunShots} misses={gunShots-gunHits} contacts={gunHits} unpaid={gunHits-paid} gunDamage={applied:F1}"+
            $" squadBlocked={squadBlocked} support={supportFire} skillCues={skills} skillHits={skillHits} interrupts={interrupts}"+
            $" peakGunners={peakGunners} pressureS={pressureS:F2} overlapS={overlapS:F2} longWaits={longWaits} longestWaitS={wait:F2}"+
            $" hpMin={minHp:F1} loss={hpLost:F1} restored={hpGained:F1} lossSamples={lossSamples} firstHurt={firstHurt:F2}"+
            $" zoneS={zoneS:F2} contestedS={contestedS:F2} quietZoneS={quietZoneS:F2} exposedZoneS={exposedZoneS:F2}");
        if(human)Debug.Log($"BATTLE_HUMAN trial={trial} reactions={windows} intended={attemptedDodges} skipped={lostWindows} executed={sidesteps} bursts={triggerBursts}");
    }

    private sealed class PressureActor
    {
        private readonly string id;
        private readonly EnemyType type;
        private readonly DroneRole role;
        private readonly bool elite;
        private readonly float born;
        private readonly SentinelTuning tuning;
        private readonly ISentinelBore mount;
        internal readonly bool gunner;
        internal bool dead;
        internal int shots,hits,paid,warnings,skillCues,skillHits,interrupts;
        internal float applied,longestWait;
        internal float saw=-1f,range=-1f,confirmed=-1f;
        private float firstTell=-1f,firstShot=-1f,firstSkill=-1f,death=-1f,firstHurt=-1f;
        private float visibleS,confirmedS,windupS,movingS,suppressedS,waiting;
        private float staleS,noMountS,pitchYawS,blockedS,openS;
        private Vector3 atWait;

        internal PressureActor(EnemyAI actor,float now)
        {
            id=actor.name;
            born=now;
            type=actor.Type;
            role=actor.Archetype;
            elite=actor.IsElite;
            tuning=actor.TuningForProbe;
            gunner=role!=DroneRole.Ram && (type==EnemyType.Scout || type==EnemyType.Guardian);
            if(gunner)mount=actor.GetComponent<SentinelPose>();
        }

        internal void Observe(EnemyAI actor,PlayerController target,Vector3 playerEye,float now,float dt)
        {
            // A launched shell can still land after its source was destroyed.
            skillHits=actor.SkillImpacts;
            if(dead)return;
            hits=actor.PlayerImpactsForProbe;
            int fired=hits+actor.MissedShotsForProbe;
            if(fired!=shots)waiting=0f;
            shots=fired;
            warnings=actor.WarningSequenceForProbe;
            paid=actor.DamageEventsForProbe;
            applied=actor.DamageForProbe;
            skillCues=actor.SkillWarnings;interrupts=actor.SkillInterrupts;
            if(warnings>0 && firstTell<0)firstTell=now;
            if(shots>0 && firstShot<0)firstShot=now;
            if(skillCues>0 && firstSkill<0)firstSkill=now;
            if(actor.CurrentHealth<tuning.Health && firstHurt<0)firstHurt=now;
            if(actor.State==EnemyState.Dead){death=now;dead=true;return;}
            if(!actor.isActiveAndEnabled){waiting=0f;return;}
            if(actor.ArcSuppressed)suppressedS+=dt;
            if(actor.IsRepositioning)movingS+=dt;
            if(actor.IsWindingUp)windupS+=dt;
            if(!actor.HasLineOfSight){waiting=0f;return;}
            visibleS+=dt;
            if(saw<0f)saw=now;
            var eye=actor.transform.position+Vector3.up*EnemyAI.EyeOffset;
            if(!gunner || (playerEye-eye).sqrMagnitude>tuning.WeaponRange*tuning.WeaponRange){waiting=0f;return;}
            if(range<0f)range=now;
            if(actor.State!=EnemyState.Combat || actor.Alert01<1f){waiting=0f;return;}
            if(confirmed<0f)confirmed=now;
            confirmedS+=dt;
            if(actor.IsWindingUp || actor.IsRepositioning || actor.ArcSuppressed || actor.ShelteredForProbe ||
               actor.Skill!=DronePhase.Idle){waiting=0f;return;}
            waiting+=dt;
            if(waiting>longestWait){longestWait=waiting;atWait=actor.transform.position;}
            // A contemporaneous line check, not an explanation of an earlier
            // decision. Cooldown, flinch and squad scheduling may still apply.
            var forward=actor.transform.forward;
            if(!SentinelVision.TryObserve(eye,forward,playerEye,Mathf.Min(tuning.SightRange,tuning.WeaponRange),target,out var mark))
                staleS+=dt;
            else if(mount==null || !mount.TryGetChargingBore(out var bore))noMountS+=dt;
            else if(!bore.WithinTravel(forward,mark))pitchYawS+=dt;
            else if(!bore.Clear(eye,mark,target))blockedS+=dt;
            else openS+=dt;
        }

        internal void Report()
        {
            Debug.Log($"BATTLE_AI id={id} type={type} role={role} elite={elite} gunner={gunner} maxHp={tuning.Health:F1} damage={tuning.Damage:F2}"+
                $" react={tuning.ReactionSeconds:F3} tell={tuning.WindupSeconds:F3} interval={tuning.ShotInterval:F3}"+
                $" spawn={born:F2} saw={saw:F2} range={range:F2} confirmed={confirmed:F2} hurt={firstHurt:F2} warned={firstTell:F2} fired={firstShot:F2} skill={firstSkill:F2} death={death:F2}"+
                $" warnings={warnings} shots={shots} contacts={hits} paid={paid} gunDamage={applied:F1} skillCues={skillCues} skillHits={skillHits} interrupted={interrupts}"+
                $" visibleS={visibleS:F2} confirmedS={confirmedS:F2} windupS={windupS:F2} maneuverS={movingS:F2} arcS={suppressedS:F2}"+
                $" staleS={staleS:F2} noMountS={noMountS:F2} limitS={pitchYawS:F2} blockedS={blockedS:F2} openS={openS:F2} longestWaitS={longestWait:F2} waitPos={atWait:F2}");
        }
    }
}
#endif
