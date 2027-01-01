using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using UnityEngine;

public sealed class ArenaRulesTests
{
    [TestCase("HeliosDeck")]
    [TestCase("TideDeck")]
    [TestCase("MareDeck")]
    [TestCase("ForgeDeck")]
    [TestCase("StratusDeck")]
    [TestCase("BathyalDeck")]
    public void ArenaPrefabOnlyHasBoundComponentsAndSolidSupplyStations(string id)
    {
        var deck=Resources.Load<GameObject>("Station/"+id);
        Assert.That(deck,Is.Not.Null);
        var spots=id switch
        {
            "HeliosDeck"=>deck.GetComponent<HeliosStation>().Supplies,
            "TideDeck"=>deck.GetComponent<TideDeck>().Supplies,
            "MareDeck"=>deck.GetComponent<MareDeck>().Supplies,
            "BathyalDeck"=>deck.GetComponent<BathyalDeck>().Supplies,
            "StratusDeck"=>deck.GetComponent<StratusDeck>().Supplies,
            _=>deck.GetComponent<ForgeDeck>().Supplies
        };
        Assert.That(spots,Has.Length.EqualTo(2));
        Assert.That(spots[0] && spots[1] && spots[0]!=spots[1]);
        Assert.That(Vector3.Distance(spots[0].position,spots[1].position),Is.GreaterThan(5f));
        foreach(var piece in deck.GetComponentsInChildren<Component>(true))
            Assert.That(piece!=null,"Missing script in "+id);
        foreach(var go in deck.GetComponentsInChildren<Transform>(true))
            Assert.That(go.gameObject.activeSelf || go.GetComponent<Renderer>()!=null ||
                go.childCount>0 || go.GetComponents<Component>().Length>1,
                "Dormant empty marker in "+id+"/"+go.name);
    }

    // Match the exported geometry probes in Tools/Foundry/mare_clearance.py.
    // Use the prefab directly, leaving the loaded editor scene and physics world untouched.
    private static BoxCollider CargoCover(string label,string source)
    {
        var deck=Resources.Load<GameObject>("Station/MareDeck");
        Assert.That(deck,Is.Not.Null);
        var matches=Array.FindAll(deck.GetComponentsInChildren<BoxCollider>(true),c=>c.name==label);
        Assert.That(matches.Length,Is.EqualTo(1));
        var body=matches[0];
        Assert.That(body.gameObject.layer,Is.EqualTo(RuntimeNavMeshBuilder.GeometryLayer));
        Assert.That(body.enabled && !body.isTrigger);
        var shell=body.transform.parent;
        Assert.That(shell.name,Does.StartWith("FoundryShore"+source));
        Assert.IsNotEmpty(shell.GetComponentsInChildren<MeshRenderer>());
        return body;
    }

    [Test]
    public void MareApproachHasHeadroomAndAPassageBesideTheReel()
    {
        var plate=CargoCover("Intake baffle","Shield");
        var reel=CargoCover("Deflector","Reel");
        Bounds WorldBounds(BoxCollider box)
        {
            var bounds=new Bounds(box.transform.TransformPoint(box.center),Vector3.zero);
            for(int i=0;i<8;i++)
            {
                var sign=new Vector3((i&1)==0?-1:1,(i&2)==0?-1:1,(i&4)==0?-1:1);
                bounds.Encapsulate(box.transform.TransformPoint(box.center+Vector3.Scale(sign,box.size*.5f)));
            }
            return bounds;
        }
        var raised=WorldBounds(plate);
        Assert.That(raised.min.y,Is.EqualTo(-.1f).Within(.002f));
        Assert.That(raised.max.y,Is.EqualTo(1.9f).Within(.002f));
        Assert.That(raised.min.z-WorldBounds(reel).max.z,Is.GreaterThan(2f));
    }

    [TestCase(0f,true,false)]
    [TestCase(2f,true,true)]
    [TestCase(3.44f,true,true)]
    [TestCase(4f,true,true)]
    [TestCase(6f,true,true)]
    [TestCase(8f,false,false)]
    public void MareScreenBreaksOpeningCrossfireWithoutClosingEastLane(float x,bool first,bool airlock)
    {
        var plate=CargoCover("Intake baffle","Shield");
        var bounds=new Bounds(plate.center,plate.size);
        var start=plate.transform.InverseTransformPoint(new Vector3(x,1.45f,-10.54f));
        bool Blocked(float z)
        {
            var delta=plate.transform.InverseTransformPoint(new Vector3(8,1.3f,z))-start;
            return bounds.IntersectRay(new Ray(start,delta),out float at) && at<delta.magnitude;
        }
        Assert.That(Blocked(-7),Is.EqualTo(first));
        Assert.That(Blocked(1),Is.EqualTo(airlock));
    }

