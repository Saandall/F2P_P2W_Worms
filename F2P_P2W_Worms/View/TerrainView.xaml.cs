using System.Windows;
using System.Windows.Controls;

namespace F2P_P2W_Worms.View;

public partial class TerrainView : UserControl
{
    // Создаёт представление поверхности из XAML
    public TerrainView() => InitializeComponent();

   // Пробрасывает частичное обновление области после взрывов
   public void UpdateArea(Int32Rect area, byte[] patchPixels) => Surface.UpdateArea(area, patchPixels);
}
