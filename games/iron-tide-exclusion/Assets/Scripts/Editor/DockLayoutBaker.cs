using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using static HeliosLayoutBaker;
using Object=UnityEngine.Object;

/// <summary>One editable level, with distinct work sites and a raised north control deck.</summary>
public sealed class DockLayoutBaker
{
    public const string AssetPath="Assets/Resources/Station/MareDeck.prefab";
    private GameObject root;
    private Transform perimeter,yard,fixtures,gameplay;
    private Material foundation,apron,steel,amber;
    private readonly List<Transform> gantries=new List<Transform>(2);
    private readonly List<MareDeck.Patrol> patrols=new List<MareDeck.Patrol>();
    [MenuItem("Iron Tide Exclusion/Level/Rebuild generated Mare dock")]
    public static void Bake()
    {
        var author=new DockLayoutBaker();
        try {author.Compose();}
        finally {if(author.root) Object.DestroyImmediate(author.root);}
    }

    private Transform Module(string key,Transform parent,float x,float y,float z,float yaw=0)
    {
        var source=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Resources/Station/Foundry"+key+".prefab");
        if(!source) throw new InvalidOperationException("Missing Foundry"+key);
        var item=(GameObject)PrefabUtility.InstantiatePrefab(source);
        item.transform.SetParent(parent,false);
        item.transform.SetLocalPositionAndRotation(new Vector3(x,y,z),Quaternion.Euler(0,yaw,0));
        return item.transform;
    }
    private void Compose()
    {
        root=new GameObject("MareDeck");
        perimeter=Mark("01   Regolith and hull",root.transform,Vector3.zero);
        yard=Mark("02   Cargo apron",root.transform,Vector3.zero);
        fixtures=Mark("03   Gantries and flight systems",root.transform,Vector3.zero);
        gameplay=Mark("04   Deployment and dispatch",root.transform,Vector3.zero);
        steel=Material("FND_Steel");
        foundation=Material("FND_Gunmetal"); amber=Material("FND_Amber");
        apron=DeckSurface("Apron",new Color(.46f,.49f,.55f),2.4f,false);
        apron.SetFloat("_BaseSmoothness",.46f);
        Perimeter();
        Box(yard,"Pressure slab",0,-.68f,0,54,1.16f,48,apron);
        Box(yard,"Keel",0,-1.42f,0,53,.37f,47,foundation,false);
        // Lanes wrap the central work zone. The battery carriage runs between the two recessed rails.
        for(int side=-1;side<=1;side+=2)
        {
            Box(yard,"Load track",-13.6f+side*.60f,-.1075f,-3.18f,.231f,.018f,20.54f,Material("FND_Nickel"),false);
            Box(yard,"Power rail",-13.6f+side*.95f,-.097f,-3f,.135f,.022f,20f,steel,false);
            Box(yard,"Edge strip",-13.6f+side*1.14f,-.094f,-3f,.054f,.02f,20f,amber,false);
            for(int i=0;i<10;i++)
            {
                Box(yard,"Apron edge",side*24.7f,-.094f,i*4.6f-20.7f,.145f,.018f,3.85f,amber,false);
            }
        }
        Crane(-13.6f,5.6f);
        Crane(10.6f,4.47f);
        var west=Ship(-7.9f,-6.7f,0);
        Module("DockSkiffID72",west,0,0,0);
        var ship=Ship(10.6f,10.55f,0);
        var port=Module("DockPort",ship,0,0,0);
        Block(ship,"Passenger lock",2.30f,2.074f,.05f,.70f,2.32f,2.37f);
        Cover("Tarp","Arrival bunker",-4.9f,-16.4f,180);
        Cover("Reel","Deflector",4.05f,-13.3f,0);
        // The airlock and the service lane used to open simultaneously.
        // A canted screen leaves a walkable gap alongside the south reel.
        Cover("Shield","Intake baffle",5.6f,-7.87f,68);
        Cover("Shield","Service shield",14.4f,-9,90);
        Cover("Compressor","West pump",-19.1f,-7.62f,180);
        Cover("Compressor","Fueling bay",-17.85f,12.05f,180);
        Cover("Shield","Central lock",.38f,-3.2f,90);
        Cover("Reel","Central vent",3.95f,1.75f,0);
        Cover("Tarp","Starboard strip",23.55f,2.35f,90);
        Cover("Shield","Flight controls",11.6f,20.45f,180);
        // Functional coolant and service equipment shield both approaches to the eastern valve.
        ServiceBay(21.3f,-13.05f);
        Module("RescueCart",fixtures,-18.52f,-.1f,-16.3f,90);
        Block(yard,"Triage", -18.52f,.725f,-16.3f,1.27f,1.65f,2.39f);
        Module("Bench",fixtures,22.1f,-.1f,-15.3f,180);
        Block(yard,"Intake bench",22.1f,1.025f,-15.3f,2.9f,2.25f,1.18f);
        Module("Archive",fixtures,-22.8f,-.1f,9.4f,90);
        Block(yard,"Cargo records",-22.8f,1.15f,9.4f,1.18f,2.5f,1.9f);
        // Pump access, alternate sight lines and two traversable ramps to the dispatch perch.
        ObservationDeck();
        var pad=Module("ShorePlatform",fixtures,19.1f,-.1f,10.6f,180);
        Block(yard,"Airbridge",19.1f,.35f,10.6f,8,.9f,5);
        var approach=Mark("South boarding approach",yard,new Vector3(19.1f,0,6.56f));
        approach.localRotation=Quaternion.Euler(0,-90,0);
        Ramp("Boarding ramp",0,0,3.18f,.9f,3.5f,1,approach);
        Block(yard,"Loading bridge",14.04f,.70f,10.6f,2.32f,.2f,2.72f);
        Module("ShoreGangway",fixtures,14.04f,0,10.6f,180);
        Ramp("Apron access",24.66f,10.6f,3.18f,.9f,3.5f,-1);
        var spawn=Mark("South airlock",gameplay,new Vector3(0,.02f,-21.35f));
        spawn.rotation=Quaternion.Euler(0,6,0);
        var valve=Mark("Pressure relief",gameplay,new Vector3(21.3f,-.1f,-11.62f));
        var cart=Mark("Accumulator",gameplay,new Vector3(-13.6f,-.1f,-12.8f));
        cart.localRotation=Quaternion.Euler(0,180f,0);
        var stop=Mark("Cell cradle",gameplay,new Vector3(-13.6f,-.1f,6.16f));
        var tower=Mark("Dispatch console",gameplay,new Vector3(-6.8f,2.0f,19.4f));
        tower.localRotation=Quaternion.Euler(0,180f,0);
        var locker1=Mark("Supply West",gameplay,new Vector3(-23.35f,-.1f,-1.5f));
        locker1.localRotation=Quaternion.Euler(0,90,0);
        var locker2=Mark("Supply East",gameplay,new Vector3(22.56f,-.1f,17.8f));
        locker2.localRotation=Quaternion.Euler(0,-90,0);

        Patrol("Watch_First",EnemyType.Scout,8,-7,11,-13,11,-3);
        Patrol("Watch_Fuel",EnemyType.Guardian,20,-3,17,-8,23,-6);
        Patrol("Watch_Cargo",EnemyType.Scout,-19,-3,-16,-10,-22,1);
        Patrol("Watch_Gantry",EnemyType.Guardian,-11,9,-11,3,-16,9);
        Patrol("Watch_Airlock",EnemyType.Guardian,8,1,12,-3,4,-2);
        Patrol("Watch_Comms",EnemyType.Scout,-4,9,-11,11,1,12);
        Patrol("Watch_Pier",EnemyType.Scout,22,15,24,6,19,7);
        Patrol("Watch_Tail",EnemyType.Guardian,12,19,17,16,13,16);
        var candidates=Points(24,19,18,17,23,14,2,18,-3,9,-15,11,22,2,16,1,-2,2,
            -20,1,11,0,20,-4,-13,-5,16,-8,10,-13,-16,17,-21,11,5,21);
        var deck=root.AddComponent<MareDeck>();
        deck.Author(spawn,ship,new[]{valve,cart,tower},gantries.ToArray(),
            patrols.ToArray(),candidates,new[]{locker1,locker2});
        var cradle=Module("DockCradle",stop,0,0,0);
        // Verify the three visible hardware lights during baking. They do not track objectives.
        Part(pad,"Signal_Egress");
        Part(port,"Signal_DockPort");
        Part(cradle,"Signal_DockCradle");
        var hall=Module("ShoreTriage",fixtures,-23.65f,-.1f,-14.6f,90f);
        Block(hall,"Transfer gallery",0,1.98f,-5.18f,9.847f,4f,4.158f);
        Block(hall,"Medical canopy",0,3.348f,-1.06f,9.65f,1.123f,3.87f);
        for(int s=-1;s<=1;s+=2)
            Block(hall,"Examination jamb",-4.537f*s,1.54f,-2.044f,.587f,3.08f,2.271f);
        ApronDressing.Place(yard,fixtures);
        if (!PrefabUtility.SaveAsPrefabAsset(root,AssetPath)) throw new InvalidOperationException("Mare dock save failed");
        Debug.Log($"MARE_BAKED gantries={gantries.Count} patrols={patrols.Count} renderers={root.GetComponentsInChildren<Renderer>().Length} colliders={root.GetComponentsInChildren<Collider>().Length}");
    }

