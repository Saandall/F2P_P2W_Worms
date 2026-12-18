using System.IO;

namespace F2P_P2W_Worms.Model.Terrain;

// Описывает параметры генерации и выбор начальной заготовки
public sealed class TerrainSettings
{
    public required int Width { get; init; }
    public required int Height { get; init; }
    public int? Seed { get; init; }
    public string? PresetSelection { get; init; } = "Random";
    public string? PresetName { get; init; }
    public required int AnchorCount { get; init; }
    public required TerrainGrowthSettings Growth { get; init; }
    public required TerrainContourSettings Contours { get; init; }
    public TerrainGrassSettings Grass { get; init; } = new();
    public bool ShowDebugLayers { get; init; } = true;

    // Проверяет размеры и параметры до чтения заготовок и запуска алгоритмов
    internal void Validate()
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(Width, 3);
        ArgumentOutOfRangeException.ThrowIfLessThan(Height, 3);
        int capacity = checked((Width - 2) * (Height - 2));
        if (AnchorCount < 1 || AnchorCount > capacity)
            throw new ArgumentOutOfRangeException(nameof(AnchorCount));
        if (Growth is null) throw new InvalidDataException("Не заданы параметры Growth.");
        if (Contours is null) throw new InvalidDataException("Не заданы параметры Contours.");
        if (Grass is null) throw new InvalidDataException("Не заданы параметры Grass.");
        Growth.Validate(Width);
        Contours.Validate();
        Grass.Validate();
    }
}
