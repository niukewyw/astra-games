using UnityEngine;

/// <summary>One rendering camera at a time. AI, hands, interactions and the audio
/// listener stay with the operator's physical eyes in either perspective.</summary>
[DisallowMultipleComponent]
public sealed class OperatorCamera : MonoBehaviour
{
    private static OperatorCamera live;
    private static bool preferred, leftShoulder;
    private Camera eye, shoulder, hands;
    private Light suitBounce;
    private PlayerController owner;
    private OperatorBody body;
    private WeaponSystem weapon;
    private float distance,zoom,side,returnDelay,tuck;
    private bool outside, initialized;
    private Vector3 previous,previousLens,previousForward,aimMark;
    private Quaternion previousOrbit;
    private const int Cover = RuntimeNavMeshBuilder.GeometryMask | 1 | (1 << 12);
    private static readonly Vector3 Centre = new Vector3(.5f,.5f,0);
    public static bool IsThirdPerson => live && live.outside && live.shoulder && live.shoulder.isActiveAndEnabled;
    public static bool Requested => preferred;
    // Tight cover and perspective changes never reset the preferred side.
    public static bool LeftShoulder => leftShoulder;
    public static Camera Display(PlayerController player) => player ? Display(player.PlayerCamera) : null;
    public static Camera Display(Camera camera) => IsThirdPerson && live.eye==camera ? live.shoulder : camera;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ClearSession()
    {
        live=null;
        preferred=leftShoulder=false;
    }

    // Called after movement, before any interaction, shot or tactical action.
    public static void Tick(PlayerController player,bool toggle,bool swap=false)
    {
        if(!player || !player.PlayerCamera || ProductMenuController.IsPaused || MissionDirector.IsGameOver)return;
        swap=swap && preferred && !toggle;
        if(swap)leftShoulder=!leftShoulder;
        if(toggle)preferred=!preferred;
        if(!preferred && (!live || live.owner!=player))return;
        if(!live || live.owner!=player)
        {
            if(live)live.Select(false);
            if(!player.TryGetComponent(out live))live=player.gameObject.AddComponent<OperatorCamera>();
            live.Bind(player);
        }
        if(!preferred)
        {
            live.initialized=false;
            live.Select(false);
            return;
        }
        live.Follow(swap);
    }

    public static void Suspend(PlayerController player)
    {
        if(!live || live.owner!=player)return;
        live.Select(false);
        live.initialized=false;
    }

    private void Bind(PlayerController player)
    {
        owner=player;
        eye=player.PlayerCamera;
        body=player.GetComponent<OperatorBody>();
        weapon=player.Weapon;
        if(!body && weapon && weapon.SlotCount>0)
        {
            OperatorBody.Fit(player,weapon,true);
            body=player.GetComponent<OperatorBody>();
        }
        hands=weapon && weapon.PresentedRig ? weapon.PresentedRig.Optics : null;
        if(shoulder)return;
        shoulder=new GameObject("Operator shoulder").AddComponent<Camera>();
        shoulder.transform.SetParent(transform,false);
        shoulder.CopyFrom(eye);
        shoulder.ResetWorldToCameraMatrix();
        shoulder.ResetProjectionMatrix();
        shoulder.ResetCullingMatrix();
        shoulder.enabled=false;
        // On this layer the character replaces the separately lit hand rig.
        // Use broad vertex fill to recover the folds on backlit cloth. Its
        // fixed position in the body frame keeps it still during swaps.
        var bounce=new GameObject("Suit bounce");
        bounce.transform.SetParent(transform,false);
        bounce.transform.localPosition=new Vector3(-.94f,1.16f,-2.23f);
        suitBounce=bounce.AddComponent<Light>();
        suitBounce.enabled=false;
        suitBounce.type=LightType.Point;
        suitBounce.cullingMask=1<<OperatorBody.Layer;
        suitBounce.shadows=LightShadows.None;
        suitBounce.renderMode=LightRenderMode.ForceVertex;
        suitBounce.color=new Color(.90f,.935f,1f);
        suitBounce.intensity=2.35f;
        suitBounce.range=6.5f;
        shoulder.nearClipPlane=.045f;
        shoulder.cullingMask=(eye.cullingMask & ~(1<<PrismRig.Layer)) | (1<<OperatorBody.Layer);
        if(eye.TryGetComponent<StationLens>(out var source))
            shoulder.gameObject.AddComponent<StationLens>().Exterior=source.Exterior;
    }

