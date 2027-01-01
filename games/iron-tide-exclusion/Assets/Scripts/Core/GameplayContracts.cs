using System;
using UnityEngine;

public enum EnemyState { Patrol, Investigate, Combat, Search, Dead }
public enum EnemyType { Scout, Guardian, Cinder, Mantle }

public struct NoiseEvent
{
    public Vector3 Position; public float Radius; public float Intensity; public GameObject Source;
    public NoiseEvent(Vector3 position, float radius, float intensity, GameObject source)
    { Position = position; Radius = radius; Intensity = intensity; Source = source; }
}

public static class NoiseSystem
{
    public static event Action<NoiseEvent> Emitted;
    public static void Emit(Vector3 position, float radius, float intensity, GameObject source)
    { Emitted?.Invoke(new NoiseEvent(position, radius, intensity, source)); }
}

public struct DamageInfo
{
    public float Amount; public Vector3 Point; public Vector3 Direction; public GameObject Source;
    public Collider Volume;
    public DamageInfo(float amount, Vector3 point, Vector3 direction, GameObject source, Collider volume=null)
    { Amount = amount; Point = point; Direction = direction; Source = source; Volume=volume; }
}

public interface IDamageable { bool ApplyDamage(DamageInfo damage); }
// Localised text is presentation only. The key glyph is chosen at the HUD
// from live preferences, independently of any translated status or action.
public readonly struct InteractionHint
{
    public readonly string Text;
    public readonly bool CanUse;
    public bool Visible => !string.IsNullOrEmpty(Text);
    private InteractionHint(string text,bool canUse)
    {
        Text=text;
        CanUse=canUse && !string.IsNullOrEmpty(text);
    }
    public static InteractionHint Use(string action) => new InteractionHint(action,true);
    public static implicit operator InteractionHint(string status) => new InteractionHint(status,false);
}
public interface IInteractable { InteractionHint Prompt { get; } void Interact(PlayerController player); }
