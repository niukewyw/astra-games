using System;
using UnityEditor;
using UnityEngine;
using static HeliosLayoutBaker;

// The parallel openings connect the main hall to the cooling loop.
internal static class CryoLayout
{
    private const float Floor=-.10f;
    private const float Threshold=CryoRecovery.GatePlane;
    private const float Mid=24.5f;
    private const float Mouth=15f;

    private static Transform Unit(Transform parent,string name,float x,float z,float yaw=0,float y=Floor)
    {
        var source=Resources.Load<GameObject>("Station/Foundry"+name);
        if(!source)throw new InvalidOperationException("Missing station part "+name);
        var obj=(GameObject)PrefabUtility.InstantiatePrefab(source);
        obj.transform.SetParent(parent,false);
        obj.transform.localPosition=new Vector3(x,y,z);
        obj.transform.localRotation=Quaternion.Euler(0,yaw,0);
        return obj.transform;
    }

    public static void Bake(Transform parent,Material wall,Material frame)
    {
        var system=Mark("05  R04  Condensate recovery",parent,Vector3.zero);
        var root=system.gameObject.AddComponent<CryoRecovery>();
        Box(system,"NorthWall",0,2.8f,Threshold,24,6,1,wall,false);
        Block(system,"Pressure wall and inner jambs",0,2.8f,Threshold,27,6,1);
        var west=Portal(system,true);
        var east=Portal(system,false);
        for(int side=-1;side<=1;side+=2)
        {
            Box(system,"Portal return",side*18.5f,2.8f,Threshold,1,6,1,wall,false);
            Block(system,"Outer jamb",side*17.75f,2.8f,Threshold,2.5f,6,1);
            Block(system,"Airlock lintel",side*Mouth,4.25f,Threshold,3,3.10f,1);
        }

        var hall=Mark("Cold hall",system,Vector3.zero);
        var floor=DeckSurface("CondensateSteel",new Color(.353f,.408f,.421f),1.75f,false);
        floor.SetFloat("_BaseSmoothness",.6f);
        floor.SetVector("_GridOffset",new Vector4(.875f,0,0,0));
        floor.SetColor("_Trim",new Color(.177f,.582f,.495f));
        EditorUtility.SetDirty(floor);
        Box(hall,"Drain deck",0,-.6f,25,38,1,22,floor);
        Box(hall,"Bulkhead",0,2.8f,35.5f,38,6,1,wall);
        for(int side=-1;side<=1;side+=2)
        {
            Box(hall,"Pressure wall",side*18.5f,2.8f,Mid,1,6,21,wall);
            // The last panel stops at z=34.699, just in front of the north return.
            Unit(hall,side<0?"CryoRiser":"CryoCollector",side*17.97f,17.5f,-90f*side);
            Unit(hall,side<0?"CryoThroat":"CryoBleed",side*17.97f,Mid,-90f*side);
            Unit(hall,side<0?"CryoArrester":"CryoJacket",side*17.97f,31.35f,-90f*side);
            Box(hall,"Soffit cap",side*17.90f,6.70f,Mid,.50f,.42f,21.22f,wall,false);
            Box(hall,"Raised soffit",0,6.70f,Mid+side*10.46f,36,.42f,.52f,wall,false);
            Unit(hall,"CryoSideBeam",side*17.97f,Mid,-90f*side,5.145f);
            Unit(hall,"CryoLintel",0,Mid+side*10.495f,side>0?180:0,5.225f);
        }
        Unit(hall,"CryoMixer",-15,34.97f,180);
        Unit(hall,"CryoPlateBank",-9,34.97f,180);
        Unit(hall,"CryoLaboratory",0,34.97f,180);
        Unit(hall,"CryoBypass",9,34.97f,180);
        Unit(hall,"CryoSwitchback",15,34.97f,180);
        Unit(hall,"CryoReturn",-9,14.03f);
        Unit(hall,"CryoRelayBus",0,14.03f);
        Unit(hall,"CryoSieve",9,14.03f);
        for(int i=0;i<6;i++)
        {
            float x=6*i-15;
            Unit(hall,"CryoHeader",x,Mid,0,5.85f);
            if(Mathf.Abs(x)==9)Unit(hall,"CryoDrop",x,Mid,0,5.85f);
            for(int j=0;j<3;j++)
            {
                float z=17.5f+j*7;
                var panel=Unit(hall,"Ceiling",x,z,(i+j)%2==0?180:0,6.52f);
                panel.localScale=new Vector3(1,1,7f/8.5f);
            }
            for(int j=0;j<2;j++)Unit(hall,"Truss",x,19.25f+10.5f*j,0,5.43f);
        }

        var tanks=new[]{Tank(hall,-9,180),Tank(hall,9,0)};
        var feed=Regulator(hall,CryoRecovery.FeedBranch,-13.2f,30.8f,150);
        var drain=Regulator(hall,CryoRecovery.DrainBranch,13.2f,18.2f,-30);
        var sync=Regulator(hall,0,0,26.9f,180);
        var left=Mark("Inspection rail west",hall,new Vector3(-6,5.30f,29.75f));
        left.localRotation=Quaternion.Euler(0,204,0);
        var right=Mark("Inspection rail east",hall,new Vector3(6,5.30f,19.25f));
        right.localRotation=Quaternion.Euler(0,24,0);

        foreach(var hook in new[]{left,right})
        {
            var asset=Resources.Load<GameObject>("Station/SentryR04");
            if(!asset)throw new InvalidOperationException("Missing R-04 inspection head");
            var head=(GameObject)PrefabUtility.InstantiatePrefab(asset);
            head.transform.SetParent(hook,false);
            head.transform.SetLocalPositionAndRotation(Vector3.zero,Quaternion.identity);
            hook.gameObject.AddComponent<R04Pose>();
            hook.gameObject.AddComponent<CryoSentry>();
        }
        for(int sign=-1;sign<=1;sign+=2)
        {
            Guard(hall,sign<0?"CryoScavenge":"CryoGuard",14*sign,Mid+.18f*sign,90*sign);
            Guard(hall,sign<0?"CryoPurge":"CryoFins",4.1f*sign,Mid-1.9f*sign,180);
            // Keep the 16 mm drainage lip outside the sliding door pocket.
            Unit(hall,"CryoSill",Mouth*sign,14f);
        }
        Unit(hall,"CryoSignFeed",-13.50f,34.26f,180,2.76f);
        Unit(hall,"CryoDrainArm",12.82f,14.54f,0,2.73f);
        Unit(hall,"CryoSyncArm",0,29.18f,180,5.46f);
        Unit(hall,"CryoSignDrain",12.82f,14.54f,0,2.73f);
        Unit(hall,"CryoSignSync",0,29.18f,180,5.46f);
        // Working partitions at staggered depths break both direct sight lines. The center
        // remains accessible via the north loop or a more exposed crossing by the drains.
        Partition(hall,"CryoCascade",-4.25f,19.65f,0);
        Partition(hall,"CryoReceiver",4.25f,29.35f,180);
        Unit(hall,"Bench",1.8f,33.66f,180);
        Block(hall,"Cold-room repair bench",1.8f,1.025f,33.66f,2.9f,2.25f,1.18f);
        Unit(hall,"Archive",-2.1f,15.18f);
        Block(hall,"Coolant archive",-2.1f,1.15f,15.18f,1.9f,2.5f,1.18f);
        Unit(hall,"CryoTrolley",-11.1f,21.29f,150);
        var cart=Block(hall,"Maintenance trolley",-11.1f,.485f,21.29f,1.56f,1.17f,.84f);
        cart.transform.localRotation=Quaternion.Euler(0,150,0);
        Unit(hall,"CryoBreakbox",15,34.708f,180,1.43f);
        Unit(hall,"CryoHarness",15,34.708f,180);
        Block(hall,"Electrical cabinet",15,1.43f,34.402f,1.46f,1.28f,.6f);
        ColdLights(hall);
        root.Author(hall.gameObject,west,east,feed,drain,sync,tanks,new[]{left,right});
    }

