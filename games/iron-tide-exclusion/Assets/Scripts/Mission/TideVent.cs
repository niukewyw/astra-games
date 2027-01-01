using UnityEngine;

/// <summary>The post-alarm jet is dangerous only on its painted footprint.
/// A local pulse gives six safe seconds, followed by a fresh warning.</summary>
[DisallowMultipleComponent]
public sealed class TideVent : MonoBehaviour
{
    private TideVentRig rig;
    private TideManifold manifold;
    private TideProfile profile;
    private float clock,nextHit;
    private AudioSource discharge;
    private bool signalled,firing;
    public float Jet01 {get;private set;}
    public float PausedSeconds {get;private set;}
    public float Pressure {get;private set;}
    public int DamageCount {get;private set;}
    public void Bind(TideProfile tuning,int index)
    {
        profile=tuning;
        rig=gameObject.AddComponent<TideVentRig>();
        rig.Bind(transform);
        manifold=GetComponentInChildren<TideManifold>();
        if(manifold) manifold.Bind();
        clock=profile.cycleSpread*index;
        Animate(0);
    }
    public void Isolate()
    {
        if(discharge) AudioFeedback.Instance?.CutVent(discharge,rig.WarningSource.position);
        discharge=null;
        PausedSeconds=float.PositiveInfinity;
        Animate(0);
        enabled=false;
    }
    public bool Inhibit(Vector3 origin)
    {
        if(!enabled)return false;
        var d=transform.InverseTransformPoint(origin);
        if(Mathf.Abs(d.y)>2.7f || d.x*d.x+d.z*d.z>profile.inhibitRange*profile.inhibitRange || d.z<-.5f) return false;
        if(discharge) AudioFeedback.Instance?.CutVent(discharge,rig.WarningSource.position);
        discharge=null;
        PausedSeconds=profile.inhibitSeconds;
        clock=profile.restSeconds;
        Animate(0);
        return true;
    }
    public static bool Exposed(Vector3 feet) =>
        Mathf.Abs(feet.x)<1.02f && feet.z>=.17f && feet.z<=4.56f && feet.y>=-.23f && feet.y<1.76f;
    private void Animate(float dt)
    {
        float charge=0,fluid=0;
        if(PausedSeconds>0)
            PausedSeconds=Mathf.Max(0,PausedSeconds-dt);
        else
        {
            clock=Mathf.Repeat(clock+dt,profile.Cycle);
            profile.SampleCycle(clock,out charge,out fluid);
        }
        Pressure=charge;
        Jet01=fluid;
        rig.SetCycle(charge,fluid);
        if(manifold) manifold.Sample(charge,fluid,PausedSeconds>0f,dt);
    }
    private void Update()
    {
        if(MissionDirector.IsGameOver || ProductMenuController.IsPaused || Time.deltaTime<=0 || !rig) return;
        Animate(Time.deltaTime);
        var actor=PlayerController.Instance;
        if(!actor) return;
        var local=transform.InverseTransformPoint(actor.transform.position);
        if(Pressure>0 && !signalled && local.sqrMagnitude<91f && Mathf.Abs(local.y)<2.7f)
        {
            AudioFeedback.Instance?.PlayDoorAt(transform.position);
            HUDController.Instance?.Caption("泄压警报",transform.position,1.08f,2);
        }
        signalled=Pressure>0;
        if(Jet01>.18f && !firing && local.sqrMagnitude<361f)
            discharge=AudioFeedback.Instance?.PlayVentAt(rig.WarningSource.position);
        firing=Jet01>.18f;
        if(!firing || Time.time<nextHit || !Exposed(local)) return;
        var amount=profile.jetDamage*(MissionSession.Difficulty=="casual"?.5f:MissionSession.Difficulty=="veteran"?1.24f:1f);
        if(actor.ApplyDamage(new DamageInfo(amount,actor.transform.position+Vector3.up,transform.forward,gameObject)))
        {
            DamageCount++;
            nextHit=Time.time+profile.jetDamageInterval;
            HUDController.Instance?.ShowMessage("高温蒸汽  ·  退至黄线外或按 "+HeliosUI.KeyName(BindingAction.Pulse)+" 停机",2.25f);
        }
    }
}
