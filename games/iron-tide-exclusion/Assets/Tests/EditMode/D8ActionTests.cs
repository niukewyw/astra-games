using NUnit.Framework;
using UnityEngine;
using A=OperatorAction;
using Cue=D8Action.Cue;
using Step=D8Action.Step;

public sealed class D8ActionTests
{
    private static D8Action Ready()
    {
        var state=new D8Action();
        Assert.That(state.Tick(0,A.Maul,A.Maul,true),Is.EqualTo(Cue.Draw));
        Assert.That(state.State,Is.EqualTo(Step.Draw));
        Assert.That(state.Tick(.4f,0,0,true),Is.EqualTo(Cue.None));
        Assert.That(state.State,Is.EqualTo(Step.Ready));
        return state;
    }

    [TestCase(13)]
    [TestCase(24)]
    [TestCase(30)]
    [TestCase(60)]
    [TestCase(144)]
    [TestCase(240)]
    public void HoldingPrimaryAlternatesAndCommitsOncePerCut(int hz)
    {
        var state=Ready();
        int starts=0,ends=0;
        for(int frame=0;frame<4*hz && ends<7;frame++)
        {
            Cue cue=state.Tick(.5f+frame/(float)hz,A.Fire,frame==0?A.Fire:0,true);
            if((cue&(Cue.Swing|Cue.Back))!=0)
            {
                Assert.That(starts,Is.EqualTo(ends));
                Assert.That(state.Reverse,Is.EqualTo(starts%2!=0));
                Assert.That(cue,Is.EqualTo(state.Reverse?Cue.Back:Cue.Swing));
                Assert.That(state.Damage,Is.EqualTo(state.Reverse?111:96));
                starts++;
            }
            if(cue==Cue.Contact)
            {
                Assert.That(state.Committed);
                Assert.That(state.Age,Is.InRange(state.ContactTime-.00002f,state.ContactTime+1f/hz+.00002f));
                Assert.That(++ends,Is.EqualTo(starts));
                state.Impact(2);
            }
        }
        Assert.That(ends,Is.EqualTo(7));
        Assert.That(state.Hits,Is.EqualTo(14));
        Assert.That(state.MaxTargets,Is.EqualTo(2));
        Assert.That(state.Contacts,Is.EqualTo(7));
        Assert.That(state.Bursts,Is.Zero);
        Assert.That(state.Drops,Is.Zero);
        Assert.That(state.Sweeps,Is.EqualTo(ends));
        Assert.That(state.Tick(6,A.Fire,A.Fire,true),Is.EqualTo(Cue.Swing));
        Assert.That(state.Reverse,Is.False);
    }

    [Test]
    public void LongFrameRetainsTheStrikeBeforeHolster()
    {
        var state=Ready();
        state.Tick(.5f,A.Fire,A.Fire,true);
        Assert.That(state.Tick(1.17f,A.Magnetic,A.Magnetic,true),Is.EqualTo(Cue.Contact));
        Assert.That(state.State,Is.EqualTo(Step.Forehand));
        Assert.That(state.Tick(1.18f,0,0,true),Is.EqualTo(Cue.None));
        Assert.That(state.State,Is.EqualTo(Step.Lower));
        Assert.That(state.Tick(1.51f,0,0,true),Is.EqualTo(Cue.Holstered));
        Assert.That(state.ReturnTo,Is.EqualTo(A.Magnetic));
        Assert.That(state.Sweeps,Is.EqualTo(1));
        Assert.That(state.Equipped,Is.False);
    }

    [TestCase(.03f)]
    [TestCase(.36f)]
    [TestCase(.72f)]
    [TestCase(2.5f)]
    public void ChargeIsFrozenOnReleaseAndCannotMultiplyHits(float held)
    {
        var state=Ready();
        float at=1+held, strength=Mathf.Clamp01(held/D8Action.WindTime);
        Assert.That(state.Tick(1,A.Aim,A.Aim,true),Is.EqualTo(Cue.Spin));
        Assert.That(state.Tick(at,0,0,true),Is.EqualTo(Cue.Drop));
        Assert.That(state.Charge,Is.EqualTo(strength).Within(.0001f));
        Assert.That(state.Heavy && state.Restricts && !state.Winding);
        Assert.That(state.Radius,Is.EqualTo(.83f+2.82f*strength*strength).Within(.0001f));
        Assert.That(state.Damage,Is.EqualTo(126+160*strength).Within(.001f));
        Assert.That(state.Tick(at+D8Action.HeavyContact-.001f,0,0,true),Is.EqualTo(Cue.None));
        Assert.That(state.Tick(at+D8Action.HeavyContact,0,0,true),Is.EqualTo(Cue.Contact));
        Assert.That(state.Bursts,Is.Zero,"A swing by itself has no pressure wave");
        state.Impact(0);
        Assert.That(state.Bursts,Is.EqualTo(1));
        Assert.That(state.Hits,Is.Zero);
        Assert.That(state.Tick(at+D8Action.HeavyContact,0,0,true),Is.EqualTo(Cue.None));
        Assert.That(state.Tick(at+D8Action.HeavyTime,0,0,true),Is.EqualTo(Cue.None));
        Assert.That(state.Charge,Is.Zero);
        Assert.That(state.Drops,Is.EqualTo(1));
    }

