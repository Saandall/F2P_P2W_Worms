using System.Numerics;
using F2P_P2W_Worms.Model.Contracts;
using F2P_P2W_Worms.Model.Entities;

namespace F2P_P2W_Worms.Model.Weapons;

// Содержит ближайшее пересечение или конец свободного луча
internal readonly record struct RayHit(Vector2 End, double Distance, int? CharacterId, bool HitTerrain)
{
    internal Vector2 Normal { get; init; }
    internal bool HasHit => HitTerrain || CharacterId.HasValue;
}

// Находит первое препятствие в пиксельной земле и прямоугольных хитбоксах
internal static class WorldRaycast
{
    // Сравнивает все живые цели с первым пикселем земли, отдавая земле равные расстояния
    internal static RayHit Cast(ITerrainReadOnly terrain, IEnumerable<Character> characters, int shooterId,
        Vector2 origin, Vector2 direction, float range)
    {
        double dx = direction.X, dy = direction.Y;
        double length = Math.Sqrt(dx * dx + dy * dy);
        dx /= length; dy /= length;
        var ground = TraceTerrain(terrain, origin, dx, dy, range);
        double nearest = ground?.Distance ?? range;
        var normal = ground?.Normal ?? Vector2.Zero;
        bool hitTerrain = ground.HasValue;
        int? target = null;
        foreach (var character in characters)
        {
            if (character.Id == shooterId || !character.IsAlive) continue;
            double enter = 0, exit = range;
            double previous = enter;
            var characterNormal = new Vector2((float)-dx, (float)-dy);
            if (!Clip(origin.X, dx, character.Position.X, (double)character.Position.X + character.Size.X, ref enter, ref exit) ||
                enter > range) continue;
            if (enter > previous) characterNormal = new(-Math.Sign(dx), 0);
            previous = enter;
            if (!Clip(origin.Y, dy, character.Position.Y, (double)character.Position.Y + character.Size.Y, ref enter, ref exit)) continue;
            if (enter > previous) characterNormal = new(0, -Math.Sign(dy));
            if (enter < nearest || (enter == nearest && !hitTerrain && target is null))
            {
                nearest = enter; target = character.Id; hitTerrain = false;
                normal = characterNormal;
            }
        }
        return new(new Vector2((float)(origin.X + dx * nearest), (float)(origin.Y + dy * nearest)), nearest, target, hitTerrain) { Normal = normal };
    }

    // Отсекает луч по одной паре границ методом интервалов
    private static bool Clip(double origin, double direction, double minimum, double maximum, ref double enter, ref double exit)
    {
        if (direction == 0) return origin >= minimum && origin <= maximum;
        double a = (minimum - origin) / direction, b = (maximum - origin) / direction;
        enter = Math.Max(enter, Math.Min(a, b));
        exit = Math.Min(exit, Math.Max(a, b));
        return enter <= exit;
    }

    // Вычисляет расстояние от начала луча до границы клетки без накопления погрешности
    private static double NextBoundary(int cell, int step, double origin, double direction) =>
        direction == 0 ? double.PositiveInfinity : ((step > 0 ? cell + 1.0 : cell) - origin) / direction;

    // Обходит пересечённые клетки DDA только внутри карты, сохраняя воздух снаружи
    private static (double Distance, Vector2 Normal)? TraceTerrain(ITerrainReadOnly terrain, Vector2 origin, double dx, double dy, double range)
    {
        double enter = 0, exit = range;
        if (!Clip(origin.X, dx, 0, terrain.Width, ref enter, ref exit) ||
            !Clip(origin.Y, dy, 0, terrain.Height, ref enter, ref exit)) return null;
        double px = Math.Clamp(origin.X + dx * enter, 0, terrain.Width);
        double py = Math.Clamp(origin.Y + dy * enter, 0, terrain.Height);
        int x = (int)(dx < 0 ? Math.Ceiling(px) - 1 : Math.Floor(px));
        int y = (int)(dy < 0 ? Math.Ceiling(py) - 1 : Math.Floor(py));
        int sx = Math.Sign(dx), sy = Math.Sign(dy);
        double nextX = NextBoundary(x, sx, origin.X, dx);
        double nextY = NextBoundary(y, sy, origin.Y, dy);
        double current = enter;
        var normal = new Vector2((float)-dx, (float)-dy);
        while (x >= 0 && x < terrain.Width && y >= 0 && y < terrain.Height && current <= exit)
        {
            if (terrain.IsSolid(x, y)) return (current, normal);
            double next = Math.Min(nextX, nextY);
            if (next > exit) break;
            if (Math.Abs(nextX - nextY) <= 1e-10)
            {
                // Касание угла проверяет обе боковые клетки до диагонального перехода
                bool sideX = terrain.IsSolid(x + sx, y), sideY = terrain.IsSolid(x, y + sy);
                if (sideX || sideY)
                    return (next, sideX && sideY ? Vector2.Normalize(new(-sx, -sy)) : sideX ? new(-sx, 0) : new(0, -sy));
                x += sx; y += sy;
                normal = Vector2.Normalize(new(-sx, -sy));
                nextX = NextBoundary(x, sx, origin.X, dx);
                nextY = NextBoundary(y, sy, origin.Y, dy);
            }
            else if (nextX < nextY) { x += sx; nextX = NextBoundary(x, sx, origin.X, dx); normal = new(-sx, 0); }
            else { y += sy; nextY = NextBoundary(y, sy, origin.Y, dy); normal = new(0, -sy); }
            current = next;
        }
        return null;
    }
}
