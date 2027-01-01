using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using static HudInk;

/// <summary>Live fire only. Each player-facing mark comes from a visible, currently charging sentinel.</summary>
internal sealed class VisorWarnings
{
    private readonly List<SentinelFireWarning> active=new List<SentinelFireWarning>(12);
    private readonly VisualElement[] indicators=new VisualElement[16];
    private readonly Vector2[] axes=new Vector2[16];
    private readonly Vector2[] centers=new Vector2[16];

    internal float PlaceAlert(float width,float height,ref int band)=>
        MantleAlert.Top(width,height,centers,previous,Half,ref band);

    private int subtitleBand;
    internal Vector2 CaptionPoint(float width,float height,EquipmentLayout kit,bool aimed)=>
        CaptionPoint(width,height,kit,aimed,centers,previous,ref subtitleBand);

    // The bottom arrow is often the only locator for fire from behind.
    // Keep that arrow and its corresponding subtitle simultaneously legible.
    internal static Vector2 CaptionPoint(float width,float height,EquipmentLayout kit,bool aimed,
        Vector2[] points,int count,ref int band)
    {
        float w=374*kit.CaptionScale,h=38*kit.CaptionScale;
        float baseline=height-Mathf.Max(kit.CaptionOffset,aimed?188f:99f);
        var choice=new Vector2(kit.CaptionLeft,baseline);
        if(count==0){band=0;return choice;}
        int best=0,cost=int.MaxValue;
        float minimum=height*.5f+153;
        for(int row=0;row<5;row++)
        {
            float x=kit.CaptionLeft;
            float y=Mathf.Max(minimum,baseline-row*82);
            if(row>=3)
            {
                x=width*.5f+(row==3?-w-48:48);
                if(x<24 || x+w>width-24 || (kit.Stacked && x+w>kit.KitLeft-10))continue;
                float above=Mathf.Max(36+119*kit.Scale,38+EquipmentLayout.KitHeight*kit.KitScale);
                y=Mathf.Min(baseline,height-above-h-12);
                if(y<minimum)continue;
            }
            int overlap=0;
            for(int i=0;i<count;i++)
                if(points[i].x>x-27 && points[i].x<x+w+27 && points[i].y>y-27 && points[i].y<y+h+27)
                    overlap+=count-i;
            if(overlap<cost || (row==band && overlap==cost))
            {
                cost=overlap;
                best=row;
                choice=new Vector2(x,y);
            }
        }
        band=best;
        return choice;
    }

    public Vector2 ClearObjective(Vector2 point,Vector2 screenCenter)
    {
        // Preserve the bearing of the lower-priority objective next to stacked warnings.
        for(int step=0;step<4;step++)
        {
            bool overlaps=false;
            for(int i=0;i<previous;i++)
            {
                if(active[i].Offscreen && (centers[i]-point).sqrMagnitude<55*55)
                {overlaps=true;break;}
            }
            if(!overlaps || (point-screenCenter).sqrMagnitude<148*148)break;
            point=Vector2.MoveTowards(point,screenCenter,72);
        }
        return point;
    }
#if UNITY_EDITOR || TIDE_QA
    // A simulated operator receives the bearing that was actually drawn last frame.
    private readonly int[] bearings=new int[16], tokens=new int[16];
    internal bool TryPeripheralBearing(int index,out int sector,out int token)
    {
        bool exists=index>=0 && index<Offscreen;
        sector=exists?bearings[index]:-1;
        token=exists?tokens[index]:0;
        return exists;
    }
#endif
    private int previous;
    private const float Half=34;
    public int Count=>active.Count;
    internal bool Locked=>active.Count>0 && active[0].AimLocked;
    private int previousText=-1;
    private int lastCue,lastSector;
    private bool singlePeripheral,foreAft;
    private const float Margin=3f;
    private static readonly string[] Bearings={"前方","右前","右侧","右后","身后","左后","左侧","左前"};
    public int Offscreen {get;private set;}
    public string Caption {get;private set;}="";

    internal VisorWarnings(VisualElement parent)
    {
        for(int i=0;i<indicators.Length;i++)
        {
            int id=i;
            var item=Area(parent,0,0,Half*2,Half*2,"windup-"+i);
            item.generateVisualContent+=ctx=>
            {
                if(id>=active.Count)return;
                if(active[id].Offscreen) Halo(ctx,active[id].AimLocked);
                Paint(ctx.painter2D,id);
            };
            indicators[i]=item;
            Show(item,false);
        }
    }

