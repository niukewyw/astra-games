using NUnit.Framework;
using UnityEngine;

public sealed class OperatorFootingTests
{
    // The downhill return flight has a different run. Both have 27 treads.
    [TestCase(8f,2.85f,0f)]
    [TestCase(8.5f,-2.85f,0f)]
    [TestCase(8f,2.85f,73f)]
    [TestCase(8.5f,-2.85f,159f)]
    [TestCase(8f,2.63f,0f)]
    [TestCase(7.6f,2.85f,0f)]
    [TestCase(4.5f,4.32f,-90f)]
    [TestCase(4.5f,4.18f,-90f)]
    public void ResolveOnlyTheMeasuredTreadsAndLeaveTheCollisionPlaneIntact(float run,float rise,float yaw)
    {
        var node=new GameObject("Tread plane test");
        try
        {
            var heading=Quaternion.AngleAxis(yaw,Vector3.up);
            var rotation=heading*Quaternion.AngleAxis(-Mathf.Atan2(rise,run)*Mathf.Rad2Deg,Vector3.right);
            var start=new Vector3(77,65,119);
            var along=heading*Vector3.forward;
            var end=start+along*run+Vector3.up*rise;
            var normal=rotation*Vector3.up;
            bool port=run==4.5f;
            int count=port?20:27;
            float depth=port?.164f:.28f;
            node.transform.SetPositionAndRotation((start+end)*.5f-normal*(depth*.5f),rotation);
            var deck=node.AddComponent<BoxCollider>();
            deck.size=new Vector3(port?2.361f:3.6f,depth,Mathf.Sqrt(run*run+rise*rise));
            Physics.SyncTransforms();
            bool stair=port?rise==4.32f:Mathf.Abs(rise)==2.85f && (run==8f || run==8.5f);
            for(int i=0;i<count;i++)
            foreach(float fraction in new[]{.09f,.5f,.91f})
            {
                var truePoint=Vector3.Lerp(start,end,(i+fraction)/count);
                var ray=new Ray(truePoint+Vector3.up,Vector3.down);
                Assert.That(deck.Raycast(ray,out var hit,2),Is.True);
                var surface=new OperatorFooting(hit);
                Assert.That(hit.point.y,Is.EqualTo(truePoint.y).Within(.0001f));
                Assert.AreSame(deck,surface.Deck);
                if(!stair)
                {
                    Assert.That(surface.TreadHalf,Is.Zero);
                    Assert.That(surface.Point,Is.EqualTo(hit.point));
                    Assert.That(Vector3.Dot(surface.Normal,normal),Is.GreaterThan(.9999f));
                    continue;
                }
                float target=start.y+(i+.5f)*rise/count+.0065f;
                Assert.That(surface.Point.y,Is.EqualTo(target).Within(.0001f));
                Assert.That(surface.TreadHalf,Is.EqualTo(run/(2*count)-.0035f).Within(.0001f));
                Assert.That(surface.Normal,Is.EqualTo(Vector3.up));
                var lug=surface.Point-Vector3.up*.005f;
                Assert.That(surface.LugDepth(lug),Is.EqualTo(.005f).Within(.0001f));
                Assert.That(surface.LugDepth(lug+along*(run/count)),Is.Zero);
            }
        }
        finally{Object.DestroyImmediate(node);}
    }
}
