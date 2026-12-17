using System.Numerics;
using F2P_P2W_Worms.Model.Contracts;

namespace F2P_P2W_Worms.Model.Game;

// Управляет временем хода, фазами и ожиданием физического покоя мира
internal sealed class TurnController(GameState state, MatchSettings settings)
{
    private readonly Dictionary<int, Vector2> previousPositions = [];

    // Начинает очередной ход без изменения мира и накопленной стабильности
    internal void BeginTurn()
    {
        state.Phase = MatchPhase.TurnActive;
        state.TurnSecondsRemaining = settings.TurnDurationSeconds;
        state.EndTurnRequested = false;
        state.HasAttackedThisTurn = false;
        state.IsShotCharging = false;
        state.ChargeElapsed = 0;
        state.ShotCharge01 = 0;
        state.MoveDirection = 0;
    }

    // Останавливает цикл пустых ходов без объявления результата матча
    internal void StopEmptyWorld()
    {
        state.Phase = MatchPhase.ResolvingEffects;
        state.TurnSecondsRemaining = 0;
        state.EndTurnRequested = false;
        state.MoveDirection = 0;
    }

    // Сбрасывает прежнюю стабильность при новом игровом воздействии
    internal void NotifyWorldChanged()
    {
        state.StableDuration = 0;
        state.WorldChanged = true;
    }

    // Запоминает положения до физики и передаёт внешние изменения текущему шагу
    internal void BeginStep()
    {
        previousPositions.Clear();
        foreach (var character in state.Characters)
            if (character.IsAlive) previousPositions[character.Id] = character.Position;
        state.WorldChanged = false;
    }

    // Возвращает доступную часть активного времени без продвижения счётчика
    internal double ActiveTime(double dt) => state.Phase == MatchPhase.TurnActive && !state.EndTurnRequested && state.ActiveCharacter is not null
        ? Math.Min(dt, state.TurnSecondsRemaining) : 0;

    // Уменьшает таймер только на обработанную часть активного хода
    internal void UpdateTurn(double seconds)
    {
        if (state.Phase == MatchPhase.TurnActive && !state.EndTurnRequested)
        {
            state.TurnSecondsRemaining = Math.Max(0, state.TurnSecondsRemaining - seconds);
            if (state.TurnSecondsRemaining < 1e-12) state.TurnSecondsRemaining = 0;
        }
    }

    // Фиксирует единый запрос окончания активной части без повторного запуска
    internal bool RequestEndTurn()
    {
        if (state.EndTurnRequested || state.ActiveCharacterId is null) return false;
        state.EndTurnRequested = true;
        state.MoveDirection = 0;
        state.Phase = state.Projectiles.Count > 0 ? MatchPhase.ProjectileFlying : MatchPhase.ResolvingEffects;
        return true;
    }

    // Проверяет покой по данным физики без дополнительной оценки формы опоры
    internal bool IsWorldSettled(ITerrainReadOnly terrain)
    {
        if (state.Projectiles.Count > 0 || state.IsShotCharging || state.WorldChanged) return false;
        foreach (var character in state.Characters)
        {
            if (!character.IsAlive) continue;
            if (!character.IsGrounded || character.Velocity != Vector2.Zero || character.JumpHorizontalVelocity != 0 ||
                character.FallStartY is not null || !CharacterPhysics.HasSupport(terrain, character.Position, character.Size)) return false;
            // Допуск значительно меньше пикселя и учитывает дробные вычисления координат
            if (previousPositions.TryGetValue(character.Id, out var previous) && Vector2.DistanceSquared(previous, character.Position) > .0001f * .0001f)
                return false;
        }
        return true;
    }

    // Обновляет непрерывную стабильность и разрешает одну передачу после всех последствий
    internal bool UpdateResolution(double dt, ITerrainReadOnly terrain)
    {
        if (state.EndTurnRequested)
            state.Phase = state.Projectiles.Count > 0 ? MatchPhase.ProjectileFlying : MatchPhase.ResolvingEffects;
        bool settled = IsWorldSettled(terrain);
        state.StableDuration = settled ? Math.Min(settings.SettleDurationSeconds, state.StableDuration + dt) : 0;
        return state.EndTurnRequested && settled && state.StableDuration + 1e-9 >= settings.SettleDurationSeconds;
    }
}
