#if TIDE_QA
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using UnityEngine;

// Optional CPU skinning audit for the independent MAULFIT run. Dump posed
// vertices in hammer space in 0.01 mm steps (rounding error <= 0.00867 mm).
// Write topology only when first encountered and losslessly compress deltas.
// This never alters source geometry or requires readable production assets.
internal sealed class RuntimeMaulSkin : IDisposable
{
    private readonly List<SkinnedMeshRenderer> visible=new List<SkinnedMeshRenderer>();
    private readonly Dictionary<Mesh,Packet> table=new Dictionary<Mesh,Packet>();
    private readonly List<Vector3> positions=new List<Vector3>(24000);
    private readonly Mesh snapshot=new Mesh{name="Glove audit"};
    private readonly BinaryWriter stream;
    private int total;

    private sealed class Packet
    {
        internal readonly int Code;
        internal readonly int[] Previous,Delta;
        internal readonly byte[] Bytes;
        internal Packet(int id,int vertices)
        {
            Code=id;
            Previous=new int[vertices*3];
            Delta=new int[Previous.Length];
            Bytes=new byte[Previous.Length*4];
        }
        internal void Put(int index,float metres)
        {
            int value=Mathf.RoundToInt(metres*100000f);
            Delta[index]=value-Previous[index];
            Previous[index]=value;
        }
    }

    internal RuntimeMaulSkin()
    {
        var args=Environment.GetCommandLineArgs();
        int index=Array.IndexOf(args,"-logFile");
        if(index<0 || index+1>=args.Length)throw new ArgumentException("Expected an independent log");
        string root=Path.GetFullPath(Path.Combine(Application.dataPath,"..","..","Logs"));
        string file=Path.ChangeExtension(Path.GetFullPath(args[index+1]),"hands.gz");
        if(!file.StartsWith(root+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Keep the QA capture with its game log under Logs");
        stream=new BinaryWriter(new GZipStream(File.Open(file,FileMode.CreateNew,FileAccess.Write,FileShare.None),System.IO.Compression.CompressionLevel.Fastest));
        stream.Write(0x44533831);
    }

    internal void Capture(PlayerController actor,int layer,Matrix4x4 local,int frame)
    {
        actor.GetComponentsInChildren(false,visible);
        int count=0;
        foreach(var skin in visible)
        {
            if(skin.gameObject.layer!=layer || !skin.enabled || skin.forceRenderingOff || !skin.sharedMesh)continue;
            if(!skin.name.EndsWith("Hand_Mesh",StringComparison.Ordinal))continue;
            bool right=skin.name=="TriggerHand_Mesh";
            skin.BakeMesh(snapshot,false);
            snapshot.GetVertices(positions);
            if(positions.Count<100)throw new InvalidOperationException("Empty hand "+skin.name);
            var pose=local*skin.transform.localToWorldMatrix;
            bool known=table.TryGetValue(skin.sharedMesh,out var data);
            if(!known)
            {
                data=new Packet(table.Count+1,positions.Count);
                table[skin.sharedMesh]=data;
            }
            if(data.Previous.Length!=3*positions.Count)throw new InvalidOperationException("Topology changed "+skin.name);
            stream.Write(frame);
            stream.Write(known?data.Code:-data.Code);
            if(!known)
            {
                var faces=snapshot.triangles;
                stream.Write(right?1:0);
                stream.Write(positions.Count);
                stream.Write(faces.Length);
                var bytes=new byte[faces.Length*4];
                Buffer.BlockCopy(faces,0,bytes,0,bytes.Length);
                stream.Write(bytes);
                Debug.Log($"MAUL_SKIN key={data.Code} layer={layer} mesh={skin.name} vertices={positions.Count} triangles={faces.Length/3}");
            }
            for(int i=0;i<positions.Count;i++)
            {
                var p=pose.MultiplyPoint3x4(positions[i]);
                data.Put(i*3,p.x);
                data.Put(i*3+1,p.y);
                data.Put(i*3+2,p.z);
            }
            Buffer.BlockCopy(data.Delta,0,data.Bytes,0,data.Bytes.Length);
            stream.Write(data.Bytes);
            ++count;
            ++total;
        }
        if(count!=2)throw new InvalidOperationException($"Expected 2 gloves, found {count} layer={layer}");
    }

    public void Dispose()
    {
        stream.Write(-1);
        stream.Write(total);
        stream.Dispose();
        UnityEngine.Object.Destroy(snapshot);
    }
}
#endif
