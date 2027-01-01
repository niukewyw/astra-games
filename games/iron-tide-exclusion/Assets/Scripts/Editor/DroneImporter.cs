using System;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object=UnityEngine.Object;

// The host's source FBX, animation layers and materials are left intact.
// The mender's two articulated light guides share the dynamic signal material.
public static class DroneImporter
{
    private const string Art="Assets/Art/Sentinels/";
    [MenuItem("Iron Tide Exclusion/Art/Sync drone modules")]
    public static void Generate()
    {
        var patrol=StationArtImporter.Standard("SentinelPatrolSurface",Color.white,.5f,.6f,Color.white*1.65f);
        StationArtImporter.AssignMaps(patrol,Art+"SentinelPatrol_Base.png",Art+"SentinelPatrol_Metal.png",
            Art+"SentinelPatrol_N.png",Art+"SentinelPatrol_E.png");
        var signal=StationArtImporter.Standard("DronePrism",new Color(.32f,.37f,.40f),.08f,.72f,Color.white);
        BracerArt.Generate();
        Bake(DroneRole.Mortar,patrol,signal,new Vector3(0,1.22f,.3f));
        Bake(DroneRole.Mender,patrol,signal,new Vector3(0,.144f,.354f));
        AssetDatabase.SaveAssets();
    }

    private static void Bake(DroneRole role,Material patrol,Material signal,Vector3 outlet)
    {
        string name="Drone"+role,path=Art+"Drones/"+role+".fbx";
        var asset=AssetDatabase.LoadAssetAtPath<GameObject>(path);
        if(!asset)throw new InvalidOperationException("Drone source not imported "+path);
        var root=new GameObject(name);
        try
        {
            var model=(GameObject)PrefabUtility.InstantiatePrefab(asset);
            model.transform.SetParent(root.transform,false);
            var parts=model.GetComponentsInChildren<Transform>(true);
            Transform Joint(string id) => Array.Find(parts,t=>t.name==id);
            var left=Joint("HitL");
            var right=Joint("HitR");
            var source=Joint("Outlet");
            if(!left || !right || !source || !Joint("DriveL") || !Joint("DriveR") ||
                !left.IsChildOf(Joint("DriveL")) || !right.IsChildOf(Joint("DriveR")) ||
                !Joint("Alarm_Mesh") || !Joint("Chassis_Mesh") || left.position.x>-.1f || right.position.x<.1f ||
                Vector3.Distance(source.position,outlet)>.003f)
                throw new InvalidOperationException($"Drone hinge, handedness or socket drift in {name}. Outlet {source?.position:F3}");
            var meshes=model.GetComponentsInChildren<MeshFilter>(true);
            int triangles=0;
            foreach(var part in meshes)
            {
                var mesh=part.sharedMesh;
                if(!mesh || mesh.subMeshCount!=1 || !mesh.HasVertexAttribute(VertexAttribute.TexCoord0) ||
                    !part.TryGetComponent<MeshRenderer>(out var renderer))
                    throw new InvalidOperationException("Drone missing mesh, slot or trim UV "+part.name);
                bool lens=part.name.StartsWith("Alarm",StringComparison.Ordinal);
                renderer.sharedMaterial=lens?signal:patrol;
                renderer.shadowCastingMode=lens?ShadowCastingMode.Off:ShadowCastingMode.On;
                triangles+=(int)mesh.GetIndexCount(0)/3;
            }
            int expected=role==DroneRole.Mender?6:4;
            if(meshes.Length!=expected || triangles<800 || triangles>18000 || model.GetComponentInChildren<Collider>(true))
                throw new InvalidOperationException($"Drone export outside budget {name} {meshes.Length} meshes {triangles} tris");
            PrefabUtility.SaveAsPrefabAsset(root,"Assets/Resources/Station/"+name+".prefab",out bool saved);
            if(!saved)throw new InvalidOperationException("Could not save drone "+name);
            Debug.Log($"DRONE_IMPORT name={name} meshes={meshes.Length} tris={triangles} outlet={source.position:F3}");
        }
        finally { Object.DestroyImmediate(root); }
    }
}
