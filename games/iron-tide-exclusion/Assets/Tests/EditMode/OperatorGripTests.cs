using NUnit.Framework;
using UnityEngine;

public sealed class OperatorGripTests
{
    private static readonly Quaternion Facing=Quaternion.Euler(0,37,0);
    private enum Action { Hip, Aim, Sprint, Inspect, Release, Extend, Insert }

    private static OperatorPose.Torso Stance(float pitch,float low,float lean,float stride,out Pose eye)
    {
        // Maximum unobstructed sweep from ShoulderLean.Place, including the drop.
        eye=new Pose(Facing*new Vector3(.435f*lean,1.62f-.65f*low-.087f*lean*lean,0),
            Facing*Quaternion.Euler(pitch,0,-7.7f*lean));
        float bend=Mathf.SmoothStep(0,1,Mathf.InverseLerp(12,82,pitch));
        var waist=Facing*new Vector3(.081f*lean+.019f*stride,
            .938f-.42f*low-.038f*lean*lean-.068f*stride,-.094f-.076f*low-.145f*bend);
        return new OperatorPose.Torso(waist,eye.position,Facing,pitch,stride);
    }

    [Test]
    public void HelmetCuffRemainsSeatedThroughStrideCrouchAndInspection()
    {
        foreach(float low in new[]{0f,.5f,1f})
        foreach(float stride in new[]{0f,1f})
        foreach(float lean in new[]{-1f,0f,1f})
        foreach(var gaze in new[]{Vector2.zero,new Vector2(-27,28),new Vector2(27,-21)})
        for(int pitch=-86;pitch<=86;pitch+=4)
        {
            var torso=Stance(pitch,low,lean,stride,out _);
            var head=OperatorPose.Helmet(torso.Collar,Facing,pitch,lean,gaze);
            var cuff=head.position+head.rotation*new Vector3(0,-.106f,.013f);
            Assert.That(Vector3.Distance(cuff,torso.Collar),Is.LessThan(.00001f));
            Assert.That(Vector3.Distance(torso.LeftShoulder,torso.RightShoulder),Is.EqualTo(.434f).Within(.00001f));
        }
    }

    private static float Sample(PrismRig rig,WeaponProfile spec,Action action)
    {
        var p=action==Action.Aim?spec.aimPosition:spec.hipPosition;
        var euler=Vector3.zero;
        float phase=action==Action.Release?.38f:action==Action.Extend?.52f:action==Action.Insert?.70f:0;
        if(phase>0)
        {
            p+=spec.reloadOffset;
            euler=spec.reloadEuler;
        }
        if(action==Action.Sprint)
        {
            p+=new Vector3(-.025f,-.036f,.026f);
            euler=new Vector3(9,-17,11);
        }
        var service=action==Action.Inspect?PrismInspection.At(spec.Heavy,.50f,false):default;
        rig.transform.SetLocalPositionAndRotation(p,Quaternion.Euler(euler));
        service.Apply(rig.transform);
        rig.SampleGrip(.56f,phase,phase>0,service);
        return phase;
    }

    private static void CheckCup(SkinnedMeshRenderer skin,Vector3 elbow,Vector3 wrist,Mesh baked)
    {
        Assert.That(skin.bones.Length,Is.EqualTo(17));
        skin.BakeMesh(baked);
        var axis=(elbow-wrist).normalized;
        float tip=float.NegativeInfinity;
        var frame=skin.transform.localToWorldMatrix;
        foreach(var vertex in baked.vertices)
            tip=Mathf.Max(tip,Vector3.Dot(frame.MultiplyPoint3x4(vertex)-elbow,axis));
        Assert.That(tip,Is.InRange(.037f,.049f),skin.name+" elbow overhang");
    }

