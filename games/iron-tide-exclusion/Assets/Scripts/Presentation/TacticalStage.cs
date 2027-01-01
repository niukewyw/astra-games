using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Object=UnityEngine.Object;

/// <summary>Isolated, full-scale turntable for clothing and deployable equipment.</summary>
internal sealed class TacticalStage:IDisposable
{
    internal const int Layer=29;
    private const int Mask=1<<Layer;
    private readonly GameObject root;
    private readonly Transform suit,device,deck,lightRig;
    private readonly Light[] fills=new Light[3];
    private readonly Color[] baseColors=new Color[3];
    private readonly float[] baseRanges=new float[3],baseLevels=new float[3];
    private Vector2 centreXZ,targetXZ;
    private Vector3 lastFocus;
    private int fillIndex;
    public ThreatSpecimen Threat {get;private set;}
    public bool InspectingThreat=>Threat!=null;
    public GearSpecimen Handheld {get;private set;}
    public bool InspectingGear=>Launcher || Handheld!=null;
    public int GearIndex=>Launcher?0:Handheld?.Index??-1;
    public int Section=>InspectingThreat?2:InspectingGear?1:0;
    private readonly Light sun,previous;
    private readonly float shadowRange;
    private readonly Camera lens;
    private readonly Mesh pedestal;
    private readonly InspectionLens finish;
    private readonly Vector3 centre,ringOffset;
    private readonly float radius;
    private readonly Bounds kitBounds;
    private float yaw,pitch,height,zoom,targetYaw,targetPitch,targetHeight,targetZoom,spin;
    private float panX,targetPanX;
    private bool disposed;
    public Camera Camera=>lens;
    public bool HasLauncher=>device;
    public bool Launcher { get;private set; }
    public int Detail { get;private set; }
    public Transform Selected=>Threat?.Body??Handheld?.Body??(Launcher?device:suit);
    public float Yaw=>yaw;
    public float Zoom=>zoom;
    public float Height=>height;

