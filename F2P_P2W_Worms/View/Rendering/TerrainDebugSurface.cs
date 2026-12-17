using System.Diagnostics;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using F2P_P2W_Worms.Model.Contracts;
using F2P_P2W_Worms.Model.Terrain;

namespace F2P_P2W_Worms.View.Rendering;

// Показывает большую маску земли с отладочными слоями каркаса и сетки
public sealed class TerrainDebugSurface : FrameworkElement
{
    private static readonly Brush BackgroundBrush = FrozenBrush("#595959");
    private static readonly Pen GridPen = FrozenPen(FrozenBrush("#333333"), 0.5);
    private static readonly Pen EdgePen = FrozenPen(Brushes.Black, 1);
    private BitmapSource? terrainImage;
    private static readonly Brush FirstTeamBrush = FrozenBrush("#E07569");
    private static readonly Brush SecondTeamBrush = FrozenBrush("#6DAFE0");
    private static readonly Typeface HealthTypeface = new("Segoe UI");
    private static readonly Pen FacingPen = FrozenPen(Brushes.White, 2);
    private static readonly Pen ShotPen = FrozenPen(Brushes.White, 1);

    public static readonly DependencyProperty ShotTracesProperty = DependencyProperty.Register(
        nameof(ShotTraces), typeof(IReadOnlyList<RayShotOccurred>), typeof(TerrainDebugSurface),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public IReadOnlyList<RayShotOccurred>? ShotTraces
    {
        get => (IReadOnlyList<RayShotOccurred>?)GetValue(ShotTracesProperty);
        set => SetValue(ShotTracesProperty, value);
    }

    public static readonly DependencyProperty SnapshotProperty = DependencyProperty.Register(
        nameof(Snapshot), typeof(GameSnapshot), typeof(TerrainDebugSurface),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public GameSnapshot? Snapshot
    {
        get => (GameSnapshot?)GetValue(SnapshotProperty);
        set => SetValue(SnapshotProperty, value);
    }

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
        RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.NearestNeighbor);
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
        dc.DrawRectangle(BackgroundBrush, null, new Rect(RenderSize));
        if (Frame is not { } frame || terrainImage is null || ActualWidth <= 0 || ActualHeight <= 0) return;
        var terrain = frame.Terrain;
        var contour = terrain.ContourMap!;
        // Масштаб пикселя определяется полной маской, удалённая полоса остаётся фоном
        double pixelWidth = ActualWidth / contour.Width;
        double pixelHeight = ActualHeight / contour.Height;
        var bounds = GetMapBounds(frame);
        dc.DrawImage(terrainImage, bounds);
        if (frame.ShowDebugLayers)
        {
            dc.PushClip(new RectangleGeometry(bounds));
            double cellWidth = pixelWidth * contour.Width / terrain.Width;
            double cellHeight = pixelHeight * contour.Height / terrain.Height;
            for (int x = 0; x <= terrain.Width; x++)
                dc.DrawLine(GridPen, new Point(bounds.X + x * cellWidth, bounds.Top), new Point(bounds.X + x * cellWidth, bounds.Bottom));
            for (int y = 0; y <= terrain.Height; y++)
                dc.DrawLine(GridPen, new Point(bounds.Left, bounds.Y + y * cellHeight), new Point(bounds.Right, bounds.Y + y * cellHeight));

            // Переводит координаты опоры в центр экранной клетки
            Point Center(GridPoint point) => new(bounds.X + (point.X + 0.5) * cellWidth, bounds.Y + (point.Y + 0.5) * cellHeight);
            foreach (var edge in terrain.Edges)
                dc.DrawLine(EdgePen, Center(terrain.Anchors[edge.StartIndex]), Center(terrain.Anchors[edge.EndIndex]));
            dc.Pop();
        }
        DrawCharacters(dc, bounds, pixelWidth, pixelHeight);
        DrawWeapons(dc, bounds, pixelWidth, pixelHeight);
        DrawProjectiles(dc, bounds, pixelWidth, pixelHeight);
        DrawTurnTimer(dc);
    }

