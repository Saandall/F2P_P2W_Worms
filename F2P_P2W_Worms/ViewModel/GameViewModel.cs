/// <summary>
/// Главный координатор интерфейса матча (слой ViewModel).
/// Связь: GameView (ввод, Binding, подписки R3) <--> GameViewModel <--> GameSession (Model).
/// Асинхронно запускает/перезапускает матч, крутит Tick(dt), переводит GameSnapshot в реактивные
/// свойства и списки, ретранслирует GameEvent и отказы ActionError. Физику не считает, WPF не использует.
/// </summary>

using System;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using F2P_P2W_Worms.Model.Contracts;
using F2P_P2W_Worms.Model.Game;
using F2P_P2W_Worms.Model.Terrain;
using F2P_P2W_Worms.View.Rendering;
using R3;

namespace F2P_P2W_Worms.ViewModel;

public sealed class GameViewModel : IDisposable
{
   private readonly CompositeDisposable disposables = new();        // Живет всё время окна
   private readonly CompositeDisposable sessionDisposables = new(); // Очищается при каждом рестарте
   private CancellationTokenSource? loadCts;
   private GameSession? session;
   private bool disposed;

   private int desiredAimDirection;          // -1 (вверх), 0 (стоим), 1 (вниз)
   private float currentAimPitch;            // Угол от -90° (-PI/2) до +90° (+PI/2) относительно лица
   private bool activeFacingRight = true;
   private int lastSyncedCharId = -1;
   private bool needsAimSync;
   private float aimSpeedRadPerSec = MathF.PI / 3f; // Скорость вращения прицела (~60 градусов в сек)
   private int desiredMoveDirection;
   private int lastAppliedMoveDirection;
   private bool hasActiveCharacter;

   // Внутренние флаги доступности команд для R3
   private readonly BindableReactiveProperty<bool> canStart = new(true);
   private readonly BindableReactiveProperty<bool> canControl = new(false);

   // Потоки событий (Subject) для проброса фактов и ошибок во View
   private readonly Subject<GameEvent> eventsSubject = new();
   private readonly Subject<ActionError> rejectedSubject = new();

   public Observable<GameEvent> Events => eventsSubject;
   public Observable<ActionError> ActionRejected => rejectedSubject;
   public ITerrainReadOnly? CurrentTerrain => session?.Terrain;

   // Свойства для привязки (Binding) в XAML
   public BindableReactiveProperty<TerrainFrame?> Frame { get; } = new(null);
   public BindableReactiveProperty<double> MapWidth { get; } = new(1200);
   public BindableReactiveProperty<double> MapHeight { get; } = new(600);
   public BindableReactiveProperty<bool> IsLoading { get; } = new(false);
   public BindableReactiveProperty<string> ActivePlayerText { get; } = new("Нажмите «Старт»");
   public BindableReactiveProperty<string> TurnTimerText { get; } = new("--");
   public BindableReactiveProperty<string> SelectedWeaponText { get; } = new("Оружие: —");
   public BindableReactiveProperty<string> StatusMessage { get; } = new("");
   public BindableReactiveProperty<bool> IsMatchFinished { get; } = new(false);
   public BindableReactiveProperty<string> MatchResultText { get; } = new("");

   // Коллекция червяков для ItemsControl
   public ObservableCollection<CharacterViewModel> Characters { get; } = new();
   // Коллекция снарядов
   public ObservableCollection<ProjectileViewModel> Projectiles { get; } = new();

   // Коллекция команд
   public ObservableCollection<TeamViewModel> Teams { get; } = new();

   // Реактивные команды для кнопок XAML
   public ReactiveCommand StartOrRestartCommand { get; }
   public ReactiveCommand SelectStraightWeaponCommand { get; }
   public ReactiveCommand SelectBallisticWeaponCommand { get; }
   public ReactiveCommand DebugEndTurnCommand { get; }
   public ReactiveCommand SelectGrenadeWeaponCommand { get; }

