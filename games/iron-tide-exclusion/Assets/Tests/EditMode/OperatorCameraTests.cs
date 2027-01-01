using NUnit.Framework;
using UnityEngine;

public sealed class OperatorCameraTests
{
    // Physics tests live outside all playable spaces, on the real cover mask.
    private static readonly Vector3 Origin=new Vector3(1153,421,2317);
    [TestCase(OperatorAction.Primary,2,3,0)]
    [TestCase(OperatorAction.Secondary,0,3,1)]
    [TestCase(OperatorAction.Magnetic,0,3,2)]
    [TestCase(OperatorAction.ChangeWeapon,2,3,0)]
    [TestCase(OperatorAction.Magnetic,1,2,1)]
    [TestCase(OperatorAction.Magnetic|OperatorAction.ChangeWeapon,0,3,2)]
    [TestCase(OperatorAction.ToggleView,1,3,1)]
    [TestCase(OperatorAction.SwapShoulder|OperatorAction.Aim,2,3,2)]
    public void DirectSlotKeysTakePriorityAndRespectAvailableEquipment(OperatorAction action,int current,int count,int desired)
    {
        var frame=new OperatorInput(Vector2.zero,Vector2.zero,action);
        Assert.That(WeaponSystem.RequestedSlot(frame,current,count),Is.EqualTo(desired));
    }

    private static BoxCollider Box(Vector3 offset,Vector3 size)
    {
        var go=new GameObject("Camera fixture"){layer=RuntimeNavMeshBuilder.GeometryLayer};
        go.transform.position=Origin+offset;
        var box=go.AddComponent<BoxCollider>();
        box.size=size;
        Physics.SyncTransforms();
        return box;
    }

    [TestCase(56f,1.33333f)]
    [TestCase(66.3f,1.77777f)]
    [TestCase(79f,2.39f)]
    public void HipCameraFramesHelmetAndBothFeetAcrossHorizontalFormats(float fov,float aspect)
    {
        var boom=OperatorCamera.Boom(Quaternion.identity,fov,0,1.62f);
        foreach(float z in new[]{-.17f,0,.18f})
        foreach(float y in new[]{-1.70f,.21f})
        foreach(float x in new[]{-.34f,.34f})
        {
            float vertical=(z-boom.z)*Mathf.Tan(fov*Mathf.Deg2Rad*.5f);
            float height=.5f+(y-boom.y)/(2*vertical);
            float width=.5f+(x-boom.x)/(2*vertical*aspect);
            Assert.That(height,Is.InRange(.017f,.969f));
            Assert.That(width,Is.InRange(.16f,.54f));
        }
        Assert.That(OperatorCamera.Boom(Quaternion.identity,45,1,1.62f).magnitude,Is.LessThan(boom.magnitude));
        float half=.045f*Mathf.Tan(fov*Mathf.Deg2Rad*.5f);
        var corner=new Vector3(half*aspect,half,.045f);
        Assert.That(OperatorCamera.NearRadius(.045f,fov,aspect),Is.GreaterThan(corner.magnitude));
    }

    [TestCase(0f,0f,0f)]
    [TestCase(0f,1f,0f)]
    [TestCase(32f,.65f,-1.8f)]
    [TestCase(-73f,.1f,1.8f)]
    public void BothSidesKeepTheSameHeightAndReachInCameraSpace(float pitch,float aim,float roll)
    {
        var look=Quaternion.Euler(pitch,43f,roll);
        Vector3 Local(float side)=>Quaternion.Inverse(look)*OperatorCamera.Boom(look,65f,aim,1.3f,side);
        var right=Local(1);
        var left=Local(-1);
        Assert.That(right.x,Is.EqualTo(Mathf.Lerp(.6f,.47f,aim)).Within(.0001f));
        Assert.That(left.x,Is.EqualTo(-right.x).Within(.0001f));
        Assert.That(left.y,Is.EqualTo(right.y).Within(.0001f));
        Assert.That(left.z,Is.EqualTo(right.z).Within(.0001f));
        Assert.That(Local(0f).x,Is.EqualTo(0f).Within(.0001f));
    }

