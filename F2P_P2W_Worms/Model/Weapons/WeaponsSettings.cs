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
}

// Загружает и проверяет каталог оружия до создания сессии
public sealed class WeaponsSettings
{
    [JsonRequired]
    public WeaponDefinition[] Weapons { get; init; } =
    [new() { Id = "pistol", Name = "Пистолет", FireMode = WeaponFireMode.StraightRaycast, Damage = 25, Range = 400 }];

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
            if (weapon.FireMode != WeaponFireMode.StraightRaycast)
                throw new InvalidDataException($"Оружие {weapon.Id}: неподдерживаемый режим стрельбы.");
            if (weapon.Damage <= 0 || !float.IsFinite(weapon.Range) || weapon.Range <= 0)
                throw new InvalidDataException($"Оружие {weapon.Id}: урон и конечная дальность должны быть положительными.");
            if (!catalog.TryAdd(weapon.Id, weapon)) throw new InvalidDataException($"Повторный Id оружия: {weapon.Id}.");
        }
        return catalog;
    }
}
