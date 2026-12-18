using F2P_P2W_Worms.Model.Contracts;
using F2P_P2W_Worms.Model.Terrain;

namespace F2P_P2W_Worms.View.Rendering;

// Готовые данные кадра без объектов WPF
public sealed record TerrainFrame(TerrainModel Terrain, ITerrainAppearanceReadOnly Map, byte[] Pixels, bool ShowDebugLayers, TimeSpan BufferDuration);

// Готовит цветовой буфер большой маски обычными массивами
public static class TerrainPixelBuffer
{
    private const uint LandColor = 0xFF79583D;
    private const uint GrassColor = 0xFF82AD50;
    private const uint SkeletonColor = 0xFF00A1B5;
    private const uint AnchorColor = 0xFF087FA3;
    private const uint OutlineColor = 0xFFFFFFFF;

    // Подготавливает изображение исходного результата генерации без разрушений
    public static byte[] Create(TerrainModel terrain, bool showDebugLayers = true, bool parallel = true)
    {
        ArgumentNullException.ThrowIfNull(terrain);
        var filled = terrain.FilledMap ?? throw new ArgumentException("Не задана большая маска земли.", nameof(terrain));
        var contour = terrain.ContourMap ?? throw new ArgumentException("Не задана маска контуров.", nameof(terrain));
        return Create(terrain, new TerrainMap(filled, contour), showDebugLayers, parallel);
    }

    // Читает стабильную игровую маску и записывает строки BGRA независимо
    public static byte[] Create(TerrainModel terrain, ITerrainAppearanceReadOnly map, bool showDebugLayers = true, bool parallel = true)
    {
        ArgumentNullException.ThrowIfNull(terrain);
        ArgumentNullException.ThrowIfNull(map);
        var contour = terrain.ContourMap ?? throw new ArgumentException("Не задана маска контуров.", nameof(terrain));
        var filled = terrain.FilledMap ?? throw new ArgumentException("Не задана большая маска земли.", nameof(terrain));
        if (map.Width != filled.Width || map.Height != filled.Height)
            throw new ArgumentException("Размеры игровой карты не соответствуют результату генерации.", nameof(map));
        int width = map.Width, height = map.Height;
        int stride = checked(width * 4);
        var pixels = new byte[checked(stride * height)];
        var skeleton = new bool[terrain.Width, terrain.Height];
        var anchors = new bool[terrain.Width, terrain.Height];
        if (showDebugLayers)
        {
            foreach (var point in terrain.Anchors) skeleton[point.X, point.Y] = anchors[point.X, point.Y] = true;
            foreach (var edge in terrain.Edges)
                TerrainGenerator.RasterizeLine(skeleton, terrain.Anchors[edge.StartIndex], terrain.Anchors[edge.EndIndex]);
        }

        if (parallel) Parallel.For(0, height, WriteRow);
        else for (int y = 0; y < height; y++) WriteRow(y);
        return pixels;

        // Записывает только собственную строку и оставляет удалённую землю прозрачной
        void WriteRow(int y)
        {
            for (int x = 0; x < width; x++)
            {
                if (!map.IsSolid(x, y)) continue;
                uint color = map.IsGrass(x, y) ? GrassColor : LandColor;
                if (showDebugLayers)
                {
                    // Координаты клетки определяются по полному размеру маски контуров
                    int cellX = x * terrain.Width / contour.Width, cellY = y * terrain.Height / contour.Height;
                    if (skeleton[cellX, cellY]) color = SkeletonColor;
                    if (anchors[cellX, cellY]) color = AnchorColor;
                }
                if (showDebugLayers && contour.IsOutline(x, y)) color = OutlineColor;
                int index = y * stride + x * 4;
                pixels[index] = (byte)color;
                pixels[index + 1] = (byte)(color >> 8);
                pixels[index + 2] = (byte)(color >> 16);
                pixels[index + 3] = (byte)(color >> 24);
            }
        }
    }
}
