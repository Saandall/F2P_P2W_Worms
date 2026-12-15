using System.IO;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace F2P_P2W_Worms.Model.Terrain;

// Дополняет журнал генераций отдельными строками JSON
public static class TerrainGenerationLog
{
    private static readonly object sync = new();
    private static readonly JsonSerializerOptions options = new()
    {
        NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };
    public static string FilePath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "F2P_P2W_Worms", "Logs", "terrain.log");

    // Записывает ошибку чтения настроек или подготовки изображения
    public static void WriteFailure(Exception error, TimeSpan duration, string stage,
        TerrainSettings? settings = null, TerrainModel? terrain = null) =>
        RecordFailure(FilePath, settings, terrain?.Seed ?? settings?.Seed,
            settings?.Seed is not null ? "Seed" : settings?.PresetSelection ?? "Unknown",
            terrain?.PresetName, duration, stage, error);

    // Сохраняет исходную ошибку, если запись диагностики также завершилась сбоем
    internal static void RecordFailure(string path, TerrainSettings? settings, int? seed, string? mode,
        string? presetName, TimeSpan duration, string stage, Exception error)
    {
        try { Write(path, settings, seed, mode, presetName, duration, stage, error: error); }
        catch (Exception logError)
        {
            throw new AggregateException($"{error.Message}\nНе удалось записать диагностику: {logError.Message}", error, logError);
        }
    }

    // Записывает одну законченную запись под общей блокировкой рабочих потоков
    internal static void Write(string path, TerrainSettings? settings, int? seed, string? mode,
        string? presetName, TimeSpan duration, string stage, TerrainModel? terrain = null, Exception? error = null)
    {
        var entry = new
        {
            Timestamp = DateTimeOffset.Now,
            Seed = seed,
            Selection = mode,
            PresetName = presetName,
            SmallWidth = terrain?.Width ?? settings?.Width,
            SmallHeight = terrain?.Height ?? settings?.Height,
            FullWidth = terrain?.ContourMap?.Width,
            FullHeight = terrain?.ContourMap?.Height,
            FinalWidth = terrain?.FilledMap?.Width,
            FinalHeight = terrain?.FilledMap?.Height,
            Parameters = settings,
            DurationMilliseconds = duration.TotalMilliseconds,
            Stage = stage,
            Result = error is null ? "Success" : "Error",
            Error = error?.ToString()
        };
        try
        {
            string line = JsonSerializer.Serialize(entry, options) + Environment.NewLine;
            lock (sync)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
                File.AppendAllText(path, line, new UTF8Encoding(false));
            }
        }
        catch (Exception errorWriting) when (errorWriting is IOException or UnauthorizedAccessException)
        {
            throw new IOException($"Не удалось записать журнал \"{path}\" (Seed: {seed}, заготовка: {presetName}): {errorWriting.Message}", errorWriting);
        }
    }
}