    // Показывает оставшееся активное время целыми секундами без ограничения числа разрядов
    private void DrawTurnTimer(DrawingContext dc)
    {
        if (Snapshot is not { Phase: MatchPhase.TurnActive, ActiveCharacterId: not null } snapshot) return;
        string seconds = Math.Ceiling(snapshot.TurnSecondsRemaining).ToString("0", CultureInfo.InvariantCulture);
        var text = new FormattedText(seconds, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
            HealthTypeface, 18, Brushes.White, VisualTreeHelper.GetDpi(this).PixelsPerDip);
        dc.DrawText(text, new Point(Math.Max(0, ActualWidth - text.Width - 8), 8));
    }

    // Рисует снаряды, целый отсчёт детонации и полоску текущего заряда
    private void DrawProjectiles(DrawingContext dc, Rect bounds, double pixelWidth, double pixelHeight)
    {
        if (Snapshot is not { } snapshot) return;
        foreach (var projectile in snapshot.Projectiles)
        {
            var point = new Point(bounds.X + projectile.Position.X * pixelWidth, bounds.Y + projectile.Position.Y * pixelHeight);
            dc.DrawEllipse(projectile.WeaponId == "grenade" ? Brushes.LightGreen : Brushes.Orange, null, point, 3, 3);
            if (projectile.DetonationSecondsRemaining is { } seconds)
            {
                var text = new FormattedText(seconds.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture,
                    FlowDirection.LeftToRight, HealthTypeface, 12, Brushes.White, VisualTreeHelper.GetDpi(this).PixelsPerDip);
                dc.DrawText(text, new Point(point.X - text.Width / 2, point.Y - text.Height - 5));
            }
        }
        if (!snapshot.IsShotCharging || snapshot.Characters.FirstOrDefault(c => c.Id == snapshot.ActiveCharacterId && c.IsAlive) is not { } body) return;
        double x = bounds.X + (body.Position.X + body.Size.X / 2) * pixelWidth - 18;
        double y = bounds.Y + (body.Position.Y + body.Size.Y) * pixelHeight + 4;
        dc.DrawRectangle(Brushes.Black, null, new Rect(x, y, 36, 4));
        dc.DrawRectangle(Brushes.Gold, null, new Rect(x, y, 36 * snapshot.ShotCharge01, 4));
    }

    // Рисует точку прицела и временные отрезки выстрелов в мировых координатах
    private void DrawWeapons(DrawingContext dc, Rect bounds, double pixelWidth, double pixelHeight)
    {
        Point Screen(System.Numerics.Vector2 point) => new(bounds.X + point.X * pixelWidth, bounds.Y + point.Y * pixelHeight);
        if (Snapshot is { SelectedWeaponId.Length: > 0 } snapshot &&
            snapshot.Characters.FirstOrDefault(c => c.Id == snapshot.ActiveCharacterId && c.IsAlive) is { } character)
        {
            var origin = character.Position + character.Size / 2;
            var target = origin + new System.Numerics.Vector2(MathF.Cos(character.AimAngleRadians), MathF.Sin(character.AimAngleRadians)) * 30;
            dc.DrawEllipse(Brushes.White, null, Screen(target), 2, 2);
        }
        if (ShotTraces is not { } traces) return;
        foreach (var shot in traces) dc.DrawLine(ShotPen, Screen(shot.Origin), Screen(shot.End));
    }

