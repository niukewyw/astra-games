using System;
using System.IO;
using UnityEngine;

/// <summary>Independent local records. A match never changes the availability of any playlist.</summary>
[Serializable]
public sealed class ArenaRecords
{
    [Serializable]
    public struct Result
    {
        public int wins, attempts, highScore;
        public float fastest;
        internal bool Valid => wins>=0 && attempts>=wins && highScore>=0 && float.IsFinite(fastest) &&
            (wins==0?fastest==0f:fastest>0f);
    }

    internal const int Count=MissionSession.MapCount*MissionSession.ModeCount*MissionSession.DifficultyCount;
    // The outer key is the map, so old tables are an intact prefix.
    private const int CurrentVersion=3;
    [SerializeField] private int version=CurrentVersion;
    [SerializeField] private Result[] board=new Result[Count];
    public static int Index(string map,ArenaMode mode,string difficulty)
    {
        if(!MissionSession.Valid(map,mode,difficulty))throw new ArgumentOutOfRangeException(nameof(mode));
        return (MissionSession.MapIndex(map)*MissionSession.ModeCount+(int)mode)*MissionSession.DifficultyCount+
            MissionSession.DifficultyIndex(difficulty);
    }
    public Result Get(string map,ArenaMode mode,string difficulty)=>board[Index(map,mode,difficulty)];

    internal bool Record(string map,ArenaMode mode,string difficulty,bool won,float seconds,int score)
    {
        if(!float.IsFinite(seconds) || seconds<=0f || score<0)throw new ArgumentOutOfRangeException(nameof(seconds));
        ref var r=ref board[Index(map,mode,difficulty)];
        if(r.attempts<int.MaxValue)++r.attempts;
        if(!won)return false;
        bool improved=r.wins==0 || r.highScore<score || seconds<r.fastest;
        if(r.wins<int.MaxValue)++r.wins;
        r.highScore=Math.Max(r.highScore,score);
        if(r.fastest==0 || r.fastest>seconds)r.fastest=seconds;
        return improved;
    }
    internal static VerifiedJson.Record Check(ArenaRecords data)
    {
        if(data==null || data.version<1)return VerifiedJson.Record.Invalid;
        if(data.version>CurrentVersion)return VerifiedJson.Record.Unsupported;
        int expected=data.version switch { 1=>36, 2=>45, _=>Count };
        if(data.board==null || data.board.Length!=expected || !Array.TrueForAll(data.board,k=>k.Valid))
            return VerifiedJson.Record.Invalid;
        if(data.version<CurrentVersion)
        {
            // In memory only. VerifiedJson saves over the primary at the next
            // completed match and retains the checked legacy file as its backup.
            Array.Resize(ref data.board,Count);
            data.version=CurrentVersion;
        }
        return VerifiedJson.Record.Valid;
    }
    private static string FilePath
    {
        get
        {
            string root=VerifiedJson.DirectoryFor("Records");
#if UNITY_EDITOR || TIDE_QA
            if(MissionSession.IsAutomated)root=Path.Combine(root,run);
#endif
            return Path.Combine(root,"arena.json");
        }
    }
#if UNITY_EDITOR || TIDE_QA
    private static readonly string run=Guid.NewGuid().ToString("N");
#endif
    public static ArenaRecords Read(out string note)
    {
        note="";
        if(VerifiedJson.Load(FilePath,Check,out ArenaRecords data,out var backup,out string error))
        {
            if(backup)note="已从备份载入个人战绩。";
            return data;
        }
        if(error!="not_found")note=error=="unsupported_version"?"战绩版本较新，将保留原文件。":"无法读取个人战绩。";
        return new ArenaRecords();
    }
    public bool Save(out string error)=>VerifiedJson.Save(FilePath,this,Check,out error);
}