   public GameViewModel()
   {
      // Привязываем команды к условиям доступности
      StartOrRestartCommand = canStart.ToReactiveCommand(u => { _ = StartGameAsync(); });
      SelectStraightWeaponCommand = canControl.ToReactiveCommand(_ => SelectWeapon("pistol"));
      SelectBallisticWeaponCommand = canControl.ToReactiveCommand(_ => SelectWeapon("bazooka"));
      SelectGrenadeWeaponCommand = canControl.ToReactiveCommand(_ => SelectWeapon("grenade"));
      DebugEndTurnCommand = canControl.ToReactiveCommand(_ =>
      {
         if (session is not null) HandleActionResult(session.TryEndTurn());
      });

      // Складываем всё в корзину отписок
      canStart.AddTo(disposables);
      canControl.AddTo(disposables);
      Frame.AddTo(disposables);
      MapWidth.AddTo(disposables);
      MapHeight.AddTo(disposables);
      IsLoading.AddTo(disposables);
      ActivePlayerText.AddTo(disposables);
      TurnTimerText.AddTo(disposables);
      SelectedWeaponText.AddTo(disposables);
      StatusMessage.AddTo(disposables);
      IsMatchFinished.AddTo(disposables);
      MatchResultText.AddTo(disposables);
      StartOrRestartCommand.AddTo(disposables);
      SelectStraightWeaponCommand.AddTo(disposables);
      SelectBallisticWeaponCommand.AddTo(disposables);
      SelectGrenadeWeaponCommand.AddTo(disposables);
      DebugEndTurnCommand.AddTo(disposables);
      eventsSubject.AddTo(disposables);
      rejectedSubject.AddTo(disposables);
   }

   // Асинхронный запуск или рестарт матча
   public async Task StartGameAsync()
   {
      if (disposed) return;

      // Отмена прошлой загрузки и чистка старой сессии/подписки
      loadCts?.Cancel();
      loadCts?.Dispose();
      loadCts = new CancellationTokenSource();
      var token = loadCts.Token;

      ResetSessionState();
      IsLoading.Value = true;
      canStart.Value = false;
      StatusMessage.Value = "Генерация карты...";

      try
      {
         string terrainPath = Path.Combine(AppContext.BaseDirectory, "terrain.settings.json");
         string gamePath = Path.Combine(AppContext.BaseDirectory, "game.settings.json");

         string terrainJson = await File.ReadAllTextAsync(terrainPath, token);
         var terrainSettings = JsonSerializer.Deserialize<TerrainSettings>(terrainJson)
             ?? throw new InvalidDataException("Конфигурация карты пуста.");

         GameSettings gameSettings;
         if (File.Exists(gamePath))
         {
            string gameJson = await File.ReadAllTextAsync(gamePath, token);
            gameSettings = JsonSerializer.Deserialize<GameSettings>(gameJson)
                ?? throw new InvalidDataException("Конфигурация игры пуста.");
         }
         else
         {
            gameSettings = new GameSettings();
         }

         // Генерация карты и буфера в фоновом потоке
         var created = await Task.Run(() =>
         {
            var newSession = GameSession.Create(terrainSettings, gameSettings);
            var timer = Stopwatch.StartNew(); // Таймер для Output в VS
            // TerrainPixelBuffer.Create возвращает массив байтов
            byte[] pixels = TerrainPixelBuffer.Create(newSession.Generation, newSession.ShowDebugLayers);
            timer.Stop();
            // Свойство frame нужен только для отправки 4 вещей, чтобы отправить их в TerrainDebugSurface через одно свойство, а не 4 отдельных
            var frame = new TerrainFrame(newSession.Generation, pixels, newSession.ShowDebugLayers, timer.Elapsed);
            return (newSession, frame);
         }, token);

         if (disposed || token.IsCancellationRequested) return;

         // Возвращение в UI-поток: подключаем новую сессию
         session = created.newSession;
         aimSpeedRadPerSec = (float)(gameSettings.Aiming.SpeedDegreesPerSecond * Math.PI / 180.0);
         MapWidth.Value = session.Terrain.Width;
         MapHeight.Value = session.Terrain.Height;
         Frame.Value = created.frame;

         // Инициализация данных для новой сессии и подписка на события, которые могут изменится в будущем
         session.EventOccurred += OnSessionEvent;
         Disposable.Create(() => session.EventOccurred -= OnSessionEvent).AddTo(sessionDisposables);

         canControl.Value = true;
         StatusMessage.Value = "Идёт матч. A/D — шаг, Пробел — прыжок, W/S — прицел, LCTRL - выстрел.";
         ApplySnapshot(session.GetSnapshot());
      }
      catch (OperationCanceledException) when (token.IsCancellationRequested) { }
      catch (Exception ex)
      {
         StatusMessage.Value = $"Ошибка запуска: {ex.Message}";
      }
      finally
      {
         if (!disposed)
         {
            IsLoading.Value = false;
            canStart.Value = true;
         }
      }
   }

