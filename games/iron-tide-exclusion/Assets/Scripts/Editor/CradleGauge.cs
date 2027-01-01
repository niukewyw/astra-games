using System;
using Unity.Collections;
using UnityEditor;
using UnityEngine;
using Object=UnityEngine.Object;

/// <summary>Measure the underside of assembled guns, including flat faces between widely spaced vertices.</summary>
public static class CradleGauge
{
    private sealed class Area
    {
        private readonly Rect zone;
        private readonly Vector3[] points=new Vector3[12],scratch=new Vector3[12];
        public readonly string Label;
        public float Bottom=float.PositiveInfinity;
        public Vector3 Contact;
        public string Part="";
        public Area(string label,float x,float z,float width,float depth)
        {
            zone=new Rect(x-width*.5f,z-depth*.5f,width,depth);Label=label;
        }

        public void Check(Vector3 a,Vector3 b,Vector3 c,string part)
        {
            if(a.y>=Bottom && b.y>=Bottom && c.y>=Bottom)return;
            points[0]=a;points[1]=b;points[2]=c;
            int count=Cut(points,3,scratch,0,zone.xMin,1);
            count=Cut(scratch,count,points,0,zone.xMax,-1);
            count=Cut(points,count,scratch,2,zone.yMin,1);
            count=Cut(scratch,count,points,2,zone.yMax,-1);
            for(int i=0;i<count;i++) if(points[i].y<Bottom)
            {
                Bottom=points[i].y;
                Part=part;
                Contact=points[i];
            }
        }
        private static int Cut(Vector3[] input,int n,Vector3[] output,int axis,float limit,float sign)
        {
            if(n==0) return 0;
            int count=0;
            Vector3 a=input[n-1];
            float da=(a[axis]-limit)*sign;
            for(int i=0;i<n;i++)
            {
                var b=input[i];float db=(b[axis]-limit)*sign;
                if((da<0)!=(db<0)) output[count++]=Vector3.LerpUnclamped(a,b,da/(da-db));
                if(db>=0) output[count++]=b;
                a=b;
                da=db;
            }
            return count;
        }
    }

    [MenuItem("Iron Tide Exclusion/Art/Measure case seating")]
    public static void Survey()
    {
        Calibrate("PrismV2Spec",true);
        Calibrate("CalderaSpec",true);
        if(Resources.Load<WeaponProfile>("Station/MagnetSpec"))Calibrate("MagnetSpec",true);
    }

    public static InspectionCradle.Fit Calibrate(string id,bool verbose=false)
    {
        var profile=Resources.Load<WeaponProfile>("Station/"+id);
        var gun=PrismActuator.CreateDisplay(profile,null);
        try
        {
            var min=Vector3.one*float.PositiveInfinity;
            var max=Vector3.one*float.NegativeInfinity;
            var parts=gun.GetComponentsInChildren<MeshRenderer>();
            foreach(var part in parts)
            {
                if(!part.enabled || !part.sharedMaterial || part.sharedMaterial.renderQueue>=3000)continue;
                using var buffer=MeshUtility.AcquireReadOnlyMeshData(part.GetComponent<MeshFilter>().sharedMesh);
                using var vertices=new NativeArray<Vector3>(buffer[0].vertexCount,Allocator.Temp);
                buffer[0].GetVertices(vertices);
                foreach(var v in vertices)
                {
                    var p=part.transform.TransformPoint(v);
                    min=Vector3.Min(min,p);
                    max=Vector3.Max(max,p);
                }
            }
            var pivot=(min+max)*.5f;
            gun.rotation=Quaternion.Euler(0,90,90);
            gun.position=-(gun.rotation*pivot);
            var regions=new[]{
                new Area("Underlay",0,0,908,379),
                new Area("Aft",-168,17,46,167),new Area("Fore",168,17,46,167),
                new Area("Fuse",256,-103,107,172),
                new Area("Tab",-324,0,78,156),new Area("Grip",-120,-119,142,115),
                new Area("Mag",-18,-104,124,149),new Area("Clamp",0,77,114,154),
                new Area("Brake",304,0,78,113)
            };
            foreach(var part in parts)
            {
                if(!part.enabled || !part.sharedMaterial || part.sharedMaterial.renderQueue>=3000)continue;
                var source=part.GetComponent<MeshFilter>().sharedMesh;
                using var snapshot=MeshUtility.AcquireReadOnlyMeshData(source);
                var mesh=snapshot[0];
                using var positions=new NativeArray<Vector3>(mesh.vertexCount,Allocator.Temp);
                mesh.GetVertices(positions);
                var world=new Vector3[mesh.vertexCount];
                for(int i=0;i<world.Length;i++)world[i]=part.transform.TransformPoint(positions[i])*1000;
                string label=part.name;
                for(int index=0;index<mesh.subMeshCount;index++)
                {
                    int size=mesh.GetSubMesh(index).indexCount;
                    using var indices=new NativeArray<int>(size,Allocator.Temp);
                    mesh.GetIndices(indices,index);
                    for(int j=0;j<size;j+=3)
                    {
                        var a=world[indices[j]];
                        var b=world[indices[j+1]];
                        var c=world[indices[j+2]];
                        foreach(var region in regions) region.Check(a,b,c,label);
                    }
                }
            }
            if(verbose) foreach(var r in regions)
                Debug.Log($"CRADLE {id} {r.Label} zMinMm={r.Bottom:F3} positionMm={r.Contact:F2} part={r.Part}");
            float aft=regions[1].Bottom;
            float fore=regions[2].Bottom;
            float height=Mathf.Max(6.6f-regions[0].Bottom,16f-Mathf.Min(aft,fore),45-regions[3].Bottom);
            float rearTravel=height+aft-20;
            float frontTravel=height+fore-20;
            if(!float.IsFinite(height) || !float.IsFinite(aft) || !float.IsFinite(fore) ||
                Mathf.Max(rearTravel,frontTravel)>10 || Mathf.Min(rearTravel,frontTravel)<-5)
                throw new InvalidOperationException("Case pad travel exceeded for "+id);
            Debug.Log($"SEAT {id} axis={pivot:F5} height={height:F2} rear={rearTravel:F2} front={frontTravel:F2} mm");
            return new InspectionCradle.Fit {profile=profile,center=pivot,height=height*.001f,
                aftTravel=rearTravel*.001f,foreTravel=frontTravel*.001f};
        }
        finally { Object.DestroyImmediate(gun.gameObject); }
    }
}
