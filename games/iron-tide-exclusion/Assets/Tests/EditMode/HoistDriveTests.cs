using System;
using UnityEngine;
using NUnit.Framework;
using Object=UnityEngine.Object;

public sealed class HoistDriveTests
{
    [Test]
    public void ImportedDrivePreservesRopeLengthAndCanBeRewound()
    {
        var source=Resources.Load<GameObject>("Station/FoundryTideGuide");
        Assert.IsNotNull(source);
        var frame=Object.Instantiate(source);
        try
        {
            frame.transform.position=new Vector3(0,0,20.18f);
            var drive=new HoistDrive(frame.transform);
            var all=frame.GetComponentsInChildren<Transform>();
            Transform Joint(string name)=>Array.Find(all,t=>t.name==name);
            var left=Joint("LiftSheaveLeft");
            var right=Joint("LiftSheaveRight");
            var ballast=Joint("LiftBallast");
            var fall=Joint("LiftFall");
            var back=Joint("LiftReturn");
            Quaternion qa=left.rotation,qb=right.rotation;
            float Span(Transform t)
            {
                var size=t.GetComponent<MeshFilter>().sharedMesh.bounds.size;
                return Mathf.Abs(t.TransformVector(size).y);
            }
            float x=Span(fall),y=Span(back);
            Assert.That(x,Is.EqualTo(7.6f).Within(.04f));
            Assert.That(y,Is.EqualTo(1f).Within(.04f));
            // Include an interrupted ascent, a save restored at the top and repeated full travel.
            foreach(float h in new[]{0,1.32f,4.902f,0,TideDeck.Gallery,TideDeck.Gallery,0,3.96f,2.25f,0})
            {
                drive.Set(h);
                var q=Quaternion.AngleAxis(h*Mathf.Rad2Deg/.442f,Vector3.forward);
                Assert.Less(Quaternion.Angle(Quaternion.Inverse(q)*qa,left.rotation),.09f);
                Assert.Less(Quaternion.Angle(q*qb,right.rotation),.09f);
                Assert.That(ballast.position.y,Is.EqualTo(6.68f-h).Within(.001f));
                Assert.That(fall.position.y,Is.EqualTo(8.44f).Within(.001f));
                Assert.That(back.position.y,Is.EqualTo(8.44f).Within(.001f));
                Assert.That(Span(fall)/x,Is.EqualTo((7.6f-h)/7.6f).Within(.0001f));
                Assert.That(Span(back)/y,Is.EqualTo(1f+h).Within(.0001f));
            }
        }
        finally{ Object.DestroyImmediate(frame); }
    }
}
