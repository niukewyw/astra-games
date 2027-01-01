using System;
using NUnit.Framework;
using UnityEngine;

public sealed class SignalLinkTests
{
    [TestCase(-1)]
    [TestCase(1)]
    public void BothReceiversWorkFromTheDeckButNotFromTheWrongSideOrFloor(int sign)
    {
        var face=new Vector3(10.26f*sign,6.71f,5.45f*sign);
        var inward=Vector3.left*sign;
        var eye=face+inward*2.12f+Vector3.up*.16f;
        bool Read(Vector3 start,Vector3 direction)=>SignalLink.InBeam(start,direction,face,inward);
        Assert.That(Read(eye,face-eye),Is.True);
        Assert.That(Read(eye,inward),Is.False);
        Assert.That(Read(eye,Vector3.forward),Is.False);
        Assert.That(Read(face-inward,inward),Is.False);
        Assert.That(Read(face+inward*5.6f,-inward),Is.False);
        Assert.That(Read(face-Vector3.up*4f+inward,Vector3.up*4f-inward),Is.False);
    }
    [TestCase(1200, .8f)]
    [TestCase(1600, 1f)]
    [TestCase(2100, 1.28f)]
    [TestCase(3200, 1.4f)]
    public void OptionalMarkerKeepsItsBearingWithoutCoveringTheMainObjective(float width,float scale)
    {
        const float height=900;
        var center=new Vector2(width*.5f,height*.5f);
        for(int i=0;i<72;i++)
        {
            float angle=i*5f*Mathf.Deg2Rad;
            var ray=new Vector3(.5f+Mathf.Cos(angle)*2f,.5f+Mathf.Sin(angle)*2f,i%2==0?-1:1);
            var pin=VisorProjection.Place(ray,width,height,scale,0,true);
            var axis=(pin-center).normalized;
            var goal=VisorProjection.Place(ray,width,height,scale);
            Assert.That(VisorProjection.SeparateSignal(ref pin,center,goal,null),Is.True,"bearing "+i);
            Assert.That(Vector2.Distance(pin,goal),Is.GreaterThanOrEqualTo(59f));
            Assert.That(Vector2.Dot((pin-center).normalized,axis),Is.GreaterThan(.9999f));
        }
        var crowded=center+Vector2.right*92;
        Assert.That(VisorProjection.SeparateSignal(ref crowded,center,crowded,null),Is.False);
    }

    [Test]
    public void BothMeterFacesAreReachableOnTheInstalledPrefab()
    {
        var deck=Resources.Load<TideDeck>("Station/TideDeck");
        var devices=deck.GetComponentsInChildren<SignalReceiver>(true);
        Assert.That(devices,Has.Length.EqualTo(2));
        Assert.That(devices[0].Side | devices[1].Side,Is.EqualTo(SignalLink.West|SignalLink.East));
        foreach(var receiver in devices)
        {
            var origin=receiver.Face+receiver.Normal*2f;
            Assert.That(SignalLink.InBeam(origin,-receiver.Normal,receiver.Face,receiver.Normal),Is.True);
            var toFace=receiver.transform.InverseTransformPoint(receiver.Face);
            var box=receiver.GetComponent<BoxCollider>();
            Assert.That(toFace.z,Is.GreaterThan(box.center.z+box.size.z*.5f));
            Assert.That(toFace.y,Is.EqualTo(1.459f).Within(.005f));
            Assert.That(Vector3.Dot(Vector3.right,receiver.Normal)*receiver.Face.x,Is.LessThan(-10));
        }
    }
}
