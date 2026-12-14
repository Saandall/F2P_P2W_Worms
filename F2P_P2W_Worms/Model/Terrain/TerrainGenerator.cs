using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;

namespace F2P_P2W_Worms.Model.Terrain;

// Выбирает заготовку и генерирует малую сетку и итоговую маску земли
public sealed class TerrainGenerator
{
    private const int MaxSeedAttempts = 1024;

    // Загружает заготовки, определяет Seed и сохраняет результат в журнале
    public TerrainModel Generate(TerrainSettings settings) =>
        Generate(settings, TerrainPreset.DirectoryPath, CreateSeed, TerrainGenerationLog.FilePath);

    // Возвращает продолжение случайного потока после полной генерации карты
    internal TerrainModel Generate(TerrainSettings settings, out Random random) =>
        Generate(settings, TerrainPreset.DirectoryPath, CreateSeed, TerrainGenerationLog.FilePath, out random);

    // Подбирает Seed по первому выбору заготовки и продолжает тот же поток Random
    internal TerrainModel Generate(TerrainSettings settings, string presetDirectory, Func<int> seedSource, string logPath)
        => Generate(settings, presetDirectory, seedSource, logPath, out _);

    // Сохраняет тот же случайный поток для последующего размещения персонажей
    private TerrainModel Generate(TerrainSettings settings, string presetDirectory, Func<int> seedSource, string logPath, out Random continuedRandom)
    {
        ArgumentNullException.ThrowIfNull(settings);
        continuedRandom = null!;
        var timer = Stopwatch.StartNew();
        int? seed = settings.Seed;
        string? mode = seed.HasValue ? "Seed" : settings.PresetSelection;
        string? presetName = mode == "Fixed" ? settings.PresetName : null;
        TerrainModel result;
        try
        {
            settings.Validate();
            if (!seed.HasValue && mode is not ("Random" or "Fixed"))
                throw new InvalidDataException("PresetSelection должен иметь значение Random или Fixed.");
            var presets = TerrainPreset.LoadAll(presetDirectory, settings.Width, settings.Height);
            int fixedIndex = -1;
            if (mode == "Fixed")
            {
                presetName = settings.PresetName;
                if (string.IsNullOrWhiteSpace(presetName))
                    throw new InvalidDataException("Для режима Fixed требуется имя файла в PresetName.");
                for (int i = 0; i < presets.Count; i++)
                    if (string.Equals(presets[i].Name, presetName, StringComparison.Ordinal)) fixedIndex = i;
                if (fixedIndex < 0)
                    throw new FileNotFoundException($"Заготовка \"{presetName}\" не найдена в каталоге \"{presetDirectory}\".", presetName);
            }

            TerrainModel? generated = null;
            int attempts = mode == "Fixed" ? MaxSeedAttempts : 1;
            for (int attempt = 0; attempt < attempts; attempt++)
            {
                seed = settings.Seed ?? seedSource();
                var random = new Random(seed.Value);
                int presetIndex = random.Next(presets.Count);
                if (fixedIndex >= 0 && presetIndex != fixedIndex) continue;
                var preset = presets[presetIndex];
                presetName = preset.Name;
                generated = Generate(seed.Value, random, settings.Width, settings.Height,
                    settings.AnchorCount, settings.Growth, settings.Contours, preset);
                continuedRandom = random;
                break;
            }
            result = generated ?? throw new InvalidOperationException(
                $"Не удалось подобрать Seed для заготовки \"{presetName}\" за {MaxSeedAttempts} попыток.");
        }
        catch (Exception error)
        {
            timer.Stop();
            TerrainGenerationLog.RecordFailure(logPath, settings, seed, mode, presetName, timer.Elapsed, "Generation", error);
            throw;
        }
        timer.Stop();
        TerrainGenerationLog.Write(logPath, settings, seed, mode, presetName, timer.Elapsed, "Generation", terrain: result);
        return result;
    }

    // Получает независимый случайный кандидат Seed без изменения потока генерации
    private static int CreateSeed()
    {
        Span<byte> bytes = stackalloc byte[sizeof(int)];
        RandomNumberGenerator.Fill(bytes);
        return BitConverter.ToInt32(bytes);
    }

    // Создаёт карту по seed, без параметров роста возвращает только каркас
    public TerrainModel Generate(int seed, int width = 40, int height = 20, int anchorCount = 16,
        TerrainGrowthSettings? growth = null, TerrainContourSettings? contours = null) =>
        Generate(seed, new Random(seed), width, height, anchorCount, growth, contours, null);

    // Накладывает каркас и рост на рабочую копию начальной маски
    private static TerrainModel Generate(int seed, Random random, int width, int height, int anchorCount,
        TerrainGrowthSettings? growth, TerrainContourSettings? contours, TerrainPreset? preset)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(width, 3);
        ArgumentOutOfRangeException.ThrowIfLessThan(height, 3);
        int capacity = checked((width - 2) * (height - 2));
        if (anchorCount < 1 || anchorCount > capacity)
            throw new ArgumentOutOfRangeException(nameof(anchorCount));
        growth?.Validate(width);
        contours?.Validate();

