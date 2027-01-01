using NUnit.Framework;
using UnityEngine;
using Object=UnityEngine.Object;

public sealed class SentinelSignalTests
{
    private GameObject root;
    private Transform art;
    private SentinelPose pose;
    private SentinelSignals signal;
    private MeshRenderer fx;
    private static readonly Vector3 Target=new Vector3(-4,1.7f,11);
    private const float Step=1f/60f;

    private void Spawn(EnemyType type)
    {
        root=new GameObject("Signal fixture");
        root.transform.SetPositionAndRotation(new Vector3(-3,1.09f,-1),Quaternion.Euler(0,-31,0));
        art=Object.Instantiate(Resources.Load<GameObject>("Station/Sentry"+type),root.transform,false).transform;
        pose=root.AddComponent<SentinelPose>();
        pose.BindForProbe(type,art);
        signal=root.AddComponent<SentinelSignals>();
        signal.BindForProbe(type,pose);
        fx=root.transform.Find("Pressure and exhaust").GetComponent<MeshRenderer>();
        Assert.That(fx.enabled,Is.False);
    }

    [TearDown]
    public void Clear()
    {
        if(root) Object.DestroyImmediate(root);
    }

    private Transform Part(string id)
        =>System.Array.Find(art.GetComponentsInChildren<Transform>(true),t=>t.name==id);

    [TestCase(false)]
    [TestCase(true)]
    public void RetreatLightsOnlyTheChestPrismAcrossAllLodsAndRestoresIt(bool reduced)
    {
        Spawn(EnemyType.Guardian);
        var block=new MaterialPropertyBlock();
        Color Emission(string name)
        {
            Part(name).GetComponent<MeshRenderer>().GetPropertyBlock(block);
            return block.GetColor("_EmissionColor");
        }
        signal.GuardForProbe(-1f,reduced);
        Color original=Emission("Eye_Mesh");
        signal.GuardForProbe(0f,reduced);
        Color steady=Emission("Beacon_Mesh");
        signal.GuardForProbe(.425f,reduced);
        Color crest=Emission("Beacon_Mesh");
        Assert.That(crest.g,Is.GreaterThan(2.5f));
        Assert.That(crest==steady,Is.EqualTo(reduced));
        foreach(var suffix in new[]{"","_LOD1","_LOD2"})
        {
            Assert.That(Emission("Eye_Mesh"+suffix),Is.EqualTo(original));
            Assert.That(Emission("Beacon_Mesh"+suffix),Is.EqualTo(crest));
        }
        Assert.That(fx.enabled,Is.False);
        signal.GuardForProbe(1f,reduced);
        Assert.That(Emission("Beacon_Mesh")==steady,Is.True);
        signal.GuardForProbe(-1f,reduced);
        Assert.That(Emission("Beacon_Mesh"),Is.EqualTo(original));
    }

    [TestCase(false)]
    [TestCase(true)]
    public void DefensivePrismIsBrighterThanTheOpticThroughTheRedAtlasWithoutFlashing(bool reduced)
    {
        Spawn(EnemyType.Guardian);
        var lamp=Part("Beacon_Mesh").GetComponent<MeshRenderer>();
        var eye=Part("Eye_Mesh").GetComponent<MeshRenderer>();
        var shared=lamp.sharedMaterial;
        var block=new MaterialPropertyBlock();
        // Patrol atlas ICE texel (E4 19 12), before additional scene lighting.
        float Brightness(MeshRenderer part)
        {
            part.GetPropertyBlock(block);
            Color gain=block.GetColor("_EmissionColor");
            return new Color(Mathf.Min(1,228*gain.r/255),Mathf.Min(1,25*gain.g/255),
                Mathf.Min(1,18*gain.b/255)).grayscale;
        }
        float prior=0;
        for(int i=0;i<=24;i++)
        {
            signal.GuardForProbe(i*.0425f,reduced);
            float luma=Brightness(lamp);
            Assert.That(luma-Brightness(eye),Is.GreaterThan(.25f));
            if (i>0)
            {
                if(reduced || i>20) Assert.That(luma,Is.EqualTo(prior).Within(.0001f));
                else if(i<=10) Assert.That(luma,Is.GreaterThanOrEqualTo(prior));
                else Assert.That(luma,Is.LessThanOrEqualTo(prior));
            }
            prior=luma;
        }
        Assert.That(lamp.sharedMaterial,Is.SameAs(shared));
    }

