using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;

public sealed class StratusLayoutTests
{
    private static StratusDeck Load()
    {
        var site=Resources.Load<StratusDeck>("Station/StratusDeck");
        Assert.That(site,Is.Not.Null);
        site.ValidateDeck();
        return site;
    }

    [Test]
    public void ImportedCoatingsAndUvChannelsReachEveryDeckCell()
    {
        var site=Load();
        var live=site.GetComponentsInChildren<MeshRenderer>();
        Assert.That(live.Length,Is.EqualTo(61));
        Assert.That(live.Select(x=>x.name).Distinct().Count(),Is.EqualTo(live.Length));
        long total=0;
        foreach(var field in live)
        {
            var mesh=field.GetComponent<MeshFilter>().sharedMesh;
            Assert.That(field.sharedMaterial && mesh,field.name);
            Assert.That(mesh.subMeshCount,Is.EqualTo(1));
            Assert.That(mesh.HasVertexAttribute(VertexAttribute.TexCoord0) && mesh.HasVertexAttribute(VertexAttribute.TexCoord1) &&
                mesh.HasVertexAttribute(VertexAttribute.TexCoord2) && mesh.HasVertexAttribute(VertexAttribute.Tangent),field.name);
            Assert.That(field.shadowCastingMode==ShadowCastingMode.Off,
                Is.EqualTo(field==site.Heart || field.name=="Window" || field.name.StartsWith("Remote",StringComparison.Ordinal)));
            total+=mesh.GetIndexCount(0)/3;
        }
        Assert.That(total,Is.EqualTo(704108));
        Assert.That(site.Register.sharedMaterial.GetTexture("_Stock").width,Is.EqualTo(64));
        Assert.That(site.Register.sharedMaterial.GetTexture("_Footprint").width,Is.EqualTo(2048));
        Assert.That(site.Heart.sharedMaterial.GetTexture("_Veil"),
            Is.EqualTo(site.Register.sharedMaterial.GetTexture("_Wear")));
        Assert.That(site.Discharge && Resources.Load<Material>("Station/StratusSky").GetTexture("_Band"));
        Assert.That(Resources.Load<Texture2D>("Maps/stratus"),Is.Not.Null);
        Assert.That(Resources.Load<AudioClip>("Audio/Updraft").loadType,Is.EqualTo(AudioClipLoadType.Streaming));
    }

    [Test]
    public void RingMasksAndSafetyRailsHaveDistinctJobs()
    {
        var site=Load();
        var boxes=site.GetComponentsInChildren<BoxCollider>();
        Assert.That(boxes.Length,Is.EqualTo(136));
        Assert.That(site.GetComponentsInChildren<MeshCollider>().Length,Is.Zero);
        var rails=boxes.Where(x=>x.gameObject.layer==LayerMask.NameToLayer("Ignore Raycast")).ToArray();
        Assert.That(rails.Length,Is.EqualTo(8));
        Assert.That(boxes.All(b=>b.enabled && !b.isTrigger && b.size.x>0 && b.size.y>0 && b.size.z>0));
        var arc=boxes.Where(b=>b.name.StartsWith("Band ",StringComparison.Ordinal)).ToArray();
        Assert.That(arc.Length,Is.EqualTo(32));
        foreach(var block in arc)
        {
            Assert.That(block.gameObject.layer,Is.EqualTo(RuntimeNavMeshBuilder.GeometryLayer));
            Assert.That((block.transform.position-site.Field.transform.position).magnitude,Is.EqualTo(2.9979f).Within(.012f));
            Assert.That(Mathf.Abs(Vector3.Dot(block.transform.up,(block.transform.position-site.Field.transform.position).normalized)),Is.GreaterThan(.999f));
        }
        Assert.That(site.Field.gameObject.layer,Is.EqualTo(RuntimeNavMeshBuilder.GeometryLayer));
        Assert.That(site.Field.radius,Is.EqualTo(.952f).Within(.001f));
        Assert.That(site.Axis.sqrMagnitude,Is.EqualTo(1).Within(.0001f));
        Assert.That(Vector3.Distance(site.Rotor.position,new Vector3(-4.037f,1.409f,-21.934f)),Is.LessThan(.001f));
    }

