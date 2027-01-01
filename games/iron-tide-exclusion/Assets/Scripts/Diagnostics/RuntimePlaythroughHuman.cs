#if TIDE_QA
using System;
using UnityEngine;

// Optional repeatable input policy. Trial changes only local input timing,
// never UnityEngine.Random, actor decisions, the map or character state.
// This is a stress condition, not a fitted model of a particular skill group.
public sealed partial class RuntimePlaythrough
{
    private bool human, metrics, cueActive, dangerActive, dodgePriority;
    private int trial, windows, attemptedDodges, lostWindows, triggerBursts;
    private float phase, nextView, evadeReady, bearingAt, nextBurst, burstEnd;
    private float quietSince, switchAfter, throwAfter, knifeAfter;
    private Vector2 lookVelocity;
    private System.Random perception, response, handlingNoise;

    private bool ReadProfile(string[] args)
    {
        human=Array.IndexOf(args,"-battlehuman")>=0;
        metrics=human || Array.IndexOf(args,"-battlemetrics")>=0;
        int n=Array.IndexOf(args,"-battletrial");
        if(n>=0 && (!human || n+1>=args.Length || !int.TryParse(args[n+1],out trial) ||
                    trial<0 || trial>99999))return false;
        if(!human)return true;
        perception=new System.Random(2609+trial*17);
        response=new System.Random(1861+trial*29);
        handlingNoise=new System.Random(3559+trial*43);
        phase=Roll(handlingNoise,0f,Mathf.PI*2f);
        pulseAfter=Now+Roll(handlingNoise,.65f,1.8f);
        return true;
    }
    private static float Roll(System.Random stream,float low,float high)=>
        Mathf.Lerp(low,high,(float)stream.NextDouble());

    private bool SampleView()
    {
        if(Now<nextView)return false;
        nextView=Now+Roll(perception,.115f,.185f);
        return true;
    }

    // Sampled HUD cues, not the enemy's windup timer, drive the response.
    // A late sidestep can still happen after a shot or a cancelled warning.
    private void RememberView(Component chosen,Vector3 aim,bool cue,Vector3 source,bool danger,bool special)
    {
        if(danger && (!dangerActive || (special && !dodgePriority)))
        {
            ++windows;
            if(dodgeAt<0f && Now>=evadeReady && !inLift &&
               response.NextDouble()<(special?.82:.56))
            {
                dodgeAt=Now+(special?Roll(response,.25f,.48f):Roll(response,.32f,.61f));
                ++attemptedDodges;
            }
            else ++lostWindows;
        }
        dangerActive=danger;
        dodgePriority=special;
        if(chosen)
        {
            cueActive=false;
            quietSince=Now;
            if(chosen!=contact)
            {
                float eccentricity=ViewError(aim);
                noticeAt=Now+Roll(perception,.17f,.30f)+Mathf.Min(eccentricity/360f,.13f);
                reaction=noticeAt+Roll(perception,.15f,.29f);
                nextBurst=burstEnd=0f;
            }
            point=memory=aim;
            seenUntil=Now+.53f;
            return;
        }
        if(!cue)
        {
            cueActive=false;
            return;
        }
        if(!cueActive)
        {
            bearingAt=Now+Roll(perception,.20f,.38f);
            nextCue=0f;
            cueActive=true;
        }
        if(Now>=nextCue)
        {
            Vector3 delta=Flat(source-Eye.transform.position);
            float yaw=Mathf.Atan2(delta.x,delta.z)*Mathf.Rad2Deg;
            lastCue=Quaternion.Euler(0f,Mathf.Round(yaw/45f)*45f,0f)*Vector3.forward;
            nextCue=Now+.37f;
        }
        // No offscreen range or exact coordinates reach the navigator.
        if(Now>=bearingAt)
        {
            memory=Eye.transform.position+lastCue*8f;
            seenUntil=Now+.39f;
        }
    }

    private Vector2 ManualLook(Vector2 remaining)
    {
        float dt=Time.deltaTime;
        if(inLift)
        {
            lookVelocity=Vector2.zero;
            return Vector2.ClampMagnitude(remaining,TurnRate*dt);
        }
        float cap=gun.Aiming?104f:159f;
        var desired=Vector2.ClampMagnitude(remaining*10.8f,cap);
        lookVelocity=Vector2.MoveTowards(lookVelocity,desired,dt*(gun.Aiming?680f:930f));
        return lookVelocity*dt;
    }

    private Vector3 HandEstimate(bool moving)
    {
        var eye=View.transform;
        var delta=point-eye.position;
        float scale=(moving?1.34f:1f)*(gun.Aiming?.83f:1f);
        float h=1.33f*Mathf.Sin(Now*3.89f+phase)+.55f*Mathf.Sin(Now*10.19f-phase);
        float v=.88f*Mathf.Sin(Now*5.1f+phase)+.32f*Mathf.Sin(Now*13.4f);
        return eye.position+Quaternion.AngleAxis(h*scale,Vector3.up)*
            Quaternion.AngleAxis(v*scale,eye.right)*delta;
    }

