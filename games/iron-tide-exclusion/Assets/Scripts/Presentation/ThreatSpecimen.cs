using System;
using UnityEngine;
using Object=UnityEngine.Object;

/// <summary>
/// One disconnected, true-scale visual in the field guide. A closed inspection
/// never creates an AI, weapon, damage collider, scan cone, or encounter entry.
/// Rotate the lens around the specimen so stance solvers retain world contacts.
/// </summary>
internal sealed class ThreatSpecimen : IDisposable
{
    internal enum Kind { Cinder, Scout, Ram, Mender, Guardian, Mortar, PatrolHead, Hoist, Mantle }
    internal sealed class Card
    {
        internal readonly Kind Id;
        internal readonly string Title,Asset;
        internal readonly string[] Details,Labels;
        // Only modular sentries use a role attachment. The K-12 is a complete skin.
        internal readonly DroneRole Role;

        internal Card(Kind id,string asset,string title,string summary,string warning,string action,
            string focus,string tactic,DroneRole role=DroneRole.Patrol)
        {
            Id=id;Title=title;Asset=asset;Role=role;
            Labels=new[]{"整体",warning,focus};
            Details=new[]{summary,action,tactic};
        }
    }

    internal static readonly Card[] Guide={
        new Card(Kind.Cinder,"Cinder","熔甲虫","沿地面快速接近。听见甲片摩擦声时，向脚下看。",
            "扑咬预警","甲片抬起后，它就锁定了扑咬方向。横移躲开，或用电弧打断。",
            "眼列弱点","四只琥珀色眼睛承受双倍直击伤害。张甲时，直击背甲也有加成。"),
        new Card(Kind.Scout,"SentryScout","巡察机","悬浮机体移动很快。开枪和奔跑都会把它引来。",
            "瞄准","瞄准时它会转动机身，开火前短暂锁定方向。此时横移可以避开射线。",
            "机翼与机身","别追着旋翼打。瞄准两侧风扇之间的机身。"),
        new Card(Kind.Ram,"Bracer","冲撞猎犬","K-12 四足机沿地面追击。它没有远程武器，靠前颚撞击近处的目标。",
            "冲撞预警","看到双颚张开，立即横移出冲撞路线。猎犬锁定方向后不会转弯。",
            "双颚与转轴","上下两块橙色撞垫会绕轴张开。借实墙挡住冲撞，趁它停下时反击。"),
        new Card(Kind.Mender,"SentryScout","维修机","它能修复附近的受损机器。沿着绿色光束找到它。",
            "维修动作","双臂伸展后分三次修复目标。命中维修机能中断这次维修。",
            "维修臂","优先打断它的维修，再集中火力对付重装目标。",DroneRole.Mender),
        new Card(Kind.Guardian,"SentryGuardian","重装守卫","双足重型机。它的射程和承伤能力都比巡察机强。",
            "交替射击","注意两条枪臂的朝向。看到它架枪时，退到实心掩体后。",
            "双联枪臂","守住狭窄通道，等敌人排成一线，用蓄力电磁炮贯穿。"),
        new Card(Kind.Mortar,"SentryGuardian","迫击炮机","双肩炮架可以向远处抛射炮弹，低矮掩体挡不住高弧线。",
            "发射预警","炮架打开后，地面出现落点警告。先离开标记范围，再还击。",
            "肩部炮架","贴近能限制抛射，它仍会用枪臂近距离开火。",DroneRole.Mortar),
        new Card(Kind.PatrolHead,"SentryR04","R-04 巡检机","抬头留意日冕铸站的悬挂机头。战术脉冲能暂时干扰它。",
            "散热片展开","发现目标后它会转动镜头，两侧散热片随蓄能张开。",
            "镜头弱点","直击镜头两侧的弱点可造成 1.6 倍伤害，未受干扰的外壳能抵消部分伤害。"),
        new Card(Kind.Hoist,"SentryHoist","H-41 吊运机","月海货港的重型吊运机。正面外壳能偏转弹丸，先找到两侧红罐。",
            "两侧散热罐","逐个击破红色散热罐。它锁定射线时，横移或躲到货箱后面。",
            "腹部核心","两个罐体都破裂后，腹部锁片会张开。集中射击露出的红色接口。"),
        new Card(Kind.Mantle,"Mantle","盾鳐",
            $"在潮汐井低空巡游。\n正面壳甲和双翼减伤 45%。\n战术脉冲让它开甲 {EnemyAI.MantleExposure:0.0} 秒。",
            "扇形压波",$"方向锁定后，横移出扇区，\n退到 {EnemyAI.MantleRange:0} 米外或躲到实墙后。\n电弧能打断蓄力。",
            "粉色尾鳍","直击粉眼或尾鳍，\n可造成 1.8 倍伤害。\n横移引导 R8 回程击尾。")
    };

