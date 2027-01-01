using System;
using UnityEngine;

[DefaultExecutionOrder(-200)]
public sealed partial class ProductMenuController : MonoBehaviour
{
    private enum Stage { Gameplay, Title, Pause, Result }
    private enum Section { Commands, Setup, Preferences, Guide, Inspect, Exhibit }

    public static ProductMenuController Instance { get; private set; }
    public static bool IsPaused { get; private set; }
    public static bool IsTitle => Instance && Instance.stage == Stage.Title;

    private readonly Action<GameSettings> applySettings=MissionSession.Apply;
    private Action cancelModal;
    private SettingsStore preferences;
    private MenuView view;
    private Stage stage;
    private Section section;
    private int changedFrame;
    private KeyCode heldDirection;
    private float nextRepeat, pressedAt;
    private bool bypass,menuProbe;
    private bool resultWon;
    private string settingsNotice;
    private int releaseInputsAt=-1;
    private bool suppressTrigger,suppressGuard,suppressCharge;
    private bool watchWindow,windowInactive,waitForWindow;
    private int chosenMap,chosenLevel;
    private ArenaMode chosenMode;
    private ArenaRecords records;
    private bool showingRecords,loading;

    private void Awake()
    {
        Instance = this;
        IsPaused = false;
#if UNITY_EDITOR || TIDE_QA
        var args = Environment.GetCommandLineArgs();
        menuProbe = Array.IndexOf(args, "-menuprobe") >= 0;
        bypass = !menuProbe && Array.Exists(args, IsDiagnostic);
#endif
        preferences = SettingsStore.OpenDefault();
        if (bypass || menuProbe) GameSettings.Current = GameSettings.Defaults();
        else
        {
            preferences.TryLoad(out var settings, out bool recovered, out string error);
            GameSettings.Current = settings;
            if (recovered) settingsNotice = "已从备份恢复设置。";
            else if (error == "unsupported_version") settingsNotice = "此设置来自较新版本，已临时使用默认值。";
            else if (error != "" && error != "not_found") settingsNotice = "设置无法读取，已使用默认值。";
        }
    }

#if UNITY_EDITOR || TIDE_QA
    public static bool IsDiagnostic(string arg) =>
        !string.IsNullOrEmpty(arg) && arg[0]=='-' &&
        (arg.EndsWith("smoke",StringComparison.Ordinal) || arg.EndsWith("probe",StringComparison.Ordinal) ||
         arg=="-arenaview" || arg=="-titleview");
    private static void Require(bool check,string message)
    {
        if(!check)throw new InvalidOperationException(message);
    }
#endif
    public void Configure()
    {
        chosenMap=MissionSession.MapIndex(MissionSession.MissionId);
        chosenLevel=MissionSession.DifficultyIndex(MissionSession.Difficulty);
        chosenMode=MissionSession.Mode;
        if(!ApplyToGame(GameSettings.Current))
        {
            ApplyToGame(GameSettings.Defaults());
            settingsNotice="未能应用此前的设置，已切换到默认值。";
        }
    }

    private void Start()
    {
        watchWindow=UsesWindowPause(Application.platform,Application.isBatchMode,MissionSession.IsAutomated);
#if UNITY_EDITOR || TIDE_QA
        exhibitProbe=Array.IndexOf(Environment.GetCommandLineArgs(),"-exhibitprobe")>=0;
        if(exhibitProbe){StartCoroutine(RunExhibitProbe());return;}
        if(Array.IndexOf(Environment.GetCommandLineArgs(),"-inspectprobe")>=0)
        {
            exhibitProbe=true;
            StartCoroutine(RunInspectionProbe());
            return;
        }
#endif
        if(MissionSession.Playing){EnterGameplay();return;}
        ShowTitle();
        if(ShouldFinishStartup(Application.isBatchMode,MissionSession.IsAutomated,Environment.GetCommandLineArgs()))
            StartCoroutine(FinishStartup());
    }

    // A standalone player does not implement the Editor's -quit switch.
    // Honor an explicit batch startup check on either a real or a Null device.
    internal static bool ShouldFinishStartup(bool batch,bool automated,string[] arguments) =>
        batch && !automated && arguments!=null && Array.IndexOf(arguments,"-quit")>=0;

