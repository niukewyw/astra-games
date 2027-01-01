using NUnit.Framework;
using UnityEngine;

public sealed class AimRecoveryTests
{
    [TestCase(30)]
    [TestCase(60)]
    [TestCase(120)]
    [TestCase(240)]
    public void UnopposedShotClimbsThenReturnsAtDifferentRates(int hz)
    {
        var spring=new AimRecovery();
        spring.Kick(1,false,false,false);
        float peak=0;
        Vector2 aim=Vector2.zero;
        for(int i=0;i<hz;++i)
        {
            aim+=spring.Tick(1f/hz,Vector2.zero);
            peak=Mathf.Max(peak,aim.y);
        }
        Assert.That(peak,Is.InRange(.562f,.581f));
        Assert.That(aim.magnitude,Is.LessThan(.0001f));
        Assert.That(spring.Active,Is.False);
    }

    [Test]
    public void BracingAndSightsGiveMoreControlAndStillKick()
    {
        var rested=new AimRecovery();
        var free=new AimRecovery();
        rested.Kick(1.95f,true,true,true);
        free.Kick(1.95f,false,false,false);
        var sight=rested.Tick(1f/18f,Vector2.zero);
        var hip=free.Tick(1f/18f,Vector2.zero);
        Assert.That(hip.y,Is.GreaterThan(1));
        Assert.That(sight.x,Is.Zero);
        Assert.That(sight.y,Is.InRange(.55f,.67f));
        Assert.That(hip.y,Is.GreaterThan(sight.y));
    }

    [Test]
    public void CancellingTheClimbHasNoSecondaryDownwardPull()
    {
        var recoil=new AimRecovery();
        recoil.Kick(1,false,false,true);
        Assert.That(recoil.Tick(0,Vector2.zero),Is.EqualTo(Vector2.zero));
        float aim=recoil.Tick(1f/18f,Vector2.zero).y;
        var hand=Vector2.down*aim;
        aim+=recoil.Tick(.005f,hand).y+hand.y;
        float end=aim;
        for(int i=0;i<120;++i) end+=recoil.Tick(1f/120f,Vector2.zero).y;
        Assert.That(end,Is.EqualTo(aim).Within(.0001f));
        Assert.That(Mathf.Abs(end),Is.LessThan(.01f));
    }

    [TestCase(-86f)]
    [TestCase(-85.82f)]
    [TestCase(-85.7f)]
    [TestCase(-84f)]
    public void PitchLimitCannotReturnMoreThanTheAppliedClimb(float start)
    {
        var spring=new AimRecovery();
        spring.Kick(1.95f,false,false,false);
        float pitch=start;
        for(int i=0;i<240;i++)
        {
            float up=spring.Tick(1f/120f,Vector2.zero).y;
            var actual=Mathf.Clamp(pitch-up,-86f,86f);
            if(actual<=-86f && up>0) spring.ClipRise(up-(pitch-actual));
            pitch=actual;
        }
        Assert.That(pitch,Is.EqualTo(start).Within(.0001f));
        Assert.That(spring.Active,Is.False);
    }

    [TestCase(30)]
    [TestCase(60)]
    [TestCase(120)]
    [TestCase(240)]
    public void SameCounterPressureMatchesTheAnalyticAimAcrossRates(int hz)
    {
        var recoil=new AimRecovery();
        recoil.Kick(1f,false,false,true);
        float aim=0f;
        for(int i=0;i<hz;++i)
        {
            float dt=1f/hz;
            float press=4.5f*Mathf.Clamp(.045f-i*dt,0,dt);
            aim+=recoil.Tick(dt,new Vector2(0,-press)).y-press;
            if(i+1==hz/15)
            {
                const float u=18f/15f;
                float expected=.58f*u*Mathf.Exp(1f-u)-.045f*4.5f;
                Assert.That(aim,Is.EqualTo(expected).Within(.0002f));
            }
        }
        Assert.That(aim,Is.EqualTo(0).Within(.0001f));
    }

    [Test]
    public void FullMagazineDoesNotRunAway()
    {
        var recoil=new AimRecovery();
        var aim=Vector2.zero;
        float peak=0;
        for(int i=0;i<600;++i)
        {
            if(i<450 && i%15==0) recoil.Kick(1f,false,false,false);
            aim+=recoil.Tick(1f/120,Vector2.zero);
            peak=Mathf.Max(peak,aim.y);
        }
        Assert.That(peak,Is.InRange(.7f,.95f));
        Assert.That(aim.magnitude,Is.LessThan(.0001f));
    }
}
