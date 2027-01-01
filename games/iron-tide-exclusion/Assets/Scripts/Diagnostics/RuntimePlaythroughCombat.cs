#if TIDE_QA
using UnityEngine;

public sealed partial class RuntimePlaythrough
{
    private Component contact;
    private string contactName="-";
    private Vector3 point, memory, evade, throwAim;
    private float seenUntil, evadeUntil, reaction, pulseAfter, nextGear;
    private bool seen, switching;
    private int desiredSlot;
    private bool hardware;
    private bool deployField,attempted;
    private int placements,fieldHits,attempts;
    private float fieldRetry;
    private string FieldStatus()
    {
        var field=player.Projector;
        return $"attempts={attempts} placed={field.Placements} k4bursts={field.Bursts} k4hits={field.Strikes} k4kills={field.Eliminations}";
    }
    private void ObserveField()
    {
        var field=player.Projector;
        if(!attempted && placements==field.Placements && fieldHits==field.Strikes)return;
        placements=field.Placements;fieldHits=field.Strikes;
        attempted=false;
        Debug.Log($"BATTLE_PROJECTOR t={Now:F2} pos={Feet:F2} outlet={field.Outlet:F2} reason={field.Rejection} "+FieldStatus());
    }

    // A separate operator policy for live K4 verification. Choose a close,
    // visible threat, look at it and press the usual key. Rejected sites
    // are reported by the actual equipment, never previewed by the bot.
    private bool RequestField(ref Vector3 wish,ref Vector3 look,ref OperatorAction command)
    {
        var field=player.Projector;
        if(field.Placements>0)
        {
            if(Now-field.LastPlacementTime>=.56f)return false;
            task="cover";
            return true;
        }
        if(Now<fieldRetry || contact is not EnemyAI || !player.Grounded || gun.DeviceBusy ||
           kit.Busy || Now<evadeUntil)return false;
        float range=Flat(point-Feet).magnitude;
        if(range<3.1f || range>9.5f)return false;
        wish=Vector3.zero;
        task="deploy";
        if(handling && Now<noticeAt)
        {
            look=Eye.transform.position+Eye.transform.forward*5f;
            return true;
        }
        look=point;
        if(Now>=reaction && Vector3.Angle(Flat(point-Feet),player.transform.forward)<6f)
        {
            command=OperatorAction.Deploy;
            fieldRetry=Now+1.35f;attempted=true;++attempts;
        }
        return true;
    }
    private readonly float[] priorHardware=new float[3];
    private int priorHits,priorKills,hardwareHits,hardwareKills,finishedParts;

    // Optional observation only. Keep the health read out of target
    // selection, weapon timing, aim and all movement decisions.
    private float HardwareHealth(int index)
    {
        if(mission.Cooling && index<2 && mission.Cooling.Sentry(index) is CryoSentry head)return head.Health;
        if(mission.Warden && mission.Warden.Tank(index) is LiftTank tank)return tank.Health;
        return -1f;
    }
    private void ObserveHardware()
    {
        priorHits=gun.Hits;
        priorKills=mission.DisabledEnemies;
        for(int i=0;i<priorHardware.Length;i++)priorHardware[i]=HardwareHealth(i);
    }
    private bool VerifyHardware()
    {
        // A moving plate can cross the bore on the very frame a trigger
        // is released. The selected contact is not evidence of a hit.
        bool stopped=false;
        for(int i=0;i<priorHardware.Length;i++)
        {
            float remaining=HardwareHealth(i);
            if(priorHardware[i]<=0 || remaining<0 || remaining>=priorHardware[i])continue;
            if(stopped){Finish(false,"crossed_second_part");return false;}
            stopped=true;
            ++hardwareHits;
            bool terminal=remaining<=0 && (!MissionSession.AtDock || i==2);
            bool marker=gun.Hits==priorHits+1 && gun.LastHitTime==Time.time;
            bool kill=gun.LastKillTime==Time.time;
            Debug.Log($"BATTLE_HARDWARE t={Now:F2} selected={contactName} part={i} before={priorHardware[i]:F1} after={remaining:F1} marker={marker} kill={kill}");
            if(!marker || (terminal || mission.DisabledEnemies>priorKills)!=kill)
            {
                Finish(false,"hardware_feedback");
                return false;
            }
            if(terminal)++hardwareKills;
            if(remaining<=0)finishedParts|=1<<i;
        }
        return true;
    }