    private System.Collections.IEnumerator FinishStartup()
    {
        yield return null;
        yield return null;
        var nav=RuntimeNavMeshBuilder.Instance;
        bool mounted=IsTitle && IsPaused && view!=null && view.Visible && view.Root.panel!=null &&
            !string.IsNullOrEmpty(view.Selected);
        if(mounted && SystemInfo.graphicsDeviceType!=UnityEngine.Rendering.GraphicsDeviceType.Null)
        {
            var size=view.Root.worldBound.size;
            mounted=size.x>0f && size.y>0f && float.IsFinite(size.x) && float.IsFinite(size.y);
            if(mounted)Debug.Log($"TITLE_SURFACE device={SystemInfo.graphicsDeviceType} width={Mathf.RoundToInt(size.x)} height={Mathf.RoundToInt(size.y)}");
        }
        bool ready=mounted && nav && nav.IsBuilt && PlayerController.Instance &&
            HUDController.Instance && AudioFeedback.Instance && MissionDirector.Instance && !MissionSession.Playing;
        if(ready)Debug.Log("TITLE_READY menu=True navigation=True gameplay=False");
        else Debug.LogError("Title initialization incomplete");
        Application.Quit(ready ? 0 : 1);
    }

    private void OnDestroy()
    {
        CloseBench();
        view?.Dispose();
        view = null;
        if (Instance != this) return;
        CancelPreview();
        Instance = null;
        IsPaused = false;
        AudioListener.pause = false;
        if (!MissionDirector.IsGameOver) Time.timeScale = 1f;
    }

    public static void SetPaused(bool paused)
    {
        if (!Instance) return;
        if (!paused) Instance.EnterGameplay();
        else if (Instance.stage == Stage.Gameplay && !MissionDirector.IsGameOver) Instance.Open(Stage.Pause);
    }

    internal static bool UsesWindowPause(RuntimePlatform platform,bool batch,bool automated)=>
        platform==RuntimePlatform.WindowsPlayer && !batch && !automated;

    private void OnApplicationFocus(bool focused)
    {
        if(watchWindow)WindowFocus(focused);
    }

    private void WindowFocus(bool focused)
    {
        if(loading)return;
        if(focused)
        {
            if(windowInactive)changedFrame=Time.frameCount;
            windowInactive=false;
            return;
        }
        if(stage==Stage.Gameplay && MissionSession.Playing && !MissionDirector.IsGameOver)
            Open(Stage.Pause);
        if(stage==Stage.Gameplay || view==null)return;

        // Preserve the current page, draft and dialogs. A key being bound
        // during Alt+Tab is cancelled instead of accepting the OS shortcut.
        if(captureAction!=null)cancelModal?.Invoke();
        heldDirection=KeyCode.None;
        heldModel=panModel=false;
        windowInactive=waitForWindow=true;
        view.Root.SetEnabled(false);
    }

    private bool FireHeldAtEntry()
    {
#if TIDE_QA
        if(menuProbe)return probeKeyDown==GameSettings.Current.Binding(BindingAction.Fire);
#endif
        return !bypass && GameSettings.Current.Held(BindingAction.Fire);
    }

    public void EnterGameplay()
    {
        if(waitForWindow)return;
        // The window can already be in the background when a map finishes
        // loading. There may be no new focus callback in the new scene.
        if(watchWindow && !Application.isFocused){WindowFocus(false);return;}
        releaseInputsAt=Time.frameCount;
        suppressTrigger=FireHeldAtEntry();
        suppressCharge=!bypass && PlayerController.Instance && PlayerController.Instance.Kit &&
            PlayerController.Instance.Kit.Maul.Equipped && GameSettings.Current.Held(BindingAction.Aim);
        suppressGuard=!bypass && GameSettings.Current.Held(BindingAction.Guard);
        CloseBench();
        CancelPreview();
        heldDirection = KeyCode.None;
        stage = Stage.Gameplay;
        section = Section.Commands;
        IsPaused = false;
        cancelModal = null;
        view?.Hide();
        Time.timeScale = 1f;
        AudioListener.pause = false;
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
        changedFrame = Time.frameCount;
    }

