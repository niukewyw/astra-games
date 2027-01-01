using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

public sealed class CinderArtTests
{
    static readonly Vector3 Start = new Vector3(131, 12, 154);
    CinderRig rig;
    Transform owner;
    const float Tick = 1f / 60f;

    [SetUp]
    public void Create()
    {
        var source = Resources.Load<GameObject>("Station/Cinder");
        Assert.That(source, Is.Not.Null, "Run CinderArt.Generate before gameplay verification");
        owner = Object.Instantiate(source, Start, Quaternion.identity).transform;
        rig = owner.GetComponent<CinderRig>();
        Assert.That(rig && rig.Bound, Is.True);
    }

    [TearDown]
    public void Destroy()
    {
        if (owner) Object.DestroyImmediate(owner.gameObject);
    }

    [Test]
    public void OneSkinnedSurfaceHasMetricSocketsAndNoGameplayColliders()
    {
        var skins = owner.GetComponentsInChildren<SkinnedMeshRenderer>(true);
        Assert.That(skins.Length, Is.EqualTo(1));
        Assert.That(owner.GetComponentsInChildren<Collider>(true), Is.Empty);
        Assert.That(owner.GetComponentsInChildren<Animator>(true), Is.Empty);
        var skin = skins[0];
        Assert.That(skin.bones.Length, Is.EqualTo(28));
        Assert.That(skin.quality, Is.EqualTo(SkinQuality.Bone2));
        var surface = skin.sharedMaterial;
        Assert.That(surface.shader.name, Is.EqualTo("Iron Tide/Cinder"));
        foreach (string slot in new[] { "_MainTex", "_BumpMap", "_Matter" })
            Assert.That(surface.GetTexture(slot), Is.Not.Null);
        Assert.That(skin.sharedMesh.subMeshCount, Is.EqualTo(1));
        Assert.That(skin.sharedMesh.GetIndexCount(0) / 3, Is.InRange(30000u, 38000u));
        Assert.That(skin.sharedMesh.HasVertexAttribute(VertexAttribute.TexCoord1), Is.True);
        Assert.That(skin.sharedMesh.HasVertexAttribute(VertexAttribute.Tangent), Is.True);
        Assert.That(surface.GetFloat("_Vital"), Is.EqualTo(1));
        Assert.That((owner.InverseTransformPoint(rig.Thorax.position) - new Vector3(0, .491f, 0)).magnitude, Is.LessThan(.001f));
        Assert.That((owner.InverseTransformPoint(rig.Head.position) - new Vector3(0, .302f, .532f)).magnitude, Is.LessThan(.001f));
        Assert.That((owner.InverseTransformPoint(rig.Mouth.position) - new Vector3(0, .223f, .636f)).magnitude, Is.LessThan(.001f));
        foreach (var socket in new[] { rig.Thorax, rig.Head, rig.Mouth })
        {
            Assert.That(Vector3.Dot(owner.forward, socket.forward), Is.GreaterThan(.9999f));
            Assert.That((socket.lossyScale - Vector3.one).magnitude, Is.LessThan(.001f));
        }
    }

