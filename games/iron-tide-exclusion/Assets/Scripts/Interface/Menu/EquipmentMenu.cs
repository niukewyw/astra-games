using UnityEngine;
using UnityEngine.UIElements;

public sealed partial class ProductMenuController
{
    private InspectionStage bench;
    private bool heldModel,panModel;
    private Vector2 previousMouse;
    private float handSpeed;

    private void CloseBench()
    {
        CloseExhibit();
        heldModel=panModel=false;
        bench?.Dispose();
        bench=null;
    }

    private void UpdateBench()
    {
        Vector2 cursor=Vector2.zero;
        if(!bypass && !menuProbe && !view.InDialog && section==Section.Commands)
            cursor=new Vector2(Input.mousePosition.x/Mathf.Max(1,Screen.width)*2-1,
                               Input.mousePosition.y/Mathf.Max(1,Screen.height)*2-1);
        var seconds=Time.unscaledDeltaTime;
#if UNITY_EDITOR || TIDE_QA
        // During a paused title Unity reports wall time here, even with fixed-step capture.
        // A null-device run drives the same camera at a repeatable 60 ticks per second.
        if(exhibitProbe && SystemInfo.graphicsDeviceType==UnityEngine.Rendering.GraphicsDeviceType.Null)
            seconds=1f/60;
#endif
        bench.Advance(seconds,cursor);
    }

    private void InspectWeapon()
    {
        if(bench==null)return;
        section=Section.Inspect;
        changedFrame=Time.frameCount;
        heldModel=panModel=false;
        view.Sounds.Lift(true);
        bench.Inspect(true);
        Equipment();
    }

    private void EndInspection()
    {
        heldModel=panModel=false;
        view.Sounds.Lift(false);
        bench?.Inspect(false);
        Commands("inspect");
    }

    private void Equipment()
    {
        var profile=bench.Profile;
        view.Build(profile.displayName,profile.designation,inspecting:true);
        InspectionSkin(Resources.Load<StyleSheet>("TacticalExhibit"),true);
        view.Body.AddToClassList("equipment");
        var choices=MenuView.Box(view.Body,"weapon-picks");
        for(int i=0;i<bench.Count;i++)
        {
            int slot=i;
            var weapon=PlayerController.Instance.Weapon.ProfileAt(i);
            string name=weapon.designation;
            int slash=name.LastIndexOf('/');
            string code=slash<0?weapon.displayName:name.Substring(slash+1).Trim();
            void Select()=>PickWeapon(slot);
            var button=MenuView.Button(choices,"weapon-slot-"+i,"weapon-pick",Select);
            if(i!=0)button.AddToClassList("following");
            button.EnableInClassList("active",i==bench.Slot);
            button.Add(new ExhibitMark(i==0?ExhibitMark.Symbol.Prism:
                i==1?ExhibitMark.Symbol.Caldera:ExhibitMark.Symbol.Magnet));
            var label=MenuView.Box(button,"weapon-id");
            label.pickingMode=PickingMode.Ignore;
            MenuView.Text(label,(i+1).ToString(),"lens-key");
            MenuView.Text(label,code,"pick-label");
            view.Register(button,Select,code+"  "+weapon.displayName+"   ·   "+(i==bench.Slot?"复位当前武器":"切换武器"),
                step=>view.SelectKey("weapon-slot-"+InspectionControls.Adjacent(slot,bench.Count,step)));
        }
        MenuView.Text(view.Body,bench.Magnetic?"蓄能电磁炮":profile.Heavy?"泵动霰弹枪":"全自动步枪","weapon-type");
        var sheet=MenuView.Box(view.Body,"data-sheet");
        void Entry(string title,string value)
        {
            var row=MenuView.Box(sheet,"spec-row");
            MenuView.Text(row,title,"spec-title");
            MenuView.Text(row,value,"spec-value");
        }
        Entry("装弹量",profile.capacity+" 发");
        if(bench.Magnetic)
        {
            Entry("满蓄耗时",$"{M6Charge.Seconds:0.##} s");
            Entry("单发伤害",$"{M6Discharge.Damage(0,0):0} – {M6Discharge.Damage(1,0):0}");
            Entry("满蓄穿透","最多 "+M6Discharge.TargetLimit(1)+" 个目标");
        }
        else
        {
            Entry("射速",Mathf.RoundToInt(60f/profile.interval)+" 发 / 分");
            Entry("近距伤害",profile.projectiles==1?profile.damage.ToString("0.#"):$"{profile.damage:0.#} × {profile.projectiles}");
            Entry("伤害衰减起点",$"{profile.falloffStart:0.#} m");
        }
        Entry("装填耗时",$"{profile.reloadSeconds:0.##} s");
        LensCommand("cycle-model","切换武器",ChangeEquipment,"下一把为"+bench.Next.displayName+"，Shift + Tab 反向切换。","Tab",
            ExhibitMark.Symbol.Cycle);
        LensCommand("reset-model","复位",ResetWeapon,"恢复初始角度、位置和缩放。","R",ExhibitMark.Symbol.Reset);
        LensCommand("rack","收起武器",EndInspection,"返回主界面。","Esc",ExhibitMark.Symbol.Back);
        view.SelectKey("weapon-slot-"+bench.Slot);
        view.Guide("1 / 2 / 3  选枪      Tab  切换武器");
    }

