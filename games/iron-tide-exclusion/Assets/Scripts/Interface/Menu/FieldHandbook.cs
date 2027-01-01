using System;
using UnityEngine;
using UnityEngine.UIElements;
using static MenuView;
using A=BindingAction;

/// <summary>Small, independent chapters. Resolve every binding when the manual is opened.</summary>
internal sealed class FieldHandbook
{
    internal readonly struct Lesson
    {
        internal readonly string Subject,Detail;
        internal readonly int Map;
        internal readonly A[] Keys;
        internal Lesson(string title,string text,params A[] keys)
        {
            Subject=title;Detail=text;Keys=keys;Map=-1;
        }
        internal Lesson(int map,string text)
        {
            Map=map;Subject=MissionSession.NameOf(MissionSession.MapAt(map));Detail=text;Keys=Array.Empty<A>();
        }
    }
    internal sealed class Chapter
    {
        internal readonly string Name,Hint;
        internal readonly Lesson[] Rows;
        internal Chapter(string name,string hint,params Lesson[] rows){Name=name;Hint=hint;Rows=rows;}
    }

    internal static Chapter[] Chapters()=>new[]
    {
        new Chapter("战局规则","在「选择战区」里随时更换模式。所有地图都已开放。",
            new Lesson("全域清剿","击破整片战区的敌人。最后一个目标可能在上方，留意屏幕边缘的方向标记。"),
            new Lesson("浪潮生存",$"守住 {ArenaRules.Waves} 波敌人。休整有 {ArenaRules.RestSeconds:0} 秒，可以换弹、补给或重新布防。"),
            new Lesson("区域压制","按 A、B、C 顺序站进光圈。圈内有敌人或你离开光圈时暂停计时，进度保留。"),
            new Lesson("计分方式","击破敌人可以得分，守住一波或占领一区有额外得分。获胜后，剩余生命和完成速度也计分。"),
            new Lesson("暂停战斗","查看弹药和任务进度。窗口失焦也会暂停，恢复时需要重新按下开火键。",A.Pause)),
        new Chapter("移动与视角","第三人称看得见目标时，准星与枪口之间仍可能有掩体。",
            new Lesson("移动","按前、左、后、右移动。敌人锁定时横移，避免沿着射线后退。",A.MoveForward,A.MoveLeft,A.MoveBackward,A.MoveRight),
            new Lesson("冲刺与跳跃","奔跑会惊动附近的机器。在开阔地冲刺，接近掩体时留出刹停的距离。",A.Sprint,A.Jump),
            new Lesson("蹲伏","利用低矮掩体，减少暴露在敌人火力下的时间。",A.Crouch),
            new Lesson("左右探身","按住向左或向右探身，松开回正。先看清墙角外的情况。",A.LeanLeft,A.LeanRight),
            new Lesson("视角与换肩","切换第一人称和过肩视角。过肩时可换到另一侧观察。",A.ToggleView,A.SwapShoulder)),
        new Chapter("主武器","每把枪独立计弹。暂停时可看到另外两把枪还有多少弹药。",
            new Lesson("棱镜步枪","按住开火连射，短点射适合远距离压制。",A.Primary),
            new Lesson("熔炉霰弹枪","近距离守住拐角。打一发后先回到掩体后面。",A.Secondary),
            new Lesson("磁轨电磁炮",$"按住开火蓄力，松开即发。{M6Charge.Seconds:0.0} 秒蓄满后自动开火，最多贯穿三个目标。",A.Magnetic),
            new Lesson("瞄准与开火","先瞄准，再开火。射线遇到实墙时无法穿透。",A.Aim,A.Fire),
            new Lesson("换弹与切枪","换装弹匣，或直接换到下一件主武器。",A.Reload,A.ChangeWeapon)),
        new Chapter("快刀与振击锤","重击脚边的地面可以震到身侧的敌群，冲击波不会伤害自己。",
            new Lesson("快刀","快速切出近战攻击，适合对付贴身目标。",A.Knife),
            new Lesson("取出振击锤","再按一次收回 D8。用刀、投掷或举盾后仍会回到持锤状态。",A.Maul),
            new Lesson("连续挥击","按住交替打出正手与反手，准星两侧也能扫到敌人。",A.Fire),
            new Lesson("蓄力与取消","按住瞄准键蓄力，松开重击。要中止时按切换装置键。打中墙、地面或敌人才能产生冲击波。",A.Aim,A.CycleGear),
            new Lesson("检视","空闲时翻转振击锤。手持主武器时也能检视。",A.Inspect)),
        new Chapter("投掷与召回","磁返轮飞出后再横移，回程就能从不同方向命中同一目标。",
            new Lesson("切换与投出","轮换投掷物，轻按投掷快速出手。",A.CycleGear,A.Throw),
            new Lesson("预览与取消","手雷、A4 和 L5 都可按住投掷查看落点。松开投出，按切换装置收回。",A.Throw,A.CycleGear),
            new Lesson("脉冲手雷","用爆炸打击成群的敌人。投出前确认自己能离开爆炸范围。"),
            new Lesson("电弧与诱饵","A4 用电弧打断敌人动作。L5 发声引开追兵，为换弹和撤离留出时间。"),
            new Lesson("磁返轮","R8 碰墙或飞到最远处会自动返回。投出后松开再按可提前召回，回程撞墙要重新补领。",A.Throw)),
        new Chapter("投射器与盾","举盾会挡住正面攻击。先瞄准再松手，朝前方反击。",
            new Lesson("布置投射器","在前方平地放下 K4。狭窄的入口适合拦住靠拢的敌群。",A.Deploy),
            new Lesson("链式电弧",$"首个目标必须在 {ArcProjector.Radius:0} 米内，最多串联 {ArcProjector.Links} 个目标。实墙会切断电弧。"),
            new Lesson("举起回涌盾",$"按住 T6 操作键，迎向敌人的攻击。最长防护 {T6Guard.Hold:0.0} 秒。",A.Guard),
            new Lesson("及时格挡","来袭前一刻举盾，挡住攻击可多亮两格。侧后方的来袭和地面蒸汽无法用来充能。"),
            new Lesson("释放反击","有能量时朝敌群松开举盾键，把能量转成扇形冲击。空盾收回冷却较短。")),
        new Chapter("脉冲与补给","换弹、拾取装备和操作机关时都要留意周围。",
            new Lesson("战术脉冲","探测周围敌人，干扰部分机械的瞄准与锁定。遇到盾鳐还能让它短暂开甲。",A.Pulse),
            new Lesson("绿色补给柜","靠近柜体，出现交互提示时使用。若 R8 回程撞墙，可在这里领回。",A.Interact),
            new Lesson("环境设备","同一个交互键也能操作阀门、电闸和潜水钟。靠近设备时查看屏幕提示。",A.Interact),
            new Lesson("操作提示","设置里的「辅助」可以关闭常驻按键提示。危险预警和当前动作反馈仍会保留。")),
        new Chapter("敌情与弱点","主菜单的「战术图鉴」可以旋转模型，查看敌人蓄力时的动作与弱点。",
            new Lesson("冲撞与扑咬","猎犬和熔甲虫会先锁定方向。收到预警后横移，瞄准熔甲虫的眼睛。"),
            new Lesson("巡察与维修","攻击巡察机两侧风扇之间的机身。看到绿色光束时，沿光束寻找维修机并优先打断。"),
            new Lesson("重装与迫击","重装守卫的两条枪臂交替开火。迫击炮会越过低矮掩体，先离开落点标记。"),
            new Lesson("盾鳐","离开压波扇区，瞄准竖瞳和粉色尾鳍。战术脉冲能让正面壳甲短暂失效。",A.Pulse),
            new Lesson("悬挂机械","巡检机的镜头两侧容易受损。吊运机需要先打破两侧红罐，再打腹部核心。")),
        new Chapter("铸站、潮汐与货港","打开地图时，数字键 1 至 6 可以直接选择战区。",
            new Lesson(0,"双向冷凝廊可以绕行。操作供液阀、回流阀和中央断路器，可停用悬挂巡检机。"),
            new Lesson(1,"北侧有升降机。战术脉冲可短暂停汽，打碎泄压柜管芯能永久停汽。"),
            new Lesson(2,"货箱能挡住低处的火力。吊运机会从上方攻击，优先找高掩体。")),
        new Chapter("熔峡、云海与深海","场上的设备并非都可直接启动。有些要通过射击供能。",
            new Lesson(3,"短桥预警后会向上排压，及时从桥面撤回岸边，或从两侧高台绕过。"),
            new Lesson(4,"集电环里悬着蓝色球芯。步枪命中三次即可充满，一旦有敌人暴露就会放电。"),
            new Lesson(5,"在两侧控制台升起潜水钟，打开中央通道。下降途中遇到人或设备，绞车会停下并回升。"))
    };

