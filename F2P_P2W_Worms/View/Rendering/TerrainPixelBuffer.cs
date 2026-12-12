using F2P_P2W_Worms.Model.Terrain;

namespace F2P_P2W_Worms.View.Rendering;

// Готовые данные кадра без объектов WPF
public sealed record TerrainFrame(TerrainModel Terrain, byte[] Pixels, bool ShowDebugLayers, TimeSpan BufferDuration);

// Готовит цветовой буфер большой маски обычными массивами
public static class TerrainPixelBuffer
{
   private const uint LandColor = 0xFF4E9D3C;
   private const uint SkeletonColor = 0xFF00A1B5;
   private const uint AnchorColor = 0xFF087FA3;
   private const uint OutlineColor = 0xFFFFFFFF;

   // Записывает строки BGRA независимо, последовательно или через Parallel.For
   public static byte[] Create(TerrainModel terrain, bool showDebugLayers = true, bool parallel = true)
   {
      ArgumentNullException.ThrowIfNull(terrain);
      var filled = terrain.FilledMap ?? throw new ArgumentException("Не задана большая маска земли.", nameof(terrain));
      var contour = terrain.ContourMap ?? throw new ArgumentException("Не задана маска контуров.", nameof(terrain));
      int width = filled.Width, height = filled.Height;
      int stride = checked(width * 4);
      var pixels = new byte[checked(stride * height)];
      var skeleton = new bool[terrain.Width, terrain.Height];
      var anchors = new bool[terrain.Width, terrain.Height];
      if (showDebugLayers)
      {
         foreach (var point in terrain.Anchors) skeleton[point.X, point.Y] = anchors[point.X, point.Y] = true;
         foreach (var edge in terrain.Edges)
            TerrainGenerator.RasterizeLine(skeleton, terrain.Anchors[edge.StartIndex], terrain.Anchors[edge.EndIndex]);
      }

      if (parallel) Parallel.For(0, height, WriteRow);
      else for (int y = 0; y < height; y++) WriteRow(y);
      return pixels;

      // Читает неизменяемые маски и записывает только собственную строку буфера
      void WriteRow(int y)
      {
         for (int x = 0; x < width; x++)
         {
            if (!filled.IsSolid(x, y)) continue;
            uint color = LandColor;
            if (showDebugLayers)
            {
               int cellX = x * terrain.Width / width, cellY = y * terrain.Height / height;
               if (skeleton[cellX, cellY]) color = SkeletonColor;
               if (anchors[cellX, cellY]) color = AnchorColor;
            }
            if (contour.IsOutline(x, y)) color = OutlineColor;
            int index = y * stride + x * 4;
            pixels[index] = (byte)color;
            pixels[index + 1] = (byte)(color >> 8);
            pixels[index + 2] = (byte)(color >> 16);
            pixels[index + 3] = (byte)(color >> 24);
         }
      }
   }

   // функция частичной покраски. Перекрашивается только изменённая часть
   // Работает похожим образом, используем BGRA-буфер
   public static byte[] CreatePatch(int startX, int startY, int width, int height, Func<int, int, bool> isSolid)
   {
      // startX, startY - координаты левого верхнего угла перекрашиваемой области. Координаты относительно всего окна
      // localX, localY - координаты внутри перекрашиваемой области
      // worldX, worldY - мировые координаты относительно всего окна
      int stride = checked(width * 4); // горизонтальная ширина на 4 байта (на 1 пиксель)
      var pixels = new byte[checked(stride * height)]; 

      for (int localY = 0; localY < height; localY++)
      {
         int worldY = startY + localY;
         for (int localX = 0; localX < width; localX++)
         {
            int worldX = startX + localX;

            // Если в этой точке пусто — оставляем прозрачность (0,0,0,0)
            if (!isSolid(worldX, worldY)) continue;

            uint color = LandColor;

            // Если соседний пиксель пустой — значит это край воронки. Его красим как контур
            if (!isSolid(worldX, worldY - 1) || !isSolid(worldX, worldY + 1) ||
                !isSolid(worldX - 1, worldY) || !isSolid(worldX + 1, worldY))
            {
               color = OutlineColor;
            }

            int index = localY * stride + localX * 4;
            pixels[index] = (byte)color;
            pixels[index + 1] = (byte)(color >> 8);
            pixels[index + 2] = (byte)(color >> 16);
            pixels[index + 3] = (byte)(color >> 24);
         }
      }

      return pixels;
   }
}
