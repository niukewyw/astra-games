using UnityEngine;
using UnityEngine.Rendering;

/// <summary>Light admitted by the shaft cap. Small, fixed maintenance lamps run down
/// the walls, separated from a cooler reflected fill over the sump.</summary>
public static class TideLighting
{
    // In a forward renderer, prioritize the key and the nearest lamp per object.
    // Additional point lights still supply vertex fill on the authored surfaces.
    public static void ApplyBudget()
    {
        QualitySettings.pixelLightCount=Mathf.Min(2,QualitySettings.pixelLightCount);
    }

    public static void Build()
    {
        // ReflectionBake reserves a higher per-pixel budget for its offline
        // captures. Only the playable scene needs the forward-pass cap.
        if(Application.isPlaying) ApplyBudget();
        var rig=new GameObject("Tidal Well worklights").transform;
        RenderSettings.ambientMode=AmbientMode.Trilight;
        RenderSettings.ambientSkyColor=new Color(.375f,.429f,.457f);
        RenderSettings.ambientEquatorColor=new Color(.203f,.235f,.266f);
        RenderSettings.ambientGroundColor=new Color(.129f,.157f,.173f);
        RenderSettings.reflectionIntensity=.71f;
        RenderSettings.fog=true;
        RenderSettings.fogMode=FogMode.ExponentialSquared;
        RenderSettings.fogColor=new Color(.155f,.221f,.257f);
        RenderSettings.fogDensity=.015f;
        var sun=StationLighting.Directional(rig,"Light well",new Color(.852f,.947f,1f),1.037f,
            ~(1<<PrismRig.Layer),new Vector3(68f,21f,0f));
        sun.shadows=LightShadows.Soft;
        sun.shadowResolution=LightShadowResolution.VeryHigh;
        sun.shadowStrength=.84f;
        sun.shadowBias=.018f;
        sun.shadowNormalBias=.27f;
        sun.shadowNearPlane=.115f;
        RenderSettings.sun=sun;
        QualitySettings.shadowDistance=48f;
        StationLighting.ModelLight(rig,sun);
        Color amber=new Color(1f,.578f,.263f),mint=new Color(.318f,.768f,.736f);
        void Lamp(string label,float x,float y,float z,Color tint,float intensity,float range)
            =>StationLighting.Pool(rig,label,new Vector3(x,y,z),tint,intensity,range);
        for(int side=-1;side<2;side+=2)
        {
            Lamp("Access",side*10.3f,3.5f,-12.5f,side<0?amber:mint,2.36f,9.6f);
            Lamp("Gaskets",side*15.7f,2.65f,6.76f,new Color(1f,.853f,.66f),2.41f,6.89f);
            Lamp("Valve service",side*16.2f,3.57f,-4.5f,amber,2.48f,7.81f);
            // On each gallery the low cyan service strip lights the run under
            // the girder. The high light rakes the long axis of the wet deck.
            Lamp("Reservoir indirect",side*6.42f,3.46f,-2.24f,new Color(.092f,.861f,.912f),3.56f,9.16f);
            Lamp("Upper stage",side*10.80f,9.33f,.23f,new Color(.746f,.851f,.947f),3.94f,10.95f);
            Lamp("Sump",side*8.13f,3.43f,6.72f,new Color(.156f,.765f,.864f),3.24f,9.54f);
        }
        Lamp("Drive coupling",9,10.95f,-17.04f,new Color(1,.716f,.429f),1.81f,6.5f);
        Lamp("Return coupling",-11.87f,10.17f,16.21f,new Color(1,.701f,.396f),2.49f,7.18f);
        Lamp("Inspection room",-19.10f,4.65f,6.30f,new Color(1,.844f,.685f),2.67f,5.65f);
        Lamp("Condensing plant",16.08f,8.94f,5.7f,new Color(.48f,.804f,.953f),2.1f,7.1f);
        Lamp("Intake",0,3.77f,-13.46f,new Color(.52f,.77f,1f),2.1f,9.4f);
        Lamp("Exit rail",0,9.83f,-13.46f,mint,2.25f,8.9f);
        Lamp("Car pit",-.72f,3.08f,19.12f,new Color(1f,.703f,.446f),2.81f,8.68f);
        Lamp("Lift marker",.31f,2.82f,16.94f,new Color(.833f,.896f,.936f),1.98f,6.48f);
        Lamp("Car landing",1.42f,8.93f,19.27f,new Color(.62f,.817f,1f),2.21f,8.37f);
        // Local reflection pools on the operating side of the three dark
        // workstations. The sun and gun light pass stay independent.
        void TaskLamp(string label,Vector3 at,Color tint,float intensity,float reach)
        {
            var lamp=StationLighting.Pool(rig,label,at,tint,intensity,reach);
            lamp.cullingMask &= ~(1<<PrismRig.Layer);
        }
        TaskLamp("Repair bench",new Vector3(9.557f,1.964f,-15.576f),
            new Color(1f,.889f,.742f),2.43f,2.47f);
        TaskLamp("Receiver readout",new Vector3(3.609f,2.274f,11.182f),
            new Color(1f,.863f,.693f),2.71f,4.72f);
        TaskLamp("Survey window reveal",new Vector3(-15.92f,3.497f,4.236f),
            new Color(.634f,.813f,.86f),1.82f,4.97f);
        TaskLamp("Separator corridor",new Vector3(-13.315f,2.125f,14.132f),
            new Color(.932f,.876f,.763f),1.89f,5.66f);
        // Separate cool glass and warm copper highlights at the two real rotor
        // centres. These occupy the existing fill budget, without extra shadows.
        TaskLamp("Armature",new Vector3(-1.22f,9.85f,-4.78f),new Color(.898f,.954f,1),3.48f,8.72f);
        TaskLamp("Slipring",new Vector3(-1.105f,7.54f,-4.65f),new Color(1,.878f,.774f),2.68f,7.51f);
        Lamp("Oculus diffuser",0,13.71f,0,new Color(.653f,.895f,1f),4.94f,11.95f);
        TaskLamp("Shaft return",new Vector3(-2.01f,3.13f,-5.12f),new Color(1,.851f,.723f),2.67f,8.32f);
    }
}
