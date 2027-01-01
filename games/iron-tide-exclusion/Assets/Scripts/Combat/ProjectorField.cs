using UnityEngine;

// Checked before any cooldown is committed. The K4 base is .646 by .34 m.
// Its long side follows local X and the front face points down local -Z.
internal enum ProjectorIssue
{
    None, Busy, Airborne, NoSurface, Moving, Tilt, Edge, Occupied, Blocked, Charging, Unavailable
}

internal static class ProjectorField
{
    internal const float Forward=2f;
    private const int Mask=PlayerController.QueryMask;
    private const QueryTriggerInteraction Solid=QueryTriggerInteraction.Ignore;

    internal static string Explain(ProjectorIssue issue)=>issue switch
    {
        ProjectorIssue.Busy=>"动作未结束",
        ProjectorIssue.Airborne=>"请先落地",
        ProjectorIssue.NoSurface=>"前方无落点",
        ProjectorIssue.Moving=>"需固定地面",
        ProjectorIssue.Tilt=>"需平整地面",
        ProjectorIssue.Edge=>"地面太窄",
        ProjectorIssue.Occupied=>"落点被占用",
        ProjectorIssue.Blocked=>"前方有遮挡",
        ProjectorIssue.Charging=>"冷却中",
        ProjectorIssue.Unavailable=>"装置不可用",
        _=>""
    };

    private static ProjectorIssue Support(Vector3 at,out Vector3 point)
    {
        point=default;
        if(!Physics.Raycast(at+Vector3.up*.47f,Vector3.down,out var contact,.91f,Mask,Solid))
            return ProjectorIssue.NoSurface;
        var surface=contact.collider;
        if(surface.attachedRigidbody || surface.GetComponentInParent<TideLift>() ||
           surface.GetComponentInParent<OreShuttle>() || surface.GetComponentInParent<BathyalWinch>() || surface.GetComponentInParent<IInteractable>()!=null)
            return ProjectorIssue.Moving;
        if(surface.gameObject.layer!=RuntimeNavMeshBuilder.GeometryLayer)return ProjectorIssue.Occupied;
        if(contact.normal.y<.99985f)return ProjectorIssue.Tilt;
        point=contact.point;
        return ProjectorIssue.None;
    }

    internal static ProjectorIssue Site(Vector3 feet,Vector3 direction,out Vector3 at,out Quaternion pose)
    {
        at=default;pose=Quaternion.identity;
        direction.y=0f;
        if(direction.sqrMagnitude<.0001f)return ProjectorIssue.NoSurface;
        direction.Normalize();
        var side=Vector3.Cross(Vector3.up,direction);
        pose=Quaternion.LookRotation(-direction,Vector3.up);
        var standing=Support(feet,out var basePoint);
        if(standing!=ProjectorIssue.None)return standing;
        var desired=basePoint+direction*Forward;
        // A slot can expose the floor to the camera without admitting the
        // K4 housing. Sweep its full profile from the operator's body.
        var source=feet+Vector3.up*.82f;
        var gap=desired+Vector3.up*.27f-source;
        var housing=new Vector3(.334f,.191f,.166f);
        if(Physics.CheckBox(source,housing,pose,Mask,Solid) ||
            Physics.BoxCast(source,housing,gap.normalized,out _,pose,gap.magnitude,Mask,Solid))
            return ProjectorIssue.Blocked;
        var cause=Support(desired,out var center);
        if(cause!=ProjectorIssue.None)return cause;
        if(Mathf.Abs(center.y-basePoint.y)>.19f)return ProjectorIssue.Edge;
        // A centre ray is not enough at a lip or an open stair tread.
        for(int i=-2;i<=2;i++)
        for(int j=-1;j<=1;j++)
        {
            if(i==0 && j==0)continue;
            var sample=center+side*(i*.17f)+direction*(j*.18f);
            var edge=Support(sample,out var foot);
            if(edge==ProjectorIssue.NoSurface)return ProjectorIssue.Edge;
            if(edge!=ProjectorIssue.None)return edge;
            if(Mathf.Abs(foot.y-center.y)>.012f)return ProjectorIssue.Edge;
        }
        // Occupancy is tested on the final orientation, including vertical
        // clearance for the top of the ring and a margin around its feet.
        if(Physics.CheckBox(center+Vector3.up*.235f,new Vector3(.37f,.22f,.21f),pose,Mask,Solid))
            return ProjectorIssue.Occupied;
        at=center+Vector3.up*.004f;
        return ProjectorIssue.None;
    }

    internal static int Discharge(TacticalKit kit,Vector3 outlet,EnemyAI[] chain,Vector3[] impacts)
    {
        if(!kit || !kit.Owner || kit.Owner.CurrentHealth<=0 || MissionDirector.IsGameOver ||
           ProductMenuController.IsPaused || TacticalImpact.Embedded(outlet))return 0;
        Vector3 from=outlet;
        int count=0;
        for(int step=0;step<ArcProjector.Links;++step)
        {
            float reach=step==0?ArcProjector.Radius:ArcProjector.Hop;
            EnemyAI best=null;
            float nearest=reach*reach;
            Vector3 to=default;
            foreach(var collider in Physics.OverlapSphere(from,reach,Mask,Solid))
            {
                var actor=collider.GetComponentInParent<EnemyAI>();
                if(!actor || actor.State==EnemyState.Dead || actor==best ||
                   (step>0 && actor==chain[0]) || (step>1 && actor==chain[1]))continue;
                var body=actor.MainHitVolume;
                var center=body?body.bounds.center:actor.transform.position;
                float d=(center-from).sqrMagnitude;
                if(d>nearest || (d==nearest && best && string.CompareOrdinal(actor.name,best.name)>=0))continue;
                // Every jump has its own physical sight test, including
                // the outgoing segment when the previous victim was killed.
                if(TacticalImpact.Embedded(center) || !TacticalImpact.Clear(from,center))continue;
                nearest=d;best=actor;to=center;
            }
            if(!best || !kit.Hurt(best,ArcProjector.Damage(step),to,(to-from).normalized))break;
            chain[step]=best;
            impacts[step]=to;
            ++count;
            from=to;
        }
        return count;
    }
}
