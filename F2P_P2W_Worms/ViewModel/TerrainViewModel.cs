using System.IO;
using System.Diagnostics;
using System.Text.Json;
using F2P_P2W_Worms.Model.Contracts;
using F2P_P2W_Worms.Model.Terrain;
using F2P_P2W_Worms.View.Rendering;
using R3;

namespace F2P_P2W_Worms.ViewModel;

// Загружает настройки и передаёт готовую карту представлению через R3
public sealed class TerrainViewModel : IDisposable
{
    private readonly CancellationTokenSource lifetime = new();
    private readonly SemaphoreSlim operations = new(1, 1);
    private bool disposed;

    public BindableReactiveProperty<TerrainFrame?> Frame { get; } = new(null);
    public ITerrainReadOnly? Terrain => disposed ? null : Frame.Value?.Map;

    // Читает конфигурацию и вычисляет карту вне потока интерфейса
    public async Task GenerateAsync()
    {
        if (disposed) return;
        var token = lifetime.Token;
        try
        {
            await operations.WaitAsync(token);
            try
            {
                if (disposed) return;
                var result = await CreateFrameAsync(token);
                if (!disposed) Frame.Value = result;
            }
            finally { operations.Release(); }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
    }

    // Завершает разрушение и подготовку буфера до публикации отладочного кадра
    internal async Task DestroyCircleForDebugAsync(int x, int y, int radius = 30)
    {
        if (disposed) return;
        var token = lifetime.Token;
        try
        {
            await operations.WaitAsync(token);
            try
            {
                if (disposed || Frame.Value is not { } frame) return;
                var updated = await Task.Run(() =>
                {
                    if (frame.Map.DestroyCircle(x, y, radius) is null) return null;
                    var timer = Stopwatch.StartNew();
                    byte[] pixels = TerrainPixelBuffer.Create(frame.Terrain, frame.Map, frame.ShowDebugLayers);
                    timer.Stop();
                    return frame with { Pixels = pixels, BufferDuration = timer.Elapsed };
                }, token);
                if (!disposed && updated is not null) Frame.Value = updated;
            }
            finally { operations.Release(); }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
    }

    // Загружает настройки и создаёт игровую карту и изображение в рабочем потоке
    private async Task<TerrainFrame> CreateFrameAsync(CancellationToken token)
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
        return await Task.Run(() =>
        {
            var terrain = new TerrainGenerator().Generate(settings);
            var timer = Stopwatch.StartNew();
            try
            {
                var map = new TerrainMap(terrain.FilledMap!, terrain.ContourMap!, settings.Grass);
                timer.Restart();
                byte[] pixels = TerrainPixelBuffer.Create(terrain, map, settings.ShowDebugLayers);
                timer.Stop();
                return new TerrainFrame(terrain, map, pixels, settings.ShowDebugLayers, timer.Elapsed);
            }
            catch (Exception error)
            {
                TerrainGenerationLog.WriteFailure(error, timer.Elapsed, "ImageBuffer", settings, terrain);
                throw;
            }
        }, token);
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
