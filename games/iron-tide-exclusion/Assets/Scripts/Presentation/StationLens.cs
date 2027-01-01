using UnityEngine;
using UnityEngine.Rendering;

/// <summary>World camera only. The late first-person lens and UI keep their own sharpness and exposure.</summary>
[RequireComponent(typeof(Camera)),DisallowMultipleComponent]
public sealed class StationLens : MonoBehaviour
{
    private static readonly int Step = Shader.PropertyToID("_Step");
    private static readonly int Glow = Shader.PropertyToID("_Glow");
    private static readonly int Grade = Shader.PropertyToID("_Grade");
    private static readonly int Sensor = Shader.PropertyToID("_Sensor");
    private static readonly int Chamber=Shader.PropertyToID("_Chamber");
    private static readonly int CameraPose=Shader.PropertyToID("_CameraPose");
    private Material filter;
    private Camera view;
    public bool Exterior { get; set; }
    public bool Ready => filter!=null;
    private void Awake()
    {
        view=GetComponent<Camera>();
        if (SystemInfo.graphicsDeviceType==GraphicsDeviceType.Null) {enabled=false;return;}
        var shader=Resources.Load<Shader>("Presentation/StationLens");
        if (!shader || !shader.isSupported)
        {
            Debug.LogWarning("World camera grading unavailable on this device");
            enabled=false;
            return;
        }
        filter=new Material(shader) {hideFlags=HideFlags.HideAndDontSave};
        view.depthTextureMode |= DepthTextureMode.Depth;
    }

    private void OnDestroy() { if (filter) Destroy(filter); }
    private void OnRenderImage(RenderTexture source,RenderTexture destination)
    {
        int tier=QualitySettings.GetQualityLevel();
        if (!filter || tier<=1) { Graphics.Blit(source,destination); return; }
        int w=Mathf.Max(2,source.width/4);
        int h=Mathf.Max(2,source.height/4);
        var a=RenderTexture.GetTemporary(w,h,0,RenderTextureFormat.ARGB32);
        var b=RenderTexture.GetTemporary(w,h,0,RenderTextureFormat.ARGB32);
        try
        {
            a.filterMode=b.filterMode=FilterMode.Bilinear;
            a.wrapMode=b.wrapMode=TextureWrapMode.Clamp;
            Graphics.Blit(source,a,filter,0);
            filter.SetVector(Step,new Vector4(1f/w,0f,0f,0f));
            Graphics.Blit(a,b,filter,1);
            filter.SetVector(Step,new Vector4(0f,1f/h,0f,0f));
            Graphics.Blit(b,a,filter,1);
            filter.SetTexture(Glow,a);
            float half=Mathf.Tan(.5f*view.fieldOfView*Mathf.Deg2Rad);
            filter.SetVector(Sensor,new Vector4(half*view.aspect,half,source.width,source.height));
            var well=MissionDirector.Instance ? MissionDirector.Instance.Tide : null;
            if(well)
            {
                filter.SetVector(Chamber,new Vector4(1,well.SynchronizationAge,well.Coil.y,Time.time));
                filter.SetMatrix(CameraPose,view.transform.localToWorldMatrix);
            }
            else filter.SetVector(Chamber,Vector4.zero);
            filter.SetVector(Grade,Exterior?new Vector4(.20f,1.08f,.16f,.96f):new Vector4(.37f,1.115f,.21f,1.02f));
            Graphics.Blit(source,destination,filter,tier>=3?2:3);
        }
        finally
        {
            filter.SetTexture(Glow,null);
            RenderTexture.ReleaseTemporary(b);
            RenderTexture.ReleaseTemporary(a);
        }
    }
}
