using NUnit.Framework;
using UnityEngine;

public sealed class OreShuttleTests
{
    [Test]
    public void NoJumpWhenChangingTrackDirection()
    {
        const float dt=.005f;
        float prev=OreShuttle.Travel(0,out var speed);
        Assert.AreEqual(-OreShuttle.Limit,prev,.0001f);
        Assert.AreEqual(0,speed);
        for(int i=1;i<=8000;i++)
        {
            float t=i*dt;
            float z=OreShuttle.Travel(t,out var now);
            Assert.LessOrEqual(Mathf.Abs(z),OreShuttle.Limit+.0001f);
            Assert.AreEqual((speed+now)*.5f,(z-prev)/dt,.012f,"m/s at "+t);
            Assert.LessOrEqual(Mathf.Abs(now-speed),.035f);
            Assert.AreEqual(-z,OreShuttle.Travel(t+OreShuttle.Leg,out var back),.0002f);
            Assert.AreEqual(-now,back,.0002f);
            prev=z;
            speed=now;
        }
    }
    [Test]
    public void FullStopsInsideBothTerminalHoods()
    {
        for(int i=0;i<=3;i++)
        {
            float s=i*OreShuttle.Leg;
            float dir=i%2==0?1:-1;
            Assert.AreEqual(0,OreShuttle.Travel(s+OreShuttle.Run*.5f,out _),.0001f);
            Assert.AreEqual(dir*OreShuttle.Limit,OreShuttle.Travel(s+OreShuttle.Run+3,out var speed),.0001f);
            Assert.AreEqual(0,speed);
        }
    }
}
