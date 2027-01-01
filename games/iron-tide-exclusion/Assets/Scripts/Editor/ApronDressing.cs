using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>One persistent mesh for the painted routes, landing marks and welded stops on the Mare apron.</summary>
public static class ApronDressing
{
    private const string MeshPath = "Assets/Art/Foundry/ApronDressing.asset";
    private const string Node = "Apron paint and tie-downs";
    private const float Deck = -.1f;
    private const float Paint = Deck + .008f;
    private const float Print = Deck + .014f;
    private const int Amber = 0, Ivory = 1, Navy = 2, Steel = 3;

    // The existing deck references this mesh asset. Refreshing its paint does
    // not require overwriting the layout or any gameplay anchors.
    internal static void Refresh(Transform yard,Transform fixtures) => Build(yard,fixtures,out _);

    private static Mesh Build(Transform yard, Transform fixtures, out Batch batch)
    {
        if (!yard || !fixtures) throw new ArgumentNullException(!yard ? nameof(yard) : nameof(fixtures));
        batch = new Batch();
        foreach (Transform part in fixtures)
        {
            bool crane = part.name.StartsWith("FoundryDockCrane", StringComparison.Ordinal);
            bool ship = part.name.StartsWith("FoundryDockSkiff", StringComparison.Ordinal);
            bool cover = part.name=="FoundryShoreTarp" || part.name=="FoundryShoreShield" ||
                part.name=="FoundryShoreReel" || part.name=="FoundryShoreCompressor";
            if (!crane && !ship && !cover) continue;
            var origin = yard.InverseTransformPoint(part.position);
            var forward = yard.InverseTransformDirection(part.forward);
            var frame = new Frame(new Vector2(origin.x, origin.z), new Vector2(forward.x, forward.z).normalized);
            if (crane) batch.Crane(frame);
            else if (ship) batch.Ship(frame);
            else batch.KeepClear(frame, 5.5f, 1f);
        }
        batch.Routes();
        batch.Zones();
        Mesh mesh = AssetDatabase.LoadAssetAtPath<Mesh>(MeshPath);
        bool create = !mesh;
        if (create) mesh = new Mesh { name = "ApronDressing" };
        batch.Write(mesh);
        if (create) AssetDatabase.CreateAsset(mesh, MeshPath);
        else EditorUtility.SetDirty(mesh);
        AssetDatabase.SaveAssetIfDirty(mesh);
        return mesh;
    }

    /// <summary>Call once after placing the grounded fixtures, before saving the MareDeck prefab.</summary>
    public static void Place(Transform yard, Transform fixtures)
    {
        var mesh = Build(yard, fixtures, out var batch);
        var materials = new[] {
            HeliosLayoutBaker.Material("FND_Amber"), HeliosLayoutBaker.Material("FND_Enamel"),
            HeliosLayoutBaker.Material("FND_Navy"), HeliosLayoutBaker.Material("FND_Gunmetal")
        };
        Transform root = yard.Find(Node);
        if (!root) root = HeliosLayoutBaker.Mark(Node, yard, Vector3.zero);
        var filter = root.GetComponent<MeshFilter>();
        if (!filter) filter = root.gameObject.AddComponent<MeshFilter>();
        var renderer = root.GetComponent<MeshRenderer>();
        if (!renderer) renderer = root.gameObject.AddComponent<MeshRenderer>();
        filter.sharedMesh = mesh;
        renderer.sharedMaterials = materials;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = true;
        renderer.lightProbeUsage = LightProbeUsage.Off;
        Debug.Log($"APRON_DRESSED triangles={batch.Triangles} vertices={mesh.vertexCount} groups={mesh.subMeshCount} gantryFeet={batch.GantryFeet} landingShoes={batch.LandingShoes}");
    }

