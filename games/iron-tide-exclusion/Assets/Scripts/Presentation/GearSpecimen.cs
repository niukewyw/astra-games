using System;
using UnityEngine;
using Object=UnityEngine.Object;

// The K4 keeps its original fixture. Handhelds use the combat prefabs at
// their imported scale, with no inventory, flight, audio or damage scripts.
internal sealed class GearSpecimen:IDisposable
{
    internal sealed class Card
    {
        internal readonly string Title,Asset;
        internal readonly string[] Labels;
        internal readonly PodMode? Mode;
        internal bool Shield=>Asset=="T6";
        internal bool Hammer=>Asset=="D8";
        internal bool Rotor=>Mode==PodMode.Rotor;
        internal bool Beacon=>Mode.HasValue && BeaconRig.Supported(Mode.Value);
        internal bool Pod=>Mode.HasValue && !Rotor;
        private readonly string purpose,feature,advice;

        internal Card(string title,string asset,string first,string second,string purpose,
                      string feature,string advice,PodMode? mode=null)
        {
            Title=title;
            Asset=asset;
            Mode=mode;
            Labels=new[]{"整体",first,second};
            this.purpose=purpose;
            this.feature=feature;
            this.advice=advice;
        }

        internal string Describe(int detail,GameSettings controls)
        {
            if(detail==1)return feature;
            if(detail==2)return advice;
            string Key(BindingAction action)=>HeliosUI.KeyName(controls.Binding(action));
            if(Hammer)return $"按 {Key(BindingAction.Maul)} {purpose}\n{Key(BindingAction.Fire)} 连挥。\n按住 {Key(BindingAction.Aim)} 蓄力。";
            if(Shield)return $"按住 {Key(BindingAction.Guard)} {purpose}";
            if(!Mode.HasValue)
            {
                var action=Asset=="K4"?BindingAction.Deploy:BindingAction.Knife;
                return $"按 {Key(action)} {purpose}";
            }
            // Reserve a dedicated line for the effect on the narrow menu.
            // Retain the full names shown in settings for mouse and modifier keys.
            string cycle=Key(BindingAction.CycleGear),cast=Key(BindingAction.Throw);
            if(Pod)return cycle.Length+cast.Length>6 ?
                $"按 {cycle} 切换。\n按住 {cast} 瞄准。\n{purpose}":
                $"{cycle} 切换，按住 {cast} 瞄准。\n{purpose}";
            return cycle.Length+cast.Length>6 ?
                $"按 {cycle} 切换。\n按 {cast} 投掷。\n{purpose}":
                $"按 {cycle} 切换，{cast} 投掷。\n{purpose}";
        }
    }

