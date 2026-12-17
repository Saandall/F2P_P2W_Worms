# F2P P2W Worms

Учебная локальная 2D-игра в духе Worms. Проект написан на C# для .NET 9 и использует WPF, XAML, MVVM и R3 1.3.1.

Приложение генерирует разрушаемый ландшафт и размещает на нём две команды персонажей. Реализованы:

- Генерация по файловым заготовкам и воспроизведение карты и начальных позиций по Seed
- Сглаженные контуры, заполненная пиксельная маска земли и первоначальный слой травы
- Ходьба, прыжки, столкновения, подъём по небольшим ступенькам и падение
- Урон от высоты падения, здоровье персонажей и его отображение над хитбоксами
- Выбор оружия, прицеливание с клавиатуры и мгновенные выстрелы Hitscan
- Разрушение земли мышью, гибель у нижней границы и передача управления между живыми персонажами
- Отображение карты, персонажей, активного участника и дополнительных слоёв генерации

Баллистические снаряды, взрывы, инвентарь, таймер хода и определение победителя не реализованы.

## Сборка и запуск

Требуются Windows и .NET SDK с поддержкой `net9.0-windows`. В решении один WPF-проект.
Команды выполняются из корня репозитория:

```powershell
dotnet restore F2P_P2W_Worms.sln
dotnet build F2P_P2W_Worms.sln
dotnet run --project F2P_P2W_Worms/F2P_P2W_Worms.csproj
```

В Visual Studio нужно открыть `F2P_P2W_Worms.sln`. При сборке и публикации рядом с приложением размещаются три JSON-файла и заготовки карт.

| Управление | Действие |
| --- | --- |
| A/D или стрелки влево/вправо | Движение активного персонажа |
| Shift | Прыжок по направлению взгляда |
| Стрелки вверх/вниз | Поднять/опустить прицел |
| 1 или NumPad 1 | Выбрать пистолет |
| Escape | Убрать оружие |
| Space | Выстрел |
| N | Передача управления следующему персонажу |
| Левая кнопка мыши | Разрушение земли в радиусе 30 мировых пикселей |

Команды прыжка и передачи управления срабатывают на отдельное нажатие. При потере фокуса удерживаемые клавиши сбрасываются.
Внизу окна отображается фактический Seed. Команды показаны разными цветами, подпись здоровья активного персонажа выделена жёлтым.

## Архитектура и файлы

Model хранит игровой мир и выполняет вычисления. ViewModel читает настройки, передаёт команды в Model и публикует данные для привязок.
View обрабатывает ввод и рисует карту и персонажей средствами WPF.

Основные каталоги:

```text
F2P_P2W_Worms.sln
F2P_P2W_Worms/
  App.xaml
  F2P_P2W_Worms.csproj
  terrain.settings.json
  game.settings.json
  weapons.settings.json
  Model/
    Contracts/
    Game/
    Entities/
    Weapons/
      WeaponsSettings.cs
      HitscanAttack.cs
      WorldRaycast.cs
    Terrain/
      Presets/
  ViewModel/
    TerrainViewModel.cs
  View/
    MainWindow.xaml
    MainWindow.xaml.cs
    TerrainView.xaml
    TerrainView.xaml.cs
    Rendering/
      TerrainPixelBuffer.cs
      TerrainDebugSurface.cs
```

Пути в таблицах указаны относительно каталога `F2P_P2W_Worms`.

