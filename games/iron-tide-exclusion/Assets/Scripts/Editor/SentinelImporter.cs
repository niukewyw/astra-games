using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

/// <summary>The three exports share sockets. Lower LOD meshes use the same animated hierarchy and texture set.</summary>
public static class SentinelImporter
{
    private const string Source = "Assets/Art/Sentinels/";
    private const string Dest = "Assets/Resources/Station/";

    [MenuItem("Iron Tide Exclusion/Art/Sync sentinels")]
    public static void Generate()
    {
        var surface = StationArtImporter.Standard("SentinelSurface",Color.white,.5f,.6f,Color.white * 1.65f);
        StationArtImporter.AssignMaps(surface,Source+"Sentinel_Base.png",Source+"Sentinel_Metal.png",
            Source+"Sentinel_N.png",Source+"Sentinel_E.png");
        // The flying and walking units use one weathered trim sheet. The
        // pressure vent and glass latch keep their original emission channels.
        var patrol = StationArtImporter.Standard("SentinelPatrolSurface",Color.white,.5f,.6f,Color.white * 1.65f);
        StationArtImporter.AssignMaps(patrol,Source+"SentinelPatrol_Base.png",Source+"SentinelPatrol_Metal.png",
            Source+"SentinelPatrol_N.png",Source+"SentinelPatrol_E.png");
        Bake("Scout",patrol,13,33000,new Vector3(0,.456f,.394f),"DuctL");
        Bake("Guardian",patrol,19,54000,new Vector3(0,.46f,.474f),"ShoulderL");
        Bake("Hoist",patrol,25,71000,new Vector3(0,.199f,1.248f),"WeakL",5.4f);
        const string airframe=Dest+"LiftTuning.asset";
        var preset=AssetDatabase.LoadAssetAtPath<LiftTuning>(airframe);
        if(!preset)
        {
            preset=ScriptableObject.CreateInstance<LiftTuning>();
            AssetDatabase.CreateAsset(preset,airframe);
        }
        if(!preset.Valid) throw new InvalidOperationException("Invalid flight profile");
        TideEquipmentImporter.Install("TideVent",surface,2.4f,1.88f,.238f);
        TideEquipmentImporter.Install("TideLatch",surface,2.2f,2.45f,.646f);
        AssetDatabase.SaveAssets();
    }

    private static GameObject Asset(string name)
    {
        var fbx = AssetDatabase.LoadAssetAtPath<GameObject>(Source+name+".fbx");
        if (fbx == null) throw new InvalidOperationException("Missing sentinel source " + name);
        return fbx;
    }

    private static Dictionary<string,MeshFilter> Index(GameObject fbx, int count)
    {
        var map = new Dictionary<string,MeshFilter>();
        foreach (var part in fbx.GetComponentsInChildren<MeshFilter>(true))
        {
            if (!part.sharedMesh || part.sharedMesh.subMeshCount!=1 || !part.sharedMesh.HasVertexAttribute(VertexAttribute.TexCoord0))
                throw new InvalidOperationException("Missing mesh, UV or invalid slot count in "+fbx.name+"/"+part.name);
            map.Add(part.name,part);
        }
        if(map.Count!=count) throw new InvalidOperationException($"Mesh count {fbx.name} actual {map.Count} expected {count}");
        return map;
    }

    private static void Bake(string name, Material surface, int count, int triangleFloor, Vector3 reference, string anchor, float maxSize=3.7f)
    {
        var root = new GameObject("Sentry"+name);
        try
        {
            var model = (GameObject)PrefabUtility.InstantiatePrefab(Asset(name));
            model.transform.SetParent(root.transform,false);
            var transforms = model.GetComponentsInChildren<Transform>();
            var eye = Array.Find(transforms,x=>x.name=="EyeFocus");
            var left = Array.Find(transforms,x=>x.name==anchor);
            Debug.Log($"SENTINEL_SOCKET {name} eye={eye?.position:F4} left={left?.position:F4} root={model.transform.localEulerAngles}");
            if (!eye || !left || (eye.position-reference).sqrMagnitude > .001f || left.position.x>=-.1f)
                throw new InvalidOperationException("Axis, scale or pivot drift for "+name);
            var original = Index(model,count);
            var levels = new LOD[3];
            float[] transitions = {.20f,.077f,.009f};
            int previous = int.MaxValue;
            for (int level=0;level<3;level++)
            {
                var table = level==0 ? original : Index(Asset(name+"_LOD"+level),count);
                int tris=0;
                int index=0;
                var renderers = new Renderer[count];
                foreach (var pair in original)
                {
                    var primary = pair.Value;
                    var part = table[pair.Key];
                    var mesh = part.sharedMesh;
                    MeshRenderer renderer;
                    if (level==0)
                    {
                        renderer = primary.GetComponent<MeshRenderer>();
                    }
                    else
                    {
                        var source = primary.transform;
                        var target = new GameObject(pair.Key+"_LOD"+level);
                        target.transform.SetParent(source.parent,false);
                        target.transform.SetLocalPositionAndRotation(source.localPosition,source.localRotation);
                        target.transform.localScale = source.localScale;
                        target.AddComponent<MeshFilter>().sharedMesh=mesh;
                        renderer = target.AddComponent<MeshRenderer>();
                        var baseBounds = primary.GetComponent<MeshRenderer>().bounds;
                        if (Vector3.Distance(renderer.bounds.center,baseBounds.center)>.075f)
                            throw new InvalidOperationException($"LOD anchor moved for {target.name}, close={baseBounds.center:F4} distant={renderer.bounds.center:F4}");
                    }
                    renderer.sharedMaterial = surface;
                    renderer.shadowCastingMode = level<2 ? ShadowCastingMode.On : ShadowCastingMode.Off;
                    if (level==0) PrefabUtility.RecordPrefabInstancePropertyModifications(renderer);
                    tris += (int)mesh.GetIndexCount(0)/3;
                    renderers[index++]=renderer;
                }
                if (tris<=0 || tris>=previous || (level==0 && tris<triangleFloor))
                    throw new InvalidOperationException($"{name} invalid detail on level {level} ({tris} faces)");
                levels[level]=new LOD(transitions[level],renderers);
                previous=tris;
                Debug.Log($"SENTINEL_LOD {name} level={level} meshes={count} triangles={tris} threshold={transitions[level]}");
            }
            var group = root.AddComponent<LODGroup>();
            group.SetLODs(levels);
            group.RecalculateBounds();
            if (group.size<1f || group.size>maxSize) throw new InvalidOperationException("Invalid size "+group.size);
            if (!PrefabUtility.SaveAsPrefabAsset(root,Dest+root.name+".prefab"))
                throw new InvalidOperationException("Cannot save "+root.name);
        }
        finally { Object.DestroyImmediate(root); }
    }
}
