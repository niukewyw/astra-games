#if UNITY_EDITOR || TIDE_QA
using UnityEngine;
using UnityEngine.AI;

public sealed class RuntimeNavMeshSmokeTest : MonoBehaviour
{
    private System.Collections.IEnumerator Start()
    {
        yield return null;
        var builder=RuntimeNavMeshBuilder.Instance;
        var player=PlayerController.Instance;
        var encounter=MissionDirector.Instance.Encounter;
        int checkedUnits=0;
        bool valid=builder && builder.IsBuilt && builder.SourceCount>0 && encounter && player;
        var path=new NavMeshPath();
        for(int i=0;valid && i<encounter.ActorCount;i++)
        {
            var actor=encounter.ActorAt(i);
            var start=actor.transform.position-Vector3.up*NavMeshMovementAgent.PivotHeight;
            var destination=MissionSession.AtTide && start.y>3 ? TideOperation.Landing:player.transform.position;
            valid=actor.TryGetComponent<NavMeshMovementAgent>(out var agent) && agent.IsUsingNavMesh &&
                NavMesh.SamplePosition(destination,out var hit,1.3f,NavMesh.AllAreas) &&
                NavMesh.CalculatePath(start,hit.position,NavMesh.AllAreas,path) && path.status==NavMeshPathStatus.PathComplete;
            if(valid)++checkedUnits;
            else Debug.LogError($"NAVMESH_FAIL blocked={actor.name} feet={start} destination={destination}");
        }
        valid&=checkedUnits>=6;
        Debug.Log($"NAVMESHTEST_{(valid?"PASS":"FAIL")} map={MissionSession.MissionId} guards={checkedUnits} triangles={builder.TriangleCount}");
        Application.Quit(valid?0:1);
    }
}
#endif