    [Test]
    public void MapModeAndDifficultyAreIndependentAndAvailableFromFirstRun()
    {
        var cells=new HashSet<int>();
        var labels=new HashSet<string>();
        var scores=new ArenaRecords();
        Assert.That(Enum.GetValues(typeof(ArenaMode)).Length,Is.EqualTo(MissionSession.ModeCount));
        for(int m=0;m<MissionSession.MapCount;m++)
        {
            string map=MissionSession.MapAt(m);
            Assert.That(MissionSession.MapIndex(map),Is.EqualTo(m));
            Assert.That(labels.Add(MissionSession.NameOf(map)));
            Assert.IsNotEmpty(MissionSession.Terrain(map));
            foreach(ArenaMode mode in Enum.GetValues(typeof(ArenaMode)))
            for(int d=0;d<MissionSession.DifficultyCount;d++)
            {
                string level=MissionSession.LevelAt(d);
                Assert.That(MissionSession.DifficultyIndex(level),Is.EqualTo(d));
                Assert.IsNotEmpty(MissionSession.Rule(mode));
                Assert.That(MissionSession.Valid(map,mode,level));
                Assert.That(scores.Get(map,mode,level).attempts,Is.Zero);
                int index=ArenaRecords.Index(map,mode,level);
                Assert.That(cells.Add(index));
                Assert.That(index,Is.InRange(0,ArenaRecords.Count-1));
                Assert.That(scores.Record(map,mode,level,true,93+index,458+index));
            }
        }
        Assert.That(cells.Count,Is.EqualTo(ArenaRecords.Count));
        var restored=JsonUtility.FromJson<ArenaRecords>(JsonUtility.ToJson(scores));
        Assert.That(ArenaRecords.Check(restored),Is.EqualTo(VerifiedJson.Record.Valid));
        Assert.That(restored.Get("helios",ArenaMode.Sweep,"casual").highScore,Is.EqualTo(458));
        Assert.That(restored.Get("mare",ArenaMode.Control,"veteran").highScore,Is.EqualTo(484));
    }

    [TestCase("",0,"casual")]
    [TestCase(null,0,"standard")]
    [TestCase("helios",-1,"standard")]
    [TestCase("mare",3,"standard")]
    [TestCase("tidal",2,null)]
    [TestCase("tidal",2,"unknown")]
    public void RejectUnroutableCombinations(string map,int mode,string level)
    {
        Assert.That(!MissionSession.Valid(map,(ArenaMode)mode,level));
        Assert.Throws<ArgumentOutOfRangeException>(()=>ArenaRecords.Index(map,(ArenaMode)mode,level));
    }

    [TestCase(0,0,0,true)]
    [TestCase(3.45f,.01f,0,true)]
    [TestCase(3.47f,0,0,false)]
    [TestCase(2.5f,.1f,2.5f,false)]
    [TestCase(0,1.5f,0,true)]
    [TestCase(0,2.16f,0,false)]
    [TestCase(0,-1,0,false)]
    [TestCase(0,TideDeck.Gallery,0,false)]
    public void CaptureIsACylinderOnOneFloor(float x,float y,float z,bool inside)
    {
        var center=new Vector3(0,.03f,-5);
        Assert.That(ArenaRules.Inside(center,center+new Vector3(x,y,z)),Is.EqualTo(inside));
    }

    [TestCase(30,"casual",7)]
    [TestCase(60,"standard",9)]
    [TestCase(120,"veteran",12)]
    public void LeavingOrContestingHoldsEarnedProgress(int hz,string level,int seconds)
    {
        float p=.23f;
        float hold=ArenaRules.HoldSeconds(level);
        Assert.That(hold,Is.EqualTo(seconds));
        foreach(bool present in new[]{false,true})
        foreach(bool disputed in new[]{false,true})
        {
            if(present && !disputed)continue;
            Assert.That(ArenaRules.Occupy(p,.5f,present,disputed,hold),Is.EqualTo(p));
        }
        foreach(float dt in new[]{float.NaN,float.PositiveInfinity,0f,-.25f})
            Assert.That(ArenaRules.Occupy(p,dt,true,false,hold),Is.EqualTo(p));
        p=0;
        for(int i=0;i<seconds*hz-1;i++)p=ArenaRules.Occupy(p,1f/hz,true,false,hold);
        Assert.That(p,Is.InRange(.99f,.99999f));
        Assert.That(ArenaRules.Occupy(p,2f/hz,true,false,hold),Is.EqualTo(1f));
    }

