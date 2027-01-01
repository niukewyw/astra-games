using System;
using UnityEditor;
using UnityEngine;
using Object=UnityEngine.Object;

/// <summary>Calibrate the pressure fixtures against their authored installation sockets.
/// Correct the import basis once, including a possible horizontal reflection, at bake time.</summary>
internal static class TideEquipmentImporter
{
    // Keep the authored transparent shader variant, but put the pressure glass
    // in its own asset. Rebuilds preserve references and never tint the sights.
    private static Material PressureGlass()
    {
        const string path="Assets/Art/Integrated/TideGlass.mat";
        var source=AssetDatabase.LoadAssetAtPath<Material>("Assets/Art/Integrated/PrismLens.mat");
        if(!source) throw new InvalidOperationException("Missing transparent material template");
        var glass=AssetDatabase.LoadAssetAtPath<Material>(path);
        if(!glass)
        {
            glass=new Material(source) {name="TideGlass"};
            AssetDatabase.CreateAsset(glass,path);
        }
        else
        {
            glass.shader=source.shader;
            glass.CopyPropertiesFromMaterial(source);
        }
        glass.SetColor("_Color",new Color(.19f,.48f,.53f,.238f));
        glass.SetFloat("_Glossiness",.88f);
        glass.SetFloat("_Metallic",.23f);
        EditorUtility.SetDirty(glass);
        return glass;
    }

    internal static void Install(string key,Material housing,float w,float h,float d)
    {
        // The Foundry cassette retains the calibrated Sentinel rig and atlas.
        // Keep the original export intact so its socket layout remains auditable.
        var file="Assets/Art/Foundry/Foundry"+key+".fbx";
        var asset=AssetDatabase.LoadAssetAtPath<GameObject>(file);
        if(!asset || !housing) throw new InvalidOperationException("Missing pressure fixture or surface at "+file);
        var lens=key=="TideLatch" ? PressureGlass() : null;
        var root=new GameObject(key);
        try
        {
            var basis=new GameObject("Housing").transform;
            basis.SetParent(root.transform,false);
            var mesh=(GameObject)PrefabUtility.InstantiatePrefab(asset);
            mesh.name=key;
            mesh.transform.SetParent(basis,false);
            var parts=mesh.GetComponentsInChildren<Transform>(true);
            Vector3 Socket(string socket)
            {
                var node=Array.Find(parts,t=>t.name==socket);
                if(!node) throw new InvalidOperationException("Missing "+key+"."+socket);
                return node.position;
            }
            var seat=Socket("Seat");
            var up=Socket("Up")-seat;
            var across=Socket("Across")-seat;
            var forward=Socket("Forward")-seat;
            if(Mathf.Abs(up.magnitude-1)>.002f || Mathf.Abs(forward.magnitude-1)>.002f || Mathf.Abs(across.magnitude-1)>.002f)
                throw new InvalidOperationException("Incorrect import scale "+key);
            var rotation=Quaternion.Inverse(Quaternion.LookRotation(forward,up));
            var reflection=Vector3.Dot(rotation*across,Vector3.right)<0f;
            var pivot=new GameObject("Calibration").transform;
            pivot.SetParent(root.transform,false);
            basis.SetParent(pivot,false);
            basis.SetLocalPositionAndRotation(-(rotation*seat),rotation);
            if(reflection) pivot.localScale=new Vector3(-1,1,1);
            if(Socket("Seat").magnitude>.001f || (Socket("Across")-Vector3.right).magnitude>.002f ||
                (Socket("Up")-Vector3.up).magnitude>.002f || (Socket("Forward")-Vector3.forward).magnitude>.002f)
                throw new InvalidOperationException("Installation basis is not orthonormal "+key);
            void Check(string label,Vector3 expected)
            {
                if((Socket(label)-expected).sqrMagnitude>.000004f)
                    throw new InvalidOperationException("Invalid pressure joint "+key+"."+label);
            }
            if(key=="TideLatch")
            {
                Check("Handle",new Vector3(0,.675f,.57f));
                Check("TubeL",new Vector3(-.31f,1.48f,.443f));
                Check("TubeR",new Vector3( .31f,1.48f,.443f));
                Check("ShieldL",new Vector3(-.269f,1.48f,.616f));
                Check("ShieldR",new Vector3( .269f,1.48f,.616f));
            }
            else
            {
                Check("JetL",new Vector3(-.626f,.862f,.222f));
                Check("JetC",new Vector3(0,.862f,.222f));
                Check("JetR",new Vector3( .626f,.862f,.222f));
                Check("WarningSource",new Vector3(.095f,1.718f,.237f));
                Check("Impact",new Vector3(0,.862f,4.5f));
            }
            var renderers=mesh.GetComponentsInChildren<MeshRenderer>();
            if(renderers.Length!=(key=="TideLatch"?14:10))
                throw new InvalidOperationException("Invalid cassette assembly "+key);
            Bounds bounds=default;
            int triangles=0,glass=0;
            foreach(var slot in renderers)
            {
                var data=slot.GetComponent<MeshFilter>().sharedMesh;
                if(!data || data.subMeshCount!=1 || !data.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.TexCoord0))
                    throw new InvalidOperationException("Incomplete UV or material slots "+key+"/"+slot.name);
                bool clear=slot.name=="GlassL_Mesh" || slot.name=="GlassR_Mesh" ||
                    slot.name=="ShardL_Mesh" || slot.name=="ShardR_Mesh";
                if(clear) glass++;
                slot.sharedMaterial=clear?lens:housing;
                PrefabUtility.RecordPrefabInstancePropertyModifications(slot);
                if(triangles==0) bounds=slot.bounds; else bounds.Encapsulate(slot.bounds);
                triangles+=(int)data.GetIndexCount(0)/3;
            }
            Debug.Log($"PRESSURE_BAKE {key} mesh={renderers.Length} tris={triangles} min={bounds.min:F3} max={bounds.max:F3} reflection={reflection} glass={glass}");
            if((bounds.min-new Vector3(-w*.5f,0,0)).magnitude>.045f ||
                (bounds.max-new Vector3(w*.5f,h,d)).magnitude>.045f || key=="TideLatch" && glass!=4)
                throw new InvalidOperationException("Incorrect fixture envelope "+key+" "+bounds);
            if(!PrefabUtility.SaveAsPrefabAsset(root,"Assets/Resources/Station/"+key+".prefab"))
                throw new InvalidOperationException("Failed to save "+key);
        }
        finally {Object.DestroyImmediate(root);}
    }
}
