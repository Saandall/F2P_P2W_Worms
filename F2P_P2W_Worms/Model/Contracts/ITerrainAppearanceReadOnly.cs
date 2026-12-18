namespace F2P_P2W_Worms.Model.Contracts;

// Чтение материала поверхности и количества земли для отображения
public interface ITerrainAppearanceReadOnly : ITerrainReadOnly
{
    int SolidPixelCount { get; }

    // Проверяет сохранившуюся первоначальную траву
    bool IsGrass(int x, int y);
}