    private void Perimeter()
    {
        Module("ShoreOreLine",perimeter,32.75f,-.1f,0,-90);
        var traction=Module("ShoreTender",perimeter,32.75f,5.66f,-OreShuttle.Limit,-90);
        traction.gameObject.AddComponent<OreShuttle>();
        Module("ShorePier",perimeter,0,-.1f,0,180);
        Module("ShoreHead",perimeter,0,-.1f,-24);
        Module("ShoreWard",perimeter,-27.1f,-.1f,0,90);
        Module("ShoreExchange",perimeter,-13.6f,-.10f,33.7f,180);
        var terrain=Module("Mare",perimeter,0,-.08f,0);
        foreach(var piece in terrain.GetComponentsInChildren<MeshRenderer>())
        {
            piece.shadowCastingMode=ShadowCastingMode.Off;
            PrefabUtility.RecordPrefabInstancePropertyModifications(piece);
        }
        for(int i=-1;i<=1;i++)
        {
            Module("Scarp",perimeter,42f,-1.93f,-18*i,-90f);
            Module("Scarp",perimeter,18*i-7,-1.93f,-48.45f,0f);
        }
        for(int s=-1;s<=1;s+=2)
        {
            for(int i=-4;i<=4;i++)
            {
                // The rear lip meets a building at H-1 and the service crossing.
                bool flush=s<0 ? Mathf.Abs(i)==1 : i>=-3 && i<=-1;
                string span=i==0 && s<0 ? "DockAirlock" : flush ? "DockRailFlush" : "DockRail";
                Module(span,perimeter,6*i,-.1f,24*s,s>0 ? 180f:0f);
            }
            // Split the west rail at the two shoulders of the medical gallery.
            if(s<0)Module("DockWardRail",perimeter,-27,-.1f,-14.6f,90);
            for(int i=s<0?3:0;i<8;i++)
                Module("DockRail",perimeter,27*s,-.1f,i*6-21,-s*90);
            Module("DockKnee",perimeter,27*s,-.1f,-24,s<0?0:-90);
            Module("DockKnee",perimeter,27*s,-.1f,24,s<0?90:180);
            Block(perimeter,"Collision rail",0,.49f,s*23.93f,54,1.18f,.45f);
            Block(perimeter,"Collision rail",s*26.93f,.49f,0,.45f,1.18f,48);
        }
        Block(perimeter,"Habitat",0,2.27f,-24.91f,6,4.75f,2.66f);
    }

