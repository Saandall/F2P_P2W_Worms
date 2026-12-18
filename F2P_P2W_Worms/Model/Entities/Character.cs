using System.Numerics;
using F2P_P2W_Worms.Model.Contracts;

namespace F2P_P2W_Worms.Model.Entities;

// Хранит физическое состояние персонажа без графического представления
internal sealed class Character
{
    internal int Id { get; }
    internal int PlayerId { get; }
    internal Vector2 Position { get; set; }
    internal Vector2 Size { get; }
    internal Vector2 Velocity { get; set; }
    // Горизонтальная составляющая скорости от внешних импульсов
    internal float ImpulseVelocityX { get; set; }
    // Заданная скорость X для повторных попыток продвижения во время подъёма
    internal float JumpHorizontalVelocity { get; set; }
    internal int Health { get; set; }
    internal int MaxHealth { get; }
    internal bool IsAlive => Health > 0;
    internal bool IsGrounded { get; set; }
    // Минимальная Y за текущее непрерывное нахождение в воздухе
    internal float? FallStartY { get; set; }
    internal bool FacingRight { get; set; } = true;
    internal float AimAngleRadians { get; set; }
    internal int? LastStepColumn { get; set; }
    internal int LastStepDirection { get; set; }

    // Назначает идентификаторы и начальный хитбокс стоящего персонажа
    internal Character(int id, int playerId, Vector2 position, Vector2 size, int health)
    {
        Id = id;
        PlayerId = playerId;
        Position = position;
        Size = size;
        Health = health;
        MaxHealth = health;
        IsGrounded = true;
    }

    // Создаёт независимый снимок персонажа в мировых координатах
    internal CharacterSnapshot GetSnapshot() => new(Id, PlayerId, Position, Size, Health, IsAlive, AimAngleRadians)
    {
        FacingRight = FacingRight
    };
}
