using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;

public sealed class BathyalLayoutTests
{
    private static BathyalDeck Load()
    {
        var deck=Resources.Load<BathyalDeck>("Station/BathyalDeck");
        Assert.That(deck,Is.Not.Null);
        deck.ValidateDeck();
        return deck;
    }

    [Test]
    public void SixMapBoardRetainsBothPriorVersionsOnDisk()
    {
        Assert.That(MissionSession.MapCount,Is.EqualTo(6));
        Assert.That(ArenaRecords.Count,Is.EqualTo(54));
        Assert.That(ArenaRecords.Index("bathyal",ArenaMode.Sweep,"casual"),Is.EqualTo(45));
        Assert.That(ArenaRecords.Index("bathyal",ArenaMode.Control,"veteran"),Is.EqualTo(53));
        string directory=Path.Combine(Path.GetTempPath(),"Bathyal-"+Guid.NewGuid().ToString("N"));
        var file=Path.Combine(directory,"arena.json");
        var backup=Path.ChangeExtension(file,".bak");
        try
        {
            foreach(int version in new[]{1,2})
            {
                var rows=Enumerable.Repeat("{}",version==1?35:44).Append("{\"attempts\":17,\"wins\":9,\"highScore\":689,\"fastest\":71.45}");
                string oldMap=version==1?"forge":"stratus";
                var legacy=JsonUtility.FromJson<ArenaRecords>("{\"version\":"+version+",\"board\":["+string.Join(",",rows)+"]}");
                Assert.That(VerifiedJson.Save(file,legacy,_=>VerifiedJson.Record.Valid,out _));
                var bytes=File.ReadAllBytes(file);
                Assert.That(VerifiedJson.Load(file,ArenaRecords.Check,out ArenaRecords updated,out bool restored,out _));
                Assert.That(restored,Is.False);
                Assert.That(File.ReadAllBytes(file),Is.EqualTo(bytes));
                Assert.That(updated.Get(oldMap,ArenaMode.Control,"veteran").highScore,Is.EqualTo(689));
                Assert.That(updated.Get("bathyal",ArenaMode.Sweep,"standard").attempts,Is.Zero);
                updated.Record("bathyal",ArenaMode.Sweep,"standard",true,83f,1244);
                Assert.That(VerifiedJson.Save(file,updated,ArenaRecords.Check,out _));
                Assert.That(File.ReadAllBytes(backup),Is.EqualTo(bytes));
                Assert.That(VerifiedJson.Load(file,ArenaRecords.Check,out updated,out restored,out _));
                Assert.That(updated.Get("bathyal",ArenaMode.Sweep,"standard").highScore,Is.EqualTo(1244));
                File.WriteAllText(file,"{");
                Assert.That(VerifiedJson.Load(file,ArenaRecords.Check,out updated,out restored,out _));
                Assert.That(restored);
                Assert.That(updated.Get(oldMap,ArenaMode.Control,"veteran").wins,Is.EqualTo(9));
                Assert.That(updated.Get("bathyal",ArenaMode.Sweep,"standard").attempts,Is.Zero);
                File.Delete(file);
                File.Delete(backup);
            }
        }
        finally
        {
            if(File.Exists(file))File.Delete(file);
            if(File.Exists(backup))File.Delete(backup);
            if(Directory.Exists(directory))Directory.Delete(directory);
        }
    }
    [Test]
    public void CoatingsAndMovingSchoolsKeepTheirAuthoredData()
    {
        var deck=Load();
        var all=deck.GetComponentsInChildren<MeshRenderer>();
        var faces=all.Where(s=>Array.TrueForAll(deck.Subjects,animal=>animal.Body!=s)).ToArray();
        Assert.That(faces.Length,Is.EqualTo(59));
        Assert.That(faces.Select(s=>s.name).Distinct().Count(),Is.EqualTo(59));
        long count=0;
        foreach(var cell in faces)
        {
            var mesh=cell.GetComponent<MeshFilter>().sharedMesh;
            Assert.That(mesh && cell.sharedMaterial,cell.name);
            Assert.That(mesh.subMeshCount,Is.EqualTo(1));
            foreach(var channel in new[]{VertexAttribute.TexCoord0,VertexAttribute.TexCoord1,VertexAttribute.TexCoord2,VertexAttribute.Tangent})
                Assert.That(mesh.HasVertexAttribute(channel),cell.name+" "+channel);
            count+=mesh.GetIndexCount(0)/3;
            Assert.That(cell.receiveShadows,Is.EqualTo(cell.name!="CanopyGlass"));
        }
        Assert.That(count,Is.EqualTo(1495926));
        Assert.That(deck.Subjects.Count(x=>x.IsSchool),Is.EqualTo(9));
        Assert.That(deck.Subjects.Select(x=>x.Body.GetComponent<MeshFilter>().sharedMesh).Distinct().Count(),Is.EqualTo(2));
        foreach(var animal in deck.Subjects)
        {
            var mesh=animal.Body.GetComponent<MeshFilter>().sharedMesh;
            Assert.That(mesh.HasVertexAttribute(VertexAttribute.TexCoord0) && mesh.HasVertexAttribute(VertexAttribute.TexCoord1));
            Assert.That(animal.Body.shadowCastingMode,Is.EqualTo(ShadowCastingMode.Off));
            Assert.That(animal.Body.GetComponent<Collider>(),Is.Null);
        }
        var steel=deck.Register.sharedMaterial;
        foreach(string key in new[]{"_Stock","_Wear","_Enamel","_Traction","_Footprint","_Film","_Sea","_Basin"})
            Assert.That(steel.GetTexture(key),Is.Not.Null,key);
        var field=steel.GetTexture("_Basin") as Texture3D;
        Assert.That(field && field.width==176 && field.height==80 && field.depth==232);
        Assert.That(Resources.Load<Material>("Station/BathyalSky").GetTexture("_Trench"),Is.Not.Null);
        Assert.That(Resources.Load<Texture2D>("Maps/bathyal"),Is.Not.Null);
        foreach(string key in new[]{"Sounding","Capstan"})
        {
            var audio=Resources.Load<AudioClip>("Audio/"+key);
            Assert.That(audio.frequency,Is.EqualTo(48000));
            Assert.That(audio.channels,Is.EqualTo(2));
            Assert.That(audio.loadType,Is.EqualTo(key=="Sounding"?AudioClipLoadType.Streaming:AudioClipLoadType.DecompressOnLoad));
            Assert.That(audio.length,Is.EqualTo(key=="Sounding"?24f:3.6f).Within(.05f));
        }
    }