    public void ShowTitle() => Open(Stage.Title);

    internal OperatorInput FilterInput(OperatorInput frame)
    {
        if(Time.frameCount<=releaseInputsAt)return default;
        if(!suppressTrigger && !suppressGuard && !suppressCharge)return frame;
        suppressTrigger&=frame.Has(OperatorAction.Fire);
        suppressCharge&=frame.Has(OperatorAction.Aim);
        suppressGuard&=frame.Has(OperatorAction.Guard);
        var mask=(suppressTrigger?OperatorAction.Fire:0) | (suppressGuard?OperatorAction.Guard:0) | (suppressCharge?OperatorAction.Aim:0);
        return new OperatorInput(frame.Move,frame.LookDegrees,frame.Actions & ~mask);
    }

    public void ShowResult(bool victory)
    {
        if(bypass)return;
        resultWon=victory;
        Open(Stage.Result);
    }

    private void Open(Stage next)
    {
        if(next==Stage.Pause && PlayerController.Instance)
        {
            PlayerController.Instance.Kit?.Disarm();
            PlayerController.Instance.Weapon?.InterruptTrigger();
        }
        CloseExhibit();
        CancelPreview();
        if(next==Stage.Title)
        {
            OperatorCamera.Suspend(PlayerController.Instance);
            var player=PlayerController.Instance;
            if(bench==null && player && player.PlayerCamera && (exhibitProbe || SystemInfo.graphicsDeviceType!=UnityEngine.Rendering.GraphicsDeviceType.Null))
            {
                try { bench=new InspectionStage(player); }
                catch(Exception ex){ Debug.LogException(ex,this); }
            }
            bench?.Inspect(false);
        }
        else CloseBench();
        heldDirection = KeyCode.None;
        stage = next;
        IsPaused = true;
        AudioListener.pause = true;
        Time.timeScale = 0f;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        view ??= new MenuView(transform);
        Commands();
    }

    private void Commands(string select = null)
    {
        cancelModal = null;
        section = Section.Commands;
        changedFrame = Time.frameCount;
        switch (stage)
        {
            case Stage.Title: Title(); break;
            case Stage.Pause: Pause(); break;
            case Stage.Result: Result(); break;
        }
        if (select != null) view.SelectKey(select);
    }

    public static string FormatDuration(float seconds)
    {
        int elapsed = float.IsFinite(seconds) && seconds > 0 ? Mathf.FloorToInt(seconds) : 0;
        return $"{elapsed / 60:00}:{elapsed % 60:00}";
    }

    private void Title()
    {
        view.Build(ProfileFolders.Product,"IRON TIDE EXCLUSION",hero:true);
        view.Command("deploy","选择战区",()=>Setup(false),"选择地图、模式和难度，开始单人作战。","PvE");
        if(bench!=null)view.Command("inspect","武器检视",InspectWeapon,"旋转和放大武器，查看枪械细节与参数。");
        if(bench!=null)view.Command("exhibit","战术图鉴",BeginExhibit,"查看作业服、战术装备和敌人的弱点。");
        view.Command("scores","个人战绩",()=>Setup(true),"每张地图、模式和难度单独记录成绩。");
        view.Command("guide","作战手册",Guide,"查看当前按键、地图机关和战斗技巧。");
        view.Command("settings","设置",Preferences,"调整画面、音量、键位与辅助功能。");
        view.Command("quit","退出游戏",Quit,"返回桌面。");
        view.Hotkeys(("↑ ↓","选择"),("Enter","确认"),("Esc","退出"));
        if(!string.IsNullOrEmpty(settingsNotice)){view.Note(settingsNotice,true);settingsNotice=null;}
    }
    private void Pause()
    {
        view.Build("战斗暂停",Header());
        RoundPanel.Bind(view,MissionDirector.Instance,PlayerController.Instance,false);
        view.Command("resume","继续战斗",EnterGameplay,"回到暂停的位置。");
        view.Command("guide","作战手册",Guide,"查看当前按键和战区技巧。");
        view.Command("settings","设置",Preferences,"调整画面、声音、键位或界面。");
        view.Command("retry","重新部署",()=>Confirm("重新部署？","本局将结束，重新进入相同的战区和模式。","重新部署",()=>Dispatch()),
            "结束本局，保持当前战区配置重新开始。");
        view.Command("change","更换战区",()=>Setup(false),"切换地图、模式或难度。确认前可返回本局。");
        view.Command("home","返回主界面",Home,"离开本局，返回主菜单。");
        view.Command("quit","退出游戏",Quit,"结束本局并返回桌面。");
        view.Hotkeys(("↑ ↓","选择"),("Enter","确认"),("Esc","继续"));
    }

