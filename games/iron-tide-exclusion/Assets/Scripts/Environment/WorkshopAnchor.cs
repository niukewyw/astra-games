using UnityEngine;

// Repeated fixed modules pick up different wear from their installation position.
// Store that value once for moving hardware to prevent a sliding finish under travel.
internal static class WorkshopAnchor
{
    private static readonly int Datum=Shader.PropertyToID("_PatinaAnchor");
    internal static void Pin(Transform root)
    {
        if(!root)return;
        var block=new MaterialPropertyBlock();
        foreach(var renderer in root.GetComponentsInChildren<MeshRenderer>(true))
        {
            bool coated=false;
            foreach(var material in renderer.sharedMaterials)
                if(material && material.HasProperty(Datum)){coated=true;break;}
            if(!coated)continue;
            renderer.GetPropertyBlock(block);
            var p=renderer.transform.position;
            block.SetVector(Datum,new Vector4(p.x,p.y,p.z,1));
            renderer.SetPropertyBlock(block);
        }
    }
}