    [TestCase(A.Guard)]
    [TestCase(A.Throw)]
    [TestCase(A.Knife)]
    public void QuickToolReturnsWithoutResumingTheOldTrigger(A tool)
    {
        var state=Ready();
        state.Tick(1,A.Aim,A.Aim,true);
        Assert.That(state.Tick(1.67f,A.Aim|tool,tool,true),Is.EqualTo(Cue.Brake));
        Assert.That(state.Equipped && !state.InHand && !state.Restricts);
        Assert.That(state.Tick(2.71f,A.Aim|A.Fire,A.Fire,true),Is.EqualTo(Cue.Draw));
        Assert.That(state.Tick(3.21f,A.Aim|A.Fire,0,true),Is.EqualTo(Cue.None));
        Assert.That(state.State,Is.EqualTo(Step.Ready));
        Assert.That(state.Blocked,Is.EqualTo(A.Aim|A.Fire));
        Assert.That(state.Tick(3.22f,0,0,true),Is.EqualTo(Cue.None));
        Assert.That(state.Tick(3.24f,A.Aim,A.Aim,true),Is.EqualTo(Cue.Spin));
        Assert.That(state.Drops+state.Sweeps,Is.Zero);
    }

    [Test]
    public void EmptyThrowOrCoolingGuardDoesNotExposeGun()
    {
        var state=Ready();
        state.Tick(.75f,A.Aim,A.Aim,true);
        state.Tick(1,A.Aim|A.Guard,A.Guard,true);
        state.RejectTool();
        Assert.That(state.State,Is.EqualTo(Step.Ready));
        Assert.That(state.InHand);
        Assert.That(state.Tick(1.50f,A.Aim,0,true),Is.EqualTo(Cue.None));
        Assert.That(state.Tick(1.52f,0,0,true),Is.EqualTo(Cue.None));
        Assert.That(state.Drops,Is.Zero);
        state.Tick(1.55f,A.Fire,A.Fire,true);
        state.RejectTool();
        Assert.That(state.State,Is.EqualTo(Step.Forehand));
    }

    [TestCase(A.Maul)]
    [TestCase(A.Primary)]
    [TestCase(A.Secondary)]
    [TestCase(A.Magnetic)]
    [TestCase(A.ChangeWeapon)]
    public void SwitchingWhileChargedSuppressesBothTriggersUntilReleased(A swap)
    {
        var state=Ready();
        state.Tick(1,A.Aim,A.Aim,true);
        Assert.That(state.Tick(2,A.Aim|swap,swap,true),Is.EqualTo(Cue.Brake));
        Assert.That(state.State,Is.EqualTo(Step.Lower));
        Assert.That(state.Tick(2.32f,A.Aim|A.Fire,A.Fire,true),Is.EqualTo(Cue.Holstered));
        Assert.That(state.ReturnTo,Is.EqualTo(swap==A.Maul?0:swap));
        Assert.That(state.Blocked,Is.EqualTo(A.Aim|A.Fire));
        state.Tick(2.37f,A.Aim,0,true);
        Assert.That(state.Blocked,Is.EqualTo(A.Aim));
        state.Tick(2.42f,0,0,true);
        Assert.That(state.Blocked,Is.EqualTo(A.None));
        Assert.That(state.Drops,Is.Zero);
    }

