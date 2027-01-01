using UnityEngine;
using UnityEngine.UIElements;
using static HudInk;

[DefaultExecutionOrder(94)]
public sealed partial class HUDController : MonoBehaviour
{
    public static HUDController Instance { get; private set; }
    private PlayerController player;
    private MissionDirector mission;
    private WeaponSystem weapon;
    private PanelSettings panel;
    private VisualElement root,assignment,armor,armory,pulse,reticle,interact,notice,objective,damage;
    private Label health,now,reserve,mode,order,marker,grip,prompt,signal,signalKey,message,next,action;
    private readonly Label[] relays = new Label[3];
    private readonly VisualElement[] coded = new VisualElement[12];
    private VisorWarnings attacks;
    public int LiveWarnings=>hidden?0:attacks?.Count??0;
    public int PeripheralWarnings=>hidden?0:attacks?.Offscreen??0;
#if UNITY_EDITOR || TIDE_QA
    public bool TryPeripheralBearing(int index,out int sector,out int token)
    {
        if(!hidden && attacks!=null && !ProductMenuController.IsPaused && !MissionDirector.IsGameOver)
            return attacks.TryPeripheralBearing(index,out sector,out token);
        sector=-1;
        token=0;
        return false;
    }
#endif
    private float injuryUntil,injuryAngle,refreshAt,hudWidth;
    private float healthRatio,pulseRatio,reloadProgress,aimGap=6f,hudScale=-1;
    private int hp=-1,ammo=-1,stock=-1,slot=-1,mask=-1,remaining=-1,lastMark=-1;
    private string focus = "",waveAlert;
    private bool hideTips;
    private Vector3 destination;
    private bool tracking,charging,maulSelected;
    private float chargeAmount,maulMeter;
    private D8Action.Step maulAction;
    private Label maulHelp;
    private Label areaTitle,timer,gearName,gearAction,record,tipBox,critical,projectorLine,guardLine;
    private bool braced;
    private int guardBars;
    private float guardArc,guardFlash;
    private static readonly Color GuardInk=Cyan;
    private (PodMode,TacticalAction,int,bool,bool,bool,bool,bool,bool,PodPrediction.Advice) gearFrame;
#if TIDE_QA
    internal string MaulLabelForProbe=>mode.text;
    internal string MaulActionForProbe=>action.text;
    internal string ArmoryLayoutForProbe=>$"{root.resolvedStyle.width}x{root.resolvedStyle.height}";
    internal string RotorLabelForProbe=>gearName.text;
    internal string GuardLabelForProbe=>guardLine.text;
#endif
    private VisualElement kitPanel,scorePanel,alert,tipArea;
    private int lastCharge=-1;
    private float objectiveProgress,shoulderTipUntil;
    private bool shoulderGuideOffered;
    private VisualElement liftStatus;
    private Label liftAction;
    private LiftWarden lift;
    private LineRenderer lockBeam;
    private DodgeCue liftCue;
    private DodgeAxis liftArrows;
    private int liftState=-1;
    private int screenLeft=1;
    private VisualElement subtitle;
    private Label caption;
    private int captionRank;
    private string lastSubtitle;
    private float captionUntil,captionStarted;
    private bool actionable;
    private float keyWidth=48f;
    public void Caption(string text,Vector3 origin,float seconds,int rank)
    {
        if (!player || !GameSettings.Current.subtitles || ProductMenuController.IsPaused || MissionDirector.IsGameOver) return;
        if (Time.time<captionUntil && (captionRank>rank || (captionRank==rank && Time.time-captionStarted<.48f))) return;
        var delta=player.transform.InverseTransformPoint(origin);
        if(delta.sqrMagnitude>39f*39f) return;
        string bearing=delta.sqrMagnitude<6f?"":Mathf.Abs(delta.x)>Mathf.Abs(delta.z)?
            delta.x>0?"右侧  ":"左侧  ":delta.z>0?"前方  ":"身后  ";
        lastSubtitle=bearing+text;
        captionRank=rank;
        captionStarted=Time.time;
        captionUntil=Time.time+seconds;
        caption.style.color=rank>1?new Color(1f,.81f,.54f):Ice;
    }
    private bool hidden, markedHit,markedKill,sighted,needReload,activeReload;
    public void SetPlayer(PlayerController value) => player=value;
    public void SetWeapon(WeaponSystem value) => weapon=value;
    public void SetMission(MissionDirector value) => mission=value;
    public void ShowMessage(string text,float duration)
    {
        if (message==null || string.IsNullOrEmpty(text)) return;
        waveAlert=mission && MissionSession.Mode==ArenaMode.Survival &&
            VisorLogic.WaveArrival(text,mission.Wave,ArenaRules.Waves)?text:null;
        if(waveAlert!=null)refreshAt=-1;
        message.text=text;
        notifications.Publish(Time.time,duration);
    }
    public void SetInteractionPrompt(InteractionHint hint)
    {
        if (focus==hint.Text && actionable==hint.CanUse) return;
        focus=hint.Text;
        actionable=hint.CanUse;
        if (!hint.Visible) return;
        prompt.text=hint.Text;
        RefreshPrompt();
    }
    private void RefreshPrompt()
    {
        Show(grip,actionable);
        float left=actionable?keyWidth+17:8;
        prompt.style.left=left;
        prompt.style.width=274-left;
        prompt.style.fontSize=VisorLogic.Fit(prompt.text,274-left,18,12);
        prompt.style.color=actionable?Ice:Orange;
        interact.MarkDirtyRepaint();
    }
    public void ShowDamage(Vector3 incoming)
    {
        injuryUntil=Time.time+.58f;
        var local = player ? player.transform.InverseTransformDirection(-incoming) : Vector3.forward;
        injuryAngle=Mathf.Atan2(-local.z,local.x);
    }

