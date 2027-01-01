using UnityEngine;
using UnityEngine.UIElements;
using static MenuView;
using static ProductMenuController;

internal static class RoundPanel
{
    internal static string Success(ArenaMode mode)=>mode switch
    {
        ArenaMode.Survival=>"守住战区",
        ArenaMode.Control=>"全区控制",
        _=>"战区肃清"
    };

    internal static string Progress(ArenaMode mode,int waves,int sectors,int remaining,bool won)
    {
        if(mode==ArenaMode.Survival)return $"已守住  {waves} / {ArenaRules.Waves}  波";
        if(mode==ArenaMode.Control)return $"已控制  {sectors} / {ArenaRules.Areas}  区";
        return won?"全域目标已清除":$"剩余目标  {remaining}";
    }

    internal static string Accuracy(int hits,int attempts)
    {
        if(attempts<=0)return "—";
        int fraction=Mathf.Clamp(Mathf.RoundToInt(100f*hits/attempts),0,100);
        return $"{fraction}%";
    }

    internal static void Bind(MenuView menu,MissionDirector round,PlayerController actor,bool final)
    {
        // Freeze the live scene wherever the last frame was composed. Only the
        // summary plate and navigation sit above the existing paused camera.
        menu.Lane.AddToClassList("round-menu");
        menu.Lane.EnableInClassList("finished",final);
        var shade=new VisualElement { pickingMode=PickingMode.Ignore };
        shade.AddToClassList("round-veil");
        menu.Root.Insert(0,shade);
        if(!round || !actor || !actor.Weapon)return;
        var mode=MissionSession.Mode;
        var guns=actor.Weapon;
        var points=round.Breakdown;
        if(final)
        {
            var mark=Box(menu.Body,"outcome");
            mark.EnableInClassList("lost",!round.Victory);
            mark.Add(new FleetIcon(round.Victory?"shield":"warning"));
            Text(mark,Progress(mode,round.WavesCleared,round.Areas,round.EnemiesLeft,round.Victory),"outcome-tag");
            if(round.NewBest)Text(menu.Body,"个人最佳纪录已更新","round-best");
            if(!string.IsNullOrEmpty(round.RecordNotice))Text(menu.Body,round.RecordNotice,"round-error");
        }
        var sheet=Box(menu.Root,"round-sheet");
        sheet.name=final?"round-receipt":"round-status";
        sheet.pickingMode=PickingMode.Ignore;
        sheet.EnableInClassList("finished",final);
        var head=Box(sheet,"summary-head");
        head.Add(new FleetIcon(final?"scores":DeploymentPanel.ModeIcon(mode)));
        Text(head,final?"作战结算":"当前目标","summary-caption");
        Text(head,FormatDuration(round.Duration),"elapsed");
        if(final)
        {
            var score=Box(sheet,"score-total");
            Text(score,points.Total.ToString("N0"),"earned");
            Text(score,"分","point-unit");
            if(!round.Victory)Text(score,"未计通关奖励","no-bonus");
            else if(round.NewBest)score.Add(new FleetIcon("record"));
            var fields=Box(sheet,"mission-numbers");
            void Number(string label,string value)
            {
                var col=Box(fields,"mission-field");
                Text(col,label,"field-name");
                Text(col,value,"field-count");
            }
            Number("击破",round.DisabledEnemies.ToString());
            Number("装置击破",actor.Kit.Eliminations.ToString());
            Number("命中率",Accuracy(guns.Hits,guns.Shots));
            var tally=Box(sheet,"score-detail");
            void Add(string label,int amount)
            {
                var row=Box(tally,"score-row");
                Text(row,label,"row-name");
                Text(row,amount.ToString("N0"),"row-points");
            }
            Add("目标击破",points.Combat);
            Add("特殊目标加分",points.Special);
            if(mode!=ArenaMode.Sweep)Add(mode==ArenaMode.Control?"区域控制":"防守波次",points.Progress);
            if(round.Victory)
            {
                Add("通关基础分",points.Clear);
                Add("剩余生命",points.Health);
                Add("速度奖励",points.Speed);
            }
            else Text(tally,FailureTip(mode,round.Wave,round.ActiveArea),"next-time");
            Text(sheet,$"开火 {guns.Shots:N0} 次    命中 {guns.Hits:N0} 次","summary-foot");
        }
        else
        {
            Text(sheet,Progress(mode,round.WavesCleared,round.Areas,round.EnemiesLeft,false),"summary-progress");
            string objective=mode switch
            {
                ArenaMode.Control=>$"{(char)('A'+round.ActiveArea)} 区  {Mathf.FloorToInt(100*round.Capture)}%    "+
                    (round.Contested?"先清除占领区内的敌人。":"进入光圈并守住据点。"),
                ArenaMode.Survival=>round.Resting?$"正在休整。下一波在 {Mathf.CeilToInt(round.RestTime)} 秒后到来。":
                    $"第 {round.Wave} 波    剩余 {round.EnemiesLeft} 个目标。",
                _=>MissionSession.Rule(mode)
            };
            Text(sheet,objective,"summary-goal");
            var live=Box(sheet,"status-line");
            Text(live,$"生命  {Mathf.CeilToInt(actor.CurrentHealth)}","summary-life");
            Text(live,$"击破  {round.DisabledEnemies}","summary-kills");
            Text(live,$"{round.Score:N0} 分","summary-points");
            var store=Box(sheet,"round-storage");
            bool maul=actor.Kit && actor.Kit.Maul.Equipped;
            for(int slot=0;slot<guns.SlotCount;slot++)
            {
                var line=Box(store,"gun-state");
                line.EnableInClassList("hot",!maul && guns.CurrentSlot==slot);
                line.Add(new ExhibitMark(slot==2?ExhibitMark.Symbol.Magnet:slot==1?ExhibitMark.Symbol.Caldera:ExhibitMark.Symbol.Prism));
                Text(line,guns.ProfileAt(slot).displayName,"gun-name");
                Text(line,$"{guns.RoundsIn(slot)}  /  {guns.ReserveIn(slot)}","gun-stock");
            }
            if(maul)
            {
                var line=Box(store,"gun-state");
                line.AddToClassList("hot");
                line.Add(new ExhibitMark(ExhibitMark.Symbol.Maul));
                Text(line,"D8 振击锤","gun-name");
                Text(line,"已装备","gun-stock");
            }
            Text(sheet,MissionSession.Terrain(MissionSession.MissionId),"summary-foot");
        }
    }

    private static string FailureTip(ArenaMode mode,int wave,int area)
    {
        if(mode==ArenaMode.Control)
            return $"争夺 {(char)('A'+Mathf.Clamp(area,0,2))} 区时，离开光圈可以暂避火力，已取得的占领进度会保留。";
        if(mode==ArenaMode.Survival && wave>=2)return "波次之间有 6 秒休整时间。趁这时换弹并在敌人进场路线上布置投射器。";
        return "用战术脉冲找出近处的威胁。三把主武器的弹药分开计算，换枪可以继续还击。";
    }
}
