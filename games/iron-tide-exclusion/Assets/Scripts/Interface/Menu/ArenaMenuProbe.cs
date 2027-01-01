#if TIDE_QA
using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public sealed partial class ProductMenuController
{
    // Only the physical key and OS focus event are supplied by this probe.
    // Use the menu's binding lookup, suppression, pause and resume paths.
    private KeyCode probeKeyDown;

    internal IEnumerator VerifyWindowPage(bool title)
    {
        string selected=view.Selected;
        var expected=title?Stage.Title:Stage.Result;
        Require(stage==expected && IsPaused,"wrong initial focus page");
        WindowFocus(false);
        yield return null;
        Require(stage==expected && IsPaused && !view.Root.enabledSelf,"window changed page");
        WindowFocus(true);
        yield return null;
        Require(stage==expected && IsPaused && view.Selected==selected && view.Root.enabledSelf,
            "focus return left title or result");
    }

    internal IEnumerator VerifyWindowCombat()
    {
        var pilot=PlayerController.Instance;
        var gun=pilot.Weapon;
        var round=MissionDirector.Instance;
        Require(menuProbe && !watchWindow && pilot.ProbeInput==null,"unexpected focus policy");
        var raw=OperatorAction.Magnetic;
        float oldStep=Time.captureDeltaTime;
        try
        {
            Time.captureDeltaTime=1f/60f;
            pilot.ProbeInput=()=>FilterInput(new OperatorInput(Vector2.zero,Vector2.zero,
                raw|(FireHeldAtEntry()?OperatorAction.Fire:OperatorAction.None)));
            yield return null;
            raw=OperatorAction.None;
            while(gun.Drawing)yield return null;
            Require(gun.IsMagnetic,"M6 selection failed");
            int shots=gun.Shots,ammo=gun.MagazineAmmo;
            void Safe(string step)=>Require(!gun.Charging && gun.ChargeProgress==0f &&
                gun.Shots==shots && gun.MagazineAmmo==ammo,"unexpected charge or shot "+step);
            probeKeyDown=KeyCode.Mouse0;
            while(gun.ChargeProgress<.36f && gun.Shots==shots)yield return null;
            Require(gun.Charging,"no charge before manual pause");
            SetPaused(true);
            Safe("manual pause");
            yield return null;
            Back();
            Require(!IsPaused && suppressTrigger,"missing resume guard");
            for(int i=0;i<5;i++){yield return null;Safe("held through resume");}
            probeKeyDown=KeyCode.None;
            yield return null;
            Safe("release during play");
            probeKeyDown=KeyCode.Mouse0;
            while(gun.ChargeProgress<.27f && gun.Shots==shots)yield return null;
            Require(gun.Charging,"fresh trigger did not charge");
            float time=round.Duration,hp=pilot.CurrentHealth;
            WindowFocus(false);
            probeKeyDown=KeyCode.None;
            Safe("application switch");
            for(int i=0;i<4;i++)yield return null;
            Require(stage==Stage.Pause && IsPaused && AudioListener.pause && !view.Root.enabledSelf &&
                hp==pilot.CurrentHealth && time==round.Duration,"unfocused combat advanced");
            WindowFocus(true);
            Require(IsPaused && !view.Root.enabledSelf,"refocus click could resume");
            yield return null;
            Require(view.Root.enabledSelf && IsPaused && stage==Stage.Pause && AudioListener.pause,
                "focus stole resume");
            VerifyCommand("resume");
            yield return null;
            Safe("released in background");
            SetPaused(true);
            VerifyCommand("settings");
            VerifyTab(4);
            VerifyCommand("key-Fire");
            pendingRelease=KeyCode.LeftAlt;
            WindowFocus(false);
            WindowFocus(true);
            yield return null;
            Require(section==Section.Preferences && tab==4 && stage==Stage.Pause && !view.InDialog &&
                captureAction==null && pendingRelease==KeyCode.None && draft.Binding(BindingAction.Fire)==KeyCode.Mouse0,
                "Alt+Tab replaced a binding");
            VerifyCommand("key-Fire");
            AcceptKey(KeyCode.J);
            VerifyTab(5);
            VerifyCommand("key-Pause");
            AcceptKey(KeyCode.P);
            WindowFocus(false);
            WindowFocus(true);
            yield return null;
            Require(section==Section.Preferences && tab==5 && draft.Binding(BindingAction.Fire)==KeyCode.J &&
                draft.Binding(BindingAction.Pause)==KeyCode.P,"focus discarded settings");
            VerifyCommand("apply");
            Require(GameSettings.Current.Binding(BindingAction.Fire)==KeyCode.J &&
                GameSettings.Current.Binding(BindingAction.Pause)==KeyCode.P,"remap not applied");
            probeKeyDown=KeyCode.J;
            VerifyCommand("resume");
            for(int i=0;i<5;i++){yield return null;Safe("remapped held trigger");}
            probeKeyDown=KeyCode.None;
            yield return null;
            probeKeyDown=KeyCode.J;
            while(gun.ChargeProgress<.15f && gun.Shots==shots)yield return null;
            Require(gun.Charging,"remapped trigger stayed muted");
            probeKeyDown=KeyCode.None;
            yield return null;
            Require(!gun.Charging && gun.Shots==shots+1 && gun.MagazineAmmo==ammo-1,
                "expected one new press and release");
            Debug.Log("MENU_FOCUS manualCancel=true focusCancel=true clockStopped=true autoResume=false remapped=true shots=1 ammo=1");
        }
        finally
        {
            pilot.ProbeInput=null;
            probeKeyDown=KeyCode.None;
            Time.captureDeltaTime=oldStep;
        }
    }

    internal void VerifyCommand(string key)
    {
        Require(view!=null && view.Visible && view.Root.panel!=null && view.SelectKey(key),"missing menu choice "+key);
        view.Activate();
    }
    internal void VerifyTab(int index)
    {
        Require(section==Section.Preferences && index>=0 && index<Tabs.Length,"wrong settings page");
        SwitchTab(index-tab);
    }
    internal void VerifyBack()=>Back();

    internal void VerifyResults()
    {
        Require(MissionSession.IsAutomated && MissionDirector.IsGameOver,"Result requires an ended QA match");
        resultWon=MissionDirector.Instance.Victory;
        Open(Stage.Result);
    }

    internal void VerifyChoices()
    {
        Require(menuProbe && !bypass && IsTitle && IsPaused && !MissionSession.Playing && AudioListener.pause && Time.timeScale==0,"title state");
        VerifyCommand("scores");
        Require(showingRecords && section==Section.Setup,"scoreboard");
        Back();
        Require(view.Selected=="scores","back focus");
        VerifyCommand("guide");
        Back();
        Require(view.Selected=="guide","guide back");
        VerifyCommand("settings");
        var listed=new HashSet<BindingAction>();
        for(int t=0;t<Tabs.Length;++t)
        {
            VerifyTab(t);
            Require(view.SelectKey("back") && view.SelectKey("apply"),"settings "+t);
            if(t<3 || t>5)continue;
            foreach(var action in t==3?Movement:t==4?Combat:Tools)
                Require(listed.Add(action) && !string.IsNullOrEmpty(Actions[(int)action]) && view.SelectKey("key-"+action),"binding "+action);
        }
        Require(listed.Count==Enum.GetValues(typeof(BindingAction)).Length,"unmapped actions");
        Back();
        VerifyCommand("quit");
        Require(view.InDialog && view.Selected=="cancel","confirmation safety");
        Back();
        VerifyCommand("deploy");
        Require(!showingRecords && view.Selected=="launch","deployment");
        Require(!ChooseZone(-1) && !ChooseZone(MissionSession.MapCount),"map key bounds");
        for(int n=MissionSession.MapCount-1;n>=0;n--)
            Require(ChooseZone(n) && chosenMap==n && view.Selected=="map","direct selection "+n);
        for(int i=0;i<MissionSession.MapCount;i++)
        {
            VerifyCommand("map");
            for(int j=0;j<MissionSession.ModeCount;j++)
            {
                VerifyCommand("mode");
                for(int k=0;k<MissionSession.DifficultyCount;k++)
                {
                    VerifyCommand("level");
                    Require(MissionSession.Valid(MissionSession.MapAt(chosenMap),chosenMode,MissionSession.LevelAt(chosenLevel)),"bad selection");
                }
            }
        }
        Require(chosenMap==0 && chosenMode==ArenaMode.Sweep && chosenLevel==1,"cycle did not wrap");
        VerifyCommand("map");
        VerifyCommand("mode");
        Require(view.SelectKey("level"),"select level");
        view.Change(-1);
        Require(chosenMap==1 && chosenMode==ArenaMode.Survival && chosenLevel==0,"forward / reverse");
        ConfirmSelection();
    }
}

