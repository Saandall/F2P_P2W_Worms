/// <summary>
/// Главный WPF-элемент отрисовки карты (используется внутри TerrainView).
/// Принимает готовый BGRA-буфер из TerrainFrame в живой WriteableBitmap, применяет частичные
/// обновления (UpdateArea / WritePixels), рисует карту с чётким масштабированием NearestNeighbor
/// и опциональную отладочную сетку/граф. Цвета пикселей сам не вычисляет (это делает TerrainPixelBuffer).
/// </summary>


using System.Diagnostics;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using F2P_P2W_Worms.Model.Terrain;

namespace F2P_P2W_Worms.View.Rendering;

// Показывает большую маску земли с отладочными слоями каркаса и сетки
public sealed class TerrainDebugSurface : FrameworkElement
{
   private static readonly Brush BackgroundBrush = FrozenBrush("#595959");
   private static readonly Pen GridPen = FrozenPen(FrozenBrush("#333333"), 0.5);
   private static readonly Pen EdgePen = FrozenPen(Brushes.Black, 1);
   //private BitmapSource? terrainImage;
   private WriteableBitmap? terrainImage;

   public static readonly DependencyProperty FrameProperty = DependencyProperty.Register(
        nameof(Frame), typeof(TerrainFrame), typeof(TerrainDebugSurface),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender, OnFrameChanged));


   public TerrainFrame? Frame
   {
      get => (TerrainFrame?)GetValue(FrameProperty);
      set => SetValue(FrameProperty, value);
   }


   // Ограничивает рисунок областью элемента и сохраняет чёткость растровой маски
   public TerrainDebugSurface()
   {
      ClipToBounds = true;
      RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.NearestNeighbor); // режим пиксель-арта. Без него лесенок не будет, всё будет сглаженным
   }


   // Обновляет размеры отладочных клеток при изменении области окна
   protected override void OnRenderSizeChanged(SizeChangedInfo sizeInfo)
   {
      base.OnRenderSizeChanged(sizeInfo);
      InvalidateVisual();
   }


   // Рисует готовую большую маску и необязательные линии отладочной сетки
   protected override void OnRender(DrawingContext dc)
   {
      base.OnRender(dc);
      dc.DrawRectangle(BackgroundBrush, null, new Rect(RenderSize)); // Закрашивает фон в соответствующий цвет
      if (Frame is not { } frame || terrainImage is null || ActualWidth <= 0 || ActualHeight <= 0) return;
      dc.DrawImage(terrainImage, new Rect(RenderSize)); // отрисовывает картинку, сделанну по пикселям в OnFrameChanged. Растягивается под размер окна
      if (!frame.ShowDebugLayers) return;

      var terrain = frame.Terrain;
      double cellWidth = ActualWidth / terrain.Width;
      double cellHeight = ActualHeight / terrain.Height;
      for (int x = 0; x <= terrain.Width; x++)
         dc.DrawLine(GridPen, new Point(x * cellWidth, 0), new Point(x * cellWidth, ActualHeight));
      for (int y = 0; y <= terrain.Height; y++)
         dc.DrawLine(GridPen, new Point(0, y * cellHeight), new Point(ActualWidth, y * cellHeight));

      // Переводит координаты опоры в центр экранной клетки
      Point Center(GridPoint point) => new((point.X + 0.5) * cellWidth, (point.Y + 0.5) * cellHeight);
      foreach (var edge in terrain.Edges)
         dc.DrawLine(EdgePen, Center(terrain.Anchors[edge.StartIndex]), Center(terrain.Anchors[edge.EndIndex]));
   }


   // Создаёт WPF-изображение в UI-потоке из подготовленного в фоне массива
   private static void OnFrameChanged(DependencyObject sender, DependencyPropertyChangedEventArgs args)
   {
      var surface = (TerrainDebugSurface)sender;
      surface.Dispatcher.VerifyAccess();
      surface.terrainImage = null;
      if (args.NewValue is not TerrainFrame frame) return;

      var filled = frame.Terrain.FilledMap!;
      var timer = Stopwatch.StartNew();

      //var image = BitmapSource.Create(filled.Width, filled.Height, 96, 96,
      //PixelFormats.Bgra32, null, frame.Pixels, checked(filled.Width * 4)); // функция берёт массив пикселей из TerrainPixelBuffer и делает из них картинку

      // Создание изменяемого буфера вместо замороженного BitmapSource.
      // wb не Wildberries, а WriteableBitmap
      var wb = new WriteableBitmap(filled.Width, filled.Height, 96, 96, PixelFormats.Bgra32, null);

      // Заливка начальных пикселей целиком (единожды при старте)
      wb.WritePixels(
          new Int32Rect(0, 0, filled.Width, filled.Height),
          frame.Pixels,
          checked(filled.Width * 4),
          0);
      //image.Freeze();
      surface.terrainImage = wb;

      timer.Stop();
      Trace.WriteLine($"Terrain: fill {filled.Duration.TotalMilliseconds:F3} ms; buffer {frame.BufferDuration.TotalMilliseconds:F3} ms; WPF image {timer.Elapsed.TotalMilliseconds:F3} ms");
   }


   // Точечное обновление только изменённого участка карты,
   // например условным взрывом 
   public void UpdateArea(Int32Rect area, byte[] patchPixels)
   {
      Dispatcher.VerifyAccess();
      if (terrainImage is null || area.Width <= 0 || area.Height <= 0) return;

      int stride = checked(area.Width * 4); // количество байт, которые нужны на одну горизонтальную строку пикселей
      terrainImage.WritePixels(area, patchPixels, stride, 0);
      // area - перерисовываемый участок
      // patchPixels - массив байтов для перерисовываемого участка
      // stride - ширина только перерисованного участка

      // Вызов обновления изменённого участка
      InvalidateVisual();
   }


   // Создаёт неизменяемую кисть для повторного использования при отрисовке
   private static Brush FrozenBrush(string color)
   {
      var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));
      brush.Freeze(); // фиксируем неизменность
      return brush;
   }


   // Создаёт неизменяемое перо для повторной отрисовки
   private static Pen FrozenPen(Brush brush, double thickness)
   {
      var pen = new Pen(brush, thickness);
      pen.Freeze(); // фиксируем неизменность
      return pen;
   }
}