    public TacticalStage(PrismRig source,float depth)
    {
        previous=RenderSettings.sun;
        shadowRange=QualitySettings.shadowDistance;
        root=new GameObject("Equipment turntable"){layer=Layer};
        try
        {
            suit=OperatorExhibit.Create(root.transform,source,Layer);
            var kit=Resources.Load<GameObject>("Station/K4");
            if(kit)
            {
                device=Object.Instantiate(kit,root.transform,false).transform;
                foreach(var t in device.GetComponentsInChildren<Transform>(true))t.gameObject.layer=Layer;
                var parts=device.GetComponentsInChildren<Renderer>();
                if(parts.Length==0)throw new InvalidOperationException("K4 exhibit has no renderers");
                var measured=parts[0].bounds;
                foreach(var part in parts)measured.Encapsulate(part.bounds);
                centre=measured.center;
                var halo=ProjectorArcs.FindHalo(device.gameObject);
                ringOffset=halo?halo.bounds.center-centre:Vector3.zero;
                kitBounds=measured;
                radius=measured.extents.magnitude;
                if(radius<.05f || radius>2f)throw new InvalidOperationException("K4 outside equipment scale");
            }
            deck=Child("Recessed stand");
            var finishLibrary=new Dictionary<string,Material>();
            foreach(var r in suit.GetComponentsInChildren<MeshRenderer>())
                foreach(var material in r.sharedMaterials)
                    if(material)finishLibrary[material.name]=material;
            pedestal=BuildDeck();
            deck.gameObject.AddComponent<MeshFilter>().sharedMesh=pedestal;
            var surface=deck.gameObject.AddComponent<MeshRenderer>();
            Material Stock(string id)=>finishLibrary.TryGetValue("FND_"+id,out var m)?m:
                suit.GetComponentInChildren<MeshRenderer>().sharedMaterial;
            surface.sharedMaterials=new[]{Stock("Forge"),Stock("Seal"),Stock("Arc"),Stock("Nickel")};
            root.transform.position=new Vector3(112,43,68);
            lightRig=Child("Guide lighting");
            sun=StationLighting.Directional(lightRig,"Fitting room",new Color(1,.89f,.77f),1.14f,
                Mask,new Vector3(43,-37,0));
            sun.shadows=LightShadows.Soft;
            sun.shadowStrength=.77f;
            sun.shadowBias=.023f;
            sun.shadowNormalBias=.21f;
            sun.shadowCustomResolution=1024;
            QualitySettings.shadowDistance=6.6f;
            RenderSettings.sun=sun;
            void Light(string name,Vector3 pos,Color tint,float intensity,float range)
            {
                var lamp=StationLighting.Pool(lightRig,name,root.transform.position+pos,tint,intensity,range);
                fills[fillIndex]=lamp;
                baseColors[fillIndex]=lamp.color;
                baseLevels[fillIndex]=lamp.intensity;
                baseRanges[fillIndex++]=range;
                lamp.cullingMask=Mask;
                lamp.renderMode=LightRenderMode.ForcePixel;
            }
            Light("Cool edge",new Vector3(-.66f,1.52f,.57f),new Color(.44f,.73f,1),2.15f,2.34f);
            Light("Shoulder",new Vector3(.72f,1.8f,-.76f),new Color(.93f,.92f,1),.84f,2.1f);
            Light("Sole",new Vector3(-.39f,.32f,-.86f),new Color(.95f,.78f,.61f),.63f,1.67f);
            lens=Child("Equipment lens").gameObject.AddComponent<Camera>();
            lens.clearFlags=CameraClearFlags.SolidColor;
            lens.backgroundColor=new Color(.092f,.117f,.132f);
            lens.nearClipPlane=.026f;
            lens.farClipPlane=12;
            lens.depth=depth;
            lens.cullingMask=Mask;
            lens.useOcclusionCulling=false;
            lens.renderingPath=RenderingPath.Forward;
            finish=lens.gameObject.AddComponent<InspectionLens>();
            Select(false);
        }
        catch{Dispose();throw;}
    }

    private Transform Child(string name)
    {
        var tr=new GameObject(name){layer=Layer}.transform;
        tr.SetParent(root.transform,false);
        return tr;
    }

    private static Mesh BuildDeck()
    {
        const int sides=72;
        var verts=new List<Vector3>();
        var uv=new List<Vector2>();
        var faces=new List<int>[4];
        for(int i=0;i<faces.Length;i++)faces[i]=new List<int>();
        Vector3 Point(float radius,float y,float angle)=>new Vector3(Mathf.Sin(angle)*radius,y,Mathf.Cos(angle)*radius);
        void Ring(float r0,float h0,float r1,float h1,int sub,int sectors=sides)
        {
            for(int i=0;i<sectors;i++)
            {
                if(sub==2 && i%12>7)continue;
                float a=2*Mathf.PI*i/sectors,b=2*Mathf.PI*(i+1)/sectors;
                int n=verts.Count;
                void Add(float r,float h,float angle)
                {
                    Vector3 p=Point(r,h,angle);
                    verts.Add(p);
                    uv.Add(new Vector2(p.x,p.z)*.5f+new Vector2(0,p.y*.5f));
                }
                Add(r0,h0,a);Add(r1,h1,a);Add(r1,h1,b);
                faces[sub].Add(n);faces[sub].Add(n+1);faces[sub].Add(n+2);
                if(r0>0)
                {
                    Add(r0,h0,b);
                    faces[sub].Add(n);faces[sub].Add(n+2);faces[sub].Add(n+3);
                }
            }
        }
        Ring(0,-.002f,.392f,-.002f,0);
        Ring(.392f,-.002f,.4f,-.008f,1);
        Ring(.4f,-.008f,.411f,-.008f,1);
        Ring(.411f,-.008f,.422f,-.002f,3);
        Ring(.422f,-.002f,.493f,-.002f,0);
        Ring(.493f,-.002f,.504f,-.012f,3);
        Ring(.504f,-.012f,.504f,-.088f,1);
        Ring(.505f,-.026f,.505f,-.031f,2);
        Ring(.504f,-.088f,.488f,-.097f,0);
        Ring(.488f,-.097f,.488f,-.27f,1);
        var mesh=new Mesh{name="Display turntable",hideFlags=HideFlags.DontSave};
        mesh.SetVertices(verts);mesh.SetUVs(0,uv);mesh.subMeshCount=4;
        for(int i=0;i<faces.Length;i++)mesh.SetTriangles(faces[i],i);
        mesh.RecalculateNormals();mesh.RecalculateTangents();mesh.RecalculateBounds();
        return mesh;
    }

