using UnityEngine;

public sealed partial class AudioFeedback
{
    private AudioClip compressor,feedValve,endStop,focusLens,detent,arc;
    private AudioSource[] coolant,servo;
    private CryoSentry[] tracking;
    public bool HasColdBank => compressor;
    private void PrepareCooling()
    {
        if(compressor)return;
        compressor=Load("Condensate");
        feedValve=Load("ValveStroke");
        endStop=Load("StopCock");
        focusLens=Load("FocusServo");
        detent=Load("MeterClasp");
        arc=Load("Strobe");
        if(MissionSession.MissionId!=MissionSession.StationId)return;
        coolant=new AudioSource[2];
        servo=new AudioSource[2];
        tracking=new CryoSentry[2];
        for(int i=0;i<2;i++)
        {
            var source=coolant[i]=Source(i==0?"West condenser":"East condenser");
            source.transform.position=new Vector3(i==0?-9:9,2.21f,i==0?23.65f:25.35f);
            source.clip=compressor;
            source.spatialBlend=1;
            source.rolloffMode=AudioRolloffMode.Logarithmic;
            source.minDistance=3.6f;source.maxDistance=32;
            source.dopplerLevel=0;
            source.pitch=i==0?.86f:.95f;
            source.loop=true;
            source.time=i==0?.1f:4.568f;
            source.volume=0;
            source.Play();
        }
    }

    internal void CoolantBed(CryoRecovery room)
    {
        PrepareCooling();
        float gain=(room.Inside?.29f:.031f)*options.ambienceVolume*(1-.47f*blend);
        for(int i=0;i<2;i++)
        {
            var loop=coolant[i];
            bool flow=i==0?room.Feed.Open:room.Drain.Open;
            float level=gain*(room.Online?.66f:flow?1:.74f);
            loop.volume=Mathf.Lerp(loop.volume,level,1-Mathf.Exp(-5*Time.deltaTime));
            loop.pitch=Mathf.MoveTowards(loop.pitch,(i==0?.86f:.95f)+(flow?.104f:0),Time.deltaTime*.091f);
            if(!servo[i] || servo[i].clip!=focusLens)continue;
            var unit=tracking[i];
            if(!unit || unit.Disabled || unit.PoweredDown || !unit.IsCharging || unit.Jammed)
            {
                servo[i].Stop();
                servo[i]=null;
            }
        }
    }
    internal void TurnWheel(Vector3 point,bool supply)
    {
        PrepareCooling();
        One(feedValve,point,.56f,supply?.981f:1.035f,.88f,67);
    }
    internal void ValveStop(Vector3 point,bool supply)
    {
        PrepareCooling();
        One(endStop,point,.56f,supply?1.011f:.947f,.88f,56);
    }
    internal void BreakerClasp(Vector3 point)
    {
        PrepareCooling();
        One(detent,point,.56f,1.02f,.74f,64);
    }
    internal void LockOptic(CryoSentry head)
    {
        PrepareCooling();
        int side=head.transform.position.x<0?0:1;
        tracking[side]=head;
        EnemyWarning(head.Source,true);
        servo[side]=One(focusLens,head.Source,.44f,Mathf.Clamp(focusLens.length/Mathf.Max(.1f,head.Remaining),.87f,1.4f),.78f,41);
    }
    internal void FlashOptic(Vector3 point)
    {
        PrepareCooling();
        alertUntil=Time.time+4;
        One(arc,point,.68f,.76f,.89f,49);
        One(tone,point,.28f,.77f,.92f,81);
    }
    internal void ShatterOptic(Vector3 source)
    {
        PrepareCooling();
        One(arc,source,.6f,.52f,.85f,39);
        One(metal[1],source,.46f,.84f,.92f,51);
        HUDController.Instance?.Caption("巡检机坠落",source,1.3f,2);
    }
}
