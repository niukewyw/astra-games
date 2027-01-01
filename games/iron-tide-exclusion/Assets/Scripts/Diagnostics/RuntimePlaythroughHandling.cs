#if TIDE_QA
using System.Collections.Generic;
using UnityEngine;

// A deliberately less accurate control condition. Constants define an
// input stress test, not measured human reaction or skill distributions.
public sealed partial class RuntimePlaythrough
{
    private bool handling;
    private float nextSample, noticeAt, nextCue, dodgeAt=-1f, followArcAt;
    private float taken;
    private int wounds, sidesteps;
    private readonly HashSet<(EnemyAI actor,int sequence)> notices=new();
    private readonly HashSet<EnemyAI> signalled=new();
    private int offscreen, ramSignals, markSignals, lastArc;
    private Vector3 lastCue;
    private const float TrackStep=.125f;
    private const float TurnRate=170f;
    private const float Notice=.17f;
    private const float Trigger=.34f;
    private const float DodgeDelay=.25f;

    private void ObserveThreat(EnemyAI actor,bool incoming,SentinelFireWarning warning,bool ability)
    {
        if(incoming && notices.Add((actor,warning.Sequence)))
        {
            if(warning.Offscreen)++offscreen;
            Debug.Log($"BATTLE_WARNING t={Now:F2} source={actor.name} role={actor.Archetype} offscreen={warning.Offscreen} remaining={warning.Remaining:F2}");
        }
        if(!ability){signalled.Remove(actor);return;}
        if(!signalled.Add(actor))return;
        if(actor.Archetype==DroneRole.Ram)++ramSignals;
        if(actor.Archetype==DroneRole.Mortar)++markSignals;
        Debug.Log($"BATTLE_ABILITY t={Now:F2} source={actor.name} role={actor.Archetype}");
    }

    private void ObserveContact(Component target,Vector3 aim)
    {
        if(target!=contact)
        {
            noticeAt=Now+Notice;
            reaction=Now+Trigger;
            nextSample=0f;
        }
        if(Now>=nextSample)
        {
            point=aim;
            nextSample=Now+TrackStep;
        }
        memory=point;
        seenUntil=Now+.60f;
    }
    private void ObserveBearing(Vector3 source)
    {
        // Offscreen warnings and scan pips supply a bearing only. Never
        // send a hidden actor's position to the route planner in this run.
        if(Now>=nextCue)
        {
            var bearing=Flat(source-Eye.transform.position);
            float angle=Mathf.Atan2(bearing.x,bearing.z)*Mathf.Rad2Deg;
            float heading=Mathf.Round(angle/22.5f)*22.5f;
            lastCue=Quaternion.Euler(0f,heading,0f)*Vector3.forward;
            nextCue=Now+.25f;
        }
        memory=Eye.transform.position+lastCue*8f;
        seenUntil=Now+.4f;
    }
    private bool RespondToDanger(bool active)
    {
        if(!handling)return active;
        if(!active){dodgeAt=-1f;return false;}
        if(dodgeAt<0)dodgeAt=Now+DodgeDelay;
        return Now>=dodgeAt;
    }
    private Vector3 TrackPoint()
    {
        var eye=View.transform;
        Vector3 delta=point-eye.position;
        // Independent, smooth errors use simulation time only. Firing uses
        // this estimate even if the real centre ray will miss the target.
        float h=1.05f*Mathf.Sin(Now*4.13f)+.38f*Mathf.Sin(Now*11.9f);
        float v=.68f*Mathf.Sin(Now*5.6f+.8f)+.24f*Mathf.Sin(Now*13.5f);
        return eye.position+Quaternion.AngleAxis(h,Vector3.up)*
            Quaternion.AngleAxis(v,eye.right)*delta;
    }

    private float ViewError(Vector3 at)
    {
        var lens=View.transform;
        return Vector3.Angle(lens.forward,at-lens.position);
    }