    public bool Charging(EnemyAI actor)
    {
        for(int i=0;i<active.Count;i++)if(active[i].Actor==actor)return true;
        return false;
    }

    public void Refresh(MissionDirector mission,Camera camera,float width,float height)
    {
        if(!mission || !camera || !mission.Encounter) active.Clear();
        else mission.Encounter.CollectFireWarnings(camera,active);
        Offscreen=0;
        int primary=-1,secondary=-1;
        int count=Mathf.Min(active.Count,indicators.Length);
        float scale=GameSettings.Current.hudScale;
        for(int i=0;i<count;i++)
        {
            var attack=active[i];
            var viewport=camera.WorldToViewportPoint(attack.Source);
            var local=camera.transform.InverseTransformDirection(attack.Direction);
            int sector=Mathf.RoundToInt(Mathf.Atan2(local.x,local.z)*4f/Mathf.PI)&7;
            if(count==1 && attack.Offscreen)
            {
                int token=System.HashCode.Combine(attack.Actor.GetHashCode(),attack.Sequence);
                sector=RefreshPeripheral(camera.transform.forward,attack.Direction,token,attack.Type,attack.AimLocked);
            }
            if(primary<0)primary=sector;
            else if(secondary<0 && primary!=sector)secondary=sector;
            Vector2 center;
            if(attack.Offscreen)
            {
#if UNITY_EDITOR || TIDE_QA
                bearings[Offscreen]=sector;
                tokens[Offscreen]=count==1 ? lastCue : System.HashCode.Combine(attack.Actor.GetHashCode(),attack.Sequence);
#endif
                Offscreen++;
                Vector2 axis=VisorProjection.WarningDirection(local,viewport);
                // Preserve imminent attacks during overlapping bursts. Stack the later cues inward.
                int layer=0;
                for(int j=0;j<i;j++)
                    if(active[j].Offscreen && Vector2.Dot(axes[j],axis)>.988f)layer++;
                axes[i]=axis;
                center=VisorProjection.WarningPosition(axis,width,height,scale,layer);
            }
            else
            {
                center=VisorProjection.Place(viewport,width,height,scale,42);
                axes[i]=Vector2.up;
                // Keep clear of the aiming point when a low drone crosses the sight line.
                var delta=center-new Vector2(width*.5f,height*.5f);
                if(delta.sqrMagnitude<48*48)center.y=height*.5f-53;
            }
            centers[i]=center;
            var node=indicators[i];
            Move(node,center.x-Half,center.y-Half);
            Show(node,true);
            node.MarkDirtyRepaint();
        }
        for(int i=count;i<previous;i++)Show(indicators[i],false);
        previous=count;
        if(count==0){Caption="";previousText=-1;singlePeripheral=false;subtitleBand=0;return;}
        if(count==1 && active[0].Offscreen)return;
        RefreshCaption(primary,secondary,count,active[0].Type,active[0].AimLocked);
    }

    // The screen-edge arrow still follows the projection. A dodge is made on
    // the floor, so changing pitch through a sight must not reverse the advice.
    // Use the axis more nearly perpendicular to incoming fire. Only the same
    // live warning gets a small angular margin at sector and axis boundaries.
    internal int RefreshPeripheral(Vector3 look,Vector3 incoming,int token,EnemyType type,bool locked)
    {
        float degrees=Mathf.Atan2(look.z*incoming.x-look.x*incoming.z,
            look.x*incoming.x+look.z*incoming.z)*Mathf.Rad2Deg;
        bool continuing=singlePeripheral && lastCue==token;
        if(!continuing || Mathf.Abs(Mathf.DeltaAngle(45f*lastSector,degrees))>22.5f+Margin)
            lastSector=Mathf.RoundToInt(degrees/45f)&7;
        float fromSide=Mathf.Abs(Mathf.Abs(degrees)-90f);
        float boundary=continuing ? (foreAft?45f+Margin:45f-Margin) : 45f;
        foreAft=fromSide<boundary;
        singlePeripheral=true;
        lastCue=token;
        bool rear=!foreAft && !locked && Mathf.Abs(degrees)>90f;
        bool heavy=type==EnemyType.Guardian;
        int code=(1<<18)|lastSector|(foreAft?8:0)|(heavy?16:0)|(locked?32:0)|(rear?64:0);
        if(previousText==code)return lastSector;
        previousText=code;
        string action=foreAft ? "前后移动" : locked ? "立即横移" : rear ? "先横移再转身" : "横移躲避";
        string actor=heavy?"重装守卫":"侦察机";
        string phase=locked?"锁定":"蓄力";
        Caption=$"{action} · {Bearings[lastSector]}{actor}{phase}";
        return lastSector;
    }

