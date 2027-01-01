using NUnit.Framework;
using UnityEngine;
using UnityEditor;
using Unity.Collections;

public sealed class PrismTransferTests
{
    [TestCase(30)]
    [TestCase(60)]
    [TestCase(120)]
    [TestCase(240)]
    public void OpticsReturnThroughTheHandoverWithoutChangingTheWorldRay(int fps)
    {
        var rest=new Vector2(PlayerController.BaseFov,78);
        foreach(var amount in new[]{0f,.16f,.54f,1f})
        {
            var from=Vector2.Lerp(rest,new Vector2(.67f*PlayerController.BaseFov,53),amount);
            var previous=PrismRig.LensForProbe(from,0f);
            Assert.That(Vector2.Distance(previous,from),Is.LessThan(.0001f));
            for(int frame=1;frame<=Mathf.CeilToInt(fps*.25f);frame++)
            {
                float elapsed=(float)frame/fps;
                var sample=PrismRig.LensForProbe(from,elapsed);
                var step=sample-previous;
                Assert.That(step.x,Is.GreaterThanOrEqualTo(-.0001f));
                Assert.That(step.y,Is.GreaterThanOrEqualTo(-.0001f));
                Assert.That(step.x*fps,Is.LessThan(.33f*PlayerController.BaseFov*9f+.01f));
                Assert.That(step.y*fps,Is.LessThan(225.1f));
                previous=sample;
            }
            Assert.That(Vector2.Distance(previous,rest),Is.LessThan(.0001f));
            float t=PrismRig.HandoverForProbe;
            Assert.That(Vector2.Distance(PrismRig.LensForProbe(from,t-.00001f),
                PrismRig.LensForProbe(from,t+.00001f)),Is.LessThan(.012f));
        }
    }

    [TestCase("PrismV2",1f)]
    [TestCase("Caldera",1f)]
    [TestCase("Magnet",1f)]
    [TestCase("PrismV2",.28f)]
    [TestCase("Caldera",.28f)]
    [TestCase("Magnet",.28f)]
    public void TransferPreservesInterruptedGripAndClearsTheBottomFrustum(string id,float motion)
    {
        var profile=Resources.Load<WeaponProfile>("Station/"+id+"Spec");
        var rig=new GameObject("Transfer test "+id).AddComponent<PrismRig>();
        var baked=new Mesh();
        try
        {
            rig.OpenForProbe(profile);
            Assert.That(rig.LeftHand && rig.RightHand && rig.LeftForearm && rig.RightForearm,Is.True);
            var renderers=rig.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            Assert.That(renderers.Length,Is.EqualTo(2));
            var rigid=rig.GetComponentsInChildren<MeshFilter>(true);
            float high=float.NegativeInfinity;
            foreach(float phase in new[]{0f,.25f,.36f,.5f,.72f,.84f})
            {
                rig.transform.SetPositionAndRotation(Vector3.zero,Quaternion.identity);
                rig.SeekForProbe(.32f,phase,true);
                Vector3 hand=rig.LeftHand.position,magazine=rig.Magazine.position;
                var start=phase==0 ? new Pose(profile.aimPosition,Quaternion.identity)
                    : new Pose(profile.hipPosition+profile.reloadOffset,Quaternion.Euler(profile.reloadEuler));
                var first=PrismRig.TransferForProbe(start,profile.Heavy,true,0,motion);
                Assert.That(Vector3.Distance(first.position,start.position),Is.LessThan(.00001f));
                Assert.That(Quaternion.Angle(first.rotation,start.rotation),Is.LessThan(.1f));
                for(int step=1;step<=12;step++)
                {
                    var pose=PrismRig.TransferForProbe(start,profile.Heavy,true,PrismRig.HandoverForProbe*step/12f,motion);
                    rig.transform.SetPositionAndRotation(pose.position,pose.rotation);
                    Assert.That(Vector3.Distance(rig.transform.InverseTransformPoint(rig.Magazine.position),magazine),Is.LessThan(.0001f));
                    Assert.That(Vector3.Distance(rig.transform.InverseTransformPoint(rig.LeftHand.position),hand),Is.LessThan(.0001f));
                }
                foreach(var part in rigid)
                {
                    // Fixed housings need only a single sample. Animated parts
                    // and each baked glove must pass at every release pose.
                    if(phase!=0 && !part.transform.IsChildOf(rig.Magazine)) continue;
                    if(!part.sharedMesh) continue;
                    high=Mathf.Max(high,Highest(part.sharedMesh,part.transform));
                }
                foreach(var skin in renderers)
                {
                    skin.BakeMesh(baked);
                    high=Mathf.Max(high,Highest(baked,skin.transform));
                }
            }
            Assert.That(high,Is.LessThan(-.008f),"Projected vertex above handover margin, metres");
            var hip=new Pose(profile.hipPosition,Quaternion.identity);
            var entry=PrismRig.TransferForProbe(hip,profile.Heavy,false,PrismRig.HandoverForProbe,motion);
            Assert.That(Vector3.Distance(entry.position,rig.transform.position),Is.LessThan(.0001f));
            Assert.That(Quaternion.Angle(entry.rotation,rig.transform.rotation),Is.LessThan(.1f));
            var finish=PrismRig.TransferForProbe(hip,profile.Heavy,false,.25f,motion);
            Assert.That(Vector3.Distance(finish.position,hip.position),Is.LessThan(.00001f));
            Assert.That(Quaternion.Angle(finish.rotation,hip.rotation),Is.LessThan(.1f));
        }
        finally
        {
            Object.DestroyImmediate(baked);
            rig.CloseForProbe();
            Object.DestroyImmediate(rig.gameObject);
        }
    }

    private static float Highest(Mesh mesh,Transform root)
    {
        using var data=MeshUtility.AcquireReadOnlyMeshData(mesh);
        using var p=new NativeArray<Vector3>(mesh.vertexCount,Allocator.Temp);
        data[0].GetVertices(p);
        float top=float.NegativeInfinity;
        var matrix=root.localToWorldMatrix;
        float tangent=Mathf.Tan(39f*Mathf.Deg2Rad);
        foreach(var vertex in p)
        {
            var point=matrix.MultiplyPoint3x4(vertex);
            top=Mathf.Max(top,point.y+tangent*point.z);
        }
        return top;
    }
}