    private static bool Same(Component target, Collider hit)
    {
        if(!hit)return false;
        return target switch
        {
            EnemyAI actor=>hit.GetComponentInParent<EnemyAI>()==actor,
            CryoSentry turret=>hit.GetComponentInParent<CryoSentry>()==turret,
            LiftTank part=>hit.GetComponentInParent<LiftTank>()==part,
            _=>false
        };
    }
    private bool Visible(Component target,Vector3 at)
    {
        var view=View;
        Vector3 screen=view.WorldToViewportPoint(at);
        if(screen.z<=view.nearClipPlane || screen.x<0 || screen.x>1 || screen.y<0 || screen.y>1)return false;
        Vector3 vector=at-Eye.transform.position;
        bool eyeClear=ShotTrace.Cast(new Ray(Eye.transform.position,vector),vector.magnitude+.2f,out var hit) &&
                      Same(target,hit.collider);
        if(view==Eye)return eyeClear;
        // A corner may hide a target from just one end of the camera arm.
        // Use both tests only at the profile's normal perception cadence.
        var line=at-view.transform.position;
        bool displayed=ShotTrace.Cast(new Ray(view.transform.position,line),line.magnitude+.2f,out var visible) &&
                       Same(target,visible.collider);
        if(displayed && !eyeClear)hiddenAtEye=true;
        if(eyeClear && !displayed)hiddenAtLens=true;
        return displayed && eyeClear;
    }
    private static Vector3 ActorAim(EnemyAI actor,out Vector3 upper)
    {
        if(actor.IsMantle || actor.Archetype==DroneRole.Ram)
        {
            upper=actor.EyeCluster;
            return actor.BodyPoint;
        }
        if(actor.IsCinder)
        {
            upper=actor.EyeCluster;
            return actor.BodyPoint+Vector3.up*.06f;
        }
        var middle=actor.transform.position+Vector3.up*.12f;
        upper=middle+Vector3.up*.28f;
        return middle;
    }
    private void Scan()
    {
        if(human && !SampleView())return;
        if(shoulderRun)hiddenAtEye=hiddenAtLens=false;
        Component chosen=null;
        Vector3 aim=default, alert=default;
        float best=float.MaxValue, closest=float.MaxValue;
        bool danger=EnemyAI.IncomingMortar(player);
        bool special=danger;
        Vector3 threat=Eye.transform.forward;
        void Choose(Component target,Vector3 position,float weight)
        {
            float cost=Vector3.Distance(Eye.transform.position,position)+weight-(target==contact?6f:0f);
            if(cost>=best)return;
            best=cost;chosen=target;aim=position;
        }
        void Hear(Vector3 position,float weight)
        {
            float cost=(human?0f:Vector3.Distance(Eye.transform.position,position))+weight;
            if(cost>=closest)return;
            closest=cost;alert=position;
        }
        for(int i=0;i<mission.Encounter.ActorCount;i++)
        {
            var actor=mission.Encounter.ActorAt(i);
            if(!actor || actor.State==EnemyState.Dead || !actor.isActiveAndEnabled)continue;
            Vector3 middle=ActorAim(actor,out var head);
            bool incoming=actor.TryGetFireWarning(View,out var warning);
            bool ability=actor.SkillWarning.Length>0;
            if(handling)ObserveThreat(actor,incoming,warning,ability);
            if(incoming)
            {
                Hear(warning.Source,-24f);
                if(human)danger=true;
                else if(warning.Remaining<(handling?.46f:.30f)){danger=true;threat=warning.Direction;}
            }
            if(ability)
            {
                danger=special=true;
                if(actor.Archetype==DroneRole.Ram && !handling)threat=middle-Feet;
            }
            if(actor.IsPulseRevealed)Hear(middle,0f);
            if(handling && Visible(actor,middle))Choose(actor,middle,incoming?-6f:0f);
            else if(Visible(actor,head))Choose(actor,head,incoming?-6f:0f);
            else if(Visible(actor,middle))Choose(actor,middle,incoming?-6f:0f);
        }
        if(mission.Cooling)
        {
            for(int i=0;i<2;i++)
            {
                var turret=mission.Cooling.Sentry(i);
                if(!turret || !turret.Vulnerable || turret.Disabled || turret.PoweredDown)continue;
                if(turret.IsCharging)
                {
                    Hear(turret.Source,-10f);
                    if(human)danger=special=true;
                    else if(turret.Locked){danger=true;threat=turret.Source-Feet;}
                }
                if(Visible(turret,turret.WeakLeft))Choose(turret,turret.WeakLeft,-3f);
                else if(Visible(turret,turret.WeakRight))Choose(turret,turret.WeakRight,-3f);
                else if(Visible(turret,turret.Source))Choose(turret,turret.Source,0f);
            }
        }
        if(mission.BossActive && mission.Warden.Active)
        {
            var boss=mission.Warden;
            if(human && boss.IsCharging)danger=special=true;
            else if(!human && boss.Locked){danger=true;threat=boss.Focus.position-Feet;}
            if(boss.IsCharging)Hear(boss.Focus.position,-10f);
            for(int i=0;i<3;i++)
            {
                var tank=boss.Tank(i);
                if(!tank || !tank.Vulnerable)continue;
                Vector3 zone=tank.Zone.bounds.center;
                if(Visible(tank,zone))Choose(tank,zone,-1f);
            }
        }
        if(shoulderRun && View!=Eye)
        {
            ++viewScans;
            if(hiddenAtEye)++eyeOcclusions;
            if(hiddenAtLens)++lensOcclusions;
        }
        if(human)RememberView(chosen,aim,closest<float.MaxValue,alert,danger,special);
        else if(handling && chosen)ObserveContact(chosen,aim);
        else if(chosen)
        {
            if(chosen!=contact)reaction=Now+.14f;
            point=aim;memory=aim;seenUntil=Now+.6f;
        }
        else if(handling && closest<float.MaxValue)ObserveBearing(alert);
        else if(closest<float.MaxValue){memory=alert;seenUntil=Now+.5f;}
        seen=Now<seenUntil;
        contact=chosen;
        contactName=contact?contact.name:"-";
        if(!human && RespondToDanger(danger) && Now>=evadeUntil && !inLift)
        {
            evade=Sidestep(handling?Eye.transform.forward:threat);
            if(evade.sqrMagnitude>.1f)++sidesteps;
            evadeUntil=Now+.52f;
        }
    }

