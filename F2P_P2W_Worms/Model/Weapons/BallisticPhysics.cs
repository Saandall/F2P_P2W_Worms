using System.Numerics;
using F2P_P2W_Worms.Model.Contracts;
using F2P_P2W_Worms.Model.Entities;
using F2P_P2W_Worms.Model.Game;

namespace F2P_P2W_Worms.Model.Weapons;

// Результат физического шага без выполнения игровых эффектов
internal enum ProjectileStepResult { Flying, Explode, Expired }

// Обновляет точечные снаряды общей баллистикой и отражением от нормали
internal static class BallisticPhysics
{
    private const float ContactOffset = .001f;
    private const float RestSpeed = 12;
    private const int MaxContacts = 12;

    // Разрешает обратное попадание после фактического выхода из хитбокса владельца
    private static void UpdateOwner(Projectile projectile, IReadOnlyList<Character> characters)
    {
        if (!projectile.IgnoreOwner) return;
        var owner = characters.FirstOrDefault(c => c.Id == projectile.OwnerId);
        var p = projectile.Position;
        if (owner is null || p.X < owner.Position.X || p.X > owner.Position.X + owner.Size.X ||
            p.Y < owner.Position.Y || p.Y > owner.Position.Y + owner.Size.Y) projectile.IgnoreOwner = false;
    }

    // Продвигает возраст и уже запущенный таймер на фактически прошедший интервал
    private static void AdvanceTime(Projectile projectile, double seconds)
    {
        projectile.Age += seconds;
        if (projectile.DetonationRemaining is { } time) projectile.DetonationRemaining = Math.Max(0, time - seconds);
    }

    // Определяет удаление и взрыв после продвижения игрового времени
    private static ProjectileStepResult Status(Projectile projectile, int height, double maxAge)
    {
        if (!float.IsFinite(projectile.Position.X) || !float.IsFinite(projectile.Position.Y) || projectile.Position.Y >= height || projectile.Age + 1e-9 >= maxAge)
            return ProjectileStepResult.Expired;
        return projectile.DetonationRemaining is <= 1e-9 ? ProjectileStepResult.Explode : ProjectileStepResult.Flying;
    }

    // Проверяет сохранение поверхности непосредственно под остановившимся снарядом
    private static bool Supported(Projectile projectile, ITerrainReadOnly terrain, IReadOnlyList<Character> characters)
    {
        var hit = WorldRaycast.Cast(terrain, characters, projectile.IgnoreOwner ? projectile.OwnerId : -1,
            projectile.Position, Vector2.UnitY, .02f);
        return hit.HasHit && hit.Normal.Y < -.5f;
    }

    // Выполняет непрерывную проверку отрезков с ограничением контактов и учётом остатка шага
    internal static ProjectileStepResult Step(Projectile projectile, ITerrainReadOnly terrain,
        IReadOnlyList<Character> characters, PhysicsSettings settings, double dt)
    {
        double remaining = dt;
        int contacts = 0;
        while (remaining > 1e-10)
        {
            var status = Status(projectile, terrain.Height, settings.MaxProjectileLifetimeSeconds);
            if (status != ProjectileStepResult.Flying) return status;
            UpdateOwner(projectile, characters);
            double time = Math.Min(remaining, settings.MaxProjectileLifetimeSeconds - projectile.Age);
            if (projectile.DetonationRemaining is { } fuse) time = Math.Min(time, fuse);
            if (projectile.IsResting && !Supported(projectile, terrain, characters)) projectile.IsResting = false;
            if (projectile.IsResting)
            {
                AdvanceTime(projectile, time);
                remaining -= time;
                continue;
            }

            // Подразбиение ограничивает отклонение параболы от проверяемой хорды
            time = Math.Min(time, Math.Sqrt(.5 / settings.Gravity));
            var start = projectile.Position;
            double shiftX = projectile.Velocity.X * time;
            double shiftY = projectile.Velocity.Y * time + .5 * settings.Gravity * time * time;
            double distance = Math.Sqrt(shiftX * shiftX + shiftY * shiftY);
            if (!double.IsFinite(distance) || distance > float.MaxValue) return ProjectileStepResult.Expired;
            if (distance < 1e-10)
            {
                projectile.Velocity += new Vector2(0, (float)(settings.Gravity * time));
                AdvanceTime(projectile, time); remaining -= time;
                continue;
            }
            var direction = new Vector2((float)(shiftX / distance), (float)(shiftY / distance));
            var hit = WorldRaycast.Cast(terrain, characters, projectile.IgnoreOwner ? projectile.OwnerId : -1, start, direction, (float)distance);
            double elapsed = hit.HasHit ? time * Math.Clamp(hit.Distance / distance, 0, 1) : time;
            projectile.Velocity += new Vector2(0, (float)(settings.Gravity * elapsed));
            projectile.Position = hit.End;
            AdvanceTime(projectile, elapsed);
            remaining -= elapsed;
            UpdateOwner(projectile, characters);
            if (!hit.HasHit) continue;

            if (!projectile.HasCollided)
            {
                projectile.HasCollided = true;
                projectile.DetonationRemaining = projectile.Weapon.DetonationDelaySeconds!.Value;
            }
            if (projectile.DetonationRemaining <= 0) return ProjectileStepResult.Explode;
            float normalSpeed = Vector2.Dot(projectile.Velocity, hit.Normal);
            if (normalSpeed < 0) projectile.Velocity -= (1 + projectile.Weapon.BounceFactor!.Value) * normalSpeed * hit.Normal;
            projectile.Position += hit.Normal * ContactOffset;
            if (hit.Normal.Y < -.5f && projectile.Velocity.LengthSquared() < RestSpeed * RestSpeed)
            {
                projectile.IsResting = true;
                projectile.Velocity = Vector2.Zero;
            }
            if (++contacts >= MaxContacts)
            {
                // Ограничение повторных контактов останавливает движение до следующего шага
                projectile.Velocity = Vector2.Zero;
                projectile.IsResting = Supported(projectile, terrain, characters);
                double rest = Math.Min(remaining, settings.MaxProjectileLifetimeSeconds - projectile.Age);
                if (projectile.DetonationRemaining is { } left) rest = Math.Min(rest, left);
                AdvanceTime(projectile, rest);
                break;
            }
        }
        return Status(projectile, terrain.Height, settings.MaxProjectileLifetimeSeconds);
    }
}