    [Test]
    public void InterruptionAndCancelDoNotManufactureReleases()
    {
        var state=Ready();
        state.Tick(.72f,A.Aim,A.Aim,true);
        Assert.That(state.Tick(1,A.Aim|A.CycleGear,A.CycleGear,true),Is.EqualTo(Cue.Brake));
        state.Tick(1.5f,A.Aim,0,true);
        Assert.That(state.State,Is.EqualTo(Step.Ready));
        state.Tick(1.6f,0,0,true);
        state.Tick(1.7f,A.Aim,A.Aim,true);
        state.Tick(1.8f,0,0,true);
        state.Interrupt(false);
        Assert.That(state.InHand && !state.Restricts && !state.Committed);
        state.Tick(3,A.Fire,A.Fire,true);
        Assert.That(state.Tick(4,0,0,true),Is.EqualTo(Cue.None));
        Assert.That(state.Drops+state.Sweeps,Is.Zero);
        state.Tick(4.1f,A.Fire,A.Fire,true);
        state.Interrupt(true);
        Assert.That(state.Tick(4.7f,A.Fire,0,true),Is.EqualTo(Cue.None));
        Assert.That(state.Equipped,Is.False);
        Assert.That(state.Drops+state.Sweeps,Is.Zero);
    }

    [Test]
    public void InputDuringRecoveryBuffersOnlyOneReturn()
    {
        var state=Ready();
        state.Tick(.5f,A.Fire,A.Fire,true);
        Assert.That(state.Tick(.71f,0,0,true),Is.EqualTo(Cue.Contact));
        state.Tick(.74f,A.Fire,A.Fire,true);
        state.Tick(.78f,0,0,true);
        state.Tick(.83f,A.Fire,A.Fire,true);
        Assert.That(state.Tick(.96f,0,0,true),Is.EqualTo(Cue.Back));
        Assert.That(state.Tick(1.24f,0,0,true),Is.EqualTo(Cue.Contact));
        Assert.That(state.Tick(1.5f,0,0,true),Is.EqualTo(Cue.None));
        Assert.That(state.State,Is.EqualTo(Step.Ready));
        Assert.That(state.Sweeps,Is.EqualTo(2));
    }

    [Test]
    public void InspectionCanBeInterruptedByDeliberateAttacks()
    {
        var state=Ready();
        state.Tick(.52f,A.Inspect,A.Inspect,true);
        Assert.That(state.Inspecting);
        state.Tick(.66f,A.Inspect,A.Inspect,true);
        Assert.That(state.State,Is.EqualTo(Step.Ready));
        state.Tick(.85f,A.Inspect,A.Inspect,true);
        Assert.That(state.Tick(1,A.Aim,A.Aim,true),Is.EqualTo(Cue.Spin));
        Assert.That(state.Inspections,Is.EqualTo(2));
        Assert.That(state.Tick(float.NaN,A.Fire,A.Fire,true),Is.EqualTo(Cue.None));
        Assert.That(state.Winding);
    }

    [TestCase(0)]
    [TestCase(33)]
    [TestCase(-62)]
    [TestCase(81)]
    public void CleaveTracksAimAndExcludesFeetRearAndOutOfRange(float pitch)
    {
        Quaternion axis=Quaternion.Euler(pitch,134,0);
        var ray=new Ray(new Vector3(14,9,-44),axis*Vector3.forward);
        bool Includes(float x,float y,float z)=>D8Strike.Inside(ray,ray.origin+axis*new Vector3(x,y,z));
        Assert.That(Includes(0,0,D8Action.LightReach));
        Assert.That(Includes(1,0,1.25f) && Includes(-1,0,1.25f));
        Assert.That(!Includes(1.43f,0,1) && !Includes(0,0,-1) && !Includes(0,1.31f,1.3f));
        Assert.That(!Includes(0,0,D8Action.LightReach+.001f));
        Assert.That(!Includes(0,0,0));
    }

    [TestCase(0)]
    [TestCase(.29f)]
    [TestCase(.97f)]
    [TestCase(1)]
    public void WaveDamageFallsWithDistanceAndStopsAtRim(float power)
    {
        float radius=Mathf.Lerp(.83f,D8Action.MaxRadius,power*power);
        float previous=D8Strike.WaveDamage(power,0);
        Assert.That(previous,Is.EqualTo(Mathf.Lerp(39,154,power)).Within(.001f));
        for(int i=1;i<=64;i++)
        {
            float damage=D8Strike.WaveDamage(power,radius*i/64);
            Assert.That(damage,Is.LessThan(previous));
            previous=damage;
        }
        Assert.That(previous,Is.Zero);
        Assert.That(D8Strike.WaveDamage(power,-.01f),Is.Zero);
        Assert.That(D8Strike.WaveDamage(power,float.NaN),Is.Zero);
    }
}
