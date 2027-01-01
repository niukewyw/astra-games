#if TIDE_QA
using System;
using System.Collections;
using System.IO;
using UnityEngine;

/// <summary>
/// Two navigation runs and two live engagements in the built station. No manual
/// pose ticks, state changes, damage calls or fake hit volumes are used here.
/// </summary>
[DefaultExecutionOrder(100)]
public sealed class RuntimeSentinelProbe : MonoBehaviour
{
    private PlayerController player;
    private WeaponSystem weapon;
    private EnemyAI subject;
    private SentinelPose pose;
    private Transform visual;
    private string stage = "setup";
    private float deadline, originalScale;
    private bool done;
    private int walked, engaged;

    // Optional camera pass. Keep the unattended headless run unchanged.
    private string frameFolder;
    private float beforeCapture;
    private int frameCount;

    private void PrepareScreens()
    {
        string[] args=Environment.GetCommandLineArgs();
        int i=Array.IndexOf(args,"-sentinelframes");
        if(i<0) return;
        Require(SystemInfo.graphicsDeviceType!=UnityEngine.Rendering.GraphicsDeviceType.Null,"graphics device required");
        string label=i+1<args.Length?args[i+1]:"SentinelStudy";
        Require(System.Text.RegularExpressions.Regex.IsMatch(label,@"\A[a-zA-Z0-9_-]{1,48}\z"),"unsafe capture name");
        frameFolder=Path.GetFullPath(Path.Combine(Application.dataPath,"..","..","Evidence","Reviews",label));
        Directory.CreateDirectory(frameFolder);
        beforeCapture=Time.captureDeltaTime;
        Time.captureDeltaTime=1f/60f;
        deadline+=75f;
    }

    private void OnDestroy()
    {
        if(frameFolder!=null) Time.captureDeltaTime=beforeCapture;
    }

    private void Observe(EnemyAI actor,Vector3 offset,float targetY)
    {
        var stand=actor.transform.position+offset;
        stand.y=-.08f;
        PositionPlayer(stand,-offset);
        player.PlayerCamera.transform.LookAt(actor.transform.position+Vector3.up*targetY);
        Physics.SyncTransforms();
    }

    private void Photograph(EnemyAI actor,string beat)
    {
        string id=$"{++frameCount:D2}-{actor.Type}-{beat}";
        var camera=player.PlayerCamera;
        var viewport=camera.WorldToViewportPoint(actor.transform.position);
        Require(viewport.z>camera.nearClipPlane && viewport.x>.08f && viewport.x<.92f
            && viewport.y>.05f && viewport.y<.95f,"subject off screen "+id);
        Vector3 ray=actor.transform.position-camera.transform.position;
        if(Physics.Raycast(camera.transform.position,ray.normalized,out var hit,ray.magnitude-.45f,
            PlayerController.QueryMask,QueryTriggerInteraction.Ignore))
            Require(hit.collider.GetComponentInParent<EnemyAI>()==actor,"occluded by "+hit.collider.name+" in "+id);
        var texture=ScreenCapture.CaptureScreenshotAsTexture();
        try
        {
            Require(texture && texture.width==Screen.width && texture.height==Screen.height,"backbuffer unavailable");
            int lo=255,hi=0;
            for(int y=10;y<24;y++)
            for(int x=22;x<42;x++)
            {
                Color32 color=texture.GetPixel(x*texture.width/64,y*texture.height/36);
                int value=(54*color.r+183*color.g+19*color.b)>>8;
                lo=Math.Min(lo,value);
                hi=Math.Max(hi,value);
            }
            Require(hi-lo>22,"uniform frame "+id);
            var encoded=texture.EncodeToPNG();
            var path=Path.Combine(frameFolder,id+".png");
            File.WriteAllBytes(path,encoded);
            byte[] saved=File.ReadAllBytes(path);
            Require(saved.Length>1024 && saved.Length==encoded.Length,"missing frame "+id);
            for(int j=0;j<saved.Length;j++) if(saved[j]!=encoded[j]) throw new IOException("damaged frame "+id);
            var rig=actor.GetComponent<SentinelPose>();
            Debug.Log($"SENTINEL_FRAME {id} bytes={saved.Length} hp={actor.CurrentHealth:F1} state={actor.State} viewport={viewport:F3} charge={rig.Charge:F3} recoil={rig.Recoil:F3} hit={rig.Impact:F3} floorMm={rig.LastGroundError*1000:F3}");
        }
        finally { if(texture) Destroy(texture); }
    }