    [Test]
    public void FirstStridePlantsTheOppositeTripodAndAStopDoesNotCycleInPlace()
    {
        rig.Advance(Tick);
        var odd = rig.FootContact(1);
        for (int frame = 0; frame < 3; frame++)
        {
            owner.position += .03f * Vector3.forward;
            rig.Advance(Tick);
        }
        Assert.That((rig.FootContact(1) - odd).magnitude, Is.LessThan(.001f));
        for (int i = 0; i < 6; i++)
        {
            Assert.That(rig.Planted(i), Is.EqualTo(i % 2 == 1));
            float height = rig.FootContact(i).y - Start.y;
            if (i % 2 == 0) Assert.That(height, Is.GreaterThan(.06f));
            else Assert.That(height, Is.EqualTo(0).Within(.001f));
        }
        for (int frame = 0; frame < 7; frame++)
        {
            owner.position += .03f * Vector3.forward;
            rig.Advance(Tick);
        }
        for (int i = 0; i < 6; i++) Assert.That(rig.Planted(i), Is.EqualTo(i % 2 == 0));
        float paused = rig.Phase;
        for (int frame = 0; frame < 26; frame++) rig.Advance(Tick);
        Assert.That(rig.Phase, Is.EqualTo(paused).Within(.00001f));
        Assert.That(rig.SupportCount, Is.EqualTo(6));
        owner.rotation = Quaternion.Euler(0, 15, 0);
        rig.Advance(Tick);
        Assert.That(Mathf.Abs(rig.Phase - paused), Is.GreaterThan(.02f));
        owner.position += 7 * Vector3.right;
        rig.Advance(Tick);
        Assert.That(rig.SupportCount, Is.EqualTo(6));
        Assert.That(rig.Phase, Is.EqualTo(0));
        Assert.That((rig.FootContact(0) - owner.position).magnitude, Is.LessThan(.82f));
    }

    [TestCase(24, 4.8f)]
    [TestCase(60, 2.6f)]
    [TestCase(144, .75f)]
    public void RealDistanceAndTurnsKeepThreePlantedContactsAtDifferentRates(int hz, float speed)
    {
        float dt = 1f / hz;
        rig.Advance(dt);
        for (int frame = 0; frame < hz; frame++)
        {
            owner.rotation = Quaternion.Euler(0, 83 * frame * dt, 0);
            owner.position += owner.forward * (speed * dt);
            rig.Advance(dt);
            Assert.That(rig.SupportCount, Is.InRange(3, 6));
            for (int i = 0; i < 6; i++)
            {
                var tip = rig.FootContact(i);
                Assert.That((tip - owner.position).sqrMagnitude, Is.LessThan(.94f));
                if (rig.Planted(i)) Assert.That(tip.y, Is.EqualTo(Start.y).Within(.0015f));
            }
        }
    }

    [TestCase(-14, -114)]
    [TestCase(-14, 114)]
    [TestCase(14, -114)]
    [TestCase(14, 114)]
    public void OverextendedShinShortensTangentToTheGround(float degrees, float extra)
    {
        var normal = Quaternion.Euler(0, 0, degrees) * Vector3.up;
        var desired = new Vector3(Mathf.Sign(extra) * .6f + extra * .001f, -.3f, -.15f);
        const float length = .57f;
        var result = CinderRig.SupportedReach(desired, normal, length);
        Assert.That(result.magnitude, Is.EqualTo(length).Within(.0001f));
        Assert.That(Vector3.Dot(normal, desired - result), Is.EqualTo(0).Within(.00001f));
        Assert.That(CinderRig.SupportedReach(result * .7f, normal, length), Is.EqualTo(result * .7f));
        Assert.That((CinderRig.SupportedReach(-normal, normal, length) + normal * length).magnitude,
            Is.LessThan(.0001f));
    }

    // BakeMesh duplicates seam vertices. Weld them in bind pose to recover the
    // authored closed pieces, then test both surfaces in their actual poses.
    // This is deliberately independent of CinderRig's joint calculations.
    sealed class ShellClearance
    {
        readonly int[] indices, upper;
        readonly Node armour;