   // Вызывается таймером из View (~60 FPS)
   public void Tick(double deltaTimeSeconds)
   {
      if (session is null || disposed || IsLoading.Value) return;

      // Повторяем попытку движения, если игрок держит кнопку (чтобы после приземления сразу пошел)
      if (desiredMoveDirection != 0 || lastAppliedMoveDirection != 0)
      {
         // TrySetMoveDirection - Отправка в Model нажатой кнопки направления движения
         var moveResult = session.TrySetMoveDirection(desiredMoveDirection);
         if (moveResult.Success)
         {
            lastAppliedMoveDirection = desiredMoveDirection;
            if (desiredMoveDirection != 0)
            {
               bool newFacing = desiredMoveDirection > 0;
               if (newFacing != activeFacingRight)
               {
                  activeFacingRight = newFacing;
                  needsAimSync = true; // Сработает в кадр разворота
               }
            }
         }
      }

      // Плавный поворот прицела клавишами W / S или зеркалирование при развороте
      if (hasActiveCharacter && (desiredAimDirection != 0 || needsAimSync))
      {
         if (desiredAimDirection != 0)
         {
            currentAimPitch = Math.Clamp(
                currentAimPitch + desiredAimDirection * aimSpeedRadPerSec * (float)deltaTimeSeconds,
                -MathF.PI / 2f,
                MathF.PI / 2f);
         }

         // Если смотрим вправо — угол равен pitch, если влево — зеркалим через PI - pitch!
         float worldAngle = activeFacingRight ? currentAimPitch : MathF.PI - currentAimPitch;
         // Также отправляет в Model угол, если нажаты кнопки прицеливания или повернулись в другую сторону
         session.TrySetAim(worldAngle);
         needsAimSync = false;
      }

      // Запрос обновления всей логики сессии для кадра у Model
      session.Update(deltaTimeSeconds);
      // Принимает из Model снапшот мира и раскладывает по всем реактивным свойствам
      ApplySnapshot(session.GetSnapshot());
   }

   // Методы ввода от View

   public void SetMoveDirection(int direction) => desiredMoveDirection = Math.Clamp(direction, -1, 1);

   public void SetAimDirection(int direction) => desiredAimDirection = Math.Clamp(direction, -1, 1);

   // Здесь функциям передаётся результат действия от Model. Если действие возможно то ничего, а если действие невозможно,
   // то будет проигран звук ошибки и написано сообщение, почему отказано.
   public void Jump()
   {
      if (session is null || IsLoading.Value) return;
      HandleActionResult(session.TryJump());
   }

   public void AttackPressed()
   {
      if (session is null || IsLoading.Value) return;
      HandleActionResult(session.TryAttackPressed());
   }

   public void AttackReleased()
   {
      if (session is null || IsLoading.Value) return;
      var result = session.TryAttackReleased();
      if (!result.Success && result.Error != ActionError.InvalidPhase)
         HandleActionResult(result);
   }

   private void SelectWeapon(string weaponId)
   {
      if (session is null || IsLoading.Value) return;
      HandleActionResult(session.TrySelectWeapon(weaponId));
   }

   private void HandleActionResult(ActionResult result)
   {
      if (result.Success) return;
      StatusMessage.Value = $"Действие отклонено: {result.Error}";
      rejectedSubject.OnNext(result.Error); // View услышит и издаст звуковой сигнал
   }

   private void OnSessionEvent(GameEvent gameEvent)
   {
      if (gameEvent is HealthChanged hc && hc.NewHp <= 0)
         StatusMessage.Value = $"Червяк #{hc.CharacterId} погиб!";
      else if (gameEvent is TurnChanged tc)
         StatusMessage.Value = $"Ход перешёл к Игроку {tc.ActivePlayerId + 1}";

      eventsSubject.OnNext(gameEvent);
   }