    private IEnumerator ObserveStandby(EnemyAI actor)
    {
        // The actor's original AI stays disabled during the pre-test setup.
        // Presentation and signals are allowed to settle in their actual poses.
        stage="standby";
        PositionActor(actor,new Vector3(-6f,1f,-3f),Vector3.back,false);
        Observe(actor,new Vector3(.63f,0,-2.82f),-.12f);
        yield return new WaitForSeconds(.75f);
        yield return new WaitForEndOfFrame();
        Photograph(actor,"standby");
        PositionActor(actor,new Vector3(15f,1f,-3f),Vector3.left,false);
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Install()
    {
        if (Array.IndexOf(Environment.GetCommandLineArgs(),"-sentinelprobe")<0) return;
        new GameObject("Sentinel verification").AddComponent<RuntimeSentinelProbe>();
    }

    private IEnumerator Start()
    {
        originalScale = Time.timeScale;
        deadline = Time.realtimeSinceStartup + 50f;
        try { PrepareScreens(); }
        catch (Exception error) { Fail(error.Message); yield break; }
        var actors = PatrolFixtures.All();
        player = FindAnyObjectByType<PlayerController>();
        weapon = FindAnyObjectByType<WeaponSystem>();
        if (!PatrolFixtures.Station(actors) || !player || !player.PlayerCamera || !weapon || !RuntimeNavMeshBuilder.Instance ||
            !RuntimeNavMeshBuilder.Instance.IsBuilt || originalScale<=0f)
        {
            Fail("Station did not initialize");
            yield break;
        }
        for (int i=0; i<actors.Length; i++)
        {
            var actor = actors[i];
            var rig = actor.GetComponent<SentinelPose>();
            var signals=actor.GetComponent<SentinelSignals>();
            bool complete=actor.Archetype==DroneRole.Ram ?
                !rig && !signals && actor.Bracer!=null && actor.Bracer.Ready && actor.MainHitVolume.enabled :
                rig && rig.Bound && signals;
            if (!complete || !actor.GetComponent<NavMeshMovementAgent>())
            {
                Fail("Incomplete actor "+actor.name);
                yield break;
            }
            PositionActor(actor,new Vector3(15f,1f,-4f+i*2.5f),Vector3.left,false);
        }
        player.enabled = weapon.enabled = false;
        player.ClearDeploymentProtectionForTest();
        PositionPlayer(new Vector3(3f,-.08f,-1.5f),Vector3.left);
        yield return new WaitForSeconds(.65f);
        foreach (var type in new[] { EnemyType.Scout, EnemyType.Guardian })
        {
            var pair = PatrolFixtures.Rifles(actors,type);
            if (pair.Length!=2) { Fail("Missing pair for "+type); yield break; }
            // The medic carries two extra repair targets. Check its chassis
            // in motion and use the base gunship for the two-wing fire test.
            if(pair[1].Archetype!=DroneRole.Patrol) Array.Reverse(pair);
            Require(pair[1].Archetype==DroneRole.Patrol,"missing standard test subject");
            if (frameFolder!=null)
            {
                yield return Guard(ObserveStandby(pair[1]));
                if (done) yield break;
            }
            yield return Guard(Motion(pair[0]));
            if (done) yield break;
            yield return Guard(Combat(pair[1]));
            if (done) yield break;
            // Both exercises share the same patch of floor. Retire the first
            // fixture only after its settled pose and disabled volumes passed.
            if (frameFolder!=null && type==EnemyType.Scout) pair[1].gameObject.SetActive(false);
        }
        if (frameFolder!=null)
        {
            if (frameCount!=16) { Fail("Incomplete camera pass, frames="+frameCount); yield break; }
            Debug.Log($"SENTINEL_FRAMES_PASS count={frameCount} path={frameFolder}");
        }
        done = true;
        Debug.Log($"SENTINELPROBE_PASS movement={walked} engagements={engaged} paused=2 locked=2 " +
            "hit=2 settled=2 bodyDisabled=2 equipmentDisabled=4");
        Application.Quit(0);
    }

    private IEnumerator Guard(IEnumerator run)
    {
        while (!done)
        {
            bool more;
            try { more=run.MoveNext(); }
            catch (Exception error) { Fail(error.ToString()); yield break; }
            if (!more) yield break;
            yield return run.Current;
        }
    }

    private void Update()
    {
        if (!done && deadline>0f && Time.realtimeSinceStartup>deadline) Fail("Realtime timeout");
    }

    private void Fail(string reason)
    {
        if (done) return;
        done=true;
        Time.timeScale=originalScale;
        string actor = subject ? subject.Type+" "+subject.State+" "+subject.transform.position : "none";
        Debug.LogError($"SENTINELPROBE_FAIL stage={stage} actor={actor} reason={reason}");
        Application.Quit(23);
    }

    private static void Require(bool test, string context)
    {
        if (!test) throw new InvalidOperationException(context);
    }

    private void PositionPlayer(Vector3 point, Vector3 direction)
    {
        player.transform.SetPositionAndRotation(point,Quaternion.LookRotation(direction));
        player.PlayerCamera.transform.localRotation=Quaternion.identity;
        Physics.SyncTransforms();
    }

    private static void PositionActor(EnemyAI actor, Vector3 point, Vector3 direction, bool active)
    {
        var navigation = actor.GetComponent<NavMeshMovementAgent>();
        actor.enabled=false;
        navigation.enabled=false;
        actor.transform.SetPositionAndRotation(point,Quaternion.LookRotation(direction));
        navigation.enabled=active;
        actor.enabled=active;
        Physics.SyncTransforms();
    }

    private void Activate(EnemyAI actor, Vector3 point, Vector3 direction)
    {
        subject=actor;
        pose=actor.GetComponent<SentinelPose>();
        visual=pose.EyeFocus;
        while (visual && visual.parent!=actor.transform) visual=visual.parent;
        Require(visual!=null,"Missing presentation child");
        PositionActor(actor,point,direction,true);
    }

    private Transform Part(string joint)
    {
        foreach (var part in visual.GetComponentsInChildren<Transform>())
            if (part.name==joint) return part;
        throw new InvalidOperationException("Missing "+joint);
    }

    private sealed class Snapshot
    {
        private readonly Transform[] nodes;
        private readonly Pose[] previous;

        public Snapshot(Transform root)
        {
            nodes = root.GetComponentsInChildren<Transform>();
            previous = Array.ConvertAll(nodes,n => new Pose(n.localPosition,n.localRotation));
        }

        public void Verify()
        {
            for (int i=0; i<nodes.Length; i++)
                if (!nodes[i] || Vector3.Distance(nodes[i].localPosition,previous[i].position)>.000001f ||
                    Mathf.Abs(Quaternion.Dot(nodes[i].localRotation,previous[i].rotation))<.999999f)
                    throw new InvalidOperationException("Unexpected movement at "+(nodes[i] ? nodes[i].name : "removed part"));
        }
    }

    private IEnumerator Motion(EnemyAI actor)
    {
        stage="motion";
        var origin=new Vector3(-6f,1f,-4.8f);
        PositionPlayer(new Vector3(3f,-.08f,-1.5f),Vector3.left);
        Activate(actor,origin,Vector3.forward);
        bool heavy=actor.Type==EnemyType.Guardian;
        var left=Part(heavy ? "SoleL" : "RotorL");
        var right=Part(heavy ? "SoleR" : "RotorR");
        var previousL=left.localRotation;
        var previousR=right.localRotation;
        var firstStep=pose.Footfalls;
        NoiseSystem.Emit(new Vector3(-6f,.1f,-1.2f),9f,.85f,player.gameObject);
        Require(actor.State==EnemyState.Investigate,"Noise was not heard");
        float spinL=0f, spinR=0f, distance=0f, slide=0f, error=0f, lift=0f;
        bool leftRaised=false, rightRaised=false;
        float end=Time.time+3.4f;
        while (Time.time<end && distance<1.85f)
        {
            yield return null;
            Require(!actor.HasLineOfSight && !actor.IsWindingUp,"Player became visible during navigation");
            distance=actor.transform.position.z-origin.z;
            if (heavy)
            {
                Require(pose.LeftPlanted || pose.RightPlanted,"No support foot");
                leftRaised |= !pose.LeftPlanted;
                rightRaised |= !pose.RightPlanted;
                slide=Mathf.Max(slide,pose.LastFootSlide);
                error=Mathf.Max(error,pose.LastGroundError);
                lift=Mathf.Max(lift,Mathf.Abs(left.position.y-right.position.y));
            }
            else
            {
                spinL+=Quaternion.Angle(previousL,left.localRotation);
                spinR+=Quaternion.Angle(previousR,right.localRotation);
                previousL=left.localRotation;
                previousR=right.localRotation;
            }
        }
        int steps=pose.Footfalls-firstStep;
        string report=$"type={actor.Type} travelM={distance:F3} steps={steps} slideMm={slide*1000f:F3} " +
            $"floorMm={error*1000f:F3} liftMm={lift*1000f:F1} spinL={spinL:F1} spinR={spinR:F1}";
        Debug.Log("SENTINEL_MOTION "+report);
        Require(distance>1.35f,"Navigation stalled "+report);
        if (heavy)
        {
            Require(steps>=2 && leftRaised && rightRaised && lift>.048f,"Incomplete gait "+report);
            Require(slide<.003f && error<.003f,"Foot contact drift "+report);
        }
        else Require(spinL>250f && spinR>250f,"Insufficient rotor travel "+report);

        stage="pause";
        var snapshot=new Snapshot(visual);
        Time.timeScale=0f;
        try
        {
            yield return null;
            yield return null;
            snapshot.Verify();
            if (frameFolder!=null)
            {
                Observe(actor,new Vector3(-.96f,0,-2.96f),-.24f);
                yield return new WaitForEndOfFrame();
                Photograph(actor,"stride");
                snapshot.Verify();
                PositionPlayer(new Vector3(3f,-.08f,-1.5f),Vector3.left);
            }
        }
        finally { Time.timeScale=originalScale; }
        PositionActor(actor,new Vector3(15f,1f,heavy ? 6f : 3.5f),Vector3.left,false);
        walked++;
    }

    private void CheckTarget(Collider zone)
    {
        Require(zone.enabled && zone.isTrigger && zone.gameObject.layer==ShotTrace.AppendageLayer,
            "Inactive or incorrectly layered equipment collider");
        var start=player.PlayerCamera.transform.position;
        var ray=new Ray(start,zone.bounds.center-start);
        Require(ShotTrace.Cast(ray,15f,out var contact) && contact.collider==zone,
            "Equipment could not be hit through the live shot trace at "+zone.transform.parent.name);
    }

    private void CheckClear(Collider[] all)
    {
        Physics.SyncTransforms();
        foreach (var body in all) Require(body && !body.enabled,"Active collider on corpse");
        foreach (var hit in Physics.OverlapSphere(subject.transform.position,1.8f,~0,QueryTriggerInteraction.Collide))
            Require(hit.GetComponentInParent<EnemyAI>()!=subject,"Corpse remains in the physics query");
        Require(!subject.GetComponent<NavMeshMovementAgent>().IsUsingNavMesh,"Corpse retained navigation");
    }

    private string Trace(Vector3 from, Vector3 to, float maximum)
    {
        var delta=to-from;
        var ray=new Ray(from,delta);
        var hits=Physics.RaycastAll(ray,maximum,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
        Array.Sort(hits,(a,b)=>a.distance.CompareTo(b.distance));
        string answer=hits.Length==0 ? "none" : "";
        foreach (var hit in hits)
            answer+=$"{hit.collider.name}/{hit.collider.GetType().Name}@{hit.distance:F3},";
        bool capsule=player.GetComponent<CharacterController>().Raycast(ray,out var bodyHit,maximum);
        return $"{answer} capsule={capsule}/{bodyHit.distance:F3}";
    }

    private string InspectLock(Vector3 frozen,float warning,int frames)
    {
        var eye=subject.transform.position+Vector3.up*EnemyAI.EyeOffset;
        var current=player.PlayerCamera.transform.position;
        var settings=SentinelTuning.For(subject.Type);
        var offset=current-eye;
        bool visible=SentinelVision.CanSee(eye,subject.transform.forward,current,settings.SightRange,player);
        var motor=player.GetComponent<CharacterController>();
        return $"frame={Time.frameCount} dt={Time.deltaTime:F4} elapsed={Time.time-warning:F4} locked={frames} " +
            $"storedLOS={subject.HasLineOfSight} observedLOS={visible} eye={eye:F5} forward={subject.transform.forward:F5} " +
            $"current={current:F5} frozen={frozen:F5} length={offset.magnitude:F4} " +
            $"cc={motor.bounds.center:F5} extents={motor.bounds.extents:F5} trigger={motor.isTrigger} " +
            $"body={subject.GetComponent<Collider>().bounds.center:F5} currentRay=[{Trace(eye,current,offset.magnitude+.08f)}] " +
            $"lockedRay=[{Trace(eye,frozen,settings.WeaponRange)}] lastShot={subject.LastShotEnd:F5}";
    }

    private IEnumerator Combat(EnemyAI actor)
    {
        stage="locking";
        var lane=new Vector3(-6f,-.08f,-10.5f);
        PositionPlayer(lane,Vector3.forward);
        Activate(actor,new Vector3(-6f,1f,-3f),Vector3.back);
        var all=actor.GetComponentsInChildren<Collider>();
        var zones=Array.FindAll(all,c => c.isTrigger && c.gameObject.layer==ShotTrace.AppendageLayer);
        var body=actor.GetComponent<Collider>();
        Require(all.Length==3 && zones.Length==2 && body && body.enabled && !body.isTrigger,
            "Expected an active body and two equipment triggers");
        var tuning=SentinelTuning.For(actor.Type);
        var motor=player.GetComponent<CharacterController>();
        Require(motor && motor.enabled && motor.detectCollisions && !motor.isTrigger && !player.IsCrouched &&
            Mathf.Abs(motor.height-1.8f)<.01f && Mathf.Abs(motor.radius-.34f)<.01f,
            "Player must be standing with the regular live capsule");
        float startHealth=player.CurrentHealth;
        float charge=0f, recoil=0f, warning=-1f;
        int lockSamples=0;
        bool shifted=false, shot=false;
        Vector3 frozen=default, from=default, endPoint=default;
        float aimError=float.PositiveInfinity, timeToFire=0f;
        string expectedHit="unverified";
        Require(player.ProtectionSeconds<=0f,"Player still protected before engagement");
        float end=Time.time+3.5f;
        while (Time.time<end)
        {
            yield return null;
            charge=Mathf.Max(charge,pose.Charge);
            recoil=Mathf.Max(recoil,pose.Recoil);
            // Observe the first shot edge. A later windup has a different lock and
            // must never be compared with the aim captured for this attack.
            if (actor.FireFlashRemaining>0f)
            {
                shot=true;
                timeToFire=Time.time-warning;
                from=actor.LastShotOrigin;
                Require(Vector3.Distance(from,pose.ChargingMuzzle.position)<.001f,
                    "Shot did not originate from the live charged barrel.");
                endPoint=actor.LastShotEnd;
                aimError=Vector3.Angle(frozen-from,endPoint-from);
                // Pose is applied in LateUpdate after this coroutine observes the flash.
                yield return null;
                recoil=Mathf.Max(recoil,pose.Recoil);
                if(frameFolder!=null)
                {
                    yield return new WaitForEndOfFrame();
                    Photograph(actor,"shot");
                }
                break;
            }
            if (actor.IsWindingUp)
            {
                if (warning<0f) warning=Time.time;
                Require(actor.HasLineOfSight && actor.State==EnemyState.Combat,"Invalid windup");
                if (!shifted && tuning.WindupSeconds*(1f-actor.AttackWindup01)<.16f)
                {
                    Physics.SyncTransforms();
                    CheckTarget(zones[0]);
                    CheckTarget(zones[1]);
                    frozen=actor.AimPoint;
                    var prior=player.transform.position;
                    Require(player.MoveForTest(Vector3.right*.11f),"CharacterController rejected late sidestep");
                    Physics.SyncTransforms();
                    Require(player.ProtectionSeconds<=0f,"Protection returned during sidestep");
                    from=pose.ChargingMuzzle.position;
                    expectedHit=Physics.Raycast(from,(frozen-from).normalized,out var prediction,tuning.WeaponRange,
                        Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) ? prediction.collider.name : "miss";
                    var shift=player.transform.position-prior;
                    Debug.Log($"SENTINEL_LOCK type={actor.Type} shift={shift:F4} camera={player.PlayerCamera.transform.position:F3} " +
                        $"boundsCenter={motor.bounds.center:F3} extents={motor.bounds.extents:F3} " +
                        $"enabled={motor.enabled} trigger={motor.isTrigger} protection={player.ProtectionSeconds:F2} hit={expectedHit}");
                    Debug.Log("SENTINEL_LOCK_RAYS "+InspectLock(frozen,warning,lockSamples));
                    Require(Mathf.Abs(shift.x-.11f)<.005f,"Late sidestep did not move the live capsule");
                    shifted=true;
                    if(frameFolder!=null)
                    {
                        yield return new WaitForEndOfFrame();
                        Photograph(actor,"warning");
                    }
                }
                else if (shifted)
                {
                    Require(Vector3.Distance(actor.AimPoint,frozen)<.001f,"Lock followed the late sidestep");
                    lockSamples++;
                }
            }
            else if (warning>=0f)
                throw new InvalidOperationException("First windup aborted before the shot "+InspectLock(frozen,warning,lockSamples));
        }
        var damage=startHealth-player.CurrentHealth;
        string report=$"type={actor.Type} lockSamples={lockSamples} charge={charge:F3} recoil={recoil:F3} " +
            $"damage={damage:F2} muzzle={pose.Muzzle.name} shot={shot} expectedHit={expectedHit} " +
            $"from={from:F3} frozen={frozen:F3} end={endPoint:F3} errorDeg={aimError:F3} windup={timeToFire:F3}";
        Debug.Log("SENTINEL_ATTACK "+report);
        Require(warning>=0f && shifted && lockSamples>0 && charge>.6f && recoil>.5f && shot &&
            timeToFire>=tuning.WindupSeconds-.035f && aimError<.1f && (endPoint-from).sqrMagnitude>1f &&
            Mathf.Abs(damage-tuning.Damage)<.01f,"Attack did not complete "+report);

        stage="return-fire";
        int rounds=weapon.MagazineAmmo;
        float impact=0f;
        bool nonLethal=false,firstCaptured=false,recoveryCaptured=false;
        float firstDamageAt=0;
        if(frameFolder!=null)
        {
            Observe(actor,new Vector3(.17f,0,-2.92f),.12f);
            yield return null;
        }
        end=Time.time+2.5f;
        while (Time.time<end && actor.State!=EnemyState.Dead)
        {
            impact=Mathf.Max(impact,pose.Impact);
            player.PlayerCamera.transform.LookAt(actor.transform.position+Vector3.up*.12f);
            Physics.SyncTransforms();
            if (weapon.TryFireForTest() && actor.CurrentHealth<actor.MaxHealth && actor.State!=EnemyState.Dead)
                nonLethal |= actor.HitFlashRemaining>0f;
            if(frameFolder!=null && nonLethal && !firstCaptured)
            {
                firstCaptured=true;
                firstDamageAt=Time.time;
                yield return new WaitForEndOfFrame();
                Photograph(actor,"impact");
                var feedback=actor.GetComponent<SentinelSignals>();
                float d=Vector3.Distance(actor.transform.TransformPoint(pose.ImpactLocal),actor.LastImpactPoint);
                Debug.Log($"SENTINEL_IMPACT type={actor.Type} zone={pose.Struck} strength={feedback.StrikeBrightness:F3} " +
                    $"surfaces={feedback.StruckSurfaces} direction={actor.LastImpactDirection.magnitude:F3} errorMm={d*1000f:F3}");
                Require(feedback.StrikeBrightness>.2f && feedback.StruckSurfaces>=3 &&
                    actor.LastImpactDirection.sqrMagnitude>.95f && d<.001f,
                    "Missing local armor response on "+actor.Type);
            }
            else if(frameFolder!=null && firstCaptured && !recoveryCaptured && Time.time-firstDamageAt>.064f)
            {
                recoveryCaptured=true;
                yield return new WaitForEndOfFrame();
                Photograph(actor,"recovery");
            }
            if (actor.State!=EnemyState.Dead) yield return null;
        }
        Require(nonLethal && impact>.35f && actor.State==EnemyState.Dead && actor.CurrentHealth<=0f,
            $"Missing hit or kill, hp={actor.CurrentHealth} impact={impact} rounds={rounds-weapon.MagazineAmmo}");
        stage="collapse";
        CheckClear(all);
        Vector3 atDeath=actor.transform.position;
        end=Time.time+1.65f;
        if(frameFolder!=null)
        {
            player.PlayerCamera.transform.LookAt(actor.transform.position+Vector3.down*.45f);
            yield return new WaitForSeconds(.24f);
            yield return new WaitForEndOfFrame();
            Photograph(actor,"collapse");
        }
        while (!pose.Settled && Time.time<end) yield return null;
        Require(pose.Settled && visual.localPosition.y<-.24f && pose.LastGroundError<.003f,"Corpse did not settle");
        var corpse=new Snapshot(visual);
        yield return new WaitForSeconds(.3f);
        corpse.Verify();
        if(frameFolder!=null)
        {
            player.PlayerCamera.transform.LookAt(actor.transform.position+Vector3.down*.72f);
            yield return new WaitForEndOfFrame();
            Photograph(actor,"rest");
        }
        CheckClear(all);
        Require(actor.State==EnemyState.Dead && Vector3.Distance(atDeath,actor.transform.position)<.002f,
            "Dead gameplay body moved");
        Debug.Log($"SENTINEL_DEATH type={actor.Type} rounds={rounds-weapon.MagazineAmmo} impact={impact:F3} " +
            $"dropM={-visual.localPosition.y:F3} floorMm={pose.LastGroundError*1000f:F3} stable=True disabled={all.Length}");
        engaged++;
    }
}
#endif