    [Test]
    public void IndependentlyMountedCarriageAndConsolesLeaveTheDeckFixed()
    {
        var deck=Load();
        Assert.That(deck.Mechanism.GetComponentsInChildren<MeshCollider>().Length,Is.EqualTo(3));
        Assert.That(deck.Mechanism.GetComponentsInChildren<BoxCollider>().Length,Is.EqualTo(7));
        foreach(var cell in deck.Mechanism.GetComponentsInChildren<Collider>())
        {
            Assert.That(cell.enabled && !cell.isTrigger && cell.gameObject.layer==RuntimeNavMeshBuilder.GeometryLayer);
            if(cell is MeshCollider m)Assert.That(m.sharedMesh && m.convex);
        }
        var all=deck.GetComponentsInChildren<Collider>();
        Assert.That(all.Where(x=>x.gameObject.layer==LayerMask.NameToLayer("Ignore Raycast")).Count(),Is.EqualTo(15));
        Assert.That(deck.Guards.Count(p=>p.type==EnemyType.Guardian),Is.EqualTo(2));
        Assert.That(deck.Guards.Count(p=>p.type==EnemyType.Cinder),Is.EqualTo(1));
        Assert.That(deck.Guards.Count(p=>p.type==EnemyType.Mantle),Is.EqualTo(1));
        Assert.That(deck.Guards.Select(p=>p.id).Distinct().Count(),Is.EqualTo(8));
        Assert.That(deck.Zones.Select(p=>p.y).ToArray(),Is.EqualTo(new[]{0f,3.5f,0f}).Within(.001f));
        Assert.That(deck.Supplies[0].position.y,Is.EqualTo(4.32f).Within(.001f));
        Assert.That(deck.Supplies[1].position.y,Is.EqualTo(0f).Within(.001f));
        for(int i=0;i<2;i++)
        {
            var panel=deck.Consoles[i];
            Assert.That(panel.transform.position.x,Is.EqualTo(i==0?-6.27f:6.27f).Within(.001f));
            Assert.That(panel.transform.IsChildOf(deck.Mechanism),Is.False);
            Assert.That(panel.transform.position.z,Is.EqualTo(deck.Mechanism.position.z).Within(.001f));
        }
        var upward=deck.Falls.InverseTransformDirection(Vector3.up);
        Assert.That(Mathf.Max(Mathf.Abs(upward.y),Mathf.Abs(upward.z)),Is.GreaterThan(.9999f));
        Assert.That(deck.Bell.position.y,Is.EqualTo(5.119f).Within(.001f));
        Assert.That(deck.Truck.position.y,Is.EqualTo(10.861f).Within(.001f));
        Assert.That(deck.Falls.position.y,Is.EqualTo(17.446f).Within(.001f));
    }
    [Test]
    public void EveryCableLengthStaysPositiveAndTheStrokeHasNoOvershoot()
    {
        var deck=Load();
        float length=deck.Falls.position.y-deck.Truck.position.y;
        float last=-1;
        for(int i=-10;i<=1010;i++)
        {
            float t=i*.001f;
            var h=BathyalWinch.Displacement(deck.Height,t);
            Assert.That(h,Is.InRange(0f,deck.Height));
            Assert.That(h,Is.GreaterThanOrEqualTo(last));
            Assert.That(h+BathyalWinch.Displacement(deck.Height,1-t),Is.EqualTo(deck.Height).Within(.00001f));
            Assert.That(length-h,Is.GreaterThan(2.9449f));
            last=h;
        }
        Assert.That(last,Is.EqualTo(deck.Height));
    }
}
