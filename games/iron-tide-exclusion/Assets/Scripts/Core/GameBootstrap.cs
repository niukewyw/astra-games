using System;
using UnityEngine;

public sealed class GameBootstrap : MonoBehaviour
{
    private static bool built;
    private MissionDirector mission;
    private CombatEncounter encounter;
    private PlayerController player;
    private HeliosStation station;
    private MareDeck berth;
    private TideDeck well;
    private ForgeDeck forge;
    private StratusDeck stratus;
    private BathyalDeck bathyal;
    private Transform Entry => bathyal ? bathyal.Entry : stratus ? stratus.Entry : forge ? forge.Entry : well ? well.Entry : berth ? berth.Entry : station.Spawn;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void EnsureBootstrap()
    { if (!FindAnyObjectByType<GameBootstrap>()) new GameObject("GameBootstrap").AddComponent<GameBootstrap>(); }

    private void Start()
    {
        if(built)return;
        built=true;
        MissionSession.BeginScene();
        Assemble();
#if UNITY_EDITOR || TIDE_QA
        ReviewRenderBudget.Attach(gameObject);
        var args=Environment.GetCommandLineArgs();
        if(Array.IndexOf(args,"-tacticsprobe")>=0 || Array.IndexOf(args,"-squadprobe")>=0) gameObject.AddComponent<RuntimeTacticsProbe>();
        if(Array.IndexOf(args,"-navmeshsmoke")>=0) gameObject.AddComponent<RuntimeNavMeshSmokeTest>();
        if(Array.IndexOf(args,"-perfsmoke")>=0) gameObject.AddComponent<RuntimePerfSmokeTest>();
        if(Array.IndexOf(args,"-combatsmoke")>=0) gameObject.AddComponent<RuntimeCombatSmokeTest>();
#endif
    }

    private void OnDestroy(){ built=false; }

    private void Assemble()
    {
        Application.targetFrameRate = 120; QualitySettings.vSyncCount = 0;
        QualitySettings.antiAliasing = 4;
        QualitySettings.anisotropicFiltering = AnisotropicFiltering.ForceEnable;
        QualitySettings.pixelLightCount = 6;
        QualitySettings.shadows = ShadowQuality.All;
        QualitySettings.shadowDistance = 46f;
        QualitySettings.shadowResolution = ShadowResolution.High;
        QualitySettings.shadowCascades = 2;
        Cursor.lockState = CursorLockMode.Locked; Cursor.visible = false;
        Physics.gravity = new Vector3(0f, -22f, 0f);
        if (MissionSession.AtBathyal) BathyalLighting.Build();
        else if (MissionSession.AtStratus) StratusLighting.Build();
        else if (MissionSession.AtForge) ForgeLighting.Build();
        else if (MissionSession.AtTide) TideLighting.Build();
        else if (MissionSession.AtDock) new GameObject("Mare lighting").AddComponent<MareLighting>();
        else StationLighting.Build();
        BuildGeometry();
        if(!stratus && !forge && !bathyal)ReflectionField.Place(well?"Tide":berth?"Mare":"Helios");
        mission=new GameObject("Arena rules").AddComponent<MissionDirector>();
        if(well)mission.BindWell(well);
        if(station)
        {
            station.NorthGate.SetActive(false);
            station.UnlockGate(true);
            mission.RegisterRouteGate(station);
            mission.BindCooling(station.GetComponentInChildren<CryoRecovery>(true));
        }
        var supplies=bathyal?bathyal.Supplies:stratus?stratus.Supplies:forge?forge.Supplies:well?well.Supplies:berth?berth.Supplies:station.Supplies;
        for(int i=0;i<supplies.Length;++i)
            supplies[i].gameObject.AddComponent<SupplyLocker>().Install();
        if(berth) InstallDockCover();
        BuildRuntimeNavMesh();
        var menu=new GameObject("ProductMenu").AddComponent<ProductMenuController>();
        BuildPlayer();
        new GameObject("AudioFeedback").AddComponent<AudioFeedback>();
        var hud=new GameObject("HUD").AddComponent<HUDController>();
        hud.SetPlayer(player);
        hud.SetMission(mission);
        hud.SetWeapon(player.Weapon);
        var posts=bathyal?bathyal.Guards:stratus?stratus.Guards:forge?forge.Guards:well?well.Guards:berth?berth.Guards:ArenaLayout.StationPatrols();
        var arena=new ArenaLayout(posts,bathyal?bathyal.Reserves:stratus?stratus.Reserves:forge?forge.Reserves:berth?berth.Reserves:null,bathyal?bathyal.Zones:stratus?stratus.Zones:forge?forge.Zones:null);
        if(MissionSession.Playing && MissionSession.Mode==ArenaMode.Sweep)
        {
            foreach(var post in posts)
            {
                var kind=ArenaWildlife.Patrol(MissionSession.MissionId,post.id,post.type);
                SpawnEnemy(post.id,kind,post.points[0],post.points,MissionSession.Enemy(kind));
            }
        }
        encounter=gameObject.AddComponent<CombatEncounter>();
        encounter.Initialize(player,SpawnEnemy,12);
        mission.Initialize(player,encounter,arena);
        menu.Configure();
    }