    private static string Header()=>MissionSession.NameOf(MissionSession.MissionId)+"    /    "+
        MissionSession.ModeName(MissionSession.Mode)+"    /    "+MissionSession.LevelName(MissionSession.Difficulty);

    private void Result()
    {
        view.Build(resultWon?RoundPanel.Success(MissionSession.Mode):"行动受挫",Header());
        RoundPanel.Bind(view,MissionDirector.Instance,PlayerController.Instance,true);
        view.Command("retry","再来一局",()=>Dispatch(),"保留当前地图、模式与难度。");
        view.Command("change","更换战区",()=>Setup(false),"选择其他战区、模式或难度。");
        view.Command("home","返回主界面",Home,"回到主菜单，战绩按战区和玩法分开保存。");
        view.Command("quit","退出游戏",Quit,"返回桌面。");
        view.Hotkeys(("↑ ↓","选择"),("Enter","确认"),("Esc","主界面"));
    }

    private void Dispatch(bool home=false,bool selection=false)
    {
        if(loading)return;
        string map=selection?MissionSession.MapAt(chosenMap):MissionSession.MissionId;
        var mode=selection?chosenMode:MissionSession.Mode;
        string level=selection?MissionSession.LevelAt(chosenLevel):MissionSession.Difficulty;
        var board=new TransitBoard(home?null:map,mode,level);
        loading=true;
        view.Root.Add(board);
        Cursor.visible=false;
        StartCoroutine(Depart());

        System.Collections.IEnumerator Depart()
        {
            // Present the card before the synchronous scene rebuild, also when
            // the player used the mouse after this frame's panel repaint.
            yield return null;
            bool ok=false;
            try {ok=home?MissionSession.Home():MissionSession.Deploy(map,mode,level);}
            catch(Exception error){Debug.LogException(error,this);}
            if(ok)yield break;
            board.RemoveFromHierarchy();
            loading=false;
            Cursor.visible=true;
            view.Note("无法载入地图，请重新尝试。",true);
            if(watchWindow && !Application.isFocused)WindowFocus(false);
        }
    }
    private void Home()
    {
        if(stage==Stage.Pause) Confirm("退出本局？","当前战斗进度将丢失。","返回主界面",()=>Dispatch(home:true));
        else Dispatch(home:true);
    }
    private void Quit()=>Confirm("退出游戏？",stage==Stage.Pause?"本局将结束。":"确定返回桌面吗？","退出",()=>Application.Quit());

    private void Confirm(string title, string message, string label, Action yes, Action no = null)
    {
        changedFrame = Time.frameCount;
        void Cancel() { Dismiss(); no?.Invoke(); }
        cancelModal = Cancel;
        view.Prompt(title, message, label, () => { Dismiss(); yes(); }, Cancel);
    }

    private void Dismiss()
    {
        view.Dismiss();
        cancelModal = null;
        changedFrame = Time.frameCount;
    }

    private void Back()
    {
        if(cancelModal!=null){cancelModal();return;}
        if(section==Section.Exhibit){EndExhibit();return;}
        if(section==Section.Inspect){EndInspection();return;}
        if(section==Section.Setup){Commands(stage==Stage.Title?showingRecords?"scores":"deploy":"change");return;}
        if(section==Section.Guide){Commands("guide");return;}
        if(section==Section.Preferences){ExitPreferences();return;}
        if(stage==Stage.Pause)EnterGameplay();
        else if(stage==Stage.Result)Home();
        else Quit();
    }

