using UnityEngine;
using UnityEngine.Rendering;

/// <summary>A small-radius contact pass and a physical depth split between equipment and its work surface.</summary>
[RequireComponent(typeof(Camera)),DisallowMultipleComponent]
public sealed class InspectionLens : MonoBehaviour
{
    private static readonly int LensData=Shader.PropertyToID("_Lens");
    private static readonly int Defocus=Shader.PropertyToID("_Defocus");
    private Material finish;
    private Camera lens;
    public float Focus {get;set;}
    public float Inspection {get;set;}
    public bool TransparentSubject {get;set;}
    public bool DeepFocus {get;set;}

    private void Awake()
    {
        if(SystemInfo.graphicsDeviceType==GraphicsDeviceType.Null) {enabled=false;return;}
        lens=GetComponent<Camera>();
        lens.depthTextureMode|=DepthTextureMode.Depth;
        var shader=Resources.Load<Shader>("Presentation/InspectionLens");
        if(!shader || !shader.isSupported)
        {
            Debug.LogWarning("Using native workbench camera");
            enabled=false;
            return;
        }
        finish=new Material(shader){hideFlags=HideFlags.HideAndDontSave};
    }

    private void OnDestroy() { if(finish) Destroy(finish); }
    private void OnRenderImage(RenderTexture frame,RenderTexture output)
    {
        if(!finish) {Graphics.Blit(frame,output);return;}
        float slope=Mathf.Tan(.5f*lens.fieldOfView*Mathf.Deg2Rad);
        finish.SetFloat("_KeepField",TransparentSubject?1:0);
        finish.SetFloat("_Guide",DeepFocus?1:0);
        finish.SetVector(LensData,new Vector4(Focus,Inspection,slope*lens.aspect,slope));
        var layer=RenderTexture.GetTemporary(Mathf.Max(1,frame.width/3),Mathf.Max(1,frame.height/3),0,frame.format);
        try
        {
            layer.wrapMode=TextureWrapMode.Clamp;
            layer.filterMode=FilterMode.Bilinear;
            Graphics.Blit(frame,layer,finish,0);
            finish.SetTexture(Defocus,layer);
            Graphics.Blit(frame,output,finish,QualitySettings.GetQualityLevel()>=3?1:2);
        }
        finally
        {
            finish.SetTexture(Defocus,null);
            RenderTexture.ReleaseTemporary(layer);
        }
    }
}