| Файл или область | Назначение |
| --- | --- |
| [App.xaml](F2P_P2W_Worms/App.xaml), [View/MainWindow.xaml.cs](F2P_P2W_Worms/View/MainWindow.xaml.cs) | Запуск окна, создание TerrainViewModel, назначение DataContext, начальная загрузка и освобождение ресурсов |
| [Model/Game/GameSession.cs](F2P_P2W_Worms/Model/Game/GameSession.cs) | Единый вход в модель. Create создаёт мир, TrySetMoveDirection, TryJump и TrySetAim принимают команды, Update выполняет физические шаги, GetSnapshot возвращает состояние |
| [Model/Game/GameState.cs](F2P_P2W_Worms/Model/Game/GameState.cs) | Состав команд, активный персонаж и индексы очереди управления |
| [Model/Weapons/WeaponsSettings.cs](F2P_P2W_Worms/Model/Weapons/WeaponsSettings.cs) | WeaponDefinition задаёт параметры оружия, WeaponsSettings.FromJson загружает и проверяет каталог |
| [Model/Weapons/HitscanAttack.cs](F2P_P2W_Worms/Model/Weapons/HitscanAttack.cs), [WorldRaycast.cs](F2P_P2W_Worms/Model/Weapons/WorldRaycast.cs) | Execute вычисляет мгновенный выстрел из центра стрелка; Cast находит ближайший пиксель земли или хитбокс |
| [Model/Entities/Character.cs](F2P_P2W_Worms/Model/Entities/Character.cs) | Идентификаторы, хитбокс, скорость, здоровье, наличие опоры, верхняя точка падения, направление взгляда и прицел |
| [Model/Contracts/](F2P_P2W_Worms/Model/Contracts) | GameSnapshot и CharacterSnapshot, результаты ActionResult, события GameEvent и интерфейсы чтения земли |
| [Model/Terrain/TerrainModel.cs](F2P_P2W_Worms/Model/Terrain/TerrainModel.cs), [TerrainMap.cs](F2P_P2W_Worms/Model/Terrain/TerrainMap.cs) | Малая сетка и исходные результаты генерации, отдельная изменяемая большая маска земли |
| [ViewModel/TerrainViewModel.cs](F2P_P2W_Worms/ViewModel/TerrainViewModel.cs) | GenerateAsync загружает сессию; UpdateForDebug обрабатывает команды и физику; Frame и Snapshot содержат данные представления |
| [View/TerrainView.xaml](F2P_P2W_Worms/View/TerrainView.xaml), [TerrainView.xaml.cs](F2P_P2W_Worms/View/TerrainView.xaml.cs) | Привязки, клавиатура, мышь и источник тиков DispatcherTimer с измерением времени через Stopwatch |
| [View/Rendering/TerrainPixelBuffer.cs](F2P_P2W_Worms/View/Rendering/TerrainPixelBuffer.cs) | TerrainFrame и метод Create для подготовки массива пикселей BGRA |
| [View/Rendering/TerrainDebugSurface.cs](F2P_P2W_Worms/View/Rendering/TerrainDebugSurface.cs) | Создание BitmapSource, масштабирование, перевод координат мыши и отрисовка земли и персонажей |

Model не зависит от WPF и R3. ViewModel получает физическую карту через `ITerrainReadOnly`, а траву и счётчик земли через `ITerrainAppearanceReadOnly`.
Снимки содержат копии состояния персонажей. События `TerrainChanged`, `HealthChanged` и `TurnChanged` сообщают об изменениях модели.

## Последовательность работы

1. `App.xaml` открывает MainWindow. Окно назначает DataContext и при Loaded вызывает `TerrainViewModel.GenerateAsync`.
2. ViewModel асинхронно читает `terrain.settings.json`, `game.settings.json` и `weapons.settings.json`. В `Task.Run` вызывается `GameSession.Create(terrainSettings, gameSettings, weaponsSettings)`.
3. Сессия генерирует карту, создаёт физическую маску и траву, затем размещает полный состав персонажей. Для каждого игрока создаётся заданное число участников, первоначально активен первый персонаж игрока 0.
4. `TerrainPixelBuffer.Create` подготавливает BGRA через `Parallel.For`: каждая итерация записывает свою строку. После `await` ViewModel записывает кадр в Frame, а снимок сессии в Snapshot. Оба свойства используют `BindableReactiveProperty` из R3.
5. WPF-привязки передают данные в TerrainDebugSurface. Обработчик `OnFrameChanged` создаёт BitmapSource в UI-потоке, `OnRender` рисует землю, выбранные слои генерации и прямоугольники персонажей.
6. Клавиатурные команды проходят из View через ViewModel в GameSession. На тиках ViewModel передаёт измеренное время в `Update`, получает новый снимок через `GetSnapshot` и обновляет Snapshot. Изображение земли при этом сохраняется.
7. Щелчок мыши переводится в мировые координаты. `TerrainViewModel.DestroyCircleForDebugAsync` вызывает команду сессии `TryDestroyCircleForDebug`. После `TerrainChanged` в фоне готовится новый буфер земли, затем в UI-потоке обновляется Frame. Один SemaphoreSlim во ViewModel согласует генерацию, разрушение, подготовку буфера и физические тики.
8. При выстреле Model сразу обновляет HP цели и публикует события. ViewModel передаёт RayShotOccurred через R3-свойство ShotTraces, View рисует отрезок около 100 мс. Истечение проверяется на тиках через Stopwatch и не задерживает нанесение урона.

