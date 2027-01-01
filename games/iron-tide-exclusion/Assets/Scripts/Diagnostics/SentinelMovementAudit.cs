#if TIDE_QA
using System;
using UnityEngine;

// One accumulator per real combatant, enabled only by -boreaudit.
// A view sample needs both a projected sensor inside the viewport and a
// physical first hit on this actor. A planned path alone never counts.
internal sealed class SentinelMovementAudit
{
    private const float Missing=-1f;
    private bool previousLive, previousInFrame, previousFlank, previousShelter, previousPeek;
    private bool previousRadio, previousReport, previousMove, previousInvestigate, dead;
    private float firstSight=Missing, firstDamage=Missing, firstNoise=Missing, firstSeen=Missing, end;
    private float visible, visibleFight, visibleWindup, stillFight, longestStill, still;
    private float visibleSide, visibleMove, preShotMove, totalMove, investigation, reportMove, fightMove, sheltered;
    private int samples, discontinuities, heard, muffled, rifles, flanks, hides, peeks, radio, reports, shots;
    private bool previousDeploy;
    private float deploy, visibleDeploy, bearingDegrees;
    private int rifleHeadings, impactHeadings, friendHeadings;
    private bool priorBrace;
    private float braceTravel, visibleBraceTravel, braceSeconds;
    private int braces, quietSteps;
    private EnemyType type;
    private SentinelRole role;
    private Vector3 last;

    private static bool InFrame(EnemyAI actor,Camera camera,Vector3 position)
    {
        if (!camera) return false;
        Vector3 eye=actor.Archetype==DroneRole.Ram ? actor.EyeCluster : position+Vector3.up*EnemyAI.EyeOffset;
        Vector3 screen=camera.WorldToViewportPoint(eye);
        if (screen.z<=0f || screen.x<0f || screen.x>1f || screen.y<0f || screen.y>1f) return false;
        return Physics.Linecast(camera.transform.position,eye,out var first,
            Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) &&
            first.collider.GetComponentInParent<EnemyAI>()==actor;
    }

    // Project world displacement onto the tangent of the line to the viewer.
    // Turning the camera or strafing past a stationary actor contributes zero.
    internal static float Sideways(Vector3 displacement,Vector3 toActor)
    {
        float horizontal=toActor.x*toActor.x+toActor.z*toActor.z;
        return horizontal<.0001f ? 0f :
            Mathf.Abs(displacement.x*toActor.z-displacement.z*toActor.x)/Mathf.Sqrt(horizontal);
    }