    [TestCase(30)]
    [TestCase(60)]
    [TestCase(120)]
    public void SideTravelIsTimeBasedReversibleAndCanBeInstant(int hz)
    {
        float side=1;
        for(int i=0;i<Mathf.CeilToInt(.18f*hz);i++)
        {
            float next=OperatorCamera.AdvanceSide(side,true,false,1f/hz);
            Assert.That(next,Is.InRange(-1f,side));
            side=next;
        }
        Assert.That(side,Is.EqualTo(-1f));
        Assert.That(OperatorCamera.AdvanceSide(side,false,false,0),Is.EqualTo(-1f));
        var partial=OperatorCamera.AdvanceSide(side,false,false,.09f);
        Assert.That(partial,Is.EqualTo(0f).Within(.001f));
        Assert.That(OperatorCamera.AdvanceSide(partial,true,false,.03f),Is.LessThan(partial));
        Assert.That(OperatorCamera.AdvanceSide(-1f,false,true,1f/hz),Is.EqualTo(1f));
    }

    [TestCase(24)]
    [TestCase(30)]
    [TestCase(60)]
    [TestCase(144)]
    public void BriefClearancesDoNotOscillateBetweenViewModels(int hz)
    {
        float dt=1f/hz;
        float wait=OperatorCamera.Settle(0,false,dt);
        for(int burst=0;burst<8;burst++)
        {
            for(int i=0;i<hz/8;i++)
            {
                wait=OperatorCamera.Settle(wait,true,dt);
                Assert.That(wait,Is.GreaterThan(0));
            }
            wait=OperatorCamera.Settle(wait,false,dt);
        }
        Assert.That(OperatorCamera.Settle(wait,true,0),Is.EqualTo(wait));
        Assert.That(OperatorCamera.Settle(wait,true,1),Is.GreaterThan(.1f));
        int n=0;
        while(wait>0 && n++<hz)wait=OperatorCamera.Settle(wait,true,dt);
        Assert.That(n*dt,Is.InRange(.1749f,.1751f+dt));
    }

    [TestCase(-1f)]
    [TestCase(1f)]
    public void HigherShoulderClearsAnElbowRailAndStillStopsAtRearWall(float sign)
    {
        var normal=OperatorCamera.Boom(Quaternion.identity,66,0,1.62f,sign);
        var high=OperatorCamera.TuckedArm(Quaternion.identity,sign,0);
        Assert.That(high.x*sign,Is.GreaterThan(.2f));
        Assert.That(high.z,Is.LessThan(-.8f));
        var rail=Box(new Vector3(0,-.18f,-.55f),new Vector3(3,.17f,.07f));
        try
        {
            float Reach(Vector3 arm)=>OperatorCamera.SafeReach(Origin,arm,Vector3.forward,.12f);
            Assert.That(Reach(normal),Is.LessThan(.52f));
            Assert.That(Reach(high),Is.EqualTo(high.magnitude).Within(.001f));
            rail.size=new Vector3(3,3,.07f);
            Physics.SyncTransforms();
            Assert.That(Reach(high),Is.LessThan(.52f));
        }
        finally{Object.DestroyImmediate(rail.gameObject);}
    }

    [Test]
    public void CrossingBetweenClearShouldersChecksThinPostsInBothDirections()
    {
        var left=OperatorCamera.Boom(Quaternion.identity,66,0,1.62f,-1f);
        var right=OperatorCamera.Boom(Quaternion.identity,66,0,1.62f);
        var post=Box((left+right)*.5f,new Vector3(.02f,2f,.13f));
        try
        {
            foreach(var offset in new[]{left,right})
                Assert.That(OperatorCamera.ClearDistance(Origin,offset,.12f),Is.EqualTo(offset.magnitude).Within(.001f));
            Assert.That(OperatorCamera.CanCross(Origin+left,Origin+right,.12f),Is.False);
            Assert.That(OperatorCamera.CanCross(Origin+right,Origin+left,.12f),Is.False);
            post.isTrigger=true;
            Physics.SyncTransforms();
            Assert.That(OperatorCamera.CanCross(Origin+right,Origin+left,.12f),Is.True);
        }
        finally{Object.DestroyImmediate(post.gameObject);}
    }

