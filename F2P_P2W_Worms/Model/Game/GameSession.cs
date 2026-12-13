using System.Diagnostics;
using F2P_P2W_Worms.Model.Contracts;
using F2P_P2W_Worms.Model.Terrain;

namespace F2P_P2W_Worms.Model.Game;

// Владеет игровой землёй и принимает команды управления миром
public sealed class GameSession
{
    private readonly GameState state = new();
    private readonly TerrainMap terrain;

    public ITerrainReadOnly Terrain => terrain;
    public ITerrainAppearanceReadOnly TerrainAppearance => terrain;
    public TerrainModel Generation { get; }
    public int Seed => Generation.Seed;
    public string? PresetName => Generation.PresetName;
    public bool ShowDebugLayers { get; }

    public event Action<GameEvent>? EventOccurred;

    // Сохраняет результат генерации и создаёт независимую физическую маску
    private GameSession(TerrainModel generation, TerrainSettings settings)
    {
        Generation = generation;
        ShowDebugLayers = settings.ShowDebugLayers;
        terrain = new TerrainMap(generation.FilledMap!, generation.ContourMap!, settings.Grass);
    }

    // Создаёт новую сессию из типизированных настроек с заготовками и журналом
    public static GameSession Create(TerrainSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var generation = new TerrainGenerator().Generate(settings);
        var timer = Stopwatch.StartNew();
        try { return new GameSession(generation, settings); }
        catch (Exception error)
        {
            TerrainGenerationLog.WriteFailure(error, timer.Elapsed, "TerrainMap", settings, generation);
            throw;
        }
    }

    // Возвращает снимок состояния без продвижения симуляции
    public GameSnapshot GetSnapshot() => state.GetSnapshot();

    // Устанавливает направление движения активного персонажа
    public ActionResult TrySetMoveDirection(int direction) =>
        ActionResult.Reject(direction is < -1 or > 1 ? ActionError.InvalidArgument : ActionError.MatchNotRunning);

    // Выполняет прыжок активного персонажа
    public ActionResult TryJump() => ActionResult.Reject(ActionError.MatchNotRunning);

    // Устанавливает угол прицела активного персонажа в радианах
    public ActionResult TrySetAim(float angleRadians) =>
        ActionResult.Reject(float.IsFinite(angleRadians) ? ActionError.MatchNotRunning : ActionError.InvalidArgument);

    // Выбирает оружие по его идентификатору
    public ActionResult TrySelectWeapon(string weaponId) =>
        ActionResult.Reject(string.IsNullOrWhiteSpace(weaponId) ? ActionError.InvalidArgument : ActionError.MatchNotRunning);

    // Использует предмет по его идентификатору
    public ActionResult TryUseItem(int itemId) =>
        ActionResult.Reject(itemId < 0 ? ActionError.InvalidArgument : ActionError.MatchNotRunning);

    // Обрабатывает нажатие кнопки атаки
    public ActionResult TryAttackPressed() => ActionResult.Reject(ActionError.MatchNotRunning);

    // Обрабатывает отпускание кнопки атаки
    public ActionResult TryAttackReleased() => ActionResult.Reject(ActionError.MatchNotRunning);

    // Обновляет игровое состояние за указанный интервал времени
    public void Update(double deltaTimeSeconds) { }

    // Удаляет круг земли и сообщает область фактических изменений
    public ActionResult TryDestroyCircleForDebug(int centerX, int centerY, int radius = 30)
    {
        if (radius < 0) return ActionResult.Reject(ActionError.InvalidArgument);
        if (terrain.DestroyCircle(centerX, centerY, radius) is { } area)
            EventOccurred?.Invoke(new TerrainChanged(area));
        return ActionResult.Ok();
    }
}
