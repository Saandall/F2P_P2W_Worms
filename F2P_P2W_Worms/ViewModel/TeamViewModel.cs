/// <summary>
/// Реактивная обёртка (R3) над TeamSnapshot для нижней панели общего здоровья команд.
/// Хранит суммарное и максимальное HP в double (для ProgressBar), подпись живых/всего и флаг активности хода.
/// </summary>

using System;
using F2P_P2W_Worms.Model.Contracts;
using R3;

namespace F2P_P2W_Worms.ViewModel;

// Реактивная обёртка над TeamSnapshot для общей полоски здоровья команды
public sealed class TeamViewModel : IDisposable
{
   private readonly CompositeDisposable disposables = new();

   public int PlayerId { get; }
   public string TeamName { get; }

   public BindableReactiveProperty<double> TotalHealth { get; }
   public BindableReactiveProperty<double> MaxHealth { get; }
   public BindableReactiveProperty<string> HealthText { get; }
   public BindableReactiveProperty<bool> IsActive { get; }

   public TeamViewModel(TeamSnapshot snapshot, bool isActive)
   {
      PlayerId = snapshot.PlayerId;
      TeamName = $"Команда {snapshot.PlayerId + 1}";

      TotalHealth = new BindableReactiveProperty<double>(snapshot.TotalHealth);
      MaxHealth = new BindableReactiveProperty<double>(snapshot.MaxHealth);
      HealthText = new BindableReactiveProperty<string>(FormatHealth(snapshot));
      IsActive = new BindableReactiveProperty<bool>(isActive);

      TotalHealth.AddTo(disposables);
      MaxHealth.AddTo(disposables);
      HealthText.AddTo(disposables);
      IsActive.AddTo(disposables);
   }

   public void UpdateFrom(TeamSnapshot snapshot, bool isActive)
   {
      TotalHealth.Value = snapshot.TotalHealth;
      MaxHealth.Value = snapshot.MaxHealth;
      HealthText.Value = FormatHealth(snapshot);
      IsActive.Value = isActive;
   }

   // Например: "275 / 300  (3/3)"
   // Сколько ХП / Макс. ХП (Живых/Всего было)
   private static string FormatHealth(TeamSnapshot s) =>
       $"{s.TotalHealth} / {s.MaxHealth}  ({s.AliveCharacters}/{s.TotalCharacters})";

   public void Dispose() => disposables.Dispose();
}