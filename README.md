# F2P P2W Worms

Учебная локальная пошаговая 2D-игра в духе Worms на C#, .NET 9 и WPF. В решении один WPF-проект с архитектурой MVVM и R3 1.3.1.
Model поддерживает процедурный разрушаемый ландшафт, заготовки, персонажей, движение, урон, оружие, ходы и завершение матча.

## Сборка и запуск

Требуются Windows и .NET SDK с поддержкой net9.0-windows.

```powershell
dotnet restore F2P_P2W_Worms.sln
dotnet build F2P_P2W_Worms.sln
dotnet run --project F2P_P2W_Worms/F2P_P2W_Worms.csproj
```

В Visual Studio открывается F2P_P2W_Worms.sln. При сборке и публикации копируются три JSON-конфигурации и файлы Model/Terrain/Presets.

Приложение запускает игровой экран `GameView` с `GameViewModel` (MVVM + R3).
При открытии окна `GameViewModel.StartGameAsync()` асинхронно читает `terrain.settings.json` и `game.settings.json`,
создаёт `GameSession` и готовит пиксельный буфер карты в `Task.Run(...)`.
На текущий момент каталог оружия (`pistol`, `bazooka`, `grenade`) берётся по умолчанию из `GameSession.Create(...)` —
чтение `weapons.settings.json` во `ViewModel` ещё не подключено.
Прежний отладочный просмотрщик (`TerrainViewModel`) сохранён в проекте, но не является стартовой точкой входа.
TerrainSettings.Seed в Model имеет тип `int?` и поддерживает `null`; в текущем `terrain.settings.json` указан фиксированный seed `20261125`.

## Архитектура и файлы

Команды проходят View -> ViewModel -> GameSession. Model выполняет игровые расчёты и возвращает снимки и события.
ViewModel согласует операции и публикует данные через R3, View отвечает за изображение и ввод. Model не зависит от WPF, XAML и R3.

```text
F2P_P2W_Worms/
  Model/
    Contracts/
    Entities/
    Game/
    Terrain/
      Presets/
    Weapons/
  ViewModel/
    | GameViewModel.cs | Координатор матча на R3: асинхронный запуск/рестарт (`Task.Run` + `CancellationTokenSource`), цикл `Tick(dt)`, проброс ввода и прицеливания (`W/S`), ретрансляция `GameEvent` и `ActionError`, синхронизация снимков и очистка подписок (`CompositeDisposable`) |
    | CharacterViewModel.cs | Реактивная обёртка над `CharacterSnapshot` (координаты, размер, HP, угол в градусах, активность, заряд вдоль прицела) |
    | ProjectileViewModel.cs | Реактивная обёртка над `ProjectileSnapshot` (позиция, угол по вектору скорости, тип оружия, отсчёт гранаты) |
    | TeamViewModel.cs | Реактивная обёртка над `TeamSnapshot` (суммарное HP, живые/всего, активность команды) |
    | TerrainViewModel.cs | Прежний просмотрщик карты без игровых сущностей (сохранён в проекте, текущая точка входа использует `GameViewModel`) |
  View/
    Rendering/
	   | TerrainPixelBuffer.cs, TerrainDebugSurface.cs | BGRA-буфер (`Parallel.For`), `CreatePatch` для частичных обновлений с контуром, живой `WriteableBitmap` (`UpdateArea` / `WritePixels`), `NearestNeighbor` и опциональные отладочные слои |	
    | GameView.xaml, GameView.xaml.cs | Игровой экран: `Viewbox` 1200×600, слои карты/сущностей/эффектов (`ItemsControl` + `Canvas`), верхний HUD и нижняя панель команд, оверлеи загрузки и финала, `PreviewKeyDown/Up`, `DispatcherTimer` (~60 FPS), трассеры, вспышки взрывов и `SystemSounds.Beep` при отказах |
    | TerrainView.xaml, TerrainView.xaml.cs | Обёртка над `TerrainDebugSurface` с пробросом частичного обновления `UpdateArea` |
  | App.xaml, View/MainWindow.xaml.cs | Запуск окна, передача `GameViewModel` в `DataContext`, старт `StartGameAsync()` на `Loaded` и `Dispose()` на `OnClosed` |
  game.settings.json
  terrain.settings.json
  weapons.settings.json
```

Пути в таблице указаны относительно F2P_P2W_Worms/.

