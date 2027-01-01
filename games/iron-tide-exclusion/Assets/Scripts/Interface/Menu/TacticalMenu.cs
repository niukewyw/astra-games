using System;
using UnityEngine;
using UnityEngine.UIElements;

public sealed partial class ProductMenuController
{
    private TacticalStage exhibit;
    private Label exhibitDescription;
    private Button[] exhibitPresets;
    private bool exhibitProbe;
    private int encounterPage;
    private int catalogFocus=-1;

    private void BeginExhibit()
    {
        if(bench==null || exhibit!=null)return;
        var skin=Resources.Load<StyleSheet>("TacticalExhibit");
        if(!skin)throw new InvalidOperationException("Tactical exhibit styles missing");
        bench.Cover(true);
        heldModel=panModel=false;
        try
        {
            exhibit=new TacticalStage(PlayerController.Instance.Weapon.Rig,bench.Camera.depth);
            section=Section.Exhibit;
            view.Sounds.Lift(true);
            ShowExhibit(skin);
        }
        catch
        {
            CloseExhibit();
            Commands("exhibit");
            throw;
        }
    }

    private void CloseExhibit()
    {
        if(exhibit==null)return;
        heldModel=panModel=false;
        exhibit.Dispose();
        exhibit=null;
        exhibitDescription=null;
        exhibitPresets=null;
        bench?.Cover(false);
    }
    private void EndExhibit()
    {
        CloseExhibit();
        view.Sounds.Lift(false);
        Commands("exhibit");
    }

    private void PickExhibit(int page)
    {
        if(exhibit==null || exhibit.Section==page)return;
        if(page==1 && !exhibit.HasLauncher)return;
        heldModel=panModel=false;
        view.Sounds.Press();
        if(page==2)exhibit.ShowThreat(encounterPage);
        else exhibit.Select(page==1);
        ShowExhibit(Resources.Load<StyleSheet>("TacticalExhibit"));
    }

    private void TurnGuide(int direction)
    {
        if(exhibit==null || (!exhibit.InspectingThreat && !exhibit.InspectingGear))return;
        bool gear=exhibit.InspectingGear;
        int index=gear?GearSpecimen.Cycle(exhibit.GearIndex,direction):ThreatSpecimen.Cycle(encounterPage,direction);
        OpenEntry(index,(gear?"gear":"threat")+(direction>0?"-next":"-prev"));
    }

    private void OpenEntry(int index,string key)
    {
        if(exhibit==null || (!exhibit.InspectingThreat && !exhibit.InspectingGear))return;
        heldModel=panModel=false;
        view.Sounds.Press();
        bool gear=exhibit.InspectingGear;
        if(index==(gear?exhibit.GearIndex:encounterPage))
        {
            FrameExhibit(0);
            view.SelectKey(key);
            return;
        }
        if(gear)exhibit.ShowGear(index);
        else
        {
            exhibit.ShowThreat(index);
            encounterPage=index;
        }
        ShowExhibit(Resources.Load<StyleSheet>("TacticalExhibit"));
        view.SelectKey(key);
    }

    private void NextPage(int direction)
    {
        int next=(exhibit.Section+3+direction)%3;
        if(next==1 && !exhibit.HasLauncher)next+=direction;
        PickExhibit(next);
    }