    private void Crane(float x,float z)
    {
        var crane=Module("DockCrane",fixtures,x,-.1f,z);
        if(x<0) Module("DockCraneID12",crane,0,0,0);
        gantries.Add(Part(crane,"DockTrolley").transform);
        foreach(int s in new[]{-1,1})
        {
            Block(yard,"Gantry footing",x+s*6,.58f,z,1.98f,1.36f,3.6f);
            Block(yard,"Gantry pillar",x+s*6,4.78f,z,1.45f,7.08f,2.84f);
        }
        Block(yard,"Gantry crossbar",x,9.61f,z,14,2.7f,2.8f);
    }

    private Transform Ship(float x,float z,float yaw)
    {
        var ship=Module("DockSkiff",fixtures,x,-.1f,z,yaw);
        // Narrow nose, pressure cabin, broad drive and separate aft nacelles.
        Block(ship,"Nose",0,1.24f,-4.95f,2.43f,1.61f,2f);
        Block(ship,"Cockpit",0,1.73f,-3.28f,3.49f,2.92f,1.42f);
        Block(ship,"Cabin",0,1.95f,-.53f,4.25f,3.74f,4.03f);
        Block(ship,"Propulsion",0,1.91f,3.12f,5.18f,3.6f,3.36f);
        for(int s=-1;s<=1;s+=2) Block(ship,"Nacelle",s*1.52f,1.84f,5.33f,1.55f,2f,1.19f);
        return ship;
    }

