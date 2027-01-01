using UnityEngine;

// The magazine stays seated. The support hand samples just the approach and
// contact keys of the authored grip clip, then returns along the same path.
// Left-hand contact is independent of camera comfort and combat input timing.
internal struct PrismInspection
{
    internal struct Frame
    {
        internal float Weight, Grip, EaseIndex;
        internal Vector3 Position, Angles;
        internal void Apply(Transform gun)
        {
            if (Weight<=0f) return;
            gun.SetLocalPositionAndRotation(Vector3.Lerp(gun.localPosition,Position,Weight),
                Quaternion.Slerp(gun.localRotation,Quaternion.Euler(Angles),Weight));
        }
    }

    private Frame current, released;
    private float recovery, readyGrip;
    private bool wasInspecting;
    private static float Lift(float a,float b,float t) => Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(a,b,t));
    private static float Hold(float a,float b,float c,float d,float t) => Lift(a,b,t)*(1f-Lift(c,d,t));

    internal static Frame At(bool heavy,float progress,bool reduced)
    {
        float p=Mathf.Clamp01(progress);
        float reach=heavy ? Hold(.041f,.355f,.644f,.971f,p) : Hold(.079f,.353f,.645f,.937f,p);
        float inspect=heavy ? Hold(.025f,.321f,.704f,1f,p) : Hold(.012f,.286f,.684f,.998f,p);
        var frame=new Frame {Weight=inspect*(reduced?.63f:1f),EaseIndex=Hold(0f,.14f,.775f,.963f,p)};
        if(heavy)
        {
            // The palm cups the underside of the drum before canting the twin
            // rails toward the operator. The extra lift has a short settling beat.
            float roll=Hold(.345f,.596f,.621f,.823f,p);
            float seat=Hold(.33f,.408f,.42f,.546f,p);
            float settle=Hold(.439f,.506f,.531f,.655f,p);
            frame.Grip=reach*(.275f+.01f*seat+.008f*roll);
            frame.Position=new Vector3(.163f-.018f*roll,-.106f-.010f*roll+.010f*seat-.004f*settle,
                .344f-.032f*roll-.009f*seat);
            frame.Angles=new Vector3(4f-2f*roll+2.3f*seat-.8f*settle,-46f-14f*roll,6f+15f*roll-4f*seat);
        }
        else
        {
            // The thumb checks the seated feed at the witness stripe, then
            // backs off while the carrier and release spring turn into view.
            float roll=Hold(.279f,.492f,.529f,.792f,p);
            float press=Hold(.386f,.46f,.498f,.587f,p);
            float back=Hold(.481f,.562f,.592f,.685f,p);
            frame.Grip=reach*(.248f+.045f*press+.008f*roll);
            frame.Grip=Mathf.Min(frame.Grip,.295f);
            frame.Position=new Vector3(.128f+.012f*roll,-.139f+.017f*roll+.004f*press-.003f*back,
                .271f+.016f*roll-.008f*back);
            frame.Angles=new Vector3(-5f+3.5f*roll+1.5f*back,-54f-7f*roll-2.3f*press,
                -16f+12f*roll-1.7f*press);
        }
        return frame;
    }

    internal Frame Advance(bool inspect,bool heavy,float progress,bool reduced,float dt,
        bool fire,bool reload,bool aim,float reloadPhase)
    {
        if(inspect)
        {
            current=At(heavy,progress,reduced);
            wasInspecting=true;
            readyGrip=0f;
            return current;
        }
        if(wasInspecting)
        {
            released=current;
            recovery=0f;
            // Keep an already grasped magazine in the palm until the true
            // reload catches up. No duplicate reach or early unlatching.
            readyGrip=reload ? current.Grip : 0f;
            wasInspecting=false;
        }
        recovery=Mathf.Min(.15f,recovery+dt);
        if(!reload || reloadPhase>=readyGrip) readyGrip=0f;
        if(recovery>=.15f && readyGrip<=0f) return current=default;
        if(fire) {released.Weight=0;released.EaseIndex=0;}
        current=released;
        float reset=fire ? 1f : Lift(0,aim?.093f:.123f,recovery);
        current.Weight*=1f-reset;
        current.EaseIndex*=1f-reset;
        current.Grip=Mathf.Max(readyGrip,released.Grip*(1f-Lift(0,.134f,recovery)));
        return current;
    }
}
