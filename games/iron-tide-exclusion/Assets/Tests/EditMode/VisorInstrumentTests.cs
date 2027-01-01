using NUnit.Framework;
using UnityEngine;

public sealed class VisorInstrumentTests
{
    [TestCase(960)]
    [TestCase(1125)]
    [TestCase(1200)]
    [TestCase(1440)]
    [TestCase(1600)]
    [TestCase(2100)]
    [TestCase(3200)]
    public void LiveKitAvoidsLifeAmmoAndCaptionsAtEveryScale(float width)
    {
        for(int i=15;i<=30;i++)
        {
            float request=i*.05f;
            var grid=new EquipmentLayout(width,request);
            var slot=new Rect(grid.KitLeft,900-grid.Bottom-EquipmentLayout.KitHeight*grid.KitScale,
                EquipmentLayout.KitWidth*grid.KitScale,EquipmentLayout.KitHeight*grid.KitScale);
            var ammo=new Rect(width-46-284*grid.Scale,900-36-119*grid.Scale,284*grid.Scale,119*grid.Scale);
            var life=new Rect(40,900-38-74*grid.Scale,413*grid.Scale,74*grid.Scale);
            var guide=new Rect(46,900-grid.TipBottom-32*grid.TipScale,grid.TipWidth*grid.TipScale,32*grid.TipScale);
            Assert.That(life.Overlaps(ammo) || life.Overlaps(slot) || ammo.Overlaps(slot),Is.False);
            Assert.That(guide.Overlaps(slot) || guide.Overlaps(life),Is.False);
            Assert.That(slot.xMin,Is.Positive);
            Assert.That(slot.xMax,Is.LessThan(width));
            foreach(float aim in new[]{0f,188f})
            {
                var text=new Rect(grid.CaptionLeft,900-Mathf.Max(aim,grid.CaptionOffset),
                    374*grid.CaptionScale,38*grid.CaptionScale);
                Assert.That(text.Overlaps(slot) || text.Overlaps(ammo) || text.Overlaps(life),Is.False,
                    $"width {width}, scale {request}, captions {text}, kit {slot}");
                Assert.That(text.yMin,Is.GreaterThan(450+86+46*1.28f));
            }
        }
    }

    [TestCase(960)]
    [TestCase(1200)]
    [TestCase(1600)]
    [TestCase(2200)]
    public void WardenBarsFitBetweenTheTaskAndScoreEvenAtFullScale(float width)
    {
        for(int i=15;i<=30;i++)
        {
            var layout=new VisorHeader(width,i*.05f,true);
            var task=new Rect(46,33,VisorHeader.TaskWidth*layout.TaskScale,82*layout.TaskScale);
            float span=VisorHeader.ScoreWidth*layout.ScoreScale;
            var score=new Rect(width-46-span,33,span,68*layout.ScoreScale);
            var boss=new Rect(layout.HullLeft,layout.HullTop,VisorHeader.HullWidth*layout.HullScale,61*layout.HullScale);
            Assert.That(task.Overlaps(score) || task.Overlaps(boss) || score.Overlaps(boss),Is.False);
            Assert.That(layout.NoticeTop,Is.GreaterThan(task.yMax));
            Assert.That(layout.NoticeTop,Is.GreaterThan(boss.yMax));
        }
    }

    [Test]
    public void OpticalCenterStaysClearWithoutRotatingPeripheralGoals()
    {
        Vector2 center=new Vector2(639.5f,450f);
        Assert.That((VisorProjection.ClearSight(center,center)-center).magnitude,Is.GreaterThan(67));
        for(int i=0;i<360;i+=3)
        {
            Vector2 axis=new Vector2(Mathf.Cos(i*Mathf.Deg2Rad),Mathf.Sin(i*Mathf.Deg2Rad));
            var nearby=VisorProjection.ClearSight(center+axis*24,center)-center;
            Assert.That(nearby.magnitude,Is.GreaterThan(67));
            Assert.That(Vector2.Dot(axis,nearby.normalized),Is.GreaterThan(.9999f));
            var far=center+axis*175;
            Assert.That(VisorProjection.ClearSight(far,center),Is.EqualTo(far));
        }
    }

