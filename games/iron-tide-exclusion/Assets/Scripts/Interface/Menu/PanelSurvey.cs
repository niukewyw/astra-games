#if TIDE_QA
using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UIElements;

public sealed partial class ProductMenuController
{
    // Size the document in panel points. A target texture would trigger a real
    // repaint on the Null driver. Inspect layout and picking without issuing a draw.
    internal IEnumerator InspectScreens()
    {
        Require((menuProbe || (MissionSession.IsAutomated && stage==Stage.Result)) && SystemInfo.graphicsDeviceType==GraphicsDeviceType.Null,"layout requires a Null player");
        var stageAtEntry=stage;
        if(stage==Stage.Title && bench==null)
        {
            bench=new InspectionStage(PlayerController.Instance);
            Commands();
        }
        int cases=0,buttons=0,labels=0,faults=0;
        var glyphs=new HashSet<char>();
        var rootStyle=view.Root.style;
        var priorWidth=rootStyle.width;
        var priorHeight=rootStyle.height;
        foreach(var size in new[]{new Vector2Int(1024,768),new Vector2Int(1280,720),new Vector2Int(2520,1080)})
        {
            try
            {
                rootStyle.width=size.x*900f/size.y;
                rootStyle.height=900;
                yield return null;
                yield return null;
                if(stage==Stage.Title && size.x==1280)
                {
                    var inspect=InspectActions();
                    while(inspect.MoveNext())yield return null;
                }
                foreach(var screen in SurveyFlow())
                {
                    yield return null;
                    yield return null;
                    var bounds=view.Root.worldBound;
                    float width=size.x*900f/size.y;
                    Require(Mathf.Abs(bounds.width-width)<2 && Mathf.Abs(bounds.height-900)<2,
                        $"panel {screen} not laid out at {size}, root={bounds}");
                    int live=0;
                    void Issue(string what)
                    {
                        if(++faults<=280)Debug.Log($"PANEL_ISSUE size={size.x} page={screen} {what}");
                    }
                    bool Within(Rect box)=>box.width>0 && box.height>0 && box.xMin>=bounds.xMin-1 && box.xMax<=bounds.xMax+1 &&
                        box.yMin>=bounds.yMin-1 && box.yMax<=bounds.yMax+1;
                    var travel=view.Root.Q<TransitBoard>();
                    var root=travel!=null?(VisualElement)travel:view.InDialog?view.Root.Q<VisualElement>("modal"):view.Root;
                    var buttonAreas=new List<(string id,Rect box)>();
                    foreach(var button in root.Query<Button>().ToList())
                    {
                        if(!Shown(button))continue;
                        ++live;++buttons;
                        var box=button.worldBound;
                        if(!Within(box))Issue($"outside={button.name} box={box}");
                        if(!button.enabledInHierarchy)continue;
                        var pick=button.panel.Pick(box.center);
                        if(pick==null || (pick!=button && !button.Contains(pick)))Issue($"blocked={button.name} by={pick?.name} box={box}");
                        foreach(var area in buttonAreas)
                            if(Mathf.Min(area.box.xMax,box.xMax)-Mathf.Max(area.box.xMin,box.xMin)>2 &&
                               Mathf.Min(area.box.yMax,box.yMax)-Mathf.Max(area.box.yMin,box.yMin)>2)
                                Issue($"overlap={area.id}/{button.name}");
                        buttonAreas.Add((button.name,box));
                    }
                    int words=0;
                    foreach(var label in root.Query<Label>().ToList())
                    {
                        if(string.IsNullOrWhiteSpace(label.text) || !Shown(label) || label.resolvedStyle.color.a<.01f)continue;
                        ++words;++labels;
                        var face=label.resolvedStyle.unityFont;
                        if(!face)Issue("unresolved font "+label.name);
                        else foreach(char glyph in label.text)
                            if(!char.IsWhiteSpace(glyph) && glyphs.Add(glyph) && !face.HasCharacter(glyph))
                                Issue($"missing glyph U+{(int)glyph:X4} '{glyph}' in {face.name}");
                        var r=label.worldBound;
                        if(!Within(r))Issue($"outside='{label.text}' box={r}");
                        var t=label.contentRect;
                        bool wraps=label.resolvedStyle.whiteSpace==WhiteSpace.Normal;
                        var extent=label.MeasureTextSize(label.text,wraps?t.width:0,wraps?VisualElement.MeasureMode.AtMost:VisualElement.MeasureMode.Undefined,
                            0,VisualElement.MeasureMode.Undefined);
                        if(!float.IsFinite(extent.x) || extent.x<.5f || extent.y<.5f)Issue("no metrics for "+label.text);
                        if(label.isElided || (!wraps && extent.x>t.width+2.25f) || extent.y>t.height+2.25f)
                            Issue($"text='{label.text}' inner={t.size} measured={extent} wraps={wraps}");
                    }
                    if(travel!=null)
                    {
                        var pick=travel.panel.Pick(bounds.center);
                        Require(live==0 && words>=3 && (pick==travel || (pick!=null && travel.Contains(pick))),"transparent transit card");
                    }
                    else Require(live>0 && words>0,$"empty page {screen}");
                    ++cases;
                    Debug.Log($"PANEL_FRAME stage={stage} size={size.x}x{size.y} page={screen} buttons={live} labels={words} issues={faults}");
                }
            }
            finally
            {
                rootStyle.width=priorWidth;
                rootStyle.height=priorHeight;
            }
        }
        Require(stageAtEntry==stage && !view.InDialog && section==Section.Commands,"interrupted page survey");
        Debug.Log($"PANEL_GLYPHS stage={stage} unique={glyphs.Count}");
        Debug.Log($"PANEL_TOTAL stage={stage} panels={cases} buttons={buttons} labels={labels} faults={faults} renders=0");
        Require(faults==0,"menu layout issues "+faults);
    }

