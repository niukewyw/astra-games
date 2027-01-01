using System;
using UnityEngine;

[DefaultExecutionOrder(-80)]
[RequireComponent(typeof(CharacterController))]
public sealed class PlayerController : MonoBehaviour, IDamageable
{
    public const int QueryMask = Physics.DefaultRaycastLayers & ~(1 << 9) & ~(1 << 30);
    public static PlayerController Instance { get; private set; }
    public static float BaseFov { get; set; } = 78f;
    public static float MouseSensitivity { get; set; } = 2.2f;
    public float CurrentHealth { get; private set; } = 100f;
    public Camera PlayerCamera { get; private set; }
    public OperatorInput Frame { get; private set; }
    public TacticalKit Kit { get; private set; }
    public ArcProjector Projector { get; private set; }
    public WeaponSystem Weapon => weapon;
    public float Yaw => yaw;
    public float Pitch => pitch;
    public void ResumeAt(Vector3 feet,float facing,float elevation,float health)
    {
        CurrentHealth = Mathf.Clamp(health,1f,100f);
        ReturnToFloor(feet,facing,elevation);
        invulnerableUntil = Time.time + 2.5f;
    }
    public void ReturnToFloor(Vector3 feet,float facing,float elevation)
    {
        yaw = facing;
        pitch = Mathf.Clamp(elevation,-86,86);
        recovery=default;
        lean?.Reset();
        controller.enabled=false;
        transform.SetPositionAndRotation(feet,Quaternion.Euler(0,yaw,0));
        controller.enabled=true;
        PlayerCamera.transform.localPosition=Vector3.up*(controller.height-.18f);
        PlayerCamera.transform.localRotation=Quaternion.Euler(pitch,0,0);
        planar = TravelVelocity = Vector3.zero;
        vertical = landingDip = landingVelocity = 0f;
        lastGrounded = jumpPressed = -1;
    }

    public bool IsSprinting { get; private set; }
    public bool IsCrouched { get; private set; }
    public bool Grounded => controller && controller.isGrounded;
    public float ProtectionSeconds => Mathf.Max(0f, invulnerableUntil-Time.time);
    public Vector3 PlanarVelocity => planar;
    internal Vector3 TravelVelocity { get; private set; }
    private CharacterController controller;
    private ShoulderLean lean;
    public float LeanAmount => lean?.Amount ?? 0f;
    private WeaponSystem weapon;
    private Vector3 planar;
    private float yaw,pitch,vertical,invulnerableUntil,nextFootstepAt;
    private float lastGrounded = -1f, jumpPressed = -1f;
    private float landingDip,landingVelocity;
    private bool dead;
    private AimRecovery recovery;
    internal void ReceiveImpulse(float impulse,bool aimed) =>
        recovery.Kick(impulse,aimed,IsCrouched,GameSettings.Current.reducedMotion);

    public void Initialize(Camera camera)
    {
        Instance = this;
        controller = GetComponent<CharacterController>();
        PlayerCamera = camera;
        lean=new ShoulderLean(controller);
        yaw = transform.eulerAngles.y;
        invulnerableUntil = Time.time + (MissionSession.Difficulty=="veteran"?1.25f:MissionSession.Difficulty=="casual"?4f:2.25f);
    }

    private void OnDestroy() { if (Instance == this) Instance = null; }
    public void SetWeapon(WeaponSystem value)
    {
        weapon=value;
        value.Initialize(this,PlayerCamera);
        OperatorBody.Fit(this,value);
        Kit = GetComponent<TacticalKit>() ?? gameObject.AddComponent<TacticalKit>();
        Kit.Initialize(this,value);
        Projector=GetComponent<ArcProjector>() ?? gameObject.AddComponent<ArcProjector>();
        Projector.Bind(this);
    }