    private void Awake()
    {
        Instance=this;
        panel = HeliosUI.CreatePanel(0);
        var go = new GameObject("Visor");
        go.SetActive(false);
        go.transform.SetParent(transform,false);
        var document=go.AddComponent<UIDocument>();
        document.panelSettings=panel;
        go.SetActive(true);
        root=document.rootVisualElement;
        root.pickingMode=PickingMode.Ignore;
        HeliosUI.ApplyFont(root);
        Construct();
    }
    private void OnDestroy()
    {
        if (Instance==this) Instance=null;
        if (panel) Destroy(panel);
    }
    private void Construct()
    {
        assignment=Area(root,46,33,334,82,"assignment");
        assignment.generateVisualContent+=PaintTask;
        var title=areaTitle=Text(assignment,0,0,216,27,MissionSession.NameOf(MissionSession.MissionId)+"  /  "+MissionSession.ModeName(MissionSession.Mode),18,Muted);
        title.style.letterSpacing=1.1f;
        order=Text(assignment,46,27,171,42,"",25,Ice,TextAnchor.MiddleLeft,true);
        next=Text(assignment,209,30,114,37,"",22,Orange,TextAnchor.MiddleRight,true);
        for(int i=0;i<3;++i)
            relays[i]=Text(assignment,220+36*i,0,28,25,((char)('A'+i)).ToString(),16,Ice,TextAnchor.MiddleCenter,true);
        scorePanel=Area(root,-46,33,VisorHeader.ScoreWidth,68,"round-score");
        scorePanel.generateVisualContent+=PaintScore;
        timer=Text(scorePanel,0,0,205,27,"",18,Muted,TextAnchor.MiddleRight);
        record=Text(scorePanel,0,25,205,36,"",22,Ice,TextAnchor.MiddleRight,true);
        record.style.wordSpacing=3.5f;
        alert=Area(root,0,0,334,46,"tactical-danger");
        alert.generateVisualContent+=PaintDanger;
        critical=Text(alert,0,0,334,46,"",23,Orange,TextAnchor.MiddleCenter,true);
        critical.enableRichText=false;
        Show(alert,false);
        if(MissionSession.AtStratus)BuildCollectorReadout();
        tipArea=Area(root,46,-126,600,32,"operation-tip");
        tipArea.generateVisualContent+=PaintTip;
        tipBox=Text(tipArea,11,0,589,32,"",17,Ice);
        Show(tipArea,false);
        notice=Area(root,46,120,550,39,"notice");
        notice.generateVisualContent+=c=>Shade(c,-87,-20,notice.resolvedStyle.width+150,81,.67f,.1f,.18f);
        message=Text(notice,1,0,540,38,"",17,Ice);
        armor=Area(root,46,-38,218,74,"integrity");
        armor.generateVisualContent+=PaintHealth;
        health=Text(armor,34,0,105,59,"100",46,Ice,TextAnchor.MiddleLeft,true);
        health.style.top=-4;
        protection=new VisorProtection(armor);
        pulse=Area(root,289,-38,164,74,"scanner");
        pulse.generateVisualContent+=PaintPulse;
        signalKey=Text(pulse,0,10,62,50,"Q",20,Ice,TextAnchor.MiddleCenter,true);
        Text(pulse,70,6,93,25,"战术脉冲",16,Muted);
        signal=Text(pulse,69,28,94,35,"就绪",23,Cyan,TextAnchor.MiddleLeft,true);
        armory=Area(root,-46,-36,284,90,"rounds");
        armory.generateVisualContent+=PaintArmory;
        mode=Text(armory,5,51,122,28,"",16,Muted,TextAnchor.MiddleLeft,true);
        now=Text(armory,128,0,82,69,"30",54,Ice,TextAnchor.MiddleRight,true);
        reserve=Text(armory,232,19,57,42,"120",25,Muted,TextAnchor.MiddleLeft,true);
        maulHelp=Text(armory,107,1,173,58,"",16,Ice,TextAnchor.MiddleRight,true);
        maulHelp.name="d8-guide";
        Show(maulHelp,false);
        action=Text(armory,0,-89,280,30,"",19,Orange,TextAnchor.MiddleRight,true);
        kitPanel=Area(root,-354,-38,EquipmentLayout.KitWidth,EquipmentLayout.KitHeight,"tactical-kit");
        kitPanel.generateVisualContent+=PaintKit;
        guardLine=Text(kitPanel,29,0,112,29,"",16,GuardInk,TextAnchor.MiddleLeft,true);
        guardLine.name="t6-status";
        projectorLine=Text(kitPanel,171,0,126,29,"",16,Cyan,TextAnchor.MiddleLeft,true);
        projectorLine.name="k4-status";
        gearName=Text(kitPanel,58,40,237,36,"",22,Ice,TextAnchor.MiddleLeft,true);
        gearAction=Text(kitPanel,58,75,237,28,"",17,Muted);
        attacks=new VisorWarnings(root);
        for(int i=0;i<coded.Length;i++)
        {
            var tag=Area(root,0,0,48,48,"signal-"+i);
            tag.generateVisualContent+=ctx=>{ Diamond(ctx.painter2D,24,24,12,Cyan,1.8f); Pulse(ctx.painter2D,24,24,8,Cyan); };
            coded[i]=tag;
            Show(tag,false);
        }

        objective=Area(root,0,0,48,48,"destination");
        marker=Text(objective,0,0,48,48,"",17,Orange,TextAnchor.MiddleCenter,true);
        objective.generateVisualContent+=PaintDestination;
        interact=Area(root,0,0,282,46,"interact");
        interact.generateVisualContent+=c=>{
            Shade(c,-46,-19,371,84,.82f);
            if(actionable)Bar(c.painter2D,9,8,keyWidth,30,Ice);
        };
        grip=Text(interact,7,7,52,32,"E",17,Negative,TextAnchor.MiddleCenter,true);
        grip.style.textShadow=StyleKeyword.None;
        prompt=Text(interact,66,0,211,46,"",17,Ice,TextAnchor.MiddleCenter);
        reticle=Area(root,0,0,134,134,"sight");
        reticle.generateVisualContent+=PaintReticle;
        damage=Area(root,0,0,330,330,"bearing");
        damage.generateVisualContent+=ctx=>{
            float amount=Mathf.Clamp01((injuryUntil-Time.time)*4f);
            var ink=DangerInk;
            ink.a=amount;
            var shadow=Negative;
            shadow.a*=amount;
            Arc(ctx.painter2D,165,165,132,injuryAngle-.4f,.8f,shadow,10);
            Arc(ctx.painter2D,165,165,132,injuryAngle-.4f,.8f,ink,6);
            float ax=Mathf.Cos(injuryAngle),ay=Mathf.Sin(injuryAngle);
            for(int dir=-1;dir<=1;dir+=2)
                Stroke(ctx.painter2D,165+ax*121,165+ay*121,
                    165+ax*132+dir*9*ay,165+ay*132-dir*9*ax,ink,4);
        };
        liftStatus=Area(root,0,0,434,61,"lift");
        liftStatus.generateVisualContent+=PaintBoss;
        Text(liftStatus,16,5,219,30,"H–41   重载吊运机",18,Ice,TextAnchor.MiddleLeft,true);
        liftAction=Text(liftStatus,218,5,197,30,"",16,Orange,TextAnchor.MiddleRight,true);
        liftAction.enableRichText=false;
        Show(liftStatus,false);
        subtitle=Area(root,0,0,374,38,"captions");
        subtitle.generateVisualContent+=c=>Shade(c,-30,-18,434,74,.8f,.21f,.21f);
        caption=Text(subtitle,7,0,360,38,"",17,Ice,TextAnchor.MiddleCenter);
        Show(subtitle,false);
        Show(objective,false);
        Show(damage,false);
        Show(interact,false);
        Show(notice,false);
    }