Асинхронность освобождает UI-поток на время чтения файлов и подготовки карты. Параллельные вычисления применяются к независимым строкам изображения.
Физика и заливка BFS выполняются последовательно.

## Основные алгоритмы

| Алгоритм или операция | Назначение и принцип | Реализация |
| --- | --- | --- |
| Прим | Соединяет опорные точки минимальным остовным деревом | `Model/Terrain/TerrainGenerator.cs`, BuildMinimumSpanningTree |
| Брезенхем | Растеризует рёбра каркаса и замкнутые контуры | `Model/Terrain/TerrainGenerator.cs`, RasterizeLine |
| Рост земли | Дополняет заготовку и каркас по четырём соседям с высотными вероятностями; новые клетки добавляются после обхода итерации | `Model/Terrain/TerrainGrowth.cs`, Apply |
| Общие углы | Задаёт соседним клеткам общие вершины со случайными смещениями | `Model/Terrain/TerrainContourBuilder.cs`, CreateSharedCorners |
| Павлидис | Выделяет внешние и внутренние границы бинарной маски | `Model/Terrain/PavlidisContourTracer.cs`, Trace |
| Чайкин | Сглаживает замкнутые контуры срезанием углов; округление выполняется после сглаживания | `Model/Terrain/ChaikinSmoother.cs`, Smooth |
| Луч и Flood Fill через BFS | Один луч определяет материал каждой области по чётности пересечений всех контуров, BFS заполняет её без перехода через границы | `Model/Terrain/TerrainFill.cs`, IsInside и Fill |
| Обрезка низа | Удаляет нижнюю полосу высотой в одну клетку малой сетки | `Model/Terrain/TerrainFill.cs`, TerrainFillResult.CropBottom |
| Трава и разрушение | Локальная нормаль исходного контура определяет верхние поверхности для травы; удаление круга меняет физику и траву только в области попадания | `Model/Terrain/TerrainMap.cs`, CreateGrass и DestroyCircle |
| Размещение | Перемешивает подходящие поверхности и проверяет хитбоксы, опору и дополнительное свободное пространство | `Model/Game/CharacterSpawner.cs`, Spawn |
| Столкновения и Step Up | Проверяет путь по осям отрезками до одного пикселя; при ходьбе допускает небольшой подъём со свободным путём | `Model/Game/CharacterPhysics.cs`, Step и TryStepUp |
| Урон и падение | При приземлении переводит фактическую высоту в урон, уменьшает здоровье и публикует HealthChanged | `Model/Game/CharacterPhysics.cs`, TrackFall; `Model/Game/GameSession.cs`, ApplyDamage и CalculateFallDamage |
| Очередь управления | Чередует команды и выбирает следующего живого персонажа каждой команды | `Model/Game/GameSession.cs`, AdvanceTurn |
| Raycast | Обходит клетки земли методом DDA и сравнивает расстояние с математическими пересечениями прямоугольников персонажей | `Model/Weapons/WorldRaycast.cs`, Cast и TraceTerrain |
| Hitscan | Выполняет один прямой выстрел с дальностью и уроном выбранного описания оружия | `Model/Weapons/HitscanAttack.cs`, Execute; `Model/Game/GameSession.cs`, TryAttackPressed |