    internal Card Info {get;}
    internal Transform Body {get;}
    internal Bounds Shape {get;}
    internal int Index {get;}
    internal float Span=>Mathf.Max(Shape.size.x,Shape.size.y,Shape.size.z);
    // A close orbit about the tail must still clear the nose at full zoom.
    internal float CameraClearance=>Span*(mantle ? .69f : bracer ? (view==0?.31f:.71f) : .275f);
    internal bool TrackFocus=>mantle && view!=0;
    // A narrow window reaches the panel's 241 px minimum. Include 19 px of
    // clear space, using the menu's height-matched 900 px reference.
    internal float ExtraInset(float aspect)=>mantle || bracer ?
        Mathf.Max(0,.056f+260f/(900f*Mathf.Max(.5f,aspect))-.31f) : 0;
    internal float Rim {get;}
    internal float Progress {get;private set;}
    internal bool OpenCore=>hoist && hoist.CoreExposed;
    internal bool Alive=>Body && Body.gameObject.activeSelf;

    private readonly CinderRig animal;
    private readonly MantleRig mantle;
    private readonly BracerRig bracer;
    private readonly SentinelPose chassis;
    private readonly R04Pose optic;
    private readonly HoistPose hoist;
    private readonly DroneRig attachment;
    private int view;
    private float time;
    private bool lastStrike;
    private const float Hold=1.87f;

    internal static int Cycle(int index,int offset)
    {
        int size=Guide.Length;
        return ((index+offset)%size+size)%size;
    }

    internal ThreatSpecimen(Transform parent,int ordinal)
    {
        Index=Cycle(ordinal,0);
        Info=Guide[Index];
        var asset=Resources.Load<GameObject>("Station/"+Info.Asset);
        if(!asset)throw new InvalidOperationException("Field guide asset "+Info.Asset);
        if(Info.Id==Kind.Mantle || Info.Id==Kind.Ram)
        {
            // Do this before Instantiate so a gameplay Awake cannot run on
            // a future combat prefab accidentally saved over the visual.
            var behaviours=asset.GetComponentsInChildren<MonoBehaviour>(true);
            if(behaviours.Length!=1 || behaviours[0].gameObject!=asset ||
               (Info.Id==Kind.Mantle ? !(behaviours[0] is MantleRig) : !(behaviours[0] is BracerRig)) ||
               asset.GetComponentInChildren<Collider>(true) || asset.GetComponentInChildren<Rigidbody>(true) ||
               asset.GetComponentInChildren<AudioSource>(true))
                throw new InvalidOperationException("Expected isolated visual for "+Info.Asset);
        }
        Body=new GameObject(Info.Title).transform;
        Body.SetParent(parent,false);
        try
        {
            var model=Object.Instantiate(asset,Body,false).transform;
            model.localPosition=Vector3.zero;
            foreach(var lod in model.GetComponentsInChildren<LODGroup>(true))lod.ForceLOD(0);
            switch(Info.Id)
            {
                case Kind.Cinder:
                    animal=model.GetComponent<CinderRig>();
                    if(!animal || !animal.Bound)throw new InvalidOperationException("Unbound Cinder skin");
                    animal.enabled=false;
                    break;
                case Kind.Ram:
                    bracer=model.GetComponent<BracerRig>();
                    bracer.enabled=false;
                    bracer.Display(0f);
                    if(!bracer.Ready || !bracer.Nose || !bracer.Pin("High") || !bracer.Pin("Low") ||
                       model.GetComponentsInChildren<SkinnedMeshRenderer>(true).Length!=2)
                        throw new InvalidOperationException("Unbound K-12 skin");
                    break;
                case Kind.Mantle:
                    mantle=model.GetComponent<MantleRig>();
                    if(!mantle || !mantle.Bound || !mantle.Center || !mantle.Orb || !mantle.Fan ||
                       !mantle.Left || !mantle.Right || model.GetComponentsInChildren<SkinnedMeshRenderer>().Length!=1)
                        throw new InvalidOperationException("Unbound Mantle skin");
                    mantle.enabled=false;
                    break;
                case Kind.PatrolHead:
                    optic=Body.gameObject.AddComponent<R04Pose>();
                    optic.MountDisplay(model);
                    break;
                case Kind.Hoist:
                    hoist=Body.gameObject.AddComponent<HoistPose>();
                    hoist.Bind(model);
                    break;
                default:
                    bool heavy=Info.Id==Kind.Guardian || Info.Id==Kind.Mortar;
                    var type=heavy?EnemyType.Guardian:EnemyType.Scout;
                    chassis=Body.gameObject.AddComponent<SentinelPose>();
                    chassis.MountDisplay(type,model);
                    if(Info.Role!=DroneRole.Patrol)
                    {
                        attachment=Body.gameObject.AddComponent<DroneRig>();
                        attachment.MountDisplay(type,Info.Role);
                    }
                    break;
            }
            foreach(var node in Body.GetComponentsInChildren<Transform>(true))
                node.gameObject.layer=TacticalStage.Layer;
            if(Body.GetComponentInChildren<Collider>(true) || Body.GetComponentInChildren<EnemyAI>(true))
                throw new InvalidOperationException("Active hardware in display");
            // Runtime culling bounds on the beetle include a collapse on a
            // slope. Use standing toe and plate extremes for the guide.
            if(animal)Shape=new Bounds(new Vector3(0,.44f,.048f),new Vector3(1.136f,.88f,1.5f));
            else if(bracer)
            {
                // Feet already touch y=0. Include both bumpers and the full jaw stroke.
                Shape=new Bounds(new Vector3(0,.531f,0),new Vector3(.80f,1.062f,1.90f));
            }
            else if(mantle)
            {
                // Include the full wing stroke, tail swing and vertical drift.
                // Both tips clear the stand even at the bottom of the stroke.
                Body.localPosition=Vector3.up*.64f;
                Shape=new Bounds(Body.localPosition+new Vector3(0,-.015f,-.1275f),new Vector3(1.62f,.86f,1.235f));
            }
            else
            {
                Bounds shape=default;
                bool started=false;
                foreach(var part in Body.GetComponentsInChildren<MeshRenderer>())
                {
                    if(!part.enabled || part.forceRenderingOff)continue;
                    var box=part.bounds;
                    if(!started){shape=box;started=true;}else shape.Encapsulate(box);
                }
                if(!started)throw new InvalidOperationException("Empty specimen "+Info.Asset);
                shape.center-=Body.position;
                bool walker=Info.Id==Kind.Guardian||Info.Id==Kind.Mortar;
                float gap=walker?0:Mathf.Min(.275f,Mathf.Max(.096f,shape.size.y*.21f));
                Body.localPosition=Vector3.up*(gap-shape.min.y);
                shape.center+=Body.localPosition;
                Shape=shape;
            }
            if(!float.IsFinite(Span)||Span<.12f||Span>10)
                throw new InvalidOperationException("Specimen extent "+Shape);
            Rim=Mathf.Max(.64f,new Vector2(Shape.extents.x,Shape.extents.z).magnitude*1.07f);
            Choose(0);
        }
        catch { Dispose();throw; }
    }