        public ShellClearance(SkinnedMeshRenderer surface, Mesh baked)
        {
            surface.BakeMesh(baked);
            var points = baked.vertices;
            indices = baked.triangles;
            var parent = new int[points.Length];
            var welded = new Dictionary<Vector3, int>();
            for (int i = 0; i < points.Length; ++i)
            {
                if (!welded.TryGetValue(points[i], out int p)) welded[points[i]] = p = i;
                parent[i] = p;
            }
            int Root(int i)
            {
                while (parent[i] != i) i = parent[i] = parent[parent[i]];
                return i;
            }
            for (int i = 0; i < indices.Length; i += 3)
            {
                int root = Root(indices[i]);
                parent[Root(indices[i + 1])] = root;
                parent[Root(indices[i + 2])] = root;
            }
            var pieces = new Dictionary<int, List<int>>();
            for (int i = 0; i < indices.Length; i += 3)
            {
                int root = Root(indices[i]);
                if (!pieces.TryGetValue(root, out var faces)) pieces.Add(root, faces = new List<int>());
                faces.Add(i);
            }
            // A closed genus-zero shell with V welded vertices has 2V - 4
            // triangles. Only cinder_geometry's upper tubes and lower plates
            // have these sizes. Fail explicitly if the topology changes.
            const int tube = 2 * (14 * 11) - 4, plate = 2 * 250 - 4;
            var legs = new List<int>();
            var plates = new List<int>();
            foreach (var faces in pieces.Values)
            {
                if (faces.Count == tube) legs.AddRange(faces);
                if (faces.Count == plate) plates.AddRange(faces);
            }
            Assert.That(legs.Count, Is.EqualTo(6 * tube), "Expected all six upper legs");
            Assert.That(plates.Count, Is.EqualTo(6 * plate), "Expected all six lower plates");
            upper = legs.ToArray();
            armour = new Node(points, indices, plates, 0, plates.Count);
        }

        // Subdivide once. Each subsequent pose only updates the bounding boxes.
        sealed class Node
        {
            readonly Node left, right;
            readonly int a, b, c;
            Bounds bounds;

            public Node(Vector3[] points, int[] ids, List<int> faces, int offset, int count)
            {
                if (count == 1)
                {
                    int f = faces[offset];
                    a = ids[f]; b = ids[f + 1]; c = ids[f + 2];
                    return;
                }
                var box = new Bounds(points[ids[faces[offset]]], Vector3.zero);
                for (int i = offset + 1; i < offset + count; i++) box.Encapsulate(points[ids[faces[i]]]);
                var size = box.size;
                int axis = size.x > size.y ? 0 : 1;
                if (size.z > size[axis]) axis = 2;
                faces.Sort(offset, count, Comparer<int>.Create((i, j) =>
                    points[ids[i]][axis].CompareTo(points[ids[j]][axis])));
                int half = count / 2;
                left = new Node(points, ids, faces, offset, half);
                right = new Node(points, ids, faces, offset + half, count - half);
            }

            public void Refit(List<Vector3> v)
            {
                if (left == null)
                {
                    bounds = new Bounds(v[a], Vector3.zero);
                    bounds.Encapsulate(v[b]);
                    bounds.Encapsulate(v[c]);
                    return;
                }
                left.Refit(v);
                right.Refit(v);
                bounds = left.bounds;
                bounds.Encapsulate(right.bounds);
            }

            public bool Crosses(List<Vector3> v, Bounds box, Vector3 p, Vector3 q, Vector3 r)
            {
                if (!bounds.Intersects(box)) return false;
                if (left != null) return left.Crosses(v, box, p, q, r) || right.Crosses(v, box, p, q, r);
                Vector3 x = v[a], y = v[b], z = v[c];
                return Edge(p, q, x, y, z) || Edge(q, r, x, y, z) || Edge(r, p, x, y, z)
                    || Edge(x, y, p, q, r) || Edge(y, z, p, q, r) || Edge(z, x, p, q, r);
            }

            static bool Edge(Vector3 p, Vector3 q, Vector3 x, Vector3 y, Vector3 z)
            {
                Vector3 d = q - p, e = y - x, f = z - x, h = Vector3.Cross(d, f);
                float determinant = Vector3.Dot(e, h);
                if (Mathf.Abs(determinant) < 1e-12f) return false;
                float u = Vector3.Dot(p - x, h) / determinant;
                if (u < 0 || u > 1) return false;
                Vector3 k = Vector3.Cross(p - x, e);
                float v = Vector3.Dot(d, k) / determinant;
                float t = Vector3.Dot(f, k) / determinant;
                return v >= 0 && u + v <= 1 && t >= 0 && t <= 1;
            }
        }