    private readonly struct Frame
    {
        public readonly Vector2 Origin, Right, Ahead;
        public Frame(Vector2 origin, Vector2 ahead)
        {
            Origin = origin;
            Right = new Vector2(ahead.y,-ahead.x);
            Ahead = ahead;
        }
        public Vector2 At(float u, float v) => Origin + Right*u + Ahead*v;
        public Frame Offset(float u, float v) => new Frame(At(u,v),Ahead);
    }

    private sealed class Batch
    {
        private readonly List<Vector3> vertices = new List<Vector3>(6000);
        private readonly List<Vector2> uv = new List<Vector2>(6000);
        private readonly List<int>[] indices = { new List<int>(), new List<int>(), new List<int>(), new List<int>() };
        private readonly List<Rect> clear = new List<Rect>();
        private static readonly Vector2 North = new Vector2(0,1);
        public int GantryFeet { get; private set; }
        public int LandingShoes { get; private set; }
        public int Triangles => (indices[0].Count + indices[1].Count + indices[2].Count + indices[3].Count)/3;

        public void Write(Mesh mesh)
        {
            if (vertices.Count == 0 || vertices.Count > 65535)
                throw new InvalidOperationException("Invalid apron dressing mesh size");
            mesh.Clear();
            mesh.SetVertices(vertices);
            mesh.SetUVs(0,uv);
            mesh.subMeshCount=indices.Length;
            for (int i=0; i<indices.Length; ++i) mesh.SetTriangles(indices[i],i,false);
            mesh.RecalculateNormals();
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
        }