    private void PaintBoss(MeshGenerationContext ctx)
    {
        if (!lift) return;
        var p=ctx.painter2D;
        Shade(ctx,-43,-32,519,122,.83f);
        for(int j=0;j<3;j++)
        {
            int i=j==1?2:j==0?screenLeft:1-screenLeft;
            bool sealedPart=i==2&&!lift.CoreExposed;
            float x=16+j*136;
            Bar(p,x,39,130,9,Edge);
            if(sealedPart)
                for(int k=0;k<13;k++) Stroke(p,x+2+k*10,46,x+7+k*10,40,Muted,2);
            else Bar(p,x,39,130*lift.Ratio(i),9,i==2?Orange:Coral);
        }
        if(lift.IsCharging) Bar(p,16,54,402*lift.Charge,2,lift.Locked?Orange:Cyan);
    }
    private void UpdateLift(float width)
    {
        if(lift!=mission.Warden)
        {
            lift=mission.Warden;
            lockBeam=lift.GetComponent<LineRenderer>();
            liftCue=default;
        }
        bool active=mission.BossActive;
        Show(liftStatus,active);
        if (!active)
        {
            liftCue=default;
            if(liftState>=0) {liftState=-1; refreshAt=-1f;}
            return;
        }
        var view=OperatorCamera.Display(player);
        var first=view.WorldToViewportPoint(lift.Tank(0).transform.position);
        var last=view.WorldToViewportPoint(lift.Tank(1).transform.position);
        if(first.z>0 && last.z>0 && Mathf.Abs(first.x-last.x)>.025f)
            screenLeft=first.x<last.x?0:1;
        var header=new VisorHeader(width,GameSettings.Current.hudScale,true);
        Move(liftStatus,header.HullLeft,header.HullTop);
        int state=lift.Crashing?5:!lift.Active?4:lift.Locked?3:lift.IsCharging?2:lift.CoreExposed?1:0;
        if(state!=liftState)
        {
            liftState=state;
            refreshAt=-1f;
            liftCue=default;
            // The earlier charging sound can outlast the entire veteran
            // wind-up. Retire its lower-priority text on the lock frame.
            if(state==3 && captionRank<4)captionUntil=Time.time;
            liftAction.style.fontSize=16;
            liftAction.text=state switch {5=>"动力中断",4=>"飞行器接近",3=>"已锁定",2=>"武器蓄能",1=>"核心暴露",_=>"冷却系统在线"};
        }
        if(state==3)
        {
            // ShowBeam publishes the current firing socket to the frozen
            // mark in world space during Update. A side tank, a shoulder
            // lens or the position of the moving hull would give a false ray.
            Vector3 incoming=lockBeam && lockBeam.enabled && lockBeam.useWorldSpace && lockBeam.positionCount==2?
                lockBeam.GetPosition(0)-lockBeam.GetPosition(1):Vector3.zero;
            liftCue.Follow(player.transform.forward,incoming,GameSettings.Current);
        }
        liftStatus.MarkDirtyRepaint();
    }

    private void ResolveLiftHint(bool skill)
    {
        DodgeAxis next=DodgeAxis.Unspecified;
        if(liftState==3)
        {
            // Keep the boss header live but never draw its arrows on a
            // simultaneous skill or a sentinel's lock indicator.
            string hint=liftCue.Header(ramCue.Axis);
            if(liftAction.text!=hint)
            {
                liftAction.text=hint;
                liftAction.style.fontSize=VisorLogic.Fit(hint,197,16,13);
            }
            if(!skill && attacks.Count==0 && string.IsNullOrEmpty(focus))next=liftCue.Axis;
        }
        if(liftArrows==next)return;
        liftArrows=next;
        reticle.MarkDirtyRepaint();
    }

    private void PaintDestination(MeshGenerationContext ctx)
    {
        var p=ctx.painter2D;
        Diamond(p,24,24,19,Orange,2.3f);
        if(objectiveProgress>0)
            Arc(p,24,24,23,-Mathf.PI*.5f,6.283f*objectiveProgress,Cyan,2.5f);
    }

    private void PaintGuard(Painter2D p)
    {
        // Six discrete pips below the reticle mirror the six grip lamps.
        // The cap above it shows remaining protection, independently of charge.
        var active=Color.Lerp(GuardInk,Ice,guardFlash);
        Diamond(p,67,67,5.2f,Negative,4.1f);
        Diamond(p,67,67,5.2f,active,1.9f);
        float a0=-Mathf.PI*.5f;
        Arc(p,67,67,31,a0-.99f,1.98f,Negative,5.2f);
        Arc(p,67,67,31,a0-.99f*guardArc,1.98f*guardArc,guardArc<.2f?Orange:active,2.8f);
        for(int n=0;n<T6Guard.Capacity;n++)
        {
            float x=67+10*(n-2.5f),y=98-.56f*(n-2.5f)*(n-2.5f);
            Bar(p,x-4.75f,y-3.6f,9.5f,7.2f,Negative);
            Bar(p,x-3.68f,y-2.4f,7.36f,4.8f,n<guardBars?active:Edge);
        }
    }