    // The parked service trolley, relief rack and dispatch console remain hard cover.
    private void InstallDockCover()
    {
        for(int i=0;i<berth.Mounts.Length;++i)
        {
            var anchor=berth.Mounts[i];
            anchor.gameObject.layer=RuntimeNavMeshBuilder.GeometryLayer;
            string key=i==0?"ShoreValve":i==1?"Cell":"Console";
            var mesh=Resources.Load<GameObject>("Station/Foundry"+key);
            if(!mesh)throw new InvalidOperationException("Missing field equipment "+key);
            var model=Instantiate(mesh,anchor,false);
            var cell=anchor.gameObject.AddComponent<BoxCollider>();
            cell.size=i==0?new Vector3(2.72f,2.34f,1.5f):i==1?new Vector3(1.44f,1.69f,1.73f):new Vector3(1.79f,2.14f,1.11f);
            cell.center=Vector3.up*(cell.size.y*.5f);
            WorkshopAnchor.Pin(model.transform);
        }
    }

    private void BuildGeometry()
    {
        if (MissionSession.AtBathyal)
        {
            var site=Resources.Load<BathyalDeck>("Station/BathyalDeck");
            if(!site)throw new InvalidOperationException("Missing Bathyal hall");
            bathyal=Instantiate(site);
            bathyal.name="BathyalDeck";
            bathyal.ValidateDeck();
            bathyal.Mechanism.gameObject.AddComponent<BathyalWinch>().Bind(bathyal);
            return;
        }
        if (MissionSession.AtStratus)
        {
            var site=Resources.Load<StratusDeck>("Station/StratusDeck");
            if (!site) throw new InvalidOperationException("Missing Stratus deck");
            stratus=Instantiate(site);
            stratus.name="StratusDeck";
            stratus.ValidateDeck();
            stratus.Field.gameObject.AddComponent<StratusCatalyst>().Bind(stratus);
            return;
        }
        if (MissionSession.AtForge)
        {
            var site=Resources.Load<ForgeDeck>("Station/ForgeDeck");
            if (!site) throw new InvalidOperationException("Missing Forge deck");
            forge=Instantiate(site);
            forge.name="ForgeDeck";
            forge.ValidateDeck();
            return;
        }
        if (MissionSession.AtTide)
        {
            var asset=Resources.Load<TideDeck>("Station/TideDeck");
            if (!asset) throw new InvalidOperationException("Missing Tidal Well deck");
            well=Instantiate(asset);
            well.name="TideDeck";
            return;
        }
        if (MissionSession.AtDock)
        {
            var dock=Resources.Load<MareDeck>("Station/MareDeck");
            if (!dock) throw new InvalidOperationException("Missing Mare deck");
            berth=Instantiate(dock);
            berth.name="MareDeck";
            return;
        }
        var layout = Resources.Load<HeliosStation>("Station/HeliosDeck");
        if (layout == null) throw new InvalidOperationException("Missing Helios station. Rebuild with HeliosLayoutBaker.Bake");
        station = Instantiate(layout);
        station.name = "HeliosDeck";
    }

    private void BuildRuntimeNavMesh()
    {
        var builder = new GameObject("RuntimeNavMesh").AddComponent<RuntimeNavMeshBuilder>();
        builder.Build();
    }

