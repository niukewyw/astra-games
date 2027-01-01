using NUnit.Framework;
using UnityEngine;

public sealed class WarningPlacementTests
{
    [TestCase(-1,0,-1,-1,1)]
    [TestCase(1,0,-1,1,1)]
    [TestCase(0,0,-1,0,1)]
    [TestCase(0,1,0,0,1)]
    public void RearAttacksKeepTheCorrectSide(float x,float y,float z,float sx,float sy)
    {
        var heading=VisorProjection.WarningDirection(new Vector3(x,y,z),new Vector3(.32f,.75f,-1));
        Assert.Less(Vector2.Distance(heading,new Vector2(sx,sy).normalized),.00001f);
    }
    [TestCase(-.2f,.5f,-1,0)]
    [TestCase(1.2f,.5f,1,0)]
    [TestCase(.5f,1.1f,0,-1)]
    [TestCase(.5f,-.1f,0,1)]
    public void OffscreenAheadUsesViewportBearing(float x,float y,float sx,float sy)
    {
        var heading=VisorProjection.WarningDirection(Vector3.forward,new Vector3(x,y,10));
        Assert.Less(Vector2.Distance(heading,new Vector2(sx,sy).normalized),.00001f);
    }

    [TestCase(1200,.75f)]
    [TestCase(1200,1.5f)]
    [TestCase(1600,1f)]
    [TestCase(2200,1.5f)]
    public void OutsideMarkersDoNotCoverSightOrClipOnAnyBearing(float w,float scale)
    {
        Vector2 sight=new Vector2(.5f*w,450);
        for(int step=0;step<360;step++)
        {
            float a=step*Mathf.Deg2Rad;
            var axis=new Vector2(Mathf.Cos(a),Mathf.Sin(a));
            Vector2 p=VisorProjection.WarningPosition(axis,w,900,scale,0);
            Vector2 second=VisorProjection.WarningPosition(axis,w,900,scale,1);
            Vector2 third=VisorProjection.WarningPosition(axis,w,900,scale,2);
            Assert.That(p.x,Is.InRange(40f,w-40f));
            Assert.That(p.y,Is.InRange(125f,720f));
            Assert.Greater(Vector2.Distance(sight,third),120f);
            Assert.Greater(Vector2.Distance(second,third),37.8f);
            Assert.Greater(Vector2.Dot(axis,third-sight),140f);
        }
    }
}