        // Points in a face run clockwise in the XZ view. Side faces use vertical UVs.
        private static Vector3 V(Vector2 p,float y) => new Vector3(p.x,y,p.y);
        private void Face(int material, params Vector3[] points)
        {
            var n=Vector3.Cross(points[1]-points[0],points[2]-points[0]);
            var first=vertices.Count;
            var bucket=indices[material];
            bool horizontal=Mathf.Abs(n.y)>=Mathf.Max(Mathf.Abs(n.x),Mathf.Abs(n.z));
            bool alongX=Mathf.Abs(n.z)>Mathf.Abs(n.x);
            foreach(var p in points)
            {
                vertices.Add(p);
                uv.Add(.5f*(horizontal ? new Vector2(p.x,p.z) : new Vector2(alongX ? p.x : p.z,p.y)));
            }
            for (int i=2; i<points.Length; ++i)
            {
                bucket.Add(first);
                bucket.Add(first+i-1);
                bucket.Add(first+i);
            }
        }
        private void RectFill(int mat,Frame f,float u,float v,float width,float length,float y=Paint)
        {
            float dx=width*.5f, dz=length*.5f;
            Face(mat,V(f.At(u-dx,v-dz),y),V(f.At(u-dx,v+dz),y),V(f.At(u+dx,v+dz),y),V(f.At(u+dx,v-dz),y));
        }
        private void Stripe(int mat,Vector2 a,Vector2 b,float w,float y=Paint)
        {
            Vector2 mid=(a+b)*.5f, span=b-a;
            RectFill(mat,new Frame(mid,span.normalized),0,0,w,span.magnitude,y);
        }
        private static Vector2[] Octagon(Frame f,float w,float l,float c)
        {
            float x=w*.5f,z=l*.5f;
            return new[] {f.At(-x+c,-z),f.At(-x,-z+c),f.At(-x,z-c),f.At(-x+c,z),
                f.At(x-c,z),f.At(x,z-c),f.At(x,-z+c),f.At(x-c,-z)};
        }
        private void Plate(int mat,Frame f,float w,float l,float corner,float y)
        {
            Vector2[] loop=Octagon(f,w,l,corner);
            Face(mat,Array.ConvertAll(loop,p=>V(p,y)));
        }
        private void Ring(Frame f,float w,float l,float c,float border)
        {
            Vector2[] a=Octagon(f,w,l,c);
            Vector2[] b=Octagon(f,w+border*2,l+border*2,c+border*.6f);
            for (int i=0;i<8;++i)
            {
                int j=(i+1)%8;
                Face(Steel,V(b[i],Paint),V(b[j],Paint),V(a[j],Paint),V(a[i],Paint));
            }
        }
        private void WeldedStop(Frame f,float width,float depth)
        {
            // Rounded low chock, shallow tapered shoulder, two captive bolts and short stitch welds.
            Vector2[] a=Octagon(f,width,depth,.037f);
            Vector2[] b=Octagon(f,width-.036f,depth-.036f,.028f);
            float top=Deck+.067f;
            for (int i=0;i<8;++i)
            {
                int j=(i+1)%8;
                Face(Steel,V(a[i],Deck+.003f),V(a[j],Deck+.003f),V(b[j],top),V(b[i],top));
            }
            Face(Navy,Array.ConvertAll(b,p=>V(p,top)));
            RectFill(Amber,f,0,0,width*.46f,.04f,top+.004f);
            foreach (int side in new[]{-1,1})
            {
                Plate(Ivory,f.Offset(width*.339f*side,0),.041f,.041f,.012f,top+.005f);
                for(int k=-1;k<=1;k++)
                    RectFill(Navy,f,k*width*.271f,(depth*.5f+.014f)*side,width*.154f,.021f,Print);
            }
        }
        public void KeepClear(Frame f,float width,float length)
        {
            float x=(Mathf.Abs(f.Right.x)*width+Mathf.Abs(f.Ahead.x)*length)*.5f+.12f;
            float z=(Mathf.Abs(f.Right.y)*width+Mathf.Abs(f.Ahead.y)*length)*.5f+.12f;
            clear.Add(Rect.MinMaxRect(f.Origin.x-x,f.Origin.y-z,f.Origin.x+x,f.Origin.y+z));
        }
        public void Crane(Frame f)
        {
            foreach(int side in new[]{-1,1})
            {
                Frame shoe=f.Offset(6*side,0);
                KeepClear(shoe,2.42f,4.19f);
                Ring(shoe,2.01f,3.62f,.074f,.21f);
                foreach(int end in new[]{-1,1})
                {
                    foreach(int j in new[]{-1,1}) WeldedStop(shoe.Offset(.641f*j,1.915f*end),.388f,.165f);
                    RectFill(Amber,shoe,0,1.94f*end,.544f,.044f,Print);
                    RectFill(Ivory,shoe,1.123f*end,0,.04f,.613f,Print);
                }
                ++GantryFeet;
            }
        }
        public void Ship(Frame f)
        {
            KeepClear(f,5.61f,12.04f);
            foreach(int s in new[]{-1,1})
            foreach(float z in new[]{-3.025f,3.403f})
            {
                Frame foot=f.Offset(2.066f*s,z);
                Ring(foot,.971f,1.819f,.194f,.176f);
                foreach(int j in new[]{-1,1})
                {
                    WeldedStop(foot.Offset(0,.998f*j),.462f,.139f);
                    RectFill(Ivory,foot,.582f*s,.396f*j,.048f,.255f,Print);
                }
                ++LandingShoes;
            }
        }
        // Clip centre routes against the real floor positions of covers, landing assemblies and pillars.
        private void Route(int mat,float x,float from,float to,float width)
        {
            var spans=new List<Vector2>{new Vector2(from,to)};
            foreach(var rect in clear)
            {
                if (x+width*.5f<rect.xMin || x-width*.5f>rect.xMax) continue;
                for (int i=spans.Count-1;i>=0;--i)
                {
                    var piece=spans[i];
                    if (rect.yMax<=piece.x || rect.yMin>=piece.y) continue;
                    spans.RemoveAt(i);
                    if (rect.yMin-piece.x>.25f) spans.Add(new Vector2(piece.x,rect.yMin));
                    if (piece.y-rect.yMax>.25f) spans.Add(new Vector2(rect.yMax,piece.y));
                }
            }
            foreach(var span in spans) Stripe(mat,new Vector2(x,span.x),new Vector2(x,span.y),width);
        }
        private bool Free(float x,float z)
        {
            foreach(var rect in clear) if(rect.Contains(new Vector2(x,z))) return false;
            return true;
        }
        private void Path(Frame f,float u,int mat,params float[] points)
            => Stroke(f,u,mat,.0275f,points);
        private void Stroke(Frame f,float u,int mat,float radius,params float[] points)
        {
            // Intersect both painted edges at each corner so overlapping decals never fight for depth.
            Vector2 Point(int i) => f.At(u+points[i],points[i+1]);
            Vector2 Normal(Vector2 p) => new Vector2(-p.y,p.x).normalized;
            var a=Point(0);
            var n=Normal(Point(2)-a);
            var left=a+n*radius;
            var right=a-n*radius;
            for(int i=2;i<points.Length;i+=2)
            {
                var b=Point(i);
                var next=i+2<points.Length ? Normal(Point(i+2)-b) : n;
                var join=(n+next)*(radius/Mathf.Max(.16f,1f+Vector2.Dot(n,next)));
                Face(mat,V(left,Print),V(b+join,Print),V(b-join,Print),V(right,Print));
                left=b+join;
                right=b-join;
                n=next;
            }
        }
        // Purpose-drawn stencil glyphs. Only the metre chainage used on this apron is included.
        private void Number(Frame f,float u,int digit)
        {
            switch(digit)
            {
                case 1:
                    Path(f,u,Ivory,-.104f,.177f,.042f,.304f,.042f,-.32f);
                    break;
                case 2:
                    Path(f,u,Ivory,-.142f,.207f,-.078f,.306f,.078f,.306f,.145f,.234f,.145f,.102f,-.145f,-.192f,-.145f,-.305f,.158f,-.305f);
                    break;
                case 3:
                    Path(f,u,Ivory,-.147f,.304f,.128f,.304f,.128f,.176f,-.019f,.014f,.068f,.014f,.145f,-.071f,.145f,-.229f,.061f,-.306f,-.079f,-.306f,-.153f,-.23f);
                    break;
                case 4:
                    Path(f,u,Ivory,.007f,.305f,-.16f,-.081f,.155f,-.081f);
                    Path(f,u,Ivory,.077f,.089f,.077f,-.0535f);
                    Path(f,u,Ivory,.077f,-.1085f,.077f,-.329f);
                    break;
                case 6:
                    Path(f,u,Ivory,.105f,.316f,-.138f,.058f,-.138f,-.221f,-.071f,-.302f,.082f,-.302f,.144f,-.222f,.144f,-.062f,.065f,.012f,-.1105f,.012f);
                    break;
            }
        }
        private void Distance(float x,float z,int metres)
        {
            var f=new Frame(new Vector2(x,z),North);
            Plate(Navy,f,1.545f,.898f,.095f,Paint);
            Number(f,-.477f,metres/10);
            Number(f,-.04f,metres%10);
            Path(f,.444f,Amber,-.131f,-.295f,-.131f,.077f,0,-.106f,.132f,.077f,.132f,-.295f);
            RectFill(Amber,f,.444f,.27f,.247f,.05f,Print);
        }
        private void Crossing(int s,float start,float end)
        {
            var f=new Frame(new Vector2(0,-3.6f),North);
            for(float a=start;a<end;a+=3f)
            {
                float b=Mathf.Min(a+2.72f,end);
                if (b-a<.35f) continue;
                RectFill(Ivory,f,s*(a+b)*.5f,0,b-a,.109f);
                RectFill(Navy,f,s*(a+b)*.5f,.111f,b-a,.043f);
                RectFill(Ivory,f,s*(a+.054f),-.2175f,.108f,.326f);
            }
        }
        public void Routes()
        {
            KeepClear(new Frame(new Vector2(-6.8f,18.6f),North),11.95f,6.41f);
            KeepClear(new Frame(new Vector2(2.66f,18.6f),North),7.21f,4f);
            foreach(int s in new[]{-1,1})
            {
                for (int i=0;i<8;i++)
                {
                    // A six-metre service pitch with a clear .35 m break and a staggered guide line.
                    float z=-23f+6f*i;
                    Route(Amber,3.20f*s,z+.175f,Mathf.Min(z+5.825f,21f),.162f);
                    Route(Ivory,3.405f*s,z+.317f,Mathf.Min(z+5.684f,21f),.059f);
                    if(Free(3.61f*s,z+.37f) && Free(3.84f*s,z+.37f))
                    {
                        var f=new Frame(new Vector2(3.65f*s,z+.37f),North);
                        RectFill(Ivory,f,0,0,.416f,.065f);
                        RectFill(Ivory,f,-.09f*s,.157f,.236f,.038f);
                    }
                }
            }
            // Double chevrons face along the load lane. Leave the metre panels,
            // wheel stops and every keep-clear rectangle unobstructed.
            foreach (int s in new[]{-1,1})
                foreach (float z in new[]{-9.17f,-5.26f,-1.92f,2.82f,6.65f,9.93f})
                {
                    float x=2.47f*s;
                    var patch=Rect.MinMaxRect(x-.41f,z-.48f,x+.41f,z+.48f);
                    if(clear.Exists(r=>r.Overlaps(patch)))continue;
                    var f=new Frame(new Vector2(x,z),North);
                    foreach(float d in new[]{-.157f,.157f})
                        Stroke(f,0,Ivory,.054f,-.313f,d-.116f,0,d+.086f,.313f,d-.116f);
                    RectFill(Amber,f,.377f*s,0,.047f,.415f);
                }
            Distance(-2.145f,-12f,12);
            Distance(2.145f,0,24);
            Distance(-2.145f,12f,36);
            Crossing(-1,15.04f,24.355f);
            Crossing(1,11.51f,24.355f);
        }
        private void Approach(Frame f,int color)
        {
            for (int j=-1;j<=1;j+=2)
            {
                RectFill(color,f,j*1.18f,-.487f,.085f,.87f);
                RectFill(color,f,j*.94125f,-.09f,.3925f,.081f);
                for (int k=0;k<3;k++)
                {
                    float u=j*(.45f+k*.155f);
                    Stripe(color,f.At(u,-.193f),f.At(u-j*.175f,-.452f),.071f);
                }
            }
        }
        public void Zones()
        {
            // Three stopping marks face the actual pressure-lock seats in the west aisle.
            for(int i=0;i<3;i++)
            {
                var f=new Frame(new Vector2(-21.635f,-17.42f+2.82f*i),new Vector2(-1,0));
                foreach(int j in new[]{-1,1})
                {
                    RectFill(Ivory,f,j*.804f,0,.517f,.074f);
                    RectFill(Ivory,f,j*1.032f,.277f,.061f,.473f);
                }
                Plate(Navy,f,.617f,.607f,.083f,Paint);
                RectFill(Ivory,f,0,0,.419f,.138f,Print);
                RectFill(Ivory,f,0,-.13925f,.138f,.1405f,Print);
                RectFill(Ivory,f,0,.13925f,.138f,.1405f,Print);
            }
            // Pressure threshold, the two dispatch ramps and the passenger boarding ramp.
            Approach(new Frame(new Vector2(21.3f,-10.49f),new Vector2(0,-1)),Amber);
            Approach(new Frame(new Vector2(-19.917f,18.6f),new Vector2(1,0)),Ivory);
            Approach(new Frame(new Vector2(6.317f,18.6f),new Vector2(-1,0)),Ivory);
            Approach(new Frame(new Vector2(19.1f,4.914f),North),Ivory);
        }
    }
}
