using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object=UnityEngine.Object;

// The source stays editable as 116 closed parts. The FBX retains just one
// drawn ceramic/metal batch and three independently driven field components.
public static class K4Art
{
    private const string Art="Assets/Art/Armory/K4/";
    private const string Prefab="Assets/Resources/Station/K4.prefab";
    private static readonly Vector3 Core=new Vector3(.15809547f,.20076184f,.03419114f);

    [MenuItem("Iron Tide Exclusion/Art/Sync K4")]
    public static void Generate()
    {
        var template=Import();
        var root=new GameObject("K4");
        try
        {
            var model=(GameObject)PrefabUtility.InstantiatePrefab(template);
            model.transform.SetParent(root.transform,false);
            var meshes=new Dictionary<string,MeshRenderer>(4);
            int triangles=0;
            foreach(var part in model.GetComponentsInChildren<MeshRenderer>(true))
            {
                var mesh=part.GetComponent<MeshFilter>().sharedMesh;
                if(!mesh||mesh.subMeshCount!=1||!mesh.HasVertexAttribute(VertexAttribute.TexCoord0)||
                    !mesh.HasVertexAttribute(VertexAttribute.Normal))throw new InvalidOperationException("Incomplete K4 surface "+part.name);
                if(part.name=="K4_Shell"&&!mesh.HasVertexAttribute(VertexAttribute.Tangent))
                    throw new InvalidOperationException("Missing K4 chart tangents");
                meshes.Add(part.name,part);
                triangles+=(int)(mesh.GetIndexCount(0)/3);
            }
            if(meshes.Count!=4||triangles!=66364||model.GetComponentsInChildren<Collider>().Length!=0)
                throw new InvalidOperationException($"K4 import count {meshes.Count} / {triangles}");
            var star=meshes["K4_Star"];
            if(star.bounds.center.x<0f)
                model.transform.rotation=Quaternion.AngleAxis(180,Vector3.up)*model.transform.rotation;
            PrefabUtility.RecordPrefabInstancePropertyModifications(model.transform);
            var shell=meshes["K4_Shell"];
            var box=shell.bounds;
            if(Vector3.Distance(star.bounds.center,Core)>.00025f||Vector3.Distance(meshes["K4_Halo"].bounds.center,Core)>.00025f||
               Vector3.Distance(box.size,new Vector3(.650591f,.374717f,.275977f))>.0008f||Mathf.Abs(box.min.y)>.00015f)
                throw new InvalidOperationException($"K4 axis or conversion error {box} / {star.bounds.center}");
            foreach(var pair in meshes)
            {
                var id=pair.Key;
                var part=pair.Value;
                bool structure=part==shell;
                var mat=Coating(id,structure?"Surface":id=="K4_Halo"?"Lattice":"Ion");
                var tr=part.transform;
                float scale=tr.TransformVector(Vector3.right).magnitude;
                if(Mathf.Abs(scale-tr.TransformVector(Vector3.up).magnitude)>1e-5f||scale<1e-6f)
                    throw new InvalidOperationException("Nonmetric K4 import "+id);
                if(structure)
                {
                    mat.SetTexture("_MainTex",Stock("K4_Coat",true));
                    mat.SetTexture("_Response",Stock("K4_Response",false));
                    var origin=tr.InverseTransformPoint(Core);
                    mat.SetVector("_Core",new Vector4(origin.x,origin.y,origin.z,scale));
                    mat.SetVector("_Radial",tr.InverseTransformVector(new Vector3(.971342f,0,.237686f)).normalized);
                    mat.SetVector("_Vertical",tr.InverseTransformVector(Vector3.up).normalized);
                }
                else
                {
                    mat.SetFloat("_Unit",scale);
                    mat.SetFloat("_Discharge",0);
                    if(id!="K4_Halo")
                    {
                        mat.SetFloat("_Star",id=="K4_Star"?1:0);
                        mat.SetColor("_Color",id=="K4_Star"?new Color(1.28f,1.09f,.884f):new Color(.023f,.966f,.995f));
                    }
                }
                EditorUtility.SetDirty(mat);
                part.sharedMaterial=mat;
                part.shadowCastingMode=structure?ShadowCastingMode.On:ShadowCastingMode.Off;
                part.receiveShadows=structure;
                part.motionVectorGenerationMode=MotionVectorGenerationMode.Camera;
                PrefabUtility.RecordPrefabInstancePropertyModifications(part);
            }
            if(!PrefabUtility.SaveAsPrefabAsset(root,Prefab))throw new InvalidOperationException("K4 publication failed");
            AssetDatabase.SaveAssets();
            Debug.Log($"K4_READY parts={meshes.Count} triangles={triangles} shell={box} field={star.bounds.center}");
        }
        finally{Object.DestroyImmediate(root);}
    }

