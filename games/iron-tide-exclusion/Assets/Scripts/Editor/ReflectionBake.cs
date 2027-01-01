using System;
using System.IO;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Object=UnityEngine.Object;

/// <summary>Render physical work lamps and architecture into local cubemaps; movable weapons are never part of a bake.</summary>
public static class ReflectionBake
{
    private const string Output="Assets/Art/Reflections";
    private readonly struct Receiver
    {
        public readonly string key;
        public readonly Vector3 eye,size,center;
        public readonly float level;
        public readonly int order;
        public Receiver(string name,Vector3 eye,Vector3 span,float intensity,Vector3? origin=null,int order=1)
        {
            key=name;this.eye=eye;size=span;level=intensity;
            this.order=order;
            center=origin??eye;
        }
    }

    private static readonly Receiver[] Relay=
    {
        new("Hangar",new Vector3(-1.75f,2.15f,1.62f),new Vector3(40,7.9f,30),1.13f,new Vector3(0,3,0),0),
        new("Maintenance",new Vector3(-12.46f,2.05f,8.1f),new Vector3(14,7.6f,15.6f),1.37f,new Vector3(-12,3,6.7f)),
        new("Cables",new Vector3(-11.83f,2.09f,-7.82f),new Vector3(14,7.6f,16),1.29f,new Vector3(-12,3,-6.8f)),
        new("Pressure",new Vector3(.22f,2.26f,5.48f),new Vector3(14,7.6f,15.6f),1.2f,new Vector3(0,3,6.7f)),
        new("Intake",new Vector3(-2.53f,2.42f,-9.95f),new Vector3(14,7.6f,16),1.47f,new Vector3(0,3,-6.8f)),
        new("Archive",new Vector3(12,2.27f,7),new Vector3(14,7.6f,15.6f),1.19f,new Vector3(12,3,6.7f)),
        new("Exit",new Vector3(11.18f,2.49f,-8.1f),new Vector3(14,7.6f,16),1.27f,new Vector3(12,3,-6.8f)),
        new("Feed",new Vector3(-11.58f,2.42f,23.03f),new Vector3(14,7.7f,22),1.34f,new Vector3(-12,3,24.5f)),
        new("Recovery",new Vector3(-1.57f,2.37f,24.7f),new Vector3(14,7.7f,22),1.27f,new Vector3(0,3,24.5f)),
        new("Drain",new Vector3(11.62f,2.2f,25.7f),new Vector3(14,7.7f,22),1.36f,new Vector3(12,3,24.5f))
    };
    private static readonly Receiver[] Well=
    {
        new("Well",new Vector3(-4.1f,3.4f,-6.4f),new Vector3(40,20,40),1.1f,new Vector3(0,6.1f,0),0),
        new("East",new Vector3(13.7f,2.45f,4.3f),new Vector3(17,9,37),1.27f,new Vector3(10.4f,2.12f,0)),
        new("West",new Vector3(-13.7f,2.45f,4.3f),new Vector3(17,9,37),1.27f,new Vector3(-10.4f,2.12f,0)),
        new("Transfer",new Vector3(-2.94f,2.24f,-13.56f),new Vector3(17,8,11.5f),1.22f,new Vector3(0,2.1f,-12.3f)),
        new("Cap",new Vector3(-7.82f,7,4.63f),new Vector3(36,10,38),1.12f,new Vector3(0,9.2f,0))
    };
    private static readonly Receiver[] Pier=
    {
        new("Basin",new Vector3(-2.5f,3.17f,-5.17f),new Vector3(60,40,54),.79f,new Vector3(0,6.1f,0),0),
        new("West",new Vector3(-13.7f,2.45f,-9.16f),new Vector3(24,12,35),.86f,new Vector3(-15.4f,3.2f,-8)),
        new("East",new Vector3(18.88f,2.94f,-7.13f),new Vector3(24,12,35),.85f,new Vector3(15.4f,3.2f,-8)),
        new("Control",new Vector3(1.96f,4.98f,14.63f),new Vector3(54,21,21),.88f,new Vector3(0,4.4f,14))
    };

    [MenuItem("Iron Tide Exclusion/Lighting/Bake Helios reflections")]
    public static void Station()=>Bake("Helios",HeliosLayoutBaker.Path,Relay,StationLighting.Build);
    [MenuItem("Iron Tide Exclusion/Lighting/Bake tidal well reflections")]
    public static void Tide()=>Bake("Tide",TideLayoutBaker.AssetPath,Well,TideLighting.Build);
    [MenuItem("Iron Tide Exclusion/Lighting/Bake dock reflections")]
    public static void Mare()=>Bake("Mare",DockLayoutBaker.AssetPath,Pier,()=>
        new GameObject("Sky").AddComponent<MareLighting>().Illuminate());
    public static void All() {Station();Tide();Mare();}

    [MenuItem("Iron Tide Exclusion/Lighting/Rebuild station decks and all reflections")]
    public static void RefreshDecks()
    {
        ProjectBuilder.RebuildStation();
        DockLayoutBaker.Bake();
        TideLayoutBaker.Bake();
        AssetDatabase.SaveAssets();
        All();
    }