    [Test]
    public void TuckingTheCannonsKeepsBothFeetPlantedAndReleasesForAim()
    {
        Spawn(EnemyType.Guardian);
        var left=Part("SoleL");
        var right=Part("SoleR");
        for(int i=0;i<50;i++) pose.TickForProbe(Step,Target,1f);
        var y=art.localPosition.y;
        var shoulder=Part("ShoulderL");
        var raised=shoulder.localRotation;
        Vector3 l=left.position,r=right.position;
        for(int i=0;i<45;i++)
        {
            pose.TickForProbe(Step,Target,1f,bracing:true);
            Assert.That(Vector3.Distance(left.position,l),Is.LessThan(.003f));
            Assert.That(Vector3.Distance(right.position,r),Is.LessThan(.003f));
        }
        Assert.That(pose.Brace,Is.GreaterThan(.95f));
        Assert.That(y-art.localPosition.y,Is.GreaterThan(.035f));
        Assert.That(Quaternion.Angle(raised,shoulder.localRotation),Is.GreaterThan(5f));
        for(int i=0;i<30;i++)pose.TickForProbe(Step,Target,1f,.8f);
        Assert.That(pose.Brace,Is.LessThan(.01f));
        Assert.That(pose.Charge,Is.GreaterThan(.7f));
    }

    private void OnBarrel(Transform bore,Mesh mesh)
    {
        Assert.That(fx.enabled,Is.True);
        Assert.That(fx.GetComponent<MeshFilter>().sharedMesh,Is.SameAs(mesh));
        var origin=fx.transform.TransformPoint(mesh.vertices[0]);
        Assert.That(Vector3.Distance(origin,bore.position),Is.LessThan(.014f));
        Assert.That(mesh.GetIndexCount(0),Is.GreaterThan(100));
    }

    [TestCase(EnemyType.Scout)]
    [TestCase(EnemyType.Guardian)]
    public void ChargingAndFlashFollowTheSameBoreOnBothSalvos(EnemyType type)
    {
        Spawn(type);
        var mesh=fx.GetComponent<MeshFilter>().sharedMesh;
        var sprite=Resources.Load<Material>("RuntimeSprites");
        for(int i=0;i<2;i++)
        {
            var intended=type==EnemyType.Guardian ? Part(i==0 ? "MuzzleR" : "MuzzleL") : Part("Muzzle");
            pose.TickForProbe(Step,Target,1,.72f);
            signal.DriveForProbe(i,.72f,0);
            Assert.That(pose.ChargingMuzzle,Is.SameAs(intended));
            OnBarrel(intended,mesh);
            pose.TickForProbe(Step,Target,1,0,fired:true);
            signal.DriveForProbe(i+.15f,0,.085f);
            Assert.That(pose.Muzzle,Is.SameAs(intended));
            OnBarrel(intended,mesh);
            Assert.That(fx.sharedMaterial,Is.SameAs(sprite));
            signal.DriveForProbe(i+.34f,0,0);
            Assert.That(fx.enabled,Is.False);
        }
        Object.DestroyImmediate(root);
        Assert.That(mesh==null,Is.True,"Discard generated mesh when owner leaves scene");
        Assert.That(sprite!=null,Is.True,"Shared sprite belongs to the game");
    }

    [TestCase(EnemyType.Scout)]
    [TestCase(EnemyType.Guardian)]
    public void BlackoutCoversTheEntireAtlasAcrossAllLodsWithoutMaterialInstances(EnemyType type)
    {
        Spawn(type);
        var renderers=art.GetComponentsInChildren<MeshRenderer>(true);
        var materials=System.Array.ConvertAll(renderers,r=>r.sharedMaterial);
        var previous=materials[0].GetColor("_EmissionColor");
        var block=new MaterialPropertyBlock();
        var mesh=fx.GetComponent<MeshFilter>().sharedMesh;
        int maxIndices=0;
        for(int frame=0;frame<=125;frame++)
        {
            float t=frame*Step;
            pose.TickForProbe(Step,Target,dead:true,deathElapsed:t);
            signal.DriveForProbe(t,0,0,t);
            if(frame==15 || frame==48) Assert.That(fx.enabled,Is.True);
            maxIndices=Mathf.Max(maxIndices,(int)mesh.GetIndexCount(0));
            foreach(var p in mesh.vertices) Assert.That(float.IsFinite(p.sqrMagnitude));
        }
        Assert.That(maxIndices,Is.InRange(1080,1650));
        Assert.That(fx.enabled,Is.False);
        int optics=0,tools=0;
        for(int i=0;i<renderers.Length;i++)
        {
            var part=renderers[i];
            Assert.That(part.sharedMaterial,Is.SameAs(materials[i]));
            part.GetPropertyBlock(block);
            Assert.That(block.isEmpty,Is.False,part.name);
            Assert.That(block.GetColor("_EmissionColor").maxColorComponent,Is.LessThan(.0001f),part.name);
            if(part.name.StartsWith("Cannon") || part.name.StartsWith("Weapon_Mesh")) tools++;
            if(!part.name.StartsWith("Eye_Mesh") && !part.name.StartsWith("Iris_Mesh") &&
                !part.name.StartsWith("Beacon_Mesh")) continue;
            optics++;
            Assert.That(block.GetColor("_Color").maxColorComponent,Is.LessThan(.30f),part.name);
        }
        Assert.That(optics,Is.EqualTo(type==EnemyType.Guardian ? 6 : 9));
        Assert.That(tools,Is.EqualTo(type==EnemyType.Guardian ? 6 : 3));
        Assert.That(materials[0].GetColor("_EmissionColor"),Is.EqualTo(previous));
    }