    // Optional third-person acceptance pass. Buttons are sent through the
    // same input frame as movement and fire, never directly to the camera.
    private bool shoulderRun,alternateShoulder,lastLeft,tracked;
    private bool hiddenAtEye,hiddenAtLens,wasThird,wasBlocked;
    private int viewScans,eyeOcclusions,lensOcclusions;
    private int swapPresses,swaps,viewFrame,leftFrames,rightFrames,lostViewFrames;
    private int obstructions,fallbacks,resumes,thirdShots,thirdHits,eyeShots,eyeHits,viewHits;
    private int trackedShots;
    private float nextSwap=2.4f,thirdTime,eyeTime,tightTime,totalError,peakError;
    private Vector3 aimSample;
    private float LensOffset=>Vector3.Dot(View.transform.position-Eye.transform.position,player.transform.right);
    private string LensName=>View==Eye?"eyes":LensOffset<0f?"left":"right";

    private void ReadShoulder(Vector3 at,ref Vector2 look,ref OperatorAction command)
    {
        if(frames==1 && !OperatorCamera.Requested)command|=OperatorAction.ToggleView;
        else if(alternateShoulder && Now>=nextSwap && OperatorCamera.Requested)
        {
            command|=OperatorAction.SwapShoulder;
            ++swapPresses;
            nextSwap=Now+4.5f;
        }
        // Waypoints and bearings are headings, not objects at a known depth.
        // Never turn an off-screen cue or a delayed notice into a live aim.
        tracked=!inLift && contact && (!handling || Now>=noticeAt);
        aimSample=at;
        bool throwing=kit.Action==TacticalAction.Throw && !kit.Committed;
        if(View==Eye || !(tracked || throwing || task=="button" || task=="board"))return;
        var eye=Eye.transform.position;
        var lens=View.transform;
        var inverse=Quaternion.Inverse(Quaternion.Euler(player.Pitch,player.Yaw,0f));
        var arm=inverse*(lens.position-eye);
        var axis=inverse*lens.forward;
        if(!ReticleRotation(at-eye,arm,axis,out var orientation))return;
        look=new Vector2(Mathf.DeltaAngle(player.Yaw,orientation.x),
                        -Mathf.DeltaAngle(player.Pitch,orientation.y));
    }

    // Intersect the actual displayed centre line with the target's sphere
    // about the operator. Rotate that local point by pitch then yaw. This
    // accounts for the measured shortened boom, ADS mark and changing side.
    // In the tiny unreachable cone next to the eye keep the normal eye turn.
    private static bool ReticleRotation(Vector3 target,Vector3 arm,Vector3 axis,out Vector2 angles)
    {
        angles=default;
        float along=Vector3.Dot(arm,axis);
        float discriminant=along*along+target.sqrMagnitude-arm.sqrMagnitude;
        if(discriminant<=0f)return false;
        var local=arm+axis*(Mathf.Sqrt(discriminant)-along);
        float vertical=local.y*local.y+local.z*local.z;
        float depth=vertical-target.y*target.y;
        if(local.z<.05f || depth<=.0001f)return false;
        float pitch=Mathf.Atan2(local.y,local.z)-Mathf.Asin(Mathf.Clamp(target.y/Mathf.Sqrt(vertical),-1f,1f));
        float yaw=Mathf.Atan2(target.x,target.z)-Mathf.Atan2(local.x,Mathf.Sqrt(depth));
        angles=new Vector2(yaw,pitch)*Mathf.Rad2Deg;
        return true;
    }

    // Check only the corridor behind this actual lens. A short arm alone
    // is ambiguous during ADS, when the arm shortens even on open ground.
    private bool RearBlocked(Camera view)
    {
        var eye=Eye.transform.position;
        var arm=view.transform.position-eye;
        var forward=Quaternion.Euler(player.Pitch,player.Yaw,0f)*Vector3.forward;
        float depth=-Vector3.Dot(arm,forward);
        if(depth<.01f)return true;
        float fov=view.fieldOfView;
        float sight=Mathf.InverseLerp(Mathf.Clamp(PlayerController.BaseFov*.85f,56f,79f),
                                     Mathf.Clamp(PlayerController.BaseFov*.587f,39f,56f),fov);
        float desired=-OperatorCamera.Boom(Quaternion.identity,fov,sight,eye.y-Feet.y).z;
        if(depth>=desired-.035f)return false;
        var reach=arm*(desired/depth);
        float radius=OperatorCamera.NearRadius(view.nearClipPlane,fov,view.aspect);
        float length=OperatorCamera.ClearDistance(eye,reach,radius);
        return length<reach.magnitude-.02f ||
            OperatorCamera.ClearCentre(eye,reach.normalized,forward,length,radius)<length-.02f;
    }