    [Test]
    public void SurvivalDifficultyEscalatesAndHonoursTheLiveBudget()
    {
        int members=0;
        for(int i=1;i<=ArenaRules.Waves;i++)
        {
            int added=ArenaRules.Squads(i)*CombatEncounter.SquadSize;
            Assert.That(added,Is.EqualTo(i<3?3:6));
            members+=added;
        }
        Assert.That(ArenaRules.RestSeconds,Is.InRange(4,10));
        Assert.That(members,Is.EqualTo(24));
    }

    [Test]
    public void ScoreSeparatesObjectivesKillsAndTimeBonus()
    {
        Assert.That(ArenaRules.Score(3,1,0,0,84,11,false),Is.EqualTo(425));
        Assert.That(ArenaRules.Score(3,1,2,1,84,11,false),Is.EqualTo(1700));
        Assert.That(ArenaRules.Score(3,1,2,1,84,11,true),Is.EqualTo(4208));
        Assert.That(ArenaRules.Score(3,1,2,1,100,9999,true),Is.EqualTo(2800));
    }
}

public sealed class ArenaRecordTests
{
    private const string Map="tidal",Level="standard";
    private const ArenaMode Mode=ArenaMode.Survival;
    [Test]
    public void FasterAndHigherScoresCanComeFromDifferentMatches()
    {
        var data=new ArenaRecords();
        Assert.IsFalse(data.Record(Map,Mode,Level,false,10,9900));
        Assert.IsTrue(data.Record(Map,Mode,Level,true,41,3000));
        Assert.IsTrue(data.Record(Map,Mode,Level,true,39,2980));
        Assert.IsTrue(data.Record(Map,Mode,Level,true,46,3100));
        Assert.IsFalse(data.Record(Map,Mode,Level,true,47,3100));
        Assert.IsFalse(data.Record(Map,Mode,Level,false,9,7000));
        var r=data.Get(Map,Mode,Level);
        Assert.That(r.wins,Is.EqualTo(4));
        Assert.That(r.attempts,Is.EqualTo(6));
        Assert.That(r.highScore,Is.EqualTo(3100));
        Assert.That(r.fastest,Is.EqualTo(39f));
        Assert.That(data.Get(Map,Mode,"casual").attempts,Is.Zero);
    }
    [TestCase(float.NaN,5)]
    [TestCase(float.PositiveInfinity,10)]
    [TestCase(0,5)]
    [TestCase(10,-1)]
    public void InvalidMatchCannotPolluteOtherResults(float duration,int score)
    {
        var data=new ArenaRecords();
        Assert.Throws<ArgumentOutOfRangeException>(()=>data.Record(Map,Mode,Level,true,duration,score));
        Assert.That(data.Get(Map,Mode,Level).attempts,Is.Zero);
    }

    [TestCase(1,36)]
    [TestCase(2,45)]
    public void OlderBoardKeepsEveryScoreAndOnlyAppendsEmptyCells(int version,int count)
    {
        var entries=new string[count];
        for(int i=0;i<entries.Length;i++)
            entries[i]="{\"attempts\":2,\"wins\":1,\"fastest\":23.5,\"highScore\":"+(100+i)+"}";
        var decoded=JsonUtility.FromJson<ArenaRecords>("{\"version\":"+version+",\"board\":["+string.Join(",",entries)+"]}");
        Assert.That(ArenaRecords.Check(decoded),Is.EqualTo(VerifiedJson.Record.Valid));
        Assert.That(ArenaRecords.Check(decoded),Is.EqualTo(VerifiedJson.Record.Valid));
        int index=0;
        foreach(var map in new[]{"helios","tidal","mare","forge","stratus","bathyal"})
        foreach(ArenaMode mode in Enum.GetValues(typeof(ArenaMode)))
        for(int d=0;d<3;d++,index++)
        {
            string level=MissionSession.LevelAt(d);
            var cell=decoded.Get(map,mode,level);
            Assert.That(cell.highScore,Is.EqualTo(index<count?100+index:0));
            Assert.That(cell.attempts,Is.EqualTo(index<count?2:0));
            Assert.That(cell.wins,Is.EqualTo(index<count?1:0));
            Assert.That(cell.fastest,Is.EqualTo(index<count?23.5f:0));
        }
        Assert.That(decoded.Record("bathyal",ArenaMode.Control,"veteran",true,81,655));
        var restored=JsonUtility.FromJson<ArenaRecords>(JsonUtility.ToJson(decoded));
        Assert.That(ArenaRecords.Check(restored),Is.EqualTo(VerifiedJson.Record.Valid));
        Assert.That(restored.Get("bathyal",ArenaMode.Control,"veteran").highScore,Is.EqualTo(655));
        Assert.That(restored.Get("forge",ArenaMode.Control,"veteran").highScore,Is.EqualTo(135));
    }