    [TestCase(EnemyType.Scout)]
    [TestCase(EnemyType.Guardian)]
    public void ImpactMovesOnlyTheHitSideAndRestoresEveryLodEvenDuringRapidFire(EnemyType type)
    {
        Spawn(type);
        bool heavy=type==EnemyType.Guardian;
        string joint=heavy ? "Shoulder" : "Wing";
        var port=Part(joint+"L");
        var starboard=Part(joint+"R");
        var plating=heavy ? "Shoulder" : "Duct";
        var plate=Part(plating+"L_Mesh").GetComponent<MeshRenderer>();
        var material=plate.sharedMaterial;
        var block=new MaterialPropertyBlock();
        pose.TickForProbe(Step,Target);
        var oldL=port.localRotation;
        var oldR=starboard.localRotation;
        void Strike(float x)
        {
            var point=new Vector3(x,.2f,.04f);
            pose.ImpactForProbe(root.transform.TransformPoint(point),-root.transform.forward);
            pose.TickForProbe(Step,Target,hit:true);
            signal.StrikeForProbe(.12f);
            Assert.That(Vector3.Distance(pose.ImpactLocal,point),Is.LessThan(.0001f));
            Assert.That(signal.StrikeBrightness,Is.GreaterThan(.99f));
            Assert.That(signal.StruckSurfaces,Is.GreaterThanOrEqualTo(3));
        }
        void Check(string side,bool lit)
        {
            foreach(var lod in new[]{"","_LOD1","_LOD2"})
            {
                var renderer=Part(plating+side+"_Mesh"+lod).GetComponent<MeshRenderer>();
                renderer.GetPropertyBlock(block);
                Assert.That(block.isEmpty,Is.EqualTo(!lit),renderer.name);
                if(lit) Assert.That(block.GetColor("_Color").r,Is.GreaterThan(1.5f));
                Assert.That(renderer.sharedMaterial,Is.SameAs(material));
            }
        }
        Strike(-.53f);
        Assert.That(pose.Struck,Is.EqualTo(SentinelPose.ImpactZone.Port));
        Assert.That(Quaternion.Angle(oldL,port.localRotation),Is.GreaterThan(8f));
        Assert.That(Quaternion.Angle(oldR,starboard.localRotation),Is.LessThan(2f));
        Check("L",true); Check("R",false);
        Strike(.53f);
        Check("L",false); Check("R",true);
        Assert.That(pose.Struck,Is.EqualTo(SentinelPose.ImpactZone.Starboard));
        signal.StrikeForProbe(0f);
        Check("L",false); Check("R",false);
        Assert.That(signal.StruckSurfaces,Is.Zero);
    }

    [TestCase(EnemyType.Guardian,.57f,SentinelPose.ImpactZone.Optics)]
    [TestCase(EnemyType.Guardian,-.41f,SentinelPose.ImpactZone.StarboardLeg)]
    [TestCase(EnemyType.Scout,.10f,SentinelPose.ImpactZone.Body)]
    public void VerticalHitsUseTheCorrectPlateAcrossThreeLods(EnemyType type,float y,SentinelPose.ImpactZone zone)
    {
        Spawn(type);
        pose.ImpactForProbe(root.transform.TransformPoint(new Vector3(.18f,y,.16f)),-root.transform.forward);
        signal.StrikeForProbe(.12f);
        Assert.That(pose.Struck,Is.EqualTo(zone));
        Assert.That(signal.StruckSurfaces,Is.GreaterThanOrEqualTo(3));
        signal.StrikeForProbe(.06f);
        Assert.That(signal.StrikeBrightness,Is.EqualTo(.25f).Within(.0001f));
        signal.StrikeForProbe(0f);
        Assert.That(signal.StruckSurfaces,Is.Zero);
    }

    [TestCase(EnemyType.Scout)]
    [TestCase(EnemyType.Guardian)]
    public void FlexiblePartsReboundAfterContactAndReachAnExactStop(EnemyType type)
    {
        Spawn(type);
        var tip=Part(type==EnemyType.Guardian ? "ToeR" : "Fin");
        float life=type==EnemyType.Guardian ? 1.18f : .91f;
        Quaternion At(float fraction)
        {
            pose.TickForProbe(.001f,Target,dead:true,deathElapsed:life*fraction);
            return tip.localRotation;
        }
        var before=At(.83f);
        var after=At(.89f);
        var settled=At(1.01f);
        Assert.That(Quaternion.Angle(before,after),Is.GreaterThan(1f));
        Assert.That(Quaternion.Angle(after,settled),Is.LessThan(2f));
        Assert.That(pose.Settled);
        Assert.That(At(1.5f),Is.EqualTo(settled));
    }
}