    private void BuildPlayer()
    {
        var obj = new GameObject("Player"); obj.layer = 9; obj.transform.SetPositionAndRotation(Entry.position,Entry.rotation); var cc = obj.AddComponent<CharacterController>(); cc.height = 1.8f; cc.radius = 0.34f; cc.center = new Vector3(0f, 0.9f, 0f); cc.stepOffset = 0.35f; cc.slopeLimit = 50f;
        player = obj.AddComponent<PlayerController>(); var camObj = new GameObject("PlayerCamera"); camObj.transform.SetParent(obj.transform,false); camObj.transform.localPosition = new Vector3(0f, 1.62f, 0f); var cam = camObj.AddComponent<Camera>(); cam.fieldOfView = 78f; cam.nearClipPlane = 0.03f; cam.farClipPlane = bathyal?248f:stratus?440f:berth||forge?160f:120f; camObj.AddComponent<AudioListener>(); player.Initialize(cam);
        var weaponObj = new GameObject("PrismCarbine");
        weaponObj.transform.SetParent(camObj.transform,false);
        var weapon = weaponObj.AddComponent<WeaponSystem>();
        player.SetWeapon(weapon);
        camObj.AddComponent<StationLens>().Exterior=berth||forge||stratus||bathyal;
    }

    private int scouts,heavies;
    private DroneRole SelectRole(EnemyType type,string unit)
    {
        bool group=unit.StartsWith("Wave",StringComparison.Ordinal) || unit.StartsWith("Point",StringComparison.Ordinal);
        if(type==EnemyType.Guardian)
        {
            int n=heavies++;
            return n%3==1 && !(group && mission.Wave==ArenaRules.Waves) ? DroneRole.Mortar:DroneRole.Patrol;
        }
        int index=scouts++;
        return (index%4) switch {
            1=>DroneRole.Ram,
            2=>DroneRole.Mender,
            _=>DroneRole.Patrol
        };
    }

    private EnemyAI SpawnEnemy(string name, EnemyType type, Vector3 pos, Vector3[] patrol, SentinelTuning tuning)
    {
        var enemy = new GameObject(name);
        enemy.transform.position = pos;
        if(type==EnemyType.Mantle)
        {
            // This consumes one authored patrol slot, including its role index.
            ++scouts;
            var animal=Instantiate(Resources.Load<GameObject>("Station/Mantle"),enemy.transform,false);
            animal.name="MantleSkin";
            enemy.AddComponent<NavMeshMovementAgent>();
            var hunter=enemy.AddComponent<EnemyAI>();
            hunter.Initialize(type,player,patrol,tuning);
            hunter.AttachMantle(animal.GetComponent<MantleRig>());
            return hunter;
        }
        if(type==EnemyType.Cinder)
        {
            // Keep every authored reinforcement identity and patrol slot. A
            // terrestrial attack must not reorder the following aerial roles.
            ++scouts;
            var bug=Instantiate(Resources.Load<GameObject>("Station/Cinder"),enemy.transform,false);
            bug.name="CinderSkin";
            enemy.AddComponent<NavMeshMovementAgent>();
            var hunter=enemy.AddComponent<EnemyAI>();
            hunter.Initialize(type,player,patrol,tuning);
            hunter.AttachCinder(bug.GetComponent<CinderRig>());
            return hunter;
        }
        return CreateMachine(enemy,type,SelectRole(type,name),player,patrol,tuning);
    }

    // The quadruped consumes exactly the same scout slot as its predecessor.
    // The role must be known before installing any hull or weapon hardware.
    internal static EnemyAI CreateMachine(GameObject enemy, EnemyType type, DroneRole role,
        PlayerController player, Vector3[] patrol, SentinelTuning tuning)
    {
        GameObject model=null;
        if(role!=DroneRole.Ram)
        {
            var body = enemy.AddComponent<CapsuleCollider>();
            bool heavy = type == EnemyType.Guardian;
            body.height = heavy ? 2.02f : 1.48f;
            body.radius = heavy ? .48f : .36f;
            body.center = Vector3.up * (heavy ? -.04f : .16f);
            model = Instantiate(Resources.Load<GameObject>(heavy ? "Station/SentryGuardian" : "Station/SentryScout"), enemy.transform,false);
            model.name = heavy ? "GuardianVisual" : "ScoutVisual";
            model.transform.localPosition = Vector3.zero;
        }
        enemy.AddComponent<NavMeshMovementAgent>();
        var agent = enemy.AddComponent<EnemyAI>();
        agent.Initialize(type,player,patrol,tuning);
        if(role!=DroneRole.Ram)
        {
            var pose=enemy.AddComponent<SentinelPose>();
            pose.Bind(agent,model.transform);
            enemy.AddComponent<SentinelSignals>().Bind(agent,pose);
        }
        agent.SetRole(role);
        return agent;
    }
}