    private void ShowExhibit(StyleSheet skin)
    {
        changedFrame=Time.frameCount;
        var gear=exhibit.InspectingGear?GearSpecimen.Guide[exhibit.GearIndex]:null;
        var entry=exhibit.Threat?.Info;
        view.Build("战术图鉴","TACTICAL FIELD GUIDE",inspecting:true);
        InspectionSkin(skin,false);
        view.Lane.EnableInClassList("operator-guide",entry==null && gear==null);
        view.Lane.EnableInClassList("enemy-guide",entry!=null);
        catalogFocus=-1;
        view.SelectionChanged+=choice=>catalogFocus=choice.userData is int slot?slot:-1;
        var bar=MenuView.Box(view.Body,"exhibit-tabs");
        void Tab(string key,string title,int id,string hint)
        {
            void Choose()=>PickExhibit(id);
            var button=MenuView.Button(bar,key,"exhibit-tab",Choose);
            button.EnableInClassList("active",exhibit.Section==id);
            if(id>0)button.AddToClassList("following");
            button.Add(new ExhibitMark(id==0?ExhibitMark.Symbol.Suit:id==1?
                ExhibitMark.Symbol.Kit:ExhibitMark.Symbol.Threat));
            MenuView.Text(button,title,"exhibit-label");
            view.Register(button,Choose,hint,NextPage);
        }
        Tab("exhibit-suit","作业服",0,"查看作业服、护甲与供气设备。");
        if(exhibit.HasLauncher)Tab("exhibit-kit","装备",1,"点击装备名称，直接查看对应实物。");
        Tab("exhibit-foes","敌情",2,"查看敌人动作和应对方法。");
        if(entry!=null || gear!=null)ExhibitIndex(gear!=null);
        MenuView.Text(view.Body,entry?.Title??gear?.Title??"F17 密闭作业服","exhibit-title");
        exhibitDescription=MenuView.Text(view.Body,"","exhibit-copy");
        var strip=MenuView.Box(view.Body,"exhibit-split");
        MenuView.Text(strip,"观察位置","detail-heading");
        void Reset()
        {
            view.Sounds.Press();
            FrameExhibit(0);
        }
        var reset=MenuView.Button(strip,"exhibit-reset","detail-reset",Reset);
        reset.Add(new ExhibitMark(ExhibitMark.Symbol.Reset));
        MenuView.Text(reset,"复位","exhibit-label");
        MenuView.Text(reset,"R","lens-key");
        view.Register(reset,Reset,"恢复整体视角、初始位置和缩放。");
        exhibitPresets=new Button[3];
        string[] points=entry?.Labels??gear?.Labels??new[]{"全身","面罩","背部供气"};
        for(int i=0;i<points.Length;i++)
        {
            int point=i;
            string id="exhibit-focus-"+i;
            string hint=entry==null?"切换观察角度和缩放。":point==1?"查看预警姿态和应对方法。":"查看结构和战术要点。";
            if(gear?.Pod==true)
                hint=$"{HeliosUI.KeyName(BindingAction.Throw)} 快投，按住瞄准，{HeliosUI.KeyName(BindingAction.CycleGear)} 收回。";
            if(entry?.Id==ThreatSpecimen.Kind.Ram)
                hint=point switch
                {
                    0=>"认准橙色前甲和四条机械腿。猎犬只会近身冲撞。",
                    1=>$"正对猎犬时，按 {HeliosUI.KeyName(BindingAction.MoveLeft)} 或 {HeliosUI.KeyName(BindingAction.MoveRight)} 横移。",
                    _=>"实墙能拦下猎犬。等它停稳再探身还击。"
                };
            if(entry?.Id==ThreatSpecimen.Kind.Mantle)
                hint=point switch
                {
                    0=>$"战斗中按 {HeliosUI.KeyName(BindingAction.Pulse)} 发出脉冲，隔墙无法开甲。",
                    1=>"看地面的扇形预警。锁定后，压波不会再跟着你转向。",
                    _=>$"投出 R8 后，松开再按 {HeliosUI.KeyName(BindingAction.Throw)} 提前召回。"
                };
            var icon=i==0?ExhibitMark.Symbol.Orbit:
                entry==null && gear==null?(i==1?ExhibitMark.Symbol.Helmet:ExhibitMark.Symbol.Supply):
                i==1?ExhibitMark.Symbol.Target:ExhibitMark.Symbol.Detail;
            exhibitPresets[i]=LensCommand(id,points[i],()=>FrameExhibit(point),hint,(i+1).ToString(),icon);
        }
        LensCommand("exhibit-close","返回",EndExhibit,"收起图鉴，返回主界面。","Esc",ExhibitMark.Symbol.Back);
        view.SelectKey(entry!=null?"exhibit-foes":gear!=null?"exhibit-kit":"exhibit-suit");
        SetExhibitFocus(0);
        view.Guide(entry==null && gear==null?"Tab  换页      1 / 2 / 3  选视角":
            "Tab  换页     PgUp / PgDn  "+(gear!=null?"换装备":"换敌人"));
    }

    private void ExhibitIndex(bool gear)
    {
        int index=gear?exhibit.GearIndex:encounterPage;
        int count=gear?GearSpecimen.Guide.Length:ThreatSpecimen.Guide.Length;
        string prefix=gear?"gear":"threat";
        var strip=MenuView.Box(view.Body,"threat-page");
        if(gear)strip.AddToClassList("gear-page");
        void Arrow(string id,int dir,string title)
        {
            void Turn()=>TurnGuide(dir);
            var button=MenuView.Button(strip,prefix+id,"threat-turn",Turn);
            if(dir<0)button.Add(new MenuChevron(true));
            MenuView.Text(button,title,"exhibit-label");
            if(dir>0)button.Add(new MenuChevron());
            view.Register(button,Turn,gear?"左右切换装备。":"左右切换敌人。",TurnGuide);
        }
        Arrow("-prev",-1,gear?"上一件":"上一个");
        MenuView.Text(strip,$"{index+1:00} / {count:00}","exhibit-caption");
        Arrow("-next",1,gear?"下一件":"下一个");

        VisualElement row=null;
        for(int i=0;i<count;i++)
        {
            if(i%3==0)row=MenuView.Box(view.Body,"entry-line");
            int slot=i;
            var title=gear?GearSpecimen.Guide[slot].Title:ThreatSpecimen.Guide[slot].Title;
            string key=prefix+"-slot-"+slot;
            void Pick()=>OpenEntry(slot,key);
            var item=MenuView.Button(row,key,"entry-pick",Pick);
            item.userData=slot;
            if(i%3!=0)item.AddToClassList("following");
            item.EnableInClassList("active",slot==index);
            MenuView.Text(item,InspectionControls.ShortTitle(title),"pick-label");
            view.Register(item,Pick,title+"   ·   "+(slot==index?"回到整体视角":"查看实物"),
                step=>view.SelectKey(prefix+"-slot-"+InspectionControls.Adjacent(slot,count,step)));
        }
    }

