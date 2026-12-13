using System.IO;
using System.Diagnostics;
using System.Text.Json;
using F2P_P2W_Worms.Model.Terrain;
using F2P_P2W_Worms.View.Rendering;
using R3;

namespace F2P_P2W_Worms.ViewModel;

// Загружает настройки и передаёт готовую карту представлению через R3
public sealed class TerrainViewModel : IDisposable
{
    private readonly CancellationTokenSource lifetime = new();
    private bool disposed;

    public BindableReactiveProperty<TerrainFrame?> Frame { get; } = new(null);

    // Читает конфигурацию и вычисляет карту вне потока интерфейса
    public async Task GenerateAsync()
    {
        var token = lifetime.Token;
        try
        {
            TerrainSettings settings;
            var loadTimer = Stopwatch.StartNew();
            try
            {
                string path = Path.Combine(AppContext.BaseDirectory, "terrain.settings.json");
                string json = await File.ReadAllTextAsync(path, token);
                settings = JsonSerializer.Deserialize<TerrainSettings>(json)
                    ?? throw new InvalidDataException("Конфигурация карты пуста.");
            }
            catch (Exception error) when (error is not OperationCanceledException)
            {
                await Task.Run(() => TerrainGenerationLog.WriteFailure(error, loadTimer.Elapsed, "Configuration"));
                throw;
            }
            var result = await Task.Run(() =>
            {
                var terrain = new TerrainGenerator().Generate(settings);
                var timer = Stopwatch.StartNew();
                try
                {
                    byte[] pixels = TerrainPixelBuffer.Create(terrain, settings.ShowDebugLayers);
                    timer.Stop();
                    return new TerrainFrame(terrain, pixels, settings.ShowDebugLayers, timer.Elapsed);
                }
                catch (Exception error)
                {
                    TerrainGenerationLog.WriteFailure(error, timer.Elapsed, "ImageBuffer", settings, terrain);
                    throw;
                }
            }, token);
            if (!disposed) Frame.Value = result;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
    }

    // Отменяет загрузку и освобождает реактивное свойство при закрытии окна
    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        lifetime.Cancel();
        Frame.Dispose();
        lifetime.Dispose();
    }

}
