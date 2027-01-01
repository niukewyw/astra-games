using System;
using UnityEngine;
using UnityEngine.UIElements;
using static MenuView;

/// <summary>One chart shared by free selection and the local record book.</summary>
internal sealed class DeploymentPanel
{
    private const int Maps=MissionSession.MapCount,Modes=MissionSession.ModeCount,Levels=MissionSession.DifficultyCount;
    private readonly MenuView view;
    private readonly VisualElement still,options;
    private readonly Label station,region,number;
    private Label rule,severity,record;
    private readonly Button[] maps=new Button[Maps], modes=new Button[Modes], levels=new Button[Levels];
    private readonly Texture2D[] stills=new Texture2D[Maps];
    private Label[] tableScores,tableTimes;
    private Button[] results;
    private Label fraction;
    private int drawn=-1;

    internal DeploymentPanel(MenuView view)
    {
        this.view=view;
        still=new VisualElement { pickingMode=PickingMode.Ignore };
        still.AddToClassList("arena-still");
        view.Root.Insert(0,still);
        view.Root.Insert(1,new DockShade());
        options=Box(view.Body,"briefing");
        var line=Box(options,"region-name");
        number=Text(line,"","region-id");
        station=Text(line,"","region-heading");
        region=Text(options,"","region-terrain");
    }
    internal static string ModeIcon(ArenaMode mode)=>mode==ArenaMode.Sweep?"sweep":mode==ArenaMode.Survival?"survival":"control";

    // Reinforcements keep their authored damage. Their difficulty changes
    // reaction and firing cadence, whereas Sweep also scales direct hits.
    internal static string DifficultyHint(ArenaMode mode,int level)=>level switch
    {
        0 when mode==ArenaMode.Sweep=>"敌人伤害较低，预警更长。适合熟悉战区。",
        0=>"增援射击间隔更长，锁定预警更久。",
        1=>"标准火力与反应速度。注意躲避蓄力攻击。",
        _ when mode==ArenaMode.Sweep=>"敌人伤害更高，反应更快。善用掩体。",
        _=>"增援移动更快，射击更频繁。善用掩体。"
    };
    internal VisualElement MapStrip(Action<int> select)
    {
        var deck=Box(view.Body,"chart-strip");
        deck.name="map";
        for(int i=0;i<Maps;i++)
        {
            string id=MissionSession.MapAt(i);
            int item=i;
            var tile=Button(deck,"destination-"+id,"destination",()=>{view.SelectKey("map");select(item);});
            maps[i]=tile;
            var picture=Box(tile,"thumbnail");
            picture.pickingMode=PickingMode.Ignore;
            stills[i]=Resources.Load<Texture2D>("Maps/"+id);
            if(!stills[i])throw new InvalidOperationException("Missing arena preview "+id);
            picture.style.backgroundImage=new StyleBackground(stills[i]);
            var bar=Box(tile,"destination-name");
            bar.pickingMode=PickingMode.Ignore;
            Text(bar,(item+1).ToString("00"),"destination-index");
            Text(bar,MissionSession.NameOf(id),"destination-title");
            var flag=Box(tile,"destination-check");
            flag.pickingMode=PickingMode.Ignore;
            flag.Add(new FleetIcon("check"));
        }
        return deck;
    }

    internal VisualElement Groups(string key,string name,int count,Func<int,string> describe,
        Func<int,string> mark,Action<int> select)
    {
        bool mode=key=="mode";
        var group=Box(options,"dispatch-group");
        group.name=key;
        Text(group,name,"dispatch-label");
        var bar=Box(group,"dispatch-options");
        for(int i=0;i<count;i++)
        {
            int item=i;
            var pick=Button(bar,key+"-"+i,"dispatch-option",()=>{view.SelectKey(key);select(item);});
            (mode?modes:levels)[i]=pick;
            if(mark!=null)pick.Add(new FleetIcon(mark(i)));
            else
            {
                var rank=Box(pick,"rank");
                rank.pickingMode=PickingMode.Ignore;
                for(int n=0;n<Levels;n++)
                {
                    var tick=Box(rank,"rank-tick");
                    tick.pickingMode=PickingMode.Ignore;
                    tick.style.height=8+n*5;
                    tick.EnableInClassList("lit",n<=i);
                }
            }
            Text(pick,describe(i),"dispatch-name");
        }
        var hint=Text(group,"","dispatch-copy");
        if(mode)rule=hint;
        else severity=hint;
        return group;
    }

    internal void AddRecord()
    {
        var row=Box(options,"history-line");
        row.Add(new FleetIcon("record"));
        record=Text(row,"","prior-record");
    }