   // Синхронизация реактивных свойств и червяков с текущим снимком модели для обновления отображения
   private void ApplySnapshot(GameSnapshot snapshot)
   {
      ActivePlayerText.Value = snapshot.ActiveCharacterId is null
          ? "Ожидание..."
          : $"Ход: Игрок {snapshot.ActivePlayerId + 1}";

      TurnTimerText.Value = snapshot.TurnSecondsRemaining > 0
          ? $"{Math.Ceiling(snapshot.TurnSecondsRemaining)} с"
          : "--";

      SelectedWeaponText.Value = string.IsNullOrEmpty(snapshot.SelectedWeaponId)
          ? "Оружие: не выбрано"
          : $"Оружие: {snapshot.SelectedWeaponId}";

      IsMatchFinished.Value = snapshot.Outcome != MatchOutcome.InProgress;
      if (snapshot.Outcome == MatchOutcome.Victory && snapshot.WinnerPlayerId is int winner)
         MatchResultText.Value = $"Победа Игрока {winner + 1}!";
      else if (snapshot.Outcome == MatchOutcome.Draw)
         MatchResultText.Value = "Ничья!";

      hasActiveCharacter = false;
      foreach (var charSnap in snapshot.Characters)
      {
         bool isActive = charSnap.Id == snapshot.ActiveCharacterId;
         if (isActive && charSnap.IsAlive)
         {
            hasActiveCharacter = true;
            if (charSnap.Id != lastSyncedCharId)
            {
               // Новый червяк (старт матча или смена хода): берем его текущий угол из модели
               lastSyncedCharId = charSnap.Id;
               activeFacingRight = charSnap.FacingRight;
               currentAimPitch = MathF.Asin(Math.Clamp(MathF.Sin(charSnap.AimAngleRadians), -1f, 1f));
               needsAimSync = true;
            }
            else if (charSnap.FacingRight != activeFacingRight)
            {
               activeFacingRight = charSnap.FacingRight;
               needsAimSync = true;
            }
         }

         var vm = Characters.FirstOrDefault(c => c.Id == charSnap.Id);
         if (vm is null)
         {
            vm = new CharacterViewModel(charSnap, isActive);
            Characters.Add(vm);
         }
         else
         {
            vm.UpdateFrom(charSnap, isActive, snapshot.IsShotCharging, snapshot.ShotCharge01);
         }
      }
      // Удаляем снаряды, которых больше нет в снимке (взорвались или улетели за карту)
      for (int i = Projectiles.Count - 1; i >= 0; i--)
      {
         var existing = Projectiles[i];
         if (!snapshot.Projectiles.Any(p => p.Id == existing.Id))
         {
            existing.Dispose();
            Projectiles.RemoveAt(i);
         }
      }

      // Обновляем существующие и добавляем новые снаряды
      foreach (var projSnap in snapshot.Projectiles)
      {
         var vm = Projectiles.FirstOrDefault(p => p.Id == projSnap.Id);
         if (vm is null)
            Projectiles.Add(new ProjectileViewModel(projSnap));
         else
            vm.UpdateFrom(projSnap);
      }

      // Синхронизируем общие полоски здоровья команд
      foreach (var teamSnap in snapshot.Teams)
      {
         bool isTeamActive = teamSnap.PlayerId == snapshot.ActivePlayerId
                             && snapshot.Phase != MatchPhase.Finished;

         var vm = Teams.FirstOrDefault(t => t.PlayerId == teamSnap.PlayerId);
         if (vm is null)
            Teams.Add(new TeamViewModel(teamSnap, isTeamActive));
         else
            vm.UpdateFrom(teamSnap, isTeamActive);
      }
   }

   // Очистка реактивной корзины текущей сессии (sessionDisposables) от выделенных переменных.
   // Главная корзина живёт до закрытия окна
   private void ResetSessionState()
   {
      sessionDisposables.Clear();
      session = null;
      canControl.Value = false;
      desiredMoveDirection = 0;
      lastAppliedMoveDirection = 0;
      hasActiveCharacter = false;
      IsMatchFinished.Value = false;

      foreach (var c in Characters) c.Dispose();
      Characters.Clear();
      foreach (var p in Projectiles) p.Dispose();
      Projectiles.Clear();
      foreach (var t in Teams) t.Dispose();
      Teams.Clear();
      lastSyncedCharId = -1;
      desiredAimDirection = 0;
   }

   public void Dispose()
   {
      if (disposed) return;
      disposed = true;
      loadCts?.Cancel();
      loadCts?.Dispose();
      ResetSessionState();
      sessionDisposables.Dispose();
      disposables.Dispose();
   }
}