    [TestCase("PrismV2")]
    [TestCase("Caldera")]
    [TestCase("Magnet")]
    public void WorldSleevesKeepBothHandsOnTheLiveMechanism(string id)
    {
        var spec=Resources.Load<WeaponProfile>("Station/"+id+"Spec");
        var eye=new GameObject("View reference").transform;
        var rig=new GameObject(id).AddComponent<PrismRig>();
        rig.transform.SetParent(eye,false);
        var body=new GameObject("F17").transform;
        var mesh=new Mesh();
        try
        {
            rig.OpenForProbe(spec);
            var cast=new OperatorBody.CastSet(body,rig);
            var host=body.GetChild(0);
            var skins=body.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            Assert.That(skins.Length,Is.EqualTo(2));
            var parts=body.GetComponentsInChildren<Transform>(true);
            Transform Find(Transform original)=>System.Array.Find(parts,t=>t.name==original.name);
            var wrists=new[]{Find(rig.LeftHand),Find(rig.RightHand)};
            var source=new[]{rig.LeftHand,rig.RightHand};
            var forearms=new[]{rig.LeftForearm,rig.RightForearm};
            var mag=Find(rig.Magazine);
            float minSpan=1f,maxLengthError=0,maxWristError=0,maxElbowStep=0;
            var previous=new Vector3[2];
            foreach(Action action in System.Enum.GetValues(typeof(Action)))
            foreach(float low in new[]{0f,1f})
            foreach(float lean in new[]{-1f,0,1f})
            for(int angle=-88;angle<=88;angle+=4)
            {
                int pitch=Mathf.Clamp(angle,-86,86);
                var torso=Stance(pitch,low,lean,action==Action.Sprint?1f:0f,out var view);
                eye.SetPositionAndRotation(view.position,view.rotation);
                float reload=Sample(rig,spec,action);
                var first=rig.LeftHand.position;
                var second=rig.RightHand.position;
                cast.Present(eye,Facing,pitch,low,lean);
                cast.FitShoulders(torso.LeftShoulder,torso.RightShoulder);
                for(int i=0;i<2;++i)
                {
                    var shoulder=i==0?torso.LeftShoulder:torso.RightShoulder;
                    var wrist=wrists[i];
                    var elbow=cast.Elbow(2*i-1,shoulder,Facing);
                    if(angle> -88)maxElbowStep=Mathf.Max(maxElbowStep,Vector3.Distance(elbow,previous[i]));
                    previous[i]=elbow;
                    var rest=Vector3.Distance(source[i].position,forearms[i].position);
                    minSpan=Mathf.Min(minSpan,Vector3.Distance(shoulder,wrist.position));
                    maxLengthError=Mathf.Max(maxLengthError,
                        Mathf.Abs(Vector3.Distance(shoulder,elbow)-OperatorPose.UpperArm),
                        Mathf.Abs(Vector3.Distance(wrist.position,elbow)-rest));
                    maxWristError=Mathf.Max(maxWristError,Vector3.Distance(
                        host.InverseTransformPoint(wrist.position),rig.transform.InverseTransformPoint(source[i].position)));
                    Assert.That(Quaternion.Angle(Quaternion.Inverse(host.rotation)*wrist.rotation,
                        Quaternion.Inverse(rig.transform.rotation)*source[i].rotation),Is.LessThan(.12f));
                    if(pitch==0 && lean==0 && low==0)
                    {
                        var sleeve=System.Array.Find(skins,s=>System.Array.IndexOf(s.bones,wrist)>=0);
                        CheckCup(sleeve,elbow,wrist.position,mesh);
                    }
                }
                Assert.That(first,Is.EqualTo(rig.LeftHand.position));
                Assert.That(second,Is.EqualTo(rig.RightHand.position));
                Assert.That(Vector3.Distance(host.InverseTransformPoint(mag.position),
                    rig.transform.InverseTransformPoint(rig.Magazine.position)),Is.LessThan(.0001f));
                var head=OperatorPose.Helmet(torso.Collar,Facing,pitch,lean,Vector2.zero);
                var look=OperatorPose.Attention(head.position,Facing,pitch,cast.Interest,rig.InspectionWeight,reload);
                if(reload==0 && action!=Action.Inspect) Assert.That(look,Is.EqualTo(Vector2.zero));
                else if(pitch==0 && lean==0 && low==0) Assert.That(look.y,Is.GreaterThan(2),action.ToString());
            }
            TestContext.WriteLine($"{id} min reach {minSpan:F5} m, max link error {maxLengthError:F6} m, max grip error {maxWristError:F6} m, elbow step {maxElbowStep:F5} m");
            Assert.That(maxElbowStep,Is.LessThan(.11f),"Elbow jumped during a four-degree pitch change");
            Assert.That(minSpan,Is.GreaterThan(.14f));
            Assert.That(maxWristError,Is.LessThan(.0001f));
            Assert.That(maxLengthError,Is.LessThan(.002f));
        }
        finally
        {
            rig.CloseForProbe();
            Object.DestroyImmediate(mesh);
            Object.DestroyImmediate(eye.gameObject);
            Object.DestroyImmediate(body.gameObject);
        }
    }