    private void Update()
    {
        Frame = default;
        if (dead || MissionDirector.IsGameOver || ProductMenuController.IsPaused || Time.deltaTime <= 0f) return;
#if UNITY_EDITOR || TIDE_QA
        if (ProbeInput != null) Frame = ProbeInput();
        else
#endif
        {
            if (Cursor.lockState == CursorLockMode.Locked)
            {
                Frame = OperatorInput.Read(MouseSensitivity * (weapon && weapon.Aiming ? .69f : 1f));
                if(ProductMenuController.Instance) Frame=ProductMenuController.Instance.FilterInput(Frame);
            }
            else if (Input.GetMouseButtonDown(0))
            {
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
            }
        }
        float manual=Mathf.Clamp(pitch-Frame.LookDegrees.y,-86f,86f);
        var climb=recovery.Tick(Time.deltaTime,new Vector2(Frame.LookDegrees.x,pitch-manual));
        yaw = Mathf.Repeat(yaw+Frame.LookDegrees.x+climb.x,360);
        pitch=Mathf.Clamp(manual-climb.y,-86f,86f);
        if(pitch<=-86f && climb.y>0f) recovery.ClipRise(climb.y-(manual-pitch));
        transform.rotation = Quaternion.Euler(0,yaw,0);
        Move();
        OperatorCamera.Tick(this,Frame.Has(OperatorAction.ToggleView),Frame.Has(OperatorAction.SwapShoulder));
        Kit?.Tick(Frame);
        Projector?.Read(Frame);
        var focus = Kit && Kit.Occupied ? null : Focus();
        if (Frame.Has(OperatorAction.Interact) && focus != null)
        {
            focus.Interact(this);
            weapon?.NotifyDeviceUse();
        }
        HUDController.Instance?.SetInteractionPrompt(focus!=null ? focus.Prompt : default);
    }

    private void Move()
    {
        float dt = Time.deltaTime;
        bool grounded = controller.isGrounded;
        bool crouch = Frame.Has(OperatorAction.Crouch);
        if (!crouch && controller.height < 1.795f)
        {
            float half = controller.radius;
            Vector3 top = transform.position + Vector3.up*(1.8f-half);
            Vector3 from = transform.position + Vector3.up*(controller.height-half);
            crouch = Physics.CheckCapsule(from,top,half-.018f,QueryMask,QueryTriggerInteraction.Ignore);
        }
        IsCrouched = crouch;
        float height = Mathf.MoveTowards(controller.height,crouch ? 1.15f : 1.8f,dt*4.1f);
        if (!Mathf.Approximately(height,controller.height))
        {
            controller.height = height;
            controller.center = Vector3.up*(height*.5f);
        }

        bool braced=Kit && (Kit.Guarding || Kit.Primed || Kit.Maul.Winding || Kit.Maul.Moving);
        IsSprinting = !braced && Frame.Has(OperatorAction.Sprint) && Frame.Move.y > .1f && !crouch &&
            !Frame.Has(OperatorAction.Aim) && !Frame.Has(OperatorAction.Fire);
        float speed = crouch ? 2.5f : IsSprinting ? 8.2f : Frame.Has(OperatorAction.Aim) ? 3.4f : 5.2f;
        if(braced)speed=crouch?1.87f:3.08f;
        if(grounded && !IsSprinting) speed*=1f-.36f*Mathf.Abs(LeanAmount);
        Vector3 goal = (transform.right*Frame.Move.x + transform.forward*Frame.Move.y) * speed;
        float acceleration = !grounded ? 15f : goal.sqrMagnitude > .001f ? 48f : 61f;
        planar = Vector3.MoveTowards(planar,goal,acceleration*dt);
        if (grounded)
        {
            lastGrounded = Time.time;
            if (vertical < 0) vertical = -2f;
        }
        if (Frame.Has(OperatorAction.Jump)) jumpPressed = Time.time;
        if (!crouch && Time.time-jumpPressed < .12f && Time.time-lastGrounded < .085f)
        {
            vertical = 7.6f;
            jumpPressed = lastGrounded = -1f;
        }
        vertical = Mathf.Max(-34f,vertical+Physics.gravity.y*dt);
        var contact = CapsuleTravel.Move(controller,(planar+Vector3.up*vertical)*dt,dt,out var moved
#if UNITY_EDITOR || TIDE_QA
            ,ProbeStride
#endif
        );
        TravelVelocity=moved;
        if ((contact & CollisionFlags.Above)!=0 && vertical > 0) vertical = 0;
        if (!grounded && controller.isGrounded && vertical < -4f)
        {
            landingVelocity = GameSettings.Current.reducedMotion ? 0f : -Mathf.Min(2.6f, -vertical*.21f);
            NoiseSystem.Emit(transform.position,7f,.3f,gameObject);
        }
        OperatorPose.Recover(dt,GameSettings.Current.reducedMotion,ref landingDip,ref landingVelocity);
        lean.Place(PlayerCamera.transform,Frame,controller.height-.18f+landingDip,pitch,
            !IsSprinting && controller.isGrounded,GameSettings.Current.reducedMotion,dt);
        if (controller.isGrounded && TravelVelocity.sqrMagnitude > 1f && planar.sqrMagnitude > .1f && Time.time >= nextFootstepAt)
        {
            nextFootstepAt = Time.time + (IsSprinting ? .32f : crouch ? .64f : .46f);
            AudioFeedback.Instance?.PlayStep(transform.position,IsSprinting,crouch);
            NoiseSystem.Emit(transform.position, IsSprinting ? 10f : crouch ? 1.8f : 4f, IsSprinting ? .35f : .12f, gameObject);
        }
    }

