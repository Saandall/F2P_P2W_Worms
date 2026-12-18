using System.Diagnostics;
using System.Numerics;
using F2P_P2W_Worms.Model.Contracts;
using F2P_P2W_Worms.Model.Entities;
using F2P_P2W_Worms.Model.Terrain;
using F2P_P2W_Worms.Model.Weapons;

namespace F2P_P2W_Worms.Model.Game;

// Владеет игровой землёй и принимает команды управления миром
public sealed class GameSession
{
    private readonly GameState state;
    private readonly TerrainMap terrain;
    private readonly GameSettings settings;
    private readonly Dictionary<string, WeaponDefinition> weapons;
    private readonly TurnController turns;
    private double accumulatedTime;
    private readonly Action<Character, double> landingHandler;
    private const double MaxUpdateDuration = 0.25;

    public ITerrainReadOnly Terrain => terrain;
    public ITerrainAppearanceReadOnly TerrainAppearance => terrain;
    public TerrainModel Generation { get; }
    public int Seed => Generation.Seed;
    public string? PresetName => Generation.PresetName;
    public bool ShowDebugLayers { get; }

    public event Action<GameEvent>? EventOccurred;
    private ActionError? ControlError => state.Phase != MatchPhase.TurnActive || state.EndTurnRequested ? ActionError.InvalidPhase : null;

    // Сохраняет результат генерации и создаёт независимую физическую маску
    private GameSession(TerrainModel generation, TerrainSettings terrainSettings, GameSettings gameSettings,
        Dictionary<string, WeaponDefinition> weapons, Random random)
    {
        Generation = generation;
        settings = gameSettings;
        this.weapons = weapons;
        landingHandler = ApplyFallDamage;
        ShowDebugLayers = terrainSettings.ShowDebugLayers;
        terrain = new TerrainMap(generation.FilledMap!, generation.ContourMap!, terrainSettings.Grass);
        state = new GameState(CharacterSpawner.Spawn(terrain, settings, random));
        turns = new TurnController(state, settings.Match);
        turns.BeginTurn();
        EventOccurred?.Invoke(new TurnChanged(state.ActiveCharacter!.PlayerId));
    }

    // Создаёт новую сессию из типизированных настроек с заготовками и журналом
    public static GameSession Create(TerrainSettings settings) => Create(settings, new GameSettings());

    // Создаёт карту и полный состав персонажей по типизированным настройкам
    public static GameSession Create(TerrainSettings terrainSettings, GameSettings gameSettings) =>
        Create(terrainSettings, gameSettings, new WeaponsSettings());

    // Создаёт мир с независимым каталогом типизированных настроек оружия
    public static GameSession Create(TerrainSettings terrainSettings, GameSettings gameSettings, WeaponsSettings weaponsSettings)
    {
        ArgumentNullException.ThrowIfNull(terrainSettings);
        ArgumentNullException.ThrowIfNull(gameSettings);
        ArgumentNullException.ThrowIfNull(weaponsSettings);
        gameSettings.Validate();
        var catalog = weaponsSettings.CreateCatalog();
        var generation = new TerrainGenerator().Generate(terrainSettings, out var random);
        var timer = Stopwatch.StartNew();
        try { return new GameSession(generation, terrainSettings, gameSettings, catalog, random); }
        catch (Exception error)
        {
            TerrainGenerationLog.WriteFailure(error, timer.Elapsed, "Session", terrainSettings, generation);
            throw;
        }
    }

    // Возвращает снимок состояния без продвижения симуляции
    public GameSnapshot GetSnapshot() => state.GetSnapshot();

    // Устанавливает направление движения активного персонажа
    public ActionResult TrySetMoveDirection(int direction)
    {
        if (state.Phase == MatchPhase.Finished) return ActionResult.Reject(ActionError.MatchNotRunning);
        if (direction is < -1 or > 1) return ActionResult.Reject(ActionError.InvalidArgument);
        var character = state.ActiveCharacter;
        if (character is null) return ActionResult.Reject(ActionError.CharacterUnavailable);
        if (ControlError is { } busy) return ActionResult.Reject(busy);
        if (character.Velocity.Y < 0 || !CharacterPhysics.HasSupport(terrain, character.Position, character.Size))
            return ActionResult.Reject(ActionError.InvalidPhase);
        state.MoveDirection = direction;
        var oldVelocity = character.Velocity;
        character.Velocity = new(direction * settings.Character.MoveSpeed + character.ImpulseVelocityX, character.Velocity.Y);
        if (character.Velocity != oldVelocity) turns.NotifyWorldChanged();
        if (direction != 0 && character.FacingRight != (direction > 0))
        {
            character.FacingRight = direction > 0;
            character.AimAngleRadians = MathF.Atan2(MathF.Sin(character.AimAngleRadians), -MathF.Cos(character.AimAngleRadians));
        }
        return ActionResult.Ok();
    }

