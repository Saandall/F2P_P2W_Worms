using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using F2P_P2W_Worms.ViewModel;

namespace F2P_P2W_Worms.View;

public partial class TerrainView : UserControl
{
    private readonly HashSet<Key> pressedKeys = [];
    private readonly HashSet<Key> ignoredKeys = [];
    private int? activeCharacterId;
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

    // Сбрасывает удерживаемые клавиши при передаче управления другому персонажу
    private void SynchronizeActiveCharacter(TerrainViewModel viewModel)
    {
        int? current = viewModel.Snapshot.Value?.ActiveCharacterId;
        if (current == activeCharacterId) return;
        activeCharacterId = current;
        ignoredKeys.UnionWith(pressedKeys);
        pressedKeys.Clear();
        viewModel.ResetInputForDebug();
    }

    // Сохраняет движение и выделяет одиночные нажатия Shift и N
    private void OnKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key is not (Key.A or Key.D or Key.Left or Key.Right or Key.LeftShift or Key.RightShift or Key.N)) return;
        if (ignoredKeys.Contains(e.Key)) { e.Handled = true; return; }
        bool firstPress = pressedKeys.Add(e.Key);
        if (DataContext is TerrainViewModel viewModel)
        {
            UpdateDirection(viewModel);
            if (firstPress && !e.IsRepeat && e.Key is Key.LeftShift or Key.RightShift) viewModel.JumpForDebug();
            if (firstPress && !e.IsRepeat && e.Key == Key.N) viewModel.EndTurnForDebug();
        }
        e.Handled = true;
    }

    // Снимает отпущенную клавишу и пересчитывает направление движения
    private void OnKeyUp(object sender, KeyEventArgs e)
    {
        if (ignoredKeys.Remove(e.Key)) { e.Handled = true; return; }
        if (!pressedKeys.Remove(e.Key)) return;
        if (DataContext is TerrainViewModel viewModel) UpdateDirection(viewModel);
        e.Handled = true;
    }

    // Объединяет буквенные клавиши и стрелки в одно направление
    private void UpdateDirection(TerrainViewModel viewModel)
    {
        bool left = pressedKeys.Contains(Key.A) || pressedKeys.Contains(Key.Left);
        bool right = pressedKeys.Contains(Key.D) || pressedKeys.Contains(Key.Right);
        viewModel.SetMoveDirectionForDebug((right ? 1 : 0) - (left ? 1 : 0));
    }

    // Освобождает удерживаемые команды при переключении окна
    private void OnDeactivated(object? sender, EventArgs e) => ResetInput();

    // Сбрасывает клавиши и отложенное нажатие прыжка
    private void ResetInput()
    {
        pressedKeys.Clear();
        ignoredKeys.Clear();
        if (DataContext is TerrainViewModel viewModel) viewModel.ResetInputForDebug();
    }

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
