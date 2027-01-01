using System;
using UnityEngine;
using UnityEngine.Rendering;

public static class StratusLighting
{
    public static readonly Vector3 ToSun = new Vector3(1.19f,.944f,.869f).normalized;
    public static void Build()
    {
        var sky=Resources.Load<Material>("Station/StratusSky");
        if(!sky)throw new InvalidOperationException("Missing Stratus atmosphere");
        RenderSettings.skybox=sky;
        RenderSettings.ambientMode=AmbientMode.Trilight;
        RenderSettings.ambientSkyColor=new Color(.565f,.59f,.71f);
        RenderSettings.ambientEquatorColor=new Color(.501f,.54f,.631f);
        RenderSettings.ambientGroundColor=new Color(.441f,.338f,.301f);
        RenderSettings.reflectionIntensity=.45f;
        RenderSettings.fog=true;
        RenderSettings.fogMode=FogMode.ExponentialSquared;
        RenderSettings.fogColor=new Color(.735f,.756f,.826f);
        RenderSettings.fogDensity=.00567f;
        var rig=new GameObject("Stratus lighting").transform;
        var sun=StationLighting.Directional(rig,"Morning sun",new Color(1f,.891f,.806f),1.148f,
            ~(1<<PrismRig.Layer),Quaternion.LookRotation(-ToSun).eulerAngles);
        sun.shadows=LightShadows.Soft;
        sun.shadowStrength=.93f;
        sun.shadowBias=.018f;
        sun.shadowNormalBias=.166f;
        sun.shadowNearPlane=.18f;
        sun.shadowResolution=LightShadowResolution.VeryHigh;
        RenderSettings.sun=sun;
        // Warm return from the cloud tops opposite the sun. Kept nearly
        // horizontal so the apron still has only one dominant shadow.
        StationLighting.Directional(rig,"Reflected horizon",new Color(1f,.875f,.842f),.531f,
            ~(1<<PrismRig.Layer),Quaternion.LookRotation(new Vector3(-.272f,-.084f,1f)).eulerAngles);
        StationLighting.ModelLight(rig,sun);
    }
}