| Файл или область | Назначение |
| --- | --- |
| App.xaml, View/MainWindow.xaml.cs | Запуск окна, DataContext и освобождение ViewModel |
| Model/Game/GameSession.cs | Create, команды Try, Update, урон, импульсы, взрывы и результат матча |
| Model/Game/GameState.cs | Внутренний состав, очереди, фаза, время, заряд и результат |
| Model/Game/TurnController.cs | Активное время, запрос завершения и непрерывный покой мира |
| Model/Game/CharacterSpawner.cs | Первоначальное размещение на опоре со свободной областью |
| Model/Game/CharacterPhysics.cs, Model/Entities/Character.cs | Хитбокс, ходьба, Step Up, прыжок, падение и внешние импульсы |
| Model/Entities/Projectile.cs, Model/Weapons/BallisticPhysics.cs | Состояние снаряда, полёт, контакты, отскоки, детонация и время жизни |
| Model/Weapons/WorldRaycast.cs, HitscanAttack.cs | Пересечения с землёй и хитбоксами, мгновенное попадание |
| Model/Weapons/WeaponsSettings.cs | WeaponDefinition, каталог, FromJson и валидация |
| Model/Contracts/ | Снимки, фазы, результаты команд, события и интерфейсы чтения земли |
| Model/Terrain/ | Генерация, исходные контуры, физическая TerrainMap, трава, заготовки и журнал |
| ViewModel/TerrainViewModel.cs | Асинхронная подготовка карты просмотрщика и R3-свойство Frame |
| View/Rendering/TerrainPixelBuffer.cs, TerrainDebugSurface.cs | BGRA по строкам, BitmapSource, масштабирование и отрисовка |

## Генерация и физический мир

| Алгоритм | Назначение и расположение в Model/Terrain |
| --- | --- |
| Прим и Брезенхем | TerrainGenerator.BuildMinimumSpanningTree соединяет опоры, RasterizeLine строит пиксельный каркас и границы |
| Рост земли | TerrainGrowth.Apply расширяет маску по четырём соседям с высотными вероятностями |
| Общие углы и Павлидис | TerrainContourBuilder.CreateSharedCorners смещает общие вершины, PavlidisContourTracer.Trace выделяет контуры |
| Чайкин | ChaikinSmoother.Smooth сглаживает замкнутые границы |
| Луч и BFS Flood Fill | TerrainFill.IsInside определяет материал области, Fill заполняет её без пересечения контуров |
| Обрезка и трава | TerrainFillResult.CropBottom удаляет нижнюю полосу, TerrainMap.CreateGrass выделяет исходные верхние поверхности |
| Разрушение круга | TerrainMap.DestroyCircle меняет землю и траву только в области воздействия |

Мировые координаты измеряются в пикселях: X вправо, Y вниз. Position персонажа задаёт левый верхний угол дробного прямоугольного хитбокса.
При текущей сетке 40 x 20 и масштабе 30 полный контур равен 1200 x 600, физическая маска после обрезки равна 1200 x 570.
Масштаб окна не меняет мировые расстояния. Вне карты воздух, персонажи не блокируют друг друга.
Физическая маска не зависит от цвета изображения. Первоначальная трава удаляется вместе с землёй и не появляется на новых стенках кратера.

## Персонажи и оружие

CharacterSpawner перемешивает поверхности с опорой и проверяет хитбокс и свободную область над ним и по сторонам.
CharacterPhysics проверяет путь по осям отрезками до пикселя. При ходьбе допускается подъём на небольшую ступеньку со свободным путём.
TryJump задаёт импульс по взгляду, гравитация формирует траекторию. Повторный прыжок и управление ходьбой в воздухе запрещены.
Потеря опоры запускает падение, в том числе у неактивных персонажей. TrackFall хранит минимальную Y за непрерывное нахождение в воздухе.
При приземлении ApplyDamage сразу применяет `max(0, (LandingY - FallStartY - SafeFallHeight) * FallDamagePerPixel)` с округлением половин вверх.
GameSession.ApplyImpulse добавляет изменение скорости по обеим осям и используется независимо от оружия.
Character хранит ImpulseVelocityX для горизонтальной составляющей внешнего воздействия. Ходьба, прыжок и окончание активного управления сохраняют этот вклад.
На земле он линейно затухает с GroundImpulseDeceleration до точного нуля; в воздухе движение продолжается под действием гравитации.
Горизонтальный толчок работает без подъёма. Столкновение останавливает движение по соответствующей оси, отбрасывание не меняет взгляд и прицел.
Стены и потолки не наносят контактного урона.