        public void Check(List<Vector3> vertices, int tick)
        {
            armour.Refit(vertices);
            foreach (int i in upper)
            {
                Vector3 p = vertices[indices[i]], q = vertices[indices[i + 1]], r = vertices[indices[i + 2]];
                var box = new Bounds(p, Vector3.zero);
                box.Encapsulate(q);
                box.Encapsulate(r);
                if (armour.Crosses(vertices, box, p, q, r))
                    Assert.Fail($"Upper leg crosses a lower plate at frame {tick}, face {i / 3}, near {p:F4}");
            }
        }
    }

    [TestCase(-13, 4, 1, 60, 0)]
    [TestCase(-14, 0, 1, 60, 0)]
    [TestCase(14, 0, -1, 60, 0)]
    [TestCase(0, 14, -1, 60, 0)]
    [TestCase(0, -14, 1, 60, 0)]
    [TestCase(-14, 0, 1, 24, .345f)]
    [TestCase(-13, 4, 1, 60, .76f)]
    [TestCase(14, 0, 1, 24, .76f)]
    [TestCase(-14, 0, 1, 144, .76f)]
    public void MovingAndBitingOnASlopeKeepsUpperLegsBelowThePlates(int pitch, int roll, int direction,
        int hz, float limit)
    {
        var ground = new GameObject("Cinder runway") { layer = RuntimeNavMeshBuilder.GeometryLayer };
        var baked = new Mesh();
        var surface = owner.GetComponentInChildren<SkinnedMeshRenderer>();
        var vertices = new List<Vector3>(surface.sharedMesh.vertexCount);
        try
        {
            var clearance = new ShellClearance(surface, baked);
            ground.transform.SetPositionAndRotation(Start, Quaternion.Euler(pitch, 0, roll));
            var box = ground.AddComponent<BoxCollider>();
            box.center = new Vector3(0, -.15f, 0);
            box.size = new Vector3(8, .3f, 8);
            Physics.SyncTransforms();
            float dt = 1f / hz, travel = 0;
            int steps = limit > 0 ? Mathf.RoundToInt(.37f * hz) : 36;
            int tell = limit > 0 ? Mathf.RoundToInt(.4f * hz) : 14;
            int strike = steps + tell;
            int impact = strike + Mathf.CeilToInt(.09f * hz);
            int frames = limit > 0 ? impact + 1 + Mathf.CeilToInt(.7f * hz) : strike + 24;
            rig.Advance(dt);
            for (int i = 0; i < frames; i++)
            {
                if (i < steps) owner.position += ground.transform.forward * (limit > 0 ? 3.8f * dt : .036f * direction);
                else if (i < strike) rig.Windup((i - steps + 1f) / tell);
                else if (i == strike) rig.Bite();
                else if (limit > 0 && i <= impact)
                {
                    // CommitBite requests horizontal travel. SafeStep can
                    // truncate the run against a wall before the full 76 cm.
                    float distance = Mathf.Min(limit, .76f * (i - strike) * dt / .09f);
                    owner.position += ground.transform.forward * ((distance - travel) / ground.transform.forward.z);
                    travel = distance;
                }
                else if (limit > 0 && i == impact + 1) rig.Die();
                rig.Advance(dt);
                surface.BakeMesh(baked);
                baked.GetVertices(vertices);
                clearance.Check(vertices, i);
                if (i < strike) continue;
                var matrix = ground.transform.worldToLocalMatrix * surface.transform.localToWorldMatrix;
                float lowest = float.PositiveInfinity;
                foreach (var p in vertices) lowest = Mathf.Min(lowest, matrix.MultiplyPoint3x4(p).y);
                Assert.That(lowest, Is.InRange(-.003f, .004f), $"Foot support at tick {i}");
            }
        }
        finally
        {
            Object.DestroyImmediate(baked);
            Object.DestroyImmediate(ground);
        }
    }