    private static void Guard(Transform hall,string model,float x,float z,float yaw)
    {
        Unit(hall,model,x,z,yaw);
        var hit=Block(hall,"Coolant manifold",x,.52f,z,3.20f,1.24f,1);
        hit.transform.localRotation=Quaternion.Euler(0,yaw,0);
    }

    private static void Partition(Transform parent,string model,float x,float z,float yaw)
    {
        Block(parent,"Baffle",x,.90f,z,5.50f,2,1);
        Unit(parent,model,x,z,yaw);
    }

    private static Renderer Tank(Transform parent,float x,float yaw)
    {
        var vessel=Unit(parent,"CryoTank",x,Mid,yaw);
        var hit=Mark("Condenser pressure vessel",parent,new Vector3(x,Floor,Mid));
        hit.gameObject.layer=RuntimeNavMeshBuilder.GeometryLayer;
        hit.gameObject.AddComponent<MeshCollider>().sharedMesh=TankEnvelope();
        return Part(vessel,"Signal_CryoTank");
    }

    private static Mesh TankEnvelope()
    {
        const string file="Assets/Art/Integrated/CryoEnvelope.asset";
        var prototype=AssetDatabase.LoadAssetAtPath<Mesh>(file);
        if(prototype)return prototype;
        const int count=16;
        var verts=new Vector3[count*2+2];
        var faces=new int[count*12];
        int q=0;
        void Triangle(int a,int b,int c){faces[q++]=a;faces[q++]=b;faces[q++]=c;}
        verts[count*2+1]=Vector3.up*4.85f;
        for(int i=0;i<count;i++)
        {
            float theta=i*Mathf.PI*2/count;
            var rim=new Vector3(Mathf.Sin(theta),0,Mathf.Cos(theta))*1.738f;
            verts[i]=rim;
            verts[i+count]=rim+Vector3.up*4.85f;
            int j=(i+1)%count;
            Triangle(count*2,j,i);
            Triangle(count*2+1,i+count,j+count);
            Triangle(i,j,i+count);
            Triangle(j,j+count,i+count);
        }
        var mesh=new Mesh{name="Condenser shell",vertices=verts,triangles=faces};
        mesh.RecalculateBounds();
        AssetDatabase.CreateAsset(mesh,file);
        return mesh;
    }