Нулевые HP и нижняя граница приводят к гибели. Погибший остаётся в снимке и исключается из физики и отрисовки.

## Оружие

TrySelectWeapon выбирает Id из каталога, пустая строка убирает оружие. Выбор сохраняется при передаче хода.
TrySetAim принимает мировой угол в радианах с направлением `(cos(angle), sin(angle))` и проверяет полуокружность по взгляду.
Поворот зеркально переносит прицел с сохранением возвышения. Каждый персонаж хранит собственный угол.

Hitscan выполняется при TryAttackPressed: DDA обходит землю, математический луч проверяет хитбоксы живых персонажей.
Выбирается ближайшее попадание, при равном расстоянии приоритет у земли. Стрелок исключён, союзники учитываются.
Попадание сразу наносит настроенный урон. RayShotOccurred содержит фактический отрезок, белый трассер виден около 100 мс. Физическая пуля не создаётся.

ChargedBallistic начинает заряд при нажатии и выпускает снаряд при отпускании или достижении 100%.
Скорость равна `MinSpeed + (MaxSpeed - MinSpeed) * Charge01`. Заряд сохраняется при сходе с уступа, прицел остаётся доступным.
Начать новую атаку в воздухе нельзя. Начатый заряд можно выпустить при падении из текущей позиции, сохраняя естественную скорость персонажа. Гибель отменяет незавершённый заряд.
Снаряд стартует в центре хитбокса и проверяет весь путь через WorldRaycast. После выхода он может столкнуться с владельцем при возвращении.
BallisticPhysics интегрирует гравитацию и проверяет отрезки движения. Отскок отражает нормальную составляющую скорости с коэффициентом BounceFactor.
При малой скорости снаряд останавливается на опоре; после её разрушения снова падает. Число контактов за шаг ограничено.
Таймер запускается при первом контакте и не сбрасывается последующими. Нулевая задержка даёт мгновенный взрыв, положительная работает и в движении, и в покое.
GameSession.Explode последовательно разрушает землю, наносит радиальный урон через ApplyDamage и прикладывает импульс к выжившим через ApplyImpulse.
ExplosionRadius определяет разрушение, DamageRadius и KnockbackRadius независимо определяют области урона и отбрасывания.
Расстояние d измеряется от центра взрыва до центра хитбокса. Урон равен `Damage * max(0, 1 - d / DamageRadius)` с округлением половин HP вверх.
Земля не экранирует урон; учитываются стрелок, союзники и соперники, в том числе при взрыве в воздухе.
Внутри радиуса основной импульс направлен от центра взрыва к персонажу и имеет силу `KnockbackStrength * (1 - d / KnockbackRadius)`.
KnockbackLift добавляет направленную вверх скорость с тем же затуханием. При совпадении центров основное направление также вверх.
После воздействий публикуется ExplosionOccurred, затем TerrainChanged при изменении земли. Центр и радиус разрушения округляются к целым пикселям, урон и импульс используют исходные дробные координаты.
Снаряд может выйти за верх и бока карты. Ниже нижней границы и по истечении времени жизни он удаляется без взрыва.

Одна атака разрешена за ход, включая промах. HasAttackedThisTurn устанавливается при выстреле, TryAttackReleased повторно не стреляет.
ShotFired содержит фактические заряд и начальную скорость. ProjectileSnapshot передаёт WeaponId и целые DetonationSecondsRemaining, округлённые вверх.

## Ход и завершение матча

GameState хранит текущую фазу, время и результат. TurnController управляет временем и покоем, GameSession выполняет физику и выбирает следующий ход.

| Фаза | Поведение |
| --- | --- |
| TurnActive | Доступны команды, уменьшается время, накапливается заряд |
| ProjectileFlying | Существует снаряд, включая остановившуюся гранату с таймером; управление и время остановлены |
| ResolvingEffects | Завершаются отбрасывание, прыжки, падения, урон и непрерывный период покоя |
| Finished | Результат зафиксирован, симуляция и команды изменения мира остановлены |