    internal void Choose(int detail)
    {
        view=detail;
        lastStrike=false;
        time=detail==1?1.16f:0;
        if(bracer)
        {
            Sample(0,view==1?.87f:view==2?.76f:0f,false);
            return;
        }
        if(animal)animal.Relax();
        if(mantle)
        {
            mantle.Relax();
            bool reduced=GameSettings.Current.reducedMotion;
            // Begin on a readable warning, including when motion is disabled.
            if(detail==1)time=1.09f;
            Progress=detail==1?.8f:detail==2?.76f:0;
            mantle.Display(.064f,Progress,false,reduced);
            return;
        }
        // Re-sample without waiting for scaled gameplay time at the title.
        for(int i=0;i<7;i++)Sample(.064f,detail==0?0:.86f,false);
    }

    internal void Advance(float dt,bool reduced)
    {
        if(!Alive || dt<=0 || reduced || (bracer && view!=1))return;
        dt=Mathf.Min(.08f,dt);
        time=Mathf.Repeat(time+dt,3.16f);
        float stage=view==1?Mathf.InverseLerp(.35f,1.28f,time):0;
        if(time>=Hold)stage=0;
        bool attack=view==1 && time>=Hold && time<Hold+.122f;
        // Detail two is a stable close-up, including the open H-41 core.
        Sample(dt,view==2?.76f:stage,attack);
    }

