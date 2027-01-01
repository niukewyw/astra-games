using NUnit.Framework;
using UnityEngine;

public sealed class M6HandlingTests
{
    [TestCase(24)]
    [TestCase(30)]
    [TestCase(60)]
    [TestCase(90)]
    [TestCase(120)]
    [TestCase(144)]
    [TestCase(240)]
    public void OneFrameTapWaitsOnlyForTheFirstPointedPose(int hz)
    {
        float dt=1f/hz;
        foreach(float compression in new[]{0f,.1f,.5f,1f})
        foreach(float running in new[]{0f,.5f,1f})
        {
            M6Charge charge=default;
            float point=0,sprint=running;
            int shots=0;
            for(int frame=0;frame<32;frame++)
            {
                // WeaponSystem.Update sees the grip drawn by the previous LateUpdate.
                float fold=compression*(1f-Mathf.SmoothStep(0,1,point));
                bool aligned=M6Handling.CanFire(fold,sprint);
                bool fired=charge.Advance(frame==0,dt,aligned,out float power);
                if(frame==0)Assert.IsTrue(charge.Charging);
                if(frame>0 && shots==0)Assert.AreEqual(aligned,fired);
                if(fired)
                {
                    shots++;
                    Assert.AreEqual(dt/M6Charge.Seconds,power,.000001f);
                    Assert.Less(70.3f*fold*(1f-sprint)+17f*sprint,3.24f);
                    Assert.LessOrEqual((frame-1)*dt,.0625f);
                    if(compression==0 && running==0)Assert.AreEqual(1,frame);
                }
                else if(frame>0 && shots==0)
                {
                    Assert.IsTrue(charge.Pending);
                    Assert.IsFalse(charge.Charging);
                    Assert.AreEqual(dt/M6Charge.Seconds,charge.StoredPower,.000001f);
                    Assert.AreEqual(0f,power);
                }
                point=M6Handling.Raise(point,1f,dt);
                sprint=M6Handling.Raise(sprint,0f,dt);
            }
            Assert.AreEqual(1,shots);
            Assert.IsFalse(charge.Pending);
            Assert.AreEqual(0f,charge.StoredPower);
        }
    }