    // Выполняет прыжок активного персонажа
    public ActionResult TryJump()
    {
        if (state.Phase == MatchPhase.Finished) return ActionResult.Reject(ActionError.MatchNotRunning);
        var character = state.ActiveCharacter;
        if (character is null) return ActionResult.Reject(ActionError.CharacterUnavailable);
        if (ControlError is { } busy) return ActionResult.Reject(busy);
        if (state.IsShotCharging) return ActionResult.Reject(ActionError.ChargingInProgress);
        if (character.Velocity.Y < 0 || !CharacterPhysics.HasSupport(terrain, character.Position, character.Size))
            return ActionResult.Reject(ActionError.InvalidPhase);
        state.MoveDirection = 0;
        character.JumpHorizontalVelocity = character.FacingRight ? settings.Character.JumpHorizontalSpeed : -settings.Character.JumpHorizontalSpeed;
        character.Velocity = new(character.JumpHorizontalVelocity + character.ImpulseVelocityX, character.Velocity.Y - settings.Character.JumpVerticalSpeed);
        character.IsGrounded = false;
        character.FallStartY = character.Position.Y;
        character.LastStepColumn = null;
        turns.NotifyWorldChanged();
        return ActionResult.Ok();
    }

    // Устанавливает угол прицела активного персонажа в радианах
    public ActionResult TrySetAim(float angleRadians)
    {
        if (state.Phase == MatchPhase.Finished) return ActionResult.Reject(ActionError.MatchNotRunning);
        if (!float.IsFinite(angleRadians)) return ActionResult.Reject(ActionError.InvalidArgument);
        if (state.ActiveCharacter is not { } character) return ActionResult.Reject(ActionError.CharacterUnavailable);
        if (ControlError is { } busy) return ActionResult.Reject(busy);
        float angle = (float)Math.IEEERemainder(angleRadians, Math.Tau);
        double x = Math.Cos(angle);
        if ((character.FacingRight ? x : -x) < -1e-7) return ActionResult.Reject(ActionError.InvalidArgument);
        character.AimAngleRadians = Math.Abs(x) < 1e-7 ? MathF.CopySign(MathF.PI / 2, angle) : angle;
        return ActionResult.Ok();
    }

    // Выбирает оружие по Id или убирает его при пустой строке
    public ActionResult TrySelectWeapon(string weaponId)
    {
        if (state.Phase == MatchPhase.Finished) return ActionResult.Reject(ActionError.MatchNotRunning);
        if (weaponId is null || (weaponId.Length > 0 && string.IsNullOrWhiteSpace(weaponId)))
            return ActionResult.Reject(ActionError.InvalidArgument);
        if (state.ActiveCharacter is null) return ActionResult.Reject(ActionError.CharacterUnavailable);
        if (ControlError is { } busy) return ActionResult.Reject(busy);
        if (state.IsShotCharging) return ActionResult.Reject(ActionError.ChargingInProgress);
        if (weaponId.Length > 0 && !weapons.ContainsKey(weaponId)) return ActionResult.Reject(ActionError.ItemUnavailable);
        state.SelectedWeaponId = weaponId;
        state.SelectedWeaponFireMode = weaponId.Length == 0 ? WeaponFireMode.StraightRaycast : weapons[weaponId].FireMode!.Value;
        return ActionResult.Ok();
    }

    // Использует предмет по его идентификатору
    public ActionResult TryUseItem(int itemId) =>
        ActionResult.Reject(state.Phase != MatchPhase.Finished && itemId < 0 ? ActionError.InvalidArgument : ActionError.MatchNotRunning);