        var anchors = new List<GridPoint>(anchorCount);
        // Две нижние опоры и случайные точки задают начальный каркас
        var fixedPoints = new[]
        {
            new GridPoint(Math.Clamp(width / 4, 1, width - 2), Math.Clamp(height * 2 / 3, 1, height - 2)),
            new GridPoint(Math.Clamp(width * 3 / 4, 1, width - 2), Math.Clamp(height * 2 / 3, 1, height - 2))
        };
        foreach (var point in fixedPoints)
            if (anchors.Count < anchorCount && !anchors.Contains(point)) anchors.Add(point);

        var available = new List<GridPoint>(capacity - anchors.Count);
        for (int y = 1; y < height - 1; y++)
            for (int x = 1; x < width - 1; x++)
            {
                var point = new GridPoint(x, y);
                if (!anchors.Contains(point)) available.Add(point);
            }
        // Выбор без возвращения, без повторных попыток при почти полной сетке
        while (anchors.Count < anchorCount)
        {
            int index = random.Next(available.Count);
            anchors.Add(available[index]);
            available[index] = available[^1];
            available.RemoveAt(available.Count - 1);
        }

        GridPoint[] points = anchors.ToArray();
        TerrainEdge[] edges = BuildMinimumSpanningTree(points);
        var mask = preset?.CopyMask() ?? new bool[width, height];
        foreach (var point in points) mask[point.X, point.Y] = true;
        foreach (var edge in edges) RasterizeLine(mask, points[edge.StartIndex], points[edge.EndIndex]);
        if (growth is not null) TerrainGrowth.Apply(mask, growth, random);
        var contourMap = contours is null ? null : TerrainContourBuilder.Build(mask, contours, random);
        // Заливка использует замкнутые контуры до удаления нижней полосы
        var filledMap = contourMap is null ? null : TerrainFill.Fill(contourMap).CropBottom(contours!.UpscaleFactor);
        return new TerrainModel(seed, mask, points, edges, contourMap, filledMap, preset?.Name);
    }

    // Строит минимальное остовное дерево Прима по расстояниям между опорами
    public static TerrainEdge[] BuildMinimumSpanningTree(IReadOnlyList<GridPoint> points)
    {
        ArgumentNullException.ThrowIfNull(points);
        if (points.Distinct().Count() != points.Count)
            throw new ArgumentException("Опорные точки должны быть уникальными.", nameof(points));
        if (points.Count < 2) return [];
        int count = points.Count;
        var visited = new bool[count];
        var distances = Enumerable.Repeat(double.PositiveInfinity, count).ToArray();
        var parents = new int[count];
        var edges = new List<TerrainEdge>(count - 1);
        distances[0] = 0;
        for (int step = 0; step < count; step++)
        {
            int current = -1;
            for (int i = 0; i < count; i++)
                if (!visited[i] && (current < 0 || distances[i] < distances[current])) current = i;
            visited[current] = true;
            if (current != 0) edges.Add(new TerrainEdge(parents[current], current));
            for (int i = 0; i < count; i++)
            {
                double dx = (double)points[current].X - points[i].X;
                double dy = (double)points[current].Y - points[i].Y;
                double squaredDistance = dx * dx + dy * dy;
                // Квадрат расстояния сохраняет порядок евклидовых весов
                // При равных весах сохраняет первого родителя и выбирает вершины по индексу
                if (!visited[i] && squaredDistance < distances[i])
                {
                    distances[i] = squaredDistance;
                    parents[i] = current;
                }
            }
        }
        return edges.ToArray();
    }

    // Рисует одноклеточную линию Брезенхема с обоими концами во всех направлениях
    public static void RasterizeLine(bool[,] mask, GridPoint start, GridPoint end)
    {
        ArgumentNullException.ThrowIfNull(mask);
        ValidateEndpoint(start, mask);
        ValidateEndpoint(end, mask);
        // Одинаковое разрешение ничьих при перестановке концов отрезка
        if (start.X > end.X || (start.X == end.X && start.Y > end.Y)) (start, end) = (end, start);
        int x = start.X, y = start.Y;
        long dx = Math.Abs((long)end.X - x), dy = -Math.Abs((long)end.Y - y);
        int sx = x < end.X ? 1 : -1, sy = y < end.Y ? 1 : -1;
        long error = dx + dy;
        while (true)
        {
            mask[x, y] = true;
            if (x == end.X && y == end.Y) break;
            long twiceError = 2 * error;
            if (twiceError >= dy) { error += dy; x += sx; }
            if (twiceError <= dx) { error += dx; y += sy; }
        }
    }

    // Проверяет, что конец отрезка находится внутри маски
    private static void ValidateEndpoint(GridPoint point, bool[,] mask)
    {
        if (point.X < 0 || point.X >= mask.GetLength(0) || point.Y < 0 || point.Y >= mask.GetLength(1))
            throw new ArgumentOutOfRangeException(nameof(point), "Конец линии находится вне сетки.");
    }
}
