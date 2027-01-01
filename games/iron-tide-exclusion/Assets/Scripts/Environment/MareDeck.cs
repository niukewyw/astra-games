using System;
using UnityEngine;

/// <summary>Scene content lives in this authored prefab. Script references survive layout edits in the editor.</summary>
[DisallowMultipleComponent]
public sealed class MareDeck : MonoBehaviour
{
    [Serializable]
    public struct Patrol
    {
        public string id;
        public EnemyType type;
        public Vector3[] points;
    }
    [SerializeField] private Transform spawn, skiff;
    [SerializeField] private Transform[] mounts, trolleys;
    [SerializeField] private Patrol[] guards;
    [SerializeField] private Vector3[] reserves;
    [SerializeField] private Transform[] supplyPoints;
    public Transform Entry => spawn;
    public Transform[] Mounts => mounts;
    public Patrol[] Guards => guards;
    public Vector3[] Reserves => reserves;
    public Transform[] Supplies => supplyPoints;
    private Vector3[] homes;
    private float time;
#if UNITY_EDITOR
    public void Author(Transform entry, Transform ship, Transform[] workstations, Transform[] gantries,
        Patrol[] sentries, Vector3[] spawns, Transform[] supply)
    {
        spawn=entry;
        skiff=ship;
        mounts=workstations;
        trolleys=gantries;
        guards=sentries;
        reserves=spawns;
        supplyPoints=supply;
    }
#endif
    private void Awake()
    {
        homes=new Vector3[trolleys.Length];
        for(int i=0;i<homes.Length;++i)
        {
            WorkshopAnchor.Pin(trolleys[i]);
            homes[i]=trolleys[i].position;
        }
        WorkshopAnchor.Pin(skiff);
    }

    private void Update()
    {
        if (Time.deltaTime<=0 || MissionDirector.IsGameOver || GameSettings.Current.reducedMotion) return;
        time+=Time.deltaTime;
        for (int i=0;i<trolleys.Length;++i)
        {
            float t=Mathf.Sin(time*(.46f+i*.039f)+i*1.8f);
            trolleys[i].position=homes[i]+Vector3.right*(1.22f*Mathf.SmoothStep(-1f,1f,t*.5f+.5f));
        }
    }
}