    // Выполняет один мгновенный выстрел за ход и публикует его фактический отрезок
    public ActionResult TryAttackPressed()
    {
        if (state.Phase == MatchPhase.Finished) return ActionResult.Reject(ActionError.MatchNotRunning);
        if (state.ActiveCharacter is not { } character) return ActionResult.Reject(ActionError.CharacterUnavailable);
        if (ControlError is { } busy) return ActionResult.Reject(busy);
        if (state.IsShotCharging) return ActionResult.Reject(ActionError.ChargingInProgress);
        if (state.HasAttackedThisTurn) return ActionResult.Reject(ActionError.AlreadyAttacked);
        if (!weapons.TryGetValue(state.SelectedWeaponId, out var weapon)) return ActionResult.Reject(ActionError.ItemUnavailable);
        if (character.Velocity.Y < 0 || !CharacterPhysics.HasSupport(terrain, character.Position, character.Size))
            return ActionResult.Reject(ActionError.InvalidPhase);
        if (weapon.FireMode == WeaponFireMode.ChargedBallistic)
        {
            state.IsShotCharging = true;
            state.ChargeElapsed = 0;
            state.ShotCharge01 = 0;
            turns.NotifyWorldChanged();
            return ActionResult.Ok();
        }
        var hit = HitscanAttack.Execute(terrain, state.Characters, character, weapon);
        state.HasAttackedThisTurn = true;
        turns.NotifyWorldChanged();
        RequestEndTurn();
        if (hit.CharacterId is { } id) ApplyDamage(id, weapon.Damage);
        EventOccurred?.Invoke(new RayShotOccurred(character.Position + character.Size / 2, hit.End, weapon.Id));
        EventOccurred?.Invoke(new ShotFired(character.Id, weapon.Id, 1, null));
        return ActionResult.Ok();
    }

    // Обрабатывает отпускание кнопки атаки
    public ActionResult TryAttackReleased()
    {
        if (state.Phase == MatchPhase.Finished) return ActionResult.Reject(ActionError.MatchNotRunning);
        if (state.IsShotCharging) return ReleaseProjectile();
        return state.ActiveCharacter is null ? ActionResult.Reject(ActionError.CharacterUnavailable) : ActionResult.Ok();
    }

    // Сбрасывает накопленный заряд без расхода атаки
    private void CancelCharge()
    {
        state.IsShotCharging = false;
        state.ChargeElapsed = 0;
        state.ShotCharge01 = 0;
    }

    // Создаёт снаряд из центра стрелка и фиксирует фактическую силу выстрела
    private ActionResult ReleaseProjectile()
    {
        var character = state.ActiveCharacter;
        if (character is null)
        {
            CancelCharge();
            return ActionResult.Reject(ActionError.CharacterUnavailable);
        }
        var weapon = weapons[state.SelectedWeaponId];
        float power = state.ShotCharge01;
        float speed = (float)(weapon.MinSpeed!.Value + ((double)weapon.MaxSpeed!.Value - weapon.MinSpeed.Value) * power);
        double x = Math.Cos(character.AimAngleRadians), y = Math.Sin(character.AimAngleRadians);
        var direction = new Vector2((float)(Math.Abs(x) < 1e-7 ? 0 : x), (float)(Math.Abs(y) < 1e-7 ? 0 : y));
        state.Projectiles.Add(new Projectile(state.NextProjectileId++, character.Id, weapon, character.Position + character.Size / 2, direction * speed));
        CancelCharge();
        state.HasAttackedThisTurn = true;
        turns.NotifyWorldChanged();
        RequestEndTurn();
        EventOccurred?.Invoke(new ShotFired(character.Id, weapon.Id, power, speed));
        return ActionResult.Ok();
    }

    // Продвигает заряд живого персонажа на доступную часть активного времени
    private void UpdateCharge(double dt)
    {
        if (!state.IsShotCharging) return;
        if (state.ActiveCharacter is null) { CancelCharge(); return; }
        double duration = weapons[state.SelectedWeaponId].ChargeDuration!.Value;
        state.ChargeElapsed = Math.Min(duration, state.ChargeElapsed + dt);
        state.ShotCharge01 = (float)(state.ChargeElapsed / duration);
        if (state.ChargeElapsed + 1e-9 >= duration) { state.ShotCharge01 = 1; ReleaseProjectile(); }
    }

    // Обновляет снаряды и передаёт результаты столкновений общему механизму взрыва
    private void UpdateProjectiles(double dt, int? firstNewId, double newProjectileTime)
    {
        for (int i = state.Projectiles.Count - 1; i >= 0; i--)
        {
            var projectile = state.Projectiles[i];
            double elapsed = firstNewId is { } first && projectile.Id >= first ? newProjectileTime : dt;
            if (elapsed <= 0) continue;
            var result = BallisticPhysics.Step(projectile, terrain, state.Characters, settings.Physics, elapsed);
            if (result == ProjectileStepResult.Flying) continue;
            state.Projectiles.RemoveAt(i);
            if (result == ProjectileStepResult.Explode) Explode(projectile.Position, projectile.Weapon);
        }
    }