    private int ManualSlot(float range)
    {
        if(hardware && (contact is CryoSentry or LiftTank) && CanUse(2))return 2;
        if(!CanUse(gun.CurrentSlot))return CanUse(0)?0:CanUse(1)?1:2;
        if(Now<switchAfter)return gun.CurrentSlot;
        if(contact is EnemyAI)
        {
            if(range<(gun.CurrentSlot==1?7f:4.9f) && CanUse(1))return 1;
            if(!hardware && range>(gun.CurrentSlot==2?13.5f:17.5f) && CanUse(2))return 2;
        }
        return CanUse(0)?0:gun.CurrentSlot;
    }

    private void PlayBySight(ref Vector3 wish,ref Vector3 look,ref OperatorAction command)
    {
        if(dodgeAt>=0f && Now>=dodgeAt)
        {
            dodgeAt=-1f;
            evade=Sidestep(Eye.transform.forward);
            if(evade.sqrMagnitude>.1f)++sidesteps;
            evadeUntil=Now+Roll(response,.39f,.63f);
            evadeReady=Now+Roll(response,.94f,1.47f);
        }
        bool dodge=Now<evadeUntil && evade.sqrMagnitude>.1f;
        if(seen)look=memory;
        bool noticed=contact && Now>=noticeAt;
        if(noticed)
        {
            wish=Vector3.zero;
            task="engage";
            look=HandEstimate(dodge);
        }
        else if(contact)look=Eye.transform.position+Eye.transform.forward*5f;
        if(dodge){wish=evade;task="evade";}
        if(kit.Busy)
        {
            if(kit.Action==TacticalAction.Throw && !kit.Committed)look=throwAim;
            return;
        }
        if(contact && !noticed)return;
        if(deployField && RequestField(ref wish,ref look,ref command))return;
        if(gun.Drawing || gun.Reloading)return;
        if(!contact)
        {
            if(gun.Charging)return;
            if(Now>=pulseAfter && gun.PulseCooldownRemaining<=0f)
            {
                command|=OperatorAction.Pulse;
                pulseAfter=Now+Roll(handlingNoise,11f,16f);
                return;
            }
            if(kit.Thrown==0 && kit.Selected!=PodMode.Arc && Now>=nextGear)
            {
                command|=OperatorAction.CycleGear;
                nextGear=Now+.32f;
                return;
            }
            if(Now-quietSince>.52f && gun.ReserveAmmo>0 && gun.MagazineAmmo<=gun.MagazineSize*.56f)
                command|=OperatorAction.Reload;
            return;
        }

        float range=Vector3.Distance(Eye.transform.position,point);
        if(!gun.Charging)
        {
            if(contact is EnemyAI && range<1.65f && Now>=reaction && Now>=knifeAfter &&
               ViewError(look)<23f)
            {
                command|=OperatorAction.Knife;
                knifeAfter=Now+.90f;
                return;
            }
            if(contact is EnemyAI && !dodge && kit.Selected==PodMode.Arc && kit.Count>0 &&
               kit.Thrown==0 && range>4f && range<11f && Now>=throwAfter)
            {
                look-=Vector3.up*Mathf.Clamp(1.4f+.13f*range-.036f*range*range,-2.3f,1.65f);
                if(Now>=reaction && ViewError(look)<5f)
                {
                    throwAim=look;
                    command|=OperatorAction.Throw;
                    throwAfter=Now+1.3f;
                }
                return;
            }
            int slot=ManualSlot(range);
            if(slot!=gun.CurrentSlot)
            {
                command|=slot==1?OperatorAction.Secondary:slot==2?OperatorAction.Magnetic:OperatorAction.Primary;
                switchAfter=Now+1.48f;
                return;
            }
            if(gun.MagazineAmmo==0){command|=OperatorAction.Reload;return;}
        }
        if(!dodge && range>5f)command|=OperatorAction.Aim;
        if(Now<reaction)return;
        float error=ViewError(look);
        if(gun.IsMagnetic)
        {
            float power=hardware && (contact is CryoSentry or LiftTank)?.98f:.84f;
            if((gun.Charging || error<3.6f) && gun.ChargeProgress<power)command|=OperatorAction.Fire;
            return;
        }
        // Burst decisions use only the delayed estimate. Once pressing, do
        // not gate each individual shot on a fresh physics or hitbox query.
        if(Now>=burstEnd)
        {
            if(Now<nextBurst || error>(gun.CurrentSlot==1?7f:3.5f))return;
            ++triggerBursts;
            burstEnd=Now+Roll(handlingNoise,.36f,.70f);
            nextBurst=burstEnd+Roll(handlingNoise,.21f,.42f);
        }
        command|=OperatorAction.Fire;
    }
}
#endif
