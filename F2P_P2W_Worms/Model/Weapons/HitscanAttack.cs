using System.Numerics;
using F2P_P2W_Worms.Model.Contracts;
using F2P_P2W_Worms.Model.Entities;

namespace F2P_P2W_Worms.Model.Weapons;

// Выполняет мгновенную атаку с параметрами выбранного оружия
internal static class HitscanAttack
{
    // Вычисляет фактический отрезок от центра стрелка до ближайшего препятствия
    internal static RayHit Execute(ITerrainReadOnly terrain, IEnumerable<Character> characters, Character shooter, WeaponDefinition weapon)
    {
        double x = Math.Cos(shooter.AimAngleRadians), y = Math.Sin(shooter.AimAngleRadians);
        var direction = new Vector2((float)(Math.Abs(x) < 1e-7 ? 0 : x), (float)(Math.Abs(y) < 1e-7 ? 0 : y));
        return WorldRaycast.Cast(terrain, characters, shooter.Id, shooter.Position + shooter.Size / 2, direction, weapon.Range);
    }
}