    // Разрушает землю, наносит радиальный урон и отбрасывает выживших
    private void Explode(Vector2 center, WeaponDefinition weapon)
    {
        if (state.Phase == MatchPhase.Finished) return;
        float radius = weapon.ExplosionRadius!.Value;
        TerrainRect? area = null;
        if ((double)center.X >= int.MinValue && (double)center.X <= int.MaxValue && (double)center.Y >= int.MinValue && (double)center.Y <= int.MaxValue)
            area = terrain.DestroyCircle((int)Math.Round(center.X, MidpointRounding.AwayFromZero),
                (int)Math.Round(center.Y, MidpointRounding.AwayFromZero), (int)Math.Round(radius, MidpointRounding.AwayFromZero));
        ApplyExplosionDamage(center, weapon);
        ApplyExplosionImpulse(center, weapon);
        EventOccurred?.Invoke(new ExplosionOccurred(center, radius));
        turns.NotifyWorldChanged();
        if (area is { } changed) EventOccurred?.Invoke(new TerrainChanged(changed));
    }

    // Вычисляет длину смещения без переполнения промежуточного квадрата float
    private static double Distance(Vector2 offset) => Math.Sqrt((double)offset.X * offset.X + (double)offset.Y * offset.Y);

    // Наносит линейно затухающий урон по центрам хитбоксов независимо от земли
    private void ApplyExplosionDamage(Vector2 center, WeaponDefinition weapon)
    {
        if (weapon.DamageRadius <= 0) return;
        foreach (var character in state.Characters)
        {
            if (!character.IsAlive) continue;
            double distance = Distance(character.Position + character.Size / 2 - center);
            if (distance >= weapon.DamageRadius) continue;
            double damage = weapon.Damage * (1 - distance / weapon.DamageRadius);
            ApplyDamage(character, (int)Math.Round(damage, MidpointRounding.AwayFromZero));
        }
    }

    // Прикладывает радиальный импульс и дополнительный подъём только к выжившим
    private void ApplyExplosionImpulse(Vector2 center, WeaponDefinition weapon)
    {
        if (weapon.KnockbackRadius <= 0 || (weapon.KnockbackStrength == 0 && weapon.KnockbackLift == 0)) return;
        foreach (var character in state.Characters)
        {
            if (!character.IsAlive) continue;
            var offset = character.Position + character.Size / 2 - center;
            double distance = Distance(offset);
            if (distance >= weapon.KnockbackRadius) continue;
            double factor = 1 - distance / weapon.KnockbackRadius;
            var direction = distance == 0 ? new Vector2(0, -1) : new Vector2((float)(offset.X / distance), (float)(offset.Y / distance));
            ApplyImpulse(character, new((float)(direction.X * (double)weapon.KnockbackStrength * factor),
                (float)((direction.Y * (double)weapon.KnockbackStrength - weapon.KnockbackLift) * factor)));
        }
    }

    // Добавляет внешний импульс к текущей скорости без изменения взгляда и прицела
    internal void ApplyImpulse(Character character, Vector2 impulse)
    {
        if (state.Phase == MatchPhase.Finished || !character.IsAlive || impulse == Vector2.Zero ||
            !float.IsFinite(impulse.X) || !float.IsFinite(impulse.Y)) return;
        var velocity = character.Velocity + impulse;
        float horizontal = character.ImpulseVelocityX + impulse.X;
        if (!float.IsFinite(velocity.X) || !float.IsFinite(velocity.Y) || !float.IsFinite(horizontal)) return;
        character.Velocity = velocity;
        character.ImpulseVelocityX = horizontal;
        character.IsGrounded = velocity.Y >= 0 && CharacterPhysics.HasSupport(terrain, character.Position, character.Size);
        if (!character.IsGrounded)
            character.FallStartY = Math.Min(character.FallStartY ?? character.Position.Y, character.Position.Y);
        character.LastStepColumn = null;
        turns.NotifyWorldChanged();
    }

