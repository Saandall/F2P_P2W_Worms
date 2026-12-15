namespace F2P_P2W_Worms.Model.Terrain;

// Описывает толщину травы и допустимый наклон верхней поверхности
public sealed class TerrainGrassSettings
{
    public int Thickness { get; init; } = 3;
    public double MaxSlopeDegrees { get; init; } = 70;

    // Проверяет неотрицательную толщину и угол от 0 включительно до 90 исключительно
    internal void Validate()
    {
        ArgumentOutOfRangeException.ThrowIfNegative(Thickness);
        if (!double.IsFinite(MaxSlopeDegrees) || MaxSlopeDegrees < 0 || MaxSlopeDegrees >= 90)
            throw new ArgumentOutOfRangeException(nameof(MaxSlopeDegrees));
    }
}
