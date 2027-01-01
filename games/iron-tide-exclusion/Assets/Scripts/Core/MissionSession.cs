using System;
using UnityEngine;
using UnityEngine.SceneManagement;

public enum ArenaMode { Sweep, Survival, Control }

/// <summary>One independent selection per match. Every combination is available at startup.</summary>
public static class MissionSession
{
    public const string StationId = "helios";
    public const string TideId = "tidal";
    public const string DockId = "mare";
    public const string ForgeId = "forge";
    public const string StratusId = "stratus";
    public const string BathyalId = "bathyal";
    public const int MapCount = 6, ModeCount = 3, DifficultyCount = 3;
    public static string MissionId { get; private set; }=StationId;
    public static string Difficulty { get; private set; }="standard";
    public static ArenaMode Mode { get; private set; }
    public static bool AtTide => MissionId == TideId;
    public static bool AtBathyal => MissionId == BathyalId;
    public static bool AtStratus => MissionId == StratusId;
    public static bool AtForge => MissionId == ForgeId;
    public static bool AtDock => MissionId == DockId;
    public static bool Playing { get; private set; }
    public static bool IsAutomated { get; private set; }
    public static int MapIndex(string id) => id switch { StationId => 0, TideId => 1, DockId => 2, ForgeId => 3, StratusId => 4, BathyalId => 5, _ => -1 };
    public static string MapAt(int n) => n switch {
        0 => StationId, 1 => TideId, 2 => DockId, 3 => ForgeId, 4 => StratusId, 5 => BathyalId, _ => throw new ArgumentOutOfRangeException(nameof(n)) };
    public static string NameOf(string id) => id switch {
        StationId => "日冕铸站", TideId => "潮汐井", DockId => "月海货港", ForgeId => "蚀铁熔峡", StratusId => "云海阵列", BathyalId => "深海穹舱", _ => throw new ArgumentOutOfRangeException(nameof(id)) };
    public static string Terrain(string id) => id switch {
        StationId => "近距离交火  /  双向冷凝廊", TideId => "双层环廊  /  升降机与高压蒸汽",
        DockId => "开阔货场  /  高架轨道与重型吊运机",
        ForgeId => "铸造峡谷  /  熔流桥与侧翼高台",
        StratusId => "云上电站  /  球芯放电与西侧回廊",
        BathyalId => "海底观测站  /  升降潜水钟与双层管廊", _ => throw new ArgumentOutOfRangeException(nameof(id)) };
    public static string ModeName(ArenaMode mode) => mode switch {
        ArenaMode.Sweep => "全域清剿", ArenaMode.Survival => "浪潮生存", ArenaMode.Control => "区域压制",
        _ => throw new ArgumentOutOfRangeException(nameof(mode)) };
    public static string Rule(ArenaMode mode) => mode switch {
        ArenaMode.Sweep => "歼灭战区内的全部敌人，击破重装目标。",
        ArenaMode.Survival => "抵御五波混编敌群。波次之间可恢复生命、弹药和投掷物。",
        ArenaMode.Control => "依次占领三个区域。站在地标内，清除入圈的敌人。",
        _ => throw new ArgumentOutOfRangeException(nameof(mode)) };
    public static int DifficultyIndex(string level) => level switch { "casual" => 0, "standard" => 1, "veteran" => 2, _ => -1 };
    public static string LevelAt(int n) => n switch {
        0 => "casual", 1 => "standard", 2 => "veteran", _ => throw new ArgumentOutOfRangeException(nameof(n)) };
    public static string LevelName(string level) => level switch {
        "casual" => "休闲", "standard" => "标准", "veteran" => "老兵", _ => throw new ArgumentOutOfRangeException(nameof(level)) };
    public static bool Valid(string map,ArenaMode mode,string level) =>
        MapIndex(map)>=0 && (uint)mode<ModeCount && DifficultyIndex(level)>=0;

