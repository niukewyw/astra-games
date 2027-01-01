using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;

public sealed class FrontEndTests
{
    [Test]
    public void EachZoneHasASingleDirectSelectorWithARealImage()
    {
        Assert.That(MissionSession.MapCount,Is.EqualTo(6));
        var names=new HashSet<string>();
        for(int i=0;i<MissionSession.MapCount;i++)
        {
            string id=MissionSession.MapAt(i);
            Assert.That(MissionSession.MapIndex(id),Is.EqualTo(i));
            Assert.That(names.Add(MissionSession.NameOf(id)),Is.True,id);
            var picture=Resources.Load<Texture2D>("Maps/"+id);
            Assert.That(picture,Is.Not.Null,id);
            Assert.That(picture.width,Is.GreaterThanOrEqualTo(960));
            Assert.That(picture.height,Is.GreaterThanOrEqualTo(540));
        }
    }

    [Test]
    public void EachTravelCardGivesARealTerrainHint()
    {
        var set=new HashSet<string>();
        for(int n=0;n<MissionSession.MapCount;n++)
        {
            var text=TransitBoard.Advice(MissionSession.MapAt(n));
            Assert.That(set.Add(text),Is.True);
            Assert.That(text.Length,Is.InRange(12,40));
        }
        Assert.Throws<ArgumentOutOfRangeException>(()=>TransitBoard.Advice("nowhere"));
    }

    [Test]
    public void MenuLayersAndF17AreInResources()
    {
        foreach(string id in new[]{"FrontEnd","Preferences","TacticalExhibit","HeliosMenu"})
            Assert.That(Resources.Load<StyleSheet>(id),Is.Not.Null,id);
        var picture=Resources.Load<Texture2D>("Watch");
        Assert.That(picture,Is.Not.Null);
        Assert.That(picture.width/(float)picture.height,Is.EqualTo(16f/9f).Within(.01f));
    }

    [Test]
    public void HandbookCoversEveryMappedActionAndTheSixLocations()
    {
        var chapters=FieldHandbook.Chapters();
        var bindings=new HashSet<BindingAction>();
        var zones=new HashSet<int>();
        Assert.That(chapters.Length,Is.EqualTo(10),"Shortcuts 1 through 0");
        var names=new HashSet<string>();
        foreach(var chapter in chapters)
        {
            Assert.That(names.Add(chapter.Name),Is.True,chapter.Name);
            Assert.That(chapter.Rows.Length,Is.InRange(3,5),chapter.Name);
            foreach(var row in chapter.Rows)
            {
                Assert.That(row.Subject,Is.Not.Empty);
                Assert.That(row.Detail,Is.Not.Empty);
                if(row.Map>=0)
                {
                    Assert.That(zones.Add(row.Map),Is.True);
                    Assert.That(row.Subject,Is.EqualTo(MissionSession.NameOf(MissionSession.MapAt(row.Map))));
                }
                foreach(var key in row.Keys)bindings.Add(key);
            }
        }
        CollectionAssert.AreEquivalent(Enum.GetValues(typeof(BindingAction)),bindings);
        CollectionAssert.AreEquivalent(new[]{0,1,2,3,4,5},zones);
    }

    [TestCase(0,0,"—")]
    [TestCase(7,11,"64%")]
    [TestCase(7,7,"100%")]
    [TestCase(10,7,"100%")]
    [TestCase(0,31,"0%")]
    public void FiringAccuracyIsPerShot(int hits,int fired,string report)
        =>Assert.That(RoundPanel.Accuracy(hits,fired),Is.EqualTo(report));

    [TestCase(ArenaMode.Sweep,"战区肃清","剩余目标  2")]
    [TestCase(ArenaMode.Control,"全区控制","已控制  1 / 3  区")]
    [TestCase(ArenaMode.Survival,"守住战区","已守住  2 / 5  波")]
    public void MatchHeadersReflectTheActualWinCondition(ArenaMode mode,string title,string status)
    {
        Assert.That(RoundPanel.Success(mode),Is.EqualTo(title));
        Assert.That(RoundPanel.Progress(mode,2,1,2,false),Is.EqualTo(status));
    }

    [TestCase(false,50,13,0,0,0)]
    [TestCase(true,25,100,800,75,1100)]
    [TestCase(true,125,375,800,300,0)]
    [TestCase(true,-3,590,800,0,0)]
    [TestCase(true,35,30.7f,800,105,1378)]
    public void ReceiptPartsAddUpToThePreexistingScore(bool won,float health,float duration,int clear,int life,int speed)
    {
        var points=new ArenaRules.Points(13,3,2,0,health,duration,won);
        Assert.That(points.Health,Is.EqualTo(life));
        Assert.That(points.Clear,Is.EqualTo(clear));
        Assert.That(points.Speed,Is.EqualTo(speed));
        Assert.That(points.Total,Is.EqualTo(1300+375+1000+clear+life+speed));
        Assert.That(ArenaRules.Score(13,3,2,0,health,duration,won),Is.EqualTo(points.Total));
        var survival=new ArenaRules.Points(0,0,0,5,health,duration,won);
        Assert.That(survival.Progress,Is.EqualTo(1375));
    }
}