    private bool CanUse(int slot)=>gun.RoundsIn(slot)>0 || gun.ReserveIn(slot)>0;
    private int PickSlot(float range)
    {
        if(switching && desiredSlot==gun.CurrentSlot && !gun.Drawing)switching=false;
        if(switching)return desiredSlot;
        if(hardware && (contact is CryoSentry or LiftTank) && CanUse(2))return 2;
        if(!CanUse(0))return CanUse(1) && (range<14f || !CanUse(2))?1:2;
        if(contact is not EnemyAI)return 0;
        if(range<7f && CanUse(1) && (shots[1]==0 || gun.CurrentSlot==1))return 1;
        if(!hardware && range>10f && shots[2]==0 && shots[0]>=2 && CanUse(2))return 2;
        return 0;
    }
    private void Act(ref Vector3 wish,ref Vector3 look,ref OperatorAction command)
    {
        if(inLift)return;
        if(human){PlayBySight(ref wish,ref look,ref command);return;}
        bool dodge=Now<evadeUntil && evade.sqrMagnitude>.1f;
        if(seen)look=memory;
        if(contact)
        {
            task="engage";
            wish=Vector3.zero;
            look=handling?TrackPoint():point;
        }
        if(dodge){wish=evade;task="evade";}
        if(deployField && RequestField(ref wish,ref look,ref command))return;
        if(kit.Busy)
        {
            if(kit.Action==TacticalAction.Throw && !kit.Committed)look=throwAim;
            return;
        }
        if(handling && contact && Now<noticeAt)
        {
            look=Eye.transform.position+Eye.transform.forward*5f;
            return;
        }
        if(gun.Drawing || gun.Reloading)return;
        if(gun.PulseCooldownRemaining<=0f && Now>=pulseAfter && !gun.Charging)
        {
            command|=OperatorAction.Pulse;
            pulseAfter=Now+.3f;
        }
        if(kit.Thrown==0 && kit.Selected!=PodMode.Arc && Now>=nextGear)
        {
            command|=OperatorAction.CycleGear;nextGear=Now+.15f;
        }
        float range=contact?Vector3.Distance(Eye.transform.position,point):99f;
        if(contact is EnemyAI && range<1.7f && !gun.Charging && Now>=reaction)
        {
            command|=OperatorAction.Knife;return;
        }
        if(!contact && !gun.Charging)
        {
            if(gun.ReserveAmmo>0 && gun.MagazineAmmo<gun.MagazineSize &&
                (reloads==0 || gun.MagazineAmmo<=gun.MagazineSize/2))
                command|=OperatorAction.Reload;
            return;
        }
        if(contact is EnemyAI && !gun.Charging && kit.Selected==PodMode.Arc && kit.Count>0 &&
           range>3f && range<14f && kit.Thrown==0)
        {
            var aim=point-Vector3.up*Mathf.Clamp(1.5f+.14f*range-.038f*range*range,-2.6f,1.7f);
            look=aim;
            if(Now>=reaction && ViewError(aim)<4f)
            {
                throwAim=aim;command|=OperatorAction.Throw;
                if(handling)followArcAt=Now+TacticalKit.PodRelease+range/14.5f+.18f;
            }
            return;
        }
        if(!gun.Charging)
        {
            int slot=PickSlot(range);
            if(slot!=gun.CurrentSlot)
            {
                switching=true;desiredSlot=slot;
                command|=slot==1?OperatorAction.Secondary:slot==2?OperatorAction.Magnetic:OperatorAction.Primary;
                return;
            }
            if(gun.MagazineAmmo==0){command|=OperatorAction.Reload;return;}
        }
        if(!contact)return;
        if(!dodge && range>4f)command|=OperatorAction.Aim;
        if(Now<reaction || Now<followArcAt)return;
        var sight=OperatorCamera.SightRay(player,gun.Profile.reach);
        bool centered=handling?(View!=Eye?ViewError(look):Vector3.Angle(sight.direction,look-sight.origin))<2.2f:
            ShotTrace.Cast(sight,gun.Profile.reach,out var hit) && Same(contact,hit.collider);
        if(!centered)return;
        float release=hardware && (contact is CryoSentry or LiftTank)?.98f:
            contact is EnemyAI a && a.Type==EnemyType.Guardian?.92f:.56f;
        if(!gun.IsMagnetic || gun.ChargeProgress<release)
            command|=OperatorAction.Fire;
    }
}
#endif
