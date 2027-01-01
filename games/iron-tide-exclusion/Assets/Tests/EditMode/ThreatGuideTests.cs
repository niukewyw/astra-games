using NUnit.Framework;
using UnityEngine;
using Object=UnityEngine.Object;

public sealed class ThreatGuideTests
{
    [Test]
    public void EachGuideEntryUsesTheLiveVisualAndProvidesAnAction()
    {
        var catalog=ThreatSpecimen.Guide;
        CollectionAssert.AreEqual(new[]{"Cinder","Scout","Ram","Mender","Guardian","Mortar","PatrolHead","Hoist","Mantle"},
            System.Array.ConvertAll(catalog,card=>card.Id.ToString()));
        Assert.That(catalog.Length,Is.EqualTo(System.Enum.GetNames(typeof(ThreatSpecimen.Kind)).Length));
        var seen=new System.Collections.Generic.HashSet<ThreatSpecimen.Kind>();
        foreach(var unit in catalog)
        {
            Assert.That(seen.Add(unit.Id),Is.True);
            Assert.That(Resources.Load<GameObject>("Station/"+unit.Asset),Is.Not.Null);
            if(unit.Role!=DroneRole.Patrol)Assert.That(Resources.Load<GameObject>("Station/Drone"+unit.Role),Is.Not.Null);
            Assert.That(unit.Labels.Length,Is.EqualTo(3));
            Assert.That(unit.Details.Length,Is.EqualTo(3));
            foreach(string message in unit.Details)
            {
                Assert.That(message.Length,Is.InRange(12,48));
                Assert.That(message,Does.Not.Contain("按 Q"));
            }
        }
        Assert.That(ThreatSpecimen.Cycle(0,-1),Is.EqualTo(catalog.Length-1));
        Assert.That(ThreatSpecimen.Cycle(catalog.Length-1,1),Is.Zero);
    }

    [TestCase(0)]
    [TestCase(1)]
    [TestCase(2)]
    [TestCase(3)]
    [TestCase(4)]
    [TestCase(5)]
    [TestCase(6)]
    [TestCase(7)]
    [TestCase(8)]
    public void FieldGuideCanPauseOnTheWarningWithoutCreatingCombatState(int index)
    {
        var origin=new GameObject("Display");
        origin.transform.position=new Vector3(103,48,-62);
        try
        {
            using var preview=new ThreatSpecimen(origin.transform,index);
            Assert.That(preview.Body.GetComponentsInChildren<Collider>(true),Is.Empty);
            Assert.That(preview.Body.GetComponentsInChildren<EnemyAI>(true),Is.Empty);
            Assert.That(preview.Body.GetComponentsInChildren<Camera>(true),Is.Empty);
            Assert.That(preview.Body.GetComponentsInChildren<Renderer>().Length,Is.Positive);
            Assert.That(preview.Shape.min.y,Is.GreaterThanOrEqualTo(-.0001f));
            Assert.That(preview.Rim,Is.GreaterThanOrEqualTo(preview.Shape.extents.x));
            preview.Choose(1);
            var p=preview.Progress;
            preview.Advance(.1f,true);
            Assert.That(preview.Progress,Is.EqualTo(p));
            Assert.That(p,Is.GreaterThan(.7f));
            // The preset opens during the first tell. It must finish and
            // release before the next preview starts, even at 24 Hz.
            for(int n=0;n<25;n++)preview.Advance(1f/24,false);
            Assert.That(preview.Progress,Is.Zero);
            for(int n=0;n<46;n++)preview.Advance(1f/24,false);
            Assert.That(preview.Progress,Is.GreaterThan(.43f));
            if(preview.Info.Id==ThreatSpecimen.Kind.PatrolHead)
                Assert.That(preview.Body.GetComponent<R04Pose>().ConeActive,Is.False);
            preview.Choose(2);
            Assert.That(preview.OpenCore,Is.EqualTo(preview.Info.Id==ThreatSpecimen.Kind.Hoist));
            preview.Choose(0);
            Assert.That(preview.OpenCore,Is.False);
            Assert.That(preview.HalfHeight(1.33f,0),Is.GreaterThan(preview.HalfHeight(1.33f,1)));
        }
        finally{Object.DestroyImmediate(origin);}
    }

