using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class ProjectBuilder
{
    public const string ScenePath = "Assets/Scenes/Arena.unity";

    [MenuItem("Iron Tide Exclusion/Create Arena Scene")]
    public static void CreateArenaScene()
    {
        EnsureRuntimeMaterials();
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var bootstrap = new GameObject("GameBootstrap");
        bootstrap.AddComponent<GameBootstrap>();
        EditorSceneManager.SaveScene(scene, ScenePath);
        EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log("Arena scene created at " + ScenePath);
    }

    [MenuItem("Iron Tide Exclusion/Rebuild All Arenas")]
    public static void RebuildArenas()
    {
        EnsureRuntimeMaterials();
        StationArtImporter.Generate();
        SentinelImporter.Generate();
        DroneImporter.Generate();
        R04Importer.Generate();
        ArmoryImporter.Generate();
        K4Art.Generate();
        PointArt.Generate();
        R8Art.Generate();
        T6Art.Generate();
        D8Art.Generate();
        BeaconArt.Generate();
        CinderArt.Generate();
        MantleArt.Generate();
        ArenaStills.Generate();
        InspectionBaker.Bake();
        HeliosLayoutBaker.Bake();
        DockLayoutBaker.Bake();
        TideLayoutBaker.Bake();
        ForgeLayoutBaker.Bake();
        StratusLayoutBaker.Bake();
        BathyalLayoutBaker.Bake();
        CreateArenaScene();
        AssetDatabase.SaveAssets();
        Debug.Log("TIDE_BAKE Arenas rebuilt");
    }

    public static void RebuildStation()
    {
        EnsureRuntimeMaterials();
        StationArtImporter.Generate();
        SentinelImporter.Generate();
        DroneImporter.Generate();
        R04Importer.Generate();
        HeliosLayoutBaker.Bake();
        AssetDatabase.SaveAssets();
    }

    public static void RebuildDock()
    {
        StationArtImporter.Generate();
        DockLayoutBaker.Bake();
        AssetDatabase.SaveAssets();
    }
    public static void RebuildTide()
    {
        StationArtImporter.Generate();
        SentinelImporter.Generate();
        DroneImporter.Generate();
        R04Importer.Generate();
        TideLayoutBaker.Bake();
        AssetDatabase.SaveAssets();
    }

    public static void RebuildBathyal() => BathyalLayoutBaker.Bake();
    public static void RebuildStratus() => StratusLayoutBaker.Bake();

    public static void RebuildForge()
    {
        StationArtImporter.Generate();
        ForgeLayoutBaker.Bake();
        AssetDatabase.SaveAssets();
    }

    public static void BuildWindows() => BuildWindowsPlayer(true);
    public static void BuildRelease() => BuildWindowsPlayer(false);
    public static void BuildProfile() => BuildWindowsPlayer(true,true);

    private static void BuildWindowsPlayer(bool diagnostics, bool profile = false)
    {
        EnsureRuntimeMaterials();
        StationArtImporter.Generate();
        SentinelImporter.Generate();
        DroneImporter.Generate();
        R04Importer.Generate();
        ArmoryImporter.Generate();
        K4Art.Generate();
        PointArt.Generate();
        R8Art.Generate();
        T6Art.Generate();
        D8Art.Generate();
        BeaconArt.Generate();
        CinderArt.Generate();
        MantleArt.Generate();
        ArenaStills.Generate();
        InspectionBaker.Bake();
        if (!System.IO.File.Exists(HeliosLayoutBaker.Path)) HeliosLayoutBaker.Bake();
        if (!System.IO.File.Exists(DockLayoutBaker.AssetPath)) DockLayoutBaker.Bake();
        if (!System.IO.File.Exists(TideLayoutBaker.AssetPath)) TideLayoutBaker.Bake();
        if (!System.IO.File.Exists(ForgeLayoutBaker.Prefab)) ForgeLayoutBaker.Bake();
        if (!System.IO.File.Exists(StratusLayoutBaker.Prefab)) StratusLayoutBaker.Bake();
        if (!System.IO.File.Exists(BathyalLayoutBaker.Prefab)) BathyalLayoutBaker.Bake();
        if (!System.IO.File.Exists(ScenePath)) CreateArenaScene();
        var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
        {
            scenes = new[] { ScenePath },
            locationPathName = profile ? "Profiling/IronTideExclusion.exe" : diagnostics ? "Builds/IronTideExclusion.exe" : "Distribution/IronTideExclusion.exe",
            target = BuildTarget.StandaloneWindows64,
            options = BuildOptions.StrictMode | (profile ? BuildOptions.Development : BuildOptions.None),
            extraScriptingDefines = diagnostics ? new[] { "TIDE_QA" } : System.Array.Empty<string>()
        });
        if (report.summary.result != UnityEditor.Build.Reporting.BuildResult.Succeeded)
        {
            Debug.LogError("Windows build failed: " + report.summary.result);
            EditorApplication.Exit(2);
            return;
        }
        var folder=System.IO.Path.GetDirectoryName(report.summary.outputPath);
        foreach (string file in new[] { "NotoSansCJK-LICENSE.txt", "PlayerGuide.txt" })
            System.IO.File.Copy(System.IO.Path.Combine("Documentation",file),System.IO.Path.Combine(folder,file),true);
        Debug.Log("Windows build succeeded: " + report.summary.totalSize + " bytes");
        EditorApplication.Exit(0);
    }

    public static void CompileCheck()
    {
        if (!System.IO.File.Exists(ScenePath)) CreateArenaScene();
        Debug.Log("CompileCheck completed. Scene exists and editor assemblies loaded.");
        EditorApplication.Exit(0);
    }

    private static void EnsureRuntimeMaterials()
    {
        const string resourcesPath = "Assets/Resources";
        if (!AssetDatabase.IsValidFolder(resourcesPath)) AssetDatabase.CreateFolder("Assets", "Resources");
        CreateMaterialAsset("Assets/Resources/RuntimeSprites.mat", "Sprites/Default");
        AssetDatabase.SaveAssets();
    }

    private static void CreateMaterialAsset(string path, string shaderName)
    {
        if (AssetDatabase.LoadAssetAtPath<Material>(path) != null) return;
        var shader = Shader.Find(shaderName);
        if (shader == null) return;
        AssetDatabase.CreateAsset(new Material(shader), path);
    }
}
