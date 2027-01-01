using NUnit.Framework;
using UnityEngine;

public sealed class MantleWarningTests
{
    private sealed class Deck
    {
        internal readonly Vector3 Origin=new Vector3(5.7f,3.4f,-7.2f);
        internal int Reads,Spans;
        internal int Gates=-1;
        internal float Max=EnemyAI.MantleRange,Grade;
        internal bool Cut,Unsupported,Ridge;
        internal float Trace(Vector3 direction,out Vector3 end,Vector3[] floor,int offset,out int count)
        {
            Reads++;
            float reach=Cut && Mathf.Abs(direction.x)<.14f ? 2.08f : Max;
            if(Gates>=0 && (Gates & (1<<(offset/EnemyAI.MantleSamples)))==0)reach=0;
            end=Origin;
            count=0;
            if(reach<=0)return 0;
            const float step=EnemyAI.MantleRange/EnemyAI.MantleSamples;
            for(int i=1;i<=EnemyAI.MantleSamples;i++)
            {
                float at=Mathf.Min(i*step,reach);
                end=Origin+direction*at+Vector3.up*(Grade*at*direction.z);
                if(floor!=null)floor[offset+count]=end;
                count++;
                if(at>=reach)break;
            }
            return reach;
        }

        private bool Support(Vector3 at,out Vector3 point)
        {
            Spans++;
            point=at;
            return !Unsupported;
        }

        private bool Obstacle(Vector3 a,Vector3 b)=>Ridge && a==Origin;

        internal MantleSector Field()
        {
            var field=new MantleSector(Trace,Obstacle,Support);
            Assert.IsTrue(field.Lock(Origin,new Vector3(0,3,1),0));
            return field;
        }
    }

    [Test]
    public void ProfilesKeepTheLockedHeadingAndPartialWallEndpoint()
    {
        var deck=new Deck {Grade=.047f,Cut=true};
        var field=deck.Field();
        int mid=MantleSector.Rays/2;
        Assert.AreEqual(Vector3.forward,field.Forward);
        Assert.AreEqual(Vector3.right,field.Right);
        Assert.AreEqual(MantleSector.Rays,deck.Reads);
        for(int i=0;i<MantleSector.Rays;i++)
        {
            var axis=field.Direction(i);
            float bearing=Mathf.Atan2(axis.x,axis.z)*Mathf.Rad2Deg;
            float expected=Mathf.Lerp(-EnemyAI.MantleHalfAngle,EnemyAI.MantleHalfAngle,(float)i/(MantleSector.Rays-1));
            Assert.AreEqual(expected,bearing,.0001f);
        }
        Assert.AreEqual(EnemyAI.MantleRange,field.Reach(0),.0001f);
        Assert.AreEqual(2.08f,field.Reach(mid),.0001f);
        Assert.IsTrue(field.Locate(mid,2.04f,out var end));
        Assert.AreEqual(deck.Origin.z+2.04f,end.z,.0001f);
        Assert.AreEqual(deck.Origin.y+2.04f*deck.Grade,end.y,.0001f);
        Assert.IsFalse(field.Locate(mid,2.09f,out _));
        Assert.IsFalse(field.Locate(mid,float.NaN,out _));
        Assert.IsFalse(field.Lock(deck.Origin,Vector3.up,1));
        Assert.IsFalse(field.Lock(deck.Origin,new Vector3(float.NaN,0,1),1));
    }

