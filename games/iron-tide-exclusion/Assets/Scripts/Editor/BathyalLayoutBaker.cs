using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using System.IO;
using System.IO.Compression;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;
using static BathyalImport;

/// <summary>Rebuild the matching materials and playfield from the Blender metrology export.
/// FBX remains linked. Collision volumes and navigation use their own metric survey.</summary>
public static class BathyalLayoutBaker
{
    public const string Prefab = "Assets/Resources/Station/BathyalDeck.prefab";
    private const string Sky = "Assets/Resources/Station/BathyalSky.mat";

#pragma warning disable CS0649
    [Serializable] private sealed class Coating
    {
        public string name;
        public float[] tint;
        public float metallic, smooth, abrasion, relief, emission;
    }
    [Serializable] private sealed class Table { public int width; public Coating[] items; }
    [Serializable] private sealed class Solid
    {
        public string id, kind;
        public Vector3 place, size, up, forward;
    }
    [Serializable] private sealed class Mount { public Vector3 place; public float yaw; }
    [Serializable] private sealed class Post { public string id,type; public Vector3[] points; }
    [Serializable] private sealed class Layout
    {
        public int version;
        public string source;
        public Vector3 entry,eye,bell,axle,drum,plinth;
        public Vector3[] vents,tunnel;
        public float angle,rear,stroke,radius,rise;
        public Solid[] solids;
        public Post[] guards;
        public Mount[] lockers;
        public Vector3[] reserves, zones;
    }
    [Serializable] private sealed class Bulbs {public string signature,sha256; public int[] voxels; }
    [Serializable] private sealed class Subject
    {
        public string source,part;
        public Vector3 place;
        public float radius,yaw,phase,tint;
    }
    [Serializable] private sealed class Habitat {public Subject[] swimmers;}
#pragma warning restore CS0649

    private static Texture2D Stocks()
    {
        var table=Read<Table>("finishes");
        if(table.width!=64 || table.items.Length>table.width)throw new InvalidOperationException("Invalid coating table");
        const string path=Art+"Stocks.asset";
        var outmap=AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        if(!outmap)
        {
            outmap=new Texture2D(table.width,4,TextureFormat.RGBAHalf,false,true);
            AssetDatabase.CreateAsset(outmap,path);
        }
        outmap.filterMode=FilterMode.Point;
        outmap.wrapMode=TextureWrapMode.Clamp;
        var pixels=new Color[table.width*4];
        for(int i=0;i<table.items.Length;i++)
        {
            var coat=table.items[i];
            var rgb=coat.tint;
            pixels[i]=new Color(rgb[0],rgb[1],rgb[2],coat.metallic);
            pixels[i+table.width]=new Color(coat.smooth,coat.abrasion,coat.relief,coat.emission);
            pixels[i+2*table.width]=new Color(coat.name=="Grip"?1:0,coat.name is "Copper" or "Bronze" or "Buck" or "Brass"?1:0,
                1f,coat.name=="Lens"?1:0);
        }
        outmap.SetPixels(pixels);
        outmap.Apply(false,false);
        EditorUtility.SetDirty(outmap);
        return outmap;
    }