[DefaultExecutionOrder(280)]
internal sealed class ArenaMenuProbe : MonoBehaviour
{
    private int errors;
    private string step="start";
    private readonly bool layout=Array.IndexOf(Environment.GetCommandLineArgs(),"-tideLayout")>=0;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Install()
    {
        if(Array.IndexOf(Environment.GetCommandLineArgs(),"-menuprobe")<0)return;
        var host=new GameObject("Menu verification");
        DontDestroyOnLoad(host);
        host.AddComponent<ArenaMenuProbe>();
    }
    private void OnEnable()=>Application.logMessageReceived+=Observe;
    private void OnDisable()=>Application.logMessageReceived-=Observe;
    private void Observe(string message,string trace,LogType type)
    { if(type is LogType.Assert or LogType.Error or LogType.Exception)errors++; }
    private IEnumerator Start()
    {
        var run=Exercise();
        int budget=layout?1800:260;
        for(int frames=0;frames<budget;frames++)
        {
            bool more;
            try {more=run.MoveNext();}
            catch(Exception ex){Debug.LogError($"MENU_FAIL step={step} {ex}"); Application.Quit(1);yield break;}
            if(errors>0)break;
            if(!more){Debug.Log($"MENU_PASS title=true combinations={ArenaRecords.Count} pause=true retry=true scores=true home=true");Application.Quit(0);yield break;}
            yield return null;
        }
        Debug.LogError($"MENU_FAIL step={step} errors={errors}");
        Application.Quit(1);
    }
    private IEnumerator Exercise()
    {
        Application.targetFrameRate=-1;
        yield return null;
        yield return null;
        step="options";
        var menu=ProductMenuController.Instance;
        if(layout)
        {
            step="title-layout";
            var check=menu.InspectScreens();
            while(check.MoveNext())yield return null;
        }
        var title=menu.VerifyWindowPage(true);
        while(title.MoveNext())yield return null;
        menu.VerifyChoices();
        while(!ProductMenuController.Instance || menu==ProductMenuController.Instance)yield return null;
        yield return null;
        menu=ProductMenuController.Instance;
        step="pause";
        if(!MissionSession.Playing || !MissionSession.AtTide || MissionSession.Mode!=ArenaMode.Survival ||
           MissionSession.Difficulty!="casual" || ProductMenuController.IsPaused)throw new InvalidOperationException("selection lost");
        ProductMenuController.SetPaused(true);
        if(layout)
        {
            step="pause-layout";
            var check=menu.InspectScreens();
            while(check.MoveNext())yield return null;
        }
        menu.VerifyCommand("change");
        menu.VerifyCommand("launch");
        menu.VerifyCommand("cancel");
        menu.VerifyBack();
        menu.VerifyCommand("resume");
        if(ProductMenuController.IsPaused || AudioListener.pause)throw new InvalidOperationException("pause stuck");
        yield return null;
        step="window";
        var combat=menu.VerifyWindowCombat();
        while(combat.MoveNext())yield return null;
        step="defeat";
        PlayerController pilot=PlayerController.Instance;
        pilot.ClearDeploymentProtectionForTest();
        pilot.ApplyDamage(new DamageInfo(500,pilot.transform.position,Vector3.up,gameObject));
        yield return null;
        if(!MissionDirector.IsGameOver || MissionDirector.Instance.Victory || !ProductMenuController.IsPaused)
            throw new InvalidOperationException("failure state");
        var r=ArenaRecords.Read(out _).Get("tidal",ArenaMode.Survival,"casual");
        if(r.attempts!=1 || r.wins!=0)throw new InvalidOperationException("failure result");
        if(layout)
        {
            step="result-layout";
            var check=menu.InspectScreens();
            while(check.MoveNext())yield return null;
        }
        var result=menu.VerifyWindowPage(false);
        while(result.MoveNext())yield return null;
        menu.VerifyCommand("retry");
        step="retry";
        while(!ProductMenuController.Instance || menu==ProductMenuController.Instance)yield return null;
        yield return null;
        menu=ProductMenuController.Instance;
        if(MissionDirector.IsGameOver || !MissionSession.Playing || !MissionSession.AtTide || MissionSession.Mode!=ArenaMode.Survival ||
           MissionSession.Difficulty!="casual" || PlayerController.Instance.CurrentHealth!=100f)
            throw new InvalidOperationException("retry failed");
        step="home";
        ProductMenuController.SetPaused(true);
        menu.VerifyCommand("home");
        menu.VerifyCommand("confirm");
        while(!ProductMenuController.Instance || menu==ProductMenuController.Instance)yield return null;
        yield return null;
        if(!ProductMenuController.IsTitle || MissionSession.Playing || !ProductMenuController.IsPaused)
            throw new InvalidOperationException("home failed");
        ProductMenuController.Instance.VerifyCommand("scores");
    }
}
#endif
