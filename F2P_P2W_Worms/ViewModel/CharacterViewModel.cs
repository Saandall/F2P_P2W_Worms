/// <summary>
/// Реактивная обёртка (R3) над CharacterSnapshot для привязки одного персонажа в GameView.xaml.
/// Переводит угол прицела из радиан в градусы и передаёт состояние заряда только активному персонажу.
/// </summary>

using F2P_P2W_Worms.Model.Contracts;
using R3;

namespace F2P_P2W_Worms.ViewModel;

// Реактивная обертка над CharacterSnapshot для привязки в XAML
public sealed class CharacterViewModel : IDisposable
{
   private readonly CompositeDisposable disposables = new();

   public int Id { get; }
   public int PlayerId { get; }

   public BindableReactiveProperty<double> X { get; }
   public BindableReactiveProperty<double> Y { get; }
   public BindableReactiveProperty<double> Width { get; }
   public BindableReactiveProperty<double> Height { get; }
   public BindableReactiveProperty<int> Health { get; }
   public BindableReactiveProperty<bool> IsAlive { get; }
   public BindableReactiveProperty<double> AimAngleDegrees { get; }
   public BindableReactiveProperty<bool> FacingRight { get; }
   public BindableReactiveProperty<bool> IsActive { get; }
   public BindableReactiveProperty<bool> IsCharging { get; }
   public BindableReactiveProperty<float> Charge01 { get; }

   // Конструктор
   public CharacterViewModel(CharacterSnapshot snapshot, bool isActive)
   {
      Id = snapshot.Id;
      PlayerId = snapshot.PlayerId;

      X = new BindableReactiveProperty<double>(snapshot.Position.X);
      Y = new BindableReactiveProperty<double>(snapshot.Position.Y);
      Width = new BindableReactiveProperty<double>(snapshot.Size.X);
      Height = new BindableReactiveProperty<double>(snapshot.Size.Y);
      Health = new BindableReactiveProperty<int>(snapshot.Health);
      IsAlive = new BindableReactiveProperty<bool>(snapshot.IsAlive);
      AimAngleDegrees = new BindableReactiveProperty<double>(RadiansToDegrees(snapshot.AimAngleRadians));
      FacingRight = new BindableReactiveProperty<bool>(snapshot.FacingRight);
      IsActive = new BindableReactiveProperty<bool>(isActive);
      IsCharging = new BindableReactiveProperty<bool>(false);
      Charge01 = new BindableReactiveProperty<float>(0f);

      // R3. Кладем все свойства в одну корзину для удобной очистки при рестарте
      X.AddTo(disposables);
      Y.AddTo(disposables);
      Width.AddTo(disposables);
      Height.AddTo(disposables);
      Health.AddTo(disposables);
      IsAlive.AddTo(disposables);
      AimAngleDegrees.AddTo(disposables);
      FacingRight.AddTo(disposables);
      IsActive.AddTo(disposables);
      IsCharging.AddTo(disposables);
      Charge01.AddTo(disposables);
   }

   // Обновляет значения из очередного снимка кадра (GetSnapshot)
   public void UpdateFrom(CharacterSnapshot snapshot, bool isActive, bool isCharging = false, float charge01 = 0f)
   {
      X.Value = snapshot.Position.X;
      Y.Value = snapshot.Position.Y;
      Width.Value = snapshot.Size.X;
      Height.Value = snapshot.Size.Y;
      Health.Value = snapshot.Health;
      IsAlive.Value = snapshot.IsAlive;
      AimAngleDegrees.Value = RadiansToDegrees(snapshot.AimAngleRadians);
      FacingRight.Value = snapshot.FacingRight;
      IsActive.Value = isActive;
      IsCharging.Value = isActive && isCharging;
      Charge01.Value = isActive ? charge01 : 0f;
   }

   // Model дуамет в радианах, а для WPF (XAML) нужны градусы
   private static double RadiansToDegrees(float radians) => radians * (180.0 / Math.PI);

   public void Dispose() => disposables.Dispose();
}