    private void PaintReticle(MeshGenerationContext ctx)
    {
        var p=ctx.painter2D;
        if(braced)PaintGuard(p);
        else if (!sighted && !activeReload)PaintSight(p);
        if(charging || activeReload)
        {
            float r=charging?31:24;
            Arc(p,67,67,r,-Mathf.PI*.5f,6.283f,Negative,5.5f);
            Arc(p,67,67,r,-Mathf.PI*.5f,6.283f*(charging?chargeAmount:reloadProgress),
                charging && chargeAmount>=1?Orange:Cyan,3f);
        }
        if (liftArrows!=DodgeAxis.Unspecified)
        {
            // Keep the centre clear for aiming while signalling either escape direction.
            bool depth=liftArrows==DodgeAxis.ForeAft;
            for(int side=-1;side<=1;side+=2)
            for(int step=0;step<2;step++)
            {
                float offset=side*(49+step*10);
                float x=depth?67:67+offset,y=depth?67+offset:67;
                for(int arm=-1;arm<=1;arm+=2)
                {
                    float u=depth?x+arm*9:x-8*side,v=depth?y-8*side:y+arm*9;
                    Stroke(p,x,y,u,v,Negative,6);
                    Stroke(p,x,y,u,v,Orange,3);
                }
            }
        }
        if(markedHit)PaintContact(p);
    }
    // A Null graphics player can have an attached panel without a measured
    // viewport. Equipment labels and the transition state depend on gameplay,
    // not on UI layout. Keep those live through initial layout and resizing.
    private bool UpdateArmory(float t)
    {
        // The HUD leaves with the outgoing hands, on the actual handover frame.
        var kit=player.Kit;
        var d8=kit.Maul;
        bool switchTool=maulSelected!=d8.Equipped || maulAction!=d8.State;
        // X becomes the D8 brake on the first wind-up frame. Never offer
        // the ordinary cycle hint alongside the active cancellation command.
        if(switchTool || hideTips!=GameSettings.Current.hideHints)refreshAt=-1;
        hideTips=GameSettings.Current.hideHints;
        maulAction=d8.State;
        maulSelected=d8.Equipped;
        bool refreshArmory=switchTool;
        if (slot!=weapon.PresentedSlot || switchTool)
        {
            slot=weapon.PresentedSlot;
            mode.text=maulSelected?"D8 振击锤":weapon.PresentedProfile.designation;
            mode.style.fontSize=VisorLogic.Fit(mode.text,122,16,13);
            ammo=stock=-1;
        }
        bool maulPower=maulSelected && (d8.Winding || d8.Heavy);
        if(maulSelected)
        {
            needReload=false;
            int step=Mathf.RoundToInt((maulPower?d8.Charge:d8.Moving?1-d8.Progress:0)*100);
            int level=maulPower && d8.Charge<1?Mathf.Min(99,step):step;
            if(ammo!=level)
            {
                refreshArmory=true;
                ammo=level;
                maulMeter=level*.01f;
                if(maulPower)
                {
                    now.text=level.ToString();
                    reserve.text="%";
                    now.style.color=level==100?Cyan:Ice;
                }
                else if(!d8.Moving || switchTool)
                {
                    string Key(BindingAction a)=>VisorLogic.Binding(a);
                    maulHelp.text=$"{Key(BindingAction.Fire)}   连挥\n{Key(BindingAction.Aim)}   蓄力";
                }
            }
        }
        else if (ammo!=weapon.RoundsIn(slot))
        {
            ammo=weapon.RoundsIn(slot);
            needReload=ammo<=weapon.PresentedProfile.capacity*.2f;
            now.text=ammo.ToString("00");
            now.style.color=ammo==0?DangerInk:needReload?Orange:Ice;
            refreshArmory=true;
        }
        Show(maulHelp,maulSelected && !hideTips && !maulPower && !kit.Busy && !d8.Inspecting);
        if(refreshArmory)
        {
            Show(now,!maulSelected || maulPower);
            Show(reserve,!maulSelected || maulPower);
            now.style.fontSize=maulPower?39:54;
            now.style.left=maulPower?167:128;
            reserve.style.left=maulPower?224:232;
            reserve.style.unityTextAlign=maulPower?TextAnchor.MiddleRight:TextAnchor.MiddleLeft;
            reserve.style.color=maulPower?ammo==100?Cyan:Ice:Muted;
        }
        if (!maulSelected && stock!=weapon.ReserveIn(slot)) { stock=weapon.ReserveIn(slot); reserve.text=stock.ToString(); refreshArmory=true; }
        bool reload=!maulSelected && weapon.Reloading;
        bool aim=!OperatorCamera.IsThirdPerson && (weapon.PresentedRig.AimAmount>.77f || weapon.Inspecting);
        if(maulSelected)aim=d8.Inspecting;
        int feedback=VisorLogic.Hit(t,Mathf.Max(weapon.LastHitTime,kit.LastHitTime),
            Mathf.Max(weapon.LastKillTime,kit.LastKillTime),GameSettings.Current.reducedMotion,out float kick);
        bool hit=feedback>0,kill=feedback==2;
        bool wasCharging=charging;
        charging=maulSelected?d8.Winding:weapon.Charging;
        bool chargeChanged=charging!=wasCharging;
        if(chargeChanged || activeReload!=reload)refreshAt=-1;
        chargeAmount=maulSelected?d8.Charge:weapon.ChargeProgress;
        int percent=charging?(chargeAmount<1?Mathf.Min(99,Mathf.CeilToInt(chargeAmount*100f)):100):-1;
        float gap=maulSelected?8:weapon.PresentedProfile.Heavy?13:5;
        gap+=Mathf.Round(Mathf.Clamp01(1-(t-weapon.LastFireTime)*6f)*9+player.PlanarVelocity.magnitude*.52f);
        bool switchGuard=braced!=kit.Guarding || guardBars!=kit.Guard.Bars;
        braced=kit.Guarding;
        guardBars=kit.Guard.Bars;
        guardArc=kit.Guard.TimeLeft(t)/T6Guard.Hold;
        guardFlash=GameSettings.Current.reducedMotion?0:kit.Guard.Impact(t);
        bool reticleChanged=switchTool||switchGuard||braced||charging||chargeChanged||activeReload!=reload||reload||sighted!=aim||markedHit!=hit||markedKill!=kill||contactKick!=kick||gap!=aimGap;
        contactKick=kick;
        if(activeReload!=reload || refreshArmory || chargeChanged || switchGuard || percent!=lastCharge)
        {
            action.text=braced?"" : maulSelected ?
                d8.Winding?(percent==100?"松开重击":"蓄力中")+"    "+VisorLogic.Binding(BindingAction.CycleGear)+" 取消":
                d8.Heavy?"重击":d8.Moving?(d8.Reverse?"反挥":"正挥"):"" : charging ? $"磁轨蓄能  {percent}%" :
                reload ? slot==2?"更换电容":weapon.PresentedProfile.Heavy?"更换弹鼓":"更换弹匣" :
                needReload ? stock>0?"装填  "+VisorLogic.Binding(BindingAction.Reload):"备弹耗尽" : "";
            action.style.fontSize=VisorLogic.Fit(action.text,280,19,13);
            action.style.color=!maulSelected && !reload && ammo==0 && stock==0?DangerInk:Orange;
            lastCharge=percent;
        }
        if(refreshArmory || reload || activeReload!=reload)
        {
            reloadProgress=weapon.ReloadProgress;
            armory.MarkDirtyRepaint();
        }
        activeReload=reload; sighted=aim; markedHit=hit; markedKill=kill; aimGap=gap;
        if(reticleChanged)reticle.MarkDirtyRepaint();
        return switchGuard;
    }