    private static CryoRegulator Regulator(Transform parent,int circuit,float x,float z,float yaw)
    {
        var rig=Mark(circuit==0?"Coil calibrator":circuit==CryoRecovery.FeedBranch?"Feed":"Drain",
            parent,new Vector3(x,Floor,z));
        rig.localRotation=Quaternion.Euler(0,yaw,0);
        var device=rig.gameObject.AddComponent<CryoRegulator>();
        var cabinet=Unit(rig,"CryoCoupler",0,0,0,0);
        Unit(rig,circuit==0?"CryoSync":circuit==CryoRecovery.FeedBranch?"CryoFeed":"CryoDrain",0,0,0,0);
        Unit(rig,"CryoTail",0,0,0,0);
        Block(rig,"Distribution housing",0,.84f,0,1.1f,1.68f,.74f);
        Block(rig,"Cast ID",0,1.865f,-.03f,.934f,.38f,.42f);
        var wheel=Part(cabinet,"Valve_CryoRegulator").transform;
        device.Author(circuit,wheel,Part(cabinet,"Needle_CryoPressure").transform,Part(cabinet,"Signal_CryoPressure"));
        return device;
    }

    private static CryoAirlock Portal(Transform parent,bool entry)
    {
        var frame=Mark(entry?"R04 western access":"R04 eastern return",parent,
            new Vector3(entry?-Mouth:Mouth,Floor,Threshold));
        frame.localRotation=Quaternion.Euler(0,180,0);
        var unit=frame.gameObject.AddComponent<CryoAirlock>();
        var bezel=Unit(frame,"CryoFrame",0,0,0,0);
        var door=Unit(frame,"CryoLeaf",0,0,0,0);
        var left=Part(door,"Left_CryoLeaf").transform;
        var right=Part(door,"Right_CryoLeaf").transform;
        BoxCollider Seal(float x)=>Block(frame,"Leaf",x,1.4f,0,1.5f,2.8f,.23f).GetComponent<BoxCollider>();
        unit.Author(left,right,Seal(-.75f),Seal(.75f),Part(bezel,"Signal_CryoDoor"),entry);
        return unit;
    }

    private static void ColdLights(Transform hall)
    {
        var rig=Mark("Strip lighting",hall,Vector3.zero);
        var cool=new Color(.497f,.846f,.971f);
        var frost=new Color(.673f,.962f,.867f);
        var tungsten=new Color(1,.646f,.358f);
        void Downlight(string name,float x,float z,Color tint,float power,float drift)
        {
            var lamp=StationLighting.Pool(rig,name,new Vector3(x,5.313f,z),tint,power,10.4f);
            lamp.type=LightType.Spot;
            lamp.spotAngle=76;
            lamp.innerSpotAngle=31;
            lamp.transform.rotation=Quaternion.LookRotation(new Vector3(drift,-5,0));
            if(Mathf.Abs(x)<5 || Mathf.Abs(x)>13)return;
            lamp.shadows=LightShadows.Soft;
            lamp.shadowCustomResolution=768;
            lamp.shadowStrength=.77f;
            lamp.shadowBias=.035f;
            lamp.shadowNormalBias=.30f;
        }
        Downlight("Access", -14.97f,19.25f,cool,4.62f,1.0f);
        Downlight("West column",-8.97f,19.25f,frost,4.55f,-.6f);
        Downlight("East column",9.03f,29.75f,cool,5.06f,.6f);
        Downlight("Return",15.03f,29.75f,frost,3.84f,-.75f);
        Downlight("Sync panel",-2.97f,29.75f,cool,4.8f,2.15f);
        Downlight("Isolation",3.03f,19.25f,tungsten,3.78f,-1.4f);
        StationLighting.Pool(rig,"Feed cabinet",new Vector3(-12.46f,2.76f,29.08f),tungsten,1.95f,5.87f);
        StationLighting.Pool(rig,"Drain cabinet",new Vector3(12.4f,2.26f,19.73f),tungsten,2.44f,5.4f);
        StationLighting.Pool(rig,"Field meter",new Vector3(.38f,2.41f,25.01f),frost,1.32f,5.28f);
        StationLighting.Pool(rig,"Shell glint",new Vector3(-10.35f,2.27f,22.62f),cool,1.25f,4.54f);
        StationLighting.Pool(rig,"Return glint",new Vector3(10.35f,2.4f,26.45f),cool,1.32f,4.82f);
    }
}
