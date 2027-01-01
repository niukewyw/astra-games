using NUnit.Framework;
using UnityEngine;

public sealed class InspectionControlsTests
{
    [TestCase(960,720)]
    [TestCase(1280,720)]
    [TestCase(1920,1080)]
    [TestCase(2520,1080)]
    [TestCase(3840,1080)]
    public void RailClicksAndWheelNeverReachTheLens(int width,int height)
    {
        float pixels=height/900f;
        var root=new Rect(0,0,width/pixels,900);
        var rail=new Rect(root.width*.056f,28f,Mathf.Clamp(root.width*.228f,241,302),847f);
        for(int y=0;y<height;y+=32)
        {
            Assert.IsFalse(InspectionControls.OnModel(new Vector2(rail.xMax*pixels-1,y),width,height,root,rail));
            Assert.IsFalse(InspectionControls.OnModel(new Vector2((rail.xMax+7)*pixels,y),width,height,root,rail));
            Assert.IsTrue(InspectionControls.OnModel(new Vector2(.32f*width,y),width,height,root,rail));
        }
        Assert.IsFalse(InspectionControls.OnModel(new Vector2(width,4),width,height,root,rail));
        Assert.IsFalse(InspectionControls.OnModel(new Vector2(width*.5f,-1),width,height,root,rail));
        Assert.IsFalse(InspectionControls.OnModel(new Vector2(width*.5f,2),width,height,root,default));
    }

    [TestCase(3)]
    [TestCase(8)]
    [TestCase(9)]
    public void HorizontalOrderWrapsWithoutSkippingOrDuplicating(int count)
    {
        for(int step=-1;step<=1;step+=2)
        {
            int visited=0,slot=0;
            for(int stops=0;stops<count;stops++)
            {
                visited|=1<<slot;
                slot=InspectionControls.Adjacent(slot,count,step);
            }
            Assert.AreEqual(0,slot);
            Assert.AreEqual((1<<count)-1,visited);
        }
    }

    [TestCase(1,8,"gear")]
    [TestCase(2,9,"threat")]
    public void VerticalFocusEntersAndLeavesTheDirectoryOnTheCorrectSide(int page,int count,string prefix)
    {
        string Move(string name,int step)=>InspectionControls.GuideNeighbor(name,page,-1,count,step);
        string tab=page==1?"exhibit-kit":"exhibit-foes";
        Assert.AreEqual(tab,Move("exhibit-close",1));
        Assert.AreEqual("exhibit-close",Move(tab,-1));
        Assert.AreEqual(prefix+"-prev",Move(tab,1));
        Assert.AreEqual(prefix+"-slot-0",Move(prefix+"-prev",1));
        Assert.AreEqual(prefix+"-slot-2",Move(prefix+"-next",1));
        Assert.AreEqual(prefix+"-slot-"+(count-1),Move("exhibit-reset",-1));
        for(int i=0;i<count;i++)
        {
            int up=InspectionControls.Vertical(i,count,-1);
            int down=InspectionControls.Vertical(i,count,1);
            Assert.AreEqual(i<3?-1:i/3-1,up<0?-1:up/3);
            Assert.AreEqual(i>=6?count:Mathf.Min(count-1,i+3),down);
            string key=prefix+"-slot-"+i;
            var next=InspectionControls.GuideNeighbor(key,page,i,count,1);
            Assert.AreEqual(i>=6?"exhibit-reset":prefix+"-slot-"+down,next);
        }
        Assert.AreEqual(5,InspectionControls.Vertical(count-1,count,-1));
    }

    [Test]
    public void OperationAndRackShortcutsDoNotAssumeAnItemGrid()
    {
        Assert.AreEqual("exhibit-reset",InspectionControls.GuideNeighbor("exhibit-suit",0,-1,0,1));
        Assert.AreEqual("exhibit-suit",InspectionControls.GuideNeighbor("exhibit-reset",0,-1,0,-1));
        Assert.AreEqual("exhibit-suit",InspectionControls.GuideNeighbor("exhibit-close",0,-1,0,1));
        for(int i=0;i<3;i++)
        {
            var key="weapon-slot-"+i;
            Assert.AreEqual(key,InspectionControls.WeaponNeighbor("cycle-model",i,-1));
            Assert.AreEqual(key,InspectionControls.WeaponNeighbor("rack",i,1));
            Assert.AreEqual("cycle-model",InspectionControls.WeaponNeighbor(key,i,1));
            Assert.AreEqual("rack",InspectionControls.WeaponNeighbor(key,i,-1));
        }
    }

    [Test]
    public void EachDirectoryHasUniqueNamesThatFitTheNarrowestCell()
    {
        var names=new System.Collections.Generic.HashSet<string>();
        void Check(string title)
        {
            string name=InspectionControls.ShortTitle(title);
            Assert.That(name.Length,Is.InRange(1,4),title);
            Assert.IsTrue(names.Add(name),name);
        }
        foreach(var card in GearSpecimen.Guide)Check(card.Title);
        Assert.AreEqual(8,names.Count);
        names.Clear();
        foreach(var card in ThreatSpecimen.Guide)Check(card.Title);
        Assert.AreEqual(9,names.Count);
    }
}