    [Test]
    public void MantleShowsTheCombatSkinAboveTheStandWithTwoLiveFocalPoints()
    {
        var origin=new GameObject("Mantle guide");
        var mesh=new Mesh();
        try
        {
            origin.transform.SetPositionAndRotation(new Vector3(112,43,68),Quaternion.Euler(0,43,0));
            using var subject=new ThreatSpecimen(origin.transform,8);
            var asset=Resources.Load<GameObject>("Station/Mantle");
            var rig=subject.Body.GetComponentInChildren<MantleRig>(true);
            Assert.That(rig.Bound && !rig.enabled,Is.True);
            Assert.That(subject.Body.GetComponentsInChildren<MonoBehaviour>(true),Has.Length.EqualTo(1));
            Assert.That(subject.Body.GetComponentsInChildren<AudioSource>(true),Is.Empty);
            Assert.That(subject.Body.GetComponentsInChildren<Rigidbody>(true),Is.Empty);
            var parts=subject.Body.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            Assert.That(parts,Has.Length.EqualTo(1));
            var skin=parts[0];
            Assert.That(skin.sharedMesh,Is.SameAs(asset.GetComponentInChildren<SkinnedMeshRenderer>().sharedMesh));
            foreach(var bone in skin.bones)Assert.That(bone.IsChildOf(subject.Body),Is.True);
            foreach(var node in subject.Body.GetComponentsInChildren<Transform>(true))
                Assert.That(node.gameObject.layer,Is.EqualTo(TacticalStage.Layer));
            Assert.That(subject.Info.Title,Is.EqualTo("盾鳐"));
            Assert.That(subject.Info.Details[0],Does.Contain("脉冲").And.Contain("开甲"));
            Assert.That(subject.Info.Details[1],Does.Contain("锁定").And.Contain("横移").And.Contain("电弧"));
            Assert.That(subject.Info.Details[2],Does.Contain("粉眼").And.Contain("尾鳍").And.Contain("R8"));
            Vector3 Local(Transform part)=>origin.transform.InverseTransformPoint(part.position);
            Vector3 initial=Local(rig.Left);
            float motion=0;
            for(int id=0;id<3;id++)
            {
                subject.Choose(id);
                for(int frame=0;frame<64;frame++)
                {
                    subject.Advance(.05f,false);
                    motion=Mathf.Max(motion,Vector3.Distance(initial,Local(rig.Left)));
                    if(id!=0)Assert.That(Vector3.Distance(subject.Focus(),Local(id==1?rig.Orb:rig.Fan)),Is.LessThan(.0001f));
                    if(id!=1 || frame%8!=0)continue;
                    skin.BakeMesh(mesh);
                    var toStand=origin.transform.worldToLocalMatrix*skin.localToWorldMatrix;
                    var posed=new Bounds(Local(rig.Center),Vector3.zero);
                    foreach(var vertex in mesh.vertices)posed.Encapsulate(toStand.MultiplyPoint3x4(vertex));
                    Assert.That(posed.size.x,Is.GreaterThan(1f));
                    Assert.That(posed.min.y,Is.GreaterThan(.08f));
                    var envelope=subject.Shape;
                    envelope.Expand(.05f);
                    Assert.That(envelope.Contains(posed.min) && envelope.Contains(posed.max),Is.True,
                        "Wing or tail outside guide framing, sample "+frame+" "+posed);
                }
            }
            Assert.That(motion,Is.GreaterThan(.005f));
        }
        finally{Object.DestroyImmediate(mesh);Object.DestroyImmediate(origin);}
    }

    [Test]
    public void MantleOverviewFitsTheWingsAndTheNeutralCameraKeepsMillimetreRegistration()
    {
        bool reduced=GameSettings.Current.reducedMotion;
        var priorSun=RenderSettings.sun;
        float range=QualitySettings.shadowDistance;
        try
        {
            GameSettings.Current.reducedMotion=true;
            using var stage=new TacticalStage(null,0);
            stage.ShowThreat(8);
            var rig=stage.Selected.GetComponentInChildren<MantleRig>();
            var camera=stage.Camera;
            foreach(float aspect in new[]{9f/16,3f/4,1f,1.25f,4f/3,16f/9,21f/9,32f/9})
            {
                camera.aspect=aspect;
                for(int id=0;id<3;id++)
                {
                    stage.View(id);
                    var eye=rig.Orb.position;
                    var tail=rig.Fan.position;
                    stage.Spin(90);
                    stage.Advance(.08f);
                    Assert.That(rig.Orb.position,Is.EqualTo(eye));
                    Assert.That(rig.Fan.position,Is.EqualTo(tail));
                    if(id==0)
                    {
                        var box=stage.Threat.Shape;
                        for(int i=0;i<8;i++)
                        {
                            var signs=new Vector3((i&1)==0?-1:1,(i&2)==0?-1:1,(i&4)==0?-1:1);
                            var corner=stage.Selected.parent.TransformPoint(box.center+Vector3.Scale(signs,box.extents));
                            var p=camera.WorldToViewportPoint(corner);
                            float margin=Mathf.Max(.32f,.056f+241f/(900*aspect));
                            Assert.That(p.x,Is.InRange(margin,.98f));
                            Assert.That(p.y,Is.InRange(.02f,.98f));
                            Assert.That(p.z,Is.InRange(camera.nearClipPlane,camera.farClipPlane));
                        }
                    }
                    else
                    {
                        var point=camera.WorldToViewportPoint(id==1?eye:tail);
                        Assert.That(point.x,Is.InRange(.60f,aspect<1?.82f:.68f));
                        Assert.That(point.y,Is.EqualTo(.5f).Within(.002f));
                        Assert.That(Mathf.Sign(camera.transform.forward.z),Is.EqualTo(id==1?-1f:1f));
                    }
                }
            }
            stage.View(0);
            var proof=stage.HoldMantleReference(out var pupil);
            Assert.That(proof.orthographic && proof.enabled && !camera.enabled,Is.True);
            Assert.That(proof.GetComponent<InspectionLens>(),Is.Null);
            Assert.That(stage.Selected.parent.Find("Recessed stand").gameObject.activeSelf,Is.False);
            GameSettings.Current.reducedMotion=false;
            var frozen=rig.Left.position;
            for(int tick=0;tick<12;tick++)stage.Advance(.07f);
            Assert.That(rig.Left.position,Is.EqualTo(frozen));
            Vector2 Pixel(Vector3 point)
            {
                var p=proof.WorldToViewportPoint(point);
                return new Vector2(1536*p.x,1024*(1-p.y));
            }
            Assert.That(Vector2.Distance(Pixel(pupil.position),new Vector2(768,400)),Is.LessThan(.1f));
            Assert.That(Vector2.Distance(Pixel(pupil.position+new Vector3(-.1f,.1f,0)),new Vector2(868,300)),Is.LessThan(.1f));
        }
        finally{GameSettings.Current.reducedMotion=reduced;}
        Assert.That(RenderSettings.sun,Is.EqualTo(priorSun));
        Assert.That(QualitySettings.shadowDistance,Is.EqualTo(range).Within(.0001f));
    }
}
