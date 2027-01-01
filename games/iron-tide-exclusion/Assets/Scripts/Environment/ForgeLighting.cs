using UnityEngine;
using UnityEngine.Rendering;

/// <summary>The gate and casting floor use cool grazing fill. Molten metal
/// lights the trough locally. Only the orbital key casts dynamic shadows.</summary>
public static class ForgeLighting
{
    public static void Build()
    {
        var rig = new GameObject("Forge yard lights").transform;
        var vault = Resources.Load<Material>("Station/ForgeSky");
        if (vault) RenderSettings.skybox = vault;
        RenderSettings.ambientMode = AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = new Color(.373f, .428f, .527f);
        RenderSettings.ambientEquatorColor = new Color(.273f, .287f, .33f);
        RenderSettings.ambientGroundColor = new Color(.238f, .194f, .181f);
        RenderSettings.reflectionIntensity = .63f;
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.ExponentialSquared;
        RenderSettings.fogColor = new Color(.127f, .174f, .251f);
        RenderSettings.fogDensity = .0086f;
        var sun = StationLighting.Directional(rig, "Rim light", new Color(.788f, .863f, 1f),
            .927f, ~(1 << PrismRig.Layer), new Vector3(47f, -32f, 0f));
        sun.shadows = LightShadows.Soft;
        sun.shadowStrength = .795f;
        sun.shadowBias = .024f;
        sun.shadowNormalBias = .25f;
        sun.shadowNearPlane = .14f;
        RenderSettings.sun = sun;
        StationLighting.ModelLight(rig, sun);

        var white = new Color(.567f, .804f, 1f);
        var molten = new Color(1f, .316f, .058f);
        var amber = new Color(1f, .654f, .316f);
        void Fill(string name, Vector3 p, Color tint, float energy, float radius)
        {
            var lamp = StationLighting.Pool(rig, name, p, tint, energy, radius);
            lamp.cullingMask = ~(1 << PrismRig.Layer);
        }

        Fill("White tap", new Vector3(0, 1.21f, -2.28f), molten, 4.6f, 9.2f);
        Fill("Runner", new Vector3(0, .32f, -8.92f), molten, 2.24f, 5.62f);
        Fill("Slag pit", new Vector3(0, .32f, -15.41f), molten, 2.11f, 4.89f);
        var veil = StationLighting.Pool(rig, "Casting haze", new Vector3(0, 2.12f, -1.85f),
            new Color(1f, .608f, .185f), 2.73f, 4.8f);
        veil.type = LightType.Spot;
        veil.spotAngle = 88f;
        veil.innerSpotAngle = 41f;
        veil.cullingMask = ~(1 << PrismRig.Layer);
        veil.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
        WorkMist.Attach(veil, Vector3.right, .38f, .29f, 2.28f);
        for (int side = -1; side <= 1; side += 2)
        {
            Fill("Gate trough", new Vector3(side * 1.49f, 3.04f, -19.48f), white, 2.35f, 6.64f);
            Fill("Furnace service", new Vector3(side * 3.06f, 6.28f, -2.64f), white, 2.73f, 7.29f);
            Fill("Casting deck", new Vector3(side * 10.71f, 2.22f, 8.04f), white, 1.34f, 5.1f);
            Fill("Gallery access", new Vector3(side * 17.21f, 5.28f, -2.36f), white, 2.47f, 8.51f);
            Fill("Box clasp", new Vector3(side * 3.18f, 2.48f, -16.47f),
                new Color(.974f, .879f, .812f), 1.61f, 5.45f);
            Fill("Return lane", new Vector3(side * 16.24f, 2.14f, 16.71f), amber, 2.2f, 8.6f);
        }
        Fill("Converter", new Vector3(1.12f, 3.77f, 22.51f), amber, 2.05f, 8.62f);
    }
}