    private void Select(bool next)
    {
        if(outside==next)return;
        outside=next;
        if(eye)eye.enabled=!next;
        if(hands)hands.enabled=!next;
        if(shoulder)shoulder.enabled=next;
        if(suitBounce)suitBounce.enabled=next;
        if(body)body.External(next);
    }

    private void OnDisable()
    {
        Select(false);
        initialized=false;
        if(live==this)live=null;
    }

    private void LateUpdate()
    {
        if(!outside)return;
        if(ProductMenuController.IsTitle)
        {
            // The title stage owns its own camera, even when entered from a paused round.
            outside=initialized=false;
            if(shoulder)shoulder.enabled=false;
            if(suitBounce)suitBounce.enabled=false;
            if(body)body.External(false);
        }
        else if(MissionDirector.IsGameOver || !owner || (!owner.enabled && !ProductMenuController.IsPaused))
            Select(false);
    }

    internal static float NearRadius(float near,float vertical,float aspect)
    {
        float half=near*Mathf.Tan(vertical*Mathf.Deg2Rad*.5f);
        return Mathf.Max(.117f,Mathf.Sqrt(near*near+half*half*(1+aspect*aspect))+.027f);
    }

    internal static float ClearDistance(Vector3 from,Vector3 delta,float radius)
    {
        float length=delta.magnitude;
        if(length<.0001f || Physics.CheckSphere(from,radius,Cover,QueryTriggerInteraction.Ignore))return 0;
        var axis=delta/length;
        if(Physics.SphereCast(from,radius,axis,out var hit,length,Cover,QueryTriggerInteraction.Ignore))
            length=Mathf.Clamp(hit.distance-.025f,0,length);
        return HeliosStation.CameraReach(from,axis,length,radius);
    }

    internal static float AdvanceSide(float current,bool left,bool reduced,float dt)
    {
        float goal=left?-1f:1f;
        return reduced?goal:Mathf.MoveTowards(current,goal,Mathf.Max(0,dt)*(2f/.18f));
    }

    internal static Vector3 Boom(Quaternion look,float vertical,float sight,float height,float side=1f)
    {
        float upright=1f-Mathf.Abs((look*Vector3.forward).y);
        float dip=Mathf.Lerp(Mathf.Clamp(height*.275f,.19f,.46f),.055f,sight)*upright;
        // Preserve the same framing when the player narrows the vertical FOV.
        float arm=Mathf.Max(2.38f,1.46f/Mathf.Tan(vertical*Mathf.Deg2Rad*.5f));
        float lateral=Mathf.SmoothStep(-1f,1f,(side+1f)*.5f);
        return look*new Vector3(lateral*Mathf.Lerp(.6f,.47f,sight),-dip,-Mathf.Lerp(arm,1.16f,sight));
    }