    [Test]
    public void RefreshTimeslicesAndInvalidatesOnlyItsOwnProfiles()
    {
        var deck=new Deck();
        var field=deck.Field();
        var other=new Deck().Field();
        var left=field.Ground(0,10);
        var right=field.Ground(1,10);
        Assert.IsTrue(field.Link(0,2.4f,left,right));
        Assert.IsTrue(field.Link(0,2.4f,left,right));
        Assert.AreEqual(1,deck.Spans);
        for(int i=0;i<100;i++)field.Refresh(0);
        Assert.AreEqual(MantleSector.Rays,deck.Reads);
        deck.Unsupported=true;
        deck.Max=0;
        field.Refresh(.012f);
        Assert.AreEqual(MantleSector.Rays+1,deck.Reads);
        Assert.AreEqual(0,field.Reach(0));
        Assert.IsFalse(field.Link(0,2.4f,left,right));
        Assert.AreEqual(2,deck.Spans);
        field.Refresh(.113f);
        Assert.AreEqual(2*MantleSector.Rays,deck.Reads);
        for(int i=0;i<MantleSector.Rays;i++)
        {
            Assert.IsFalse(field.Locate(i,.4f,out _));
            Assert.AreEqual(EnemyAI.MantleRange,other.Reach(i),.0001f);
        }
        field.Refresh(12);
        Assert.AreEqual(3*MantleSector.Rays,deck.Reads);
        field.Refresh(12);
        Assert.AreEqual(3*MantleSector.Rays,deck.Reads);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void PulseNeedsAnActualStrikeAndEndsOnce(bool quiet)
    {
        var start=new MantleBeat(true,0,-1,quiet);
        var ready=new MantleBeat(true,1,-1,quiet);
        var cancelled=new MantleBeat(false,1,-1,quiet);
        var fired=new MantleBeat(false,0,0,quiet);
        var tail=new MantleBeat(false,0,MantleBeat.Afterglow*.9f,quiet);
        Assert.IsTrue(start.Visible && !start.Fired && ready.Visible && !ready.Fired);
        Assert.IsFalse(cancelled.Visible || cancelled.Fired);
        Assert.IsTrue(fired.Fired && tail.Fired && tail.Level<fired.Level);
        Assert.AreEqual(1f,fired.Progress);
        Assert.IsFalse(new MantleBeat(false,1,MantleBeat.Afterglow,quiet).Visible);
        Assert.IsFalse(new MantleBeat(true,.25f,0,quiet).Fired);
        if(quiet)
        {
            Assert.AreEqual(0f,ready.Front);
            Assert.AreEqual(0f,fired.Front);
            Assert.AreEqual(start.EyeRadius,tail.EyeRadius);
        }
        else
        {
            Assert.Greater(ready.Front,start.Front);
            Assert.Less(ready.EyeRadius,start.EyeRadius);
            Assert.Greater(tail.Front,fired.Front);
        }
    }

    [TestCase(false,false)]
    [TestCase(false,true)]
    [TestCase(true,false)]
    [TestCase(true,true)]
    public void WaveStaysInsideItsSectorOnSlopesAndAvoidsCover(bool cut,bool quiet)
    {
        var deck=new Deck {Grade=.045f,Cut=cut};
        var wave=new MantleWave(deck.Field());
        var eye=deck.Origin+Vector3.up*1.23f+Vector3.forward*.398f;
        float tangent=Mathf.Tan(EnemyAI.MantleHalfAngle*Mathf.Deg2Rad);
        float outer=0,offset=0,offSlope=0,shadow=0,iris=1,edge=0,depth=0;
        for(int frame=0;frame<49;frame++)
        {
            var signal=new MantleBeat(frame<33,frame/32f,(frame-33)*.012f,quiet);
            wave.Build(signal,eye,true);
            Assert.Greater(wave.GroundVertices,0);
            Assert.Greater(wave.Vertices,wave.GroundVertices);
            Assert.AreEqual(wave.Vertices/4*6,wave.Indices);
            Assert.LessOrEqual(wave.Indices,wave.Triangles.Length);
            Assert.AreEqual(wave.Vertices-1,wave.Triangles[wave.Indices-1]);
            for(int j=0;j<wave.Vertices;j++)
            {
                var p=wave.Points[j];
                if(!float.IsFinite(p.sqrMagnitude))Assert.Fail("Non-finite vertex");
                if(j<wave.GroundVertices)
                {
                    outer=Mathf.Max(outer,Mathf.Sqrt(p.x*p.x+p.z*p.z));
                    offset=Mathf.Max(offset,Mathf.Abs(p.x)-p.z*tangent);
                    offSlope=Mathf.Max(offSlope,Mathf.Abs(p.y-.035f-deck.Grade*p.z));
                    if(cut && Mathf.Abs(p.x)<p.z*.1f)shadow=Mathf.Max(shadow,p.z);
                }
                else
                {
                    float r=Mathf.Sqrt(p.x*p.x+(p.y-1.23f)*(p.y-1.23f));
                    iris=Mathf.Min(iris,r);
                    edge=Mathf.Max(edge,r);
                    depth=Mathf.Max(depth,Mathf.Abs(p.z-.480f));
                }
            }
        }
        Assert.LessOrEqual(outer,EnemyAI.MantleRange+.001f);
        Assert.LessOrEqual(offset,.0001f);
        Assert.LessOrEqual(offSlope,.002f);
        Assert.LessOrEqual(shadow,2.081f);
        Assert.Greater(iris,.045f);
        Assert.Less(edge,.154f);
        Assert.Less(depth,.0001f);
        wave.Build(new MantleBeat(true,.1f,-1,quiet),eye,false);
        Assert.AreEqual(wave.GroundVertices,wave.Vertices);
        wave.Build(new MantleBeat(false,1,-1,quiet),eye,true);
        Assert.AreEqual(0,wave.Indices);
    }

    [Test]
    public void QuietModeKeepsTheSameShapeThroughWindupAndRelease()
    {
        var deck=new Deck {Cut=true};
        var wave=new MantleWave(deck.Field());
        var eye=deck.Origin+Vector3.up*1.23f;
        wave.Build(new MantleBeat(true,0,-1,true),eye,true);
        var baseline=(Vector3[])wave.Points.Clone();
        int count=wave.Vertices;
        byte first=wave.Colors[0].a;
        for(int i=1;i<=11;i++)
        {
            wave.Build(new MantleBeat(i<=10,i/10f,i<=10?-1:0,true),eye,true);
            Assert.AreEqual(count,wave.Vertices);
            for(int j=0;j<count;j++)
                if(!baseline[j].Equals(wave.Points[j]))Assert.Fail("Quiet mode moved a vertex");
        }
        Assert.Greater(wave.Colors[0].a,first);
    }

    [Test]
    public void AimingAcrossWorldAxesPreservesTheWedgeAndOrbPlane()
    {
        var deck=new Deck();
        var field=deck.Field();
        var wave=new MantleWave(field);
        float tangent=Mathf.Tan(EnemyAI.MantleHalfAngle*Mathf.Deg2Rad);
        for(int bearing=-180;bearing<180;bearing+=15)
        {
            float yaw=bearing*Mathf.Deg2Rad;
            var forward=new Vector3(Mathf.Sin(yaw),0,Mathf.Cos(yaw));
            var eye=deck.Origin+forward*.398f+Vector3.up*1.23f;
            Assert.IsTrue(field.Lock(deck.Origin,forward,1));
            wave.Build(new MantleBeat(true,.73f,-1,false),eye,true);
            float outer=0,depth=0;
            for(int i=0;i<wave.Vertices;i++)
            {
                var p=wave.Points[i];
                float z=Vector3.Dot(p,forward);
                if(i<wave.GroundVertices)
                    outer=Mathf.Max(outer,Mathf.Abs(Vector3.Dot(p,field.Right))-z*tangent);
                else depth=Mathf.Max(depth,Mathf.Abs(z-.480f));
            }
            Assert.Less(outer,.0001f);
            Assert.Less(depth,.0001f);
        }
    }

    [Test]
    public void ABlockedStraightChordUsesTheTerrainProfileBeforeClipping()
    {
        var deck=new Deck {Ridge=true};
        var field=deck.Field();
        var middle=deck.Origin+Vector3.forward*5f;
        var left=middle-Vector3.right*.15f;
        var right=middle+Vector3.right*.15f;
        Assert.IsTrue(field.Joined(deck.Origin,left,right));
        Assert.AreEqual(MantleSector.Rays+1,deck.Reads);
        deck.Cut=true;
        Assert.IsFalse(field.Joined(deck.Origin,left,right));
    }

    [Test]
    public void RepeatedCrestChecksReuseOnlyTheirOwnBearingAndGeometry()
    {
        var deck=new Deck {Ridge=true};
        var field=deck.Field();
        int mid=MantleSector.Rays/2;
        var left=field.Direction(mid);
        var right=field.Direction(mid+1);
        for(int i=3;i<=7;i++)
            Assert.IsTrue(field.Link(mid,i,deck.Origin+left*i,deck.Origin+right*i));
        Assert.AreEqual(MantleSector.Rays+1,deck.Reads);
        Assert.IsTrue(field.Link(mid,6.9f,deck.Origin+left*7,deck.Origin+right*6.9f,true));
        Assert.AreEqual(MantleSector.Rays+2,deck.Reads);
        deck.Cut=true;
        field.Refresh(.113f);
        Assert.IsFalse(field.Link(mid,6,deck.Origin+left*6,deck.Origin+right*6));
    }

    [Test]
    public void UnsupportedGapsLeaveOnlyGroundedSideRails()
    {
        var deck=new Deck {Unsupported=true};
        var wave=new MantleWave(deck.Field());
        wave.Build(new MantleBeat(true,.5f,-1,false),Vector3.zero,false);
        Assert.Greater(wave.Vertices,0);
        for(int i=0;i<wave.Vertices;i++)
        {
            var p=wave.Points[i];
            if(Mathf.Abs(p.x)<.19f*p.z)Assert.Fail("Arc bridged an unsupported span");
        }
    }

    [Test]
    public void AlertChoosesEarliestExposedSourceAndYieldsToImmediateAttacks()
    {
        var alert=new MantleAlert();
        Assert.IsFalse(alert.Consider(false,.01f,1,Vector3.back));
        Assert.AreEqual("",alert.Caption);
        Assert.IsTrue(alert.Consider(true,.6f,.25f,Vector3.forward));
        Assert.AreEqual(16,alert.Tick);
        Assert.AreEqual(0,alert.Bearing);
        Assert.IsTrue(alert.Leads(false,false));
        Assert.IsFalse(alert.Leads(true,false));
        Assert.IsTrue(alert.Consider(true,.2f,.875f,Vector3.left));
        Assert.AreEqual(3,alert.Bearing);
        Assert.AreEqual(56,alert.Tick);
        Assert.IsFalse(alert.Consider(true,.4f,.5f,Vector3.right));
        Assert.AreEqual(.2f,alert.Remaining);
        Assert.AreEqual(3,alert.Count);
        StringAssert.Contains("交叠",alert.Caption);
        Assert.IsTrue(alert.Leads(true,false));
        Assert.IsFalse(alert.Leads(true,true));
        Assert.IsFalse(alert.Leads(false,true));
    }

    [Test]
    public void BearingUsesHorizontalDirectionWithHysteresisForTheSameCast()
    {
        var vectors=new[]{Vector3.forward,Vector3.right,Vector3.back,Vector3.left};
        for(int i=0;i<4;i++)
        {
            var alert=new MantleAlert();
            alert.Consider(true,.4f,0,vectors[i]+Vector3.up*74);
            Assert.AreEqual(i,alert.Bearing);
            StringAssert.Contains(i%2==0?"横":"前后",alert.Caption);
        }
        var near=new MantleAlert();
        near.Consider(true,.4f,0,new Vector3(1.06f,0,1),0);
        Assert.AreEqual(0,near.Bearing);
        var crossed=new MantleAlert();
        crossed.Consider(true,.4f,0,new Vector3(1.16f,0,1),0);
        Assert.AreEqual(1,crossed.Bearing);
    }

    [Test]
    public void AOneRayDoorwayHasItsOwnNarrowDashedPath()
    {
        var deck=new Deck {Gates=1<<(MantleSector.Rays/2)};
        var wave=new MantleWave(deck.Field());
        wave.Build(new MantleBeat(true,.25f,-1,true),Vector3.zero,false);
        Assert.Greater(wave.Vertices,0);
        float far=0;
        for(int i=0;i<wave.Vertices;i++)
        {
            var p=wave.Points[i];
            Assert.Less(Mathf.Abs(p.x),.018f);
            far=Mathf.Max(far,p.z);
        }
        Assert.AreEqual(EnemyAI.MantleRange,far,.001f);
    }

    [TestCase(0)]
    [TestCase(0x1555)]
    [TestCase(0x1b6d)]
    [TestCase(0x1fff)]
    public void AlternatingGatesStayWithinTheSingleMeshBudget(int gates)
    {
        var deck=new Deck {Gates=gates};
        var wave=new MantleWave(deck.Field());
        wave.Build(new MantleBeat(true,.85f,-1,false),deck.Origin+Vector3.up,true);
        Assert.LessOrEqual(wave.Indices,wave.Triangles.Length);
        Assert.AreEqual(gates==0,wave.GroundVertices==0);
    }

    [TestCase(960f)]
    [TestCase(1200f)]
    [TestCase(1600f)]
    [TestCase(2300f)]
    public void AlertAvoidsMarkersAndHoldsTheClearBandWhileAiming(float width)
    {
        int row=0;
        var markers=new[]{new Vector2(width*.5f,329),new Vector2(width*.5f,261)};
        Assert.AreEqual(306f,MantleAlert.Top(width,900,markers,0,34,ref row));
        Assert.AreEqual(238f,MantleAlert.Top(width,900,markers,1,34,ref row));
        Assert.AreEqual(238f,MantleAlert.Top(width,900,markers,0,34,ref row));
        Assert.AreEqual(170f,MantleAlert.Top(width,900,markers,2,34,ref row));
        markers[1].y=193;
        Assert.AreEqual(238f,MantleAlert.Top(width,900,markers,2,34,ref row));
        // If scaled down mid-cast, the old row must not jump into the header.
        Assert.AreEqual(156f,MantleAlert.Top(width,600,markers,0,34,ref row));
    }

    [TestCase(true)]
    [TestCase(false)]
    public void CloseWarningRetainsBothDepthMarksEvenWhenTheCrestHasGonePast(bool quiet)
    {
        var sector=new Deck().Field();
        var mesh=new MantleWave(sector);
        mesh.Build(new MantleBeat(true,.87f,-1,quiet),Vector3.zero,false);
        bool white=false,red=false;
        for(int i=0;i<mesh.GroundVertices;i+=4)
        {
            var p=mesh.Points[i];
            if(Mathf.Abs(p.x)>.08f)continue;
            var c=mesh.Colors[i];
            float r=new Vector2(p.x,p.z).magnitude;
            if(Mathf.Abs(r-.805f)<.002f && c.g>210 && c.a>110)white=true;
            if(Mathf.Abs(r-1.255f)<.002f && c.g<75 && c.a>110)red=true;
        }
        Assert.IsTrue(white && red);
    }
}
