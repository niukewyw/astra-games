using NUnit.Framework;
using UnityEngine;

public sealed class OperatorPoseTests
{
    [Test]
    public void TwoLinkRigKeepsKneeForwardAtBothStancesAndOnInclines()
    {
        foreach(int sign in new[]{-1,1})
        foreach(float slope in new[]{-.12f,0,.115f})
        for(int i=0;i<=72;i++)
        {
            var from=new Vector3(.105f*sign,.941f-i*.0065f,-.115f);
            var to=new Vector3(.163f*sign,.099f+slope,.087f);
            from.y=Mathf.Min(from.y,OperatorPose.PelvisLimit(from,to));
            var guide=new Vector3(sign*.22f,0,1);
            var knee=OperatorPose.Hinge(from,to,guide);
            Assert.That(Vector3.Distance(knee,to),Is.EqualTo(OperatorPose.Lower).Within(.0002f));
            Assert.That(Vector3.Distance(knee,from),Is.EqualTo(OperatorPose.Upper).Within(.0002f));
            Assert.That(Vector3.Dot(knee-from,Vector3.ProjectOnPlane(guide,to-from)),Is.GreaterThan(0));
        }
    }

    [TestCase(2.5f,.64f,1,0)]
    [TestCase(3.4f,.46f,0,0)]
    [TestCase(5.2f,.46f,0,0)]
    [TestCase(8.2f,.38f,0,1)]
    public void StanceFootStaysPlantedAndSwingJoinsAcrossWrap(float speed,float period,float low,float run)
    {
        const int samples=500;
        var first=OperatorPose.Stride(0,speed,period,low,run);
        var previous=first;
        int contact=0,air=0;
        for(int i=1;i<samples;i++)
        {
            var sample=OperatorPose.Stride((float)i/samples,speed,period,low,run);
            Assert.That(Mathf.Abs(sample.Travel-previous.Travel),Is.LessThan(.009f));
            Assert.That(sample.Rise,Is.InRange(0,.26f));
            if(sample.Support>0)
            {
                Assert.That(sample.Travel+speed*period*i/samples,Is.EqualTo(first.Travel).Within(.0001f));
                Assert.That(sample.Rise,Is.Zero);
                contact++;
            }
            else if(sample.Rise>.02f)air++;
            previous=sample;
        }
        Assert.That(contact,Is.GreaterThan(80));
        Assert.That(air,Is.GreaterThan(95));
        Assert.That(Mathf.Abs(first.Travel-previous.Travel),Is.LessThan(.009f));
        Assert.That(Mathf.Abs(first.Roll-previous.Roll),Is.LessThan(.3f));
    }

    [TestCase(2.5f,.64f,1,0)]
    [TestCase(3.4f,.46f,0,0)]
    [TestCase(5.2f,.46f,0,0)]
    [TestCase(8.2f,.38f,0,1)]
    public void CrossStepsHaveClearanceAndMatchGroundVelocityAtBothEnds(float speed,float period,float low,float run)
    {
        float nearest=1,drift=0,error=0;
        const float dt=.0001f;
        float distance=speed*period;
        for(int i=-16;i<=16;i++)
        {
            float lateral=i/16f;
            OperatorPose.Step At(float t)=>OperatorPose.Stride(t,speed,period,low,run,lateral);
            var first=At(0);
            float end=2*first.Travel/distance;
            error=Mathf.Max(error,Mathf.Abs((first.Travel-At(1-dt).Travel)/dt+distance));
            error=Mathf.Max(error,Mathf.Abs((At(end+dt).Travel-At(end).Travel)/dt+distance));
            for(int j=0;j<500;j++)
            {
                float t=j/500f;
                var left=At(t);
                var right=At(t+.5f);
                float separation=left.Width+right.Width+(right.Travel-left.Travel)*lateral;
                nearest=Mathf.Min(nearest,separation);
                if(left.Support>0)drift=Mathf.Max(drift,Mathf.Abs(left.Travel+t*distance-first.Travel));
            }
        }
        Assert.That(nearest,Is.GreaterThan(.165f));
        Assert.That(drift,Is.LessThan(.0001f));
        Assert.That(error,Is.LessThan(.006f));
    }

