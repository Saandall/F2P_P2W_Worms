using System.IO;
using System.Diagnostics;
using System.Text.Json;
using F2P_P2W_Worms.Model.Contracts;
using F2P_P2W_Worms.Model.Game;
using F2P_P2W_Worms.Model.Terrain;
using F2P_P2W_Worms.View.Rendering;
using R3;

namespace F2P_P2W_Worms.ViewModel;

// Загружает настройки и передаёт готовую карту представлению через R3
public sealed class TerrainViewModel : IDisposable
{
    private readonly CancellationTokenSource lifetime = new();
    private readonly SemaphoreSlim operations = new(1, 1);
    private GameSession? session;
    private bool terrainChanged;
    private bool disposed;

    public BindableReactiveProperty<TerrainFrame?> Frame { get; } = new(null);
    public ITerrainReadOnly? Terrain => disposed ? null : session?.Terrain;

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
                var (created, frame) = await CreateFrameAsync(token);
                if (!disposed)
                {
                    if (session is not null) session.EventOccurred -= OnGameEvent;
                    session = created;
                    session.EventOccurred += OnGameEvent;
                    Frame.Value = frame;
                }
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
                if (disposed || session is not { } current || Frame.Value is not { } frame) return;
                var updated = await Task.Run(() =>
                {
                    terrainChanged = false;
                    current.TryDestroyCircleForDebug(x, y, radius);
                    if (!terrainChanged) return null;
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

    // Отмечает изменение земли для подготовки следующего кадра
    private void OnGameEvent(GameEvent gameEvent)
    {
        if (gameEvent is TerrainChanged) terrainChanged = true;
    }

    // Загружает настройки и создаёт сессию и изображение в рабочем потоке
    private async Task<(GameSession Session, TerrainFrame Frame)> CreateFrameAsync(CancellationToken token)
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
            var created = GameSession.Create(settings);
            var terrain = created.Generation;
            var timer = Stopwatch.StartNew();
            try
            {
                byte[] pixels = TerrainPixelBuffer.Create(terrain, created.TerrainAppearance, created.ShowDebugLayers);
                timer.Stop();
                var frame = new TerrainFrame(terrain, created.TerrainAppearance, pixels, created.ShowDebugLayers, timer.Elapsed);
                return (created, frame);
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
        if (session is not null) session.EventOccurred -= OnGameEvent;
        session = null;
        Frame.Dispose();
        lifetime.Dispose();
    }
}