    private static void Bake(string id,string prefab,Receiver[] bounds,Action lighting)
    {
        var source=AssetDatabase.LoadAssetAtPath<GameObject>(prefab);
        if(!source)throw new InvalidOperationException("Rebuild deck before capturing: "+id);
        string path=Output+"/"+id;
        if(!AssetDatabase.IsValidFolder(Output))AssetDatabase.CreateFolder("Assets/Art","Reflections");
        if(!AssetDatabase.IsValidFolder(path))AssetDatabase.CreateFolder(Output,id);
        if(!Application.isBatchMode)
        {
            for(int i=0;i<SceneManager.sceneCount;i++)
            {
                var scene=SceneManager.GetSceneAt(i);
                if(scene.isDirty)throw new InvalidOperationException("Save edits before rendering a reflection set");
            }
        }
        var loaded=EditorSceneManager.GetSceneManagerSetup();
        int pixels=QualitySettings.pixelLightCount;
        float reach=QualitySettings.shadowDistance;
        var luminous=new Dictionary<Material,Material>();
        try
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
            QualitySettings.pixelLightCount=6;
            QualitySettings.shadowDistance=52f;
            lighting();
            var deck=(GameObject)PrefabUtility.InstantiatePrefab(source);
            foreach(var part in deck.GetComponentsInChildren<Renderer>())
            {
                GameObjectUtility.SetStaticEditorFlags(part.gameObject,StaticEditorFlags.ReflectionProbeStatic);
                if(id!="Helios") continue;
                // Expose white fluorescent highlights for the glossy convolution. Leave paint and signage alone.
                var slots=part.sharedMaterials;
                bool changed=false;
                for(int i=0;i<slots.Length;++i)
                {
                    var original=slots[i];
                    if(!original || !original.IsKeywordEnabled("_EMISSION") || !original.HasProperty("_EmissionColor"))continue;
                    if(!luminous.TryGetValue(original,out var swatch))
                    {
                        var c=original.GetColor("_EmissionColor");
                        if(c.maxColorComponent<.13f) continue;
                        float neutral=Mathf.Min(c.r,c.g,c.b)/Mathf.Max(.05f,c.maxColorComponent);
                        swatch=new Material(original){hideFlags=HideFlags.DontSave};
                        swatch.SetColor("_EmissionColor",c*Mathf.Lerp(1.06f,3.72f,neutral*neutral));
                        luminous.Add(original,swatch);
                    }
                    slots[i]=swatch;
                    changed=true;
                }
                if(changed)part.sharedMaterials=slots;
            }
            var root=new GameObject(id+"Reflections");
            // The capture object is independent of the custom probes, which remain disabled during sampling.
            var capture=new GameObject("Mirror ball").AddComponent<ReflectionProbe>();
            capture.mode=ReflectionProbeMode.Baked;
            capture.resolution=128;
            capture.hdr=true;
            capture.nearClipPlane=.08f;
            capture.farClipPlane=id=="Mare"?180:58;
            capture.shadowDistance=40;
            capture.cullingMask=~(1<<PrismRig.Layer);
            capture.clearFlags=id=="Mare"?ReflectionProbeClearFlags.Skybox:ReflectionProbeClearFlags.SolidColor;
            capture.backgroundColor=new Color(.125f,.13f,.145f);
            root.SetActive(false);
            foreach(var b in bounds)
            {
                capture.transform.position=b.eye;
                capture.center=b.center-b.eye;
                capture.size=b.size;
                string file=path+"/"+b.key+".exr";
                if(!Lightmapping.BakeReflectionProbe(capture,file)) throw new InvalidOperationException("Probe bake failed "+file);
                AssetDatabase.ImportAsset(file,ImportAssetOptions.ForceSynchronousImport);
                var cube=AssetDatabase.LoadAssetAtPath<Cubemap>(file);
                if(!cube || cube.width!=capture.resolution || cube.mipmapCount<7)
                    throw new InvalidOperationException($"Probe invalid {file} width={(cube?cube.width:0)}");
                var active=new GameObject(b.key).AddComponent<ReflectionProbe>();
                active.transform.SetParent(root.transform,false);
                active.transform.position=b.eye;
                active.mode=ReflectionProbeMode.Custom;
                active.customBakedTexture=cube;
                active.center=b.center-b.eye;
                active.size=b.size;
                active.boxProjection=id!="Mare";
                active.intensity=b.level*(id=="Helios"?1.19f:1f);
                active.importance=b.order;
                active.blendDistance=b.order==0?.2f:1.63f;
                Debug.Log($"REFLECT {id} {b.key} format={cube.format} mips={cube.mipmapCount} bytes={new FileInfo(file).Length}");
            }
            Object.DestroyImmediate(capture.gameObject);
            root.SetActive(true);
            if(!PrefabUtility.SaveAsPrefabAsset(root,"Assets/Resources/Station/"+id+"Reflections.prefab"))
                throw new IOException(id+" reflection field");
            AssetDatabase.SaveAssets();
            Debug.Log($"REFLECTION_PASS arena={id} count={bounds.Length} luminous={luminous.Count}");
        }
        finally
        {
            foreach(var material in luminous.Values)Object.DestroyImmediate(material);
            QualitySettings.pixelLightCount=pixels;
            QualitySettings.shadowDistance=reach;
            if(loaded.Length>0 && !string.IsNullOrEmpty(loaded[0].path))EditorSceneManager.RestoreSceneManagerSetup(loaded);
            else EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
        }
    }
}
