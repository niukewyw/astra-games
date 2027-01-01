using System;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>One streamed mesh for the inspection volume, moving scan line and warning sight.</summary>
internal sealed class R04Sweep
{
    const int Segments = 24;
    const int LineSteps = 12;
    const float Range = CryoSentryLogic.Range;
    const int Mask = RuntimeNavMeshBuilder.GeometryMask;
    readonly float across = Mathf.Tan(CryoSentryLogic.HalfHorizontal * Mathf.Deg2Rad);
    readonly float above = Mathf.Tan(CryoSentryLogic.HalfVertical * Mathf.Deg2Rad);
    readonly Transform eye;
    readonly MeshRenderer renderer;
    readonly Mesh mesh;
    readonly Vector3[] rim = new Vector3[Segments];
    readonly Vector3[] points = new Vector3[768];
    readonly Color32[] colors = new Color32[768];
    readonly int[] indices = new int[1200];
    int vertex, index;
    Vector3 origin;
    Quaternion basis;

    internal float ForwardClearance { get; private set; }
    internal bool Active => renderer && renderer.enabled;

    internal R04Sweep(Transform opticalPoint)
    {
        eye = opticalPoint;
        var surface = Resources.Load<Material>("RuntimeSprites");
        if (!surface) throw new InvalidOperationException("Missing R04 scan material");
        var node = new GameObject("R04 optical sweep");
        node.transform.SetParent(eye, false);
        mesh = new Mesh { name = "R04 clipped scan" };
        mesh.MarkDynamic();
        mesh.vertices = points;
        mesh.colors32 = colors;
        mesh.uv = new Vector2[points.Length];
        mesh.bounds = new Bounds(Vector3.forward * (Range * .5f), new Vector3(11f, 19f, Range + .1f));
        node.AddComponent<MeshFilter>().sharedMesh = mesh;
        renderer = node.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = surface;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        renderer.lightProbeUsage = LightProbeUsage.Off;
        renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
        renderer.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
        renderer.enabled = false;
        for (int i = 0; i < Segments; ++i)
        {
            float a = 2f * Mathf.PI * i / Segments;
            rim[i] = new Vector3(across * Mathf.Cos(a), above * Mathf.Sin(a), 1f).normalized;
        }
    }

    // The AI measures 18 metres along each ray. A common Z plane would
    // overshoot at the top and bottom of this tall lens.
    Vector3 Trace(Vector3 ray)
    {
        float length = Physics.Raycast(origin, basis * ray, out RaycastHit hit, Range, Mask,
            QueryTriggerInteraction.Ignore) ? Mathf.Max(0f, hit.distance - .024f) : Range;
        return ray * length;
    }

    void Vertex(Vector3 position, float alpha, Color color)
    {
        points[vertex] = position;
        color.a = alpha;
        colors[vertex++] = color;
    }