    [TestCase(false,false)]
    [TestCase(false,true)]
    [TestCase(true,false)]
    [TestCase(true,true)]
    public void RotorShowsItsFaceAndLevelsAtThePhysicalRelease(bool outside,bool reduced)
    {
        var eye=new Pose(new Vector3(-3,1.6f,7),Facing*Quaternion.Euler(13,0,-5));
        var launch=new Pose(eye.position+eye.rotation*Vector3.forward*.25f+Facing*Vector3.right*.13f-Vector3.up*.08f,Facing);
        OperatorGesture.Motion At(float age,bool released=false)=>
            OperatorGesture.RotorMotion(age,released,reduced,outside,eye,launch);
        if(!outside)
        {
            var entry=Quaternion.Inverse(eye.rotation)*(At(.095f).Grip-eye.position);
            Assert.That(entry.x,Is.GreaterThan(.255f),"Tip swept across the lowered receiver");
            Assert.That(entry.y,Is.LessThan(-.29f),"Ring appeared in front of the lens");
        }
        var raised=At(.175f);
        Assert.That(raised.Visible && raised.Weight>.999f && raised.Open==0f);
        foreach(float side in new[]{-1f,1f})
        {
            var lens=eye.position+(outside?OperatorCamera.Boom(eye.rotation,78,0,1.8f,side):Vector3.zero);
            var exposure=Vector3.Dot(raised.Rotation*Vector3.up,(lens-raised.Grip).normalized);
            Assert.That(exposure,Is.GreaterThan(.42f),"Ring seen edge-on");
        }
        var prev=At(0);
        for(int i=1;i<=156;i++)
        {
            var next=At(i*.005f);
            Assert.That(Vector3.Distance(next.Grip,prev.Grip),Is.LessThan(.03f));
            Assert.That(Quaternion.Angle(next.Rotation,prev.Rotation),Is.LessThan(8f));
            prev=next;
        }
        var last=At(TacticalKit.PodRelease-1f/60f);
        Assert.That(last.Visible);
        Assert.That(Vector3.Distance(last.Grip,launch.position),Is.LessThan(.0001f));
        Assert.That(Quaternion.Angle(last.Rotation,launch.rotation),Is.LessThan(.1f));
        Assert.That(At(TacticalKit.PodRelease).Visible,Is.False);
        Assert.That(At(.18f,true).Visible,Is.False);
        Assert.That(At(.4f,true).Open,Is.GreaterThan(.9f));
        Assert.That(At(TacticalKit.PodDuration,true).Weight,Is.LessThan(.0001f));
    }

