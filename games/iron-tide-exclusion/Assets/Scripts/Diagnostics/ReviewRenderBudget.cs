#if UNITY_EDITOR || TIDE_QA
using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UIElements;

/// <summary>Opt-in inspection for selected QA poses only. Logic probes have no graphics
/// device. Measurements and normal play never attach this component.</summary>
[DefaultExecutionOrder(31000)]
internal sealed class ReviewRenderBudget : MonoBehaviour
{
    private static ReviewRenderBudget current;
    private int keepUntil,cameras,since,interval,requested=-1,ready=-1,drawn;
    private Camera view;
    internal static Camera Only {get;set;}
    private int previousInterval,previousFps;
    private RenderTexture surface;
    private UIDocument[] panels;
    internal static float OutputAspect=>Offscreen ? current.surface.width/(float)current.surface.height : Screen.width/(float)Screen.height;
    private static bool Offscreen => current && current.surface;

    internal static void Attach(GameObject host,bool debrief=false)
    {
        if(!MissionSession.IsAutomated || SystemInfo.graphicsDeviceType==GraphicsDeviceType.Null || current)return;
        string[] argv=Environment.GetCommandLineArgs();
        int key=Array.IndexOf(argv,"-tidePreviewFps");
        if(key<0 || key+1>=argv.Length || !int.TryParse(argv[key+1],out int fps))return;
        if(!debrief && Array.IndexOf(argv,"-frameset")<0 && Array.IndexOf(argv,"-withdrawframes")<0 &&
            Array.IndexOf(argv,"-arenaview")<0 && Array.IndexOf(argv,"-titleview")<0 &&
            Array.IndexOf(argv,"-inspectprobe")<0 && Array.IndexOf(argv,"-mantleview")<0)return;
        var cap=host.AddComponent<ReviewRenderBudget>();
        current=cap;
        cap.view=PlayerController.Instance.PlayerCamera;
        cap.previousFps=Application.targetFrameRate;
        cap.previousInterval=OnDemandRendering.renderFrameInterval;
        Application.targetFrameRate=Mathf.Clamp(fps,24,45);
        cap.interval=Application.targetFrameRate;
        cap.since=Time.frameCount;
        Camera.onPreCull+=cap.Mark;
        if(Application.isBatchMode)
        {
            // A batch player may report the default 1280x720 desktop
            // despite -screen-width. Reference inspection uses the exact
            // design sheet film gate. This affects only requested offscreen poses.
            bool survey=Array.IndexOf(argv,"-tideSurvey")>=0 && Array.IndexOf(argv,"-arenaview")>=0;
            int page=Array.IndexOf(argv,"-pose");
            bool portrait=Array.IndexOf(argv,"-titleview")>=0 && page>=0 && page+1<argv.Length &&
                argv[page+1] is "d8front" or "d8back" or "d8field" or "d8open";
            int width=portrait?1024:survey?1672:Screen.width,height=portrait?1536:survey?941:Screen.height;
            int canvas=Array.IndexOf(argv,"-tideCanvas");
            if(!portrait && !survey && canvas>=0)
            {
                var dimensions=canvas+1<argv.Length?argv[canvas+1].Split('x'):Array.Empty<string>();
                if(dimensions.Length!=2 || !int.TryParse(dimensions[0],out width) || !int.TryParse(dimensions[1],out height) ||
                   width<800 || width>3840 || height<600 || height>2160 || width<height)
                    throw new ArgumentException("Expected -tideCanvas widthxheight");
            }
            cap.surface=new RenderTexture(width,height,24,RenderTextureFormat.ARGB32) {name="QA pose"};
            if(survey || portrait)cap.surface.antiAliasing=4;
            cap.surface.Create();
            cap.BindPanels();
            OnDemandRendering.renderFrameInterval=1;
        }
        else Request();
        Debug.Log($"INSPECTION_LIMIT cap={Application.targetFrameRate} stride={cap.interval} batch={Application.isBatchMode} docs={cap.panels?.Length}");
    }