Атака, истечение времени, гибель активного и TryEndTurn запрашивают единое завершение.
При истечении времени начатый заряд выпускается с текущей силой. При уничтожении любой команды заряд отменяется без выстрела.
Существующие снаряды и естественное движение сохраняются. Мёртвые исключаются из физики и очереди, оставаясь в составе снимка.
После удаления снарядов и завершения движения всех живых на опоре покой должен непрерывно длиться SettleDurationSeconds.
Урон, разрушение, импульс и движение сбрасывают стабильность. При нулевой выдержке физика также должна обработать последствия.

Если обе команды живы, они чередуются, а живые персонажи каждой команды выбираются по собственной очереди.
Начало хода восстанавливает таймер и возможность атаки. TurnChanged содержит PlayerId, активный Id доступен в новом снимке.
Если жива одна команда, она побеждает; отсутствие живых у обеих даёт ничью. Проверка выполняется после всех последствий,
поэтому последние соперники могут погибнуть в разных физических шагах и завершить матч ничьей.
FinishMatch сохраняет Outcome и WinnerPlayerId, снимает ActiveCharacterId, обнуляет время и публикует MatchFinished один раз.
После Finished Update не меняет мир, Try-команды возвращают MatchNotRunning. Земля и финальные снимки доступны для чтения.
Новый матч создаётся отдельным GameSession.Create с исходным составом, HP, землёй и первым ходом.

## Публичный API Model

GameSession.Create принимает TerrainSettings; дополнительные перегрузки принимают GameSettings и WeaponsSettings.
Каталог JSON читается через WeaponsSettings.FromJson, остальные настройки через JsonSerializer.Deserialize.
Create валидирует параметры, генерирует карту и размещает полный состав. Начальное состояние получают через GetSnapshot сразу после создания.

| Метод | Назначение |
| --- | --- |
| TrySetMoveDirection(int direction) | Назначить -1, 0 или 1 для активного персонажа на опоре |
| TryJump() | Начать прыжок по взгляду при наличии опоры |
| TrySetAim(float angleRadians) | Задать мировой угол в радианах в пределах направления взгляда |
| TrySelectWeapon(string weaponId) | Выбрать Id каталога; пустая строка убирает оружие |
| TryAttackPressed() | Мгновенный Hitscan либо начало баллистического заряда |
| TryAttackReleased() | Выпустить начатый заряд, повторное отпускание не создаёт выстрела |
| TryEndTurn() | Запросить конец активного хода с ожиданием последствий |
| TryUseItem(int itemId) | Зарезервированная команда, возвращает отказ |
| Update(double deltaTimeSeconds) | Продвинуть симуляцию фиксированными шагами |
| GetSnapshot() | Получить состояние без продвижения времени |

Try-методы возвращают ActionResult с Success и ActionError. Некорректные аргументы, недоступный персонаж,
неизвестное оружие, несовместимая фаза или незавершённый заряд отклоняются. Во время заряда доступны ходьба и прицел,
прыжок, смена оружия и ручной конец заблокированы. После выстрела управление ожидает следующего хода.

GameSnapshot содержит Phase, ActivePlayerId, ActiveCharacterId, TurnSecondsRemaining, выбранное оружие,
заряд, факт атаки, Characters, Projectiles, Teams, Outcome и WinnerPlayerId.
CharacterSnapshot передаёт Id, PlayerId, Position, Size, Health, IsAlive, AimAngleRadians и FacingRight.
ProjectileSnapshot содержит Id, Position, Velocity, WeaponId и DetonationSecondsRemaining с округлением вверх после контакта.
TeamSnapshot содержит PlayerId, TotalHealth, MaxHealth, AliveCharacters и TotalCharacters; команды идут в порядке 0,1.
Суммы HP имеют тип long и вычисляются при создании снимка. Гибель не уменьшает MaxHealth и TotalCharacters.
Все коллекции снимка доступны только для чтения; ранее полученные данные не меняются вместе с миром.
При Finished ActiveCharacterId равен null, ActivePlayerId равен -1. WinnerPlayerId равен 0 или 1 при Victory, null при Draw и InProgress.

EventOccurred синхронно публикует GameEvent:

| Событие | Данные |
| --- | --- |
| HealthChanged | CharacterId, OldHp, NewHp |
| ShotFired | CharacterId, WeaponId, Power01, InitialSpeed |
| RayShotOccurred | Origin, End, WeaponId |
| ExplosionOccurred | Center и Radius разрушения |
| TerrainChanged | Прямоугольная область Area |
| TurnChanged | ActivePlayerId |
| MatchFinished | Outcome и WinnerPlayerId окончательного состояния |