    [TestCase(-1f)]
    [TestCase(1f)]
    public void AimedSwapKeepsAnExposedPointButDoesNotFollowTheTarget(float start)
    {
        var offset=OperatorCamera.Boom(Quaternion.identity,46f,1,1.62f,start);
        var target=Box(offset+Vector3.forward*10,Vector3.one*.32f);
        try
        {
            var ray=new Ray(Origin+offset,Vector3.forward);
            var mark=OperatorCamera.ReadMark(Origin,Quaternion.identity,ray,20);
            Assert.That(mark.z,Is.GreaterThan(8));
            Assert.That(OperatorCamera.ReadMark(Origin,Quaternion.identity,ray,8),Is.EqualTo(Vector3.zero));
            Assert.That(OperatorCamera.ShoulderAim(mark,offset,0),Is.EqualTo(Quaternion.identity));
            for(int i=0;i<=12;i++)
            {
                var arm=OperatorCamera.Boom(Quaternion.identity,46f,1,1.62f,Mathf.Lerp(start,-start,i/12f));
                var axis=OperatorCamera.ShoulderAim(mark,arm,1)*Vector3.forward;
                var lens=new Ray(Origin+arm,axis);
                var physical=OperatorCamera.Converge(Origin,lens,20);
                Assert.That(ShotTrace.Cast(lens,20,out var seen) && seen.collider==target);
                Assert.That(ShotTrace.Cast(physical,20,out var hit) && hit.collider==target);
                Assert.That(Vector3.Distance(hit.point,Origin+mark),Is.LessThan(.002f));
            }
            target.transform.position+=Vector3.right*2f;
            Physics.SyncTransforms();
            Assert.That(OperatorCamera.ReadMark(Origin,Quaternion.identity,ray,20),Is.EqualTo(Vector3.zero));
            var other=OperatorCamera.Boom(Quaternion.identity,46f,1,1.62f,-start);
            var after=new Ray(Origin+other,OperatorCamera.ShoulderAim(mark,other,1)*Vector3.forward);
            Assert.That(ShotTrace.Cast(after,20,out _),Is.False,"a target moved away from its sampled position");
        }
        finally{Object.DestroyImmediate(target.gameObject);}
    }

    [TestCase(-1f)]
    [TestCase(1f)]
    public void NeitherSideCanKeepOrShootAnAimPointBeyondEyeCover(float side)
    {
        var offset=OperatorCamera.Boom(Quaternion.identity,46f,1,1.62f,side);
        var target=Box(offset+Vector3.forward*10,Vector3.one*.28f);
        var cover=Box(Vector3.forward*.72f,new Vector3(.27f,1f,.025f));
        try
        {
            var lens=new Ray(Origin+offset,Vector3.forward);
            Assert.That(ShotTrace.Cast(lens,20,out var seen) && seen.collider==target);
            Assert.That(OperatorCamera.ReadMark(Origin,Quaternion.identity,lens,20),Is.EqualTo(Vector3.zero));
            var eye=OperatorCamera.Converge(Origin,lens,20);
            var nozzle=Origin+new Vector3(.19f,-.1f,.45f);
            Assert.That(OperatorCamera.BoreTrace(eye,20,nozzle,out var hit) && hit.collider==cover);
            Assert.That(ShotTrace.Cast(OperatorCamera.FromBore(eye,20,nozzle),20,out hit) && hit.collider==cover);
        }
        finally
        {
            Object.DestroyImmediate(target.gameObject);
            Object.DestroyImmediate(cover.gameObject);
        }
    }

