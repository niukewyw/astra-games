using System;
using System.Collections.Generic;
using UnityEngine;

// One ring per kit, advanced after the operator has moved. The visual never
// participates in collision or controls the lifetime of this flight.
internal sealed class ReturnRotor : IDisposable
{
    internal enum Status { Flying, Caught, Lost }
    internal const float Radius=.106f, OutSpeed=18f, InSpeed=23f;
    internal const float OutDamage=52f, InDamage=72f;
    private const float Skin=.005f;
    private const int Mask=PlayerController.QueryMask;
    private const QueryTriggerInteraction All=QueryTriggerInteraction.Collide;
    private const QueryTriggerInteraction Solid=QueryTriggerInteraction.Ignore;
    private readonly TacticalKit kit;
    private readonly Vector3 heading;
    private readonly HashSet<EnemyAI> touched=new HashSet<EnemyAI>();
    private readonly List<Contact> contacts=new List<Contact>(8);
    private readonly RaycastHit[] casts=new RaycastHit[24];
    private readonly Collider[] overlaps=new Collider[16];
    private readonly RotorFlightView view;
    private Status state;
    internal Vector3 Position { get; private set; }
    internal float Outbound { get; private set; }
    internal bool Returning { get; private set; }

    private readonly struct Contact
    {
        internal readonly Collider volume;
        internal readonly EnemyAI actor;
        internal readonly float distance;
        internal readonly Vector3 point,normal;

        internal Contact(Collider part,EnemyAI unit,float span,Vector3 at,Vector3 face)
        {
            volume=part;
            actor=unit;
            distance=span;
            point=at;
            normal=face;
        }
    }

    // Hardware stops a disc. Articulated K-12 plates count as one pass
    // through their actor. Navigation and wide aim-assist triggers do neither.
    private static bool DirectContact(Collider part)=>
        part.gameObject.layer==ShotTrace.AppendageLayer &&
        (part.TryGetComponent<CryoSentryTarget>(out _) || part.TryGetComponent<LiftTank>(out _) ||
         BracerContact.IsLimb(part));

    internal static bool HandOpen(Vector3 start,Vector3 end)
    {
        if(Physics.CheckCapsule(start,end,Radius,Mask,Solid))return false;
        const int hardware=1<<ShotTrace.AppendageLayer;
        if(Physics.CheckCapsule(start,end,Radius,hardware,All))
            foreach(var part in Physics.OverlapCapsule(start,end,Radius,hardware,All))
                if(DirectContact(part))return false;
        return true;
    }

    internal static ReturnRotor Launch(TacticalKit source,Vector3 anchor,Vector3 hand,Ray sight)
    {
        if(!source || !source.Owner || !HandOpen(anchor,hand))return null;
        // Converge from the real hand toward the reticle, not the shoulder
        // camera. A wall between the eye and the hand is never a shortcut.
        var aim=ShotTrace.Cast(sight,TacticalKit.RotorReach,out var hit)?
            hit.point:sight.GetPoint(TacticalKit.RotorReach);
        var path=aim-hand;
        if(Vector3.Dot(path,sight.direction)<.12f || !HandOpen(hand,hand+path.normalized*.12f))return null;
        return new ReturnRotor(source,hand,path.normalized);
    }

    private ReturnRotor(TacticalKit source,Vector3 hand,Vector3 direction)
    {
        kit=source;
        Position=hand;
        heading=direction;
        view=RotorFlightView.Open(source.Owner,hand);
    }

    public void Dispose()
    {
        if(state==Status.Flying)state=Status.Lost;
        view?.Dispose();
    }

    internal void Recall()
    {
        if(Returning || state!=Status.Flying)return;
        Returning=true;
        touched.Clear();
        if(Application.isPlaying)AudioFeedback.Instance?.RotorTurn(Position);
    }