    internal void VerifyTransit()
    {
        Require(stage==Stage.Title && MissionSession.IsAutomated,"card outside title");
        view.Root.Add(new TransitBoard(MissionSession.MissionId,MissionSession.Mode,MissionSession.Difficulty));
    }

    // Dispatch UI Toolkit events to the actual controls. A matching name in
    // the keyboard rail alone cannot verify a button's click handler.
    private IEnumerator InspectActions()
    {
        int presses=0,scenarios=0,cells=0;
        void Press(string key)
        {
            var item=view.Root.Q<Button>(key);
            Require(item!=null && item.enabledInHierarchy && Shown(item),"unavailable "+key);
            var pick=item.panel.Pick(item.worldBound.center);
            Require(pick==item || (pick!=null && item.Contains(pick)),"inaccessible "+key);
            using var submit=NavigationSubmitEvent.GetPooled();
            submit.target=item;
            item.SendEvent(submit);
            presses++;
        }
        void Match(int i,int j,int k,bool score)
        {
            Require(chosenMap==i && chosenMode==(ArenaMode)j && chosenLevel==k &&
                view.Selected=="level" && showingRecords==score && !loading,$"wrong button state {i}/{j}/{k}");
            void Selected(string key)=>Require(view.Root.Q<Button>(key)?.ClassListContains("picked")==true,"not marked "+key);
            Selected("destination-"+MissionSession.MapAt(i));
            Selected("mode-"+j);
            Selected("level-"+k);
            if(score)Selected("match-"+(j*MissionSession.DifficultyCount+k));
        }
        Press("deploy");yield return null;
        Require(section==Section.Setup && !view.InDialog,"deploy button");
        for(int i=MissionSession.MapCount-1;i>=0;--i)
        {
            Press("destination-"+MissionSession.MapAt(i));
            for(int j=0;j<MissionSession.ModeCount;++j)
            {
                Press("mode-"+j);
                for(int k=0;k<MissionSession.DifficultyCount;++k)
                {
                    Press("level-"+k);
                    Match(i,j,k,false);
                    scenarios++;
                }
            }
        }
        Press("back");yield return null;
        Press("scores");yield return null;
        for(int i=MissionSession.MapCount-1;i>=0;--i)
        {
            Press("destination-"+MissionSession.MapAt(i));
            for(int j=MissionSession.ModeCount-1;j>=0;--j)
                for(int k=MissionSession.DifficultyCount-1;k>=0;--k)
                {
                    Press("match-"+(j*MissionSession.DifficultyCount+k));
                    Match(i,j,k,true);
                    cells++;
                }
        }
        Press("level-1");
        Press("back");yield return null;
        Press("settings");yield return null;
        for(int i=0;i<Tabs.Length;i++)
        {
            Press("tab-"+i);
            yield return null;
            Require(i==tab,"missed preference "+i);
        }
        bool original=GameSettings.Current.reducedMotion;
        Press("motion-value");yield return null;
        Require(HasPendingChanges() && draft.reducedMotion!=original,"draft toggle");
        Press("back");yield return null;
        Require(view.InDialog && view.Selected=="cancel","exit settings");
        Press("cancel");yield return null;
        Require(!view.InDialog && draft.reducedMotion!=original,"cancel discarded draft");
        Press("back");yield return null;
        Press("confirm");yield return null;
        Require(section==Section.Commands && !view.InDialog && GameSettings.Current.reducedMotion==original,"discard committed settings");
        Press("quit");yield return null;
        var accept=view.Root.Q<Button>("confirm");
        using(var enter=PointerEnterEvent.GetPooled())
        {
            enter.target=accept;
            accept.SendEvent(enter);
        }
        Require(view.Selected=="cancel","popup stole selection");
        ConfirmSelection();yield return null;
        Require(section==Section.Commands && !view.InDialog && !loading && !MissionSession.Playing,"quit dialog");
        Require(scenarios==ArenaRecords.Count && cells==scenarios,"incomplete scenarios");
        Commands();yield return null;
        Debug.Log($"PANEL_BUTTONS presses={presses} combinations={scenarios} records={cells} tabs={Tabs.Length} cancel=true discard=true");
    }

