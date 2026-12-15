using F2P_P2W_Worms.Model.Contracts;

namespace F2P_P2W_Worms.Model.Terrain;

// Хранит изменяемую физическую землю и сохранившуюся первоначальную траву
public sealed class TerrainMap : ITerrainAppearanceReadOnly
{
    private const int NormalRadius = 5;
    private readonly bool[,] solid;
    private readonly bool[,] grass;
    public int Width => solid.GetLength(0);
    public int Height => solid.GetLength(1);
    public int SolidPixelCount { get; private set; }

    // Копирует итоговую маску и выделяет траву по исходным растровым контурам
    public TerrainMap(TerrainFillResult filled, TerrainContourMap contours, TerrainGrassSettings? settings = null)
    {
        ArgumentNullException.ThrowIfNull(filled);
        ArgumentNullException.ThrowIfNull(contours);
        settings ??= new TerrainGrassSettings();
        settings.Validate();
        if (filled.Width != contours.Width || filled.Height > contours.Height)
            throw new ArgumentException("Размеры земли не соответствуют исходной маске контуров.", nameof(contours));
        solid = new bool[filled.Width, filled.Height];
        grass = new bool[filled.Width, filled.Height];
        for (int y = 0; y < Height; y++)
            for (int x = 0; x < Width; x++)
                if (filled.IsSolid(x, y))
                {
                    solid[x, y] = true;
                    SolidPixelCount++;
                }
        if (settings.Thickness > 0) CreateGrass(contours, settings);
    }

    // Проверяет физическую клетку, а за границами возвращает пустоту
    public bool IsSolid(int x, int y) =>
        x >= 0 && x < Width && y >= 0 && y < Height && solid[x, y];

    // Проверяет сохранившуюся траву без привязки к цвету изображения
    public bool IsGrass(int x, int y) =>
        x >= 0 && x < Width && y >= 0 && y < Height && grass[x, y];

    // Удаляет землю внутри окружности и возвращает границы фактических изменений
    internal TerrainRect? DestroyCircle(int centerX, int centerY, int radius)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(radius);
        // Вычисления в long сохраняют границы и квадраты расстояний без переполнения
        int left = (int)Math.Max(0, (long)centerX - radius);
        int right = (int)Math.Min(Width - 1, (long)centerX + radius);
        int top = (int)Math.Max(0, (long)centerY - radius);
        int bottom = (int)Math.Min(Height - 1, (long)centerY + radius);
        if (left > right || top > bottom) return null;
        long squaredRadius = (long)radius * radius;
        int minX = Width, minY = Height, maxX = -1, maxY = -1;
        for (int y = top; y <= bottom; y++)
        {
            long dy = (long)y - centerY;
            for (int x = left; x <= right; x++)
            {
                long dx = (long)x - centerX;
                if (!solid[x, y] || dx * dx + dy * dy > squaredRadius) continue;
                solid[x, y] = grass[x, y] = false;
                SolidPixelCount--;
                minX = Math.Min(minX, x);
                minY = Math.Min(minY, y);
                maxX = Math.Max(maxX, x);
                maxY = Math.Max(maxY, y);
            }
        }
        return maxX < 0 ? null : new TerrainRect(minX, minY, maxX - minX + 1, maxY - minY + 1);
    }

    // Расширяет подходящие верхние поверхности внутрь исходной земли
    private void CreateGrass(TerrainContourMap contours, TerrainGrassSettings settings)
    {
        int radius = settings.Thickness - 1;
        long squaredRadius = (long)radius * radius;
        double minUpward = Math.Cos(settings.MaxSlopeDegrees * Math.PI / 180);
        int grassPixels = 0;
        // Линия нижнего среза не добавляется к источникам травы
        int sourceHeight = (int)Math.Min(contours.Height, (long)Height + radius);
        for (int y = 0; y < sourceHeight; y++)
            for (int x = 0; x < contours.Width; x++)
            {
                if (!contours.IsOutline(x, y) || !IsUpperSurface(x, y, minUpward)) continue;
                int left = (int)Math.Max(0, (long)x - radius);
                int right = (int)Math.Min(Width - 1, (long)x + radius);
                int top = (int)Math.Max(0, (long)y - radius);
                int bottom = (int)Math.Min(Height - 1, (long)y + radius);
                for (int py = top; py <= bottom; py++)
                    for (int px = left; px <= right; px++)
                    {
                        long dx = (long)px - x, dy = (long)py - y;
                        if (!solid[px, py] || grass[px, py] || dx * dx + dy * dy > squaredRadius) continue;
                        grass[px, py] = true;
                        if (++grassPixels == SolidPixelCount) return;
                    }
            }
    }

    // Оценивает внешнюю нормаль по взвешенной круглой окрестности физической маски
    private bool IsUpperSurface(int x, int y, double minUpward)
    {
        double normalX = 0, normalY = 0;
        for (int dy = -NormalRadius; dy <= NormalRadius; dy++)
            for (int dx = -NormalRadius; dx <= NormalRadius; dx++)
            {
                int distance = dx * dx + dy * dy;
                if (distance > NormalRadius * NormalRadius) continue;
                long px = (long)x + dx, py = (long)y + dy;
                if (px < 0 || px >= Width || py < 0 || py >= Height || !solid[(int)px, (int)py]) continue;
                // Вес плавно убывает к краю, сглаживая пиксельные ступеньки
                int weight = NormalRadius * NormalRadius + 1 - distance;
                normalX -= dx * weight;
                normalY -= dy * weight;
            }
        double length = Math.Sqrt(normalX * normalX + normalY * normalY);
        return length > 0 && normalY / length <= -minUpward + 1e-12;
    }
}