    [Test]
    public void ASecondPressWhileRaisingDoesNotAddChargeOrRepeat()
    {
        M6Charge charge=default;
        Assert.IsFalse(charge.Advance(true,.021f,false,out _));
        Assert.IsFalse(charge.Advance(false,.01f,false,out _));
        for(int i=0;i<4;i++)Assert.IsFalse(charge.Advance(true,.01f,false,out _));
        Assert.IsTrue(charge.Advance(true,.01f,true,out float power));
        Assert.AreEqual(.021f/M6Charge.Seconds,power,.000001f);
        for(int i=0;i<144;i++)Assert.IsFalse(charge.Advance(true,.01f,true,out _));
        Assert.IsFalse(charge.Charging);
        Assert.IsFalse(charge.Advance(false,.01f,out _));
        Assert.IsFalse(charge.Advance(true,.04f,out _));
        Assert.IsTrue(charge.Advance(false,.01f,out float second));
        Assert.AreEqual(.04f/M6Charge.Seconds,second,.000001f);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void InterruptionDropsBothWindupAndUnfiredRelease(bool waiting)
    {
        M6Charge charge=default;
        charge.Advance(true,.045f,false,out _);
        if(waiting)charge.Advance(false,.012f,false,out _);
        Assert.AreEqual(waiting,charge.Pending);
        Assert.AreEqual(!waiting,charge.Charging);
        charge.Interrupt(!waiting);
        Assert.IsFalse(charge.Pending || charge.Charging);
        Assert.AreEqual(0f,charge.StoredPower);
        if(!waiting)
        {
            // The held trigger cannot restart after a tool, reload or switch.
            for(int frame=0;frame<160;frame++)
                Assert.IsFalse(charge.Advance(true,.01f,true,out _));
            Assert.IsFalse(charge.Charging);
        }
        Assert.IsFalse(charge.Advance(false,.01f,true,out _));
        Assert.IsFalse(charge.Advance(true,.03f,true,out _));
        Assert.IsTrue(charge.Advance(false,.01f,true,out var fresh));
        Assert.AreEqual(.03f/M6Charge.Seconds,fresh,.00001f);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void AFullLastRoundStaysLatchedAcrossAutomaticReload(bool aligned)
    {
        M6Charge charge=default;
        bool shot=charge.Advance(true,M6Charge.Seconds,aligned,out float power);
        Assert.AreEqual(aligned,shot);
        if(!aligned)
        {
            Assert.IsTrue(charge.Pending);
            Assert.IsFalse(charge.Charging);
            Assert.IsTrue(charge.Advance(true,.016f,true,out power));
        }
        Assert.AreEqual(1f,power);
        charge.Interrupt(true);
        for(int frame=0;frame<200;frame++)
            Assert.IsFalse(charge.Advance(true,.01f,true,out _));
        Assert.IsFalse(charge.Charging);
        charge.ReleaseTrigger();
        Assert.IsFalse(charge.Advance(true,.1f,true,out _));
        Assert.IsTrue(charge.Charging);
    }

    [Test]
    public void ReleasingDuringCooldownOrReloadRearmsTheFirstFreshPress()
    {
        M6Charge charge=default;
        Assert.IsTrue(charge.Advance(true,M6Charge.Seconds,out _));
        charge.ReleaseTrigger();
        charge.Interrupt(false);
        Assert.IsFalse(charge.Advance(true,.016f,true,out _));
        Assert.IsTrue(charge.Advance(false,.016f,true,out float power));
        Assert.AreEqual(.016f/M6Charge.Seconds,power,.000001f);
    }

    [Test]
    public void FrozenOrInvalidTicksCannotDischargeWhileLifting()
    {
        M6Charge charge=default;
        charge.Advance(true,.05f,false,out _);
        charge.Advance(false,.01f,false,out _);
        foreach(float dt in new[]{0f,float.NaN,-.1f,float.PositiveInfinity})
        {
            Assert.IsFalse(charge.Advance(false,dt,true,out _));
            Assert.IsTrue(charge.Pending);
        }
        charge.Interrupt(false);
        Assert.IsFalse(charge.Advance(false,.01f,true,out _));
    }

    [TestCase(30)]
    [TestCase(60)]
    [TestCase(120)]
    [TestCase(240)]
    public void TriggerBreakFinishesBeforeTheIndexReturns(int hz)
    {
        float dt=1f/hz;
        foreach(float before in new[]{.14f,.65f,.91f})
        {
            float pull=before;
            for(int i=0;i*dt<.11f;i++)
            {
                float next=M6Handling.Trigger(pull,0f,dt,i*dt);
                if(i*dt<.02f)Assert.AreEqual(1f,next);
                else Assert.LessOrEqual(next,pull);
                pull=next;
            }
            Assert.AreEqual(0f,pull);
        }
    }

    [Test]
    public void EnergyScalesRecoilButReservesTheTriggerBreak()
    {
        const float peak=2.12f;
        Assert.AreEqual(peak*.34f,M6Discharge.Recoil(peak,0),.00001f);
        Assert.AreEqual(peak*.67f,M6Discharge.Recoil(peak,.5f),.00001f);
        Assert.AreEqual(peak,M6Discharge.Recoil(peak,1),.00001f);
        float pull=0;
        for(int i=1;i<=110;i++)
        {
            float next=M6Handling.Trigger(pull,i/110f,.01f,1f);
            Assert.That(next,Is.InRange(pull,.92f));
            Assert.LessOrEqual(next-pull,.16001f);
            pull=next;
        }
        Assert.AreEqual(.91f,pull,.00001f);
        Assert.AreEqual(pull,M6Handling.Trigger(pull,0f,0f,1f));
        for(int i=0;i<6;i++)pull=M6Handling.Trigger(pull,0,.01f,1f);
        Assert.AreEqual(0,pull);
    }
}