    // Обновляет игровое состояние за указанный интервал времени
    public void Update(double deltaTimeSeconds)
    {
        if (state.Phase == MatchPhase.Finished) return;
        if (!double.IsFinite(deltaTimeSeconds) || deltaTimeSeconds <= 0) return;
        // Ограничение большой паузы сохраняет обычный дробный остаток времени
        accumulatedTime += Math.Min(deltaTimeSeconds, MaxUpdateDuration);
        double step = settings.Physics.FixedTimeStep;
        while (accumulatedTime + step * 1e-9 >= step)
        {
            accumulatedTime = Math.Max(0, accumulatedTime - step);
            turns.BeginStep();
            RequestMatchResolution();
            int firstNewId = state.NextProjectileId;
            double activeTime = turns.ActiveTime(step);
            if (state.IsShotCharging)
                activeTime = Math.Min(activeTime, Math.Max(0, weapons[state.SelectedWeaponId].ChargeDuration!.Value - state.ChargeElapsed));
            turns.UpdateTurn(activeTime);
            UpdateCharge(activeTime);
            if (state.Phase == MatchPhase.TurnActive && state.TurnSecondsRemaining <= 0)
            {
                if (state.IsShotCharging) ReleaseProjectile();
                RequestEndTurn();
            }
            foreach (var character in state.Characters)
            {
                if (!character.IsAlive) continue;
                CharacterPhysics.Step(character, terrain, settings, state.MoveDirection,
                    state.Phase == MatchPhase.TurnActive && character.Id == state.ActiveCharacterId, step, landingHandler);
                if (character.IsAlive && character.Position.Y + character.Size.Y >= terrain.Height)
                    ApplyDamage(character, character.Health);
            }
            UpdateProjectiles(step, state.NextProjectileId != firstNewId ? firstNewId : null, Math.Max(0, step - activeTime));
            if (state.ActiveCharacterId is not null && state.ActiveCharacter is null) RequestEndTurn();
            // Передача выполняется один раз после физики, воздействий и проверки покоя
            if (turns.UpdateResolution(step, terrain))
            {
                if (TryFinishMatch()) { accumulatedTime = 0; break; }
                AdvanceTurn();
            }
        }
    }

    // Применяет внутреннее игровое воздействие к персонажу по его Id
    internal void ApplyDamage(int characterId, int damage)
    {
        var character = state.Characters.Find(item => item.Id == characterId);
        if (character is not null) ApplyDamage(character, damage);
    }

    // Уменьшает здоровье без переполнения и сообщает фактическое изменение
    private void ApplyDamage(Character character, int damage)
    {
        if (state.Phase == MatchPhase.Finished || !character.IsAlive || damage <= 0) return;
        int oldHp = character.Health;
        character.Health = damage >= oldHp ? 0 : oldHp - damage;
        if (!character.IsAlive)
        {
            KillCharacter(character);
            RequestMatchResolution();
        }
        turns.NotifyWorldChanged();
        EventOccurred?.Invoke(new HealthChanged(character.Id, oldHp, character.Health));
    }

    // Завершает физическое состояние погибшего персонажа без удаления из состава
    private void KillCharacter(Character character)
    {
        character.Velocity = Vector2.Zero;
        character.JumpHorizontalVelocity = 0;
        character.ImpulseVelocityX = 0;
        character.IsGrounded = false;
        character.FallStartY = null;
        character.LastStepColumn = null;
        if (character.Id == state.ActiveCharacterId) state.MoveDirection = 0;
        if (character.Id == state.ActiveCharacterId) { CancelCharge(); RequestEndTurn(); }
    }

    // Переводит превышение безопасной высоты в целые HP с округлением половин вверх
    internal int CalculateFallDamage(double fallHeight)
    {
        var damage = settings.Damage;
        if (!damage.FallDamageEnabled || !double.IsFinite(fallHeight) || fallHeight <= damage.SafeFallHeight || damage.FallDamagePerPixel == 0)
            return 0;
        double amount = (fallHeight - damage.SafeFallHeight) * damage.FallDamagePerPixel;
        return amount >= int.MaxValue ? int.MaxValue : (int)Math.Round(amount, MidpointRounding.AwayFromZero);
    }

    // Наносит урон непосредственно при приземлении через общий механизм здоровья
    private void ApplyFallDamage(Character character, double fallHeight) => ApplyDamage(character, CalculateFallDamage(fallHeight));

    // Запрашивает окончание активного хода с ожиданием физических последствий
    public ActionResult TryEndTurn()
    {
        if (state.Phase == MatchPhase.Finished) return ActionResult.Reject(ActionError.MatchNotRunning);
        if (state.ActiveCharacter is null) return ActionResult.Reject(ActionError.CharacterUnavailable);
        if (ControlError is { } busy) return ActionResult.Reject(busy);
        if (state.IsShotCharging) return ActionResult.Reject(ActionError.ChargingInProgress);
        RequestEndTurn();
        return ActionResult.Ok();
    }

