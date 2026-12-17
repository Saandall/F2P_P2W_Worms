using System.Numerics;
using F2P_P2W_Worms.Model.Contracts;
using F2P_P2W_Worms.Model.Weapons;

namespace F2P_P2W_Worms.Model.Entities;

// Хранит точечный снаряд, параметры его оружия и состояние столкновений
internal sealed class Projectile(int id, int ownerId, WeaponDefinition weapon, Vector2 position, Vector2 velocity)
{
    internal int Id { get; } = id;
    internal int OwnerId { get; } = ownerId;
    internal WeaponDefinition Weapon { get; } = weapon;
    internal Vector2 Position { get; set; } = position;
    internal Vector2 Velocity { get; set; } = velocity;
    internal bool IgnoreOwner { get; set; } = true;
    internal bool HasCollided { get; set; }
    internal double? DetonationRemaining { get; set; }
    internal double Age { get; set; }
    internal bool IsResting { get; set; }

    // Возвращает независимые данные для отрисовки и целый отсчёт секунд вверх
    internal ProjectileSnapshot GetSnapshot() => new(Id, Position, Velocity)
    {
        WeaponId = Weapon.Id,
        DetonationSecondsRemaining = DetonationRemaining is { } remaining ? (int)Math.Ceiling(Math.Max(0, remaining)) : null
    };
}