    private void ServiceBay(float x,float z)
    {
        // The operator stands in front of the V-17 receiver bank. The live valve is placed
        // by the mission, its two mating flange centres sit at +/-1.4, 1.343, 1.627 here.
        float center=z-.28f;
        Module("ShoreVessels",fixtures,x,-.1f,center);
        Block(yard,"Receiver skid",x,.107f,center-.22f,5.99f,.414f,1.81f);
        Block(yard,"Pressure vessels",x-.04f,2.38f,center-.244f,5.63f,4.62f,1.734f);
        Block(yard,"Blowdown service ledge",x,4.57f,center+.078f,5.982f,.164f,2.226f);
        for(int s=-1;s<=1;s+=2)
            Block(yard,"Valve manifold",x+1.89f*s,1.217f,center+1.206f,1.054f,2.572f,1.15f);
        void Head(float dx,float radius,float height)
        {
            var hook=Mark("Separator",yard,new Vector3(x+dx,(height+4.59f)*.5f,center-.25f));
            hook.gameObject.layer=RuntimeNavMeshBuilder.GeometryLayer;
            var body=hook.gameObject.AddComponent<CapsuleCollider>();
            body.radius=radius;
            body.height=height-4.59f;
        }
        Head(1.862f,.788f,6.44f);Head(.026f,.911f,8.36f);Head(-1.553f,.596f,5.46f);
    }

    private void ObservationDeck()
    {
        Block(yard,"Dispatch deck",-6.8f,.93f,18.6f,11.9f,2.14f,6.08f);
        Module("ShoreConsoleBase",fixtures,-6.8f,-.1f,18.6f,180);
        for(int side=-1;side<=1;side+=2)
        {
            Module("DockRail",fixtures,-6.8f+3*side,2f,21.52f,180);
            var shield=Module("DockBaffle",fixtures,-6.8f+4f*side,2f,15.84f);
            Block(shield,"Low firing rest",0,.35f,0,3.5f,.70f,.40f);
            for (int edge=-1;edge<=1;edge+=2)
                Block(shield,"Raised cheek",1.25f*edge,.86f,0,.68f,.32f,.40f);
            Ramp("Dispatch incline",-6.8f+side*9.46f,18.6f,7.21f,2.1f,4f,-side);
        }
        Block(yard,"Backstop",-6.8f,2.56f,21.5f,12,1.12f,.43f);
    }
    private void Ramp(string name,float x,float z,float width,float rise,float depth,int side,Transform parent=null)
    {
        parent=parent?parent:yard;
        float slope=Mathf.Atan(rise/width);
        float length=Mathf.Sqrt(width*width+rise*rise);
        var body=Block(parent,name,x,-.1f+rise*.5f-.125f*Mathf.Cos(slope),z,length,.25f,depth);
        body.transform.localRotation=Quaternion.Euler(0,0,side*slope*Mathf.Rad2Deg);
        // The model includes the pitch, half-thickness offset and ground runners.
        string shell=rise>1f?"ShoreIncline":"ShoreRamp";
        Module(shell,parent,x,-.1f,z,side>0 ? 0 : 180);
    }
    private void Cover(string equipment,string id,float x,float z,float yaw)
    {
        var guard=Module("Shore"+equipment,fixtures,x,-.1f,z,yaw);
        Block(guard,id,0,1f,0,5.49f,2f,.97f);
    }
    private void Patrol(string id,EnemyType type,params float[] xz)
        =>patrols.Add(new MareDeck.Patrol {id=id,type=type,points=Points(xz)});
    private static Vector3[] Points(params float[] xz)
    {
        var points=new Vector3[xz.Length/2];
        for(int i=0;i<points.Length;i++) points[i]=new Vector3(xz[2*i],.99f,xz[2*i+1]);
        return points;
    }
}
