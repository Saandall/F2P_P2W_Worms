using System.IO;
using System.Text;

namespace F2P_P2W_Worms.Model.Terrain;

// Хранит исходную малую маску заготовки без доступа к изменяемому массиву
public sealed class TerrainPreset
{
    private readonly bool[,] solid;
    public string Name { get; }
    public int Width => solid.GetLength(0);
    public int Height => solid.GetLength(1);
    public static string DirectoryPath => Path.Combine(AppContext.BaseDirectory, "Model", "Terrain", "Presets");

    // Сохраняет проверенную маску и имя её файла
    private TerrainPreset(string name, bool[,] solid)
    {
        Name = name;
        this.solid = solid;
    }

    // Проверяет исходную клетку, а за границами возвращает пустоту
    public bool IsSolid(int x, int y) =>
        x >= 0 && x < Width && y >= 0 && y < Height && solid[x, y];

    // Создаёт отдельный рабочий массив для одной генерации
    internal bool[,] CopyMask() => (bool[,])solid.Clone();

    // Читает строки UTF-8 и проверяет размеры, символы и пустую внешнюю рамку
    public static TerrainPreset Load(string path, int width, int height)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(width, 3);
        ArgumentOutOfRangeException.ThrowIfLessThan(height, 3);
        string name = Path.GetFileName(path);
        if (!File.Exists(path)) throw new FileNotFoundException($"Файл заготовки \"{name}\" не найден.", path);
        string[] lines;
        try { lines = File.ReadAllLines(path, new UTF8Encoding(false, true)); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or DecoderFallbackException)
        {
            throw new InvalidDataException($"Не удалось прочитать заготовку \"{name}\": {error.Message}", error);
        }
        if (lines.Length == 0) throw new InvalidDataException($"Заготовка \"{name}\" пуста.");
        if (lines.Length != height)
            throw new InvalidDataException($"Заготовка \"{name}\": высота {lines.Length}, ожидается {height}.");
        var mask = new bool[width, height];
        bool hasLand = false;
        for (int y = 0; y < height; y++)
        {
            if (lines[y].Length != width)
                throw new InvalidDataException($"Заготовка \"{name}\": строка {y + 1} имеет длину {lines[y].Length}, ожидается {width}.");
            for (int x = 0; x < width; x++)
            {
                char value = lines[y][x];
                if (value is not ('0' or '1'))
                    throw new InvalidDataException($"Заготовка \"{name}\": недопустимый символ в строке {y + 1}, столбце {x + 1}.");
                if (value == '0') continue;
                if (x == 0 || y == 0 || x == width - 1 || y == height - 1)
                    throw new InvalidDataException($"Заготовка \"{name}\": внешняя рамка должна быть пустой, строка {y + 1}, столбец {x + 1}.");
                mask[x, y] = hasLand = true;
            }
        }
        if (!hasLand) throw new InvalidDataException($"Заготовка \"{name}\" не содержит земли.");
        return new TerrainPreset(name, mask);
    }

    // Загружает все заготовки из каталога приложения
    public static IReadOnlyList<TerrainPreset> LoadAll(int width, int height) => LoadAll(DirectoryPath, width, height);

    // Сортирует имена до загрузки, сохраняя порядок выбора по Seed
    internal static IReadOnlyList<TerrainPreset> LoadAll(string directory, int width, int height)
    {
        if (!Directory.Exists(directory)) throw new DirectoryNotFoundException($"Каталог заготовок не найден: {directory}");
        string[] paths = Directory.GetFiles(directory)
            .Where(path => string.Equals(Path.GetExtension(path), ".txt", StringComparison.OrdinalIgnoreCase))
            .OrderBy(Path.GetFileName, StringComparer.Ordinal).ToArray();
        if (paths.Length == 0) throw new InvalidDataException($"В каталоге \"{directory}\" нет заготовок .txt.");
        return Array.AsReadOnly(paths.Select(path => Load(path, width, height)).ToArray());
    }
}