Подписчик читает уже изменённое состояние и снимает подписку при замене сессии.
Terrain предоставляет ITerrainReadOnly с IsSolid и размерами физической маски; TerrainAppearance предоставляет траву и число пикселей.
Generation содержит исходный TerrainModel, Seed и PresetName описывают фактическую генерацию. ShowDebugLayers относится к отображению.
Прямое изменение здоровья, импульсы и отладочные команды не входят в публичный API интеграции.

## Конфигурация

| Файл | Основные параметры |
| --- | --- |
| [terrain.settings.json](F2P_P2W_Worms/terrain.settings.json) | Размеры, AnchorCount, Seed, выбор заготовки; Growth, Contours, Grass и ShowDebugLayers |
| [game.settings.json](F2P_P2W_Worms/game.settings.json) | Match, размеры/HP/скорости Character, Physics, Spawn, Damage и Aiming |
| [weapons.settings.json](F2P_P2W_Worms/weapons.settings.json) | Массив Weapons: уникальный Id, Name, FireMode, положительный Damage и параметры режима |

У Hitscan обязательна конечная положительная Range. У баллистики обязательны MinSpeed, MaxSpeed, ChargeDuration, ExplosionRadius, DetonationDelaySeconds и BounceFactor.
Скорости, длительность и радиус конечны и положительны, MinSpeed <= MaxSpeed; задержка целая и неотрицательная, BounceFactor от 0 до 1.

| Оружие | Урон | Дальность или скорости | Заряд | ExplosionRadius | Задержка | Отскок |
| --- | ---: | --- | ---: | ---: | ---: | ---: |
| pistol | 25 HP | 400 px | - | - | - | - |
| bazooka | 50 HP | 100..1500 px/s | 2 s | 45 px | 0 s | 0 |
| grenade | 40 HP | 100..1300 px/s | 2 s | 35 px | 5 s | 0.5 |

| Оружие | DamageRadius | KnockbackRadius | KnockbackStrength | KnockbackLift |
| --- | ---: | ---: | ---: | ---: |
| bazooka | 65 px | 75 px | 300 px/s | 180 px/s |
| grenade | 55 px | 65 px | 250 px/s | 150 px/s |

DamageRadius, KnockbackRadius, KnockbackStrength и KnockbackLift конечны и неотрицательны. Отсутствующие поля получают 0.
DamageRadius = 0 отключает взрывной урон. KnockbackRadius = 0 либо обе силы, равные 0, отключают отбрасывание.
KnockbackStrength = 0 сохраняет отдельно заданный подъём, KnockbackLift = 0 убирает дополнительную вертикальную составляющую.
Physics.GroundImpulseDeceleration по умолчанию равен 600 px/s² и должен быть конечным положительным числом от 0.01 до 100000.
Physics.MaxProjectileLifetimeSeconds по умолчанию равен 30 s. Aiming.SpeedDegreesPerSecond равен 60°/s, безопасная высота Damage.SafeFallHeight равна 60 px, FallDamagePerPixel равен 0.1.
Match.TurnDurationSeconds по умолчанию равен 60 s и должен быть конечным положительным числом. Match.SettleDurationSeconds равен 0.25 s и допускает конечные значения от 0, включая отсутствие дополнительного периода.
Числовой Seed, включая 0, воспроизводит заготовку, землю и начальные позиции при тех же настройках, файлах и версии алгоритмов/.NET. При null выбирается новый вариант.
Заготовки hills.txt, plateau.txt и valley.txt в Model/Terrain/Presets задают воздух символом 0 и землю символом 1, строки соответствуют Y. Генератор проверяет все файлы до выбора.
Настройки читаются при создании каждой сессии. Фактический Seed, параметры и ошибки дописываются в `%LOCALAPPDATA%/F2P_P2W_Worms/Logs/terrain.log`, исходные JSON не перезаписываются.


## Управление и интерфейс (View)