    // Рисует живые хитбоксы команд и текущее здоровье над ними
    private void DrawCharacters(DrawingContext dc, Rect bounds, double pixelWidth, double pixelHeight)
    {
        if (Snapshot is not { } snapshot) return;
        foreach (var character in snapshot.Characters)
        {
            if (!character.IsAlive) continue;
            var rectangle = new Rect(bounds.X + character.Position.X * pixelWidth,
                bounds.Y + character.Position.Y * pixelHeight, character.Size.X * pixelWidth, character.Size.Y * pixelHeight);
            dc.DrawRectangle(character.PlayerId == 0 ? FirstTeamBrush : SecondTeamBrush, null, rectangle);
            double eyeX = character.FacingRight ? rectangle.Right - rectangle.Width / 4 : rectangle.Left + rectangle.Width / 4;
            dc.DrawLine(FacingPen, new Point(eyeX, rectangle.Top + rectangle.Height / 4),
                new Point(eyeX, rectangle.Top + rectangle.Height / 2));
            var health = new FormattedText(character.Health.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture,
                FlowDirection.LeftToRight, HealthTypeface, 12,
                character.Id == snapshot.ActiveCharacterId ? Brushes.Yellow : Brushes.White, VisualTreeHelper.GetDpi(this).PixelsPerDip);
            dc.DrawText(health, new Point(rectangle.X + (rectangle.Width - health.Width) / 2, rectangle.Top - health.Height - 2));
        }
    }

    // Сохраняет масштаб карты и делит свободную высоту поровну между верхом и низом
    private Rect GetMapBounds(TerrainFrame frame)
    {
        double width = frame.Map.Width * ActualWidth / frame.Terrain.ContourMap!.Width;
        double height = frame.Map.Height * ActualHeight / frame.Terrain.ContourMap.Height;
        return new Rect(0, (ActualHeight - height) / 2, width, height);
    }

    // Переводит позицию внутри рисунка в мировые пиксели и исключает поля
    public bool TryGetWorldPixel(Point position, out GridPoint point)
    {
        point = default;
        if (Frame is not { } frame || ActualWidth <= 0 || ActualHeight <= 0 ||
            !double.IsFinite(position.X) || !double.IsFinite(position.Y)) return false;
        var bounds = GetMapBounds(frame);
        if (position.X < bounds.Left || position.X >= bounds.Right ||
            position.Y < bounds.Top || position.Y >= bounds.Bottom) return false;
        int x = Math.Min(frame.Map.Width - 1, (int)Math.Floor((position.X - bounds.Left) * frame.Map.Width / bounds.Width));
        int y = Math.Min(frame.Map.Height - 1, (int)Math.Floor((position.Y - bounds.Top) * frame.Map.Height / bounds.Height));
        point = new GridPoint(x, y);
        return true;
    }

    // Создаёт WPF-изображение в UI-потоке из подготовленного в фоне массива
    private static void OnFrameChanged(DependencyObject sender, DependencyPropertyChangedEventArgs args)
    {
        var surface = (TerrainDebugSurface)sender;
        surface.Dispatcher.VerifyAccess();
        surface.terrainImage = null;
        if (args.NewValue is not TerrainFrame frame) return;
        var map = frame.Map;
        var timer = Stopwatch.StartNew();
        var image = BitmapSource.Create(map.Width, map.Height, 96, 96,
            PixelFormats.Bgra32, null, frame.Pixels, checked(map.Width * 4));
        image.Freeze();
        surface.terrainImage = image;
        timer.Stop();
        Trace.WriteLine($"Terrain: fill {frame.Terrain.FilledMap!.Duration.TotalMilliseconds:F3} ms; buffer {frame.BufferDuration.TotalMilliseconds:F3} ms; WPF image {timer.Elapsed.TotalMilliseconds:F3} ms");
    }

    // Создаёт неизменяемую кисть для повторного использования при отрисовке
    private static Brush FrozenBrush(string color)
    {
        var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));
        brush.Freeze();
        return brush;
    }

    // Создаёт неизменяемое перо для повторной отрисовки
    private static Pen FrozenPen(Brush brush, double thickness)
    {
        var pen = new Pen(brush, thickness);
        pen.Freeze();
        return pen;
    }
}
