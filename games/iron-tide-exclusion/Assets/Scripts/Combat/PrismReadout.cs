using UnityEngine;
using UnityEngine.Rendering;

// The illuminated seven-segment display is one mesh shared between all values. Only the
// colour channel changes on ammo events. Coordinates are in the authored screen plane.
public sealed class PrismReadout : MonoBehaviour
{
    private static readonly int[] Codes = { 63,6,91,79,102,109,125,7,127,111 };
    private readonly Color32[] colors = new Color32[14 * 6];
    private Mesh mesh;
    public int Value { get; private set; } = -1;

    public void Bind(Transform gun,Transform center, Transform right, Transform top)
    {
        var origin = gun.InverseTransformPoint(center.position);
        Vector3 u = gun.InverseTransformPoint(right.position) - origin;
        Vector3 v = gun.InverseTransformPoint(top.position) - origin;
        var normal = Vector3.Cross(v,u).normalized;
        var p = new Vector3[colors.Length];
        var tris = new int[14 * 12];
        var uv = new Vector2[p.Length];
        for (int index=0; index<14; ++index)
        {
            int bar = index%7;
            float digit = index < 7 ? -.45f : .45f;
            bool horizontal = bar == 0 || bar == 3 || bar == 6;
            float x = horizontal ? 0 : (bar == 1 || bar == 2 ? .30f : -.30f);
            float y = bar == 0 ? .81f : bar == 3 ? -.81f : bar == 6 ? 0 : (bar == 1 || bar == 5 ? .405f : -.405f);
            var a = horizontal ? u * .274f : v * .36f;
            var b = horizontal ? v * .104f : u * -.065f;
            var c = origin + normal * .00023f + u * (x+digit) + v * y;
            int vertex = index * 6;
            p[vertex] = c-a;
            p[vertex+1] = c-a*.76f+b;
            p[vertex+2] = c+a*.76f+b;
            p[vertex+3] = c+a;
            p[vertex+4] = c+a*.76f-b;
            p[vertex+5] = c-a*.76f-b;
            for (int i=0;i<4;i++)
            {
                int k = index * 12 + i*3;
                tris[k]=vertex;
                tris[k+1]=vertex+i+1;
                tris[k+2]=vertex+i+2;
            }
        }
        mesh = new Mesh { name="Prism illuminated counter" };
        mesh.MarkDynamic();
        mesh.vertices = p;
        mesh.uv = uv;
        mesh.triangles = tris;
        mesh.RecalculateBounds();
        gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
        var display = gameObject.AddComponent<MeshRenderer>();
        display.sharedMaterial = Resources.Load<Material>("RuntimeSprites");
        display.shadowCastingMode = ShadowCastingMode.Off;
        display.receiveShadows = false;
    }

    public void SetCount(int ammo,int capacity)
    {
        int value = Mathf.Clamp(ammo,0,99);
        if (Value == value) return;
        Value = value;
        var lit = value <= Mathf.CeilToInt(capacity * .2f) ? new Color32(255,88,36,255) : new Color32(178,249,255,255);
        var dark = new Color32(36,68,86,220);
        for (int i=0; i<14; ++i)
        {
            int digit = i<7 ? value/10 : value%10;
            Color32 tint = (Codes[digit] & (1 << (i%7))) != 0 ? lit : dark;
            for (int j=0;j<6;j++) colors[i*6+j] = tint;
        }
        mesh.colors32 = colors;
    }
    private void OnDestroy() { if (mesh) Destroy(mesh); }
}