    internal Status Advance(Vector3 receiver,float seconds)
    {
        if(state!=Status.Flying || seconds<=0f)return state;
        if(!kit || !kit.Owner || kit.Owner.CurrentHealth<=0f || MissionDirector.IsGameOver)
            return state=Status.Lost;

        // A frame can straddle the turning point. Spend any leftover time
        // on the return leg, including a second independent contact pass.
        float time=seconds;
        for(int leg=0;leg<2 && time>0f;leg++)
        {
            var toHand=receiver-Position;
            float span=Returning ? toHand.magnitude : TacticalKit.RotorReach-Outbound;
            if(span<.00001f)
            {
                if(Returning)return state=HandOpen(Position,receiver)?Status.Caught:Status.Lost;
                Recall();
                continue;
            }
            float speed=Returning?InSpeed:OutSpeed;
            var axis=Returning?toHand/span:heading;
            float step=Mathf.Min(span,time*speed);
            if(!Sweep(axis,step,out var blocker))return state=Status.Lost;
            bool stopped=blocker.collider;
            float covered=stopped?Mathf.Max(0f,blocker.distance-Skin):step;
            Position+=axis*covered;
            if(!Returning)Outbound+=covered;
            view?.Travel(Position,covered,Returning,span-covered);
            if(stopped && Application.isPlaying)
            {
                TacticalSignals.Contact(blocker.point,blocker.normal,false,3);
                NoiseSystem.Emit(Position,5f,.32f,kit.Owner.gameObject);
            }
            if(!stopped && step<span)break;
            if(Returning)return state=stopped?Status.Lost:Status.Caught;
            time-=(stopped?blocker.distance:covered)/speed;
            Recall();
        }
        return state;
    }

    // Do not assume SphereCast returns the nearest item first or reports an
    // initial overlap. A moving door can enclose the whole disc between ticks.
    private bool Sweep(Vector3 axis,float length,out RaycastHit blocker)
    {
        blocker=default;
        contacts.Clear();
        var initial=overlaps;
        int count=Physics.OverlapSphereNonAlloc(Position,Radius,initial,Mask,All);
        if(count==initial.Length)
        {
            initial=Physics.OverlapSphere(Position,Radius,Mask,All);
            count=initial.Length;
        }
        for(int i=0;i<count;i++)
        {
            var part=initial[i];
            if(!part || (part.isTrigger && !DirectContact(part)))continue;
            var actor=part.GetComponentInParent<EnemyAI>();
            if(!actor)return false;
            if(!touched.Contains(actor))
                contacts.Add(new Contact(part,actor,0f,part.ClosestPoint(Position),-axis));
        }

        var hits=casts;
        count=Physics.SphereCastNonAlloc(Position,Radius,axis,hits,length,Mask,All);
        if(count==hits.Length)
        {
            hits=Physics.SphereCastAll(Position,Radius,axis,length,Mask,All);
            count=hits.Length;
        }
        float first=float.PositiveInfinity;
        for(int i=0;i<count;i++)
        {
            var hit=hits[i];
            var part=hit.collider;
            if(!part || (part.isTrigger && !DirectContact(part)))continue;
            var actor=part.GetComponentInParent<EnemyAI>();
            if(!actor)
            {
                if(hit.distance<first){first=hit.distance;blocker=hit;}
            }
            else if(!touched.Contains(actor))
                contacts.Add(new Contact(part,actor,hit.distance,
                    hit.distance>0f?hit.point:part.ClosestPoint(Position),hit.distance>0f?hit.normal:-axis));
        }

        if(contacts.Count>1)contacts.Sort((a,b)=>a.distance.CompareTo(b.distance));
        foreach(var touch in contacts)
        {
            if(touch.distance>=first-.0001f)break;
            var actor=touch.actor;
            if(!actor || !touch.volume || actor.State==EnemyState.Dead || touched.Contains(actor))continue;
            // A body clipped into a thin panel must not expose its far side
            // merely because the swept sphere grazes the protruding edge.
            var body=actor.IsWildlife ? touch.volume : actor.MainHitVolume;
            var centre=body ? body.bounds.center : touch.volume.bounds.center;
            if(!TacticalImpact.Clear(Position+axis*touch.distance,centre))continue;
            touched.Add(actor);
            if(!kit.Hurt(actor,Returning?InDamage:OutDamage,touch.point,axis,touch.volume))continue;
            if(Application.isPlaying)
            {
                TacticalSignals.Contact(touch.point,touch.normal,true,4);
                NoiseSystem.Emit(touch.point,5f,.32f,kit.Owner.gameObject);
            }
            if(MissionDirector.IsGameOver || !kit.Owner || kit.Owner.CurrentHealth<=0f)return false;
        }
        return true;
    }
}