    internal void AddMatrix(Action<int,int> choose)
    {
        var pane=Box(view.Body,"results-table");
        var title=Box(pane,"records-line");
        Text(title,"战区纪录","records-title");
        fraction=Text(title,"","records-rate");
        var header=Box(pane,"records-line");
        Text(header,"","category");
        for(int k=0;k<Levels;k++)
            Text(header,MissionSession.LevelName(MissionSession.LevelAt(k)),"column");
        results=new Button[Modes*Levels];
        tableScores=new Label[results.Length];
        tableTimes=new Label[results.Length];
        for(int i=0;i<Modes;i++)
        {
            var row=Box(pane,"records-line");
            Text(row,MissionSession.ModeName((ArenaMode)i),"category");
            for(int k=0;k<Levels;k++)
            {
                int slot=i*Levels+k;
                var cell=Button(row,"match-"+slot,"personal-best",()=>choose(slot/Levels,slot%Levels));
                results[slot]=cell;
                tableScores[slot]=Text(cell,"","record-points");
                tableTimes[slot]=Text(cell,"","record-time");
            }
        }
        Text(pane,"每格显示最高分和最快用时。点选可切换组合。","records-legend");
    }

    internal void Back(Action back)
    {
        void Leave(){view.Sounds.Press();back();}
        var key=Button(view.Lane,"back","page-back",Leave);
        key.Add(new FleetIcon("back"));
        Text(key,"返回","back-text");
        view.Register(key,Leave,"返回上一页。");
    }

    internal void Display(ArenaRecords scores,int index,ArenaMode mode,int level)
    {
        string id=MissionSession.MapAt(index),difficulty=MissionSession.LevelAt(level);
        bool changed=drawn!=index;
        if(changed)
        {
            drawn=index;
            station.text=MissionSession.NameOf(id);
            region.text=MissionSession.Terrain(id);
            number.text=(index+1).ToString("00");
            still.style.backgroundImage=new StyleBackground(stills[index]);
        }
        rule.text=MissionSession.Rule(mode);
        severity.text=DifficultyHint(mode,level);
        var selected=scores.Get(id,mode,difficulty);
        record.text=selected.wins>0?
            $"最高分  {selected.highScore:N0}    最快  {ProductMenuController.FormatDuration(selected.fastest)}    胜场  {selected.wins:N0}":
            selected.attempts>0?$"已挑战 {selected.attempts:N0} 次，尚未取得胜利":"尚未挑战这组模式和难度";
        Mark(maps,index);Mark(modes,(int)mode);Mark(levels,level);
        if(results==null)return;
        Mark(results,(int)mode*Levels+level);
        if(!changed)return;
        long wins=0,total=0;
        for(int n=0;n<results.Length;n++)
        {
            var res=scores.Get(id,(ArenaMode)(n/Levels),MissionSession.LevelAt(n%Levels));
            wins+=res.wins;
            total+=res.attempts;
            results[n].EnableInClassList("cleared",res.wins>0);
            tableScores[n].text=res.wins>0?res.highScore.ToString("N0"):"—";
            tableTimes[n].text=res.wins>0?ProductMenuController.FormatDuration(res.fastest):res.attempts>0?"未获胜":"未挑战";
        }
        fraction.text=total==0?"暂无对局":$"{wins:N0} 胜  /  {total:N0} 局";
    }

    private static void Mark(Button[] choices,int now)
    {
        for(int i=0;i<choices.Length;i++)choices[i].EnableInClassList("picked",i==now);
    }

    // Contrast follows the lower navigation strip without dimming the middle of the map.
    private sealed class DockShade : VisualElement
    {
        internal DockShade()
        {
            pickingMode=PickingMode.Ignore;
            AddToClassList("menu-veil");
            generateVisualContent+=Paint;
        }
        private void Paint(MeshGenerationContext c)
        {
            var size=contentRect.size;
            if(size.x<=0 || size.y<=0)return;
            var mesh=c.Allocate(10,24);
            void Row(int i,float t,byte shade)
            {
                var v=new Vertex{position=new Vector3(0,size.y*t,Vertex.nearZ),tint=new Color32(4,13,18,shade)};
                mesh.SetNextVertex(v);v.position.x=size.x;mesh.SetNextVertex(v);
                if(i==0)return;
                ushort a=(ushort)(2*i-2);
                mesh.SetNextIndex(a);mesh.SetNextIndex((ushort)(a+1));mesh.SetNextIndex((ushort)(a+2));
                mesh.SetNextIndex((ushort)(a+1));mesh.SetNextIndex((ushort)(a+3));mesh.SetNextIndex((ushort)(a+2));
            }
            Row(0,0,188);Row(1,.2f,0);Row(2,.47f,0);Row(3,.77f,235);Row(4,1,255);
        }
    }
}