    [Test]
    public void AnOptionalSignalCannotCoverTheInteractionOrScaledCaption()
    {
        var layout=new EquipmentLayout(1200,1.5f);
        var center=new Vector2(600,450);
        float baseline=900-layout.CaptionOffset;
        var caption=new Vector2(layout.CaptionLeft,baseline);
        Assert.That(VisorProjection.CoversPrompt(center+Vector2.up*90,center,true,caption,layout),Is.True);
        Assert.That(VisorProjection.CoversPrompt(center+Vector2.up*90,center,false,caption,layout),Is.False);
        Assert.That(VisorProjection.CoversPrompt(new Vector2(layout.CaptionLeft+8,baseline+9),center,false,caption,layout),Is.True);
    }

    [TestCase(1200,1.5f)]
    [TestCase(1600,1.0f)]
    [TestCase(2400,1.5f)]
    public void RearFireKeepsItsArrowsEvenWhenSubtitlesAndSightAreInUse(float width,float scale)
    {
        var layout=new EquipmentLayout(width,scale);
        var markers=new Vector2[3];
        for(int i=0;i<markers.Length;i++)
            markers[i]=VisorProjection.WarningPosition(Vector2.up,width,900,scale,i);
        foreach(bool aimed in new[]{false,true})
        {
            int band=0;
            for(int count=1;count<=markers.Length;count++)
            {
                var p=VisorWarnings.CaptionPoint(width,900,layout,aimed,markers,count,ref band);
                var text=new Rect(p.x,p.y,374*layout.CaptionScale,38*layout.CaptionScale);
                for(int i=0;i<count;i++)
                    Assert.That(text.Overlaps(new Rect(markers[i]-Vector2.one*24,Vector2.one*48)),Is.False);
                Assert.That(text.yMin,Is.GreaterThan(450+86+46*1.28f));
                Assert.That(text.xMin,Is.Positive);
                Assert.That(text.xMax,Is.LessThan(width));
            }
        }
    }

    [TestCase(960)]
    [TestCase(1200)]
    [TestCase(1440)]
    public void HighScaleThreatsClearTheRaisedInventory(float width)
    {
        var layout=new EquipmentLayout(width,1.5f);
        Assert.That(layout.Stacked,Is.True);
        var kit=new Rect(layout.KitLeft,900-layout.Bottom-EquipmentLayout.KitHeight*layout.KitScale,
            EquipmentLayout.KitWidth*layout.KitScale,EquipmentLayout.KitHeight*layout.KitScale);
        for(int i=0;i<=90;i++)
        for(int layer=0;layer<=2;layer++)
        {
            Vector2 axis=new Vector2(Mathf.Cos(i*Mathf.Deg2Rad),Mathf.Sin(i*Mathf.Deg2Rad));
            var at=VisorProjection.WarningPosition(axis,width,900,1.5f,layer);
            Assert.That(kit.Overlaps(new Rect(at-Vector2.one*24,Vector2.one*48)),Is.False);
            Assert.That(Vector2.Dot(axis,at-new Vector2(width*.5f,450)),Is.GreaterThan(140));
        }
    }

    [Test]
    public void ReboundKeyboardAndMouseCommandsUseCompactGlyphsInTheEquipmentStrip()
    {
        foreach(KeyCode key in System.Enum.GetValues(typeof(KeyCode)))
        {
            if(key==KeyCode.None || key>=KeyCode.JoystickButton0)continue;
            string glyph=VisorLogic.Glyph(key);
            Assert.That(glyph.Length,Is.InRange(1,4),key.ToString());
        }
        Assert.That(VisorLogic.Glyph(KeyCode.KeypadMultiply),Is.EqualTo("N*"));
        Assert.That(VisorLogic.Glyph(KeyCode.KeypadEnter),Is.Not.EqualTo(VisorLogic.Glyph(KeyCode.Return)));
    }