Физическая маска земли и маска травы не зависят от цветов изображения.
При разрушении карта не генерируется заново. Трава удаляется вместе с землёй и не образуется на новых стенках кратера.

Позиции персонажей задаются в дробных мировых пикселях от левого верхнего угла хитбокса. X направлен вправо, Y вниз.
При временном упоре в уступ во время подъёма прыжок повторяет попытку продвижения в первоначальном направлении.
Падение начинается при потере опоры, в том числе после разрушения земли. Другие персонажи не служат опорой и не блокируют движение.
`CharacterPhysics.TrackFall` хранит минимальную Y за непрерывное нахождение в воздухе. При приземлении высота равна разности Y приземления и верхней точки.
`GameSession.CalculateFallDamage` вычисляет `max(0, (FallHeight - SafeFallHeight) * FallDamagePerPixel)` и округляет половины вверх.
Внутренний `ApplyDamage` сразу уменьшает HP до значения не ниже нуля и публикует `HealthChanged`. Стены и потолок урона не наносят.
При нулевом здоровье или достижении нижней границы персонаж погибает, остаётся в снимке и перестаёт отображаться и участвовать в физике.
Нижняя граница смертельна и при отключённом уроне от падения. Передача управления после гибели выполняется один раз после обработки всего состава за физический шаг.
Гибель активного персонажа и команда `DebugEndTurn` используют общую очередь управления. Погибшие пропускаются, начатые прыжки и падения продолжаются после переключения.

## Оружие и прицеливание

`TrySelectWeapon(id)` выбирает оружие из каталога, пустая строка убирает его. В новом матче оружие не выбрано.
Выбор сохраняется при передаче хода. Неизвестный Id возвращает `ItemUnavailable` и сохраняет прежний выбор.
`GameSnapshot.SelectedWeaponId` содержит пустую строку при отсутствии оружия, поле SelectedWeaponFireMode в этом случае не используется.

`TrySetAim` принимает конечный мировой угол в радианах и приводит его к диапазону от -π до π.
Направление равно `(cos(angle), sin(angle))`, положительный угол от горизонтали вправо направлен вниз.
Model допускает полуокружность со стороны взгляда, включая оба вертикальных направления.
ViewModel переводит удержание стрелок в угол возвышения от -90° до +90° со скоростью 60°/с, независимо от автоповтора клавиш.
Поворот зеркально переносит прицел с сохранением возвышения. Каждый персонаж хранит собственный угол.
При выбранном оружии белая точка расположена в 30 мировых пикселях от центра активного хитбокса.

`TryAttackPressed` выполняет Hitscan сразу, если живой активный персонаж стоит на земле и ещё не атаковал в этом ходе.
Луч учитывает союзников, исключает стрелка и погибших. При равном расстоянии земля получает приоритет.
DDA проверяет тонкие пиксельные препятствия и клетки при касании угла. За пределами карты остаётся воздух.
Первое препятствие ограничивает луч, при промахе используется полная дальность. Земля от Hitscan не разрушается.
Попадание вызывает общий ApplyDamage. Затем публикуются `RayShotOccurred(origin, end, weaponId)` и один `ShotFired(characterId, weaponId, 1, null)`.
Физическая пуля не создаётся, Projectiles остаётся пустым, состояние заряда выключено.

Успешная атака останавливает ходьбу и устанавливает `HasAttackedThisTurn`, включая промах.
Повторная атака возвращает `AlreadyAttacked`, стрельба в воздухе возвращает `InvalidPhase`.
Некорректная попытка не расходует выстрел. `TryAttackReleased` не стреляет и возвращает успех при наличии активного персонажа.
N сбрасывает признак атаки и предыдущий ввод. Автоматического завершения хода после выстрела нет.

## Конфигурация

[terrain.settings.json](F2P_P2W_Worms/terrain.settings.json) описывается классом `TerrainSettings` в `Model/Terrain/TerrainSettings.cs`.
[game.settings.json](F2P_P2W_Worms/game.settings.json) описывается классом `GameSettings` в `Model/Game/GameSettings.cs`.
Изменения читаются при следующем запуске. Для запуска из IDE редактируются исходные JSON, для готовой сборки используются файлы рядом с exe.