    private readonly MenuView menu;
    private readonly Chapter[] chapters;
    private readonly VisualElement page;
    private readonly Button[] entries;
    private int index=-1;
    internal FieldHandbook(MenuView menu,Action previous)
    {
        this.menu=menu;
        chapters=Chapters();
        entries=new Button[chapters.Length];
        menu.Lane.AddToClassList("field-manual");
        var rail=Box(menu.Body,"manual-contents");
        page=Box(menu.Body,"lesson");
        menu.SelectionChanged+=Focus;
        for(int i=0;i<chapters.Length;i++)
        {
            int n=i;
            string key="read-"+i;
            void Open()=>menu.SelectKey(key);
            var row=entries[i]=Button(rail,key,"reading",Open);
            Text(row,(n+1).ToString("00"),"manual-index");
            Text(row,chapters[n].Name,"chapter-title");
            menu.Register(row,Open,chapters[n].Hint,step=>Turn(step));
        }
        void Back(){menu.Sounds.Press();previous();}
        var back=Button(menu.Lane,"back","page-back",Back);
        back.Add(new FleetIcon("back"));
        Text(back,"返回","back-text");
        menu.Register(back,Back,"关闭作战手册。");
        menu.Hotkeys(("↑ ↓","切换主题"),("1 – 9 / 0","直接查看"),("Esc","返回"));
    }
    private void Turn(int delta)
    {
        int next=(index+delta+entries.Length)%entries.Length;
        menu.SelectKey(entries[next].name);
    }
    private void Focus(VisualElement entry)
    {
        if(entry is not Button button)return;
        int slot=Array.IndexOf(entries,button);
        if(slot<0 || index==slot)return;
        if(index>=0)entries[index].RemoveFromClassList("reading-now");
        index=slot;
        button.AddToClassList("reading-now");
        var chapter=chapters[slot];
        page.Clear();
        var head=Box(page,"lesson-head");
        Text(head,chapter.Name,"lesson-title");
        if(slot<8)head.Add(new TacticSketch(slot));
        else Text(head,slot==8?"01    /    02    /    03":"04    /    05    /    06","region-set");
        foreach(var entryRow in chapter.Rows)
        {
            var row=Box(page,"lesson-line");
            if(entryRow.Map>=0)
            {
                row.AddToClassList("lesson-location");
                var map=Box(row,"lesson-photo");
                map.style.backgroundImage=new StyleBackground(Resources.Load<Texture2D>("Maps/"+MissionSession.MapAt(entryRow.Map)));
            }
            var what=Box(row,"lesson-action");
            Text(what,entryRow.Subject,"lesson-name");
            if(entryRow.Keys.Length>0)
            {
                var keys=Box(what,"lesson-keys");
                foreach(var action in entryRow.Keys)
                {
                    var key=GameSettings.Current.Binding(action);
                    string name=HeliosUI.KeyName(key);
                    if(name.Length>5 || entryRow.Keys.Length>2)name=HeliosUI.Glyph(key);
                    Text(keys,name,"lesson-key");
                }
            }
            Text(row,entryRow.Detail,"lesson-text");
        }
    }
}