    private void SetScale(float scale)
    {
        scale=Mathf.Max(.15f,scale);
        QualitySettings.shadowDistance=6.6f*scale;
        lens.farClipPlane=12*scale;
        lightRig.localScale=Vector3.one*scale;
        bool rotor=Handheld!=null && Handheld.Info.Rotor;
        bool shield=Handheld?.Info.Shield==true;
        bool hammer=Handheld?.Info.Hammer==true;
        bool pearl=Threat?.Info.Id==ThreatSpecimen.Kind.Mantle;
        bool beacon=Handheld?.Beacon!=null;
        for(int i=0;i<fillIndex;i++)
        {
            fills[i].range=baseRanges[i]*scale;
            // The nacre catches a bright edge already. Keep the contours and
            // the membrane readable on both sides as the camera orbits.
            // With two pearl layers facing the same softbox a blue edge
            // floods the upper plates. Use a lower honey-coloured bounce.
            fills[i].color=hammer?(i==0?new Color(.909f,.91f,1f):
                i==1?new Color(1f,.988f,.94f):new Color(.991f,.834f,.704f)):pearl?(i==0?new Color(1f,.784f,.559f):
                i==1?new Color(.946f,.958f,1f):new Color(1f,.796f,.588f)):baseColors[i];
            float bounce=hammer?(i==0?.937f:i==1?1.034f:.416f):beacon?(i==0?.62f:i==1?1.59f:1.68f):pearl?(i==0?.337f:i==1?.84f:2.52f):1f;
            fills[i].intensity=baseLevels[i]*(rotor ? .71f : shield ? (i==0?.73f:i==1?.834f:.66f) : bounce);
        }
        // An overhead view looks directly into the curved ceramic reflection.
        // Restore the brighter rig on every other page, including the operator.
        sun.intensity=hammer?1.127f:beacon?.918f:rotor ? .79f : pearl ? .826f : shield ? .965f : 1.14f;
        sun.transform.localRotation=Quaternion.Euler(hammer?51f:beacon?28f:pearl?31f:shield?39f:43f,hammer?18f:beacon?26f:pearl?11f:shield?34f:-37f,0);
        lightRig.localRotation=Quaternion.identity;
        deck.localRotation=Quaternion.identity;
        deck.gameObject.SetActive(true);
    }

    public void ShowThreat(int index)
    {
        var candidate=new ThreatSpecimen(root.transform,index);
        Handheld?.Dispose();
        Handheld=null;
        Threat?.Dispose();
        Threat=candidate;
        Launcher=false;
        suit.gameObject.SetActive(false);
        if(device)device.gameObject.SetActive(false);
        finish.TransparentSubject=false;
        finish.DeepFocus=true;
        SetScale(Mathf.Max(.93f,Threat.Span*.79f));
        deck.localScale=Vector3.one*(Threat.Rim/.493f);
        deck.localPosition=Vector3.up*(.002f*deck.localScale.y);
        View(0);
        Snap();
    }