    private void LateUpdate()
    {
        if(!player || !mission || !weapon) return;
        bool conceal = ProductMenuController.IsPaused || MissionDirector.IsGameOver;
        if(conceal!=hidden) { hidden=conceal; Show(root,!hidden); if(!hidden) {refreshAt=-1;hp=ammo=stock=-1;} }
        if (hidden) return;
        float width = root.resolvedStyle.width,height=root.resolvedStyle.height;
        bool measured=width>0f && height>0f;
        float t=Time.time;
        if(measured && mission.Warden)UpdateLift(width);
        bool switchGuard=UpdateArmory(t);
        if(!measured)return;
        float cx=width*.5f,cy=height*.5f;
        // Match the optical centre even on odd-sized or letterboxed panels.
        reticle.style.translate=new Translate(cx-67,cy-67);
        attacks.Refresh(mission,OperatorCamera.Display(player),width,height);
        string skill=Danger();
        ResolveLiftHint(skill.Length>0);
        Show(alert,skill.Length>0);
        if(skill.Length>0)
        {
            Move(alert,cx-167,attacks.PlaceAlert(width,height,ref pressureBand));
            if(critical.text!=skill)
            {
                critical.text=skill;
                critical.style.fontSize=VisorLogic.Fit(skill,236,23,15);
            }
        }
        bool danger=attacks.Count>0 && (t>=captionUntil || captionRank<=2 || (attacks.Locked && captionRank<4));
        // Match the live beam even after a fast turn or an early interrupt.
        // An ordinary high-priority caption already in flight keeps its slot.
        bool beam=liftState==3 && attacks.Count==0 && (t>=captionUntil || captionRank<3);
        bool audible=GameSettings.Current.subtitles && (t<captionUntil || danger || beam);
        var equipment=new EquipmentLayout(width,GameSettings.Current.hudScale);
        ApplyScale(equipment,width);
        Show(subtitle,audible);
        Vector2 captionPoint=new Vector2(0,height+100);
        if(audible)
        {
            captionPoint=attacks.CaptionPoint(width,height,equipment,weapon.PresentedRig.AimAmount>.6f);
            Move(subtitle,captionPoint.x,captionPoint.y);
            caption.text=beam?liftCue.Caption:danger?attacks.Caption:lastSubtitle;
            caption.style.fontSize=VisorLogic.Fit(caption.text,360,18,14);
            caption.style.color=beam || (danger && attacks.Locked)?Ice:danger||captionRank>1?new Color(1f,.81f,.54f):Ice;
            subtitle.style.opacity=danger || beam?1:Mathf.Clamp01((captionUntil-t)*6f);
        }
        bool damaged=t<injuryUntil;
        Show(damage,damaged);
        if (damaged) { Move(damage,cx-165,cy-165); damage.MarkDirtyRepaint(); }
        bool use=!string.IsNullOrEmpty(focus);
        Show(interact,use);
        if(use) Move(interact,cx-141,cy+86);
        bool dangerNow=attacks.Count>0 || damaged || liftState==3 || skill.Length>0;
        if(collectorPanel!=null)UpdateCollectorReadout(cx,cy,use || dangerNow);
        if(!shoulderGuideOffered && OperatorCamera.IsThirdPerson)
        {
            shoulderGuideOffered=true;
            shoulderTipUntil=mission.Duration+4.5f;
            refreshAt=-1;
        }
        var gear=player.Kit;
        bool handsBusy=gear.Occupied || activeReload || charging || weapon.Inspecting;
        Show(tipArea,VisorLogic.ShowLesson(!hideTips,dangerNow,use,weapon.Aiming,
            handsBusy,audible && (equipment.Crowded || captionPoint.x<46+tipSpan*equipment.TipScale),
            mission.Duration<21f || ShowingShoulderGuide));
        protection.Refresh(player.ProtectionSeconds,GameSettings.Current.reducedMotion);
        UpdateHealth(t);
        var nextGear=(gear.Selected,gear.Action,gear.Count,gear.Committed,gear.RotorFlying,gear.RotorReturning,gear.RotorRecovery>0,gear.Primed,gear.Stowing,gear.Advice);
        var station=player.Projector;
        int k4=station?((int)station.Rejection<<2)|(station.Active?2:station.ReadyIn>0?1:0):0;
        // Flight and recall can take less time than the 10 Hz text refresh.
        // Keep the countdown throttled, but invalidate on the exact throw,
        // turn, intercept and catch frames.
        if(t>=refreshAt || switchGuard || nextGear!=gearFrame || k4!=lastProjectorState)
        {
            bool paint=switchGuard || nextGear!=gearFrame || k4!=lastProjectorState || (station && station.Active) ||
                gear.RotorRecovery>0 || guardCooling!=(gear.Guard.ReadyIn(t)>0);
            guardCooling=gear.Guard.ReadyIn(t)>0;
            lastProjectorState=k4;
            gearFrame=nextGear;
            refreshAt=t+.1f;
            UpdateObjective(equipment.TipWidth);
            UpdateAbilities();
            if(paint)kitPanel.MarkDirtyRepaint();
        }
        bool hasNotice=notifications.Visible(t,use || dangerNow);
        Show(notice,hasNotice);
        if(hasNotice)
        {
            notice.style.opacity=Mathf.Clamp01((notifications.Expires-t)*4);
            float span=Mathf.Min(Mathf.Clamp(36+message.text.Length*18,225,825),(width-94)/Mathf.Min(GameSettings.Current.hudScale,1.18f));
            notice.style.width=span;
            message.style.width=span-22;
            message.style.fontSize=VisorLogic.Fit(message.text,span-22,18,13);
        }
        Vector2? objectiveAt=tracking?PositionMarker(objective,destination,width,height):null;
        var center=new Vector2(cx,cy);
        int count=0;
        var encounter=mission.Encounter;
        int actors=encounter?encounter.ActorCount:0;
        for(int i=0;i<actors && count<coded.Length;i++)
        {
            var enemy=encounter.ActorAt(i);
            if(!enemy || enemy.State==EnemyState.Dead || !enemy.gameObject.activeInHierarchy ||
                !enemy.IsPulseRevealed || attacks.Charging(enemy)) continue;
            var anchor=enemy.transform.position+Vector3.up*1.32f;
            var pos=VisorProjection.Place(OperatorCamera.Display(player).WorldToViewportPoint(anchor),width,height,equipment.Scale);
            if(!VisorProjection.SeparateSignal(ref pos,center,objectiveAt,attacks) ||
                VisorProjection.CoversPrompt(pos,center,use,captionPoint,equipment))continue;
            Move(coded[count],pos.x-24,pos.y-24);
            Show(coded[count++],true);
        }
        if(count!=lastMark)
        {
            for(int i=count;i<coded.Length;i++) Show(coded[i],false);
            lastMark=count;
        }
    }

