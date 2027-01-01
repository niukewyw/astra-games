using System.Collections.Generic;
using UnityEngine;

public sealed partial class AudioFeedback
{
    // Pooled voices may change owners within a single frame. The serial prevents
    // an interrupted attack from stopping a second swimmer's copy of this cue.
    private readonly Dictionary<AudioSource,uint> pressureVoices=new Dictionary<AudioSource,uint>(22);
    private uint pressureSerial;
    private AudioClip drawPressure,releasePressure,chipNacre,collapse;
    internal struct DrawVoice
    {
        internal AudioFeedback bus;
        internal AudioSource voice;
        internal uint serial;
        internal bool Current => bus && voice && voice.clip==bus.drawPressure &&
            bus.pressureVoices.TryGetValue(voice,out var active) && active==serial;
        internal void Follow(Vector3 at)
        {
            if(Current)voice.transform.position=at;
        }
        internal void End()
        {
            if(Current)
            {
                voice.Stop();
                bus.pressureVoices.Remove(voice);
            }
            this=default;
        }
    }

    private void LoadMantle()
    {
        if(drawPressure)return;
        drawPressure=Load("MantleDraw");
        releasePressure=Load("MantleSurge");
        chipNacre=Load("MantleNick");
        collapse=Load("MantleFall");
    }

    internal DrawVoice MantleDraw(Vector3 at,float duration,float progress)
    {
        LoadMantle();
        // The listener pauses with mission time. Difficulty changes the visible
        // tell and the inhalation together. A late camera never restarts it.
        var voice=One(drawPressure,at,.83f,drawPressure.length/Mathf.Max(.5f,duration),.91f,29);
        if(!voice)return default;
        pressureVoices[voice]=++pressureSerial;
        if(progress>.04f && progress<.95f)
            voice.time=Mathf.Min(drawPressure.length-.01f,drawPressure.length*progress);
        return new DrawVoice{bus=this,voice=voice,serial=pressureSerial};
    }
    internal void MantleSurge(Vector3 at)
    {
        LoadMantle();
        One(releasePressure,at,.64f,1f,.96f,43);
    }
    internal void MantleChip(Vector3 at,bool weak)
    {
        LoadMantle();
        One(chipNacre,at,weak?.59f:.37f,weak?1.17f:.93f,.9f,103);
    }
    internal void MantleFall(Vector3 at)
    {
        LoadMantle();
        One(collapse,at,.63f,.98f,.97f,77);
    }
}