    [TestCase(1,35)]
    [TestCase(1,37)]
    [TestCase(1,45)]
    [TestCase(2,36)]
    [TestCase(2,44)]
    [TestCase(2,54)]
    [TestCase(3,45)]
    [TestCase(3,53)]
    [TestCase(3,55)]
    public void IncompleteBoardDoesNotTriggerMigration(int version,int count)
    {
        var body=string.Join(",",System.Linq.Enumerable.Repeat("{}",count));
        var data=JsonUtility.FromJson<ArenaRecords>("{\"version\":"+version+",\"board\":["+body+"]}");
        Assert.That(ArenaRecords.Check(data),Is.EqualTo(VerifiedJson.Record.Invalid));
    }

    [Test]
    public void InvalidStorageIsRejected()
    {
        Assert.That(ArenaRecords.Check(null),Is.EqualTo(VerifiedJson.Record.Invalid));
        var data=new ArenaRecords();
        JsonUtility.FromJsonOverwrite("{\"version\":17}",data);
        Assert.That(ArenaRecords.Check(data),Is.EqualTo(VerifiedJson.Record.Unsupported));
        JsonUtility.FromJsonOverwrite("{\"version\":1,\"board\":[]}",data);
        Assert.That(ArenaRecords.Check(data),Is.EqualTo(VerifiedJson.Record.Invalid));
        var r=new ArenaRecords.Result{attempts=2,wins=1,fastest=4};
        Assert.That(r.Valid);
        r.wins=3;
        Assert.IsFalse(r.Valid);
        r.wins=0;
        Assert.IsFalse(r.Valid);
        r.fastest=0;
        r.highScore=-1;
        Assert.IsFalse(r.Valid);
    }

    [Test]
    public void CorruptPrimaryRecoversWithoutRotatingOverGoodBackup()
    {
        var temp=Path.Combine(Path.GetTempPath(),"TideScores-"+Guid.NewGuid().ToString("N"));
        string path=Path.Combine(temp,"board.json");
        string backup=Path.ChangeExtension(path,".bak");
        try
        {
            var data=new ArenaRecords();
            data.Record(Map,Mode,Level,true,19,3210);
            Assert.That(VerifiedJson.Save(path,data,ArenaRecords.Check,out _));
            data.Record(Map,Mode,Level,true,18,3310);
            Assert.That(VerifiedJson.Save(path,data,ArenaRecords.Check,out _));
            byte[] old=File.ReadAllBytes(backup);
            File.WriteAllText(path,"{");
            Assert.That(VerifiedJson.Load(path,ArenaRecords.Check,out ArenaRecords book,out bool fromBackup,out _));
            Assert.That(fromBackup);
            Assert.That(book.Get(Map,Mode,Level).wins,Is.EqualTo(1));
            Assert.That(VerifiedJson.Save(path,book,ArenaRecords.Check,out _));
            Assert.That(File.ReadAllBytes(backup),Is.EqualTo(old));
        }
        finally
        {
            if(File.Exists(path))File.Delete(path);
            if(File.Exists(backup))File.Delete(backup);
            if(Directory.Exists(temp))Directory.Delete(temp);
        }
    }

    [TestCase(0,1,.3f,8f,0f,false)]
    [TestCase(0,1,5.99f,6f,0f,false)]
    [TestCase(0,1,.3f,5.8f,0f,true)]
    [TestCase(0,1,6f,20f,0f,true)]
    [TestCase(1,2,0f,45f,0f,true)]
    [TestCase(2,2,0f,45f,0f,true)]
    [TestCase(1,1,98f,0f,.119f,false)]
    [TestCase(2,1,98f,0f,0f,false)]
    [TestCase(1,1,2f,4f,.12f,true)]
    [TestCase(2,1,7f,11f,.18f,true)]
    public void ApproachAndHeldProgressPaceTheDefense(int area,int pending,float elapsed,float distance,float capture,bool allowed)
    {
        Assert.That(ArenaWildlife.DispatchAllowed(area,pending,elapsed,distance*distance,capture),Is.EqualTo(allowed));
    }
}