    private void ApplyScale(EquipmentLayout equipment,float width)
    {
        float size=equipment.Scale;
        float requested=GameSettings.Current.hudScale;
        bool boss=liftState>=0;
        if (Mathf.Approximately(requested,hudScale) && Mathf.Approximately(width,hudWidth) && boss==scaledWithLift) return;
        hudScale=requested;hudWidth=width;scaledWithLift=boss;
        var header=new VisorHeader(width,requested,boss);
        ScaleFrom(assignment,header.TaskScale,0,0);
        ScaleFrom(scorePanel,header.ScoreScale,1,0);
        ScaleFrom(liftStatus,header.HullScale,0,0);
        ScaleFrom(subtitle,equipment.CaptionScale,0,0);
        ScaleFrom(armor,size,0,1);
        ScaleFrom(interact,Mathf.Clamp(size,.89f,1.28f),.5f,0);
        ScaleFrom(armory,size,1,1);
        ScaleFrom(pulse,size,0,1);
        pulse.style.left=40+249*size;
        notice.style.top=header.NoticeTop;
        ScaleFrom(kitPanel,equipment.KitScale,1,1);
        kitPanel.style.right=equipment.Right;
        kitPanel.style.bottom=equipment.Bottom;
        tipArea.style.bottom=equipment.TipBottom;
        ScaleFrom(tipArea,equipment.TipScale,0,1);
        FitTip(equipment.TipWidth);
        ScaleFrom(notice,Mathf.Min(size,1.18f),0,0);
    }
    private static void ScaleFrom(VisualElement ve,float factor,float x,float y)
    {
        ve.style.transformOrigin = new TransformOrigin(Length.Percent(100*x),Length.Percent(100*y),0);
        ve.style.scale=new Scale(Vector3.one*factor);
    }