    [TestCase(30,-1)]
    [TestCase(60,1)]
    [TestCase(120,-1)]
    public void AStandingTurnAcrossNorthKeepsOneLoadedSoleAndCatchesUp(int fps,int sign)
    {
        var pivot=new OperatorPose.Pivot();
        float yaw=sign*352,dt=1f/fps,worst=0;
        pivot.Advance(yaw,dt,true);
        pivot.Advance(yaw+sign*9,dt,false);
        Assert.That(Mathf.Abs(Mathf.DeltaAngle(pivot.Heading(-1),yaw)),Is.LessThan(.001f));
        Assert.That(Mathf.Abs(Mathf.DeltaAngle(pivot.Heading(1),yaw)),Is.LessThan(.001f));
        int swings=0;
        for(int i=0;i<2*fps;i++)
        {
            float a=pivot.Heading(-1),b=pivot.Heading(1);
            bool l=pivot.Lift(-1)==0,r=pivot.Lift(1)==0;
            if(i<fps)yaw=Mathf.Repeat(yaw+sign*116*dt,360);
            pivot.Advance(yaw,dt,false);
            Assert.IsTrue(pivot.Lift(-1)==0 || pivot.Lift(1)==0);
            if(l && pivot.Lift(-1)==0)worst=Mathf.Max(worst,Mathf.Abs(Mathf.DeltaAngle(a,pivot.Heading(-1))));
            if(r && pivot.Lift(1)==0)worst=Mathf.Max(worst,Mathf.Abs(Mathf.DeltaAngle(b,pivot.Heading(1))));
            if((l && pivot.Lift(-1)>0) || (r && pivot.Lift(1)>0))++swings;
        }
        Assert.That(worst,Is.LessThan(.001f));
        Assert.That(swings,Is.GreaterThanOrEqualTo(4));
        foreach(int side in new[]{-1,1})
        {
            Assert.That(pivot.Lift(side),Is.Zero);
            Assert.That(Mathf.Abs(Mathf.DeltaAngle(pivot.Heading(side),yaw)),Is.LessThan(9));
        }
        pivot.Advance(170,dt,true);
        Assert.AreEqual(170,pivot.Heading(-1));
        Assert.AreEqual(170,pivot.Heading(1));
    }

    [TestCase(true,.16f,.52f)]
    [TestCase(false,.32f,.78f)]
    public void DeliveryLeadsWithTheThrowingShoulderAndReturnsToTheSameStance(bool blade,float contact,float duration)
    {
        OperatorPose.Balance At(float t)=>OperatorPose.Balance.Delivery(blade,t,contact,duration);
        var wind=At(contact*(blade?.38f:.56f));
        var impact=At(contact);
        Assert.That(wind.Shoulders,Is.GreaterThan(wind.Hips));
        Assert.That(wind.Shift.z,Is.Negative);
        Assert.That(impact.Shift.z,Is.GreaterThan(.02f));
        Assert.That(impact.Shoulders,Is.LessThan(impact.Hips));
        Assert.That(impact.Hips,Is.Negative);
        Assert.That(At(contact+.06f).Shoulders,Is.LessThan(impact.Shoulders));
        Assert.That(impact.Scaled(.42f).Shift.z,Is.EqualTo(impact.Shift.z*.42f).Within(.00001f));
        foreach(float t in new[]{-.1f,0,duration,duration+.1f})
        {
            var rest=At(t);
            Assert.AreEqual(Vector3.zero,rest.Shift);
            Assert.That(rest.Shoulders,Is.Zero);
            Assert.That(rest.Hips,Is.Zero);
        }
    }

    [Test]
    public void MagazineAndRemoteUseTheSupportSideAndFinishBeforeTheNextAction()
    {
        var seat=OperatorPose.Balance.Reload(.4f);
        Assert.That(seat.Shift.x,Is.Negative);
        Assert.That(seat.Shoulders,Is.GreaterThan(seat.Hips));
        Assert.That(seat.Glance,Is.Zero);
        Assert.AreEqual(Vector3.zero,OperatorPose.Balance.Reload(1).Shift);
        var command=OperatorPose.Balance.Deploy(.12f);
        Assert.That(command.Glance,Is.InRange(.4f,.7f));
        Assert.That(command.Hips,Is.GreaterThan(0));
        Assert.That(OperatorPose.Balance.Deploy(.34f).Glance,Is.Zero);
        Assert.AreEqual(Vector3.zero,OperatorPose.Balance.Deploy(.34f).Shift);
    }

    [Test]
    public void LeftElbowKeepsBothBoneLengthsAtTheEightRecordedPackContacts()
    {
        // Recordings from the original cover test. P7 and M6 at 420 mm
        // from the wall, looking down 20 degrees and leaning left.
        void Check(Vector3 upper,Vector3 wrist)
        {
            var next=OperatorPose.ClearPack(upper,wrist);
            Assert.That(next.magnitude,Is.EqualTo(upper.magnitude).Within(.000002f));
            Assert.That((next-wrist).magnitude,Is.EqualTo((upper-wrist).magnitude).Within(.000002f));
            Assert.That(Vector3.Distance(upper,next),Is.InRange(.005f,.060f));
            Assert.That(Mathf.Max(next.z+.034f,next.z-.6f*next.x+.063f),Is.GreaterThan(-.0001f));
        }
        Check(new Vector3(.052914f,-.311491f,-.062115f),new Vector3(.135180f,-.013877f,.081078f));
        Check(new Vector3(-.001403f,-.296424f,-.125752f),new Vector3(.124052f,-.037007f,.055376f));
        Check(new Vector3(-.036090f,-.288756f,-.137853f),new Vector3(.112840f,-.043272f,.044910f));
        Check(new Vector3(.032181f,-.310530f,-.078893f),new Vector3(.119774f,-.017016f,.069525f));
        Check(new Vector3(.047432f,-.311581f,-.065955f),new Vector3(.134720f,-.016658f,.079810f));
        Check(new Vector3(-.007877f,-.295115f,-.128570f),new Vector3(.123583f,-.039782f,.054098f));
        Check(new Vector3(-.039168f,-.287802f,-.138998f),new Vector3(.112560f,-.044471f,.044344f));
        Check(new Vector3(.029580f,-.310374f,-.080475f),new Vector3(.119528f,-.018120f,.069017f));
        var open=new Vector3(.025444f,-.187616f,.260445f);
        Assert.AreEqual(open,OperatorPose.ClearPack(open,new Vector3(.161502f,-.031233f,.530419f)));
        Assert.AreEqual(Vector3.back,OperatorPose.ClearPack(Vector3.back,Vector3.zero));
    }