    internal static readonly Card[] Guide={
        new Card("K4 链弧投射器","K4","发射环","支脚与底座",
            $"在平地部署。\n自动攻击 {ArcProjector.Radius:0} 米内的敌人。",
            $"电弧最多串联 {ArcProjector.Links} 个敌人。\n实墙会挡住电弧。",
            $"部署后持续 {ArcProjector.Lifetime:0} 秒。\n从放置起冷却 {ArcProjector.Cooldown:0} 秒。"),
        new Card("快刀","FoundryMineKnife","刃面","缠带握柄",
            "快速挥刀。\n贴身时瞄准敌人再出手。",
            $"近战距离为 {TacticalKit.KnifeReach:0.##} 米。\n隔着掩体砍不到敌人。",
            "挥刀不消耗弹药。\n等敌人扑空停下，靠近补刀。"),
        new Card(TacticalKit.NameOf(PodMode.Pulse),"FoundryPulsePod","橙色信号灯","直立提环",
            "适合攻击聚在一起的敌人。",
            $"脱手约 {TacticalPod.Fuse:0.0} 秒后爆发。\n离中心越近，伤害越高。",
            "手雷碰墙会反弹。\n当心弹回身边，伤到自己。",PodMode.Pulse),
        new Card(TacticalKit.NameOf(PodMode.Arc),"A4","电感线圈","升降电极",
            "打断蓄力，拦住追兵。",
            $"蓝灯逐格熄灭，放电 {TacticalPod.ArcPulses} 次。\n压制 {TacticalKit.ArcRadius:0.0} 米内的敌人。",
            "触地或碰墙时电极升起。\n投在入口可拖住追兵。",PodMode.Arc),
        new Card(TacticalKit.NameOf(PodMode.Decoy),"L5","振膜与双翼","检修盖与触点",
            "引开巡逻的守卫。",
            $"双翼展开，模拟 {TacticalPod.DecoyPulses} 声脚步。\n守卫听见后可能前来调查。",
            "把诱饵投到侧路，\n趁守卫转向时绕行。",PodMode.Decoy),
        new Card(TacticalKit.NameOf(PodMode.Rotor),"R8","R8 标记与螺栓","中孔与铜线圈",
            "松开再按投掷键，提前召回。",
            $"去程伤害 {ReturnRotor.OutDamage:0}，回程 {ReturnRotor.InDamage:0}。\n飞满 {TacticalKit.RotorReach:0} 米或撞墙就折返。",
            $"横移，让它再次穿过敌人。\n接住后 {TacticalKit.RotorCooldown:0} 秒可再投。\n回程受阻，需重新补给。",PodMode.Rotor),
        new Card("T6 回涌盾","T6","潮汐透镜","握柄与蓄能灯",
            "挡住正面攻击。\n松开可向准星方向反击。",
            $"六格灯显示蓄能。\n刚举盾时格挡可多充两格。\n冲击波最远 {T6Guard.Reach:0} 米，不能穿墙。",
            $"最多防护 {T6Guard.Hold:0.0} 秒，随后自动收盾。\n反击后冷却 {T6Guard.Cooldown:0} 秒。\n举盾时无法射击。"),
        new Card("D8 振击锤","D8","蓄能轮与冲头","防滑握柄",
            "取出或收起。",
            $"蓄力 {D8Action.WindTime:0.00} 秒后松开重击。\n砸中敌人或地面产生冲击波，\n最大半径 {D8Action.MaxRadius:0.##} 米。",
            $"交替连挥。\n轻击距离 {D8Action.LightReach:0.##} 米。\n重击距离 {D8Action.HeavyReach:0.##} 米。")
    };

    internal static int Cycle(int index,int direction)
    {
        int count=Guide.Length;
        return ((index+direction)%count+count)%count;
    }

    internal int Index {get;}
    internal Card Info=>Guide[Index];
    internal Transform Body {get;}
    internal Bounds Shape {get;}
    internal float Span=>Mathf.Max(Shape.size.x,Shape.size.y,Shape.size.z);
    // Leave space between the tip and the stand's bright inset ring.
    internal float Rim=>Info.Rotor ? .136f : new Vector2(Shape.extents.x,Shape.extents.z).magnitude*(Info.Pod?1.19f:1.39f);
    private readonly Vector3 first,second;
    internal readonly T6Rig Shield;
    internal readonly D8Rig Hammer;
    internal readonly BeaconRig Beacon;
    private float time;
    private int page=-1;
    internal void Present(int detail,float dt,bool reduced)
    {
        if(Hammer!=null)
        {
            if(page!=detail){page=detail;time=0;}
            if(!reduced)time+=dt;
            float age=time%2.74f;
            float power=detail==1?(reduced?1:Mathf.Clamp01(age/D8Action.WindTime)):0;
            float t=age-D8Action.WindTime-.26f;
            float spin=detail==1 && !reduced?Mathf.SmoothStep(0,1,power)+2*Mathf.SmoothStep(0,1,t/.44f):0;
            float reading=power*(reduced?1:1-Mathf.SmoothStep(0,1,(t-.32f)/.46f));
            float knock=detail==1 && !reduced?D8Action.Amplitude(t-D8Action.HeavyContact):0;
            Hammer.Drive(spin,knock,reading,knock,detail==1);
            return;
        }
        if(Beacon!=null)
        {
            if(page!=detail){page=detail;time=0;}
            time+=dt;
            // The deployment sequence advances with guide time. A reduced-motion
            // guide shows the whole open assembly without a pulsing light.
            if(detail==1 && !reduced)
            {
                float span=TacticalPod.Lifetime(Beacon.Mode);
                float age=time%(span+1.04f);
                if(age<span)
                    Beacon.Active(age,Mathf.Min(Beacon.Capacity,1+(int)(age/TacticalPod.FieldInterval)),false);
                else Beacon.Standby();
            }
            else Beacon.Drive(detail==1 || (detail==2 && Beacon.Mode==PodMode.Arc)?1:0,
                Beacon.Capacity,0,1,0);
            return;
        }
        if(Shield==null)return;
        float goal=detail==1?1:0;
        time+=dt;
        float open=reduced?goal:Mathf.MoveTowards(Shield.Extension,goal,dt*4.6f);
        Shield.Drive(open,T6Rig.Capacity,0,0,reduced?0:time);
    }