    [TestCase(false)]
    [TestCase(true)]
    public void SharedTripodHasCalibratedReverseAndSightLines(bool south)
    {
        var tripod=new GameObject("Tripod");
        try
        {
            var camera=tripod.AddComponent<Camera>();
            camera.enabled=false;
            camera.aspect=1672f/941;
            StratusDeck.ConfigureReference(camera,south);
            var deck=Load();
            Vector3 pivot=south?deck.Rotor.position:deck.Field.transform.position;
            var projected=camera.WorldToViewportPoint(pivot);
            Assert.That(projected.z,Is.GreaterThan(0));
            Assert.That(camera.transform.position,Is.EqualTo(StratusDeck.ReferenceEye));
            Assert.That(Camera.VerticalToHorizontalFieldOfView(camera.fieldOfView,camera.aspect),Is.EqualTo(76f).Within(.001f));
            Assert.That(projected.x*1672f,Is.EqualTo(south?1381f:836f).Within(4f));
            Assert.That((1-projected.y)*941f,Is.EqualTo(south?487f:319f).Within(4f));
            Assert.That(camera.farClipPlane,Is.GreaterThan(300));
        }
        finally {UnityEngine.Object.DestroyImmediate(tripod);}
    }

    [Test]
    public void CollectorEconomyMatchesTheWeaponsInThePlayer()
    {
        var carbine=Resources.Load<WeaponProfile>("Station/PrismV2Spec");
        var scatter=Resources.Load<WeaponProfile>("Station/CalderaSpec");
        Assert.That(Mathf.CeilToInt(StratusCatalyst.Capacity/carbine.DamageAt(18f)),Is.EqualTo(3));
        Assert.That(scatter.DamageAt(5.3f)*scatter.projectiles,Is.GreaterThan(StratusCatalyst.Capacity));
        Assert.That(M6Discharge.Damage(0,0),Is.LessThan(StratusCatalyst.Capacity));
        Assert.That(M6Discharge.Damage(1,0),Is.GreaterThan(StratusCatalyst.Capacity));
        Assert.That(StratusCatalyst.Damage,Is.InRange(SentinelTuning.For(EnemyType.Scout).Health,SentinelTuning.For(EnemyType.Guardian).Health-1f));
        var site=Load();
        Assert.That(site.Guards.Count(x=>x.type==EnemyType.Guardian),Is.EqualTo(2));
        Assert.That(site.Guards.Count(x=>x.type==EnemyType.Mantle),Is.EqualTo(1));
        Assert.That(site.Guards.Count(x=>x.type==EnemyType.Cinder),Is.EqualTo(1));
        Assert.That(site.Guards.Select(x=>x.id).Distinct().Count(),Is.EqualTo(8));
        Assert.That(site.Supplies[0].position.y,Is.EqualTo(1.56f).Within(.001f));
        Assert.That(site.Supplies[1].position.y,Is.EqualTo(0).Within(.001f));
    }

    [Test]
    public void AddingStratusLeavesExistingPrimaryAndRestorableBackupIntact()
    {
        string home=Path.Combine(Path.GetTempPath(),"StratusScores-"+Guid.NewGuid().ToString("N"));
        string file=Path.Combine(home,"arena.json"),backup=Path.ChangeExtension(file,".bak");
        try
        {
            var raw=Enumerable.Repeat("{}",35).Append("{\"attempts\":7,\"wins\":1,\"highScore\":1593,\"fastest\":10}");
            var previous=JsonUtility.FromJson<ArenaRecords>("{\"version\":1,\"board\":["+string.Join(",",raw)+"]}");
            Assert.That(VerifiedJson.Save(file,previous,ArenaRecords.Check,out _));
            var legacy=File.ReadAllBytes(file);
            Assert.That(VerifiedJson.Load(file,ArenaRecords.Check,out ArenaRecords modern,out bool restored,out _));
            Assert.That(restored,Is.False);
            Assert.That(File.ReadAllBytes(file),Is.EqualTo(legacy));
            Assert.That(modern.Get("forge",ArenaMode.Control,"veteran").highScore,Is.EqualTo(1593));
            Assert.That(modern.Get("stratus",ArenaMode.Sweep,"casual").attempts,Is.Zero);
            modern.Record("stratus",ArenaMode.Sweep,"casual",true,20,742);
            Assert.That(VerifiedJson.Save(file,modern,ArenaRecords.Check,out _));
            Assert.That(File.ReadAllBytes(backup),Is.EqualTo(legacy));
            Assert.That(VerifiedJson.Load(file,ArenaRecords.Check,out modern,out restored,out _));
            Assert.That(modern.Get("stratus",ArenaMode.Sweep,"casual").highScore,Is.EqualTo(742));
            File.WriteAllText(file,"{");
            Assert.That(VerifiedJson.Load(file,ArenaRecords.Check,out modern,out restored,out _));
            Assert.That(restored);
            Assert.That(modern.Get("forge",ArenaMode.Control,"veteran").attempts,Is.EqualTo(7));
            Assert.That(modern.Get("stratus",ArenaMode.Sweep,"casual").attempts,Is.Zero);
        }
        finally
        {
            if(File.Exists(file))File.Delete(file);
            if(File.Exists(backup))File.Delete(backup);
            if(Directory.Exists(home))Directory.Delete(home);
        }
    }
}
