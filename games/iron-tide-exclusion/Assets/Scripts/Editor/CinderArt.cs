using System;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

/// <summary>Build only the Cinder skin, sockets and rig. The encounter supplies hit volumes.</summary>
public static class CinderArt
{
    const string Art = "Assets/Art/Cinder/";
    const string Prefab = "Assets/Resources/Station/Cinder.prefab";

    [MenuItem("Iron Tide Exclusion/Art/Sync Cinder")]
    public static void Generate()
    {
        var source = Model();
        var material = Surface();
        var root = new GameObject("Cinder");
        try
        {
            var model = (GameObject)PrefabUtility.InstantiatePrefab(source);
            model.transform.SetParent(root.transform, false);
            var skins = model.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            if (skins.Length != 1 || model.GetComponentsInChildren<Collider>(true).Length != 0)
                throw new InvalidOperationException("Cinder requires one articulated surface and no authored colliders");
            var skin = skins[0];
            var bones = skin.bones;
            var mesh = skin.sharedMesh;
            if (bones.Length != 28 || Array.Exists(bones, b => !b) || !mesh || mesh.subMeshCount != 1 ||
                !mesh.HasVertexAttribute(VertexAttribute.TexCoord1) || !mesh.HasVertexAttribute(VertexAttribute.Tangent))
                throw new InvalidOperationException($"Incomplete Cinder skin or charts, received {bones.Length} joints");
            var triangles = mesh.GetIndexCount(0) / 3;
            if (triangles < 30000 || triangles > 38000)
                throw new InvalidOperationException("Unexpected Cinder triangle count " + triangles);

            // Fit the imported axes from independent bony spans. Their vertical
            // components cancel in the second equation, leaving pure +Z.
            Vector3 Pivot(string name)
            {
                var part = Array.Find(bones, t => t.name == name);
                if (!part) throw new InvalidOperationException("Cinder bind joint missing " + name);
                return part.position;
            }
            Vector3 lateral = Pivot("TibiaRF") - Pivot("TibiaLF");
            Vector3 dorsal = (Pivot("MiddleL") + Pivot("MiddleR")) * .5f;
            Vector3 facing = (Pivot("Cephalon") - Pivot("Coelom")) * .331f +
                             (dorsal - Pivot("Coelom")) * .189f;
            Quaternion basis = Quaternion.LookRotation(facing, Vector3.Cross(facing, lateral));
            model.transform.rotation = Quaternion.Inverse(basis) * model.transform.rotation;
            model.transform.position += new Vector3(0, .491f, 0) - Pivot("Coelom");
            PrefabUtility.RecordPrefabInstancePropertyModifications(model.transform);
            foreach (var animator in model.GetComponentsInChildren<Animator>(true)) Object.DestroyImmediate(animator);

            skin.sharedMaterial = material;
            skin.quality = SkinQuality.Bone2;
            skin.shadowCastingMode = ShadowCastingMode.On;
            skin.receiveShadows = true;
            skin.updateWhenOffscreen = false;
            // Maintain culling through an incline, cast, dive or fold even
            // without animation clips for Unity to infer these bounds from.
            Transform frame = skin.rootBone ? skin.rootBone : skin.transform;
            var bounds = skin.localBounds;
            for (int i = 0; i < 8; i++)
            {
                Vector3 p = new Vector3((i & 1) == 0 ? -.87f : .87f, (i & 2) == 0 ? -.46f : 1.29f,
                    (i & 4) == 0 ? -.98f : 1.15f);
                bounds.Encapsulate(frame.InverseTransformPoint(p));
            }
            skin.localBounds = bounds;
            PrefabUtility.RecordPrefabInstancePropertyModifications(skin);
            var rig = root.AddComponent<CinderRig>();
            rig.Author(skin);
            if (!rig.Bound || !PrefabUtility.SaveAsPrefabAsset(root, Prefab))
                throw new InvalidOperationException("Cinder prefab could not be saved");
            AssetDatabase.SaveAssets();
            Debug.Log($"CINDER_BAKED joints={bones.Length} tris={triangles} head={rig.Head.position:F4} mouth={rig.Mouth.position:F4} material={material.name}");
        }
        finally { Object.DestroyImmediate(root); }
    }

    static GameObject Model()
    {
        const string path = Art + "CinderBody.fbx";
        var importer = AssetImporter.GetAtPath(path) as ModelImporter;
        if (!importer) throw new InvalidOperationException("Missing source " + path);
        if (importer.animationType != ModelImporterAnimationType.Generic || importer.optimizeGameObjects ||
            importer.addCollider || importer.importAnimation || importer.importCameras || importer.importLights ||
            importer.generateSecondaryUV || !importer.preserveHierarchy ||
            importer.materialImportMode != ModelImporterMaterialImportMode.None ||
            importer.importTangents != ModelImporterTangents.CalculateMikk ||
            importer.importNormals != ModelImporterNormals.Import)
        {
            importer.animationType = ModelImporterAnimationType.Generic;
            importer.optimizeGameObjects = false;
            importer.preserveHierarchy = true;
            importer.importAnimation = false;
            importer.addCollider = false;
            importer.importLights = importer.importCameras = false;
            importer.generateSecondaryUV = false;
            importer.importTangents = ModelImporterTangents.CalculateMikk;
            importer.importNormals = ModelImporterNormals.Import;
            importer.materialImportMode = ModelImporterMaterialImportMode.None;
            importer.SaveAndReimport();
        }
        var model = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        if (!model) throw new InvalidOperationException("Invalid source " + path);
        return model;
    }

    static Material Surface()
    {
        const string path = Art + "CinderShell.mat";
        var program = AssetDatabase.LoadAssetAtPath<Shader>(Art + "CinderShell.shader");
        if (!program || ShaderUtil.ShaderHasError(program))
            throw new InvalidOperationException("CinderShell.shader failed");
        var pigment = StationArtImporter.Texture(Art + "CinderBase.png", false);
        var finish = StationArtImporter.Texture(Art + "CinderMatter.png", true);
        var normal = StationArtImporter.Texture(Art + "CinderNormal.png", true, true);
        if (!pigment || !finish || !normal) throw new InvalidOperationException("Incomplete Cinder surface");
        var coating = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (!coating)
        {
            coating = new Material(program) { name = "CinderShell" };
            AssetDatabase.CreateAsset(coating, path);
        }
        coating.shader = program;
        coating.SetTexture("_MainTex", pigment);
        coating.SetTexture("_Matter", finish);
        coating.SetTexture("_BumpMap", normal);
        coating.SetFloat("_Vital", 1);
        coating.SetFloat("_Pulse", 0);
        coating.SetFloat("_Threat", 0);
        EditorUtility.SetDirty(coating);
        return coating;
    }

    // Assumes the prefab is at the origin facing +Z. The concept is 1536x1024.
    public static void ConfigureReference(Camera camera)
    {
        var eye = new Vector3(-5.7704787f, .7298393f, 3.8455214f);
        var up = new Vector3(.0321151f, .9981729f, -.0511817f);
        var rotation = Quaternion.LookRotation(new Vector3(0, .347f, 0) - eye, up);
        camera.transform.SetPositionAndRotation(eye, rotation);
        camera.orthographic = false;
        camera.usePhysicalProperties = false;
        camera.aspect = 1.5f;
        camera.fieldOfView = 8.966901f;
        camera.nearClipPlane = .02f;
        camera.farClipPlane = 100;
    }
}
