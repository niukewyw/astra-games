using UnityEngine;
using UnityEngine.Rendering;

/// <summary>Indirect fill, louvered work lights and an independent equipment light.</summary>
public static class StationLighting
{
    private const int World = ~(1<<PrismRig.Layer);
    public static void Build()
    {
        RenderSettings.ambientMode=AmbientMode.Trilight;
        RenderSettings.ambientSkyColor=new Color(.293f,.333f,.384f);
        RenderSettings.ambientEquatorColor=new Color(.164f,.197f,.228f);
        RenderSettings.ambientGroundColor=new Color(.092f,.104f,.112f);
        RenderSettings.reflectionIntensity=.66f;
        RenderSettings.fog=true;
        RenderSettings.fogMode=FogMode.ExponentialSquared;
        RenderSettings.fogColor=new Color(.159f,.198f,.228f);
        RenderSettings.fogDensity=.0172f;

        var rig=new GameObject("Helios lighting").transform;
        var key=Directional(rig,"Roof diffuser",new Color(.88f,.926f,1f),.47f,World,new Vector3(54f,-26f,0f));
        key.shadows=LightShadows.Soft;
        key.shadowStrength=.75f;
        key.shadowBias=.025f;
        key.shadowNormalBias=.32f;
        key.shadowNearPlane=.17f;
        key.shadowResolution=LightShadowResolution.VeryHigh;
        RenderSettings.sun=key;
        ModelLight(rig);

        // Warm working areas are interrupted by long, dim runs of colder structure.
        var tungsten=new Color(1f,.729f,.495f);
        var porcelain=new Color(1f,.89f,.739f);
        var sky=new Color(.56f,.753f,1f);
        var hazard=new Color(1f,.386f,.158f);
        // The departure pool still covers the spawn. Its near edge now grazes
        // the front nickel ring and identity plate independently of the arm lamp.
        Canopy(rig,"Departure gantry",new Vector3(-2.9685f,5.312f,-8.5f),new Vector3(-1.22f,1.51f,-6.97f),
            new Color(1f,.929f,.84f),5.26f,10.6f,87,true,.097f);
        Canopy(rig,"Registry",new Vector3(13.4105f,5.312f,7.29f),new Vector3(12.7f,1,9.8f),sky,3.66f,11f,77,false,.076f);
        Canopy(rig,"Repair",new Vector3(-14.9685f,5.312f,7.29f),new Vector3(-13.16f,1f,10f),tungsten,4.81f,10.4f,79,true,.103f);
        // A grazing return from the west truss keeps the far winding, arm pivots
        // and roof ferrules separate from the wall in the deployment sightline.
        Canopy(rig,"West truss",new Vector3(-4.84f,5.26f,.24f),new Vector3(-1.37f,2.19f,-1.22f),
            porcelain,3.18f,10.05f,103);
        Canopy(rig,"Fuse lane",new Vector3(10.694f,6.427f,-3.7345f),new Vector3(11.5f,.4f,-4f),tungsten,4.27f,11.93f,73,false,.081f,1.15f);
        Canopy(rig,"Archive inspection",new Vector3(16.694f,6.427f,-9.7176f),new Vector3(18,1,-10.1f),porcelain,4.16f,11.6f,64,false,.096f,.61f);
        Canopy(rig,"North airlock",new Vector3(-1.306f,6.427f,6.2269f),new Vector3(0,1,8.8f),
            new Color(.762f,.886f,1f),4.87f,11.37f,64,false,.101f,1.15f);
        Canopy(rig,"Exit marker",new Vector3(11.58f,5.3f,-10.23f),new Vector3(12.12f,.812f,-10.177f),
            new Color(.675f,.937f,.963f),3.16f,9.05f,68);
        Pool(rig,"Lift tread",new Vector3(6.93f,2.69f,-11.35f),tungsten,1.13f,4.672f);
        // Grazing illumination picks out flange lips and the machine-turned cooling shroud.
        Pool(rig,"Intake spill",new Vector3(-2.33f,3.37f,-11.74f),sky,1.92f,4.94f);
        Pool(rig,"Intake foot light",new Vector3(-5.32f,1.38f,-11.32f),tungsten,.97f,4.32f);
        Pool(rig,"Pressure taps",new Vector3(-16.26f,3.46f,11.32f),porcelain,1.78f,4.79f);
        Pool(rig,"Locker soffit",new Vector3(-14.3f,2.75f,-7.34f),hazard,1.51f,7.35f);
        Pool(rig,"Pressure lock",new Vector3(0,3.45f,10.04f),tungsten,1.82f,7.17f);
        // Replace the heat-sink fill with the articulated task lamp. Its emitter
        // is 62 mm below the diffuser, on the west side of the dual winding.
        Canopy(rig,"Press task",new Vector3(-1.61f,3.834f,-2.44f),new Vector3(-.51f,1.002f,-1.357f),
            new Color(1f,.695f,.455f),5.38f,8.32f,126,mask:World);
        Pool(rig,"Maintenance",new Vector3(8.75f,3.8f,1.14f),porcelain,1.39f,9.1f);
        Pool(rig,"West service bay",new Vector3(-12.5f,3.31f,-10.23f),porcelain,1.76f,6.61f);
        // 62 mm below the physically modelled strip. The beam grazes the handles, not the aisle.
        var lockerLight = new Color(1f, .918f, .792f);
        Canopy(rig,"West locker task",new Vector3(-16.62f,2.22f,3.38f),
            new Vector3(-16.46f,1.07f,3.38f),lockerLight,1.59f,2.94f,92);
        Canopy(rig,"East locker task",new Vector3(16.62f,2.22f,-3.25f),
            new Vector3(16.46f,1.07f,-3.25f),lockerLight,1.59f,2.94f,92);
        Pool(rig,"Service inspection",new Vector3(-7.73f,1.99f,-11.91f),tungsten,.97f,2.91f);
    }