    private static Vector3 ThrowShoulder(Vector3 eye,float pitch,float low,float lean,float age,bool reduced)
    {
        var shift=OperatorPose.Balance.Delivery(false,age,TacticalKit.PodRelease,TacticalKit.PodDuration)
            .Scaled((reduced?.42f:1f)*(1-.29f*low));
        float bend=Mathf.SmoothStep(0,1,Mathf.InverseLerp(12,82,pitch));
        var waist=Facing*(new Vector3(.081f*lean,.938f-.42f*low-.038f*lean*lean,
            -.094f-.076f*low-.145f*bend)+shift.Shift);
        return new OperatorPose.Torso(waist,eye,Facing,pitch,0,shift.Shoulders).RightShoulder;
    }

    [TestCase(false)]
    [TestCase(true)]
    public void RotorKeepsTheElbowOnOneSideOfASteepLean(bool reduced)
    {
        const float fore=.297914f; // Joint spacing measured on the field glove.
        float maxStep=0f,maxLengthError=0f;
        for(int pitch=-86;pitch<=86;pitch+=4)
        foreach(float low in new[]{0f,1f})
        foreach(float lean in new[]{-1f,0f,1f})
        {
            Stance(pitch,low,lean,0,out var eye);
            if(reduced)eye.rotation=Facing*Quaternion.Euler(pitch,0,0);
            var launch=new Pose(eye.position+eye.rotation*Vector3.forward*.25f+Facing*Vector3.right*.13f-Vector3.up*.08f,Facing);
            var previous=Vector3.zero;
            for(int i=9;i<=54;i++)
            {
                float age=i*.01f;
                var motion=OperatorGesture.RotorMotion(age,age>=TacticalKit.PodRelease,reduced,true,eye,launch);
                var shoulder=ThrowShoulder(eye.position,pitch,low,lean,age,reduced);
                var desired=motion.Grip-motion.Rotation*OperatorGesture.RotorOffset;
                var wrist=Vector3.MoveTowards(shoulder,desired,OperatorPose.UpperArm+fore-.008f);
                var pole=OperatorGesture.RotorBend(Facing,pitch,motion.Weight);
                var elbow=OperatorPose.Elbow(shoulder,wrist,fore,pole,1);
                if(i>9)maxStep=Mathf.Max(maxStep,Vector3.Distance(elbow,previous));
                maxLengthError=Mathf.Max(maxLengthError,
                    Mathf.Abs(Vector3.Distance(shoulder,elbow)-OperatorPose.UpperArm),
                    Mathf.Abs(Vector3.Distance(wrist,elbow)-fore));
                previous=elbow;
            }
        }
        TestContext.WriteLine($"R8 elbow 10 ms step {maxStep:F5} m, link error {maxLengthError:F6} m");
        Assert.That(maxLengthError,Is.LessThan(.0001f));
        Assert.That(maxStep,Is.LessThan(.125f),"Elbow crossed the pole during the throw");
    }