    private IInteractable Focus()
    {
        var ray = OperatorCamera.SightRay(this,3.2f);
        if (Physics.Raycast(ray,out var hit,3.2f,QueryMask,QueryTriggerInteraction.Ignore))
            return hit.collider.GetComponentInParent<IInteractable>();
        return null;
    }
    public bool TryInteract()
    {
        var target = Focus();
        if (target == null || dead || (Kit && Kit.Busy) || ProductMenuController.IsPaused || MissionDirector.IsGameOver) return false;
        target.Interact(this);
        weapon?.NotifyDeviceUse();
        return true;
    }
    public float Recover(float amount)
    {
        if (dead || !float.IsFinite(amount) || amount<=0 || MissionDirector.IsGameOver) return 0;
        float before=CurrentHealth;
        CurrentHealth=Mathf.Min(100,CurrentHealth+amount);
        return CurrentHealth-before;
    }

    public bool ApplyDamage(DamageInfo damage)
    {
        if (dead || MissionDirector.IsGameOver || Time.time < invulnerableUntil || !(damage.Amount > 0f) || !float.IsFinite(damage.Amount)) return false;
        if(Kit && Kit.Intercept(damage))return false;
        CurrentHealth = Mathf.Max(0f,CurrentHealth-damage.Amount);
        AudioFeedback.Instance?.PlayDamageAt(transform.position);
        HUDController.Instance?.ShowDamage(damage.Direction);
        if (CurrentHealth <= 0)
        {
            dead = true;
            Kit?.Disarm();
            MissionDirector.Instance?.FailMission();
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }
        return true;
    }

#if UNITY_EDITOR || TIDE_QA
    internal Action<Vector3> ProbeStride { get; set; }
    public Func<OperatorInput> ProbeInput { get; set; }
    public bool IsDeadForTest => dead;
    public void SetProbeProtection(float seconds) => invulnerableUntil = Time.time + Mathf.Clamp(seconds,0f,180f);
    public bool MoveForTest(Vector3 displacement)
    {
        if (dead || controller == null) return false;
        CapsuleTravel.Move(controller,displacement,Time.deltaTime,out var moved,ProbeStride);
        TravelVelocity=moved;
        return true;
    }
    public void ClearDeploymentProtectionForTest() { invulnerableUntil = Time.time-1f; }
#endif
}
