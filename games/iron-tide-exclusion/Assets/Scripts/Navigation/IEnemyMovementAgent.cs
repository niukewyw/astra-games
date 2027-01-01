using UnityEngine;

public interface IEnemyMovementAgent
{
    int RecoveryCount { get; }
    Vector3 TravelDirection { get; }
    void Stop();
    void Move(Transform actor, Vector3 destination, float speed, float deltaTime);
}