    // At some spawn points the rear sweep shortens the boom by 25-35 cm.
    // Measure the trailing tread after the sweep, in lens space. A 90% half
    // frame gives 5% bottom clearance. Fade out before cramped or aimed views.
    internal static float HeelDrop(Vector3 at,Vector3 heel,float fov,float sight,float pitch)
    {
        float depth=heel.z-at.z;
        if(depth<=1.25f || sight>=1 || Mathf.Abs(pitch)>=22)return 0;
        float correction=at.y-heel.y-.9f*depth*Mathf.Tan(fov*.5f*Mathf.Deg2Rad);
        float clear=Mathf.SmoothStep(0,1,Mathf.InverseLerp(1.25f,1.71f,depth));
        float level=1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(3,22,Mathf.Abs(pitch)));
        return Mathf.Clamp(correction,0,.335f)*clear*level*(1-sight);
    }

    // A corner can sit between the lens and the eye plane even when the
    // diagonal boom itself is clear. Pull past it before resolving the reticle.
    internal static float ClearCentre(Vector3 origin,Vector3 arm,Vector3 forward,float reach,float radius)
    {
        for(int i=0;i<3 && reach>.001f;i++)
        {
            var at=origin+arm*reach;
            float depth=Vector3.Dot(origin-at,forward);
            if(depth<=0 || !Physics.Raycast(at,forward,out var hit,depth,Cover,QueryTriggerInteraction.Ignore))return reach;
            reach=Mathf.Max(0,reach-(hit.distance+radius)*reach/depth);
        }
        return reach;
    }

    // A single depth sample from the last displayed frame. Keep only a
    // view-space mark. Turning and moving still change the aim, and moving
    // actors are never followed. Reject close, unreachable or occluded marks.
    internal static Vector3 ReadMark(Vector3 eyePosition,Quaternion orbit,Ray centre,float reach)
    {
        float extra=Mathf.Max(0f,Vector3.Dot(eyePosition-centre.origin,centre.direction));
        if(!ShotTrace.Cast(centre,reach+extra,out var hit))return default;
        var line=hit.point-eyePosition;
        var local=Quaternion.Inverse(orbit)*line;
        if(local.z<1.9f || line.sqrMagnitude>reach*reach ||
           ShotTrace.Cast(new Ray(eyePosition,line),line.magnitude-.01f,out _))return default;
        return local;
    }

    internal static Quaternion ShoulderAim(Vector3 mark,Vector3 offset,float sight)
    {
        if(mark.z<=0f || sight<=0f)return Quaternion.identity;
        var correction=Quaternion.LookRotation(mark-offset,Vector3.up);
        return Quaternion.Slerp(Quaternion.identity,correction,sight);
    }

    // A post behind the backpack can separate two individually clear views.
    internal static bool CanCross(Vector3 from,Vector3 to,float radius)
    {
        var travel=to-from;
        return travel.sqrMagnitude<.00000001f || ClearDistance(from,travel,radius)>=travel.magnitude;
    }

    // A low crate can hit the lowered hip-fire boom even when an upright
    // view on the same shoulder fits. Keep the camera behind the eye plane.
    // No shooting or interaction cast ever starts at this alternate point.
    internal static Vector3 TuckedArm(Quaternion orbit,float side,float sight)
    {
        float sign=Mathf.SmoothStep(-1f,1f,(side+1f)*.5f);
        return orbit*new Vector3(.295f*sign,.248f,-Mathf.Lerp(1.21f,1.03f,sight));
    }

    internal static float SafeReach(Vector3 origin,Vector3 arm,Vector3 axis,float radius)
    {
        float limit=ClearDistance(origin,arm,radius);
        return ClearCentre(origin,arm.normalized,axis,limit,radius);
    }

    // A clear frame in the middle of a corner must not toggle the whole
    // weapon rig. Only recover after a sustained clear interval. When the
    // player explicitly switches perspective we bypass this recovery delay.
    internal const float Recovery=.175f;
    internal static float Settle(float delay,bool clear,float dt)
        =>clear?Mathf.Max(0f,delay-Mathf.Clamp(dt,0,.05f)):Recovery;

    private void Follow(bool swap)
    {
        var source=eye.transform;
        Vector3 origin=source.position;
        bool reduced=GameSettings.Current.reducedMotion;
        var rotation=Quaternion.Euler(owner.Pitch,owner.Yaw,reduced?0:-owner.LeanAmount*1.8f);
        // The old grip freezes on withdrawal. Keep the field of view continuous
        // while the inventory transfers to a new grip with zero aim weight.
        float aim=weapon && !weapon.Drawing && weapon.PresentedRig ? weapon.PresentedRig.AimAmount : 0;
        zoom=initialized ? Mathf.MoveTowards(zoom,aim,Time.deltaTime*6.8f) : aim;
        float sight=Mathf.SmoothStep(0,1,zoom);
        float fov=Mathf.Lerp(Mathf.Clamp(PlayerController.BaseFov*.85f,56,79),
            Mathf.Clamp(PlayerController.BaseFov*.587f,39,56),sight);
        shoulder.fieldOfView=fov;
        float radius=NearRadius(shoulder.nearClipPlane,fov,shoulder.aspect);
        bool snap=!initialized || (origin-previous).sqrMagnitude>2.25f;
        float priorSide=side;
        side=AdvanceSide(side,leftShoulder,snap || !outside || reduced,Time.deltaTime);
        bool crossing=!snap && outside && priorSide!=side;
        if(snap || !outside || sight<=0f)aimMark=default;
        else if(swap)
        {
            // The camera is parented to the moving player. Use the last
            // rendered lens pose, before this frame's movement and recoil.
            aimMark=sight>=.98f && weapon && weapon.Aiming && !weapon.Drawing ?
                ReadMark(previous,previousOrbit,new Ray(previousLens,previousForward),weapon.PresentedProfile.reach) : default;
        }
        var boom=Boom(rotation,fov,sight,origin.y-transform.position.y,side);
        var forward=rotation*Vector3.forward;
        if(snap){returnDelay=0;tuck=0;}
        float limit=ClearDistance(origin,boom,radius);
        float direct=ClearCentre(origin,boom.normalized,forward,limit,radius);
        if(direct<.73f || tuck>0)
        {
            var tight=TuckedArm(rotation,side,sight);
            float room=SafeReach(origin,tight,forward,radius);
            // The little extra margin prevents alternating between the two
            // poses at the edge of a stair or a railing.
            if(direct<(tuck>0?.98f:.73f) && room>Mathf.Max(.77f,direct+.08f))
                tuck=1;
            else
                tuck=reduced?0:Mathf.MoveTowards(tuck,0,Time.deltaTime*5.5f);
            if(tuck>0)
            {
                var alternate=Vector3.Lerp(boom,tight,tuck);
                float available=tuck==1?room:SafeReach(origin,alternate,forward,radius);
                // Never interpolate through a shelf between two clear ends.
                if(available<.73f && room>=.77f)
                {
                    alternate=tight;
                    available=room;
                    tuck=1;
                }
                if(available>=.73f)
                {
                    boom=alternate;
                    limit=available;
                }
                else tuck=0;
            }
        }
        // Pull in instantly against cover, ease only on the way back out.
        distance=snap || limit<distance ? limit :
            Mathf.Lerp(distance,limit,1-Mathf.Exp(-(reduced?22f:13f)*Time.deltaTime));
        initialized=true;
        previous=origin;
        // A fully extended, unchanged boom has already been checked this frame.
        distance=tuck==0f && distance==limit ? direct :
            ClearCentre(origin,boom.normalized,forward,distance,radius);
        var offset=boom.normalized*distance;
        var inverse=Quaternion.Inverse(rotation);
        var heel=transform.TransformPoint(new Vector3(0,body?body.FloorOffset:-.08f,-.173f));
        float drop=HeelDrop(inverse*offset,inverse*(heel-origin),fov,sight,owner.Pitch);
        if(drop>.0005f)
        {
            // Never use a framing adjustment to cut through a sloped edge.
            // Both the new arm and the line in front of the lens must be clear.
            var adjusted=offset-rotation*Vector3.up*drop;
            float reach=adjusted.magnitude;
            if(ClearDistance(origin,adjusted,radius)>=reach &&
               ClearCentre(origin,adjusted/reach,forward,reach,radius)>=reach)
                offset=adjusted;
        }
        var point=origin+offset;
        previousOrbit=rotation;
        rotation*=ShoulderAim(aimMark,inverse*offset,sight);
        var axis=rotation*Vector3.forward;
        float depth=Vector3.Dot(origin-point,axis);
        bool clipped=depth>0f && Physics.Raycast(point,axis,depth,Cover,QueryTriggerInteraction.Ignore);
        if(clipped || (crossing && !CanCross(previousLens,point,radius)))
        {
            // A switch across an upright post must pass through the physical
            // eyes before emerging on the newly requested side.
            returnDelay=Recovery;
            distance=0f;
            aimMark=default;
            Select(false);
            return;
        }
        previousLens=point;
        previousForward=axis;
        shoulder.transform.SetPositionAndRotation(point,rotation);
        // Inside a helmet there is no valid shoulder composition. The same
        // preference resumes once the camera has room beyond the backpack.
        bool clear=distance>(outside?.52f:.72f) &&
            !Physics.CheckSphere(point,radius,Cover,QueryTriggerInteraction.Ignore);
        returnDelay=Settle(returnDelay,clear,Time.deltaTime);
        Select(clear && returnDelay<=0);
    }

    internal static Transform Socket(Transform source)
    {
        if(!source || !IsThirdPerson || !live.body)return source;
        return live.body.Socket(source);
    }

    private static bool Outside(PlayerController actor) => IsThirdPerson && live.owner==actor;
    public static Ray SightRay(PlayerController actor,float reach)
    {
        var logical=actor.PlayerCamera;
        if(!Outside(actor))return logical.ViewportPointToRay(Centre);
        var origin=logical.transform.position;
        var sight=live.shoulder.ViewportPointToRay(Centre);
        return Converge(origin,sight,reach);
    }

    internal static Ray Converge(Vector3 eye,Ray sight,float reach)
    {
        // The shoulder is behind the eye. Its extra viewing distance must
        // never reduce the usable range of a melee strike or a projectile.
        float extra=Mathf.Max(0,Vector3.Dot(eye-sight.origin,sight.direction));
        float range=reach+extra;
        var target=ShotTrace.Cast(sight,range,out var hit)?hit.point:sight.GetPoint(range);
        var ray=target-eye;
        return new Ray(eye,ray.sqrMagnitude<.000001f?sight.direction:ray.normalized);
    }

    internal static Vector3 AimPoint(PlayerController actor,float reach)
    {
        var sight=SightRay(actor,reach);
        return ShotTrace.Cast(sight,reach,out var first)?first.point:sight.GetPoint(reach);
    }

    // Resolve the eye before the barrel. A barrel already beyond a thin
    // wall can only hit that wall. Muzzle-side cover can stop a clear sight.
    internal static Ray FromBore(Ray eye,float reach,Vector3 muzzle)
    {
        var lead=muzzle-eye.origin;
        float span=lead.magnitude;
        if(span<.001f || span>1.85f)return eye;
        var barrel=new Ray(eye.origin,lead/span);
        if(ShotTrace.Cast(barrel,span+.005f,out _))return barrel;
        var target=ShotTrace.Cast(eye,reach,out var hit)?hit.point:eye.GetPoint(reach);
        var direction=target-muzzle;
        if(Vector3.Dot(eye.direction,direction)<.012f)return eye;
        return new Ray(muzzle,direction.normalized);
    }

    public static Ray ShotRay(PlayerController actor,float reach,Vector3 muzzle)
    {
        var sight=SightRay(actor,reach);
        return Outside(actor)?FromBore(sight,reach,muzzle):sight;
    }

    internal static bool Cast(PlayerController actor,Ray aim,float reach,Transform nozzle,out RaycastHit contact)
    {
        if(!Outside(actor) || !nozzle)return ShotTrace.Cast(aim,reach,out contact);
        var exit=Socket(nozzle);
        return BoreTrace(aim,reach,exit.position,out contact);
    }

    internal static bool BoreTrace(Ray aim,float reach,Vector3 nozzle,out RaycastHit contact)
    {
        bool hit=ShotTrace.Cast(aim,reach,out contact);
        var lead=nozzle-aim.origin;
        float span=lead.magnitude;
        if(span<.001f || span>1.85f)return hit;
        if(ShotTrace.Cast(new Ray(aim.origin,lead/span),span+.005f,out var barrier))
        {
            contact=barrier;
            return true;
        }
        var target=hit?contact.point:aim.GetPoint(reach);
        var line=target-nozzle;
        if(Vector3.Dot(aim.direction,line)<.012f)return hit;
        float length=line.magnitude;
        if(ShotTrace.Cast(new Ray(nozzle,line/length),length,out var nearer))
        {
            contact=nearer;
            return true;
        }
        return hit;
    }
}