    [Test]
    public void ContactAndEliminationHaveDifferentDurationsAndNeverRequireMotion()
    {
        Assert.That(VisorLogic.Hit(0,-10,-10,false,out _),Is.Zero);
        Assert.That(VisorLogic.Hit(1.02f,1,-10,false,out var kick),Is.EqualTo(1));
        Assert.That(kick,Is.Positive);
        Assert.That(VisorLogic.Hit(1.02f,1,1,true,out var quiet),Is.EqualTo(2));
        Assert.That(quiet,Is.Zero);
        Assert.That(VisorLogic.Hit(1.17f,1,-10,false,out _),Is.Zero);
        Assert.That(VisorLogic.Hit(1.17f,1,1,false,out _),Is.EqualTo(2));
        Assert.That(VisorLogic.Hit(1.17f,1.16f,1,false,out _),Is.EqualTo(1));
        Assert.That(VisorLogic.Hit(1.23f,1,1,false,out _),Is.Zero);
    }

    [Test]
    public void ContinuousGaugesHaveNoPhantomCapacity()
    {
        for(int n=0;n<=100;n++)
        {
            float sum=0;
            for(int cell=0;cell<5;cell++)sum+=VisorLogic.Tick(cell,5,n/100f);
            Assert.That(sum*20,Is.EqualTo(n).Within(.0001f));
        }
        Assert.That(VisorLogic.Meter(5,TacticalKit.RotorCooldown),Is.Zero);
        Assert.That(VisorLogic.Meter(2.5f,TacticalKit.RotorCooldown),Is.EqualTo(.5f));
        Assert.That(VisorLogic.Meter(0,TacticalKit.RotorCooldown),Is.EqualTo(1));
        Assert.That(VisorLogic.Meter(float.NaN,5),Is.Zero);
    }

    [Test]
    public void AnUrgentContactOvertakesAnEarlierOrdinaryWindup()
    {
        int setup=VisorLogic.Urgency(false,false,.2f);
        int close=VisorLogic.Urgency(false,false,.92f);
        int rush=VisorLogic.Urgency(false,true,.32f);
        int floor=VisorLogic.Urgency(true,false,.24f);
        Assert.That(setup<close && close<rush && rush<floor,Is.True);
    }

    [Test]
    public void DeploymentPromisesReducedDamageOnlyForTheScaledPatrols()
    {
        foreach(var mode in new[]{ArenaMode.Sweep,ArenaMode.Survival,ArenaMode.Control})
        {
            var casual=DeploymentPanel.DifficultyHint(mode,0);
            var standard=DeploymentPanel.DifficultyHint(mode,1);
            var veteran=DeploymentPanel.DifficultyHint(mode,2);
            Assert.That(casual,Does.Contain("预警"));
            Assert.That(standard,Does.Contain("标准"));
            if(mode==ArenaMode.Sweep)
            {
                Assert.That(casual,Does.Contain("伤害较低"));
                Assert.That(veteran,Does.Contain("伤害更高"));
            }
            else
            {
                Assert.That(casual,Does.Contain("射击间隔更长").And.Not.Contains("伤害"));
                Assert.That(veteran,Does.Contain("射击更频繁").And.Not.Contains("伤害"));
            }
            foreach(string hint in new[]{casual,standard,veteran})
                Assert.That(hint.Length,Is.LessThanOrEqualTo(20));
        }
    }