    public void ShowGear(int index)
    {
        if(index==0){Select(true);return;}
        var candidate=new GearSpecimen(root.transform,index);
        Threat?.Dispose();
        Threat=null;
        Handheld?.Dispose();
        Handheld=candidate;
        Launcher=false;
        suit.gameObject.SetActive(false);
        if(device)device.gameObject.SetActive(false);
        finish.TransparentSubject=false;
        finish.DeepFocus=true;
        SetScale(Handheld.Span*1.23f);
        deck.localScale=Vector3.one*(Handheld.Rim/.493f);
        deck.localPosition=Vector3.up*(.002f*deck.localScale.y);
        View(0);
        Snap();
    }

    public void Select(bool launcher)
    {
        Handheld?.Dispose();
        Handheld=null;
        Threat?.Dispose();
        Threat=null;
        SetScale(1);
        Launcher=launcher && HasLauncher;
        suit.gameObject.SetActive(!Launcher);
        if(device)device.gameObject.SetActive(Launcher);
        // The feet must be supported even when yaw brings the back left
        // pad across the outer rim. Keep the upper work surface at y=0.
        deck.localScale=Vector3.one*(Launcher?Mathf.Max(.819f,radius*1.96f):1);
        deck.localPosition=Vector3.up*(.002f*deck.localScale.y);
        finish.TransparentSubject=Launcher;
        finish.DeepFocus=false;
        View(0);
        Snap();
    }

    public void View(int detail)
    {
        spin=targetPanX=0;
        Detail=Mathf.Clamp(detail,0,2);
        targetXZ=Vector2.zero;
        if(InspectingThreat)
        {
            Threat.Choose(Detail);
            Vector3 anchor=lastFocus=Threat.Focus();
            targetXZ=new Vector2(anchor.x,anchor.z);
            targetHeight=anchor.y;
            Threat.Preset(out targetYaw,out targetPitch,out targetZoom);
        }
        else if(Handheld!=null)
        {
            var anchor=Handheld.Preset(Detail,out targetYaw,out targetPitch,out targetZoom);
            targetXZ=new Vector2(anchor.x,anchor.z);
            targetHeight=anchor.y;
        }
        else if(Launcher)
        {
            // Preserve the original overview. The ring is offset from the
            // chassis, so keep its centre under the lens while turning it.
            targetYaw=Detail==1?13.75f:Detail==2?-42:Mathf.Atan2(.534f,1.109f)*Mathf.Rad2Deg;
            targetPitch=Detail==1?6:Detail==2?21:Mathf.Atan2(.217f,new Vector2(.534f,1.109f).magnitude)*Mathf.Rad2Deg;
            targetZoom=Detail==1?.94f:Detail==2?.47f:.14f;
            targetHeight=Detail==1?kitBounds.extents.y+ringOffset.y:
                Detail==2?kitBounds.size.y*.26f:kitBounds.extents.y+(.146f-centre.y);
            if(Detail==1)targetXZ=new Vector2(ringOffset.x,ringOffset.z);
        }
        else
        {
            targetYaw=Detail==2?-14:Detail==1?181:162;
            targetPitch=Detail==2?3:Detail==1?1:4;
            targetHeight=Detail==2?1.28f:Detail==1?1.57f:.864f;
            targetZoom=Detail==2?.735f:Detail==1?.94f:0;
        }
        if(GameSettings.Current.reducedMotion)Snap();
    }

