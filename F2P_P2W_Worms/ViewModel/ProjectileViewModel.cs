/// <summary>
/// Реактивная обёртка (R3) над ProjectileSnapshot для привязки "физичных" снарядов в GameView.xaml.
/// Вычисляет угол поворота снаряда по вектору скорости и форматирует обратный отсчёт гранаты. 
/// </summary>


using System;
using System.Numerics;
using F2P_P2W_Worms.Model.Contracts;
using R3;

namespace F2P_P2W_Worms.ViewModel;

// Реактивная обёртка над ProjectileSnapshot (ракета / граната)
public sealed class ProjectileViewModel : IDisposable
{
   private readonly CompositeDisposable disposables = new();

   public int Id { get; }
   public string WeaponId { get; }

   public BindableReactiveProperty<double> X { get; }
   public BindableReactiveProperty<double> Y { get; }
   public BindableReactiveProperty<double> AngleDegrees { get; }
   public BindableReactiveProperty<bool> HasFuse { get; }
   public BindableReactiveProperty<string> FuseText { get; }

   public ProjectileViewModel(ProjectileSnapshot snapshot)
   {
      Id = snapshot.Id;
      WeaponId = snapshot.WeaponId;

      X = new BindableReactiveProperty<double>(snapshot.Position.X);
      Y = new BindableReactiveProperty<double>(snapshot.Position.Y);
      AngleDegrees = new BindableReactiveProperty<double>(ComputeAngleDegrees(snapshot.Velocity, 0));
      HasFuse = new BindableReactiveProperty<bool>(snapshot.DetonationSecondsRemaining.HasValue);
      FuseText = new BindableReactiveProperty<string>(snapshot.DetonationSecondsRemaining?.ToString() ?? "");

      X.AddTo(disposables);
      Y.AddTo(disposables);
      AngleDegrees.AddTo(disposables);
      HasFuse.AddTo(disposables);
      FuseText.AddTo(disposables);
   }

   public void UpdateFrom(ProjectileSnapshot snapshot)
   {
      X.Value = snapshot.Position.X;
      Y.Value = snapshot.Position.Y;
      AngleDegrees.Value = ComputeAngleDegrees(snapshot.Velocity, AngleDegrees.Value);
      HasFuse.Value = snapshot.DetonationSecondsRemaining.HasValue;
      FuseText.Value = snapshot.DetonationSecondsRemaining?.ToString() ?? "";
   }

   private static double ComputeAngleDegrees(Vector2 velocity, double fallback)
   {
      // Если снаряд почти остановился, сохраняем прошлый угол, чтобы он не дёргался на 0 градусов
      if (velocity.LengthSquared() < 1e-4f) return fallback;
      return Math.Atan2(velocity.Y, velocity.X) * (180.0 / Math.PI);
   }

   public void Dispose() => disposables.Dispose();
}