    private void ResetWeapon()
    {
        heldModel=panModel=false;
        bench?.ResetPose();
    }

    private void ChangeEquipment()=>PickWeapon(bench.Slot+1,true);

    private void PickWeapon(int index,bool cycling=false)
    {
        if(bench==null || !bench.Inspecting)return;
        heldModel=panModel=false;
        view.Sounds.Press();
        if(index==bench.Slot)
        {
            ResetWeapon();
            view.SelectKey("weapon-slot-"+bench.Slot);
            return;
        }
        bench.Select(index);
        Equipment();
        if(cycling)view.SelectKey("cycle-model");
        changedFrame=Time.frameCount;
    }

    private bool Manipulate()
    {
        if(Input.GetKeyDown(KeyCode.Tab))
        {
            bool reverse=Input.GetKey(KeyCode.LeftShift)||Input.GetKey(KeyCode.RightShift);
            PickWeapon(bench.Slot+(reverse?-1:1),true);
            return true;
        }
        for(int i=0;i<bench.Count;i++)
            if(Input.GetKeyDown((KeyCode)((int)KeyCode.Alpha1+i)) ||
               Input.GetKeyDown((KeyCode)((int)KeyCode.Keypad1+i)))
            {PickWeapon(i);return true;}
        if(Input.GetKeyDown(KeyCode.R)) {ResetWeapon();return true;}
        if(Input.GetKeyDown(KeyCode.Escape)) {EndInspection();return true;}
        if(MoveInspectionFocus())return true;
        float dt=Mathf.Clamp(Time.unscaledDeltaTime,.001f,.05f);
        static float Axis(KeyCode a,KeyCode b) => (Input.GetKey(a)?1:0)-(Input.GetKey(b)?1:0);
        Vector2 p=Input.mousePosition;
        bool outside=OnModel(p);
        if(Input.GetMouseButtonDown(1) && outside)
        {
            previousMouse=p;
            bench.Spin(0);
            heldModel=false;
            panModel=true;
        }
        if(panModel)
        {
            if(Input.GetMouseButton(1))
            {
                bench.Pan((p-previousMouse)/Mathf.Max(1,Screen.height));
                previousMouse=p;
            }
            else panModel=false;
        }
        if(!panModel && Input.GetMouseButtonDown(0) && outside)
        {
            previousMouse=p;
            handSpeed=0;
            heldModel=true;
            bench.Spin(0);
        }
        if(heldModel)
        {
            if(!Input.GetMouseButton(0))
            {
                heldModel=panModel=false;
                bench.Spin(handSpeed);
            }
            else
            {
                Vector2 degrees=(p-previousMouse)*(175f/Mathf.Max(1,Screen.height));
                handSpeed=Mathf.Lerp(handSpeed,-degrees.x/dt,1-Mathf.Exp(-dt*25));
                bench.Turn(degrees);
                previousMouse=p;
            }
        }
        Vector2 direction=new Vector2(Axis(KeyCode.D,KeyCode.A),Axis(KeyCode.W,KeyCode.S));
        float roll=Axis(KeyCode.E,KeyCode.Q);
        if(direction.sqrMagnitude>.01f || Mathf.Abs(roll)>.01f)
        {
            bench.Turn(direction*(98*dt),roll*97*dt);
            return true;
        }
        float zoom=Axis(KeyCode.Equals,KeyCode.Minus)+Axis(KeyCode.KeypadPlus,KeyCode.KeypadMinus);
        bench.Magnify((outside?Input.mouseScrollDelta.y*.105f:0)+zoom*.89f*dt);
        return false;
    }
}
