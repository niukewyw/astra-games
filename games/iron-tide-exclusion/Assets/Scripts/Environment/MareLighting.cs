using UnityEngine;
using UnityEngine.Rendering;

/// <summary>One sun and an indirect cool fill. Shadow and sky directions match on the exterior.</summary>
public sealed class MareLighting : MonoBehaviour
{
    private Material vault;
    private Material previous;
    private bool prepared;
    internal static Vector3 Sun => new Vector3(-.62f,.42f,.59f).normalized;
    internal static Vector4 Rime
    {
        get
        {
            var axis=Quaternion.Euler(-34.5f,181.65f,0)*Vector3.forward;
            return new Vector4(axis.x,axis.y,axis.z,Mathf.Sin(4.12f*Mathf.Deg2Rad));
        }
    }

    private void Awake() => Illuminate();
    public void Illuminate()
    {
        if(prepared)return;
        prepared=true;
        var sun=Sun;
        var shader=Resources.Load<Shader>("Presentation/MareSky");
        previous=RenderSettings.skybox;
        if (shader && SystemInfo.graphicsDeviceType!=GraphicsDeviceType.Null)
        {
            vault=new Material(shader) {name="Aphelion"};
            vault.SetVector("_Sun",sun);
            var minerals=Resources.Load<Texture2D>("Presentation/RimeRelief");
            if(minerals)
            {
                vault.SetTexture("_RimeField",minerals);
                vault.SetVector("_Rime",Rime);
            }
            RenderSettings.skybox=vault;
        }
        RenderSettings.ambientMode=AmbientMode.Trilight;
        RenderSettings.ambientSkyColor=new Color(.44f,.495f,.657f);
        RenderSettings.ambientEquatorColor=new Color(.45f,.454f,.53f);
        RenderSettings.ambientGroundColor=new Color(.416f,.356f,.305f);
        RenderSettings.reflectionIntensity=.57f;
        RenderSettings.fog=true;
        RenderSettings.fogMode=FogMode.ExponentialSquared;
        RenderSettings.fogDensity=.0087f;
        RenderSettings.fogColor=new Color(.286f,.307f,.399f);
        var key=StationLighting.Directional(transform,"Orbital sunrise",new Color(1f,.695f,.398f),1.848f,
            ~(1<<PrismRig.Layer),Quaternion.LookRotation(-sun).eulerAngles);
        key.shadows=LightShadows.Soft;
        key.shadowStrength=.89f;
        key.shadowBias=.032f;
        key.shadowNormalBias=.27f;
        key.shadowNearPlane=.19f;
        key.shadowResolution=LightShadowResolution.VeryHigh;
        RenderSettings.sun=key;
        // Grazing bounce from the southeast pressure wall reaches the front
        // of each truss without desaturating the regolith or the apron's shadow.
        var bounce=StationLighting.Directional(transform,"Reflected starlight",new Color(1f,.719f,.488f),.838f,
            ~(1<<PrismRig.Layer),new Vector3(10f,-36f,0f));
        bounce.renderMode=LightRenderMode.ForceVertex;
        QualitySettings.shadowDistance=67f;
        StationLighting.ModelLight(transform,key);
        // Light follows the building apron and the marked bays. No extra shadow maps.
        StationLighting.Pool(transform,"Inspection bridge",new Vector3(-11.8f,7.32f,28.873f),new Color(.737f,.904f,1f),1.84f,8.8f);
        // One existing spill budget covers the two fixed plate lights. Their
        // emissive lenses are part of the gantry itself and cast no shadow map.
        StationLighting.Pool(transform,"06 load beam",new Vector3(7.889f,7.327f,.106f),new Color(1f,.724f,.485f),2.87f,9.06f)
            .cullingMask=~(1<<PrismRig.Layer);
        StationLighting.Pool(transform,"Cargo queue",new Vector3(-9.12f,5.21f,-11.34f),new Color(1f,.688f,.429f),3.43f,8.31f);
        StationLighting.Pool(transform,"Service drive",new Vector3(-14.14f,6.18f,2.94f),new Color(1f,.753f,.513f),3.47f,9.2f);
        StationLighting.Pool(transform,"Station guard",new Vector3(-2.76f,3.55f,-5.91f),new Color(1f,.701f,.482f),4.12f,9.23f)
            .cullingMask=~(1<<PrismRig.Layer);
        StationLighting.Pool(transform,"Valve manifold",new Vector3(20.63f,4.28f,-11.91f),new Color(.62f,.821f,.983f),2.02f,7.25f);
        StationLighting.Pool(transform,"Dispatch keys",new Vector3(-7.783f,4.482f,17.887f),new Color(.732f,.887f,1),2.55f,5.18f);
        // Pools graze the service face below its recessed work lights.
        for(int i=-1;i<=1;i++)
        {
            var luminaire=StationLighting.Pool(transform,"Dispatch lamps "+i,
                new Vector3(-6.75f+4.632f*i,1.754f,14.688f),new Color(.829f,.91f,1f),1.278f,3.657f);
            luminaire.cullingMask=~(1<<PrismRig.Layer);
        }
        StationLighting.Pool(transform,"East incline",new Vector3(2.72f,3.65f,17.294f),new Color(.982f,.787f,.534f),1.87f,5.443f);
        StationLighting.Pool(transform,"West incline",new Vector3(-16.364f,3.658f,18.447f),new Color(.767f,.882f,1f),1.68f,5.881f);
        StationLighting.Pool(transform,"Tooling",new Vector3(-4.53f,4.74f,-8.671f),new Color(1,.638f,.382f),4.18f,8.86f)
            .cullingMask=~(1<<PrismRig.Layer);
        StationLighting.Pool(transform,"Arrival",new Vector3(-.818f,4.647f,-19.791f),new Color(.623f,.827f,.936f),2.04f,9.26f);
        var examLight=new Color(.89f,.945f,1f);
        StationLighting.Pool(transform,"Trauma bay south",new Vector3(-22.349f,2.274f,-17.421f),examLight,1.88f,4.168f);
        StationLighting.Pool(transform,"Trauma bay north",new Vector3(-22.349f,2.274f,-11.78f),examLight,1.88f,4.168f);
        StationLighting.Pool(transform,"Exam lamp",new Vector3(-22.416f,2.301f,-14.6f),new Color(.747f,.891f,.992f),1.89f,4.036f);
        StationLighting.Pool(transform,"Ward sign",new Vector3(-22.26f,4.075f,-17.837f),new Color(.961f,.294f,.412f),.743f,2.884f);
        StationLighting.Pool(transform,"Launch umbilical",new Vector3(10.64f,4.11f,1.32f),new Color(1f,.852f,.672f),3.13f,10.5f);
        StationLighting.Pool(transform,"Pressure alert",new Vector3(0,3.54f,-21.45f),new Color(1,.36f,.09f),2.35f,7f);
    }
    private void OnDestroy()
    {
        if (vault && RenderSettings.skybox==vault) RenderSettings.skybox=previous;
        if (vault) Destroy(vault);
    }
}