    [TestCase(0f,.17f,.28f)]
    [TestCase(.333333f,.18f,.27f)]
    [TestCase(0f,.24f,.37f)]
    public void RotorSlidesPastCrouchedCornersAndLowCeilings(float slope,float side,float front)
    {
        var fixture=new GameObject("R8 close cover").transform;
        var origin=new Vector3(183,212,-245);
        var planes=new[]{new Vector3(1,0,slope).normalized,Vector3.up,Vector3.forward};
        var room=new[]{side,.18f,front};
        var cover=new OperatorGesture.RotorCover();
        float worst=0,maxStep=0,maxElbow=0;
        try
        {
            for(int i=0;i<planes.Length;i++)
            {
                var panel=new GameObject("Tight surface"){layer=RuntimeNavMeshBuilder.GeometryLayer};
                panel.transform.SetParent(fixture,false);
                panel.transform.SetPositionAndRotation(origin+Facing*planes[i]*(room[i]+.05f),
                    Facing*Quaternion.FromToRotation(Vector3.forward,planes[i]));
                panel.AddComponent<BoxCollider>().size=new Vector3(3,3,.1f);
            }
            Physics.SyncTransforms();
            foreach(float pitch in new[]{-86f,-42f,0f,26f,86f})
            foreach(bool reduced in new[]{false,true})
            foreach(float low in new[]{0f,1f})
            {
                Stance(pitch,low,1,0,out var eye);
                if(reduced)eye.rotation=Facing*Quaternion.Euler(pitch,0,0);
                var target=eye.rotation*Vector3.forward*.25f+Facing*Vector3.right*.13f-Vector3.up*.08f;
                bool open=true;
                for(int i=0;i<planes.Length;i++)
                    if(Vector3.Dot(target,Facing*planes[i])+ReturnRotor.Radius>=room[i])open=false;
                var launch=new Pose(eye.position+(open?target:Facing*new Vector3(.19f,-.20f,.302f)),Facing);
                var previous=Vector3.zero;
                var prevElbow=Vector3.zero;
                for(int j=9;j<=54;j++)
                {
                    float age=j*.01f;
                    var motion=OperatorGesture.RotorMotion(age,age>=TacticalKit.PodRelease,reduced,true,eye,launch);
                    var next=cover.Fit(origin,Facing,origin+(motion.Grip-eye.position),
                        origin+(launch.position-eye.position),age)-origin;
                    var shoulder=ThrowShoulder(eye.position,pitch,low,1,age,reduced);
                    const float fore=.297914f;
                    var offset=motion.Rotation*OperatorGesture.RotorOffset;
                    var wrist=Vector3.MoveTowards(shoulder,eye.position+next-offset,OperatorPose.UpperArm+fore-.008f);
                    var elbow=OperatorPose.Elbow(shoulder,wrist,fore,OperatorGesture.RotorBend(Facing,pitch,motion.Weight),1);
                    var actual=wrist+offset-eye.position;
                    if(j>9)
                    {
                        maxStep=Mathf.Max(maxStep,Vector3.Distance(previous,actual));
                        maxElbow=Mathf.Max(maxElbow,Vector3.Distance(prevElbow,elbow));
                    }
                    if(j==31 && open)Assert.That(Vector3.Distance(actual,target),Is.LessThan(.0002f));
                    if(motion.Visible)
                        for(int i=0;i<planes.Length;i++)worst=Mathf.Max(worst,
                            Vector3.Dot(actual,Facing*planes[i])+ReturnRotor.Radius-room[i]);
                    previous=actual;
                    prevElbow=elbow;
                }
            }
            TestContext.WriteLine($"R8 rim overlap {worst:F6} m, 10 ms palm step {maxStep:F5} m, elbow step {maxElbow:F5} m");
            Assert.That(worst,Is.LessThan(.001f));
            Assert.That(maxStep,Is.LessThan(.08f));
            Assert.That(maxElbow,Is.LessThan(.12f));
        }
        finally
        {
            Object.DestroyImmediate(fixture.gameObject);
            Physics.SyncTransforms();
        }
    }

    private static void CheckRotorPads(Transform root,Transform wrist,Quaternion mount,Mesh baked)
    {
        var skins=root.GetComponentsInChildren<SkinnedMeshRenderer>(true);
        var skin=System.Array.Find(skins,s=>System.Array.IndexOf(s.bones,wrist)>=0);
        Assert.That(skin,Is.Not.Null);
        skin.BakeMesh(baked);
        var inverse=Quaternion.Inverse(wrist.rotation*mount);
        // The thumb pinches from above the near notch. The four pads
        // reach the underside of the grip, bearing and lower-left lobe.
        var contact=new[]{new Vector3(.020f,.012f,-.035f),new Vector3(0,-.0135f,.026f),
            new Vector3(-.026f,-.0135f,.007f),new Vector3(-.037f,-.0147f,-.008f),
            new Vector3(-.056f,-.012f,-.026f)};
        var nearest=new[]{1f,1f,1f,1f,1f};
        float hub=1f;
        foreach(var vertex in baked.vertices)
        {
            var p=inverse*(skin.transform.TransformPoint(vertex)-wrist.position)-OperatorGesture.RotorOffset;
            for(int i=0;i<contact.Length;i++)nearest[i]=Mathf.Min(nearest[i],Vector3.Distance(p,contact[i]));
            float radial=p.x*p.x+p.z*p.z;
            if(radial>.025f*.025f && radial<.042f*.042f)hub=Mathf.Min(hub,Mathf.Abs(p.y));
        }
        Assert.That(hub,Is.GreaterThan(.010f),"Finger inside hub");
        foreach(float distance in nearest)Assert.That(distance,Is.LessThan(.005f),skin.name+" rotor contact");
    }