    [TestCase(0, 0, 0)]
    [TestCase(-13, 4, 0)]
    [TestCase(14, 0, 0)]
    [TestCase(-14, 0, 0)]
    [TestCase(0, 14, 0)]
    [TestCase(0, -14, 0)]
    [TestCase(0, 14, 1)]
    [TestCase(0, -14, -1)]
    [TestCase(14, 0, 2)]
    [TestCase(-14, 0, 2)]
    public void CollapsingHunterKeepsTheSkinnedCarapaceAndClawsAboveTheRamp(int slope, int roll, int motion)
    {
        var ground = new GameObject("Slope fixture") { layer = RuntimeNavMeshBuilder.GeometryLayer };
        var baked = new Mesh();
        var surface = owner.GetComponentInChildren<SkinnedMeshRenderer>();
        var vertices = new List<Vector3>(surface.sharedMesh.vertexCount);
        try
        {
            var clearance = new ShellClearance(surface, baked);
            ground.transform.SetPositionAndRotation(Start, Quaternion.Euler(slope, 0, roll));
            var box = ground.AddComponent<BoxCollider>();
            box.center = new Vector3(0, -.15f, 0);
            box.size = new Vector3(4, .3f, 4);
            Physics.SyncTransforms();
            rig.Advance(Tick);
            if (Mathf.Abs(motion) == 1)
            {
                for (int i = 0; i < 5; ++i)
                {
                    owner.position += ground.transform.right * (motion * .023f);
                    rig.Advance(Tick);
                }
            }
            else if (motion == 2)
            {
                rig.Windup(1);
                rig.Advance(.2f);
                rig.Bite();
                rig.Advance(.09f);
            }
            rig.Die();
            float lowest = float.PositiveInfinity, gap = 0;
            for (int i = 0; i < 43; ++i)
            {
                if (i > 0) rig.Advance(Tick);
                surface.BakeMesh(baked);
                var matrix = ground.transform.worldToLocalMatrix * surface.transform.localToWorldMatrix;
                baked.GetVertices(vertices);
                clearance.Check(vertices, i);
                float min = float.PositiveInfinity;
                foreach (var p in vertices) min = Mathf.Min(min, matrix.MultiplyPoint3x4(p).y);
                lowest = Mathf.Min(lowest, min);
                gap = Mathf.Max(gap, min);
                for (int leg = 0; leg < 6; ++leg)
                {
                    float height = ground.transform.InverseTransformPoint(rig.FootContact(leg)).y;
                    Assert.That(height, Is.GreaterThan(-.002f), $"penetration {leg} at tick {i}");
                    if (i == 42) Assert.That(height, Is.LessThan(.004f), $"contact {leg}");
                }
            }
            TestContext.WriteLine($"Skin min={lowest:F6} m, largest support gap={gap:F6} m");
            Assert.That(lowest, Is.GreaterThan(-.003f));
            Assert.That(gap, Is.LessThan(.004f));
        }
        finally
        {
            Object.DestroyImmediate(baked);
            Object.DestroyImmediate(ground);
        }
    }

    [Test]
    public void SlopedGeometryTiltsTheChestAndSupportsAllSixClaws()
    {
        var hill = new GameObject("Cinder slope") { layer = RuntimeNavMeshBuilder.GeometryLayer };
        try
        {
            hill.transform.SetPositionAndRotation(Start, Quaternion.Euler(-13, 0, 4));
            var slab = hill.AddComponent<BoxCollider>();
            slab.center = new Vector3(0, -.1f, 0);
            slab.size = new Vector3(4, .2f, 4);
            Physics.SyncTransforms();
            rig.Advance(Tick);
            for (int i = 0; i < 6; i++)
            {
                Vector3 point = hill.transform.InverseTransformPoint(rig.FootContact(i));
                Assert.That(point.y, Is.EqualTo(0).Within(.003f), "claw " + i);
            }
            Assert.That(Vector3.Angle(rig.Thorax.up, hill.transform.up), Is.LessThan(2));
            Assert.That(Vector3.Dot(owner.up, Vector3.up), Is.GreaterThan(.999f));
        }
        finally { Object.DestroyImmediate(hill); }
    }