    private static GameObject Import()
    {
        const string path=Art+"K4.fbx";
        if(!(AssetImporter.GetAtPath(path) is ModelImporter fb))throw new InvalidOperationException("K4 FBX missing");
        if(fb.importAnimation||fb.addCollider||fb.importLights||fb.importCameras||fb.generateSecondaryUV||
           fb.materialImportMode!=ModelImporterMaterialImportMode.None||fb.importNormals!=ModelImporterNormals.Import||
           fb.importTangents!=ModelImporterTangents.CalculateMikk||fb.animationType!=ModelImporterAnimationType.None||
           fb.meshCompression!=ModelImporterMeshCompression.Off||fb.isReadable||!fb.preserveHierarchy)
        {
            fb.importAnimation=fb.addCollider=fb.importLights=fb.importCameras=fb.generateSecondaryUV=fb.isReadable=false;
            fb.preserveHierarchy=true;
            fb.materialImportMode=ModelImporterMaterialImportMode.None;
            fb.importNormals=ModelImporterNormals.Import;
            fb.importTangents=ModelImporterTangents.CalculateMikk;
            fb.animationType=ModelImporterAnimationType.None;
            fb.meshCompression=ModelImporterMeshCompression.Off;
            fb.SaveAndReimport();
        }
        var model=AssetDatabase.LoadAssetAtPath<GameObject>(path);
        if(!model)throw new InvalidOperationException("Unreadable K4 export");
        return model;
    }

    private static Material Coating(string surface,string program)
    {
        string path=Art+surface+".mat";
        var shader=AssetDatabase.LoadAssetAtPath<Shader>(Art+"K4"+program+".shader");
        if(!shader||ShaderUtil.ShaderHasError(shader))throw new InvalidOperationException("Cannot use K4"+program);
        var material=AssetDatabase.LoadAssetAtPath<Material>(path);
        if(!material)
        {
            material=new Material(shader){name=surface};
            AssetDatabase.CreateAsset(material,path);
        }
        material.shader=shader;
        return material;
    }

    private static Texture2D Stock(string label,bool sRGB)
    {
        string path=Art+label+".png";
        if(!(AssetImporter.GetAtPath(path) is TextureImporter input))throw new InvalidOperationException("Missing K4 texture "+label);
        var target=input.GetPlatformTextureSettings("Standalone");
        if(!target.overridden||target.format!=TextureImporterFormat.BC7||target.maxTextureSize!=4096||
           input.sRGBTexture!=sRGB||input.alphaIsTransparency||!input.mipmapEnabled||input.maxTextureSize!=4096||
           input.wrapMode!=TextureWrapMode.Clamp||input.isReadable||input.filterMode!=FilterMode.Trilinear)
        {
            target.overridden=true;target.maxTextureSize=4096;
            target.format=TextureImporterFormat.BC7;
            target.compressionQuality=70;
            input.textureType=TextureImporterType.Default;
            input.sRGBTexture=sRGB;
            input.mipmapEnabled=true;
            input.maxTextureSize=4096;
            input.alphaIsTransparency=input.isReadable=false;
            input.alphaSource=TextureImporterAlphaSource.FromInput;
            input.anisoLevel=6;
            input.filterMode=FilterMode.Trilinear;
            input.wrapMode=TextureWrapMode.Clamp;
            input.SetPlatformTextureSettings(target);
            input.SaveAndReimport();
        }
        return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }
}