    private void UpdateAbilities()
    {
        var kit=player.Kit;
        var projector=player.Projector;
        Show(projectorLine,projector);
        if(projector)
        {
            string deploy=VisorLogic.Glyph(GameSettings.Current.Binding(BindingAction.Deploy));
            var issue=projector.Rejection;
            bool failed=issue!=ProjectorIssue.None && issue!=ProjectorIssue.Charging;
            projectorLine.text=ProjectorText(deploy,projector.ActiveSeconds,projector.ReadyIn,issue);
            projectorLine.style.fontSize=VisorLogic.Fit(projectorLine.text,126,16,12);
            projectorLine.style.color=failed?Orange:projector.Active?Ice:projector.ReadyIn>0?Muted:Cyan;
        }
        string toss=VisorLogic.Glyph(GameSettings.Current.Binding(BindingAction.Throw));
        string cycle=VisorLogic.Glyph(GameSettings.Current.Binding(BindingAction.CycleGear));
        bool rotor=kit.Selected==PodMode.Rotor;
        bool waiting=rotor && kit.Count==0;
        gearName.text=waiting?kit.Label+"    "+(kit.RotorFlying?kit.RotorReturning?"回程":"去程":kit.RotorRecovery>0?"充能":"遗失"):
            toss+"   "+kit.Label+"   ×"+kit.Count;
        gearName.style.color=waiting&&(kit.RotorFlying||kit.RotorRecovery>0)?Cyan:kit.Count<=0?Orange:Ice;
        bool help=!hideTips && !kit.Maul.Restricts && !charging && !activeReload && !weapon.Drawing;
        string hint=rotor ? RotorHint(toss,cycle,kit.RotorFlying,kit.RotorReturning,kit.RotorRecovery,kit.Count,kit.Action,kit.Committed,help) :
            kit.Busy?kit.Action==TacticalAction.Knife?"挥击":"投掷中":kit.Count<=0 && Time.time-kit.LastEmptyTime<1.4f?"该装置已用尽":
            help?cycle+"  切换    ·    "+VisorLogic.Glyph(GameSettings.Current.Binding(BindingAction.Knife))+"  快刀":"";
        bool aiming=kit.Advice!=PodPrediction.Advice.Off;
        bool unsafeCast=kit.Advice==PodPrediction.Advice.Close || kit.Advice==PodPrediction.Advice.Blocked;
        if(kit.Stowing)hint="取消投掷";
        else if(aiming)
        {
            gearName.text=kit.Advice==PodPrediction.Advice.Blocked?"投掷空间不足":
                (unsafeCast?"小心自伤":kit.Label)+"   "+kit.ThrowDistance.ToString("0.0")+" m";
            gearName.style.color=unsafeCast?Orange:Ice;
            hint=!kit.Primed?"投掷中":kit.Advice==PodPrediction.Advice.Blocked?"退后或按 "+cycle+" 收回":
                "松开 "+toss+" 投出    "+cycle+" 取消";
        }
        var counter=kit.Guard;
        string bind=VisorLogic.Glyph(GameSettings.Current.Binding(BindingAction.Guard));
        float ready=counter.ReadyIn(Time.time);
        bool charged=counter.Bars>0;
        bool hot=Time.time-counter.PerfectAt<.56f;
        if(kit.Guarding)
        {
            gearName.text=counter.Released?(charged?"反击已释放":"收盾"):
                !counter.Blocking(Time.time)?"展开中":hot?"精准格挡":charged?"蓄能  "+counter.Bars+" / 6":"正面防护";
            gearName.style.color=hot?Ice:GuardInk;
            hint=counter.Released?"等待冷却":charged?"松开  "+bind+"  向前反击":"迎向攻击积蓄能量";
        }
        string state=kit.Guarding && !counter.Released ? counter.TimeLeft(Time.time).ToString("0.0")+" s":
            ready>0 ? (Mathf.CeilToInt(ready*10)*.1f).ToString("0.0")+" s":"就绪";
        guardLine.text=bind+"  回涌盾  "+state;
        guardLine.style.fontSize=VisorLogic.Fit(guardLine.text,112,16,12);
        guardLine.style.color=Time.time-counter.RejectedAt<.34f?Orange:ready>0?Muted:GuardInk;
        gearAction.text=hint;
        gearName.style.fontSize=VisorLogic.Fit(gearName.text,237,22,15);
        gearAction.style.fontSize=VisorLogic.Fit(hint,237,17,13);
        gearAction.style.color=kit.Guarding||kit.Primed?Ice:waiting&&kit.RotorFlying?Ice:waiting&&kit.RotorRecovery<=0?Orange:Muted;
        int tenths=Mathf.CeilToInt(weapon.PulseCooldownRemaining*10);
        if (remaining!=tenths)
        {
            remaining=tenths;
            signal.text=tenths==0?"就绪":(tenths*.1f).ToString("0.0")+" s";
            signal.style.color=tenths==0?Cyan:Muted;
            pulseRatio=1-Mathf.Clamp01(tenths/(weapon.PulsePeriod*10));
            pulse.MarkDirtyRepaint();
        }
        var key=VisorLogic.Glyph(GameSettings.Current.Binding(BindingAction.Pulse));
        if (signalKey.text!=key) { signalKey.text=key; signalKey.style.fontSize=VisorLogic.SignalKeySize(key); }
        string binding=VisorLogic.Binding(BindingAction.Interact);
        if (grip.text!=binding)
        {
            grip.text=binding;
            keyWidth=Mathf.Clamp(16+binding.Length*(binding.Length<6?14:11),48,116);
            grip.style.width=keyWidth+4;
            grip.style.fontSize=binding.Length>8?11:binding.Length>4?13:binding.Length>2?14:17;
            if (!string.IsNullOrEmpty(focus)) RefreshPrompt();
        }
    }

