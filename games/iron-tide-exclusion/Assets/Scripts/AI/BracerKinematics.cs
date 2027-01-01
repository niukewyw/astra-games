using UnityEngine;

// The steel links do not scale. Pitch is solved in the authored YZ plane.
// A little lateral movement at the hip allows a paw to stay planted on turns.
internal static class BracerKinematics
{
    internal const float MinSleeve=.26656f;    // 196 drawing units
    internal const float PortraitHind=.31552f, PortraitFore=.00272f;
    internal const float WalkStride=.82f, RunStride=1.46f;
    internal static readonly Vector3 UpperPad=new Vector3(0,-.02176f,.287912f);
    internal static readonly Vector3 LowerPad=new Vector3(0,-.00952f,.289272f);

    internal readonly struct Leg
    {
        // Rotations in the robot's basis. Sleeve is in upper-link coordinates.
        internal readonly Quaternion Upper,Lower;
        internal readonly Vector3 Sleeve;
        internal Leg(Quaternion upper,Quaternion lower,Vector3 sleeve)
        {
            Upper=upper;
            Lower=lower;
            Sleeve=sleeve;
        }

        internal Vector3 Endpoint(Vector3 shin)=>Upper*Sleeve+Lower*shin;
    }

    internal static float Smooth(float value)
    {
        float x=Mathf.Clamp01(value);
        return x*x*(3f-2f*x);
    }

    internal static float SagittalLength(Vector3 v)=>Mathf.Sqrt(v.y*v.y+v.z*v.z);

    private static float Turn(Vector2 start,Vector2 end) =>
        Mathf.Atan2(start.x*end.y-start.y*end.x,Vector2.Dot(start,end))*Mathf.Rad2Deg;

    internal static Leg Solve(Vector3 arm,Vector3 shin,Vector3 reach,float compression)
    {
        // Undo abduction first, leaving the original two small fixed offsets
        // along the pins. With zero lateral travel this is exactly stance.py.
        float span=arm.x+shin.x;
        float down=Mathf.Sqrt(Mathf.Max(0,reach.x*reach.x+reach.y*reach.y-span*span));
        float tilt=Turn(new Vector2(span,-down),new Vector2(reach.x,reach.y));
        var bank=Quaternion.AngleAxis(Mathf.Clamp(tilt,-23f,23f),Vector3.forward);
        var plane=Quaternion.Inverse(bank)*reach;
        var target=new Vector2(plane.y,plane.z);
        var a=new Vector2(arm.y,arm.z);
        var b=new Vector2(shin.y,shin.z);
        float length=target.magnitude;
        float first=a.magnitude,second=b.magnitude;
        // Stop the rear piston before it would suspend the shoe above the
        // floor. Front bearings always request a full, fixed-length link.
        float shortest=Mathf.Min(first,MinSleeve);
        float stroke=Mathf.Clamp(compression,0f,1f)*(first-shortest);
        float active=Mathf.Clamp(first-stroke,Mathf.Min(first,length-second+.001f),first);
        var sleeve=new Vector3(arm.x,a.x*active/first,a.y*active/first);
        var n=length>.00001f?target/length:Vector2.left;
        float r=Mathf.Clamp(length,Mathf.Abs(active-second)+.00001f,active+second-.00001f);
        float projection=(active*active-second*second+r*r)/(2f*r);
        float side=Mathf.Sqrt(Mathf.Max(0f,active*active-projection*projection));
        // Both front elbows and rear knees fold back in the game frame.
        var knee=n*projection+new Vector2(-n.y,n.x)*side;
        return new Leg(bank*Quaternion.AngleAxis(Turn(a,knee),Vector3.right),
            bank*Quaternion.AngleAxis(Turn(b,n*r-knee),Vector3.right),sleeve);
    }

    // The front pairing alternates diagonally at low speed. During a rush
    // the two forefeet land in succession, followed by the two hind feet.
    internal static float Offset(int i,float run)
    {
        float trot=i==0 || i==3?0f:.5f;
        float bound=i switch {0=>0f,1=>.105f,2=>.50f,_=>.605f};
        return Mathf.Lerp(trot,bound,run);
    }
}