    internal IEnumerator InspectReceipt()
    {
        Require(stage==Stage.Result && MissionDirector.Instance.Victory && MissionDirector.IsGameOver,"missing victory");
        var score=MissionDirector.Instance.Score;
        var points=view.Root.Q<Label>(className:"earned");
        Require(points!=null && points.text==score.ToString("N0") && view.Selected=="retry","victory scoreboard");
        if(SystemInfo.graphicsDeviceType==GraphicsDeviceType.Null)
        {
            var check=InspectScreens();
            while(check.MoveNext())yield return null;
        }
        else
        {
            yield return null;
            yield return null;
            CheckPanel();
        }
    }

    private static bool Shown(VisualElement item)
    {
        for(var e=item;e!=null;e=e.parent)
            if(e.resolvedStyle.display==DisplayStyle.None || e.resolvedStyle.visibility!=Visibility.Visible ||
               e.resolvedStyle.opacity<.01f)return false;
        return true;
    }

    private IEnumerable<string> SurveyFlow()
    {
        yield return stage.ToString();
        if(stage!=Stage.Title)
        {
            VerifyCommand("change");
            yield return "switch";
            if(stage==Stage.Pause)
            {
                ConfirmSelection();
                Require(view.InDialog && view.Selected=="cancel","unprotected redeploy");
                yield return "cancel-launch";
                Back();
            }
            Back();
            yield break;
        }
        VerifyCommand("quit");
        yield return "quit";Back();
        VerifyCommand("deploy");
        for(int i=0;i<MissionSession.MapCount;i++)
        {
            Require(ChooseZone(i),"map shortcut");
            view.SelectKey("mode");view.Change(1);
            view.SelectKey("level");view.Change(-1);
            yield return "deploy-"+i;
            var card=new TransitBoard(MissionSession.MapAt(i),chosenMode,MissionSession.LevelAt(chosenLevel));
            view.Root.Add(card);
            yield return "travel-"+i;
            card.RemoveFromHierarchy();
        }
        ChooseZone(0);Back();
        var home=new TransitBoard(null,chosenMode,null);
        view.Root.Add(home);
        yield return "return";
        home.RemoveFromHierarchy();
        VerifyCommand("scores");yield return "scores";Back();
        VerifyCommand("guide");
        int pages=FieldHandbook.Chapters().Length;
        for(int i=0;i<pages;i++)
        {
            VerifyCommand("read-"+i);
            yield return "manual-"+i;
        }
        Back();
        VerifyCommand("settings");
        for(int n=0;n<Tabs.Length;n++){VerifyTab(n);yield return "settings-"+n;}
        VerifyTab(4);VerifyCommand("key-Fire");
        yield return "binding";
        Back();
        Require(!view.InDialog && section==Section.Preferences,"capture cancel");
        Back();
        VerifyCommand("inspect");
        for(int i=0;i<bench.Count;i++)
        {
            VerifyCommand("weapon-slot-"+i);
            yield return "inspect-"+i;
        }
        Back();
        VerifyCommand("exhibit");yield return "f17";
        VerifyCommand("exhibit-kit");
        for(int i=0;i<GearSpecimen.Guide.Length;i++)
        {
            if(i>0)VerifyCommand("gear-next");
            VerifyCommand("exhibit-focus-"+i%3);
            yield return "gear-"+i;
        }
        VerifyCommand("exhibit-foes");
        for(int i=0;i<ThreatSpecimen.Guide.Length;i++)
        {
            if(i>0)VerifyCommand("threat-next");
            VerifyCommand("exhibit-focus-"+i%3);
            yield return "threat-"+encounterPage;
        }
        Back();
        Commands();
    }
}
#endif