    private bool ShowingShoulderGuide => OperatorCamera.Requested && mission.Duration<shoulderTipUntil;
    private void UpdateObjective(float tipWidth)
    {
        var modeId=MissionSession.Mode;
        bool area=modeId==ArenaMode.Control;
        var p=player.transform.position;
        int n=mission.EnemiesLeft;
        int oldMask=mask;
        mask=area?(1<<mission.Areas)-1:0;
        timer.text=MissionSession.LevelName(MissionSession.Difficulty)+"    /    "+ProductMenuController.FormatDuration(mission.Duration);
        record.text=$"击破 {mission.DisabledEnemies} · {mission.Score} 分";
        record.style.fontSize=VisorLogic.Fit(record.text,205-4*3.5f,22,15);
        for(int i=0;i<3;i++)
        {
            Show(relays[i],area);
            if(area)relays[i].style.color=i<mission.Areas?Cyan:i==mission.Areas?Orange:Muted;
        }
        bool track=false,goToLift=false;
        string symbol="";
        if(area)
        {
            symbol=((char)('A'+mission.ActiveArea)).ToString();
            order.text=mission.InZone?mission.Contested?"区域争夺中":"正在占领  "+symbol:"占领  "+symbol+"  区";
            next.text=mission.InZone?$"{Mathf.FloorToInt(100*mission.Capture)}%":$"{Mathf.CeilToInt(Vector3.Distance(p,mission.CaptureCenter))} m";
            destination=mission.CaptureCenter+Vector3.up*.95f;
            track=!mission.InZone;
            goToLift=mission.Tide && Mathf.Abs(destination.y-p.y-1f)>3f;
        }
        else
        {
            if(modeId==ArenaMode.Survival)
            {
                order.text=mission.Resting?"下一波接近":$"第 {mission.Wave} / {ArenaRules.Waves} 波";
                next.text=mission.Resting?$"{Mathf.CeilToInt(mission.RestTime)} s":$"剩余 {n+mission.PendingSquads*3}";
            }
            else
            {
                order.text=mission.BossActive?"摧毁吊运机":mission.LiveTurrets>0 && mission.Encounter.AliveCount==0?"击破巡检机":"清除威胁";
                next.text=$"剩余 {n}";
            }
            bool locate=!mission.Resting && (n<=3 || (mission.Tide && n>0) || mission.BossActive);
            if(locate && Nearest(p,out var at,out bool upstairs))
            {
                goToLift=upstairs;
                track=(n<=3 || mission.BossActive) && (p-at).sqrMagnitude>11*11;
                symbol="!";
                destination=at+Vector3.up*1.25f;
            }
        }
        // A lift instruction can replace the wave counter. Keep one copy of
        // the number in that case, including while the lift is in motion.
        bool liftOrder=mission.Tide && (goToLift || mission.Tide.Lift.Moving);
        if(waveAlert!=null && notifications.ReservesHint(Time.time))
            message.text=liftOrder || mission.Resting?waveAlert:"敌群接近";
        if(liftOrder)
        {
            order.text=mission.Tide.Lift.Moving?"升降机运行中":mission.Tide.Lift.Up?"乘梯前往下层":"乘梯前往上层";
            track=!mission.Tide.Lift.Moving;
            destination=mission.Tide.Lift.Button;
            symbol=mission.Tide.Lift.Up?"↓":"↑";
        }
        objectiveProgress=area && !goToLift?mission.Capture:0;
        tracking=track;
        Show(objective,track);
        if(track)
        {
            marker.text=symbol;
            objective.MarkDirtyRepaint();
        }
        next.style.color=area && mission.Contested?DangerInk:Orange;
        int taskKey=System.HashCode.Combine(mission.DisabledEnemies,n,mission.Resting,mission.Wave,mission.WavesCleared);
        if(oldMask!=mask || area || taskKey!=taskState)assignment.MarkDirtyRepaint();
        taskState=taskKey;
        if(mission.Duration<=22 || ShowingShoulderGuide)
        {
            string Key(BindingAction b)=>VisorLogic.Glyph(GameSettings.Current.Binding(b));
            var label=ShowingShoulderGuide?
                $"{Key(BindingAction.ToggleView)}  返回第一人称      {Key(BindingAction.SwapShoulder)}  {(OperatorCamera.LeftShoulder?"换至右肩":"换至左肩")}":
                MissionSession.AtBathyal && mission.Duration>=5f && mission.Duration<11f?
                    $"在潜水钟两侧的黄灯控制台按 {Key(BindingAction.Interact)} 升降。升起后可从钟下穿行。":
                MissionSession.AtStratus && mission.Duration>=5f && mission.Duration<11f?
                    "射击圆环中央的蓝色球芯。蓄满后电击周围无遮挡的敌人。":
                mission.Duration<7?$"{Key(BindingAction.ToggleView)}  切换视角      {Key(BindingAction.Pulse)}  战术脉冲      {Key(BindingAction.Interact)}  补给与交互":
                mission.Duration<14?$"{Key(BindingAction.Primary)}  步枪      {Key(BindingAction.Secondary)}  霰弹枪      {Key(BindingAction.Magnetic)}  电磁炮  ·  按住蓄力      {Key(BindingAction.Maul)}  振击锤":
                $"{Key(BindingAction.CycleGear)}  切换装置      {Key(BindingAction.Throw)}  投掷 · 按住瞄准      {Key(BindingAction.Knife)}  快刀      {Key(BindingAction.Deploy)}  部署 K4      {Key(BindingAction.Guard)}  回涌盾";
            if(tipBox.text!=label){tipBox.text=label;FitTip(tipWidth);}
        }
    }
    internal static string RotorHint(string toss,string cycle,bool flying,bool returning,float recovery,int count,
        TacticalAction action,bool committed,bool help=true)
    {
        // A second press is valid during the throw follow-through. Don't
        // replace that prompt with the generic empty counter or animation.
        if(flying)return returning?"横移可改变回程":"再按 "+toss+" 召回";
        if(recovery>0f)return VisorLogic.RotorStatus($"{Mathf.CeilToInt(10*recovery)*.1f:0.0} 秒后可投",cycle,help);
        if(count<=0)return VisorLogic.RotorStatus("前往补给柜",cycle,help);
        if(action==TacticalAction.Knife)return "挥击";
        if(action==TacticalAction.Throw)return committed?"前方受阻":"投掷中";
        return help?cycle+" 切换    再按 "+toss+" 召回":"";
    }
    internal static string ProjectorText(string key,float active,float readyIn,ProjectorIssue issue)
    {
        string state=issue!=ProjectorIssue.None && issue!=ProjectorIssue.Charging?ProjectorField.Explain(issue):
            active>0?$"运作 {Mathf.CeilToInt(active)} 秒":
            readyIn>0?$"冷却 {Mathf.CeilToInt(readyIn)} 秒":"链弧就绪";
        return key+"  K4  "+state;
    }
    private bool Nearest(Vector3 from,out Vector3 at,out bool otherFloor)
    {
        float closest=float.PositiveInfinity;
        Vector3 choice=default;
        bool away=false;
        void Offer(Vector3 world,bool alternate)
        {
            float d=(world-from).sqrMagnitude+(alternate?10000:0);
            if(d>=closest)return;
            closest=d;
            choice=world;
            away=alternate;
        }
        var group=mission.Encounter;
        for(int i=0;group && i<group.ActorCount;i++)
        {
            var unit=group.ActorAt(i);
            if(!unit || unit.State==EnemyState.Dead)continue;
            var p=unit.transform.position;
            Offer(p,mission.Tide && Mathf.Abs(from.y-p.y+1)>3.15f);
        }
        if(mission.BossActive)Offer(mission.Warden.transform.position,false);
        if(MissionSession.Mode==ArenaMode.Sweep && mission.LiveTurrets>0)
            for(int i=0;i<2;i++)
            {
                var turret=mission.Cooling.Sentry(i);
                if(turret && !turret.Disabled && !turret.PoweredDown)Offer(turret.Source-Vector3.up,false);
            }
        at=choice;
        otherFloor=away;
        return float.IsFinite(closest);
    }
    private Vector2 PositionMarker(VisualElement item,Vector3 anchor,float width,float height)
    {
        var viewport=OperatorCamera.Display(player).WorldToViewportPoint(anchor);
        var at=VisorProjection.Place(viewport,width,height,GameSettings.Current.hudScale);
        if(item==objective && attacks.Offscreen>0)at=attacks.ClearObjective(at,new Vector2(width*.5f,height*.5f));
        var center=new Vector2(width*.5f,height*.5f);
        at=VisorProjection.ClearSight(at,center);
        if(liftArrows!=DodgeAxis.Unspecified && (at-center).sqrMagnitude<91*91)
            at=center+(at-center).normalized*91;
        Move(item,at.x-24,at.y-24);
        return at;
    }
}