    [TestCase("PrismV2")]
    [TestCase("Caldera")]
    [TestCase("Magnet")]
    public void RotorTransfersBothGlovesAndRestoresEveryJoint(string id)
    {
        var spec=Resources.Load<WeaponProfile>("Station/"+id+"Spec");
        var torso=Stance(0,0,0,0,out var view);
        var eye=new GameObject("Rotor eye").transform;
        eye.SetPositionAndRotation(view.position,view.rotation);
        var rig=new GameObject(id).AddComponent<PrismRig>();
        rig.transform.SetParent(eye,false);
        var body=new GameObject("Rotor operator").transform;
        var baked=new Mesh();
        try
        {
            rig.OpenForProbe(spec);
            var hand=new OperatorGesture.Hand(rig);
            var cast=new OperatorBody.CastSet(body,rig);
            var wrist=cast.Socket(rig.RightHand);
            var fore=cast.Socket(rig.RightForearm);
            var bones=rig.RightForearm.GetComponentsInChildren<Transform>(true);
            Assert.That(bones.Length,Is.GreaterThanOrEqualTo(17));
            var launch=new Pose(view.position+Facing*new Vector3(.13f,-.08f,.25f),Facing);
            foreach(bool outside in new[]{false,true})
            foreach(float age in new[]{.175f,.31f})
            {
                rig.transform.SetLocalPositionAndRotation(spec.hipPosition,Quaternion.identity);
                rig.SampleGrip(.041f,0,false,default);
                var before=System.Array.ConvertAll(bones,b=>new Pose(b.localPosition,b.localRotation));
                var motion=OperatorGesture.RotorMotion(age,false,false,outside,view,launch);
                var left=rig.LeftHand.position;
                hand.Carry(motion,eye);
                Assert.That(left,Is.EqualTo(rig.LeftHand.position));
                var joint=rig.RightHand;
                if(outside)
                {
                    cast.Present(eye,Facing,0,0,0);
                    cast.FitShoulders(torso.LeftShoulder,torso.RightShoulder);
                    OperatorGesture.FitRotor(wrist,fore,torso.RightShoulder,hand.RotorSeat,motion);
                    cast.Elbow(1,torso.RightShoulder,Facing);
                    joint=wrist;
                }
                var angle=joint.rotation*hand.RotorSeat;
                var centre=joint.position+angle*OperatorGesture.RotorOffset;
                Assert.That(Vector3.Distance(centre,motion.Grip),Is.LessThan(.0002f));
                Assert.That(Quaternion.Angle(angle,motion.Rotation),Is.LessThan(.12f));
                CheckRotorPads(outside?body:rig.transform,joint,hand.RotorSeat,baked);
                hand.Restore();
                for(int i=0;i<bones.Length;i++)
                {
                    Assert.That(Vector3.Distance(bones[i].localPosition,before[i].position),Is.LessThan(.00001f));
                    Assert.That(Quaternion.Angle(bones[i].localRotation,before[i].rotation),Is.LessThan(.12f));
                }
            }
        }
        finally
        {
            rig.CloseForProbe();
            Object.DestroyImmediate(baked);
            Object.DestroyImmediate(body.gameObject);
            Object.DestroyImmediate(eye.gameObject);
        }
    }
}
