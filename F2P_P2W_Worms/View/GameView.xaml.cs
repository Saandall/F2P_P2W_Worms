/// <summary>
/// Кодовая обвязка игрового экрана (слой View).
/// Крутит таймер (~60 FPS), передаёт нажатия клавиш окна (PreviewKeyDown/Up) в GameViewModel
/// и подписывается через R3 на события из GameViewModel: частичное обновление карты,
/// временные эффекты (трассеры и взрывы на EffectsCanvas) и звуковой сигнал при отказах.
/// Игровые данные не хранит и физику не считает.
/// </summary>


using System;
using System.Diagnostics;
using System.Media;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using System.Collections.Generic;
using System.Windows.Media;
using System.Windows.Shapes;

using F2P_P2W_Worms.Model.Contracts;
using F2P_P2W_Worms.View.Rendering;
using F2P_P2W_Worms.ViewModel;

using R3;

namespace F2P_P2W_Worms.View;

public partial class GameView : UserControl
{
   private readonly DispatcherTimer timer = new();
   private readonly Stopwatch frameClock = new(); // для замера реального времени между кадрами
   private CompositeDisposable viewDisposables = new();

   // Список эффектов
   private readonly List<ActiveEffect> activeEffects = new();
   
   private Window? hostWindow;
   private bool leftHeld;
   private bool rightHeld;

   // Конструктор
   public GameView()
   {
      InitializeComponent();
      timer.Interval = TimeSpan.FromMilliseconds(16);
      timer.Tick += OnTimerTick;
      Loaded += OnLoaded;
      Unloaded += OnUnloaded;
   }

   private void OnLoaded(object sender, RoutedEventArgs e)
   {
      // viewDisposables - корзина для R3 во View
      viewDisposables.Dispose();
      viewDisposables = new CompositeDisposable();

      if (DataContext is GameViewModel vm)
      {
         // Подписка на отказы модели -> звук ошибки
         vm.ActionRejected
            .Subscribe(_ =>
            {
               if (OperatingSystem.IsWindows()) // Без проверки будет предупреждение CA1416
                  SystemSounds.Beep.Play();
            })
            .AddTo(viewDisposables);

         // Подписка на частичное разрушение земли -> обновляем WriteableBitmap
         vm.Events
             .Where(ev => ev is TerrainChanged)
             .Subscribe(ev =>
             {
                var tc = (TerrainChanged)ev;
                if (vm.CurrentTerrain is not { } terrain) return;
                var area = tc.Area;
                byte[] patch = TerrainPixelBuffer.CreatePatch(area.X, area.Y, area.Width, area.Height, terrain.IsSolid);
                TerrainLayer.UpdateArea(new Int32Rect(area.X, area.Y, area.Width, area.Height), patch);
             })
             .AddTo(viewDisposables);

         // Трассер прямого выстрела (пистолет)
         vm.Events
             .Where(ev => ev is RayShotOccurred)
             .Subscribe(ev => SpawnTracer((RayShotOccurred)ev))
             .AddTo(viewDisposables);

         // Вспышка взрыва (базука / граната)
         vm.Events
             .Where(ev => ev is ExplosionOccurred)
             .Subscribe(ev => SpawnExplosion((ExplosionOccurred)ev))
             .AddTo(viewDisposables);

         // Удаление старых эффектов при рестарте
         vm.IsLoading
             .Where(loading => loading)
             .Subscribe(_ => ClearEffects())
             .AddTo(viewDisposables);
      }

      hostWindow = Window.GetWindow(this);
      if (hostWindow is not null)
      {
         hostWindow.PreviewKeyDown += OnWindowKeyDown;
         hostWindow.PreviewKeyUp += OnWindowKeyUp;
      }

      frameClock.Restart();
      timer.Start();
   }

   private void OnUnloaded(object sender, RoutedEventArgs e)
   {
      timer.Stop();
      frameClock.Stop();
      ClearEffects();
      viewDisposables.Dispose();

      if (hostWindow is not null)
      {
         hostWindow.PreviewKeyDown -= OnWindowKeyDown;
         hostWindow.PreviewKeyUp -= OnWindowKeyUp;
         hostWindow = null;
      }
   }

   private void OnTimerTick(object? sender, EventArgs e)
   {
      double dt = frameClock.Elapsed.TotalSeconds;
      frameClock.Restart();

      if (DataContext is GameViewModel vm)
         vm.Tick(dt);
      UpdateEffects(dt);
   }

   private bool aimUpHeld;
   private bool aimDownHeld;

   // Обработка нажатий с клавиатуры
   private void OnWindowKeyDown(object sender, KeyEventArgs e)
   {
      if (DataContext is not GameViewModel vm) return;

      if      (e.Key == Key.A) { leftHeld = true; UpdateMoveDirection(vm); }
      else if (e.Key == Key.D) { rightHeld = true; UpdateMoveDirection(vm); }
      else if (e.Key == Key.W) { aimUpHeld = true; UpdateAimDirection(vm); }
      else if (e.Key == Key.S) { aimDownHeld = true; UpdateAimDirection(vm); }
      else if (e.Key == Key.Space)
      {
         if (!e.IsRepeat) vm.Jump();
         e.Handled = true;
      }
      else if (e.Key == Key.LeftCtrl)
      {
         // !e.IsRepeat важен: чтобы Windows не вызывала AttackPressed много раз при зажатии Ctrl
         if (!e.IsRepeat) vm.AttackPressed();
      }
   }