    private void Sample(float dt,float cue,bool attack)
    {
        Progress=cue;
        if(bracer)
        {
            if(view==1 && time>=Hold)
                Progress=1f-Mathf.SmoothStep(0,1,Mathf.InverseLerp(Hold,Hold+.25f,time));
            bracer.Display(Progress);
        }
        else if(mantle)
        {
            // Keep the seam exposed through the burst, then ease it shut.
            if(view==1 && time>=Hold)
                Progress=1f-Mathf.SmoothStep(0,1,Mathf.InverseLerp(Hold+.122f,Hold+.25f,time));
            mantle.Display(dt,Progress,attack,false);
        }
        else if(animal)
        {
            animal.Windup(cue);
            if(attack && !lastStrike)
            {
                animal.Windup(1);
                animal.Bite();
            }
            animal.Advance(dt);
        }
        else
        {
            float search=view==0?Mathf.Sin(time*2f)*1.46f:0f;
            Vector3 target=Body.position+new Vector3(search,optic?-1.28f:hoist?-1.54f:.14f,9);
            if(chassis)
            {
                bool firing=!attachment || Info.Role==DroneRole.Mortar;
                chassis.ShowDisplay(dt,target,firing?cue:0,attack && firing,cue>.26f);
            }
            if(attachment)attachment.ShowDisplay(Info.Role,cue);
            if(optic)optic.ShowDisplay(target,cue,dt);
            if(hoist)hoist.ShowDisplay(dt,target,cue,view==2);
        }
        lastStrike=attack;
    }

    internal Vector3 Focus()
    {
        Vector3 Site(Transform socket)=>Body.parent.InverseTransformPoint(socket.position);
        if(bracer)
        {
            if(view==0)return new Vector3(0,.49f,0);
            var pivots=(Site(bracer.Pin("High"))+Site(bracer.Pin("Low")))*.5f;
            return Vector3.Lerp(pivots,Site(bracer.Nose),.34f)+Vector3.up*.026f;
        }
        if(mantle)
            return view==1?Site(mantle.Orb):view==2?Site(mantle.Fan):
                Body.localPosition+new Vector3(0,-.062f,.012f);
        if(view==2)
        {
            if(animal)return Site(animal.Head)+new Vector3(0,-.008f,.052f);
            if(hoist)return Site(hoist.WeakCore);
            if(optic)return Site(optic.EyeFocus);
            if(attachment && attachment.Outlet)return Site(attachment.Outlet);
            if(chassis && chassis.EyeFocus)return Vector3.Lerp(Shape.center,Site(chassis.EyeFocus),.56f);
        }
        if(view==1 && hoist)return Vector3.Lerp(Shape.center,Site(hoist.WeakR),.18f);
        return Shape.center;
    }

    internal void Preset(out float yaw,out float pitch,out float zoom)
    {
        yaw=view==0?150:view==1?211:174;
        pitch=view==0?10:view==1?7:4;
        zoom=view==0?.016f:view==1?.093f:.39f;
        if(bracer)
        {
            yaw=view==0?245:view==1?214:248;
            pitch=view==2?3:7;
            zoom=view==0?0:view==1?.45f:.625f;
        }
        else if(mantle)
        {
            yaw=view==0?175:view==1?190:16;
            pitch=view==0?6:view==1?1:20;
            zoom=view==0?0:view==1?.86f:.69f;
        }
        else if(animal)
        {
            yaw=view==0?216:view==1?201:172;
            pitch=view==0?6:view==1?8:3;
            zoom=view==2?.81f:view==0?.222f:.177f;
        }
        else if(hoist)
        {
            yaw=view==1?158:view==2?185:147;
            pitch=view==0?9:view==1?-2:-9;
            zoom=view==0?0:view==1?.123f:.846f;
        }
        else if(optic)
        {
            pitch=view==0?-6:-10;
            yaw=view==0?153:view==1?209:180;
            if(view==2)zoom=.66f;
        }
        else if(view==2 && Info.Role==DroneRole.Mortar)
        {
            pitch=16;yaw=164;zoom=.57f;
        }
    }

    internal float HalfHeight(float aspect,float magnification)
    {
        if(mantle || bracer)
        {
            // Reserve the left third for the guide on 5:4 displays. On an
            // ultrawide display, fit the full vertical travel instead.
            float usable=Mathf.Max(.5f,aspect)*(.69f-ExtraInset(aspect))/.69f;
            float plan=bracer?Mathf.Max(.81f,1.83f/usable):Mathf.Max(.665f,1.53f/usable);
            return plan*Mathf.Pow(.17f,magnification);
        }
        Vector3 r=Shape.extents;
        float radial=new Vector2(r.x,r.z).magnitude;
        float fit=Mathf.Max(r.y+radial*.17f,radial/(Mathf.Max(1,aspect)*.528f))*1.23f;
        return fit*Mathf.Pow(.202f,magnification);
    }

    public void Dispose()
    {
        if(!Body)return;
        Body.gameObject.SetActive(false);
        if(Application.isPlaying)Object.Destroy(Body.gameObject);
        else Object.DestroyImmediate(Body.gameObject);
    }
}
