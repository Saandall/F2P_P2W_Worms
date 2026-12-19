using System.IO;

namespace F2P_P2W_Worms.Model.Game;

// Описывает состав команд, размеры персонажей и параметры симуляции
public sealed class GameSettings
{
    public MatchSettings Match { get; init; } = new();
    public CharacterSettings Character { get; init; } = new();
    public PhysicsSettings Physics { get; init; } = new();
    public SpawnSettings Spawn { get; init; } = new();
    public DamageSettings Damage { get; init; } = new();
    public AimingSettings Aiming { get; init; } = new();

    // Проверяет численные пределы до создания карты и персонажей
    internal void Validate()
    {
        if (Match is null || Character is null || Physics is null || Spawn is null || Damage is null || Aiming is null)
            throw new InvalidDataException("Не заданы разделы настроек игры.");
        if (Match.CharactersPerPlayer is < 1 or > 1000)
            throw new InvalidDataException("Match.CharactersPerPlayer должен быть от 1 до 1000.");
        if (!float.IsFinite(Match.TurnDurationSeconds) || Match.TurnDurationSeconds <= 0)
            throw new InvalidDataException("Match.TurnDurationSeconds должен быть конечным положительным числом.");
        Check(Match.SettleDurationSeconds, 0, double.MaxValue, "Match.SettleDurationSeconds");
        Check(Character.Width, 0.01, 100000, "Character.Width");
        Check(Character.Height, 0.01, 100000, "Character.Height");
        if (Character.MaxHealth < 1) throw new InvalidDataException("Character.MaxHealth должен быть положительным.");
        Check(Character.MoveSpeed, 0, 10000, "Character.MoveSpeed");
        Check(Character.JumpHorizontalSpeed, 0, 10000, "Character.JumpHorizontalSpeed");
        Check(Character.JumpVerticalSpeed, 0.01, 10000, "Character.JumpVerticalSpeed");
        if (Character.MaxStepUp is < 0 or > 64)
            throw new InvalidDataException("Character.MaxStepUp должен быть от 0 до 64.");
        Check(Physics.Gravity, 0.01, 100000, "Physics.Gravity");
        if (!float.IsFinite(Physics.GroundImpulseDeceleration) || Physics.GroundImpulseDeceleration < .01f || Physics.GroundImpulseDeceleration > 100000)
            throw new InvalidDataException("Physics.GroundImpulseDeceleration должен быть конечным числом от 0.01 до 100000.");
        Check(Physics.FixedTimeStep, 0.0001, 0.1, "Physics.FixedTimeStep");
        if (!double.IsFinite(Physics.MaxProjectileLifetimeSeconds) || Physics.MaxProjectileLifetimeSeconds <= 0)
            throw new InvalidDataException("Physics.MaxProjectileLifetimeSeconds должен быть конечным положительным числом.");
        Check(Spawn.ClearanceWidthFactor, 1, 1000, "Spawn.ClearanceWidthFactor");
        Check(Spawn.ClearanceHeightFactor, 1, 1000, "Spawn.ClearanceHeightFactor");
        Check(Damage.SafeFallHeight, 0, double.MaxValue, "Damage.SafeFallHeight");
        Check(Damage.FallDamagePerPixel, 0, double.MaxValue, "Damage.FallDamagePerPixel");
        if (!double.IsFinite(Aiming.SpeedDegreesPerSecond) || Aiming.SpeedDegreesPerSecond <= 0)
            throw new InvalidDataException("Aiming.SpeedDegreesPerSecond должен быть конечным положительным числом.");
    }

    // Ограничивает конечное число указанным включительным диапазоном
    private static void Check(double value, double minimum, double maximum, string name)
    {
        if (!double.IsFinite(value) || value < minimum || value > maximum)
            throw new InvalidDataException($"{name} должен быть конечным числом от {minimum} до {maximum}.");
    }
}

// Количество персонажей каждого из двух игроков
public sealed class MatchSettings
{
    public int CharactersPerPlayer { get; init; } = 1;
    public float TurnDurationSeconds { get; init; } = 60;
    public double SettleDurationSeconds { get; init; } = .25;
}

// Размер хитбокса, здоровье, скорости движения и допустимая ступенька
public sealed class CharacterSettings
{
    public float Width { get; init; } = 18;
    public float Height { get; init; } = 26;
    public int MaxHealth { get; init; } = 100;
    public float MoveSpeed { get; init; } = 25;
    public float JumpHorizontalSpeed { get; init; } = 120;
    public float JumpVerticalSpeed { get; init; } = 190;
    public int MaxStepUp { get; init; } = 2;
}

// Гравитация, физический шаг, время жизни снаряда и затухание импульса на земле
public sealed class PhysicsSettings
{
    public float Gravity { get; init; } = 850;
    public double FixedTimeStep { get; init; } = 0.0166666667;
    public double MaxProjectileLifetimeSeconds { get; init; } = 30;
    public float GroundImpulseDeceleration { get; init; } = 600;
}

// Свободная область над персонажем и по сторонам при размещении
public sealed class SpawnSettings
{
    public float ClearanceWidthFactor { get; init; } = 4;
    public float ClearanceHeightFactor { get; init; } = 2;
}

// Включает урон от падения и задаёт безопасную высоту и урон на пиксель
public sealed class DamageSettings
{
    public bool FallDamageEnabled { get; init; } = true;
    public double SafeFallHeight { get; init; } = 60;
    public double FallDamagePerPixel { get; init; } = 0.1;
}

// Задаёт скорость удерживаемого прицеливания в градусах в секунду
public sealed class AimingSettings
{
    public double SpeedDegreesPerSecond { get; init; } = 60;
}