    private static Material Coated(string label,string file=null)
    {
        var shader=AssetDatabase.LoadAssetAtPath<Shader>(Art+label+".shader");
        if(!shader || ShaderUtil.ShaderHasError(shader))throw new InvalidOperationException("Invalid Bathyal shader "+label);
        var path=file??Art+label+".mat";
        var mat=AssetDatabase.LoadAssetAtPath<Material>(path);
        if(!mat) { mat=new Material(shader); AssetDatabase.CreateAsset(mat,path); }
        else mat.shader=shader;
        EditorUtility.SetDirty(mat);
        return mat;
    }
    private static Texture2D Tile(string label)
    {
        var tile=AssetDatabase.LoadAssetAtPath<Texture2D>(Art+label+".png");
        if(!tile)throw new InvalidOperationException("Missing "+label);
        return tile;
    }
    private static Texture3D Basin(string signature)
    {
        var doc=Read<Bulbs>("lamps");
        if(doc.signature!=signature || doc.voxels.Length!=3)throw new InvalidOperationException("Obsolete illumination survey");
        int x=doc.voxels[0],y=doc.voxels[1],z=doc.voxels[2];
        using var data=File.OpenRead("ArtSource/Foundry/Bathyal/Irradiance.gz");
        using var unpack=new GZipStream(data,CompressionMode.Decompress);
        using var stream=new MemoryStream();
        unpack.CopyTo(stream);
        var bytes=stream.ToArray();
        using var check=System.Security.Cryptography.SHA256.Create();
        string digest=BitConverter.ToString(check.ComputeHash(bytes)).Replace("-","").ToLowerInvariant();
        if(bytes.Length!=4*x*y*z || digest!=doc.sha256)throw new InvalidDataException("Damaged lighting field");
        const string path=Art+"Irradiance.asset";
        var map=AssetDatabase.LoadAssetAtPath<Texture3D>(path);
        if(!map)
        {
            map=new Texture3D(x,y,z,GraphicsFormat.R8G8B8A8_UNorm,TextureCreationFlags.None);
            AssetDatabase.CreateAsset(map,path);
        }
        if(map.width!=x || map.height!=y || map.depth!=z)throw new InvalidOperationException("Unexpected lighting dimensions");
        map.filterMode=FilterMode.Bilinear;
        map.wrapMode=TextureWrapMode.Clamp;
        map.SetPixelData(bytes,0);
        map.Apply(false,false);
        EditorUtility.SetDirty(map);
        return map;
    }
    private static Dictionary<string,Material> Materials(string signature)
    {
        var metal=Coated("DeepSteel");
        metal.SetTexture("_Stock",Stocks());
        metal.SetTexture("_Wear",Tile("Granules"));
        metal.SetTexture("_Enamel",Tile("Bristle"));
        metal.SetTexture("_Traction",Tile("Grip"));
        metal.SetTexture("_Footprint",Tile("Bearing"));
        metal.SetTexture("_Film",Tile("Film"));
        metal.SetTexture("_Sea",Tile("Current"));
        metal.SetTexture("_Basin",Basin(signature));
        metal.SetColor("_Signal",new Color(1,1,1,0));
        var dome=Coated("Dome");
        dome.SetTexture("_Wear",Tile("Granules"));
        dome.SetTexture("_Sea",Tile("Current"));
        var sky=Coated("BathyalSky",Sky);
        sky.SetTexture("_Trench",Tile("BathyalWater"));
        sky.SetTexture("_Sea",Tile("Current"));
        return new Dictionary<string,Material> {["Surface"]=metal,["Dome"]=dome,["Life"]=Coated("Pelagic")};
    }

    private static BathyalDeck.Drifter[] Stock(Transform root,Material mat)
    {
        var prototype=AssetDatabase.LoadAssetAtPath<GameObject>(Art+"Pelagic.fbx");
        var pieces=prototype.GetComponentsInChildren<MeshFilter>();
        var habitat=Read<Habitat>("shelf");
        if(habitat.swimmers.Length!=20)throw new InvalidOperationException("Habitat mismatch");
        return Array.ConvertAll(habitat.swimmers,stamp=>
        {
            var part=Array.Find(pieces,f=>f.name==stamp.part);
            if(!part)throw new InvalidOperationException("Missing swimmer "+stamp.part);
            var unit=new GameObject(stamp.source,typeof(MeshFilter),typeof(MeshRenderer));
            unit.transform.SetParent(root,false);
            unit.transform.SetPositionAndRotation(stamp.place,Quaternion.Euler(0,stamp.yaw,0)*part.transform.rotation);
            unit.transform.localScale=part.transform.lossyScale*stamp.radius;
            unit.GetComponent<MeshFilter>().sharedMesh=part.sharedMesh;
            var renderer=unit.GetComponent<MeshRenderer>();
            renderer.sharedMaterial=mat;
            renderer.shadowCastingMode=ShadowCastingMode.Off;
            renderer.receiveShadows=false;
            renderer.lightProbeUsage=LightProbeUsage.Off;
            renderer.reflectionProbeUsage=ReflectionProbeUsage.Off;
            return new BathyalDeck.Drifter { Body=renderer,IsSchool=stamp.part=="Dace",
                Motion=new Vector4(stamp.radius,stamp.phase,stamp.tint,stamp.yaw*Mathf.Deg2Rad) };
        });
    }
    private static Vector3[] AtPivot(Vector3[] feet)=>
        Array.ConvertAll(feet,p=>p+Vector3.up*NavMeshMovementAgent.PivotHeight);

