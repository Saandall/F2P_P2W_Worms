using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using F2P_P2W_Worms.ViewModel;

namespace F2P_P2W_Worms.View;

public partial class TerrainView : UserControl
{
    private readonly Stopwatch clock = new();
    private readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromMilliseconds(16) };
    private Window? owner;

    // Создаёт представление поверхности из XAML
    public TerrainView()
    {
        InitializeComponent();
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
        timer.Tick += OnTick;
    }

    // Подключает клавиатуру окна и источник измеренных интервалов времени
    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        owner = Window.GetWindow(this);
        if (owner is not null)
        {
            owner.PreviewKeyDown += OnKeyDown;
            owner.PreviewKeyUp += OnKeyUp;
            owner.Deactivated += OnDeactivated;
        }
        clock.Restart();
        timer.Start();
    }

    // Отключает таймер и обработчики окна при закрытии представления
    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        timer.Stop();
        clock.Stop();
        ResetInput();
        if (owner is null) return;
        owner.PreviewKeyDown -= OnKeyDown;
        owner.PreviewKeyUp -= OnKeyUp;
        owner.Deactivated -= OnDeactivated;
        owner = null;
    }

    // Передаёт фактическое прошедшее время в последовательное обновление модели
    private void OnTick(object? sender, EventArgs e)
    {
        double seconds = clock.Elapsed.TotalSeconds;
        clock.Restart();
        if (DataContext is not TerrainViewModel viewModel) return;
        viewModel.UpdateForDebug(seconds);
        SynchronizeActiveCharacter(viewModel);
    }

    // Согласует ввод модели представления с текущим активным персонажем
    private void SynchronizeActiveCharacter(TerrainViewModel viewModel) => viewModel.SynchronizeInputForDebug();

    // Передаёт нажатие клавиши модели представления
    private void OnKeyDown(object sender, KeyEventArgs e)
    {
        if (DataContext is TerrainViewModel viewModel && viewModel.HandleKeyForDebug(e.Key, true, e.IsRepeat)) e.Handled = true;
    }

    // Передаёт отпускание клавиши модели представления
    private void OnKeyUp(object sender, KeyEventArgs e)
    {
        if (DataContext is TerrainViewModel viewModel && viewModel.HandleKeyForDebug(e.Key, false, false)) e.Handled = true;
    }

    // Освобождает удерживаемые команды при переключении окна
    private void OnDeactivated(object? sender, EventArgs e) => ResetInput();

    // Сбрасывает клавиши и отложенное нажатие прыжка
    private void ResetInput()
    {
        if (DataContext is TerrainViewModel viewModel) viewModel.ResetInputForDebug();
    }

    // Создаёт новую сессию и сохраняет меню результата при ошибке генерации
    private async void OnRestart(object sender, RoutedEventArgs e)
    {
        if (DataContext is not TerrainViewModel viewModel) return;
        try { await viewModel.GenerateAsync(); }
        catch (Exception error)
        {
            MessageBox.Show($"Не удалось создать карту.\n{error.Message}",
                "Ошибка генерации", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        clock.Restart();
    }

    // Закрывает игровое окно с обычным освобождением его ресурсов
    private void OnExit(object sender, RoutedEventArgs e) => Window.GetWindow(this)?.Close();

    // Передаёт отладочный щелчок в мировых координатах модели представления
    private async void OnTerrainMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (DataContext is not TerrainViewModel viewModel ||
            !Surface.TryGetWorldPixel(e.GetPosition(Surface), out var point)) return;
        e.Handled = true;
        try { await viewModel.DestroyCircleForDebugAsync(point.X, point.Y); }
        catch (Exception error)
        {
            MessageBox.Show($"Не удалось разрушить землю.\n{error.Message}",
                "Ошибка разрушения", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }
}