    internal void Tick(EnemyAI actor,Camera camera)
    {
        if (dead) return;
        dead=actor.State==EnemyState.Dead;
        if (!actor.isActiveAndEnabled && !dead) { previousLive=false; still=0f; return; }
        end=Time.time;
        if (firstDamage<0f && actor.CurrentHealth<actor.MaxHealth) firstDamage=end;
        heard=actor.NoiseAcceptedForProbe;
        muffled=actor.MuffledAcceptedForProbe;
        rifles=actor.RifleAcceptedForProbe;
        rifleHeadings=actor.RifleHeadingsForProbe;
        friendHeadings=actor.FriendHeadingsForProbe;
        quietSteps=actor.DeferredStepsForProbe;
        impactHeadings=actor.ImpactHeadingsForProbe;
        bearingDegrees=actor.BearingTurnForProbe;
        if (firstNoise<0f && heard>0) firstNoise=end;
        type=actor.Type;
        if (!dead || samples==0) role=actor.Role;
        if (dead) return;
        ++samples;
        if (firstSight<0f && actor.HasLineOfSight) firstSight=end;
        Vector3 point=actor.transform.position;
        bool inFrame=InFrame(actor,camera,point);
        if (firstSeen<0f && inFrame) firstSeen=end;
        bool seenBoth=inFrame && previousInFrame;
        bool fighting=actor.State==EnemyState.Combat;
        bool investigating=actor.State==EnemyState.Investigate;
        bool moving=actor.IsRepositioning;
        bool bracing=actor.BraceAge>=0f;
        if(bracing && !priorBrace)++braces;
        bool fromReport=actor.InvestigatingReport;
        if (actor.FlankingForProbe && !previousFlank) ++flanks;
        if (actor.ShelteredForProbe && !previousShelter) ++hides;
        if (actor.PeekingForProbe && !previousPeek) ++peeks;
        if (actor.IsRadioing && !previousRadio) ++radio;
        if (fromReport && !previousReport) ++reports;
        float dt=Time.deltaTime;
        Vector3 delta=point-last;
        delta.y=0f;
        float distance=delta.magnitude;
        bool contiguous=previousLive && distance<=actor.TuningForProbe.Speed*dt*2f+.10f;
        if (previousLive && !contiguous) ++discontinuities;
        if (contiguous)
        {
            if(priorBrace)
            {
                braceSeconds+=dt;
                braceTravel+=distance;
                if(seenBoth)visibleBraceTravel+=distance;
            }
            if (previousDeploy)
            {
                deploy+=distance;
                if (seenBoth) visibleDeploy+=distance;
            }
            if (previousInvestigate) investigation+=distance;
            if (previousReport) reportMove+=distance;
            if (previousMove)
            {
                totalMove+=distance;
                if (shots==0) preShotMove+=distance;
                if (seenBoth) visibleMove+=distance;
            }
            if (fighting) fightMove+=distance;
            if (actor.ShelteredForProbe && previousShelter) sheltered+=dt;
            if (seenBoth)
            {
                visible+=dt;
                if (actor.IsWindingUp) visibleWindup+=dt;
                if (fighting)
                {
                    visibleFight+=dt;
                    visibleSide+=Sideways(delta,point-camera.transform.position);
                }
            }
        }
        if (contiguous && seenBoth && fighting && actor.HasLineOfSight && !actor.IsWindingUp &&
            !actor.ShelteredForProbe && distance<dt*.16f)
        {
            still+=dt;
            stillFight+=dt;
            longestStill=Mathf.Max(still,longestStill);
        }
        else still=0f;
        shots=actor.PlayerImpactsForProbe+actor.MissedShotsForProbe;
        last=point;
        previousInFrame=inFrame;
        previousLive=true;
        priorBrace=bracing;
        previousMove=moving;
        previousDeploy=actor.DeployingForProbe;
        previousFlank=actor.FlankingForProbe;
        previousShelter=actor.ShelteredForProbe;
        previousPeek=actor.PeekingForProbe;
        previousRadio=actor.IsRadioing;
        previousReport=fromReport;
        previousInvestigate=investigating;
    }

    private float Span(float at)=>at<0f ? Missing : end-at;

    internal void Report(string mission,string id)
    {
        if (samples==0 && !dead) return;
        // Negative intervals mean no observed event. For survivors these
        // are observation windows ending with the route, not times to kill.
        if(braces>0 || quietSteps>0)
            Debug.Log(FormattableString.Invariant($"BORE_RESPONSE mission={mission} id={id} braces={braces} braceS={braceSeconds:F3} travelM={braceTravel:F3} viewedM={visibleBraceTravel:F3} deferredSteps={quietSteps}"));
        Debug.Log(FormattableString.Invariant($"BORE_MOTION mission={mission} id={id} type={type} role={role} dead={dead} samples={samples} discontinuities={discontinuities} shots={shots} sinceSeenS={Span(firstSeen):F3} sinceSightS={Span(firstSight):F3} sinceHitS={Span(firstDamage):F3} sinceNoiseS={Span(firstNoise):F3} viewS={visible:F3} viewCombatS={visibleFight:F3} viewChargeS={visibleWindup:F3} viewStillS={stillFight:F3} maxStillS={longestStill:F3} combatM={fightMove:F3} viewStrafeM={visibleSide:F3} maneuverM={totalMove:F3} beforeShotM={preShotMove:F3} viewManeuverM={visibleMove:F3} deployM={deploy:F3} viewDeployM={visibleDeploy:F3} flanks={flanks} hides={hides} shelterS={sheltered:F3} peeks={peeks} heard={heard} muffled={muffled} rifles={rifles} rifleHeadings={rifleHeadings} hitHeadings={impactHeadings} friendHeadings={friendHeadings} bearingDeg={bearingDegrees:F1} investigateM={investigation:F3} signalRuns={radio} relayRuns={reports} reportM={reportMove:F3}"));
    }
}
#endif