| Действие | Управление | Команда Model |
| --- | --- | --- |
| Шаг влево / вправо | `A` / `D` | `TrySetMoveDirection(-1 / 0 / 1)` |
| Прыжок | `Space` | `TryJump()` |
| Прицел вверх / вниз | `W` / `S` (ограничен `-90°..+90°` перед персонажем) | `TrySetAim(angleRadians)` |
| Выстрел / заряд | `LeftCtrl` (нажатие для `pistol`; удержание и отпускание для `bazooka`/`grenade`) | `TryAttackPressed()` / `TryAttackReleased()` |
| Выбор оружия | Кнопки верхнего HUD: `Пистолет`, `Базука`, `Граната` | `TrySelectWeapon("pistol" / "bazooka" / "grenade")` |
| Передать ход | Кнопка `Сменить ход (Debug)` | `TryEndTurn()` |
| Новый матч / рестарт | Кнопка `Рестарт` (или `Играть снова` на экране финала) | `GameViewModel.StartGameAsync()` |

Реализованное отображение (WPF без спрайтов):
- Персонажи отрисовываются прямоугольниками по хитбоксу (синие — Команда 1, красные — Команда 2, золотая рамка — активный), с HP над головой.
- Линия прицела и шкала заряда (`ProgressBar`) вращаются вместе вокруг центра активного персонажа (`RotateTransform`).
- Снаряды: ракета базуки поворачивается по вектору скорости; граната отображается кругом с обратным отсчётом `DetonationSecondsRemaining`.
- Эффекты на `EffectsCanvas` (поверх земли, персонажей и снарядов): затухающая линия трассера (`RayShotOccurred`) и расширяющийся радиально-градиентный круг взрыва (`ExplosionOccurred`), время жизни рассчитывается по `dt`.
- Нижняя панель команд отображает суммарное HP и число живых персонажей (`TeamSnapshot`), подсвечивая активную команду.
- Отклонённые действия (`ActionResult.Success == false`) выводятся в `StatusMessage` и сопровождаются `SystemSounds.Beep` (на `InvalidPhase` от `TryAttackReleased` сигнал не воспроизводится).


## Последовательность вычислений и отображения

1. `MainWindow` задаёт `DataContext = gameViewModel` и в `Loaded` вызывает `gameViewModel.StartGameAsync()`.
2. `GameViewModel` отменяет прошлую загрузку (`CancellationTokenSource`), очищает `sessionDisposables` и списки сущностей, показывает оверлей загрузки (`IsLoading = true`) и асинхронно читает `terrain.settings.json` и `game.settings.json`.
3. В `Task.Run(...)` создаётся `GameSession.Create(terrainSettings, gameSettings)` и формируется начальный BGRA-буфер через `TerrainPixelBuffer.Create(...)` (`Parallel.For` по независимым строкам).
4. После возврата в UI-поток обновляются `MapWidth`, `MapHeight` и `Frame.Value` (`R3.BindableReactiveProperty`), где `TerrainDebugSurface` создаёт живой `WriteableBitmap`. `GameViewModel` подписывается на `session.EventOccurred` (с авто-отпиской через `Disposable.Create` в `sessionDisposables`).
5. `GameView` запускает `DispatcherTimer` (~16 мс) с замером реального `dt` через `Stopwatch`, вызывает `vm.Tick(dt)` и `UpdateEffects(dt)`.
6. В `vm.Tick(dt)` передаются направление движения и угол прицела, выполняется `session.Update(dt)` (фиксированные шаги, максимум `0.25` с за вызов) и вызывается `ApplySnapshot(session.GetSnapshot())`, обновляющий HUD, `Characters`, `Projectiles` и `Teams`.
7. События `GameEvent` ретранслируются через `R3.Subject<GameEvent>` в `GameView`:
   - `TerrainChanged` вызывает `TerrainPixelBuffer.CreatePatch(...)` и точечный `WriteableBitmap.WritePixels(...)` (`UpdateArea`);
   - `RayShotOccurred` и `ExplosionOccurred` добавляют временные визуальные эффекты в `EffectsCanvas`.
8. При перезапуске матча `IsLoading` очищает старые эффекты, а `ResetSessionState()` освобождает `sessionDisposables` и прежние `*ViewModel`. При закрытии окна `MainWindow.OnClosed` вызывает `gameViewModel.Dispose()`.

BFS, физика, повреждения и игровые правила последовательны; параллельность применяется к независимым строкам изображения при старте, а фоновый поток — к генерации карты и подготовке буфера.

Пока не реализовано: чтение `weapons.settings.json` во `ViewModel`, отрисовка исходной травы/толстого контура в `CreatePatch` через `ITerrainAppearanceReadOnly.IsGrass`, камера со скроллингом/зумом, инвентарь, боеприпасы, инструменты, звуковые `.wav`-эффекты, спрайты и удаление мелких изолированных фрагментов земли.
