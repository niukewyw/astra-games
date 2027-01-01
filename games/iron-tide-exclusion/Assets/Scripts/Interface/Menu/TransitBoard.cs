using System;
using UnityEngine;
using UnityEngine.UIElements;
using static MenuView;

// An opaque destination card remains in the last presented frame while the
// scene builds its navigation mesh. No countdown and no synthetic progress.
internal sealed class TransitBoard : VisualElement
{
    internal TransitBoard(string map,ArenaMode mode,string level)
    {
        name="travel";
        AddToClassList("travel");
        bool home=map==null;
        var art=Resources.Load<Texture2D>(home?"Watch":"Maps/"+map);
        if(!art)throw new InvalidOperationException("Missing travel background "+map);
        style.backgroundImage=new StyleBackground(art);
        Add(new MenuVeil(false,home,false));

        var header=Box(this,"arrival");
        var line=Box(header,"arrival-line");
        line.Add(new FleetIcon(home?"home":"deploy"));
        Text(line,home?"正在返回主界面":"正在部署    /    战区 "+(MissionSession.MapIndex(map)+1).ToString("00"),"arrival-id");
        Text(header,home?ProfileFolders.Product:MissionSession.NameOf(map),"arrival-title");
        Text(header,home?"IRON TIDE EXCLUSION":MissionSession.Terrain(map),"arrival-terrain");
        if(home)return;

        var band=Box(this,"arrival-band");
        var caption=Box(band,"arrival-line");
        caption.Add(new FleetIcon(DeploymentPanel.ModeIcon(mode)));
        Text(caption,MissionSession.ModeName(mode),"arrival-mode");
        Text(caption,MissionSession.LevelName(level),"arrival-level");
        Text(band,MissionSession.Rule(mode),"arrival-task");
        Text(band,Advice(map),"arrival-advice");
    }

    internal static string Advice(string map)=>map switch
    {
        MissionSession.StationId=>"穿过两侧的冷凝廊，从背后接近守在正面的敌人。",
        MissionSession.TideId=>"战术脉冲能暂时关停蒸汽。击碎泄压柜管芯可以永久停汽。",
        MissionSession.DockId=>"留意吊运机的红罐。击破两侧红罐后，瞄准腹部核心。",
        MissionSession.ForgeId=>"短桥即将排压时，先撤回桥头，沿侧翼高台绕行。",
        MissionSession.StratusId=>"步枪击中球芯三次即可充能，借放电打击暴露的敌人。",
        MissionSession.BathyalId=>"操作两侧控制台升起潜水钟，打通中央通道。",
        _=>throw new ArgumentOutOfRangeException(nameof(map))
    };
}
