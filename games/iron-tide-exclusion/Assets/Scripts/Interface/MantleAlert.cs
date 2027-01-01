using UnityEngine;
using UnityEngine.UIElements;
using static HudInk;

// The ground wave is directional. A sideways dodge relative to a source at
// three o'clock would run along its cone, so change the advice with bearing.
internal struct MantleAlert
{
    private static readonly string[] Advice=
    {
        "前方压波  ·  横移或后撤","右侧压波  ·  前后移动",
        "身后压波  ·  横向躲避","左侧压波  ·  前后移动"
    };
    internal int Count {get;private set;}
    internal int Bearing {get;private set;}
    internal float Remaining {get;private set;}
    internal int Tick {get;private set;}
    internal string Caption=>Count>1?"压波交叠  ·  离开扇区":Count==1?Advice[Bearing]:"";

    internal bool Consider(bool exposed,float seconds,float progress,Vector3 local,int prior=-1)
    {
        if(!exposed)return false;
        Count++;
        if(Count>1 && seconds>=Remaining)return false;
        Remaining=seconds;
        Tick=Mathf.RoundToInt(Mathf.Clamp01(progress)*64f);
        Bearing=VisorLogic.Bearing(local,prior);
        return true;
    }

    // Mortar landings, rush contact and an attack already about to strike
    // keep their place. A less urgent cast gives way in the final third-second.
    internal bool Leads(bool other,bool immediate)=>Count>0 && !immediate && (!other || Remaining<=.32f);

    // Keep the same clear line while a shot indicator moves past it. An
    // oscillating edge bearing must not make the warning jump on every frame.
    internal static float Top(float width,float height,Vector2[] markers,int count,float radius,ref int band)
    {
        float x=width*.5f,normal=height*.5f-144;
        int best=0,fewest=int.MaxValue;
        for(int row=0;row<3;row++)
        {
            float y=normal+23-68*row;
            if(row>0 && y<174)break;
            int conflicts=0;
            for(int i=0;i<count;i++)
                if(Mathf.Abs(markers[i].x-x)<radius+167 && Mathf.Abs(markers[i].y-y)<radius+23)
                    conflicts++;
            if(conflicts<fewest || (row==band && conflicts==fewest))
            {
                fewest=conflicts;
                best=row;
            }
        }
        band=best;
        return normal-68*best;
    }
}

public sealed partial class HUDController
{
    private int pressureTick=-1,lastPressureBearing=-1,lastPressureSequence,pressureBand;
    private int imminent;
    private EnemyAI pressureSource;
    private EnemyAI ramSource;
    private DodgeCue ramCue;

    private string Danger()
    {
        var pressure=default(MantleAlert);
        EnemyAI source=null,ram=null;
        bool shell=EnemyAI.IncomingMortar(player);
        string fallback=shell?"迫击  ·  离开落点":"";
        int rank=shell?5:0;
        var group=mission.Encounter;
        for(int i=0;group && !shell && i<group.ActorCount;i++)
        {
            var unit=group.ActorAt(i);
            if(!unit || unit.State==EnemyState.Dead || !unit.isActiveAndEnabled)continue;
            if(unit.IsMantle)
            {
                if(!unit.MantleThreat || !unit.MantleDanger)continue;
                Vector3 delta=unit.MantleOrigin-player.transform.position;
                if(delta.x*delta.x+delta.z*delta.z<.001f)delta=-unit.MantleDirection;
                int prior=pressureSource==unit && lastPressureSequence==unit.MantleSequence ? lastPressureBearing : -1;
                float remaining=unit.MantleStart+unit.MantleDuration-Time.time;
                if(pressure.Consider(true,remaining,unit.MantleProgress,player.transform.InverseTransformDirection(delta),prior))
                    source=unit;
                continue;
            }
            string warning=unit.SkillWarning;
            if(string.IsNullOrEmpty(warning))continue;
            int priority=VisorLogic.Urgency(unit.GroundDanger,unit.Skill==DronePhase.Rush,unit.SkillProgress);
            if(priority<=rank)continue;
            rank=priority;
            fallback=warning;
            ram=unit.Archetype==DroneRole.Ram?unit:null;
        }
        pressureSource=source;
        lastPressureBearing=source?pressure.Bearing:-1;
        lastPressureSequence=source?source.MantleSequence:0;
        bool show=pressure.Leads(fallback.Length!=0,rank>1);
        // Resolve which threat owns this strip before looking at its axis.
        // An interrupted, blocked or lower-priority lane leaves no stale cue.
        if(show)ram=null;
        var lastAxis=ramCue.Axis;
        if(!ram || ram!=ramSource)ramCue=default;
        ramSource=ram;
        if(ram)
        {
            ramCue.Follow(player.transform.forward,-ram.RushAxis,GameSettings.Current);
            fallback=ramCue.Ram;
        }
        int tick=show?pressure.Tick:-1;
        if(!show && rank==0)pressureBand=0;
        int level=show?pressure.Remaining<=.32f?2:1:rank;
        if(tick!=pressureTick || level!=imminent || lastAxis!=ramCue.Axis)
        {
            imminent=level;
            critical.style.color=level>=2?Ice:Orange;
            pressureTick=tick;
            alert.MarkDirtyRepaint();
        }
        return show?pressure.Caption:fallback;
    }

    private void PaintDanger(MeshGenerationContext ctx)
    {
        Shade(ctx,-39,-17,412,80,.91f);
        var p=ctx.painter2D;
        var tint=imminent>1?DangerInk:Orange;
        if(pressureTick<0)
        {
            if(ramCue.Axis!=DodgeAxis.Unspecified)
            {
                // Leave the sight and gunfire indicators clear. The two
                // ends of this warning show the operator's alternative moves.
                for(int sign=-1;sign<=1;sign+=2)
                for(int step=0;step<(imminent>1?2:1);step++)
                {
                    bool depth=ramCue.Axis==DodgeAxis.ForeAft;
                    float x=167+sign*(depth?139:131+10*step);
                    float y=depth?23+sign*(4+9*step):23;
                    for(int arm=-1;arm<=1;arm+=2)
                        Stroke(p,x,y,x+(depth?arm*9:-sign*8),y+(depth?-sign*8:arm*9),tint,3);
                }
                return;
            }
            // A second inward notch distinguishes contact from a wind-up
            // even when a custom damage hue resembles the amber warning.
            for(int sign=-1;sign<=1;sign+=2)
            for(int i=0;i<(imminent>1?2:1);i++)
            {
                float edge=167+sign*(131+i*10);
                Stroke(p,edge+sign*9,13,edge,23,tint,3);
                Stroke(p,edge,23,edge+sign*9,33,tint,3);
            }
            return;
        }
        // Opposing bars close around a fixed pearl. No blinking or hue-only cue.
        float width=92f*pressureTick/64f;
        for(int sign=-1;sign<=1;sign+=2)
        {
            float start=sign<0?72:170;
            Bar(p,start,40,92,3,Edge);
            Bar(p,sign<0?start:start+92-width,40,width,3,tint);
            float x=167+sign*139;
            float spring=sign>0?0:Mathf.PI;
            Arc(p,x,22,10,spring-.96f,1.92f,tint,2.7f);
            Arc(p,x,22,16,spring-.80f,1.6f,Ice,1.7f);
        }
        Bar(p,165,39,4,5,Ice);
    }
}