    private void BindPanels()
    {
        panels=FindObjectsByType<UIDocument>(FindObjectsInactive.Include);
        foreach(var doc in panels) if(doc && doc.panelSettings && doc.panelSettings.targetTexture!=surface)
            doc.panelSettings.targetTexture=surface;
    }

    public static void Request()
    {
        if(!current)return;
        if(Offscreen && current.panels.Length<2)current.BindPanels();
        current.requested=Time.frameCount;
        current.keepUntil=Time.frameCount+1;
        OnDemandRendering.renderFrameInterval=1;
    }

    internal static bool Check(out string detail)
    {
        if(!Offscreen)return CaptureSurface.Check(out detail);
        detail=$"offscreen request={current.requested} ready={current.ready} panels={current.panels.Length}";
        if(current.ready!=current.requested || current.ready!=Time.frameCount)return false;
        var image=Read(out var signal,out _);
        Destroy(image);
        detail+=$" range={signal}";
        return signal.Useful;
    }

    // A deliberate offscreen inspection is not a presented backbuffer. Keep it
    // distinct in the logs, and never silently fall back on a failed live capture.
    internal static Texture2D Read(out FrameSignal signal,out string method)
    {
        if(!Offscreen)return CaptureSurface.Read(out signal,out method);
        if(current.ready!=current.requested || current.ready!=Time.frameCount)
            throw new InvalidOperationException($"Pose mismatch frame={Time.frameCount} request={current.requested} ready={current.ready}");
        method="offscreen";
        var previous=RenderTexture.active;
        var image=new Texture2D(current.surface.width,current.surface.height,TextureFormat.RGBA32,false);
        try
        {
            RenderTexture.active=current.surface;
            image.ReadPixels(new Rect(0,0,image.width,image.height),0,0,false);
            image.Apply(false,false);
            signal=FrameSignal.Measure(image.GetRawTextureData(),image.width,image.height);
            return image;
        }
        catch { Destroy(image); throw; }
        finally { RenderTexture.active=previous; }
    }

    private void Mark(Camera rendered)
    {
        if(rendered==view || rendered==OperatorCamera.Display(view))cameras++;
    }

    private void Update()
    {
        if(!surface && Time.frameCount>keepUntil && OnDemandRendering.renderFrameInterval!=interval)
            OnDemandRendering.renderFrameInterval=interval;
    }

    // The batch player has no swap chain. Draw the real active camera stack in
    // depth order once per request, before UI Toolkit draws to the same target.
    private void LateUpdate()
    {
        if(!surface || requested!=Time.frameCount)return;
        var stack=Camera.allCameras;
        Array.Sort(stack,(a,b)=>a.depth.CompareTo(b.depth));
        var previous=RenderTexture.active;
        try
        {
            RenderTexture.active=surface;
            GL.Clear(true,true,Color.black);
            int count=0;
            foreach(var lens in stack)
            {
                if((Only && lens!=Only) || lens.targetTexture || !lens.isActiveAndEnabled)continue;
                try { lens.targetTexture=surface; lens.Render(); count++; }
                finally { lens.targetTexture=null; }
            }
            if(count>0){ready=Time.frameCount;drawn++;}
        }
        finally { RenderTexture.active=previous; }
    }

    private void OnDestroy()
    {
        if(current!=this)return;
        Camera.onPreCull-=Mark;
        OnDemandRendering.renderFrameInterval=previousInterval;
        Application.targetFrameRate=previousFps;
        if(surface)
        {
            foreach(var doc in panels) if(doc && doc.panelSettings && doc.panelSettings.targetTexture==surface)
                doc.panelSettings.targetTexture=null;
            surface.Release();
            Destroy(surface);
        }
        Debug.Log($"INSPECTION_COST updates={Time.frameCount-since} mainCameraCulls={cameras} requestedViews={drawn}");
        Only=null;
        current=null;
    }
}
#endif
