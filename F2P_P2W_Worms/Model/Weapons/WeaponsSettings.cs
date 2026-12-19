using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using F2P_P2W_Worms.Model.Contracts;

namespace F2P_P2W_Worms.Model.Weapons;

// Описывает параметры конкретного оружия для общего алгоритма стрельбы
public sealed record WeaponDefinition
{
    public string Id { get; init; } = "";
    public string Name { get; init; } = "";
    [JsonConverter(typeof(JsonStringEnumConverter<WeaponFireMode>))]
    public WeaponFireMode? FireMode { get; init; }
    public int Damage { get; init; }
    public float Range { get; init; }
    public float? MinSpeed { get; init; }
    public float? MaxSpeed { get; init; }
    public double? ChargeDuration { get; init; }
    public float DamageRadius { get; init; }
    public float KnockbackRadius { get; init; }
    public float KnockbackStrength { get; init; }
    public float KnockbackLift { get; init; }
    public float? ExplosionRadius { get; init; }
    public int? DetonationDelaySeconds { get; init; }
    public float? BounceFactor { get; init; }
}

// Загружает и проверяет каталог оружия до создания сессии
public sealed class WeaponsSettings
{
    [JsonRequired]
    public WeaponDefinition[] Weapons { get; init; } =
    [
        new() { Id = "pistol", Name = "Пистолет", FireMode = WeaponFireMode.StraightRaycast, Damage = 25, Range = 400 },
        new() { Id = "bazooka", Name = "Базука", FireMode = WeaponFireMode.ChargedBallistic, Damage = 50,
            MinSpeed = 100, MaxSpeed = 1500, ChargeDuration = 2, ExplosionRadius = 45,
            DamageRadius = 65, KnockbackRadius = 75, KnockbackStrength = 300, KnockbackLift = 180, DetonationDelaySeconds = 0, BounceFactor = 0 },
        new() { Id = "grenade", Name = "Граната", FireMode = WeaponFireMode.ChargedBallistic, Damage = 40,
            MinSpeed = 100, MaxSpeed = 1300, ChargeDuration = 2, ExplosionRadius = 35,
            DamageRadius = 55, KnockbackRadius = 65, KnockbackStrength = 250, KnockbackLift = 150, DetonationDelaySeconds = 5, BounceFactor = .5f }
    ];

    // Читает типизированный JSON и проверяет обязательные параметры оружия
    public static WeaponsSettings FromJson(string json)
    {
        var result = JsonSerializer.Deserialize<WeaponsSettings>(json)
            ?? throw new InvalidDataException("Конфигурация оружия пуста.");
        result.CreateCatalog();
        return result;
    }

    // Создаёт независимый каталог с уникальными идентификаторами
    internal Dictionary<string, WeaponDefinition> CreateCatalog()
    {
        if (Weapons is null || Weapons.Length == 0) throw new InvalidDataException("Не задан каталог оружия.");
        var catalog = new Dictionary<string, WeaponDefinition>(StringComparer.Ordinal);
        foreach (var weapon in Weapons)
        {
            if (weapon is null || string.IsNullOrWhiteSpace(weapon.Id) || weapon.Id != weapon.Id.Trim() ||
                weapon.Id.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not ('_' or '-')) || string.IsNullOrWhiteSpace(weapon.Name) || weapon.Name.Any(char.IsControl))
                throw new InvalidDataException("Некорректный идентификатор или название оружия.");
            if (weapon.FireMode is not (WeaponFireMode.StraightRaycast or WeaponFireMode.ChargedBallistic))
                throw new InvalidDataException($"Оружие {weapon.Id}: неподдерживаемый режим стрельбы.");
            if (!float.IsFinite(weapon.Range) || (weapon.MinSpeed is { } min && !float.IsFinite(min)) ||
                (weapon.MaxSpeed is { } max && !float.IsFinite(max)) || (weapon.ChargeDuration is { } charge && !double.IsFinite(charge)) ||
                (weapon.ExplosionRadius is { } radius && !float.IsFinite(radius)) || (weapon.BounceFactor is { } factor && !float.IsFinite(factor)))
                throw new InvalidDataException($"Оружие {weapon.Id}: числовые параметры должны быть конечными.");
            if (!Nonnegative(weapon.DamageRadius) || !Nonnegative(weapon.KnockbackRadius) ||
                !Nonnegative(weapon.KnockbackStrength) || !Nonnegative(weapon.KnockbackLift))
                throw new InvalidDataException($"Оружие {weapon.Id}: радиусы урона и отбрасывания и силы импульса должны быть конечными и неотрицательными.");
            if (weapon.Damage <= 0) throw new InvalidDataException($"Оружие {weapon.Id}: урон должен быть положительным.");
            if (weapon.FireMode == WeaponFireMode.StraightRaycast && (!float.IsFinite(weapon.Range) || weapon.Range <= 0))
                throw new InvalidDataException($"Оружие {weapon.Id}: дальность должна быть конечной и положительной.");
            if (weapon.FireMode == WeaponFireMode.ChargedBallistic &&
                (!Positive(weapon.MinSpeed) || !Positive(weapon.MaxSpeed) || weapon.MinSpeed > weapon.MaxSpeed ||
                weapon.ChargeDuration is not { } duration || !double.IsFinite(duration) || duration <= 0 ||
                !Positive(weapon.ExplosionRadius) || (double)weapon.ExplosionRadius.GetValueOrDefault() > int.MaxValue ||
                weapon.DetonationDelaySeconds is null or < 0 || weapon.BounceFactor is not { } bounce || !float.IsFinite(bounce) || bounce < 0 || bounce > 1))
                throw new InvalidDataException($"Оружие {weapon.Id}: некорректные параметры баллистики.");
            if (!catalog.TryAdd(weapon.Id, weapon)) throw new InvalidDataException($"Повторный Id оружия: {weapon.Id}.");
        }
        return catalog;
    }

    // Проверяет конечное неотрицательное значение отключаемого воздействия
    private static bool Nonnegative(float value) => float.IsFinite(value) && value >= 0;

    // Проверяет обязательное конечное положительное значение
    private static bool Positive(float? value) => value is { } number && float.IsFinite(number) && number > 0;
}
