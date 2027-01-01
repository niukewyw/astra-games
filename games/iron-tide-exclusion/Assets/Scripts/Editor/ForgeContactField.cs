using System;
using UnityEditor;
using UnityEngine;

/// <summary>Static near-field occlusion of the two yard elevations. The lookup
/// derives from the same solid boxes as the routes. No camera or light bake.</summary>
internal static class ForgeContactField
{
    private const string Path = "Assets/Art/Forge/Materials/ForgeContacts.asset";
    private const int Size = 1024;
    private const float Span = 52f;
    private const float Texel = Span / Size;
    private static int Cell(float x) => Mathf.Clamp(Mathf.FloorToInt((x + Span * .5f) / Texel), 0, Size - 1);
    private static int At(float x, float z) => (Cell(x) + Size * Cell(z)) * 2;

    internal static Texture2D Build(Transform geometry)
    {
        // RG16 stores two eight-bit fields. Each covers 52 m at 50.8 mm pitch.
        var field = AssetDatabase.LoadAssetAtPath<Texture2D>(Path);
        if (!field)
        {
            field = new Texture2D(Size, Size, TextureFormat.RG16, true, true)
            {
                name = "ForgeContacts",
                anisoLevel = 4,
                filterMode = FilterMode.Trilinear,
                wrapMode = TextureWrapMode.Clamp
            };
            AssetDatabase.CreateAsset(field, Path);
        }
        byte[] values = new byte[Size * Size * 2];
        foreach (var solid in geometry.GetComponentsInChildren<BoxCollider>())
        {
            var origin = solid.transform.localPosition;
            var length = solid.size;
            var tangent = solid.transform.localRotation * Vector3.forward;
            float slope = tangent.y / tangent.z;
            float halfHeight = length.y * .5f / tangent.z;
            float w = length.x * .5f;
            float d = length.z * .5f * tangent.z;
            int fromX = Cell(origin.x - w - 1.4f), toX = Cell(origin.x + w + 1.4f);
            int fromZ = Cell(origin.z - d - 1.4f), toZ = Cell(origin.z + d + 1.4f);
            for (int channel = 0; channel < 2; ++channel)
            {
                float level = channel == 0 ? 0 : 2.85f;
                for (int j = fromZ; j <= toZ; ++j)
                {
                    float z = (j + .5f) * Texel - Span * .5f - origin.z;
                    float y = origin.y + Mathf.Clamp(z, -d, d) * slope - level;
                    if (y + halfHeight < .036f || y - halfHeight > 2.71f) continue;
                    float rise = Mathf.Max(y - halfHeight, 0);
                    float height = Mathf.Clamp01((y + halfHeight) / .82f);
                    float distanceZ = Mathf.Max(Mathf.Abs(z) - d, 0);
                    for (int i = fromX; i <= toX; ++i)
                    {
                        float dx = Mathf.Max(Mathf.Abs((i + .5f) * Texel - Span * .5f - origin.x) - w, 0);
                        float distance = Mathf.Sqrt(dx * dx + distanceZ * distanceZ + rise * rise);
                        float contact = Mathf.Exp(-12.42f * distance) * .593f;
                        float spill = Mathf.Exp(-2.731f * distance) * .394f;
                        float overhead = Mathf.Exp(-.67f * distance) * .296f;
                        int index = (i + Size * j) * 2 + channel;
                        float amount = (contact + spill + overhead) * Mathf.Lerp(.329f, .877f, height);
                        // Different casings frequently meet at one foot.
                        // A maximum keeps repeated interfaces from going black.
                        values[index] = (byte)Mathf.Max(values[index], Mathf.Min(224f, amount * 255f));
                    }
                }
            }
        }
        int left = values[At(-3.765f, -14.51f)], clear = values[At(-3.765f, -15.66f)];
        int upper = values[At(14.64f, -2.69f) + 1];
        if (left < 72 || upper < 120 || left <= clear + 45)
            throw new InvalidOperationException("Forge floor/contact alignment changed");
        field.SetPixelData(values, 0);
        field.Apply(true, false);
        EditorUtility.SetDirty(field);
        Debug.Log($"FORGE_CONTACTS pitch={Texel:F4} near={left} open={clear} upper={upper}");
        return field;
    }
}
