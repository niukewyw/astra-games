using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

/// <summary>Import the smelter as a connected courtyard. Visual FBX meshes
/// never become physics sources. Run StationArtImporter.Generate before Bake.</summary>
public static class ForgeLayoutBaker
{
    public const string Prefab = "Assets/Resources/Station/ForgeDeck.prefab";
    private const string Sky = "Assets/Resources/Station/ForgeSky.mat";
    private const string Art = "Assets/Art/Forge";
    private const string Coats = Art + "/Materials";
    private const string Metal = "Assets/Art/Integrated/FND_";

#pragma warning disable CS0649
    [Serializable] private sealed class Model
    {
        public string model, id;
        public Vector3 place;
        public float yaw;
    }
    [Serializable] private sealed class Solid
    {
        public string id;
        public Vector3 place, size;
        public float pitch;
    }
    [Serializable] private sealed class Post
    {
        public string id;
        public bool guardian;
        public Vector3[] points;
    }
    [Serializable] private sealed class Layout
    {
        public int version;
        public Model[] models, supplies;
        public Solid[] solids;
        public Post[] guards;
        public Vector3 entry;
        public Vector3[] reserves, zones;
    }
#pragma warning restore CS0649

    [MenuItem("Iron Tide Exclusion/Level/Rebuild Forge")]
    private static void Rebuild()
    {
        StationArtImporter.Generate();
        Bake();
    }

    private static Shader ShaderAsset(string name)
    {
        var shader = AssetDatabase.LoadAssetAtPath<Shader>(Art + "/" + name + ".shader");
        if (!shader || ShaderUtil.ShaderHasError(shader))
            throw new InvalidOperationException("Missing or invalid Forge shader " + name);
        return shader;
    }

    private static Material GetMaterial(string path, Shader shader)
    {
        var result = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (!result)
        {
            result = new Material(shader) { name = Path.GetFileNameWithoutExtension(path) };
            AssetDatabase.CreateAsset(result, path);
        }
        if (result.shader != shader) result.shader = shader;
        EditorUtility.SetDirty(result);
        return result;
    }

    private static Dictionary<string, Material> Surfaces()
    {
        if (!AssetDatabase.IsValidFolder(Coats)) AssetDatabase.CreateFolder(Art, "Materials");
        var sky = GetMaterial(Sky, ShaderAsset("ForgeSky"));
        sky.SetVector("_Planet", new Vector4(-.45f, .199f, 1f, .0768f));
        sky.SetColor("_Dusk", new Color(.139f, .199f, .351f));
        sky.SetColor("_Night", new Color(.009f, .056f, .139f));
        var palette = new Dictionary<string, Material>(StringComparer.Ordinal);
        Material Register(string name, Shader shader)
        {
            string key = "FG_" + name;
            var mat = GetMaterial(Coats + "/" + key + ".mat", shader);
            palette.Add(key, mat);
            return mat;
        }
        var smelter = ShaderAsset("ForgeMetal");
        var weathering = StationArtImporter.Texture("Assets/Art/Foundry/Surfaces/FND_ImpactFines.png", true);
        void Coat(string name, string original, Color tone, float gloss, float relief, float casing = 0f, float step = 0f)
        {
            var source = AssetDatabase.LoadAssetAtPath<Material>(Metal + original + ".mat");
            if (!source || !source.shader) throw new InvalidOperationException("Run station import before Forge. Missing " + original);
            var mat = Register(name, smelter);
            // Copy only matching channels. Whole-property copies from the
            // station shader can drop Forge-only textures on serialization.
            mat.SetTexture("_MainTex", source.GetTexture("_MainTex"));
            mat.SetTexture("_MetallicGlossMap", source.GetTexture("_MetallicGlossMap"));
            mat.SetTexture("_BumpMap", source.GetTexture("_BumpMap"));
            mat.SetFloat("_Cavity", source.GetFloat("_Cavity"));
            mat.SetFloat("_Reveal", source.GetFloat("_Reveal"));
            mat.DisableKeyword("_METALLICGLOSSMAP");
            mat.DisableKeyword("_NORMALMAP");
            mat.SetColor("_Color", tone);
            mat.SetFloat("_GlossMapScale", gloss);
            mat.SetFloat("_BumpScale", relief);
            mat.SetTexture("_ScaleField", weathering);
            mat.SetFloat("_Deck", name == "Pavers" ? 1f : 0f);
            mat.SetFloat("_Trim", name == "HotFace" ? 1f : 0f);
            mat.SetFloat("_Casing", casing);
            mat.SetFloat("_Stair", step);
            if (name == "Pavers") mat.EnableKeyword("_DECK_GLAZE");
            else mat.DisableKeyword("_DECK_GLAZE");
            mat.enableInstancing = true;
            EditorUtility.SetDirty(mat);
        }
        // Source finishes keep their measured UV pitch, pooled patina and
        // joint-wear field. Nothing writes to the existing station palette.
        Coat("Gunmetal", "Forge", new Color(.984f, .976f, .983f), .863f, 1.29f);
        Coat("Navy", "Carbon", new Color(.748f, .831f, .97f), .938f, 1.05f);
        Coat("Steel", "Nickel", new Color(.91f, .955f, 1.011f), .94f, .987f);
        Coat("Amber", "Ochre", new Color(1.307f, 1.316f, .829f), .913f, 1.11f);
        Coat("HotFace", "Ember", new Color(1.142f, 1.411f, 1.088f), .982f, 1.38f);
        Coat("Ember", "Ember", new Color(.809f, .828f, .886f), .932f, 1.026f);
        Coat("Lens", "Seal", Color.white, .943f, 1.1f);
        Coat("Pavers", "Forge", new Color(1.148f, 1.129f, 1.087f), 1.108f, 1.31f);
        Coat("ToolSteel", "Forge", new Color(1.115f, 1.127f, 1.176f), .891f, 1.438f, 1f);
        Coat("PressFrame", "Forge", new Color(.781f, .736f, .758f), .814f, 1.386f, .516f);
        Coat("FurnacePlate", "Forge", new Color(.838f, .844f, .871f), .841f, 1.265f, .312f);
        Coat("Tread", "Forge", new Color(1.164f, 1.159f, 1.121f), .914f, 1.12f, .32f, 1f);
        Coat("Refractory", "Shotcrete", new Color(.493f, .478f, .482f), .748f, 1.56f);
        var ridge = Register("Clinker", ShaderAsset("ForgeRidge"));
        ridge.SetTexture("_Fissures", weathering);
        ridge.SetTexture("_Basalt", StationArtImporter.Texture("Assets/Art/Foundry/Surfaces/FND_Basalt_BaseColor.png", false));
        var flow = ShaderAsset("ForgeFlow");
        Register("Runner", flow).SetFloat("_Pour", 0f);
        Register("Pour", flow).SetFloat("_Pour", 1f);

        var standard = Shader.Find("Standard");
        void Glass(string name, Color color, Color glow)
        {
            var mat = Register(name, standard);
            mat.color = color;
            mat.SetFloat("_Glossiness", .746f);
            mat.SetFloat("_Metallic", .067f);
            mat.EnableKeyword("_EMISSION");
            mat.SetColor("_EmissionColor", glow);
            mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            mat.enableInstancing = true;
        }
        Glass("Work", new Color(.586f, .787f, .941f), new Color(.763f, 1.259f, 1.81f));
        Glass("AmberGlass", new Color(.697f, .456f, .196f), new Color(.944f, .479f, .147f));
        Glass("Warning", new Color(.826f, .41f, .11f), new Color(.24f, .143f, .011f));
        return palette;
    }