    [Test]
    public void SkinnedClawTipsReachTheirSolvedContactsInEveryAction()
    {
        var skin = owner.GetComponentInChildren<SkinnedMeshRenderer>();
        var baked = new Mesh();
        try
        {
            float[] nearest = new float[6];
            var origin = new Vector3[6];
            void Check(string action)
            {
                skin.BakeMesh(baked);
                var frame = skin.transform.localToWorldMatrix;
                float lowest = float.PositiveInfinity;
                for (int i = 0; i < 6; i++)
                {
                    nearest[i] = float.PositiveInfinity;
                    origin[i] = rig.FootContact(i);
                }
                foreach (var p in baked.vertices)
                {
                    var v = frame.MultiplyPoint3x4(p);
                    lowest = Mathf.Min(lowest, v.y);
                    if (v.y > Start.y + .12f) continue;
                    for (int i = 0; i < 6; i++)
                        nearest[i] = Mathf.Min(nearest[i], (v - origin[i]).sqrMagnitude);
                }
                Assert.That(lowest - Start.y, Is.InRange(-.002f, .003f), action);
                for (int i = 0; i < 6; i++)
                    Assert.That(Mathf.Sqrt(nearest[i]), Is.LessThan(.004f), action + " claw " + i);
            }
            owner.rotation = Quaternion.Euler(0, -31, 0);
            rig.Advance(Tick);
            Check("rest");
            for (int i = 0; i < 12; i++)
            {
                owner.position += owner.forward * .036f;
                rig.Advance(Tick);
                Check("stride " + i);
            }
            rig.Windup(1);
            rig.Advance(.12f);
            Check("windup");
            rig.Bite();
            rig.Advance(.09f);
            Check("strike");
            rig.Die();
            rig.Advance(.7f);
            Check("fold");
        }
        finally { Object.DestroyImmediate(baked); }
    }

    [Test]
    public void CastBiteFlinchAndDeathMoveTheActualJointsWithoutMovingTheOwner()
    {
        Transform middle = Array.Find(owner.GetComponentInChildren<SkinnedMeshRenderer>().bones, t => t.name == "MiddleL");
        Quaternion neutral = middle.rotation;
        rig.Windup(1);
        rig.Advance(Tick);
        Assert.That(Quaternion.Angle(neutral, middle.rotation), Is.GreaterThan(12));
        Assert.That(rig.Head.position.y - Start.y, Is.GreaterThan(.313f));
        var withdrawn = rig.Mouth.position;
        rig.Bite();
        rig.Advance(.09f);
        Assert.That(rig.Mouth.position.z - withdrawn.z, Is.GreaterThan(.08f));
        rig.Advance(.26f);
        Assert.That(Quaternion.Angle(neutral, middle.rotation), Is.LessThan(.5f));
        rig.Windup(1);
        rig.Relax();
        rig.Flinch();
        rig.Advance(Tick);
        Assert.That((rig.Thorax.position - Start).z, Is.LessThan(-.009f));
        rig.Die();
        rig.Advance(.35f);
        rig.Die();
        rig.Advance(.36f);
        Assert.That(rig.IsDead, Is.True);
        Assert.That(rig.Thorax.position.y - Start.y, Is.LessThan(.32f));
        Assert.That(Mathf.Abs(rig.FootContact(0).x - Start.x), Is.LessThan(.32f));
        Vector3 still = rig.Head.position;
        rig.Windup(1);
        rig.Bite();
        rig.Advance(.09f);
        Assert.That(rig.Head.position, Is.EqualTo(still));
        Assert.That(owner.position, Is.EqualTo(Start));
    }
}