    internal GearSpecimen(Transform parent,int index)
    {
        if(index<=0 || index>=Guide.Length)throw new ArgumentOutOfRangeException(nameof(index));
        Index=index;
        var source=Resources.Load<GameObject>("Station/"+Info.Asset);
        if(!source || source.GetComponentInChildren<Collider>(true) ||
           source.GetComponentInChildren<MonoBehaviour>(true) || source.GetComponentInChildren<Rigidbody>(true) ||
           source.GetComponentInChildren<AudioSource>(true))
            throw new InvalidOperationException("Expected a display-only prefab "+Info.Asset);
        Body=Object.Instantiate(source,parent,false).transform;
        try
        {
            if(Info.Mode==PodMode.Pulse)TacticalKit.StylePod(Body,PodMode.Pulse);
            // Keep the meters vertical. The knife rests on its broad side.
            else if(!Info.Pod && !Info.Rotor && !Info.Shield && !Info.Hammer)Body.localRotation=Quaternion.Euler(0,0,90);
            foreach(var node in Body.GetComponentsInChildren<Transform>(true))
                node.gameObject.layer=TacticalStage.Layer;
            var parts=Body.GetComponentsInChildren<MeshRenderer>();
            if(parts.Length==0)throw new InvalidOperationException("Empty gear "+Info.Asset);
            Bounds box=default;
            bool measured=false;
            foreach(var part in parts)
            {
                var local=part.localBounds;
                var matrix=parent.worldToLocalMatrix*part.localToWorldMatrix;
                for(int i=0;i<8;i++)
                {
                    var signs=new Vector3((i&1)==0?-1:1,(i&2)==0?-1:1,(i&4)==0?-1:1);
                    var corner=matrix.MultiplyPoint3x4(local.center+Vector3.Scale(signs,local.extents));
                    if(measured)box.Encapsulate(corner);
                    else {box=new Bounds(corner,Vector3.zero);measured=true;}
                }
            }
            // R8's hub and the circular stand are concentric. Its three swept
            // tips make the centre of its bounding box a poor rotation axis.
            Body.localPosition=Info.Rotor?Vector3.down*box.min.y:new Vector3(-box.center.x,-box.min.y,-box.center.z);
            box.center+=Body.localPosition;
            Shape=box;
            if(Info.Beacon)
            {
                Beacon=new BeaconRig(Body,Info.Mode.Value);
                bool arc=Info.Mode==PodMode.Arc;
                first=Body.localPosition+(arc?new Vector3(0,.0024f,.027f):new Vector3(0,.0011f,.02895f));
                second=Body.localPosition+(arc?new Vector3(0,.057f,.008f):new Vector3(0,-.0016f,-.026f));
                return;
            }
            if(Info.Hammer)
            {
                Hammer=new D8Rig(Body);
                first=Body.localPosition+new Vector3(.016f,.211f,.016f);
                second=Body.localPosition+new Vector3(0,-.006f,-.009f);
                return;
            }
            if(Info.Shield)
            {
                Shield=new T6Rig(Body);
                Shield.Drive(0,T6Rig.Capacity,0,0,0);
                first=Body.localPosition+new Vector3(0,.00294f,.052f);
                second=Body.localPosition+new Vector3(0,.019f,-.078f);
                return;
            }
            if(Info.Rotor)
            {
                // One mesh. The first view bisects the stencil and the upper
                // screw. The second looks through the grip past the windings.
                first=Body.localPosition+new Vector3(.0195f,.012f,.0755f);
                second=Body.localPosition+new Vector3(.002f,.006f,-.004f);
                return;
            }
            Vector3 Focus(string name,bool pivot)
            {
                var part=Array.Find(parts,r=>r.name==name);
                if(!part)throw new InvalidOperationException("Missing gear detail "+name);
                return parent.InverseTransformPoint(pivot?part.transform.position:part.bounds.center);
            }
            // The signal renderer includes the rear chevron. Its pivot is on
            // the front diamond, but the bounds centre lies inside the shell.
            first=Info.Pod?Focus("Signal_PulsePod",true):Focus("KnifeFacet",false);
            second=Info.Pod?Focus("PulseCarry",false):Body.localPosition;
        }
        catch{Dispose();throw;}
    }

