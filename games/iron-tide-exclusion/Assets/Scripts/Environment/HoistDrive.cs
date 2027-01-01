using System;
using UnityEngine;

/// <summary>
/// A pair of 442 mm pitch-radius sheaves and a 1:1 counterweight. All five joints are
/// derived from the same absolute car displacement, including on a restored save.
/// </summary>
public sealed class HoistDrive
{
    private const float Radius=.442f;
    private readonly Transform left,right,ballast;
    private readonly Quaternion homeLeft,homeRight;
    private readonly Vector3 homeBallast;
    private readonly Rope fall,back;
    private readonly struct Rope
    {
        private readonly Vector3 scale;
        private readonly Transform root;
        private readonly int upAxis;
        public Rope(Transform node)
        {
            root=node;
            scale=node.localScale;
            // FBX imports can keep a z-up pivot even with y-up world transforms.
            Vector3 axis=root.InverseTransformDirection(Vector3.up);
            upAxis=Mathf.Abs(axis.y)>.999f?1:Mathf.Abs(axis.z)>.999f?2:
                throw new InvalidOperationException("Unexpected hoist rope orientation "+node.name);
        }
        public void Set(float ratio)
        {
            var size=scale;
            size[upAxis]*=ratio;
            root.localScale=size;
        }
    }
    public HoistDrive(Transform assembly)
    {
        var nodes=assembly.GetComponentsInChildren<Transform>(true);
        Transform Part(string key)
        {
            var part=Array.Find(nodes,t=>t.name==key);
            if (!part)throw new InvalidOperationException("Missing hoist joint "+key);
            WorkshopAnchor.Pin(part);
            return part;
        }
        left=Part("LiftSheaveLeft");right=Part("LiftSheaveRight");
        ballast=Part("LiftBallast");
        fall=new Rope(Part("LiftFall"));back=new Rope(Part("LiftReturn"));
        homeLeft=left.rotation;homeRight=right.rotation;
        homeBallast=ballast.position;
    }
    public void Set(float height)
    {
        float h=Mathf.Clamp(height,0,TideDeck.Gallery);
        float angle=h/Radius*Mathf.Rad2Deg;
        left.rotation=Quaternion.AngleAxis(-angle,Vector3.forward)*homeLeft;
        right.rotation=Quaternion.AngleAxis(angle,Vector3.forward)*homeRight;
        ballast.position=homeBallast-Vector3.up*h;
        fall.Set((7.6f-h)/7.6f);
        back.Set(1f+h);
    }
}