    private static void Canopy(Transform parent,string name,Vector3 point,Vector3 target,Color tint,
        float strength,float reach,float spread,bool shadows=false,float scatter=0,float board=0,int mask=~0)
    {
        var lamp=Pool(parent,name,point,tint,strength,reach);
        lamp.cullingMask=mask;
        lamp.type=LightType.Spot;
        lamp.transform.rotation=Quaternion.LookRotation((target-point).normalized);
        lamp.spotAngle=spread;
        lamp.innerSpotAngle=spread*.47f;
        if(scatter>0)
            WorkMist.Attach(lamp,board>0?Vector3.forward:Vector3.right,board>0?board:.88f,
                scatter,(point.y+.3f)/Mathf.Max(.75f,-lamp.transform.forward.y));
        if(!shadows)return;
        lamp.shadows=LightShadows.Soft;
        lamp.shadowCustomResolution=1024;
        lamp.shadowStrength=.73f;
        lamp.shadowBias=.032f;
        lamp.shadowNormalBias=.31f;
        lamp.shadowNearPlane=.17f;
    }

    public static void ModelLight(Transform rig,Light daylight=null)
    {
        Directional(rig,"Equipment key",daylight?daylight.color:new Color(.95f,.97f,1f),
            daylight?daylight.intensity*.72f:.51f,1<<PrismRig.Layer,
            daylight?daylight.transform.eulerAngles:new Vector3(53f,-42f,0f));
        Directional(rig,"Equipment edge",new Color(.57f,.74f,1f),.23f,1<<PrismRig.Layer,new Vector3(14f,152f,0f));
    }
    public static Light Directional(Transform parent,string id,Color tint,float strength,int mask,Vector3 angles)
    {
        var light=new GameObject(id).AddComponent<Light>();
        light.transform.SetParent(parent,false);
        light.type=LightType.Directional;
        light.cullingMask=mask;
        light.color=tint;
        light.intensity=strength;
        light.transform.rotation=Quaternion.Euler(angles);
        return light;
    }

    public static Light Pool(Transform parent,string id,Vector3 point,Color tint,float power,float range)
    {
        var light=new GameObject(id).AddComponent<Light>();
        light.transform.SetParent(parent,false);
        light.transform.position=point;
        light.type=LightType.Point;
        light.color=tint;
        light.intensity=power;
        light.cullingMask=~0;
        light.range=range;
        light.shadows=LightShadows.None;
        return light;
    }
}