    private static Transform Node(Transform parent, string id, Vector3 p = default, float yaw = 0f)
    {
        var child = new GameObject(id).transform;
        child.SetParent(parent, false);
        child.localPosition = p;
        child.localRotation = Quaternion.Euler(0, yaw, 0);
        return child;
    }

    private static Vector3[] Pivots(Vector3[] feet)
    {
        var result = new Vector3[feet.Length];
        for (int i = 0; i < feet.Length; ++i)
            result[i] = feet[i] + Vector3.up * NavMeshMovementAgent.PivotHeight;
        return result;
    }

    public static void Bake()
    {
        var layout = JsonUtility.FromJson<Layout>(File.ReadAllText(Art + "/yard.json"));
        if (layout == null || layout.version != 1 || layout.models.Length < 13 || layout.solids.Length < 64)
            throw new InvalidOperationException("Re-export the Forge layout in Blender");
        var palette = Surfaces();
        var root = new GameObject("ForgeDeck");
        try
        {
            var deck = root.AddComponent<ForgeDeck>();
            var yard = Node(root.transform, "Smelting yard");
            var geometry = Node(root.transform, "Collision");
            var anchors = Node(root.transform, "Arena anchors");
            Transform crossing = null, traveler = null, casting = null;
            MeshRenderer panel = null;
            var flow = new List<MeshRenderer>();
            int triangles = 0, renderers = 0;
            var sources = new Dictionary<string, GameObject>(StringComparer.Ordinal);
            foreach (var item in layout.models)
            {
                if (!sources.TryGetValue(item.model, out var source))
                {
                    string file = Art + "/" + item.model + ".fbx";
                    source = AssetDatabase.LoadAssetAtPath<GameObject>(file);
                    if (!source) throw new InvalidOperationException("Missing Forge FBX " + file);
                    if (source.GetComponentInChildren<Collider>(true))
                        throw new InvalidOperationException("Disable imported collision on " + file);
                    sources.Add(item.model, source);
                }
                // The neutral parent applies world yaw without discarding
                // the importer basis or the FBX sub-mesh pivot transforms.
                var slot = Node(yard, item.id, item.place, item.yaw);
                var instance = (GameObject)PrefabUtility.InstantiatePrefab(source);
                instance.transform.SetParent(slot, false);
                if (item.model == "ForgeCrossing") crossing = slot;
                if (item.model == "ForgeCasting") casting = slot;
                foreach (var renderer in instance.GetComponentsInChildren<MeshRenderer>(true))
                {
                    ++renderers;
                    var mesh = renderer.GetComponent<MeshFilter>().sharedMesh;
                    var surfaces = renderer.sharedMaterials;
                    for (int i = 0; i < surfaces.Length; ++i)
                    {
                        string key = surfaces[i] ? surfaces[i].name : "missing";
                        if (key == "FG_Gunmetal")
                        {
                            if (item.model == "ForgeCover" || item.model == "ForgeBunker") key = "FG_ToolSteel";
                            if (item.model == "ForgeGate") key = "FG_PressFrame";
                            if (item.model == "ForgeTap") key = "FG_FurnacePlate";
                            if (item.model == "ForgeRamps") key = "FG_Tread";
                        }
                        if (item.model == "ForgeRamps" && key == "FG_Pavers") key = "FG_Tread";
                        if (!palette.TryGetValue(key, out var binding))
                            throw new InvalidOperationException("Missing Forge finish " + key + " on " + item.model);
                        if (!mesh || !mesh.HasVertexAttribute(VertexAttribute.TexCoord0) ||
                            !mesh.HasVertexAttribute(VertexAttribute.TexCoord1) ||
                            !mesh.HasVertexAttribute(VertexAttribute.Tangent))
                            throw new InvalidOperationException("Missing Forge mapped surface channels on " + renderer.name);
                        surfaces[i] = binding;
                        if (key == "FG_Pour" || key == "FG_Runner") flow.Add(renderer);
                    }
                    for (int sub = 0; sub < mesh.subMeshCount; ++sub) triangles += (int)mesh.GetIndexCount(sub) / 3;
                    renderer.sharedMaterials = surfaces;
                    if (item.model == "ForgeRidge" || item.model == "ForgeFloor" ||
                        surfaces.Length == 1 && (surfaces[0].shader.name == "Iron Tide/Hot runner" ||
                        surfaces[0].IsKeywordEnabled("_EMISSION")))
                        renderer.shadowCastingMode = ShadowCastingMode.Off;
                    if (renderer.name == "ForgeHeatPanel") panel = renderer;
                    if (renderer.name == "CraneTraveler") traveler = renderer.transform;
                    PrefabUtility.RecordPrefabInstancePropertyModifications(renderer);
                }
            }
            if (sources.Count != 13 || triangles < 300000 || triangles > 680000 || renderers > 420)
                throw new InvalidOperationException($"Unexpected Forge import budget {sources.Count}/{triangles}/{renderers}");
            foreach (var item in layout.solids)
            {
                var body = Node(geometry, item.id, item.place);
                body.localRotation = Quaternion.Euler(item.pitch, 0, 0);
                body.gameObject.layer = RuntimeNavMeshBuilder.GeometryLayer;
                body.gameObject.AddComponent<BoxCollider>().size = item.size;
            }
            var contactMat = palette["FG_Pavers"];
            contactMat.SetTexture("_Contacts", ForgeContactField.Build(geometry));
            EditorUtility.SetDirty(contactMat);
            var entry = Node(anchors, "Gate start", layout.entry);
            var supply = new Transform[layout.supplies.Length];
            for (int i = 0; i < supply.Length; ++i)
            {
                var a = layout.supplies[i];
                supply[i] = Node(anchors, "Supply " + (i + 1), a.place, a.yaw);
            }
            var patrols = new MareDeck.Patrol[layout.guards.Length];
            for (int i = 0; i < patrols.Length; ++i)
            {
                var a = layout.guards[i];
                patrols[i] = new MareDeck.Patrol
                {
                    id = a.id,
                    type = a.guardian ? EnemyType.Guardian : EnemyType.Scout,
                    points = Pivots(a.points)
                };
            }
            deck.Author(entry, supply, patrols, Pivots(layout.reserves), layout.zones);
            root.AddComponent<ForgeHeat>().Author(crossing, traveler, casting, panel, flow.ToArray());
            var saved = PrefabUtility.SaveAsPrefabAsset(root, Prefab);
            if (!saved) throw new InvalidOperationException("Could not save ForgeDeck");
            saved.GetComponent<ForgeDeck>().ValidateDeck();
            AssetDatabase.SaveAssets();
            AssetDatabase.ImportAsset(Coats + "/FG_Pavers.mat", ImportAssetOptions.ForceUpdate);
            var loaded = AssetDatabase.LoadAssetAtPath<Material>(Coats + "/FG_Pavers.mat");
            if (!loaded || !loaded.GetTexture("_ScaleField") || !loaded.GetTexture("_Contacts") ||
                !loaded.IsKeywordEnabled("_DECK_GLAZE"))
                throw new InvalidOperationException("Forge deck contacts or wear channels were not persisted.");
            Debug.Log($"FORGE_BAKED models={sources.Count} instances={layout.models.Length} renderers={renderers} " +
                $"tris={triangles} solids={layout.solids.Length} patrols={patrols.Length} reserves={layout.reserves.Length} zones={layout.zones.Length}");
        }
        finally
        {
            Object.DestroyImmediate(root);
        }
    }
}
