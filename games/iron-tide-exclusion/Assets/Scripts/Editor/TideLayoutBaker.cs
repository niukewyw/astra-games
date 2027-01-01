using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using static HeliosLayoutBaker;
using Object=UnityEngine.Object;

/// <summary>The lower ring has two service lanes and two shortcuts, with no navmesh
/// connection to the upper gantries. The hydraulic cradle carries the operator between them.</summary>
public sealed class TideLayoutBaker
{
    public const string AssetPath="Assets/Resources/Station/TideDeck.prefab";
    private const float Upper=TideDeck.Gallery;
    private const float CarZ=20.18f;
    private GameObject root;
    private Transform works,structure,lower,upper,fixtures;
    private readonly List<MareDeck.Patrol> guards=new List<MareDeck.Patrol>();
    private static readonly Quaternion Facing=Quaternion.Euler(0,180,0);
    [MenuItem("Iron Tide Exclusion/Level/Rebuild Tidal Well")]
    public static void Bake()
    {
        var job=new TideLayoutBaker();
        try { job.Build(); }
        finally { if(job.root) Object.DestroyImmediate(job.root); }
    }
    private static Transform Asset(string id,Transform parent,float x,float y,float z,float yaw=0)
    {
        string name=id=="TideLatch" || id=="TideVent"?id:"Foundry"+id;
        var item=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Resources/Station/"+name+".prefab");
        if(!item) throw new InvalidOperationException("Missing pressure asset "+name);
        var t=((GameObject)PrefabUtility.InstantiatePrefab(item)).transform;
        t.SetParent(parent,false);
        t.SetLocalPositionAndRotation(new Vector3(x,y,z),Quaternion.Euler(0,yaw,0));
        return t;
    }
    private static TideProfile Tuning()
    {
        const string path="Assets/Resources/Station/TideProfile.asset";
        var file=AssetDatabase.LoadAssetAtPath<TideProfile>(path);
        if(!file)
        {
            file=ScriptableObject.CreateInstance<TideProfile>();
            AssetDatabase.CreateAsset(file,path);
        }
        if(!file.Valid) throw new InvalidOperationException("Invalid pressure tuning");
        return file;
    }
    private void Build()
    {
        root=new GameObject("TideDeck");
        structure=Mark("01   Sump and lining",root.transform,Vector3.zero);
        lower=Mark("02   Service level",root.transform,Vector3.zero);
        upper=Mark("03   Condenser gallery",root.transform,Vector3.zero);
        fixtures=Mark("04   Pressure systems",root.transform,Vector3.zero);
        works=Mark("05   Stations",root.transform,Vector3.zero);
        Shell();
        Walkways();
        Dress();
        var spindle=Asset("TideSpindle",fixtures,0,-1.53f,0);
        // Independent risers seat on the stationary head and the oculus bearings.
        Asset("TideUmbilical",fixtures,0,10.43f,0);
        var car=Asset("TideLift",fixtures,0,0,CarZ);
        Asset("TideYoke",car,0,0,0);
        // A shrouded quartz lamp is clamped inside the rear rail. Its pool
        // stays on the hand guard over the full ascent, clear of the gun rig.
        var reading=StationLighting.Pool(car,"Plunger worklight",
            car.TransformPoint(new Vector3(1.553f,1.121f,1.489f)),
            new Color(1f,.823f,.651f),2.25f,2.68f);
        reading.cullingMask &= ~(1<<PrismRig.Layer);
        Asset("TideGuide",fixtures,0,0,CarZ);
        Landing("Lower landing",0);
        Landing("Upper landing",Upper);
        var valves=new Transform[4];
        var panels=new Transform[2];
        for(int i=0;i<=1;i++)
        {
            int sign=i==0?-1:1;
            for(int z=0;z<=1;z++)
            {
                valves[i*2+z]=Asset("TideVent",fixtures,17.66f*sign,0,-7.5f+z*6,-90*sign);
                Block(valves[i*2+z],"Pressure housing",0,.94f,.11f,2.4f,1.88f,.22f);
                // Offset all four seats 340 mm north, clear of the heater and
                // dryer nameplates. The low point clears full-height jumps.
                var header=Asset("TideManifold",valves[i*2+z],.34f*sign,3.26f,2.2005f,90);
                header.gameObject.AddComponent<TideManifold>();
            }
            panels[i]=Asset("TideLatch",fixtures,17.63f*sign,0,6.75f,-90*sign);
        }
        var kitA=Mark("Intake supply",works,new Vector3(-4.1f,0,-17.21f));
        var kitB=Mark("Hoist supply",works,new Vector3(4.25f,Upper,17.18f));
        kitB.localRotation=Facing;
        var spawn=Mark("Siphon descent",works,new Vector3(0,.075f,-15.5f));
        var pad=Asset("ShoreThreshold",upper,0,Upper,-15.37f,90);
        var door=Mark("Upper airlock",works,new Vector3(0,Upper+.09f,-15.55f));
        var zone=door.gameObject.AddComponent<BoxCollider>();
        zone.size=new Vector3(3.16f,.17f,2.35f);
        Guards();
        var deck=root.AddComponent<TideDeck>();
        // Both clamps have a millimetre of assembly clearance to the
        // bottom chord on all three bridge LODs.
        deck.AuthorPlant(Part(structure,"TideImpeller").transform,
            Asset("TideBankA",lower,-3.87f,3.38f,-9.17f,180),
            Asset("TideBankB",lower, 3.87f,3.38f,-9.17f,180));
        deck.Author(Tuning(),spawn,Part(spindle,"TideRingLow").transform,Part(spindle,"TideRingHigh").transform,car,
            valves,panels,new[]{kitA,kitB},Part(spindle,"Signal_TideSpindle"),Part(pad,"Signal_Egress"),guards.ToArray());
        TideSignalAuthoring.Fit(upper);
        BakeSummary(deck);
        if(!PrefabUtility.SaveAsPrefabAsset(root,AssetPath)) throw new InvalidOperationException("Tidal Well bake failed");
        AssetDatabase.SaveAssets();
    }
    private void Landing(string name,float height)
    {
        var post=Mark(name,root.transform,new Vector3(0,height+1.23f,17.962f));
        post.gameObject.AddComponent<BoxCollider>().size=new Vector3(2.73f,2.46f,.14f);
    }
    private void Sheet(Transform parent,float x,float y,float z,float yaw,float scale=1)
    {
        var slab=Asset("TideWall",parent,x,y,z,yaw);
        slab.localScale=new Vector3(scale,1,1);
    }
    private void Shell()
    {
        // Both storeys share the vertical cable chase. The service room
        // and compressor are closed geometry behind the original solid wall.
        void Bay(string model,float x,float z,float yaw,float width=1f)
        {
            var bay=Asset("Tide"+model,structure,x,0,z,yaw);
            if(width!=1f)bay.localScale=new Vector3(width,1,1);
            if(model!="Survey")return;
            foreach(var r in bay.GetComponentsInChildren<MeshRenderer>())
            {
                if(!r.sharedMaterial || r.sharedMaterial.name!="FND_CryoGlass")continue;
                r.shadowCastingMode=ShadowCastingMode.Off;
                PrefabUtility.RecordPrefabInstancePropertyModifications(r);
            }
        }
        Bay("Buttress",-18,-15,90);
        Bay("MainsA",-18,-6,90);
        Bay("Survey",-18,6,90);
        Bay("Exchange",-18,15,90);
        Bay("Exchange",18,-15,-90);
        Bay("MainsB",18,-6,-90);
        Bay("Condense",18,6,-90);
        Bay("Buttress",18,15,-90);
        Bay("Blank",-15,-18,0);
        Bay("Well",-9,-18,0);
        Bay("Buttress",-3,-18,0);
        Bay("Blank",3,-18,0);
        Bay("Drum",9,-18,0);
        Bay("Exchange",15,-18,0);
        for(int side=-1;side<=1;side+=2)
        {
            Bay(side<0?"Exchange":"Buttress",side*6,18,180);
            Bay(side<0?"Drum":"Well",side*12,18,180);
            Bay("Blank",side*16.5f,18,180,.5f);
            Bay("Blank",side*3.7f,20.72f,-90*side,.91f);
        }
        Bay("GaugeWall",0,23.42f,180);
        for(int side=-1;side<=1;side+=2)
        {
            Block(structure,"Installation wall",side*18.01f,6,0,.54f,12,36);
            Block(structure,"Hoist hall",side*10.5f,6,17.98f,15,12,.5f);
            Block(structure,"Hoist cheek",side*3.52f,6,20.71f,.39f,12,5.6f);
            Block(structure,"North jamb",side*2.17f,5,17.91f,1.6f,10,.28f);
        }
        Block(structure,"South lining",0,6,-18.03f,36,12,.56f);
        Block(structure,"Hoist enclosure",0,6,23.32f,7.1f,12,.46f);
        static void Diffuser(Transform unit)
        {
            foreach(var r in unit.GetComponentsInChildren<MeshRenderer>()) r.shadowCastingMode=ShadowCastingMode.Off;
        }
        for(int i=0;i<6;i++)
            for(int j=0;j<6;j++)
            {
                float x=-15+6*i,z=-15+6*j;
                if(Mathf.Abs(x)<6 && Mathf.Abs(z)<6) continue;
                float yaw=Mathf.Abs(x)>Mathf.Abs(z)?(x<0?90:270):(z>0?180:0);
                Diffuser(Asset((i*3+j)%4==1?"TideRoofLit":"TideRoof",structure,x,12,z,yaw));
            }
        Diffuser(Asset("TideOculus",structure,0,12,0));
        var cap=Asset("TideRoof",structure,0,12,20.8f);
        cap.localScale=new Vector3(1.25f,1,.94f);
        Diffuser(cap);
        // Separate plug and transfer interfaces share the original south wall.
        // The H-1 threshold clears the transfer pad by at least two millimetres.
        Asset("TideInlet",structure,0,0,-17.37f);
        Asset("TideTransfer",structure,0,Upper,-17.37f);
        Block(structure,"Airlock wall",0,5,-17.72f,6f,10,.85f);
        Reservoir();
    }
    private void Reservoir()
    {
        var shader=Shader.Find("Iron Tide Exclusion/Circulation");
        if(!shader) throw new InvalidOperationException("Missing coolant shader");
        const string path="Assets/Art/Integrated/Coolant.mat";
        var mat=AssetDatabase.LoadAssetAtPath<Material>(path);
        if(!mat)
        {
            mat=new Material(shader){name="Coolant"};
            AssetDatabase.CreateAsset(mat,path);
        }
        var skin=GameObject.CreatePrimitive(PrimitiveType.Quad);
        skin.name="Reclaimed coolant";
        skin.transform.SetParent(structure,false);
        skin.transform.SetLocalPositionAndRotation(new Vector3(0,-1.49f,0),Quaternion.Euler(90,0,0));
        skin.transform.localScale=new Vector3(12.5f,9.6f,1);
        var surface=skin.GetComponent<MeshRenderer>();
        surface.sharedMaterial=mat;
        surface.shadowCastingMode=ShadowCastingMode.Off;
        Object.DestroyImmediate(skin.GetComponent<Collider>());
        for(int side=-1;side<=1;side+=2)
        {
            Sheet(structure,side*6.15f,-6,0,-90*side,1.52f);
            for(int col=-1;col<=1;col+=2) Sheet(structure,col*3,-6,side*4.76f,side>0?180:0);
        }
        // Shootable silhouette. The synchronisation ray checks only fixed occlusion
        // geometry; the target's own rotor is deliberately outside the navmesh mask.
        var shell=Mark("Rotating exchanger",structure,new Vector3(0,4.38f,0));
        var barrel=shell.gameObject.AddComponent<CapsuleCollider>();
        barrel.height=13.4f; barrel.radius=2.64f;
    }
    private static void Floor(Transform parent,float x,float y,float z,int across,int deep)
    {
        for(int i=0;i<across;i++)
            for(int k=0;k<deep;k++)
                Asset("TideBridge",parent,x+(i-(across-1)*.5f)*6,y,z+(k-(deep-1)*.5f)*4.5f);
        Block(parent,"Bridge beams",x,y-.185f,z,across*6,.37f,deep*4.5f);
    }
    private void Rail(Transform parent,float x,float y,float z,float yaw,float width=6)
    {
        string model=width==1.5f?"TideRail15":width==4.5f?"TideRail45":width==6?"TideRail60":
            width==9?"TideRail90":throw new ArgumentOutOfRangeException(nameof(width));
        var rail=Asset(model,parent,x,y+.0006f,z,yaw);
        Block(rail,"Guard rail",0,.4894f,0,width,1.13f,.29f);
    }
    private void Walkways()
    {
        Floor(lower,0,0,-11.25f,6,3);
        Floor(lower,0,0,11.25f,6,3);
        Floor(upper,0,Upper,-13.5f,4,2);
        Floor(upper,0,Upper,13.5f,4,2);
        for(int side=-1;side<=1;side+=2)
        {
            Floor(lower,12*side,0,0,2,2);
            for(int z=-1;z<=1;z++)
            {
                Asset("TideBridge",upper,8.25f*side,Upper,z*6f,90);
                Asset("TideChase",upper,8.25f*side,Upper-.461f,z*6f,90);
                Rail(upper,6.08f*side,Upper,z*6f,90*side);
                Rail(upper,10.46f*side,Upper,z*6f,-90*side);
            }
            Block(upper,"Gallery beams",side*8.25f,Upper-.19f,0,4.5f,.38f,18f);
            for(int end=-1;end<=1;end+=2)
            {
                Rail(lower,side*3f,0,end*4.52f,end>0?0:180);
                Rail(upper,side*3f,Upper,end*9f,end>0?0:180);
                Rail(upper,side*11.25f,Upper,end*9f,end>0?0:180,1.5f);
                Rail(upper,side*11.97f,Upper,end*13.5f,-side*90,9f);
                Rail(lower,side*6.03f,0,end*2.25f,90*side,4.5f);
            }
            // A screened run of inlet pumps splits a dangerous outer lane from the inner gallery.
            for(int j=0;j<2;j++)
            {
                float z=-6.13f+j*6f;
                // The two pump trains separate the service lanes. Their
                // outer faces sit on shims cut to the actual deck rib pitch.
                string front=side<0 ? (j==0?"TideVolute":"TideHeater")
                                    : (j==0?"TideDryer":"TideDeoiler");
                Asset(front,lower,side*12.73f,0,z,90*side);
                string back=side<0 ? (j==0?"TideIntakeA":"TideCondenser")
                                   : (j==0?"TideIntakeB":"TideReturn");
                Asset(back,lower,side*12.28f,0,z,-90*side);
            }
            Block(lower,"Pump chase",side*12.5f,2.35f,-3.13f,1.1f,5.29f,12f);
            for(int j=-1;j<=1;j+=2)
            {
                // Steel rods wrap outside the tension flange and terminate
                // at the +/-12 roof lip. Two imposts support each girder end.
                Asset("TideBearing",lower,side*9.87f,.00045f,j*8.24f,side>0?0:180);
                Asset("TideTie",upper,side*10.564f,Upper,j*3f,90*side);
                Asset("TideHeader",upper,side*8.25f,Upper-.461f,j*9f,j>0?0:180);
                Block(lower,"Gallery support",side*9.87f,2.41f,j*8.24f,1.1f,4.84f,1.02f);
            }
        }
    }
    private void Shelter(string model,Transform parent,float x,float y,float z,float yaw)
    {
        var t=Asset(model,parent,x,y+.0006f,z,yaw);
        Block(t,"Shield",0,.3494f,0,3.51f,.7f,.39f);
        for(int s=-1;s<=1;s+=2) Block(t,"Shoulder",s*1.25f,.8394f,0,.68f,.32f,.37f);
    }
    private void Cabinet(string model,float x,float y,float z,float yaw)
    {
        // Plinth shoes were measured on these exact service panels. Keep
        // gameplay collision at its original position on both storeys.
        float seat=model=="Archive"?0f:.0006f;
        var t=Asset(model,y<1?lower:upper,x,y+seat,z,yaw);
        Block(t,"Archive cabinet",0,1.23f-seat,0,1.9f,2.46f,1.18f);
    }
    private void Dress()
    {
        Shelter("TideStop",lower,0,0,-10.15f,0);
        Shelter("TideDike",lower,7.77f,0,1.78f,0);
        Shelter("TideDike",lower,-7.86f,0,-1.31f,180);
        Shelter("TideTrap",lower,-4.2f,0,10.13f,-90);
        Cabinet("TideReserve",4.36f,0,9.41f,0);
        Cabinet("TideSampler",-10.2f,0,14.5f,90);
        Cabinet("TideRepair",10.4f,0,-15.64f,-90);
        Cabinet("TideRegulator",-16.8f,0,13.32f,90);
        Shelter("TideStop",upper,4.75f,Upper,14.68f,180);
        Shelter("TideStop",upper,-4.8f,Upper,14.66f,180);
        Cabinet("TideRefiner",-10.96f,Upper,-14.21f,90);
        Cabinet("Archive",10.94f,Upper,15.2f,-90);
        Shelter("TideCrib",upper,-5.75f,Upper,-14.01f,0);
        Shelter("TideCrib",upper,5.75f,Upper,-14.01f,0);
        Shelter("TideAnchor",upper,9.6f,Upper,-6.5f,90);
        Shelter("TideAnchor",upper,-9.6f,Upper,6.52f,-90);
    }
    private void Guards()
    {
        void Patrol(string id,EnemyType style,float height,params Vector2[] positions)
        {
            var route=Array.ConvertAll(positions,p=>new Vector3(p.x,height+1,p.y));
            guards.Add(new MareDeck.Patrol{id="Tide_"+id,type=style,points=route});
        }
        var watcher=EnemyType.Scout; var shield=EnemyType.Guardian;
        Patrol("Drain",watcher,0,new(-8.24f,3f),new(-8.25f,8.47f),new(-4.9f,6.4f));
        Patrol("Seal",watcher,0,new(8.2f,-3.3f),new(7.31f,-8.3f),new(8.8f,-5.1f));
        Patrol("Inlet",shield,0,new(15.5f,12.55f),new(8.13f,13.15f),new(15.65f,5.65f));
        Patrol("Intake",watcher,0,new(-15.47f,12.5f),new(-14.81f,5.25f),new(-10.3f,11.47f));
        Patrol("Gate",shield,0,new(3.1f,14.3f),new(2.4f,9.3f),new(-1.22f,12.8f));
        Patrol("Guide",watcher,Upper,new(-7.79f,11.5f),new(-7.65f,5.3f),new(-1.6f,11.65f));
        Patrol("Brush",watcher,Upper,new(8.13f,-1f),new(7.44f,6.4f),new(7.88f,1.3f));
        Patrol("Sealant",shield,Upper,new(0,-11.8f),new(5.73f,-10.86f),new(-6.43f,-11.83f));
    }
    private void BakeSummary(TideDeck deck)
    {
        var visuals=root.GetComponentsInChildren<MeshFilter>();
        long triangles=0;
        var materials=new HashSet<Material>();
        foreach(var f in visuals)
        {
            if(!f.sharedMesh) throw new InvalidOperationException("Missing mesh "+f.name);
            for(int i=0;i<f.sharedMesh.subMeshCount;i++) triangles+=f.sharedMesh.GetIndexCount(i)/3;
            foreach(var mat in f.GetComponent<MeshRenderer>().sharedMaterials)
            {
                if(!mat) throw new InvalidOperationException("Missing surface "+f.name);
                materials.Add(mat);
            }
        }
        Debug.Log($"TIDE_BAKE guards={deck.Guards.Length} meshes={visuals.Length} materials={materials.Count} triangles={triangles} fixtures={deck.Vents.Length+deck.Latches.Length}");
    }
}