    public void Spin(float degrees)=>spin=GameSettings.Current.reducedMotion?0:Mathf.Clamp(degrees,-162,162);
    public void Adjust(float turn,float lift,float pitchDelta,float magnification)
    {
        if(turn!=0){spin=0;targetYaw+=turn;}
        if(Handheld!=null)
        {
            if(Handheld.Info.Rotor && lift!=0)
            {
                // At the plan view, lifting the target only changes depth.
                // Follow screen up across the rotor as the lens tilts.
                var shift=Quaternion.Euler(targetPitch,-targetYaw,0)*Vector3.up*lift;
                var bounds=Handheld.Shape;
                targetXZ.x=Mathf.Clamp(targetXZ.x+shift.x,bounds.min.x,bounds.max.x);
                targetXZ.y=Mathf.Clamp(targetXZ.y+shift.z,bounds.min.z,bounds.max.z);
                lift=shift.y;
            }
            targetHeight=Mathf.Clamp(targetHeight+lift,0,Handheld.Shape.max.y+Handheld.Span*.20f);
            targetPitch=Mathf.Clamp(targetPitch+pitchDelta,-49,Handheld.Info.Rotor?90:87);
        }
        else if(InspectingThreat)
        {
            targetHeight=Mathf.Clamp(targetHeight+lift,0,Threat.Shape.max.y+Threat.Span*.11f);
            targetPitch=Mathf.Clamp(targetPitch+pitchDelta,-49,86);
        }
        else
        {
            targetHeight=Mathf.Clamp(targetHeight+lift,Launcher?0:.13f,Launcher?kitBounds.size.y+.13f:1.685f);
            targetPitch=Mathf.Clamp(targetPitch+pitchDelta,Launcher?-22:-12,Launcher?87:36);
        }
        targetZoom=Mathf.Clamp01(targetZoom+magnification);
    }

    public void Pan(Vector2 viewport)
    {
        // Vertical deltas are in screen heights. A magnified lens traverses
        // a smaller physical distance so fine placement still follows the hand.
        float aspect=FramingAspect;
        float half=FrameHeight(aspect,targetZoom);
        targetPanX=Mathf.Clamp(targetPanX+viewport.x,-.21f,.19f);
        Adjust(0,-2*half*viewport.y,0,0);
    }

    public void Advance(float seconds)
    {
        if(disposed)return;
#if UNITY_EDITOR || TIDE_QA
        if(referenceLens)return;
#endif
        if(GameSettings.Current.reducedMotion){Snap();return;}
        float dt=Mathf.Clamp(seconds,0,.1f);
        Handheld?.Present(Detail,dt,false);
        Threat?.Advance(dt,false);
        if(InspectingThreat && Threat.TrackFocus)
        {
            // Follow only the rig's displacement, preserving manual pan.
            var now=Threat.Focus();
            var shift=now-lastFocus;
            targetXZ+=new Vector2(shift.x,shift.z);
            targetHeight+=shift.y;
            lastFocus=now;
        }
        targetYaw+=spin*dt;
        spin*=Mathf.Exp(-dt*5.6f);
        float t=1-Mathf.Exp(-dt*13f);
        yaw=Mathf.LerpAngle(yaw,targetYaw,t);
        pitch=Mathf.Lerp(pitch,targetPitch,t);
        zoom=Mathf.Lerp(zoom,targetZoom,t);
        height=Mathf.Lerp(height,targetHeight,t);
        panX=Mathf.Lerp(panX,targetPanX,t);
        centreXZ=Vector2.Lerp(centreXZ,targetXZ,t);
        Frame();
    }
    private void Snap()
    {
        Handheld?.Present(Detail,0,true);
        spin=0;
        centreXZ=targetXZ;
        yaw=targetYaw;pitch=targetPitch;height=targetHeight;zoom=targetZoom;panX=targetPanX;
        Frame();
    }

    internal static float HalfHeight(bool device,float radius,float aspect,float zoom)
    {
        float fit=device?Mathf.Max(radius*1.18f,radius/(Mathf.Max(1f,aspect)*.495f)):1.135f;
        return fit*Mathf.Pow(device?.415f:.197f,zoom);
    }
    private float FrameHeight(float aspect,float magnification)=>
        Threat?.HalfHeight(aspect,magnification)??Handheld?.HalfHeight(aspect,magnification)??
        HalfHeight(Launcher,radius,aspect,magnification);
    private bool FramedSkin=>Threat?.Info.Id is ThreatSpecimen.Kind.Mantle or ThreatSpecimen.Kind.Ram;
    private float FramingAspect=>Mathf.Max(FramedSkin ? .5f : 1f,lens.aspect);