    [Test]
    public void SideOnLocksAndRamsKeepTheBetterMoveAxisDuringAnAimTurn()
    {
        var settings=new GameSettings();
        var cue=new DodgeCue();
        var source=new Vector3(0,20,2);
        cue.Follow(Vector3.forward,source,settings);
        Assert.That(cue.Caption,Is.EqualTo("前方吊运机锁定"));
        Assert.That(cue.Lock,Does.Contain("横移 A/D"));
        Assert.That(cue.Ram,Does.Contain("横移 A/D"));
        cue.Follow(new Vector3(1,0,0),source,settings);
        Assert.That(cue.Caption,Is.EqualTo("左侧吊运机锁定"));
        Assert.That(cue.Axis,Is.EqualTo(DodgeAxis.ForeAft));
        Assert.That(cue.Lock,Does.Contain("前后移动 W/S"));
        Assert.That(cue.Ram,Does.Contain("前后移动 W/S"));
        string cached=cue.Ram;
        cue.Follow(new Vector3(1,0,0),new Vector3(0,-18,5),settings);
        Assert.That(cue.Ram,Is.SameAs(cached));
        cue.Follow(new Vector3(0,0,-1),source,settings);
        Assert.That(cue.Caption,Is.EqualTo("身后吊运机锁定"));
        Assert.That(cue.Axis,Is.EqualTo(DodgeAxis.Sideways));
        cue.Follow(new Vector3(-1,0,0),source,settings);
        Assert.That(cue.Caption,Is.EqualTo("右侧吊运机锁定"));
        Assert.That(cue.Axis,Is.EqualTo(DodgeAxis.ForeAft));
    }

    [Test]
    public void TurnsNeverPrescribeTheLessEffectiveMoveOrRetainAnInvalidRay()
    {
        var settings=new GameSettings();
        foreach(int sign in new[]{-1,1})
        {
            var cue=new DodgeCue();
            for(int i=-360;i<=360;i++)
            {
                float a=sign*i*Mathf.Deg2Rad,x=Mathf.Sin(a),z=Mathf.Cos(a);
                cue.Follow(Vector3.forward,new Vector3(x,61,z),settings);
                float clearance=Mathf.Abs(x)-Mathf.Abs(z);
                if(cue.Axis==DodgeAxis.ForeAft)Assert.That(clearance,Is.Positive);
                if(cue.Axis==DodgeAxis.Sideways)Assert.That(clearance,Is.Negative);
                if(Mathf.Abs(clearance)>.08f)Assert.That(cue.Axis,Is.Not.EqualTo(DodgeAxis.Unspecified));
                if(Mathf.Abs(clearance)<.001f)Assert.That(cue.Axis,Is.EqualTo(DodgeAxis.Unspecified));
            }
            foreach(var missing in new[]{default(Vector3),new Vector3(0,9,0),new Vector3(float.NaN,0,1)})
            {
                cue.Follow(Vector3.forward,missing,settings);
                Assert.That(cue.Axis,Is.EqualTo(DodgeAxis.Unspecified));
                Assert.That(cue.Lock,Is.EqualTo("避开射线"));
                Assert.That(cue.Caption,Is.EqualTo("吊运机锁定"));
            }
        }
    }

    [Test]
    public void SteeringNearADiagonalNeverFlipsTheInstructionBackAndForth()
    {
        var settings=new GameSettings();
        var cue=new DodgeCue();
        void Turn(float degrees)
        {
            float a=degrees*Mathf.Deg2Rad;
            cue.Follow(Vector3.forward,new Vector3(Mathf.Sin(a),0,Mathf.Cos(a)),settings);
        }
        Turn(39);Turn(44);
        Assert.That(cue.Axis,Is.EqualTo(DodgeAxis.Sideways));
        Turn(46);Turn(43);Turn(47);
        Assert.That(cue.Axis,Is.EqualTo(DodgeAxis.Unspecified));
        Assert.That(cue.Ram,Is.EqualTo("冲撞 · 避开路线"));
        Turn(49);Turn(46);
        Assert.That(cue.Axis,Is.EqualTo(DodgeAxis.ForeAft));
        Turn(41);
        Assert.That(cue.Axis,Is.EqualTo(DodgeAxis.Sideways));
    }

