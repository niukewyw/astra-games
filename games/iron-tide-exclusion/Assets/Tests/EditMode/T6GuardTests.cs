using NUnit.Framework;
using UnityEngine;

public sealed class T6GuardTests
{
    private static bool Receive(T6Guard shield,float time,float value=7) =>
        shield.Catch(time,Vector3.forward,Vector3.back,value);

    [TestCase(.11999f,0)]
    [TestCase(.12f,4)]
    [TestCase(.39999f,4)]
    [TestCase(.4f,2)]
    [TestCase(2.79999f,2)]
    [TestCase(2.8f,0)]
    [TestCase(8f,0)]
    public void ProtectionAndParryWindowsAreHalfOpen(float time,int bars)
    {
        var shield=new T6Guard();
        Assert.That(shield.Begin(0));
        Assert.That(shield.Blocking(time),Is.EqualTo(bars>0));
        Assert.That(Receive(shield,time),Is.EqualTo(bars>0));
        Assert.That(shield.Bars,Is.EqualTo(bars));
        Assert.That(shield.TimedCatches,Is.EqualTo(bars==4?1:0));
        Assert.That(shield.CaughtDamage,Is.EqualTo(bars==0?0:7));
    }

    [TestCase(-1f,0)]
    [TestCase(0f,0)]
    [TestCase(float.NaN,0)]
    [TestCase(float.PositiveInfinity,0)]
    [TestCase(.01f,2)]
    [TestCase(10,2)]
    [TestCase(10.01f,3)]
    [TestCase(16,4)]
    [TestCase(24.8f,5)]
    [TestCase(30f,6)]
    [TestCase(10000f,6)]
    public void SingleHitUsesActualDamage(float damage,int bars)
    {
        var shield=new T6Guard();
        Assert.That(shield.Begin(5));
        Assert.That(Receive(shield,5.5f,damage),Is.EqualTo(bars>0));
        Assert.That(shield.Bars,Is.EqualTo(bars));
        Assert.That(shield.Catches,Is.EqualTo(bars>0?1:0));
        Assert.That(shield.Impact(5.5f),Is.EqualTo(bars>0?1:0));
        Assert.That(shield.Impact(6),Is.Zero);
    }

    [Test]
    public void FacingIsThreeDimensionalAndIndependentOfMagnitude()
    {
        for(int yaw=0;yaw<360;yaw+=15)
        for(int pitch=-78;pitch<=78;pitch+=13)
        {
            var basis=Quaternion.Euler(pitch,yaw,17);
            Vector3 sight=basis*Vector3.forward;
            foreach(int sign in new[]{-1,1})
            foreach(float offset in new[]{0,55.92f,56.08f,82,134,180})
            {
                var horizontal=basis*Quaternion.Euler(0,sign*offset,0)*Vector3.back;
                var vertical=basis*Quaternion.Euler(sign*offset,0,0)*Vector3.back;
                Assert.That(T6Guard.Facing(sight*.32f,horizontal*8.7f),Is.EqualTo(offset<56));
                Assert.That(T6Guard.Facing(sight*7,vertical*.024f),Is.EqualTo(offset<56));
            }
        }
        foreach(var bad in new[]{Vector3.zero,new Vector3(0,float.NaN,-1),new Vector3(0,0,float.NegativeInfinity)})
        {
            Assert.That(!T6Guard.Facing(Vector3.forward,bad));
            Assert.That(!T6Guard.Facing(bad,Vector3.back));
        }
    }

    [TestCase(24)]
    [TestCase(30)]
    [TestCase(60)]
    [TestCase(120)]
    [TestCase(144)]
    public void HeldShieldFiresOnceAndUsesTheDeadlineForCooldown(int rate)
    {
        const float start=118.55f;
        var guard=new T6Guard();
        Assert.That(guard.Begin(start));
        Assert.That(!guard.Begin(start+.04f));
        float lastLift=0,lastExtend=0;
        int pulses=0;
        for(int k=0;k<rate*10;k++)
        {
            float now=start+k/(float)rate;
            if(now>=start+.25f && guard.Catches==0)
            {
                Assert.That(Receive(guard,now,11));
                Assert.That(guard.Bars,Is.EqualTo(5));
                Assert.That(Receive(guard,now,28) && Receive(guard,now,29));
                Assert.That(guard.Bars,Is.EqualTo(6));
                Assert.That(guard.TimedCatches,Is.EqualTo(3));
            }
            bool pulse=guard.Advance(now,true,out int power);
            if(pulse)
            {
                pulses++;
                Assert.That(now,Is.InRange(start+2.8f,start+2.8f+1.01f/rate));
                Assert.That(guard.Pulse(now),Is.EqualTo(1));
                Assert.That(power,Is.EqualTo(6));
                Assert.That(!Receive(guard,now));
                Assert.That(guard.FiredAt,Is.EqualTo(now));
            }
            else Assert.That(power,Is.Zero);
            float lift=guard.Lift(now),slide=guard.Extension(now);
            if(guard.Released)Assert.That(lift<=lastLift && slide<=lastExtend);
            else Assert.That(lift>=lastLift && slide>=lastExtend);
            lastLift=lift;
            lastExtend=slide;
            if(k==rate)Assert.That(lift==1 && slide==1);
        }
        Assert.That(!guard.Active && guard.Catches==3 && guard.Bursts==1 && pulses==1);
        Assert.That(guard.CaughtDamage,Is.EqualTo(68));
        Assert.That(!guard.Begin(start+2.8f+5.99f));
        Assert.That(guard.Begin(start+2.8f+6));
        Assert.That(guard.Bars,Is.Zero);
        Assert.That(!guard.Released);
    }

