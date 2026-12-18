using System.IO;
using System.Diagnostics;
using System.Text.Json;
using System.Windows.Input;
using F2P_P2W_Worms.Model.Contracts;
using F2P_P2W_Worms.Model.Game;
using F2P_P2W_Worms.Model.Terrain;
using F2P_P2W_Worms.Model.Weapons;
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
    private int moveDirection;
    private bool jumpRequested;
    private bool endTurnRequested;
    private readonly HashSet<Key> pressedKeys = [];
    private readonly HashSet<Key> ignoredKeys = [];
    private readonly List<(RayShotOccurred Shot, long Expires)> traces = [];
    private int? inputCharacterId;
    private bool attackRequested;
    private bool releaseRequested;
    private string? weaponRequested;
    private double aimSpeed = 60;
    internal Task TerrainRefresh { get; private set; } = Task.CompletedTask;

    public BindableReactiveProperty<TerrainFrame?> Frame { get; } = new(null);
    public BindableReactiveProperty<GameSnapshot?> Snapshot { get; } = new(null);
    public BindableReactiveProperty<IReadOnlyList<RayShotOccurred>> ShotTraces { get; } = new(Array.Empty<RayShotOccurred>());
    public BindableReactiveProperty<bool> IsGenerating { get; } = new(false);
    public BindableReactiveProperty<bool> IsResultVisible { get; } = new(false);
    public BindableReactiveProperty<string> ResultText { get; } = new("");
    public ITerrainReadOnly? Terrain => disposed ? null : session?.Terrain;

    // Читает конфигурацию и вычисляет карту вне потока интерфейса
    public async Task GenerateAsync()
    {
        if (disposed || IsGenerating.Value) return;
        IsGenerating.Value = true;
        SuppressInput();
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
                    SuppressInput();
                    traces.Clear();
                    ShotTraces.Value = Array.Empty<RayShotOccurred>();
                    Frame.Value = frame;
                    terrainChanged = false;
                    PublishSnapshot();
                    inputCharacterId = Snapshot.Value!.ActiveCharacterId;
                }
            }
            finally { operations.Release(); }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        finally { if (!disposed) IsGenerating.Value = false; }
    }

    // Публикует состояние и текст результата из окончательного снимка модели
    private void PublishSnapshot()
    {
        var snapshot = session!.GetSnapshot();
        Snapshot.Value = snapshot;
        ResultText.Value = snapshot.Outcome switch
        {
            MatchOutcome.Victory => snapshot.WinnerPlayerId == 0 ? "Победа красной команды." : "Победа синей команды.",
            MatchOutcome.Draw => "Ничья.",
            _ => ""
        };
        IsResultVisible.Value = snapshot.Phase == MatchPhase.Finished;
    }

    // Сохраняет направление удерживаемых клавиш для следующего физического тика
    internal void SetMoveDirectionForDebug(int direction) => moveDirection = direction;

    // Передаёт отдельное нажатие прыжка без повторения при удержании
    internal void JumpForDebug() => jumpRequested = true;

    // Передаёт одиночный запрос отладочного завершения хода
    internal void EndTurnForDebug() => endTurnRequested = true;

    // Обрабатывает состояния клавиш и одиночные команды без зависимости от автоповтора
    internal bool HandleKeyForDebug(Key key, bool down, bool repeat)
    {
        if (key is not (Key.A or Key.D or Key.Left or Key.Right or Key.Up or Key.Down or Key.W or Key.S or Key.LeftShift or Key.RightShift or
            Key.Space or Key.D1 or Key.NumPad1 or Key.D2 or Key.NumPad2 or Key.D3 or Key.NumPad3 or Key.Escape or Key.N)) return false;
        if (ignoredKeys.Contains(key))
        {
            if (!down) ignoredKeys.Remove(key);
            return true;
        }
        if (IsGenerating.Value || Snapshot.Value?.Phase == MatchPhase.Finished)
        {
            if (down) ignoredKeys.Add(key);
            else ignoredKeys.Remove(key);
            return true;
        }
        bool first = down ? pressedKeys.Add(key) : pressedKeys.Remove(key);
        bool left = pressedKeys.Contains(Key.A) || pressedKeys.Contains(Key.Left);
        bool right = pressedKeys.Contains(Key.D) || pressedKeys.Contains(Key.Right);
        moveDirection = (right ? 1 : 0) - (left ? 1 : 0);
        if (first && !repeat)
        {
            if (down && key is Key.LeftShift or Key.RightShift) jumpRequested = true;
            if (down && key == Key.N) endTurnRequested = true;
            if (key == Key.Space) { if (down) attackRequested = true; else releaseRequested = true; }
            if (down && key is Key.D1 or Key.NumPad1) weaponRequested = "pistol";
            if (down && key is Key.D2 or Key.NumPad2) weaponRequested = "bazooka";
            if (down && key is Key.D3 or Key.NumPad3) weaponRequested = "grenade";
            if (down && key == Key.Escape) weaponRequested = "";
        }
        // Выбор оружия и атака обрабатываются при нажатии, прицел изменяется на тиках
        if (key is Key.Space or Key.D1 or Key.NumPad1 or Key.D2 or Key.NumPad2 or Key.D3 or Key.NumPad3 or Key.Escape) UpdateForDebug(0);
        return true;
    }

    // Блокирует прежние удерживаемые клавиши до их отпускания при смене персонажа
    internal void SynchronizeInputForDebug()
    {
        int? current = Snapshot.Value?.ActiveCharacterId;
        if (current == inputCharacterId) return;
        inputCharacterId = current;
        SuppressInput();
    }

    // Сохраняет блокировку удержанных клавиш и очищает команды предыдущего хода
    private void SuppressInput()
    {
        ignoredKeys.UnionWith(pressedKeys);
        pressedKeys.Clear();
        ClearCommands();
    }

    // Сбрасывает удерживаемые команды при потере фокуса
    internal void ResetInputForDebug()
    {
        SuppressInput();
    }

    // Сбрасывает числовой ввод и одиночные запросы
    private void ClearCommands()
    {
        moveDirection = 0;
        jumpRequested = false;
        endTurnRequested = false;
        attackRequested = false;
        releaseRequested = false;
        weaponRequested = null;
    }

    // Последовательно обновляет физику и публикует снимок без пересоздания земли
    internal void UpdateForDebug(double elapsedSeconds)
    {
        if (disposed || IsGenerating.Value) return;
        UpdateTraces();
        if (!operations.Wait(0)) return;
        try
        {
            if (session is null || session.GetSnapshot().Phase == MatchPhase.Finished) return;
            if (endTurnRequested)
            {
                endTurnRequested = false;
                session.TryEndTurn();
            }
            session.TrySetMoveDirection(moveDirection);
            if (weaponRequested is { } weapon)
            {
                weaponRequested = null;
                session.TrySelectWeapon(weapon);
            }
            int aimDirection = (pressedKeys.Contains(Key.Up) || pressedKeys.Contains(Key.W) ? 1 : 0)
                - (pressedKeys.Contains(Key.Down) || pressedKeys.Contains(Key.S) ? 1 : 0);
            if (aimDirection != 0 && double.IsFinite(elapsedSeconds) && elapsedSeconds > 0 &&
                session.GetSnapshot() is { } current && current.Characters.FirstOrDefault(c => c.Id == current.ActiveCharacterId) is { } body)
            {
                double elevation = Math.Atan2(-Math.Sin(body.AimAngleRadians), Math.Abs(Math.Cos(body.AimAngleRadians)));
                elevation = Math.Clamp(elevation + aimDirection * aimSpeed * (Math.Min(elapsedSeconds, .25) * Math.PI / 180), -Math.PI / 2, Math.PI / 2);
                session.TrySetAim((float)Math.Atan2(-Math.Sin(elevation), (body.FacingRight ? 1 : -1) * Math.Cos(elevation)));
            }
            if (jumpRequested)
            {
                jumpRequested = false;
                session.TryJump();
            }
            if (attackRequested)
            {
                attackRequested = false;
                session.TryAttackPressed();
            }
            if (releaseRequested) { releaseRequested = false; session.TryAttackReleased(); }
            session.Update(elapsedSeconds);
            PublishSnapshot();
        }
        finally { operations.Release(); }
        if (terrainChanged && !disposed && TerrainRefresh.IsCompleted)
        {
            TerrainRefresh = RefreshTerrainAsync();
            ObserveTerrainRefresh(TerrainRefresh);
        }
    }

    // Подготавливает изображение после игрового разрушения под общей блокировкой карты
    private async Task RefreshTerrainAsync()
    {
        var token = lifetime.Token;
        try
        {
            await operations.WaitAsync(token);
            try
            {
                if (disposed || !terrainChanged || Frame.Value is not { } frame) return;
                terrainChanged = false;
                var updated = await Task.Run(() =>
                {
                    var timer = Stopwatch.StartNew();
                    byte[] pixels = TerrainPixelBuffer.Create(frame.Terrain, frame.Map, frame.ShowDebugLayers);
                    return frame with { Pixels = pixels, BufferDuration = timer.Elapsed };
                }, token);
                if (!disposed) Frame.Value = updated;
            }
            finally { operations.Release(); }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
    }

    // Передаёт ошибку фонового обновления обработчику исключений интерфейса
    private static async void ObserveTerrainRefresh(Task refresh) => await refresh;

    // Завершает разрушение и подготовку буфера до публикации отладочного кадра
    internal async Task DestroyCircleForDebugAsync(int x, int y, int radius = 30)
    {
        if (disposed || IsGenerating.Value || session?.GetSnapshot().Phase == MatchPhase.Finished) return;
        var expected = session;
        var token = lifetime.Token;
        try
        {
            await operations.WaitAsync(token);
            try
            {
                if (disposed || IsGenerating.Value || !ReferenceEquals(expected, session) ||
                    session is not { } current || Frame.Value is not { } frame || current.GetSnapshot().Phase == MatchPhase.Finished) return;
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
                if (!disposed && updated is not null)
                {
                    Frame.Value = updated;
                    terrainChanged = false;
                }
            }
            finally { operations.Release(); }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
    }

    // Принимает события земли, передачи хода и временных трассеров
    private void OnGameEvent(GameEvent gameEvent)
    {
        if (gameEvent is TerrainChanged) terrainChanged = true;
        if (gameEvent is TurnChanged or MatchFinished) SuppressInput();
        if (gameEvent is RayShotOccurred shot)
        {
            traces.Add((shot, Stopwatch.GetTimestamp() + (long)(Stopwatch.Frequency * .1)));
            UpdateTraces();
        }
    }

    // Удаляет истёкшие трассеры по реальному времени без ожидания в UI-потоке
    private void UpdateTraces()
    {
        int removed = traces.RemoveAll(trace => trace.Expires <= Stopwatch.GetTimestamp());
        if (removed > 0 || traces.Count != ShotTraces.Value.Count)
            ShotTraces.Value = Array.AsReadOnly(traces.Select(trace => trace.Shot).ToArray());
    }

    // Загружает настройки и создаёт сессию и изображение в рабочем потоке
    private async Task<(GameSession Session, TerrainFrame Frame)> CreateFrameAsync(CancellationToken token)
    {
        TerrainSettings settings;
        GameSettings gameSettings;
        WeaponsSettings weaponsSettings;
        var loadTimer = Stopwatch.StartNew();
        try
        {
            string path = Path.Combine(AppContext.BaseDirectory, "terrain.settings.json");
            string json = await File.ReadAllTextAsync(path, token);
            settings = JsonSerializer.Deserialize<TerrainSettings>(json)
                ?? throw new InvalidDataException("Конфигурация карты пуста.");
            string gameJson = await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "game.settings.json"), token);
            gameSettings = JsonSerializer.Deserialize<GameSettings>(gameJson)
                ?? throw new InvalidDataException("Конфигурация игры пуста.");
            string weaponJson = await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "weapons.settings.json"), token);
            weaponsSettings = WeaponsSettings.FromJson(weaponJson);
            gameSettings.Validate();
            aimSpeed = gameSettings.Aiming.SpeedDegreesPerSecond;
        }
        catch (Exception error) when (error is not OperationCanceledException)
        {
            await Task.Run(() => TerrainGenerationLog.WriteFailure(error, loadTimer.Elapsed, "Configuration"));
            throw;
        }
        return await Task.Run(() =>
        {
            var created = GameSession.Create(settings, gameSettings, weaponsSettings);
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
        Snapshot.Dispose();
        traces.Clear();
        ShotTraces.Dispose();
        IsGenerating.Dispose();
        IsResultVisible.Dispose();
        ResultText.Dispose();
        lifetime.Dispose();
    }
}
