using System;
using UnityEngine;
using UnityEditor;

public static class TideSignalAuthoring
{
    const string Kit="Assets/Resources/Station/FoundryWaveReceiver.prefab";
    public static void Fit(Transform gallery)
    {
        var asset=AssetDatabase.LoadAssetAtPath<GameObject>(Kit);
        if(!asset)throw new InvalidOperationException("Missing Tidal Well receiver prefab");
        for(int side=-1;side<=1;side+=2)
        {
            var go=(GameObject)PrefabUtility.InstantiatePrefab(asset);
            go.name=side<0 ? "Hydrophone W" : "Hydrophone E";
            var t=go.transform;
            t.SetParent(gallery,false);
            t.SetLocalPositionAndRotation(new Vector3(10.46f*side,TideDeck.Gallery+.0006f,5.45f*side),
                Quaternion.Euler(0,-90*side,0));
            var renderers=go.GetComponentsInChildren<MeshRenderer>();
            var hand=Array.Find(renderers,r=>r.name=="Signal_Needle");
            var face=Array.Find(renderers,r=>r.name=="Signal_Receiver");
            if(!hand || !face || face.sharedMaterials.Length!=1)
                throw new InvalidOperationException("Missing meter pivot or emissive pickup");
            var p=t.InverseTransformPoint(face.transform.position);
            if(Mathf.Abs(p.y-1.459f)>.01f || p.z<.15f || p.z>.18f)
                throw new InvalidOperationException("Pickup frame error "+p.ToString("F4"));
            var body=go.AddComponent<BoxCollider>();
            body.center=new Vector3(0,1.46f,0);
            body.size=new Vector3(.823f,.47f,.31f);
            var unit=go.AddComponent<SignalReceiver>();
            unit.Author(side<0 ? SignalLink.West : SignalLink.East,hand.transform,face);
            PrefabUtility.RecordPrefabInstancePropertyModifications(t);
        }
    }
}