    private static bool launch,transitioning;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Reset()
    {
        MissionId=StationId;
        Mode=ArenaMode.Sweep;
        Difficulty="standard";
        Playing=IsAutomated=launch=transitioning=false;
        Time.timeScale=1f;
        AudioListener.pause=false;
#if UNITY_EDITOR || TIDE_QA
        var args=Environment.GetCommandLineArgs();
        IsAutomated=Array.Exists(args,ProductMenuController.IsDiagnostic);
        if(!IsAutomated)return;
        static string Arg(string[] a,string key,string fallback)
        {
            int i=Array.IndexOf(a,key);
            return i>=0 && i+1<a.Length?a[i+1]:fallback;
        }
        var map=Arg(args,"-map",Array.IndexOf(args,"-mantleprobe")>=0?TideId:StationId);
        var level=Arg(args,"-level","standard");
        if(!Enum.TryParse(Arg(args,"-mode","Sweep"),true,out ArenaMode mode) || !Valid(map,mode,level))
            throw new ArgumentException("Invalid arena selection");
        MissionId=map;
        Mode=mode;
        Difficulty=level;
        launch=Array.IndexOf(args,"-menuprobe")<0 && Array.IndexOf(args,"-inspectprobe")<0 &&
            Array.IndexOf(args,"-exhibitprobe")<0 && Array.IndexOf(args,"-titleview")<0;
#endif
    }

    public static void BeginScene()
    {
        Playing=launch;
        launch=transitioning=false;
        Time.timeScale=1f;
        AudioListener.pause=false;
    }

    public static bool Deploy(string map,ArenaMode mode,string level)
    {
        if(!Valid(map,mode,level) || transitioning)return false;
        string oldMap=MissionId,oldLevel=Difficulty;
        var oldMode=Mode;
        MissionId=map;Mode=mode;Difficulty=level;
        bool ok=false;
        try { ok=Travel(true); return ok; }
        finally { if(!ok){MissionId=oldMap;Mode=oldMode;Difficulty=oldLevel;} }
    }
    public static bool Redeploy()=>Deploy(MissionId,Mode,Difficulty);
    public static bool Home()=>Travel(false);

    private static bool Travel(bool play)
    {
        var scene=SceneManager.GetActiveScene();
        if(transitioning || scene.buildIndex<0)return false;
        transitioning=true;
        launch=play;
        try { SceneManager.LoadScene(scene.buildIndex); }
        catch { transitioning=launch=false; throw; }
        return true;
    }

    public static SentinelTuning Enemy(EnemyType type)
    {
        var profile=SentinelTuning.For(type);
        if(Difficulty=="casual")
        {
            profile.Damage*=.55f;
            profile.ShotInterval*=1.25f;
            profile.WindupSeconds*=1.35f;
            profile.Health*=.8f;
        }
        else if(Difficulty=="veteran")
        {
            profile.Damage*=1.35f;
            profile.ReactionSeconds*=.75f;
            profile.ShotInterval*=.84f;
            profile.Speed*=1.1f;
        }
        return profile;
    }

    public static void Apply(GameSettings options)
    {
        AudioFeedback.Instance?.Apply(options);
        PlayerController.MouseSensitivity = options.sensitivity;
        PlayerController.BaseFov = options.fieldOfView;
        if (PlayerController.Instance && PlayerController.Instance.PlayerCamera)
            PlayerController.Instance.PlayerCamera.fieldOfView = options.fieldOfView;
        if (IsAutomated) return;
        if (options.qualityLevel>=0 && options.qualityLevel<QualitySettings.names.Length && options.qualityLevel!=QualitySettings.GetQualityLevel())
            QualitySettings.SetQualityLevel(options.qualityLevel,true);
        if(AtTide) TideLighting.ApplyBudget();
        QualitySettings.vSyncCount = 0;
        Application.targetFrameRate=options.targetFps;
        if (options.width>0 && options.height>0 &&
            (Screen.width!=options.width || Screen.height!=options.height || Screen.fullScreen!=options.fullscreen))
            Screen.SetResolution(options.width,options.height,options.fullscreen ? FullScreenMode.FullScreenWindow : FullScreenMode.Windowed);
    }

}
