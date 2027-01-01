using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Object=UnityEngine.Object;

/// <summary>Pose the two actual F17 meshes without touching any live rig or shared asset.</summary>
internal static class OperatorExhibit
{
    [Serializable] private sealed class Sequence { public Entry[] parts=Array.Empty<Entry>(); }
    [Serializable] private sealed class Entry
    {
        public string name="";
        public Vector3 position=Vector3.zero;
        public Quaternion rotation=Quaternion.identity;
        public float axial=1;
    }

    public static Transform Create(Transform parent,PrismRig materialSource,int layer)
    {
        var body=Resources.Load<GameObject>("Station/FoundryShoreOperator");
        var grip=Resources.Load<GameObject>("OperatorGrip");
        var data=Resources.Load<TextAsset>("F17Relaxed");
        if(!body || !grip || !data)throw new InvalidOperationException("F17 display assets missing");
        var pose=JsonUtility.FromJson<Sequence>(data.text);
        if(pose.parts.Length!=47)throw new InvalidOperationException("Incomplete F17 neutral pose");
        var source=materialSource?materialSource.gameObject:Resources.Load<GameObject>("Station/PrismV2");
        var coatings=source.GetComponentsInChildren<SkinnedMeshRenderer>(true);
        // The cache is in model space. Apply it before parenting, independently
        // of where the exhibition booth has been placed in the scene.
        var root=new GameObject("F17").transform;
        root.gameObject.SetActive(false);
        try
        {
            var suit=Object.Instantiate(body,root,false);
            var gloves=Object.Instantiate(grip,root,false);
            var parts=new Dictionary<string,Transform>(64);
            foreach(var t in root.GetComponentsInChildren<Transform>(true))
            {
                t.gameObject.layer=layer;
                parts[t.name]=t;
            }
            var bind=new Quaternion[pose.parts.Length];
            for(int i=0;i<pose.parts.Length;i++)
            {
                if(!parts.TryGetValue(pose.parts[i].name,out var node))
                    throw new InvalidOperationException("Missing exhibit joint "+pose.parts[i].name);
                bind[i]=node.rotation;
            }
            // Cache is written root-first within each arm. FBX pre-rotation
            // stays in bind. Only the measured world-space delta is applied.
            for(int i=0;i<pose.parts.Length;i++)
            {
                var entry=pose.parts[i];
                var node=parts[entry.name];
                if(Mathf.Abs(entry.axial-1f)>.0001f)
                {
                    Vector3 up=Quaternion.Inverse(bind[i])*Vector3.up;
                    up=new Vector3(Mathf.Abs(up.x),Mathf.Abs(up.y),Mathf.Abs(up.z));
                    node.localScale=Vector3.Scale(node.localScale,Vector3.one+up*(entry.axial-1f));
                }
                node.SetPositionAndRotation(entry.position,entry.rotation*bind[i]);
            }
            foreach(var skin in gloves.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                var prior=Array.Find(coatings,c=>c.name==skin.name);
                if(!prior || !prior.sharedMaterial)throw new InvalidOperationException("Missing F17 hand coating "+skin.name);
                skin.sharedMaterials=prior.sharedMaterials;
                skin.updateWhenOffscreen=true;
                skin.shadowCastingMode=ShadowCastingMode.On;
                skin.receiveShadows=true;
            }
            foreach(var renderer in suit.GetComponentsInChildren<Renderer>(true))
            {
                renderer.shadowCastingMode=ShadowCastingMode.On;
                renderer.receiveShadows=true;
            }
            // Bind the virtual studio only on the exhibit's glass submesh.
            // The shared material and the live operator retain scene probes.
            var helmet=parts["Helmet"].GetComponent<MeshRenderer>();
            var studio=Shader.PropertyToID("_F17Studio");
            int slot=Array.FindIndex(helmet.sharedMaterials,m=>m && m.HasProperty(studio));
            if(slot>=0)
            {
                var block=new MaterialPropertyBlock();
                helmet.GetPropertyBlock(block,slot);
                block.SetFloat(studio,1f);
                helmet.SetPropertyBlock(block,slot);
            }
            root.SetParent(parent,false);
            root.gameObject.SetActive(true);
            return root;
        }
        catch
        {
            if(Application.isPlaying)Object.Destroy(root.gameObject);
            else Object.DestroyImmediate(root.gameObject);
            throw;
        }
    }
}
