using System;
using UnityEngine;
using UnityEngine.UIElements;
using static HeliosUI;

public sealed partial class ProductMenuController
{
    // The keyboard and mouse work on the same option groups. Only the launch
    // button starts a match, including when a player selects a new map by number.
    private void Setup(bool scores)
    {
        showingRecords=scores;
        section=Section.Setup;
        changedFrame=Time.frameCount;
        view.Build(scores?"个人战绩":"战区部署",scores?"本机存档":"单人作战    /    PvE");
        view.Lane.AddToClassList("chart");
        view.Lane.EnableInClassList("ledger",scores);
        var page=new DeploymentPanel(view);
        records=ArenaRecords.Read(out string note);
        var groupMap=page.MapStrip(MapPick);
        var groupMode=page.Groups("mode","作战模式",MissionSession.ModeCount,
            i=>MissionSession.ModeName((ArenaMode)i),i=>DeploymentPanel.ModeIcon((ArenaMode)i),ModePick);
        var groupLevel=page.Groups("level","战斗难度",MissionSession.DifficultyCount,
            i=>MissionSession.LevelName(MissionSession.LevelAt(i)),null,LevelPick);
        page.AddRecord();
        if(scores)page.AddMatrix((mode,difficulty)=>
        {
            chosenMode=(ArenaMode)mode;
            chosenLevel=difficulty;
            view.SelectKey("level");
            Refresh();
        });

        void Refresh()
        {
            page.Display(records,chosenMap,chosenMode,chosenLevel);
            view.Sounds.Tick();
        }
        void MapPick(int value){ chosenMap=value; Refresh(); }
        void ModePick(int value){ chosenMode=(ArenaMode)value; Refresh(); }
        void LevelPick(int value){ chosenLevel=value; Refresh(); }

        void Register(VisualElement field,int count,Func<int> index,Action<int> apply,string help)
        {
            void Step(int delta)=>apply((index()+delta+count)%count);
            view.Register(field,()=>Step(1),help,Step);
        }
        Register(groupMap,MissionSession.MapCount,()=>chosenMap,MapPick,"点选战区缩略图，或按数字键直接切换。");
        Register(groupMode,MissionSession.ModeCount,()=>(int)chosenMode,ModePick,"同一张地图可以清剿敌人、抵御浪潮或争夺据点。");
        Register(groupLevel,MissionSession.DifficultyCount,()=>chosenLevel,LevelPick,"每个难度的战绩分开记录。");
        view.Command("launch",scores?"挑战纪录":"进入战斗",StartSelected,
            stage==Stage.Pause?"切换战区前需要确认结束本局。":"准备就绪，按回车开始本局。","Enter");
        page.Back(Back);
        view.Hotkeys(("1 – 6","战区"),("↑ ↓","选择"),("← →","切换"),("Enter","确认"),("Esc","返回"));
        page.Display(records,chosenMap,chosenMode,chosenLevel);
        if(!scores)view.SelectKey("launch");
        if(!string.IsNullOrEmpty(note))view.Note(note,true);
    }

    private bool ChooseZone(int map)
    {
        if((uint)map>=MissionSession.MapCount || view.InDialog || section!=Section.Setup)return false;
        if(!view.SelectKey("map"))return false;
        int delta=map-chosenMap;
        if(delta!=0)view.Change(delta);
        return true;
    }

    private bool MapShortcut()
    {
        if(view.InDialog || section!=Section.Setup)return false;
        for(int i=0;i<MissionSession.MapCount;i++)
            if(Input.GetKeyDown(KeyCode.Alpha1+i)||Input.GetKeyDown(KeyCode.Keypad1+i)) return ChooseZone(i);
        return false;
    }

    private void StartSelected()
    {
        void StartMatch()=>Dispatch(selection:true);
        if(stage==Stage.Pause)Confirm("切换战区？","本局将结束，按新选择重新部署。","进入战斗",StartMatch);
        else StartMatch();
    }
    private void Guide()
    {
        section=Section.Guide;
        changedFrame=Time.frameCount;
        view.Build("作战手册","操作说明    /    当前按键",wide:true);
        _=new FieldHandbook(view,Back);
    }
    private bool ManualShortcut()
    {
        if(view.InDialog || section!=Section.Guide)return false;
        for(int i=0;i<10;i++)
        {
            int key=(i+1)%10;
            if(Input.GetKeyDown(KeyCode.Alpha0+key) || Input.GetKeyDown(KeyCode.Keypad0+key))
                return view.SelectKey("read-"+i);
        }
        return false;
    }
}