    void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color color, float start, float end)
    {
        int n = vertex;
        Vertex(a, start, color); Vertex(b, start, color);
        Vertex(c, end, color); Vertex(d, end, color);
        indices[index++] = n; indices[index++] = n + 1; indices[index++] = n + 2;
        indices[index++] = n; indices[index++] = n + 2; indices[index++] = n + 3;
    }

    // Do not bridge a near sill and a distant wall with a floating stripe.
    static bool Continuous(Vector3 a, Vector3 b)
    {
        float depth = Mathf.Min(a.z, b.z);
        return depth > .03f && Mathf.Abs(a.z - b.z) < .07f + .29f * depth;
    }

    void Edge(Vector3 a, Vector3 b, Color color, float strength)
    {
        float near = Mathf.Min(a.z, b.z);
        if (near < .03f) return;
        // The sleeve fades near the target. A large depth discontinuity
        // trims both edges to the nearer plane, avoiding a soft wall leak.
        bool connected = Continuous(a, b);
        if (!connected)
        {
            a *= near / a.z;
            b *= near / b.z;
        }
        Quad(a * .014f, b * .014f, b * .31f, a * .31f, color, .078f * strength, .023f * strength);
        Quad(a * .31f, b * .31f, b, a, color, .023f * strength, .007f * strength);
        if (!connected || a.sqrMagnitude >= 323.95f || b.sqrMagnitude >= 323.95f) return;
        Vector3 widthA = new Vector3(a.x, a.y, 0f).normalized * (.0025f + a.z * .0015f);
        Vector3 widthB = new Vector3(b.x, b.y, 0f).normalized * (.0025f + b.z * .0015f);
        Quad(a, b, b - widthB, a - widthA, color, .26f * strength, .025f * strength);
    }

    // The beam points straight down the player's line of sight when locked. Keep
    // legible motion at the objective instead of tinting the full camera image.
    void Optics(Vector3 a, Vector3 b, float phase, float gain, float heat)
    {
        float space = Mathf.Min(ForwardClearance, Mathf.Min(a.z, b.z));
        if (space < .035f) return;
        Vector3 na = new Vector3(a.x, a.y, 0).normalized;
        Vector3 nb = new Vector3(b.x, b.y, 0).normalized;
        Vector3 seat = Vector3.forward * .021f;
        var glow = new Color(1f, .145f + heat * .08f, .031f);
        float radius = .078f + .082f * heat;
        Quad(seat + na * .015f, seat + nb * .015f, seat + nb * .048f, seat + na * .048f,
            new Color(1f, .62f, .29f), gain * .73f, gain * .31f);
        Quad(seat + na * .048f, seat + nb * .048f, seat + nb * radius, seat + na * radius,
            glow, gain * .31f, 0f);
        // A rapidly fading stripe travelling along the inner edge gives a
        // head-on lock a visible direction without a second targeting reticle.
        float axial = .194f + phase * (.61f + heat * .24f);
        if (space <= axial) return;
        Vector3 pa = a * (axial / a.z), pb = b * (axial / b.z);
        float strength = gain * (1f - phase) * (.39f + heat * .15f);
        Quad(pa, pb, pb * .89f, pa * .89f, glow, strength, strength * .02f);
    }

    internal void Draw(float seconds, float alert, float heat)
    {
        origin = eye.position;
        basis = eye.rotation;
        vertex = index = 0;
        if (Physics.CheckSphere(origin, .012f, Mask, QueryTriggerInteraction.Ignore))
        {
            Hide();
            return;
        }
        Vector3 centre = Trace(Vector3.forward);
        ForwardClearance = centre.z;
        Color amber = new Color(1f, .48f, .138f);
        Color color = Color.Lerp(amber, new Color(1f, .105f, .04f), alert);
        float level = .66f + .21f * alert + .16f * heat;
        float pulse = Mathf.Repeat(seconds * 2.12f, 1f);
        float gain = .33f + .23f * alert + .42f * heat;
        Vector3 first = Trace(rim[0]), last = first;
        for (int i = 1; i <= Segments; ++i)
        {
            Vector3 next = i == Segments ? first : Trace(rim[i]);
            Edge(last, next, color, level);
            Optics(last, next, pulse, gain, heat);
            last = next;
        }
        // A narrow moving section follows the same elliptical boundary.
        float h = Mathf.Sin(seconds * 3.86f) * .90f * (1f - heat);
        float half = across * Mathf.Sqrt(1f - h * h);
        float strength = .42f + .29f * heat;
        for (int i = 0; i <= LineSteps; ++i)
        {
            Vector3 ray = new Vector3(half * (2f * i / LineSteps - 1f), above * h, 1f).normalized;
            Vector3 next = Trace(ray);
            if (i > 0 && Continuous(last, next))
            {
                Quad(last * .02f, next * .02f, next, last, color, .09f * level, .005f);
                if (last.sqrMagnitude < 323.95f && next.sqrMagnitude < 323.95f)
                {
                    Vector3 w = Vector3.up * (.002f + .0018f * Mathf.Min(last.z, next.z));
                    Quad(last + w, next + w, next - w, last - w, color, strength, .07f);
                }
            }
            last = next;
        }
        if (heat > .03f && centre.z > .08f)
        {
            float width = .0016f + heat * .0024f;
            float hot = heat * (.65f + .12f * Mathf.Sin(seconds * 27f));
            for (int i = 0; i < 2; ++i)
            {
                var axis = i == 0 ? Vector3.up : Vector3.right;
                Vector3 a = axis * width, b = a * (1f + centre.z * .12f);
                Quad(a, -a, centre - b, centre + b, color, hot, hot * .6f);
            }
        }
        if (index == 0) { Hide(); return; }
        mesh.SetVertices(points, 0, points.Length, MeshUpdateFlags.DontRecalculateBounds);
        mesh.SetColors(colors, 0, colors.Length, MeshUpdateFlags.DontRecalculateBounds);
        mesh.SetTriangles(indices, 0, index, 0, false);
        renderer.enabled = true;
    }

    internal void Hide()
    {
        ForwardClearance = 0f;
        if (renderer) renderer.enabled = false;
    }

    internal void Release()
    {
        if (!mesh) return;
        if (Application.isPlaying) UnityEngine.Object.Destroy(mesh);
        else UnityEngine.Object.DestroyImmediate(mesh);
    }
}