    // Earliest shot first, exactly as for the painted arrows. A flinch can
    // prolong a locked shot, so its ETA alone cannot describe its aim.
    internal void RefreshCaption(int primary,int secondary,int count,EnemyType type,bool locked)
    {
        singlePeripheral=false;
        bool heavy=type==EnemyType.Guardian;
        int code=primary+((secondary+1)<<4)+(count<<8)+(heavy?65536:0)+(locked?131072:0);
        if(previousText==code)return;
        previousText=code;
        string phase=locked?"锁定":"蓄力";
        // A sideways step toward a shooter directly abeam stays in its lane.
        // For crossfire, avoid prescribing one direction for both attacks.
        if(secondary>=0)
        {
            Caption=$"{count}台  {Bearings[primary]}{phase}  另有{Bearings[secondary]} · 找掩体";
            return;
        }
        string action=primary==2 || primary==6 ? "前后移动" : "横移躲避";
        string actor=count>1 ? $"{count}台 首发" : heavy ? "重装守卫" : "侦察机";
        Caption=$"{Bearings[primary]}  {actor}{phase} · {action}";
    }

    // Dark radial feather separates the warning from amber pipes and white work lamps.
    private static void Halo(MeshGenerationContext ctx,bool imminent)
    {
        const int slices=16;
        var mesh=ctx.Allocate(1+slices*2,slices*9);
        void Put(float x,float y,byte alpha)=>mesh.SetNextVertex(new Vertex
        {
            position=new Vector3(Half+x,Half+y,Vertex.nearZ),
            tint=new Color32(9,6,4,alpha)
        });
        void Tri(int a,int b,int c)
        {
            mesh.SetNextIndex((ushort)a);
            mesh.SetNextIndex((ushort)b);
            mesh.SetNextIndex((ushort)c);
        }
        Put(0,0,212);
        for(int j=0;j<slices;j++)
        {
            float theta=j*Mathf.PI*2/slices;
            float x=Mathf.Cos(theta),y=Mathf.Sin(theta);
            float inside=imminent?18:15;
            Put(x*inside,y*inside,132);
            Put(x*33,y*33,0);
        }
        for(int j=0;j<slices;j++)
        {
            int a=j*2+1,b=(j+1)%slices*2+1;
            Tri(0,a,b);
            Tri(a,a+1,b);
            Tri(b,a+1,b+1);
        }
    }

    private void Paint(Painter2D p,int i)
    {
        if(i>=active.Count)return;
        var cue=active[i];
        Color ink=cue.AimLocked?DangerInk:Orange;
        if(!cue.Offscreen)
        {
            float r=cue.AimLocked?12:14;
            for(int n=0;n<2;n++)
            {
                float a=n==0?7:3.5f;
                Color color=n==0?Negative:ink;
                Stroke(p,Half-r,Half,Half,Half-r*.7f,color,a);
                Stroke(p,Half,Half-r*.7f,Half+r,Half,color,a);
                float width=cue.AimLocked?6f:Mathf.Lerp(11,3.5f,cue.Progress);
                Stroke(p,Half-width,Half+6,Half+width,Half+6,n==0?Negative:Ice,a-1);
                if(cue.AimLocked)
                {
                    Stroke(p,Half-r,Half-7,Half,Half-7-r*.7f,color,a-1);
                    Stroke(p,Half,Half-7-r*.7f,Half+r,Half-7,color,a-1);
                }
            }
            return;
        }
        var axis=axes[i];
        var side=new Vector2(-axis.y,axis.x);
        Vector2 center=new Vector2(Half,Half);
        void Line(Vector2 a,Vector2 b,Color col,float weight)
        {
            Stroke(p,a.x,a.y,b.x,b.y,Negative,weight+3.4f);
            Stroke(p,a.x,a.y,b.x,b.y,col,weight);
        }
        Vector2 tip=center+axis*12;
        Line(center+side*16,tip,ink,5f);
        Line(tip,center-side*16,ink,5f);
        float half=13*(1-cue.Progress)+4;
        Vector2 basePoint=center-axis*7;
        Line(basePoint+side*half,basePoint-side*half,Ice,2.8f);
        if(cue.AimLocked)
        {
            Line(center+axis*9+side*15,tip+axis*9,ink,3.6f);
            Line(tip+axis*9,center+axis*9-side*15,ink,3.6f);
        }
    }
}