    internal Vector3 Preset(int detail,out float yaw,out float pitch,out float zoom)
    {
        if(Info.Hammer)
        {
            yaw=detail==0?156:detail==1?142:336;
            pitch=detail==0?8:detail==1?10:6;
            zoom=detail==0?0:detail==1?.494f:.635f;
        }
        else if(Info.Shield)
        {
            yaw=detail==0?162:detail==1?199:23;
            pitch=detail==0?8:detail==1?10:7;
            zoom=detail==0?0:detail==1?.754f:.651f;
        }
        else if(Info.Rotor)
        {
            yaw=detail==2?28:0;
            pitch=detail==0?90:detail==1?65:47;
            zoom=detail==0?0:detail==1?.91f:.59f;
        }
        else if(Info.Beacon)
        {
            bool arc=Info.Mode==PodMode.Arc;
            yaw=detail==0?159:detail==1?191:arc?148:17;
            pitch=detail==0?10:detail==1?4:arc?39:7;
            // The diaphragm shares the frame with both open wings.
            zoom=detail==0?0:detail==1?(arc?.525f:.143f):arc?.854f:.677f;
        }
        else if(Info.Pod)
        {
            yaw=detail==0?153:detail==1?184:120;
            pitch=detail==0?11:detail==1?5:38;
            zoom=detail==0?0:detail==1?.64f:.86f;
        }
        else
        {
            yaw=detail==0?60:detail==1?65:112;
            pitch=detail==0?61:detail==1?49:55;
            zoom=detail==0?0:detail==1?.49f:.62f;
        }
        return detail==1?first:detail==2?second:Shape.center;
    }

    internal float HalfHeight(float aspect,float zoom)
    {
        if(Info.Hammer)
        {
            float fitHammer=Mathf.Max(.241f,.324f/Mathf.Max(1,aspect));
            float narrow=1-Mathf.InverseLerp(1.19f,1.81f,aspect);
            fitHammer*=1+.452f*narrow*Mathf.InverseLerp(0,.45f,zoom);
            return fitHammer*Mathf.Pow(.212f,zoom);
        }
        if(Info.Shield)
        {
            float height=Mathf.Max(.331f,Span*.931f/Mathf.Max(1,aspect));
            return height*Mathf.Pow(.281f,zoom);
        }
        if(Info.Rotor)
        {
            // The title panel occupies the left third on narrow displays.
            float plan=Mathf.Max(.116f,Span*.89f/Mathf.Max(1,aspect));
            return plan*Mathf.Pow(.23f,zoom);
        }
        if(Info.Beacon)
        {
            float fitBeacon=Mathf.Max(.082f,(Info.Mode==PodMode.Decoy?.153f:.118f)/Mathf.Max(1,aspect));
            return fitBeacon*Mathf.Pow(.237f,zoom);
        }
        float fit=Mathf.Max(Info.Pod?.096f:.18f,Rim/(Mathf.Max(1,aspect)*.655f));
        return fit*Mathf.Pow(Info.Pod?.29f:.24f,zoom);
    }

    public void Dispose()
    {
        if(!Body)return;
        Body.gameObject.SetActive(false);
        if(Application.isPlaying)Object.Destroy(Body.gameObject);
        else Object.DestroyImmediate(Body.gameObject);
    }
}
