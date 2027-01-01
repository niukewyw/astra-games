using UnityEngine;

// The shuttle is outside the pressure apron. Position integrates a smooth acceleration profile
// analytically so the rail contacts never jump at a stop, even across a long render frame.
[DisallowMultipleComponent]
public sealed class OreShuttle : MonoBehaviour
{
    public const float Limit=40.785f;
    public const float Run=10.2f;
    public const float Leg=19.8f;
    public const float Ramp=2.35f;
    private const float Peak=2*Limit/(Run-Ramp);
    private float clock;
    private Vector3 datum;
    public static float Travel(float elapsed,out float speed)
    {
        float legTime=Mathf.Repeat(elapsed,Leg*2);
        float dir=legTime<Leg?1:-1;
        float t=Mathf.Min(Mathf.Repeat(legTime,Leg),Run);
        bool decel=t>Run*.5f;
        float local=decel?Run-t:t;
        float a=Mathf.Clamp01(local/Ramp);
        speed=Peak*dir*a*a*(3f-2f*a);
        float metres=Peak*(local<Ramp?Ramp*a*a*a*(1-.5f*a):local-Ramp*.5f);
        return dir*(decel?Limit-metres:metres-Limit);
    }

    private void Awake()
    {
        datum=transform.localPosition;
        datum.z=0;
        WorkshopAnchor.Pin(transform);
    }
    private void Update()
    {
        if(Time.deltaTime<=0 || MissionDirector.IsGameOver)return;
        if (GameSettings.Current.reducedMotion)
        {
            if(AudioFeedback.Instance)AudioFeedback.Instance.RailMotor(transform,0f);
            return;
        }
        clock=Mathf.Repeat(clock+Time.deltaTime,Leg*2);
        float z=Travel(clock,out float velocity);
        transform.localPosition=datum+Vector3.forward*z;
        if(AudioFeedback.Instance)AudioFeedback.Instance.RailMotor(transform,Mathf.Abs(velocity)/Peak);
    }
}
