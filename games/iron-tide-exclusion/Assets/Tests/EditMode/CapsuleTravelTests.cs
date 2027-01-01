using NUnit.Framework;
using UnityEngine;

public sealed class CapsuleTravelTests
{
    [TestCase(5.2f,1f/24f,1)]
    [TestCase(5.2f,.058f,2)]
    [TestCase(8.2f,1f/60f,1)]
    [TestCase(8.2f,1f/24f,2)]
    [TestCase(8.2f,.125f,5)]
    [TestCase(3.08f,1f/144f,1)]
    public void SplitLongFramesWithoutDiscardingDistance(float speed,float duration,int expected)
    {
        var step=new Vector3(.6f,0,.8f)*speed*duration;
        var n=CapsuleTravel.Count(step,.34f,.08f);
        Assert.That(n,Is.EqualTo(expected));
        Assert.That((step/n).magnitude,Is.LessThan(.25f));
        var sum=Vector3.zero;
        for(int i=0;i<n;i++)sum+=step/n;
        Assert.That(Vector3.Distance(step,sum),Is.LessThan(1e-6f));
    }

    [TestCase(1f/24f)]
    [TestCase(.12f)]
    [TestCase(1f/3f)]
    public void BoundedDescentAcrossTheWholeFrame(float seconds)
    {
        var travel=new Vector3(0,-34f,8.2f)*seconds;
        int count=CapsuleTravel.Count(travel,.34f,.08f);
        Assert.That(Mathf.Abs(travel.y)/count,Is.LessThanOrEqualTo(.51001f));
        Assert.That(travel.z/count,Is.LessThan(.25f));
    }

    [TestCase(false)]
    [TestCase(true)]
    public void ElapsedVelocityAndContactsFollowTheFullMotion(bool obstructed)
    {
        Vector3 position=new Vector3(275f,60,-231f);
        var obj=new GameObject("Travel fixture");
        var wall=new GameObject("Thin return");
        try
        {
            obj.transform.position=position;
            var body=obj.AddComponent<CharacterController>();
            body.radius=.34f;
            body.skinWidth=.08f;
            wall.transform.position=position+Vector3.forward*(obstructed?.76f:3f);
            wall.AddComponent<BoxCollider>().size=new Vector3(4f,4f,.035f);
            Physics.SyncTransforms();
            int segments=0;
            var last=position;
            var flags=CapsuleTravel.Move(body,Vector3.forward*1.025f,.125f,out var speed,point=>{
                ++segments;
                Assert.That((point-last).magnitude,Is.LessThan(.25f));
                last=point;
            });
            Assert.That(segments,Is.EqualTo(5));
            Assert.That((flags&CollisionFlags.Sides)!=0,Is.EqualTo(obstructed));
            Assert.That(speed.z,Is.EqualTo((last.z-position.z)/.125f).Within(.002f));
            if(obstructed)Assert.That(last.z-position.z,Is.EqualTo(.76f-.035f/2-body.radius-body.skinWidth).Within(.001f));
            else Assert.That(speed.z,Is.EqualTo(8.2f).Within(.002f));
        }
        finally{Object.DestroyImmediate(obj);Object.DestroyImmediate(wall);}
    }

    [TestCase(0f,1f,-.04f)]
    [TestCase(0f,-1f,-.04f)]
    [TestCase(-1f,0f,-.04f)]
    [TestCase(1f,0f,-.1f)]
    [TestCase(.75f,.75f,-.076f)]
    public void DownhillProjectionOnlyFollowsTheDescendingPartOfTheStride(float east,float north,float expected)
    {
        var normal=new Vector3(.96f,1f,0).normalized;
        float up=Mathf.Cos(50f*Mathf.Deg2Rad);
        var move=new Vector3(.1f*east,-.04f,.1f*north);
        Assert.That(CapsuleTravel.GradeDrop(move,normal,up),Is.EqualTo(expected).Within(1e-5f));
        Assert.That(CapsuleTravel.GradeDrop(move,normal,.91f),Is.EqualTo(move.y));
        Assert.That(CapsuleTravel.GradeDrop(move,Vector3.up,up),Is.EqualTo(move.y));
        Assert.That(CapsuleTravel.GradeDrop(move,Vector3.right,up),Is.EqualTo(move.y));
        move.y=-.26f;
        Assert.That(CapsuleTravel.GradeDrop(move,normal,up),Is.EqualTo(move.y));
        move.y=.11f;
        Assert.That(CapsuleTravel.GradeDrop(move,normal,up),Is.EqualTo(move.y));
    }

    [TestCase(24)]
    [TestCase(60)]
    [TestCase(144)]
    public void FlatLedgeDoesNotPullTheControllerDownToTheNextDeck(int rate)
    {
        var origin=new Vector3(218,72,-285);
        var pilot=new GameObject("Slope end fixture");
        var edge=new GameObject("Landing"){layer=RuntimeNavMeshBuilder.GeometryLayer};
        var lower=new GameObject("Next floor"){layer=RuntimeNavMeshBuilder.GeometryLayer};
        try
        {
            edge.transform.position=origin+new Vector3(0,-.5f,-2);
            edge.AddComponent<BoxCollider>().size=new Vector3(5,1,4);
            lower.transform.position=origin+new Vector3(0,-2.5f,2);
            lower.AddComponent<BoxCollider>().size=new Vector3(5,1,4);
            pilot.transform.position=origin+new Vector3(0,.15f,-1.5f);
            var body=pilot.AddComponent<CharacterController>();
            body.height=1.8f;
            body.center=Vector3.up*.9f;
            body.radius=.34f;
            body.skinWidth=.08f;
            body.slopeLimit=50;
            Physics.SyncTransforms();
            body.Move(Vector3.down*.25f);
            Assert.That(body.isGrounded);
            float dt=1f/rate;
            var step=new Vector3(0,-2.4f,8.2f)*dt;
            while(body.transform.position.z-origin.z<.61f)
            {
                var last=body.transform.position;
                CapsuleTravel.Move(body,step,dt,out _);
                Assert.That(body.transform.position.z-last.z,Is.GreaterThan(.01f));
                Assert.That(body.transform.position.y-last.y,Is.GreaterThanOrEqualTo(step.y-.0001f));
            }
            Assert.That(body.isGrounded,Is.False);
        }
        finally
        {
            Object.DestroyImmediate(pilot);
            Object.DestroyImmediate(edge);
            Object.DestroyImmediate(lower);
        }
    }
}