    // Передаёт совместимый отладочный запрос общему механизму завершения
    internal void DebugEndTurn() => TryEndTurn();

    // Завершает активное управление, сохраняя скорость прыжка и падения
    private void RequestEndTurn()
    {
        if (!turns.RequestEndTurn()) return;
        if (state.ActiveCharacter is { IsGrounded: true, FallStartY: null } character && character.Velocity.Y >= 0 &&
            CharacterPhysics.HasSupport(terrain, character.Position, character.Size)) character.Velocity = new(character.ImpulseVelocityX, character.Velocity.Y);
    }

    // Прерывает активное управление при уничтожении любой из команд
    private void RequestMatchResolution()
    {
        if (state.Phase == MatchPhase.Finished ||
            (state.Characters.Any(character => character.PlayerId == 0 && character.IsAlive) &&
             state.Characters.Any(character => character.PlayerId == 1 && character.IsAlive))) return;
        CancelCharge();
        RequestEndTurn();
    }

    // Определяет результат после завершения всех физических последствий
    private bool TryFinishMatch()
    {
        bool firstAlive = state.Characters.Any(character => character.PlayerId == 0 && character.IsAlive);
        bool secondAlive = state.Characters.Any(character => character.PlayerId == 1 && character.IsAlive);
        if (firstAlive && secondAlive) return false;
        FinishMatch(firstAlive || secondAlive ? MatchOutcome.Victory : MatchOutcome.Draw,
            firstAlive ? 0 : secondAlive ? 1 : null);
        return true;
    }

    // Фиксирует окончательный снимок перед единственным уведомлением о результате
    private void FinishMatch(MatchOutcome outcome, int? winnerPlayerId)
    {
        if (state.Phase == MatchPhase.Finished) return;
        state.Outcome = outcome;
        state.WinnerPlayerId = winnerPlayerId;
        state.Phase = MatchPhase.Finished;
        state.TurnSecondsRemaining = 0;
        state.MoveDirection = 0;
        CancelCharge();
        state.EndTurnRequested = false;
        state.ActiveCharacterId = null;
        EventOccurred?.Invoke(new MatchFinished(outcome, winnerPlayerId));
    }

    // Выбирает следующую живую команду и продолжает её собственную очередь персонажей
    private void AdvanceTurn()
    {
        var previous = state.Characters.Find(character => character.Id == state.ActiveCharacterId);
        int firstPlayer = previous is null ? 0 : 1 - previous.PlayerId;
        Character? next = null;
        int selectedIndex = 0, selectedCount = 0;
        for (int attempt = 0; attempt < 2; attempt++)
        {
            int player = (firstPlayer + attempt) % 2;
            var team = state.Characters.Where(character => character.PlayerId == player).ToArray();
            if (team.Length == 0) continue;
            int start = state.NextCharacterIndexes[player] % team.Length;
            for (int offset = 0; offset < team.Length; offset++)
            {
                int index = (start + offset) % team.Length;
                if (!team[index].IsAlive) continue;
                next = team[index];
                selectedIndex = index;
                selectedCount = team.Length;
                break;
            }
            if (next is not null) break;
        }
        if (next is null)
        {
            state.ActiveCharacterId = null;
            TryFinishMatch();
            return;
        }

        // Остановка ходьбы не изменяет скорости уже начавшегося прыжка или падения
        if (previous is { IsAlive: true } && previous.Velocity.Y >= 0 &&
            CharacterPhysics.HasSupport(terrain, previous.Position, previous.Size))
            previous.Velocity = new(previous.ImpulseVelocityX, previous.Velocity.Y);
        state.ActiveCharacterId = next.Id;
        state.NextCharacterIndexes[next.PlayerId] = (selectedIndex + 1) % selectedCount;
        turns.BeginTurn();
        EventOccurred?.Invoke(new TurnChanged(next.PlayerId));
    }

    // Удаляет круг земли и сообщает область фактических изменений
    internal ActionResult TryDestroyCircleForDebug(int centerX, int centerY, int radius = 30)
    {
        if (state.Phase == MatchPhase.Finished) return ActionResult.Reject(ActionError.MatchNotRunning);
        if (radius < 0) return ActionResult.Reject(ActionError.InvalidArgument);
        if (terrain.DestroyCircle(centerX, centerY, radius) is { } area)
        {
            turns.NotifyWorldChanged();
            EventOccurred?.Invoke(new TerrainChanged(area));
        }
        return ActionResult.Ok();
    }
}