    private void MeasureShoulder()
    {
        if(viewFrame==frames)return;
        bool first=viewFrame==0;
        viewFrame=frames;
        bool requested=OperatorCamera.Requested;
        bool left=OperatorCamera.LeftShoulder;
        bool changed=lastLeft!=left;
        if(changed)++swaps;
        if(!requested)++lostViewFrames;
        var view=View;
        bool third=view!=Eye;
        bool blocked=requested && (!third || RearBlocked(view));
        if(blocked && !wasBlocked)++obstructions;
        if(!third && requested && (first || wasThird))++fallbacks;
        if(third && !first && !wasThird)++resumes;
        int fired=gun.Shots-lastShots;
        int hits=gun.Hits-viewHits;
        viewHits=gun.Hits;
        if(third)
        {
            thirdTime+=Time.deltaTime;
            if(blocked)tightTime+=Time.deltaTime;
            thirdShots+=fired;
            thirdHits+=hits;
            if(LensOffset<0f)++leftFrames;
            else ++rightFrames;
            if(fired>0 && tracked)
            {
                float error=ViewError(aimSample);
                totalError+=error*fired;
                peakError=Mathf.Max(peakError,error);
                trackedShots+=fired;
            }
        }
        else
        {
            eyeTime+=Time.deltaTime;
            eyeShots+=fired;
            eyeHits+=hits;
        }
        if(first || changed || third!=wasThird)
            Debug.Log($"BATTLE_VIEW t={Now:F2} stage={task} pos={Feet:F2} lens={LensName} prefLeft={left}"+
                $" swap={changed} blocked={blocked} arm={Vector3.Distance(view.transform.position,Eye.transform.position):F2} ads={gun.Aiming}");
        wasThird=third;
        wasBlocked=blocked;
        lastLeft=left;
    }

    private void ReportShoulder(bool pass)
    {
        Debug.Log($"BATTLE_SHOULDER {Header} thirdS={thirdTime:F2} eyeS={eyeTime:F2} rightFrames={rightFrames} leftFrames={leftFrames}"+
            $" blocked={obstructions} tightS={tightTime:F2} eyeReturns={fallbacks} resumes={resumes} lost={lostViewFrames}"+
            $" swapPresses={swapPresses} swaps={swaps} thirdShots={thirdShots} thirdHits={thirdHits} eyeShots={eyeShots} eyeHits={eyeHits}"+
            $" scans={viewScans} eyeBlocked={eyeOcclusions} lensBlocked={lensOcclusions} aimedShots={trackedShots}"+
            $" meanErrorDeg={totalError/Mathf.Max(1,trackedShots):F3} peakErrorDeg={peakError:F3}");
        if(pass || !player || !Eye || !gun)return;
        float range=gun.Profile.reach;
        var lens=View.ViewportPointToRay(new Vector3(.5f,.5f,0f));
        string FirstHit(Ray ray,float reach)=>ShotTrace.Cast(ray,reach,out var hit)?hit.collider.name:"-";
        float extra=Mathf.Max(0f,Vector3.Dot(Eye.transform.position-lens.origin,lens.direction));
        Debug.Log($"BATTLE_CAMERA stage={task} target={contactName} lens={LensName} eye={Eye.transform.position:F2}"+
            $" camera={View.transform.position:F2} aim={aimSample:F2} errorDeg={ViewError(aimSample):F2}"+
            $" displayHit={FirstHit(lens,range+extra)} sightHit={FirstHit(OperatorCamera.SightRay(player,range),range)}");
    }
}
#endif
