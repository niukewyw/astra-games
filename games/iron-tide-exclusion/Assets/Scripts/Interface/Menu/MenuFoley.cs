using System;
using UnityEngine;

/// <summary>Local switch and handling sounds stay operable while the game listener is paused.</summary>
internal sealed class MenuFoley
{
    private readonly AudioSource selector,handling;
    private readonly AudioClip stepA,stepB,commit,release,seat;
    private int position;
    private float lastTick=-1;

    public MenuFoley(GameObject owner)
    {
        selector=NewSource(owner);
        handling=NewSource(owner);
        stepA=Clip("DetentA");
        stepB=Clip("DetentB");
        commit=Clip("Clasp");
        release=Clip("Unrack");
        seat=Clip("CaseSeat");
    }
    private static AudioClip Clip(string name)
    {
        var clip=Resources.Load<AudioClip>("Audio/"+name);
        if(!clip) throw new InvalidOperationException("Missing interface mechanical cue "+name);
        return clip;
    }
    private static AudioSource NewSource(GameObject host)
    {
        var source=host.AddComponent<AudioSource>();
        source.playOnAwake=false;
        source.spatialBlend=0;
        source.ignoreListenerPause=true;
        source.priority=72;
        source.loop=false;
        return source;
    }

    public void Tick()
    {
        if(Time.unscaledTime-lastTick<.072f || !selector)return;
        lastTick=Time.unscaledTime;
        selector.PlayOneShot((position++&1)==0?stepA:stepB,.17f*GameSettings.Current.effectsVolume);
    }
    public void Press()
    {
        if(!selector)return;
        lastTick=Time.unscaledTime+.185f;
        selector.PlayOneShot(commit,.28f*GameSettings.Current.effectsVolume);
    }
    public void Lift(bool raise)
    {
        if(!handling)return;
        handling.Stop();
        handling.clip=raise?release:seat;
        handling.volume=(raise?.48f:.58f)*GameSettings.Current.effectsVolume;
        handling.Play();
    }
}