   private void OnWindowKeyUp(object sender, KeyEventArgs e)
   {
      if (DataContext is not GameViewModel vm) return;

      if (e.Key == Key.A) { leftHeld = false; UpdateMoveDirection(vm); }
      else if (e.Key == Key.D) { rightHeld = false; UpdateMoveDirection(vm); }
      else if (e.Key == Key.W) { aimUpHeld = false; UpdateAimDirection(vm); }
      else if (e.Key == Key.S) { aimDownHeld = false; UpdateAimDirection(vm); }
      else if (e.Key == Key.LeftCtrl)
      {
         vm.AttackReleased();
      }
   }

   private void UpdateMoveDirection(GameViewModel vm)
   {
      int dir = (rightHeld ? 1 : 0) - (leftHeld ? 1 : 0);
      vm.SetMoveDirection(dir);
   }

   private void UpdateAimDirection(GameViewModel vm)
   {
      // В мировых координатах верх — это минус по Y (-1), низ — плюс (+1)
      int dir = (aimDownHeld ? 1 : 0) - (aimUpHeld ? 1 : 0);
      vm.SetAimDirection(dir);
   }

   // "Визуальные" функции
   // Создать трассер выстрела для векторной стрельбы
   private void SpawnTracer(RayShotOccurred shot)
   {
      var line = new Line
      {
         X1 = shot.Origin.X,
         Y1 = shot.Origin.Y,
         X2 = shot.End.X,
         Y2 = shot.End.Y,
         Stroke = Brushes.LightYellow,
         StrokeThickness = 2.5,
         StrokeStartLineCap = PenLineCap.Round,
         StrokeEndLineCap = PenLineCap.Round
      };

      EffectsCanvas.Children.Add(line);
      activeEffects.Add(new ActiveEffect(line, duration: 0.22));
   }

   // Создать круг взрыва
   private void SpawnExplosion(ExplosionOccurred explosion)
   {
      var brush = new RadialGradientBrush
      {
         GradientStops =
        {
            new GradientStop(Colors.White, 0.0),
            new GradientStop(Colors.Yellow, 0.35),
            new GradientStop(Colors.OrangeRed, 0.85),
            new GradientStop(Color.FromArgb(0, 255, 69, 0), 1.0)
        }
      };

      var circle = new Ellipse
      {
         Fill = brush,
         Stroke = new SolidColorBrush(Color.FromArgb(180, 255, 220, 120)),
         StrokeThickness = 1.5
      };

      var fx = new ActiveEffect(circle, duration: 0.35, explosion.Center.X, explosion.Center.Y, explosion.Radius);
      ApplyEffectVisual(fx, progress: 0);

      EffectsCanvas.Children.Add(circle);
      activeEffects.Add(fx);
   }

   // Обновляет состояние эффектов
   // Например убирает те, у которых вышло время
   // или продолжает "анимацию" тех, что ещё не закончились
   private void UpdateEffects(double dt)
   {
      for (int i = activeEffects.Count - 1; i >= 0; i--)
      {
         var fx = activeEffects[i];
         fx.Age += dt;

         if (fx.Age >= fx.Duration)
         {
            EffectsCanvas.Children.Remove(fx.Element);
            activeEffects.RemoveAt(i);
            continue;
         }

         double progress = fx.Age / fx.Duration; // от 0.0 до 1.0
         ApplyEffectVisual(fx, progress);
      }
   }

   // Визуальный эффект для взрыва
   private static void ApplyEffectVisual(ActiveEffect fx, double progress)
   {
      // Квадратичное затухание: вначале вспышка держится ярко, потом быстро тает
      fx.Element.Opacity = 1.0 - progress * progress;

      if (fx.BaseRadius > 0)
      {
         // Расширяем круг от 0.55 до 1.15 радиуса воронки
         double currentRadius = fx.BaseRadius * (0.55 + 0.60 * progress);
         double diameter = currentRadius * 2;
         fx.Element.Width = diameter;
         fx.Element.Height = diameter;
         Canvas.SetLeft(fx.Element, fx.CenterX - currentRadius);
         Canvas.SetTop(fx.Element, fx.CenterY - currentRadius);
      }
   }

   private void ClearEffects()
   {
      foreach (var fx in activeEffects)
         EffectsCanvas.Children.Remove(fx.Element);
      activeEffects.Clear();
   }

   private sealed class ActiveEffect(
       FrameworkElement element,
       double duration,
       double centerX = 0,
       double centerY = 0,
       double baseRadius = 0)
   {
      public FrameworkElement Element { get; } = element;
      public double Duration { get; } = duration;
      public double CenterX { get; } = centerX;
      public double CenterY { get; } = centerY;
      public double BaseRadius { get; } = baseRadius;
      public double Age { get; set; }
   }
}