    private void Update()
    {
        if(exhibit!=null)exhibit.Advance(Time.unscaledDeltaTime);
        else if(bench!=null)UpdateBench();
        if(waitForWindow)
        {
            // Keep resolution rollback ticking even in the background. Do
            // not route the refocusing mouse click to the Continue command.
            if(previewText!=null)UpdatePreferences();
            if(windowInactive || Time.frameCount<=changedFrame || Input.GetMouseButton(0))return;
            waitForWindow=false;
            view.Root.SetEnabled(true);
            return;
        }
        if(bypass || menuProbe || loading || Time.frameCount<=changedFrame)return;
        if(stage!=Stage.Gameplay && Input.GetKeyDown(KeyCode.Tab) &&
            (Input.GetKey(KeyCode.LeftAlt) || Input.GetKey(KeyCode.RightAlt)))
        {
            if(captureAction!=null)cancelModal?.Invoke();
            return;
        }
        if(stage==Stage.Gameplay && Input.GetKeyDown(KeyCode.F1) && !GameSettings.Current.TryGetConflict(BindingAction.Pause,KeyCode.F1,out _) &&
           GameSettings.Current.Binding(BindingAction.Pause)!=KeyCode.F1)
        {
            SetHintsEnabled(GameSettings.Current.hideHints);
            return;
        }
        if (stage == Stage.Gameplay)
        {
            if (!MissionDirector.IsGameOver && GameSettings.Current.Pressed(BindingAction.Pause)) SetPaused(true);
            return;
        }
        if (UpdatePreferences() || MapShortcut() || ManualShortcut()) return;
        if (section==Section.Exhibit && HandleExhibit()) return;
        if (section==Section.Inspect && Manipulate()) return;
        if (Input.GetKeyDown(KeyCode.Escape) || (stage == Stage.Pause && section == Section.Commands &&
            !view.InDialog && PauseShortcutPressed())) Back();
        else if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter)) ConfirmSelection();
        else if (Input.GetKeyDown(KeyCode.Space)) view.Activate();
        else if (Input.GetKeyDown(KeyCode.Tab) && !view.InDialog && section == Section.Preferences)
            SwitchTab(Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift) ? -1 : 1);
        else if (Input.GetKeyDown(KeyCode.Tab)) view.Move(Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift)?-1:1);
        else if (Navigate(KeyCode.UpArrow, KeyCode.W)) view.Move(-1);
        else if (Navigate(KeyCode.DownArrow, KeyCode.S)) view.Move(1);
        else if (Navigate(KeyCode.LeftArrow, KeyCode.A)) view.Change(-1);
        else if (Navigate(KeyCode.RightArrow, KeyCode.D)) view.Change(1);
    }

    private void ConfirmSelection()
    {
        if(section==Section.Setup && !view.InDialog && view.Selected!="back")
            view.SelectKey("launch");
        view.Activate();
    }

    private static bool PauseShortcutPressed()
    {
        // A remapped pause binding must not intercept menu clicks or navigation.
        var key = GameSettings.Current.Binding(BindingAction.Pause);
        if (key >= KeyCode.Mouse0 || key == KeyCode.Return || key == KeyCode.KeypadEnter || key == KeyCode.Space ||
            key == KeyCode.Tab || key == KeyCode.UpArrow || key == KeyCode.DownArrow || key == KeyCode.LeftArrow ||
            key == KeyCode.RightArrow || key == KeyCode.W || key == KeyCode.S || key == KeyCode.A || key == KeyCode.D)
            return false;
        return Input.GetKeyDown(key);
    }

    private bool Navigate(KeyCode arrow, KeyCode letter)
    {
        bool arrowDown = Input.GetKeyDown(arrow);
        if (arrowDown || Input.GetKeyDown(letter))
        {
            heldDirection = view.InDialog ? KeyCode.None : arrowDown ? arrow : letter;
            pressedAt = Time.unscaledTime;
            nextRepeat = pressedAt + .32f;
            return true;
        }
        if (heldDirection != arrow && heldDirection != letter) return false;
        if (view.InDialog || !Input.GetKey(heldDirection)) { heldDirection = KeyCode.None; return false; }
        if (Time.unscaledTime < nextRepeat) return false;
        nextRepeat = Time.unscaledTime + (Time.unscaledTime - pressedAt < 1.2f ? .085f : .052f);
        return true;
    }
}