    private void FrameExhibit(int point)
    {
        heldModel=panModel=false;
        exhibit.View(point);
        SetExhibitFocus(point);
    }

    private void SetExhibitFocus(int point)
    {
        for(int i=0;i<exhibitPresets.Length;i++)
            exhibitPresets[i].EnableInClassList("active",point==i);
        exhibitDescription.text=exhibit.InspectingThreat?exhibit.Threat.Info.Details[point]:
            exhibit.InspectingGear?GearSpecimen.Guide[exhibit.GearIndex].Describe(point,GameSettings.Current):point switch
        {
            1=>"头盔外壳包住两侧通信模块，下颌留有滤气口。",
            2=>"左侧气瓶经软管接入背架。两条蓝灯下方是回风栅。",
            _=>"按 "+HeliosUI.KeyName(BindingAction.ToggleView)+" 切换视角，第三人称下按 "+HeliosUI.KeyName(BindingAction.SwapShoulder)+" 换肩。"
        };
    }

    private bool HandleExhibit()
    {
        if(exhibit==null)return false;
        if(Input.GetKeyDown(KeyCode.Escape)){EndExhibit();return true;}
        if(Input.GetKeyDown(KeyCode.Tab))
        {
            NextPage(Input.GetKey(KeyCode.LeftShift)||Input.GetKey(KeyCode.RightShift)?-1:1);
            return true;
        }
        if(exhibit.InspectingThreat || exhibit.InspectingGear)
        {
            if(Input.GetKeyDown(KeyCode.PageUp)){TurnGuide(-1);return true;}
            if(Input.GetKeyDown(KeyCode.PageDown)){TurnGuide(1);return true;}
        }
        if(Input.GetKeyDown(KeyCode.R)){FrameExhibit(0);view.SelectKey("exhibit-focus-0");return true;}
        if(MoveInspectionFocus())return true;
        for(int i=0;i<3;i++)
            if(Input.GetKeyDown((KeyCode)((int)KeyCode.Alpha1+i)) ||
               Input.GetKeyDown((KeyCode)((int)KeyCode.Keypad1+i)))
            {
                FrameExhibit(i);
                view.SelectKey("exhibit-focus-"+i);
                return true;
            }
        float dt=Mathf.Clamp(Time.unscaledDeltaTime,.001f,.05f);
        float pixels=Mathf.Max(1,Screen.height);
        Vector2 cursor=Input.mousePosition;
        bool outside=OnModel(cursor);
        if(outside && (Input.GetMouseButtonDown(0) || Input.GetMouseButtonDown(1)))
        {
            previousMouse=cursor;
            panModel=Input.GetMouseButtonDown(1);
            heldModel=!panModel;
            handSpeed=0;
            exhibit.Spin(0);
        }
        if(heldModel || panModel)
        {
            if(Input.GetMouseButton(heldModel?0:1))
            {
                var delta=(cursor-previousMouse)/pixels;
                previousMouse=cursor;
                float turn=-delta.x*232;
                if(panModel)exhibit.Pan(new Vector2(delta.x*pixels/Mathf.Max(1,Screen.width),delta.y));
                else
                {
                    handSpeed=Mathf.Lerp(handSpeed,turn/dt,1-Mathf.Exp(-dt*25));
                    exhibit.Adjust(turn,0,delta.y*(exhibit.Section!=0?147:71),0);
                }
            }
            else
            {
                if(heldModel)exhibit.Spin(handSpeed);
                heldModel=panModel=false;
            }
        }
        static float Key(KeyCode a,KeyCode b)=>(Input.GetKey(a)?1:0)-(Input.GetKey(b)?1:0);
        float x=Key(KeyCode.D,KeyCode.A),y=Key(KeyCode.W,KeyCode.S);
        float pitch=Key(KeyCode.E,KeyCode.Q);
        float zoom=Key(KeyCode.Equals,KeyCode.Minus)+Key(KeyCode.KeypadPlus,KeyCode.KeypadMinus);
        float wheel=outside?Input.mouseScrollDelta.y:0;
        if(x!=0 || y!=0 || zoom!=0 || pitch!=0 || wheel!=0)
        {
            float lift=exhibit.InspectingThreat?exhibit.Threat.Span*.63f:
                exhibit.Handheld!=null?exhibit.Handheld.Span*.63f:exhibit.Launcher?.38f:1.02f;
            exhibit.Adjust(-x*dt*111,y*dt*lift,pitch*dt*73,
                dt*zoom*.69f+wheel*.092f);
            return true;
        }
        return false;
    }
}
