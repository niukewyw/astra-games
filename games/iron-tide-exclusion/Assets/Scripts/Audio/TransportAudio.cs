using UnityEngine;

public sealed partial class AudioFeedback
{
    private AudioSource railMotor;

    // The moving ore tender is transmitted as a low structure-borne hum through the suit.
    internal void RailMotor(Transform vehicle,float amount)
    {
        if(!drone || (!railMotor && amount<=0f))return;
        if(!railMotor)
        {
            railMotor=Source("East viaduct traction");
            railMotor.transform.SetParent(vehicle,false);
            railMotor.clip=drone;
            railMotor.spatialBlend=.97f;
            railMotor.rolloffMode=AudioRolloffMode.Linear;
            railMotor.minDistance=3.75f;
            railMotor.maxDistance=39;
            railMotor.dopplerLevel=.41f;
            railMotor.loop=true;
            railMotor.priority=167;
            railMotor.gameObject.AddComponent<AudioLowPassFilter>().cutoffFrequency=642f;
            railMotor.volume=0;
            railMotor.Play();
        }
        railMotor.pitch=.417f+amount*.302f;
        railMotor.volume=amount*.172f*options.ambienceVolume*(1-.74f*blend);
    }
}