    private void Frame()
    {
        var rotation=Quaternion.Euler(0,yaw,0);
        Vector3 position=Launcher?Vector3.up*kitBounds.extents.y-rotation*centre:Vector3.zero;
        bool orbiting=InspectingThreat || Handheld!=null;
        if(!orbiting)Selected.SetLocalPositionAndRotation(position,rotation);
        var orbit=orbiting?Quaternion.Inverse(rotation):Quaternion.identity;
        if(orbiting)
        {
            lightRig.localRotation=orbit;
            deck.localRotation=orbit;
        }
        float aspect=FramingAspect;
        float half=FrameHeight(aspect,zoom);
        float distance=(InspectingThreat?Threat.CameraClearance:Handheld!=null?Handheld.Span*.55f:Launcher?radius:.33f)+half*3.95f;
        float screenX=Mathf.Lerp(.655f,.623f,Mathf.InverseLerp(1.27f,2.4f,aspect))+panX;
        if(FramedSkin)
        {
            screenX+=.5f*Threat.ExtraInset(aspect);
            if(distance+Threat.Span>lens.farClipPlane)lens.farClipPlane=distance+Threat.Span;
        }
        var basis=orbit*Quaternion.Euler(pitch,0,0);
        Vector3 anchor=new Vector3(centreXZ.x,height,centreXZ.y);
        anchor=root.transform.position+(Launcher?rotation*anchor:anchor);
        Vector3 eye=anchor-basis*Vector3.forward*distance;
        if(orbiting)deck.gameObject.SetActive(eye.y>root.transform.position.y+(Handheld==null?.035f:.002f));
        float slope=(screenX*2-1)*aspect*half/distance;
        lens.transform.SetPositionAndRotation(eye,basis*Quaternion.Euler(0,-Mathf.Atan(slope)*Mathf.Rad2Deg,0));
        lens.fieldOfView=Mathf.Atan(half/distance)*2*Mathf.Rad2Deg;
        finish.Focus=Vector3.Dot(lens.transform.forward,anchor-lens.transform.position);
        finish.Inspection=1;
    }

#if UNITY_EDITOR || TIDE_QA
    // One-shot orthographic comparison. Keep the turntable's perspective
    // framing, post-process and idle animation off the measuring camera.
    private Camera referenceLens;
    internal Camera HoldGearReference(bool rear,bool field=false,bool opened=false)
    {
        if(Detail!=0 || (Handheld?.Shield==null && Handheld?.Beacon==null && Handheld?.Hammer==null))
            throw new InvalidOperationException("Select an equipment overview first");
        bool shield=Handheld.Shield!=null;
        if(referenceLens)return referenceLens;
        referenceLens=Child(Handheld.Info.Asset+" reference lens").gameObject.AddComponent<Camera>();
        referenceLens.CopyFrom(lens);
        lens.enabled=false;
        deck.gameObject.SetActive(false);
        if(Handheld.Hammer!=null)
        {
            Handheld.Hammer.Body.GetComponent<LODGroup>().ForceLOD(field?1:0);
            Handheld.Hammer.Drive(opened?.333333f:0,opened?1:0,opened?1:0,0,false);
            var turn=Quaternion.Euler(0,rear?0:180,0);
            lightRig.localRotation=turn;
            referenceLens.orthographic=true;
            referenceLens.aspect=2f/3;
            referenceLens.orthographicSize=768f*D8Rig.Pitch;
            referenceLens.backgroundColor=new Color32(42,40,41,255);
            var point=Selected.TransformPoint(new Vector3(9,258,0)*D8Rig.Pitch);
            referenceLens.transform.SetPositionAndRotation(point-turn*Vector3.forward*.824f,turn);
            referenceLens.enabled=true;
            return referenceLens;
        }
        if(shield)Handheld.Shield.Drive(0,T6Rig.Capacity,0,0,0);
        else
        {
            var beacon=Handheld.Beacon;
            beacon.Body.GetComponent<LODGroup>().ForceLOD(field?1:0);
            if(opened)beacon.Active(TacticalPod.FieldInterval+.049f,2,false);
            else beacon.Standby();
        }
        Quaternion rotation=Quaternion.Euler(0,rear?0:180,0);
        lightRig.localRotation=rotation;
        referenceLens.orthographic=true;
        referenceLens.aspect=1;
        referenceLens.orthographicSize=(opened?816f:627f)*(shield?T6Rig.Pitch:BeaconRig.Pitch);
        referenceLens.backgroundColor=shield?new Color(.306f,.302f,.302f):Color.gray;
        referenceLens.transform.SetPositionAndRotation(Selected.position-rotation*Vector3.forward*.72f,rotation);
        referenceLens.enabled=true;
        return referenceLens;
    }
    internal Camera HoldBracerReference(out Transform frame)
    {
        if(!InspectingThreat || Threat.Info.Id!=ThreatSpecimen.Kind.Ram || Detail!=0)
            throw new InvalidOperationException("Select the K-12 overview first");
        var rig=Threat.Body.GetComponentInChildren<BracerRig>();
        frame=rig.transform;
        if(referenceLens)return referenceLens;
        rig.Display(0f);
        referenceLens=Child("K-12 reference lens").gameObject.AddComponent<Camera>();
        referenceLens.CopyFrom(lens);
        lens.enabled=false;
        deck.gameObject.SetActive(false);
        referenceLens.orthographic=true;
        referenceLens.aspect=1.5f;
        referenceLens.orthographicSize=512f*.00136f;
        referenceLens.backgroundColor=new Color32(192,194,199,255);
        // plan.py puts the deck at row 900 and the chassis axis at column 741.
        // Work entirely in the skin's local frame, including the stage offset.
        var centre=frame.TransformPoint(new Vector3(0,.52768f,-.03672f));
        var side=Quaternion.LookRotation(frame.right,frame.up);
        lightRig.rotation=side;
        referenceLens.transform.SetPositionAndRotation(centre-frame.right*3.4f,side);
        referenceLens.enabled=true;
        return referenceLens;
    }

