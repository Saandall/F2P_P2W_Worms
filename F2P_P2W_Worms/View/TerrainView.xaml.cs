using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using F2P_P2W_Worms.ViewModel;

namespace F2P_P2W_Worms.View;

public partial class TerrainView : UserControl
{
    // Создаёт представление поверхности из XAML
    public TerrainView() => InitializeComponent();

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
