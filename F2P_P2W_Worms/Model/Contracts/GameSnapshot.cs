using System.Numerics;

namespace F2P_P2W_Worms.Model.Contracts;

// Фаза выполнения матча
public enum MatchPhase
{
    NotStarted,
    TurnActive,
    ProjectileFlying,
    ResolvingEffects,
    Finished
}

// Способ выполнения выстрела
public enum WeaponFireMode
{
    StraightRaycast,
    ChargedBallistic
}

// Результат матча
public enum MatchOutcome
{
    InProgress,
    Victory,
    Draw
}

// Значения состояния персонажа в мировых координатах
public sealed record CharacterSnapshot(
    int Id,
    int PlayerId,
    Vector2 Position,
    Vector2 Size,
    int Health,
    bool IsAlive,
    float AimAngleRadians)
{
    public bool FacingRight { get; init; } = true;
}

// Положение и скорость снаряда в мировых координатах
public sealed record ProjectileSnapshot(
    int Id,
    Vector2 Position,
    Vector2 Velocity)
{
    public string WeaponId { get; init; } = "";
    public int? DetonationSecondsRemaining { get; init; }
}

// Состояние матча без изменяемых игровых сущностей и пиксельной маски
public sealed record GameSnapshot(
    MatchPhase Phase,
    int ActivePlayerId,
    float TurnSecondsRemaining,
    string SelectedWeaponId,
    WeaponFireMode SelectedWeaponFireMode,
    bool IsShotCharging,
    float ShotCharge01,
    bool HasAttackedThisTurn,
    IReadOnlyList<CharacterSnapshot> Characters,
    IReadOnlyList<ProjectileSnapshot> Projectiles,
    MatchOutcome Outcome,
    int? WinnerPlayerId)
{
    public int? ActiveCharacterId { get; init; }
    public IReadOnlyList<TeamSnapshot> Teams { get; init; } = Array.Empty<TeamSnapshot>();
}