    internal Camera HoldMantleReference(out Transform orb)
    {
        if(!InspectingThreat || Threat.Info.Id!=ThreatSpecimen.Kind.Mantle || Detail!=0)
            throw new InvalidOperationException("The Mantle overview must be selected");
        var rig=Threat.Body.GetComponentInChildren<MantleRig>();
        orb=rig.Orb;
        if(referenceLens)return referenceLens;
        referenceLens=Child("Mantle reference lens").gameObject.AddComponent<Camera>();
        referenceLens.CopyFrom(lens);
        lens.enabled=false;
        deck.gameObject.SetActive(false);
        lightRig.localRotation=Quaternion.Euler(0,180,0);
        rig.ReferencePose();
        referenceLens.orthographic=true;
        referenceLens.aspect=1.5f;
        referenceLens.orthographicSize=.512f;
        referenceLens.backgroundColor=new Color(.27f,.257f,.265f);
        // 1536 x 1024, one millimetre per pixel. Looking along -Z puts
        // model -X on the right and the pupil 112 mm above frame centre.
        var eye=orb.position;
        referenceLens.transform.SetPositionAndRotation(eye+Vector3.forward*2.4f-Vector3.up*.112f,
            Quaternion.Euler(0,180,0));
        referenceLens.enabled=true;
        return referenceLens;
    }
#endif

    public void Dispose()
    {
        if(disposed)return;
        disposed=true;
        Handheld?.Dispose();
        Handheld=null;
        Threat?.Dispose();
        Threat=null;
        if(sun && RenderSettings.sun==sun)RenderSettings.sun=previous;
        QualitySettings.shadowDistance=shadowRange;
        void Remove(Object value)
        {
            if(!value)return;
            if(Application.isPlaying)Object.Destroy(value);
            else Object.DestroyImmediate(value);
        }
        if(root)root.SetActive(false);
        Remove(root);Remove(pedestal);
    }
}