    [Test]
    public void ARebindDuringTheLockChangesKeysAndHiddenHintsKeepTheMove()
    {
        var settings=new GameSettings();
        var cue=new DodgeCue();
        var side=new Vector3(7,3,2);
        cue.Follow(Vector3.forward,side,settings);
        Assert.That(settings.TryBind(BindingAction.MoveForward,KeyCode.KeypadEnter,out _),Is.True);
        Assert.That(settings.TryBind(BindingAction.MoveBackward,KeyCode.RightAlt,out _),Is.True);
        cue.Follow(Vector3.forward,side,settings);
        Assert.That(cue.Lock,Does.Contain("N回车/右Alt"));
        Assert.That(cue.Ram,Does.Contain("N回车/右Alt"));
        Assert.That(VisorLogic.Fit(cue.Ram,236,23,15),Is.GreaterThanOrEqualTo(16));
        Assert.That(VisorLogic.Fit(cue.Lock,197,16,13),Is.EqualTo(16));
        Assert.That(cue.Header(DodgeAxis.Sideways),Does.Not.Contain("前后移动"));
        Assert.That(cue.Header(DodgeAxis.ForeAft),Is.EqualTo(cue.Lock));
        Assert.That(cue.Header(DodgeAxis.Unspecified),Is.EqualTo(cue.Lock));
        settings.hideHints=true;
        cue.Follow(Vector3.forward,side,settings);
        Assert.That(cue.Lock,Is.EqualTo("前后移动"));
        Assert.That(cue.Ram,Is.EqualTo("冲撞 · 前后移动"));
        settings.hideHints=false;
        Assert.That(settings.TryBind(BindingAction.MoveRight,KeyCode.Slash,out _),Is.True);
        cue.Follow(Vector3.forward,Vector3.forward,settings);
        Assert.That(cue.Ram,Does.Contain("A或/"));
    }

    [Test]
    public void OnlyTheMatchingSurvivalArrivalCanFoldIntoTheWaveMeter()
    {
        const string arrived="第 1 波  /  5    敌群接近";
        Assert.That(VisorLogic.WaveArrival(arrived,1,5),Is.True);
        Assert.That(VisorLogic.WaveArrival("第 5 波  /  5    敌群接近",5,5),Is.True);
        Assert.That(VisorLogic.WaveArrival(arrived,2,5),Is.False);
        Assert.That(VisorLogic.WaveArrival(arrived,1,3),Is.False);
        Assert.That(VisorLogic.WaveArrival(arrived+"，前往上层",1,5),Is.False);
        Assert.That(VisorLogic.WaveArrival("本波清除  ·  生命、弹药和投掷物已补充",1,5),Is.False);
    }

    [Test]
    public void HidingRoutineGearTipsLeavesRecoveryAndLossIntact()
    {
        static string Hint(bool flying,bool returning,float cooldown,int stock,bool help=false)=>
            HUDController.RotorHint("M4","X",flying,returning,cooldown,stock,TacticalAction.None,false,help);
        Assert.That(Hint(false,false,0,1),Is.Empty);
        Assert.That(Hint(false,false,0,1,true),Does.Contain("X 切换"));
        Assert.That(Hint(true,false,0,0),Does.Contain("M4 召回"));
        Assert.That(Hint(true,true,0,0),Does.Contain("横移"));
        Assert.That(Hint(false,false,4.1f,0),Does.Contain("秒后可投").And.Not.Contains("X"));
        Assert.That(Hint(false,false,0,0),Is.EqualTo("前往补给柜"));
    }

    [Test]
    public void ContextHintsYieldToCurrentActionsAndPlayerSettings()
    {
        Assert.That(VisorLogic.ShowLesson(true,false,false,false,false,false,true),Is.True);
        Assert.That(VisorLogic.ShowLesson(false,false,false,false,false,false,true),Is.False);
        Assert.That(VisorLogic.ShowLesson(true,true,false,false,false,false,true),Is.False);
        Assert.That(VisorLogic.ShowLesson(true,false,true,false,false,false,true),Is.False);
        Assert.That(VisorLogic.ShowLesson(true,false,false,true,false,false,true),Is.False);
        Assert.That(VisorLogic.ShowLesson(true,false,false,false,true,false,true),Is.False);
        Assert.That(VisorLogic.ShowLesson(true,false,false,false,false,true,true),Is.False);
        Assert.That(VisorLogic.ShowLesson(true,false,false,false,false,false,false),Is.False);
    }
}
