using System.Numerics;
using F2P_P2W_Worms.Model.Contracts;
using F2P_P2W_Worms.Model.Entities;

namespace F2P_P2W_Worms.Model.Game;

// Подбирает свободные поверхности и размещает полный состав двух команд
internal static class CharacterSpawner
{
    private const int MaxAttempts = 32;

    // Перемешивает стабильный список подходящих поверхностей и проверяет расстояния
    internal static List<Character> Spawn(ITerrainReadOnly terrain, GameSettings settings, Random random)
    {
        var size = new Vector2(settings.Character.Width, settings.Character.Height);
        var candidates = new List<Vector2>();
        for (int y = 0; y < terrain.Height; y++)
            for (int x = 0; x < terrain.Width; x++)
            {
                if (!terrain.IsSolid(x, y) || terrain.IsSolid(x, y - 1)) continue;
                var position = new Vector2(x + 0.5f - size.X / 2, CharacterPhysics.BeforeSurface(y, size.Y));
                var (clearancePosition, clearanceSize) = Clearance(position, size, settings.Spawn);
                if (position.X < 0 || position.Y < 0 || (double)position.X + size.X > terrain.Width ||
                    (double)position.Y + size.Y > terrain.Height ||
                    !CharacterPhysics.IsFree(terrain, clearancePosition, clearanceSize) ||
                    !CharacterPhysics.IsFree(terrain, position, size) || !CharacterPhysics.HasSupport(terrain, position, size)) continue;
                candidates.Add(position);
            }

        int count = checked(settings.Match.CharactersPerPlayer * 2);
        for (int attempt = 0; attempt < MaxAttempts && candidates.Count >= count; attempt++)
        {
            // Перемешивание Фишера-Йетса не проверяет одну точку повторно в одной попытке
            for (int i = candidates.Count - 1; i > 0; i--)
            {
                int j = random.Next(i + 1);
                (candidates[i], candidates[j]) = (candidates[j], candidates[i]);
            }
            var characters = new List<Character>(count);
            foreach (var position in candidates)
            {
                var (areaPosition, areaSize) = Clearance(position, size, settings.Spawn);
                bool overlaps = characters.Any(other =>
                {
                    var (otherPosition, otherSize) = Clearance(other.Position, other.Size, settings.Spawn);
                    return Overlaps(position, size, otherPosition, otherSize) || Overlaps(areaPosition, areaSize, other.Position, other.Size);
                });
                if (overlaps) continue;
                int id = characters.Count;
                characters.Add(new Character(id, id / settings.Match.CharactersPerPlayer, position, size, settings.Character.MaxHealth));
                if (characters.Count == count) return characters;
            }
        }
        throw new InvalidOperationException($"Не удалось разместить {count} персонажей при пределе поиска {MaxAttempts} попыток. " +
            $"Подходящих точек поверхности: {candidates.Count}. Проверьте размеры персонажей и свободной области.");
    }

    // Располагает дополнительное свободное пространство сверху и по сторонам
    internal static (Vector2 Position, Vector2 Size) Clearance(Vector2 position, Vector2 size, SpawnSettings settings)
    {
        var expanded = new Vector2(size.X * settings.ClearanceWidthFactor, size.Y * settings.ClearanceHeightFactor);
        return (new Vector2(position.X + (size.X - expanded.X) / 2,
            CharacterPhysics.BeforeSurface(position.Y + size.Y, expanded.Y)), expanded);
    }

    // Проверяет пересечение внутренних областей двух прямоугольников
    internal static bool Overlaps(Vector2 first, Vector2 firstSize, Vector2 second, Vector2 secondSize) =>
        (double)first.X < (double)second.X + secondSize.X && (double)first.X + firstSize.X > second.X &&
        (double)first.Y < (double)second.Y + secondSize.Y && (double)first.Y + firstSize.Y > second.Y;
}