    [TestCase(1.97f)]
    [TestCase(2.06f)]
    [TestCase(2.18f)]
    [TestCase(2.27f)]
    public void StandingHipLensPreservesTheTrailingHeelOnAShortenedBoom(float length)
    {
        const float fov=78f*.85f;
        var boom=OperatorCamera.Boom(Quaternion.identity,fov,0f,1.62f);
        var camera=boom*(length/-boom.z);
        var heel=new Vector3(.14f,-1.70f,-.173f);
        float drop=OperatorCamera.HeelDrop(camera,heel,fov,0,0);
        float half=(heel.z-camera.z)*Mathf.Tan(fov*Mathf.Deg2Rad*.5f);
        float margin=.5f+(heel.y-camera.y+drop)/(2*half);
        Assert.That(margin,Is.InRange(.048f,.052f));
        Assert.That(OperatorCamera.HeelDrop(camera,heel,fov,1,0),Is.Zero);
        Assert.That(OperatorCamera.HeelDrop(camera,heel,fov,0,41),Is.Zero);
        Assert.That(OperatorCamera.HeelDrop(camera*.4f,heel,fov,0,0),Is.Zero);
    }

    [Test]
    public void ViewingArmStopsBeforeThinCollisionAndIgnoresTriggers()
    {
        var wall=Box(Vector3.back,new Vector3(3,3,.02f));
        try
        {
            var delta=Vector3.back*2.8f;
            float d=OperatorCamera.ClearDistance(Origin,delta,.15f);
            Assert.That(d,Is.InRange(.80f,.83f));
            Assert.That(Physics.CheckSphere(Origin+Vector3.back*d,.15f,
                RuntimeNavMeshBuilder.GeometryMask,QueryTriggerInteraction.Ignore),Is.False);
            wall.isTrigger=true;
            Physics.SyncTransforms();
            Assert.That(OperatorCamera.ClearDistance(Origin,delta,.15f),Is.EqualTo(2.8f).Within(.001f));
            wall.isTrigger=false;
            wall.transform.position=Origin;
            Physics.SyncTransforms();
            Assert.That(OperatorCamera.ClearDistance(Origin,delta,.15f),Is.Zero);
        }
        finally{Object.DestroyImmediate(wall.gameObject);}
    }

    [Test]
    public void CentreOfShoulderLensMovesPastACornerThatMissesTheBoom()
    {
        var boom=new Vector3(.61f,-.42f,-2.38f);
        var corner=Box(new Vector3(boom.x,boom.y,-.96f),new Vector3(.09f,.42f,.03f));
        try
        {
            float length=OperatorCamera.ClearDistance(Origin,boom,.12f);
            Assert.That(length,Is.EqualTo(boom.magnitude).Within(.001f));
            float corrected=OperatorCamera.ClearCentre(Origin,boom.normalized,Vector3.forward,length,.12f);
            var point=Origin+boom.normalized*corrected;
            Assert.That(corrected,Is.InRange(.78f,1f));
            Assert.That(Physics.Raycast(point,Vector3.forward,Origin.z-point.z,
                RuntimeNavMeshBuilder.GeometryMask,QueryTriggerInteraction.Ignore),Is.False);
            corner.isTrigger=true;
            Physics.SyncTransforms();
            Assert.That(OperatorCamera.ClearCentre(Origin,boom.normalized,Vector3.forward,length,.12f),Is.EqualTo(length));
        }
        finally{Object.DestroyImmediate(corner.gameObject);}
    }

    [Test]
    public void ParallaxConvergesAtTheReticleWithoutChangingThePhysicalEye()
    {
        var target=Box(new Vector3(.6f,0,8),new Vector3(.3f,.3f,.2f));
        try
        {
            var sight=new Ray(Origin+new Vector3(.6f,0,-2.5f),Vector3.forward);
            Ray actual=OperatorCamera.Converge(Origin,sight,10);
            Assert.That(actual.origin,Is.EqualTo(Origin));
            Assert.That(ShotTrace.Cast(actual,10,out var touch),Is.True);
            Assert.That(touch.collider,Is.EqualTo(target));
            Assert.That(touch.point.x-Origin.x,Is.EqualTo(.6f).Within(.002f));
            Assert.That(OperatorCamera.BoreTrace(actual,10,Origin+new Vector3(.18f,-.1f,.6f),out touch),Is.True);
            Assert.That(touch.collider,Is.EqualTo(target));
        }
        finally{Object.DestroyImmediate(target.gameObject);}
    }

