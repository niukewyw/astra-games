using UnityEngine;
using UnityEngine.Rendering;

/// <summary>Prefiltered local reflections baked from the actual station, with no runtime cubemap rendering.</summary>
public static class ReflectionField
{
    public static void Place(string location)
    {
        if(SystemInfo.graphicsDeviceType==GraphicsDeviceType.Null)return;
#if UNITY_EDITOR || TIDE_QA
        if(System.Array.IndexOf(System.Environment.GetCommandLineArgs(),"-withoutprobes")>=0)return;
#endif
        var map=Resources.Load<GameObject>("Station/"+location+"Reflections");
        if(map) Object.Instantiate(map);
    }
}
