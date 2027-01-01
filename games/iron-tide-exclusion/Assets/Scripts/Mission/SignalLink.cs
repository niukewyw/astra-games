using UnityEngine;

/// <summary>Local pulse targeting for the two gallery supply receivers.</summary>
public static class SignalLink
{
    public const int West=1,East=2;
    public const float MaxDistance=5.4f;
    // The receiver face is about 40 cm across. Leave room for weapon sway and
    // low sensitivity at the far edge without capturing a pulse aimed at the shaft.
    public static bool InBeam(Vector3 eye,Vector3 look,Vector3 point,Vector3 normal)
    {
        Vector3 delta=point-eye;
        float d2=delta.sqrMagnitude;
        if(!(d2>.01f && d2<=MaxDistance*MaxDistance) ||
            Vector3.Dot(delta,normal)>-.12f || eye.y<TideDeck.Gallery+.18f) return false;
        float projected=Vector3.Dot(look.normalized,delta);
        return projected>0 && d2-projected*projected<=.27f*.27f+.020f*d2;
    }

}