| Параметры | Назначение |
| --- | --- |
| `Width`, `Height`, `AnchorCount` | Размер малой сетки и число опор |
| `Seed`, `PresetSelection`, `PresetName` | Воспроизведение карты и выбор файловой заготовки |
| `Growth` | Число итераций, вероятности роста, верхняя область и нижние стартовые массы |
| `Contours` | Масштаб, смещение общих углов, число сглаживаний и доля среза Чайкина |
| `Grass` | Толщина травы и допустимый угол верхнего склона |
| `ShowDebugLayers` | Показ сетки, каркаса, опор и контуров |
| `Match.CharactersPerPlayer` | Число персонажей у каждого из двух игроков |
| `Character.Width`, `Character.Height`, `Character.MaxHealth` | Размеры хитбокса и начальное здоровье |
| `Character.MoveSpeed`, `Character.JumpHorizontalSpeed`, `Character.JumpVerticalSpeed` | Скорость ходьбы и составляющие скорости прыжка |
| `Character.MaxStepUp` | Максимальная высота ступеньки при ходьбе |
| `Physics.Gravity`, `Physics.FixedTimeStep` | Ускорение падения и фиксированный шаг симуляции |
| `Damage.FallDamageEnabled`, `Damage.SafeFallHeight`, `Damage.FallDamagePerPixel` | Включение урона от падения, безопасная высота и урон за пиксель превышения; по умолчанию true, 60 и 0.1 |
| `Aiming.SpeedDegreesPerSecond` | Конечная положительная скорость прицеливания, по умолчанию 60°/с |
| `Spawn.ClearanceWidthFactor`, `Spawn.ClearanceHeightFactor` | Множители свободной области сверху и по сторонам при размещении |

Параметры высоты и коэффициента урона должны быть конечными неотрицательными числами. При отсутствии раздела Damage используются значения по умолчанию.

[weapons.settings.json](F2P_P2W_Worms/weapons.settings.json) содержит обязательный массив Weapons.
Каждый WeaponDefinition задаёт уникальный Id, непустой Name, FireMode, положительный целочисленный Damage и конечную положительную Range в мировых пикселях.
Id различаются с учётом регистра и состоят из латинских букв, цифр, `_` и `-`. Поддерживается режим `StraightRaycast`.
В комплект входит `pistol` с уроном 25 HP и дальностью 400 px. Несколько описаний могут использовать общий алгоритм с разными параметрами.
Старые перегрузки GameSession.Create сохранены и используют стандартный каталог с пистолетом.
Для своего каталога используется `GameSession.Create(terrainSettings, gameSettings, weaponsSettings)`, где weaponsSettings загружается через `WeaponsSettings.FromJson(json)`.

При текущих Width = 40, Height = 20 и UpscaleFactor = 30 полный контур имеет размер 1200 x 600 пикселей.
После обрезки физическая маска имеет размер 1200 x 570. Масштабирование окна не меняет мировые координаты.

Числовой Seed, включая 0, определяет заготовку, землю и начальные позиции персонажей.
При `Seed = null` режим Random выбирает случайный вариант, Fixed подбирает вариант заданного PresetName.
Для воспроизведения нужны те же настройки, имена и содержимое заготовок, версия .NET и алгоритмы.
Приложение не записывает сгенерированный Seed обратно в JSON.

Файлы `hills.txt`, `plateau.txt` и `valley.txt` находятся в [Model/Terrain/Presets](F2P_P2W_Worms/Model/Terrain/Presets).
Строки задают Y, символы задают X: 0 означает воздух, 1 землю. Размер файла должен совпадать с Width и Height, внешняя рамка должна быть пустой.
Генератор проверяет все заготовки до выбора. Если подходящих мест для полного состава персонажей не найдено, создание сессии завершается ошибкой.

Фактический Seed, параметры, результаты и ошибки генерации дописываются в `%LOCALAPPDATA%/F2P_P2W_Worms/Logs/terrain.log`.
