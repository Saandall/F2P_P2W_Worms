/// <summary>
/// Главное окно приложения (внешняя рамка для GameView).
/// Создаёт GameViewModel, кладёт его в DataContext (его наследуют GameView, TerrainView и TerrainDebugSurface),
/// запускает StartGameAsync() после показа окна и вызывает Dispose() при закрытии.
/// </summary>


using System.Windows;
using F2P_P2W_Worms.ViewModel;

namespace F2P_P2W_Worms.View;

public partial class MainWindow : Window
{
   private readonly GameViewModel gameViewModel = new();

   // Подключает модель представления и начальную загрузку карты
   public MainWindow()
   {
      InitializeComponent();
      DataContext = gameViewModel;
      Loaded += OnLoaded;
   }

   // Генерирует карту после открытия окна и сообщает об ошибках конфигурации
   private async void OnLoaded(object sender, RoutedEventArgs e)
   {
      Loaded -= OnLoaded;
      await gameViewModel.StartGameAsync();
   }

   // Освобождает ресурсы модели представления при закрытии окна
   protected override void OnClosed(EventArgs e)
   {
      gameViewModel.Dispose();
      base.OnClosed(e);
   }
}