    // Radial colliders are simple closed meshes. Axis Y, ordered by height.
    // The moving body stays below the maximum convex face count.
    private static Mesh Lathe(string id,int n,params Vector3[] stations)
    {
        string path=Art+id+".asset";
        var mesh=AssetDatabase.LoadAssetAtPath<Mesh>(path);
        if(!mesh)
        {
            mesh=new Mesh {name=id};
            AssetDatabase.CreateAsset(mesh,path);
        }
        mesh.Clear();
        int last=n*(stations.Length-1);
        Vector3[] pts=new Vector3[n*stations.Length];
        var indices=new List<int>(n*stations.Length*6);
        for(int r=0;r<stations.Length;r++)
        {
            Vector3 row=stations[r];
            for(int j=0;j<n;j++)
            {
                float a=j*2f*Mathf.PI/n;
                int at=r*n+j,next=r*n+(j+1)%n;
                pts[at]=new Vector3(row.x*Mathf.Cos(a),row.y,row.z*Mathf.Sin(a));
                if(r>0)indices.AddRange(new[]{at-n,at,next,at-n,next,next-n});
            }
        }
        for(int n0=1;n0<n-1;n0++)
            indices.AddRange(new[]{0,n0,n0+1,last,last+n0+1,last+n0});
        mesh.vertices=pts;
        mesh.triangles=indices.ToArray();
        mesh.RecalculateBounds();
        EditorUtility.SetDirty(mesh);
        return mesh;
    }
    private static void FitMotion(Transform root)
    {
        var shell=root.gameObject.AddComponent<MeshCollider>();
        shell.sharedMesh=Lathe("BellShell",16,new Vector3(.742f,-4.391f,.742f),new Vector3(1.65f,-3.868f,1.71f),
            new Vector3(3.005f,-3.064f,2.84f),new Vector3(4.084f,-1.694f,3.961f),
            new Vector3(4.442f,.206f,4.31f),new Vector3(3.932f,1.985f,3.84f),
            new Vector3(2.872f,3.178f,2.86f),new Vector3(1.142f,4.032f,1.098f));
        shell.convex=true;
        var cap=Lathe("Porthole",18,new Vector3(1.91f,-.291f,1.91f),new Vector3(1.941f,.124f,1.941f),
            new Vector3(1.356f,.219f,1.356f),new Vector3(.862f,.47f,.862f),new Vector3(.363f,.531f,.363f));
        void Box(Vector3 centre,Vector3 size)
        {
            var b=root.gameObject.AddComponent<BoxCollider>();
            b.center=centre; b.size=size;
        }
        for(int j=-1;j<=1;j+=2)
        {
            var eye=new GameObject(j<0?"Pressure port":"Access port").transform;
            eye.SetParent(root,false);
            eye.localPosition=new Vector3(.041f,-.121f,j*4.061f);
            eye.localRotation=Quaternion.Euler(j*90f,0,0);
            eye.gameObject.layer=root.gameObject.layer;
            var glass=eye.gameObject.AddComponent<MeshCollider>();
            glass.sharedMesh=cap;
            glass.convex=true;
            Box(new Vector3(j*1.713f,-3.981f,0),new Vector3(.584f,.481f,3.81f));
            for(int s=-1;s<=1;s+=2)
                Box(new Vector3(j*2.147f,-3.112f,s*2.364f),new Vector3(.621f,1.224f,.703f));
        }
        Box(new Vector3(0,4.931f,0),new Vector3(3.589f,.81f,.854f));
    }