    [Test]
    public void EarlyReleaseHasNoWaveOrArtificiallyCompletedStroke()
    {
        var guard=new T6Guard();
        Assert.That(guard.Begin(0));
        float lift=guard.Lift(.073f);
        float extension=guard.Extension(.073f);
        Assert.That(lift>0 && lift<1 && extension>0 && extension<1);
        Assert.That(guard.Advance(.073f,false,out int empty) && empty==0);
        Assert.That(guard.Lift(.1f),Is.EqualTo(lift));
        Assert.That(guard.Extension(.105f),Is.EqualTo(extension));
        Assert.That(guard.ReadyIn(.073f),Is.EqualTo(1.8f).Within(.00001f));
        Assert.That(guard.Released && !guard.Blocking(.18f));
        Assert.That(!guard.Advance(.18f,false,out _));
        Assert.That(!guard.Advance(.48f,false,out _) && !guard.Active);
        Assert.That(!guard.Begin(1.82f) && guard.Begin(1.88f));
        Assert.That(guard.Bursts==0 && guard.Pulse(1.88f)==0);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void CancelledRaiseLosesBankAndCannotBeRetriedImmediately(bool charged)
    {
        var shield=new T6Guard();
        Assert.That(shield.Begin(3));
        if(charged)Assert.That(Receive(shield,3.3f));
        shield.Cancel(3.5f);
        shield.Cancel(3.6f);
        Assert.That(!shield.Active && !shield.Released && !shield.Blocking(3.62f) && shield.Bars==0);
        Assert.That(!shield.Advance(3.7f,false,out _) && shield.Bursts==0);
        Assert.That(shield.Lift(3.8f)==0 && shield.Extension(3.8f)==0);
        Assert.That(shield.ReadyIn(3.5f),Is.EqualTo(charged?6:1.8f).Within(.0001f));
        Assert.That(!shield.Begin(4));
    }

    [Test]
    public void RecoveryCannotBeUsedToResetCooldown()
    {
        var shield=new T6Guard();
        Assert.That(shield.Begin(0) && Receive(shield,.35f));
        Assert.That(shield.Advance(.6f,false,out int energy) && energy==4);
        shield.Cancel(.76f);
        Assert.That(shield.Bursts==1 && shield.ReadyIn(6.5f)>.09f && !shield.Begin(6.59f));
        Assert.That(shield.Begin(6.61f) && !shield.Advance(6.62f,true,out _));
    }

    [Test]
    public void DirectionalReleaseUsesTheRealHitPointAndFallsOffToTheLimit()
    {
        var attitude=Quaternion.Euler(7,-28,-12);
        var axis=attitude*Vector3.forward;
        for(int bars=1;bars<=6;bars++)
        {
            float slope=17+2.5f*bars;
            float peak=18+14*bars;
            Assert.That(T6Guard.Cone(bars),Is.EqualTo(slope));
            for(int sign=-1;sign<=1;sign+=2)
            {
                Vector3 Point(float angle)=>attitude*Quaternion.Euler(angle*sign,0,0)*Vector3.forward*11;
                Assert.That(T6Guard.Inside(bars,axis*4,Point(slope-.01f)));
                Assert.That(!T6Guard.Inside(bars,axis,Point(slope+.01f)));
            }
            Assert.That(T6Guard.Damage(bars,4),Is.EqualTo(peak));
            Assert.That(T6Guard.Damage(bars,18),Is.EqualTo(peak*.73f).Within(.0001f));
            Assert.That(T6Guard.Damage(bars,11),Is.InRange(.73f*peak,peak));
        }
        Assert.That(T6Guard.Damage(100,2),Is.EqualTo(102));
        Assert.That(T6Guard.Damage(0,1),Is.Zero);
        foreach(var distance in new[]{-1f,18.001f,float.NaN,float.PositiveInfinity})
        {
            Assert.That(T6Guard.Damage(6,distance),Is.Zero);
            Assert.That(!T6Guard.Inside(6,axis,axis*distance));
        }
        Assert.That(!T6Guard.Inside(0,axis,axis));
        Assert.That(!T6Guard.Inside(4,axis,Vector3.zero));
        Assert.That(!T6Guard.Inside(5,Vector3.zero,axis));
        Assert.That(T6Guard.Inside(6,Vector3.forward,Vector3.forward*18));
    }

    [Test]
    public void BothPressureBandsExpandInScreenSpaceWithoutOvertaking()
    {
        float edge=0,echo=0;
        for(int i=0;i<=150;i++)
        {
            float time=i/150f;
            float leading=GuardRipple.Spread(time,false);
            float trailing=GuardRipple.Spread(time,true);
            Assert.That(leading>=edge && trailing>=echo && leading<=1 && leading>trailing);
            edge=leading;
            echo=trailing;
        }
        Assert.That(edge,Is.EqualTo(1));
        Assert.That(GuardRipple.Spread(0,false),Is.LessThan(edge*.25f));
    }
}
