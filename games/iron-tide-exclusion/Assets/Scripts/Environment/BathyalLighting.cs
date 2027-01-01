using System;
using UnityEngine;
using UnityEngine.Rendering;

public static class BathyalLighting
{
    private static readonly Vector3 Sunward=new Vector3(-.715f,.981f,-.43f).normalized;
    public static void Build()
    {
        var sky=Resources.Load<Material>("Station/BathyalSky");
        if(!sky)throw new InvalidOperationException("Missing ocean horizon");
        Shader.SetGlobalFloat("_BathyalTime",0);
        Shader.SetGlobalFloat("_BathyalStroke",0);
        RenderSettings.skybox=sky;
        RenderSettings.ambientMode=AmbientMode.Trilight;
        RenderSettings.ambientSkyColor=new Color(.397f,.561f,.647f);
        RenderSettings.ambientEquatorColor=new Color(.364f,.473f,.516f);
        RenderSettings.ambientGroundColor=new Color(.309f,.289f,.258f);
        RenderSettings.reflectionIntensity=.286f;
        RenderSettings.fog=true;
        RenderSettings.fogMode=FogMode.ExponentialSquared;
        RenderSettings.fogColor=new Color(.127f,.396f,.441f);
        RenderSettings.fogDensity=.00638f;
        var rig=new GameObject("Pressure hall lighting").transform;
        var sun=StationLighting.Directional(rig,"Surface shafts",new Color(.861f,.972f,1f),1.153f,
            ~(1<<PrismRig.Layer),Quaternion.LookRotation(-Sunward).eulerAngles);
        sun.shadows=LightShadows.Soft;
        sun.shadowStrength=.921f;
        sun.shadowBias=.017f;
        sun.shadowNormalBias=.16f;
        sun.shadowNearPlane=.171f;
        sun.shadowResolution=LightShadowResolution.VeryHigh;
        RenderSettings.sun=sun;
        StationLighting.Directional(rig,"Deck bounce",new Color(1f,.807f,.593f),.431f,
            ~(1<<PrismRig.Layer),Quaternion.LookRotation(new Vector3(-.276f,.139f,.977f)).eulerAngles);
        StationLighting.ModelLight(rig,sun);
    }
}