    [MenuItem("Iron Tide Exclusion/Level/Rebuild Bathyal")]
    public static void Bake()
    {
        BathyalImport.Check();
        var survey=Read<Survey>("fabrication");
        var plan=Read<Layout>("survey");
        if(plan.version!=1 || plan.source!=survey.signature || plan.solids.Length<200 ||
           Vector3.Distance(plan.eye,BathyalDeck.ReferenceEye)>.0001f)
            throw new InvalidOperationException("Bathyal sources are out of sync");
        var coats=Materials(survey.signature);
        var root=new GameObject("BathyalDeck");
        try
        {
            Transform New(string id,Vector3 where,Transform owner=null)
            {
                var t=new GameObject(id).transform;
                t.SetParent(owner?owner:root.transform,false);
                t.localPosition=where;
                return t;
            }
            var site=root.AddComponent<BathyalDeck>();
            var model=(GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(Model));
            model.transform.SetParent(root.transform,false);
            var parts=new Dictionary<string,Renderer>();
            foreach(var renderer in model.GetComponentsInChildren<MeshRenderer>())
            {
                var cell=Array.Find(survey.cells,c=>c.name==renderer.name);
                renderer.sharedMaterial=coats[cell.surface];
                renderer.shadowCastingMode=cell.surface=="Surface"?ShadowCastingMode.On:ShadowCastingMode.Off;
                renderer.receiveShadows=cell.surface=="Surface";
                PrefabUtility.RecordPrefabInstancePropertyModifications(renderer);
                parts.Add(renderer.name,renderer);
            }
            var shell=parts["CanopyGlass"].GetComponent<MeshFilter>();
            var shade=New("Glass envelope",shell.transform.position);
            shade.rotation=shell.transform.rotation;
            shade.localScale=shell.transform.lossyScale;
            shade.gameObject.AddComponent<MeshCollider>().sharedMesh=shell.sharedMesh;
            var frame=New("Frame",Vector3.zero);
            var controls=new List<BoxCollider>(2);
            Mesh bottle=Lathe("Accumulator",18,new Vector3(1.28f,-2.168f,1.28f),new Vector3(1.247f,1.561f,1.247f),
                new Vector3(1.053f,1.949f,1.053f),new Vector3(.451f,2.213f,.451f));
            foreach(var solid in plan.solids)
            {
                var body=New(solid.id,solid.place,frame);
                body.gameObject.layer=solid.kind=="guard"?LayerMask.NameToLayer("Ignore Raycast"):RuntimeNavMeshBuilder.GeometryLayer;
                body.rotation=Quaternion.LookRotation(solid.forward,solid.up);
                if(solid.kind=="bottle")
                {
                    body.gameObject.AddComponent<MeshCollider>().sharedMesh=bottle;
                    continue;
                }
                var box=body.gameObject.AddComponent<BoxCollider>();
                box.size=solid.size;
                if(solid.kind=="switch")controls.Add(box);
            }
            var seat=New("Landing seat",plan.plinth,frame);
            seat.gameObject.layer=RuntimeNavMeshBuilder.GeometryLayer;
            seat.gameObject.AddComponent<MeshCollider>().sharedMesh=Lathe("PadShell",56,
                new Vector3(plan.radius,-.036f,plan.radius),new Vector3(plan.radius,.184f,plan.radius),
                new Vector3(plan.radius-.135f,plan.rise,plan.radius-.135f));
            var load=New("Bell carriage",plan.bell);
            load.gameObject.layer=RuntimeNavMeshBuilder.GeometryLayer;
            FitMotion(load);
            var supplies=Array.ConvertAll(plan.lockers,x=>
            {
                var anchor=New(x.place.x<0?"West stock":"East stock",x.place);
                anchor.localRotation=Quaternion.Euler(0,x.yaw,0);
                return anchor;
            });
            var guards=Array.ConvertAll(plan.guards,x=>new MareDeck.Patrol
            {
                id=x.id,type=Enum.Parse<EnemyType>(x.type),points=AtPivot(x.points)
            });
            var fans=Array.ConvertAll(new[]{0,1,2},i=>parts["Breather"+i].transform);
            for(int i=0;i<fans.Length;i++)
                if(Vector3.Distance(plan.vents[i],fans[i].position)>.0002f)throw new InvalidOperationException("Fan shaft mismatch");
            if(Vector3.Distance(parts["Wire"].transform.position,plan.drum)>.0002f ||
               Vector3.Distance(parts["Tackle"].transform.position,plan.axle)>.0002f)
                throw new InvalidOperationException("Cable anchor mismatch");
            var school=Stock(New("Water column",Vector3.zero),coats["Life"]);
            site.Author(New("Entry",plan.entry),supplies,guards,AtPivot(plan.reserves),plan.zones,
                load,parts["Bell"].transform,parts["Tackle"].transform,parts["Wire"].transform,
                fans,controls.ToArray(),parts["WinchLights"],plan.stroke,plan.tunnel,school);
            var saved=PrefabUtility.SaveAsPrefabAsset(root,Prefab);
            if(!saved)throw new InvalidOperationException("Could not save Bathyal deck");
            AssetDatabase.SaveAssets();
            Debug.Log($"BATHYAL_BAKE cells={parts.Count} fixtures={plan.solids.Length} school={school.Length} patrols={guards.Length} reserves={plan.reserves.Length}");
        }
        finally {Object.DestroyImmediate(root);}
    }
}