    [TestCase(30)]
    [TestCase(60)]
    [TestCase(120)]
    public void LandingHasARealDownbeatAndNoOvershoot(int fps)
    {
        float y=0f,v=-2.1f,minimum=0;
        for(int i=0;i<fps;i++)
        {
            OperatorPose.Recover(1f/fps,false,ref y,ref v);
            minimum=Mathf.Min(y,minimum);
            Assert.That(y,Is.LessThanOrEqualTo(0));
        }
        Assert.That(minimum,Is.InRange(-.043f,-.038f));
        Assert.That(y,Is.EqualTo(0).Within(.00001f));
        y=-.025f; v=-1.92f;
        OperatorPose.Recover(1f/fps,true,ref y,ref v);
        Assert.That(y,Is.Zero);
        Assert.That(v,Is.Zero);
    }

    [TestCase(30)]
    [TestCase(60)]
    [TestCase(120)]
    public void StoppingAgainstCoverTransfersWeightBeforeRecoveringTheLoadedFoot(int fps)
    {
        float dt=1f/fps;
        // Last stride of a straight approach to a wall, then its mirror.
        foreach(int sign in new[]{1,-1})
        {
            var free=new OperatorPose.Footfall(new Vector3(-sign*.118f,0,-.146f),-sign*6.1f,20,.095f,false);
            var support=new OperatorPose.Footfall(new Vector3(sign*.113f,0,.168f),sign*6.1f,0,0,true);
            var left=sign>0?free:support;
            var right=sign>0?support:free;
            var a=new Vector3(-sign*.144f,0,.036f);
            var b=new Vector3(sign*.144f,0,-.088f);
            var stance=new OperatorPose.Stance();
            stance.Advance(left,right,0,0,dt,true,true);
            bool transferred=false;
            for(int i=0;i<fps/3;i++)
            {
                stance.Advance(left,right,0,0,dt,false,false);
                var nextFree=stance.Recovery.At(-sign,a,-sign*6.1f);
                var nextSupport=stance.Recovery.At(sign,b,sign*6.1f);
                Assert.That(nextFree.Loaded || nextSupport.Loaded,Is.True);
                Assert.That(nextFree.Rise,Is.InRange(0f,.096f));
                if(nextSupport.Rise>.01f)transferred=true;
                Check(free,nextFree);
                Check(support,nextSupport);
                free=nextFree;
                support=nextSupport;
            }
            Assert.That(transferred,Is.True);
            Assert.That(stance.Recovery.Active,Is.False);
            Assert.That(free.Point,Is.EqualTo(a));
            Assert.That(support.Point,Is.EqualTo(b));
        }
        void Check(OperatorPose.Footfall old,OperatorPose.Footfall next)
        {
            float step=Vector3.Distance(old.Point,next.Point);
            Assert.That(step,Is.LessThan(old.Loaded && next.Loaded?.000001f:dt*3f));
            if(next.Loaded)Assert.That(next.Rise,Is.Zero);
        }
    }

    [TestCase(30)]
    [TestCase(60)]
    [TestCase(120)]
    public void SquattingLocksTheCurrentStanceAndResetCancelsAStop(int fps)
    {
        float dt=1f/fps;
        var stance=new OperatorPose.Stance();
        foreach(float start in new[]{0f,1f})
        {
            float low=start;
            stance.Advance(default,default,0,start,dt,false,true);
            for(int i=0;i<fps;i++)
            {
                low=Mathf.MoveTowards(low,i<fps/2?1-start:start,dt*4.1f/.65f);
                stance.Advance(default,default,0,low,dt,false,false);
                Assert.That(stance.Low,Is.EqualTo(start));
                Assert.That(stance.Recovery.Active,Is.False);
            }
            stance.Advance(default,default,0,1-start,dt,true,false);
            Assert.That(stance.Low,Is.EqualTo(1-start));
            stance.Advance(default,default,0,start,dt,false,false);
            Assert.That(stance.Recovery.Active,Is.True);
            stance.Advance(default,default,0,start,dt,false,true);
            Assert.That(stance.Recovery.Active,Is.False);
            Assert.That(stance.Low,Is.EqualTo(start));
        }
    }

    [Test]
    public void DegenerateDirectionsProduceFiniteJoint()
    {
        foreach(var foot in new[]{Vector3.zero,Vector3.forward,Vector3.up*1.29f,Vector3.right*.23f})
            Assert.That(float.IsFinite(OperatorPose.Hinge(Vector3.zero,foot,foot).sqrMagnitude),Is.True);
    }
}