    [Test]
    public void ShoulderPeekCannotShootThroughEyeOrMuzzleCover()
    {
        var eye=new Ray(Origin,Vector3.forward);
        var target=Box(Vector3.forward*8,Vector3.one);
        var muzzle=Origin+new Vector3(.4f,0,.8f);
        var wall=Box(new Vector3(.2f,0,.4f),new Vector3(.11f,1,.012f));
        try
        {
            Assert.That(OperatorCamera.BoreTrace(eye,15,muzzle,out var hit),Is.True);
            Assert.That(hit.collider,Is.EqualTo(wall),"barrel protrudes through cover");
            var beam=OperatorCamera.FromBore(eye,15,muzzle);
            Assert.That(ShotTrace.Cast(beam,15,out hit) && hit.collider==wall,Is.True);
            wall.transform.position=Origin+new Vector3(.36f,0,1.41f);
            Physics.SyncTransforms();
            Assert.That(OperatorCamera.BoreTrace(eye,15,muzzle,out hit),Is.True);
            Assert.That(hit.collider,Is.EqualTo(wall),"cover ahead of the muzzle");
            wall.transform.position=Origin+Vector3.forward*2;
            Physics.SyncTransforms();
            Assert.That(OperatorCamera.BoreTrace(eye,15,muzzle,out hit),Is.True);
            Assert.That(hit.collider,Is.EqualTo(wall),"eye has no sight line");
            Assert.That(OperatorCamera.BoreTrace(eye,1,muzzle,out _),Is.False,"no extra reach");
        }
        finally
        {
            Object.DestroyImmediate(target.gameObject);
            Object.DestroyImmediate(wall.gameObject);
        }
    }

    [TestCase(true)]
    [TestCase(false)]
    public void ToolGripReleasesOnTheGameplayBeat(bool reducedMotion)
    {
        var hit=OperatorGesture.Evaluate(TacticalAction.Knife,TacticalKit.KnifeStrike,true,reducedMotion);
        Assert.That(hit.Weight,Is.EqualTo(1));
        Assert.That(hit.Visible,Is.True);
        Assert.That(hit.Grip.z,Is.GreaterThan(.4f));
        var drawn=OperatorGesture.Evaluate(TacticalAction.Throw,TacticalKit.PodRelease-.001f,false,reducedMotion);
        Assert.That(drawn.Visible,Is.True);
        var release=OperatorGesture.Evaluate(TacticalAction.Throw,TacticalKit.PodRelease,true,reducedMotion);
        Assert.That(release.Visible,Is.False);
        Assert.That(Vector3.Distance(release.Grip,new Vector3(.13f,-.08f,.25f)),Is.LessThan(.0001f));
        Assert.That(drawn.Open,Is.Zero);
        Assert.That(release.Open,Is.Zero);
        var spread=OperatorGesture.Evaluate(TacticalAction.Throw,TacticalKit.PodRelease+.07f,true,reducedMotion);
        Assert.That(spread.Open,Is.GreaterThan(.99f));
        foreach(var action in new[]{TacticalAction.Knife,TacticalAction.Throw})
        {
            float duration=action==TacticalAction.Throw?TacticalKit.PodDuration:TacticalKit.KnifeDuration;
            var prev=OperatorGesture.Evaluate(action,0,false,reducedMotion);
            Assert.That(prev.Weight,Is.Zero);
            for(int i=1;i<=128;i++)
            {
                var next=OperatorGesture.Evaluate(action,i*duration/128,false,reducedMotion);
                Assert.That(Vector3.Distance(next.Grip,prev.Grip),Is.LessThan(.037f));
                Assert.That(Quaternion.Angle(next.Rotation,prev.Rotation),Is.LessThan(8f));
                prev=next;
            }
            Assert.That(prev.Visible,Is.False);
            Assert.That(prev.Weight,Is.LessThan(.0001f));
        }
    }
}
