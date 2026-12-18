using System.Numerics;
using F2P_P2W_Worms.Model.Contracts;
using F2P_P2W_Worms.Model.Entities;

namespace F2P_P2W_Worms.Model.Game;

// Разрешает движение прямоугольного хитбокса по пиксельной земле
internal static class CharacterPhysics
{
    // Проверяет все пиксели внутри полуоткрытого прямоугольника
    internal static bool IsFree(ITerrainReadOnly terrain, Vector2 position, Vector2 size)
    {
        GetRange(terrain, position, size, out int left, out int top, out int right, out int bottom);
        for (int y = top; y <= bottom; y++)
            for (int x = left; x <= right; x++)
                if (terrain.IsSolid(x, y)) return false;
        return true;
    }

    // Ограничивает диапазон пересекаемых пикселей размерами физической маски
    private static void GetRange(ITerrainReadOnly terrain, Vector2 position, Vector2 size,
        out int left, out int top, out int right, out int bottom)
    {
        left = (int)Math.Clamp(Math.Floor(position.X), 0, terrain.Width);
        top = (int)Math.Clamp(Math.Floor(position.Y), 0, terrain.Height);
        right = (int)Math.Clamp(Math.Ceiling((double)position.X + size.X) - 1, -1, terrain.Width - 1);
        bottom = (int)Math.Clamp(Math.Ceiling((double)position.Y + size.Y) - 1, -1, terrain.Height - 1);
    }

    // Проверяет касание хотя бы одного пикселя непосредственно под ногами
    internal static bool HasSupport(ITerrainReadOnly terrain, Vector2 position, Vector2 size)
    {
        double feet = (double)position.Y + size.Y;
        double row = Math.Round(feet);
        double tolerance = Math.Max(0.00001, Math.Abs(MathF.BitIncrement(position.Y) - position.Y));
        if (Math.Abs(feet - row) > tolerance || row < 0 || row >= terrain.Height) return false;
        int left = (int)Math.Clamp(Math.Floor(position.X), 0, terrain.Width);
        int right = (int)Math.Clamp(Math.Ceiling((double)position.X + size.X) - 1, -1, terrain.Width - 1);
        for (int x = left; x <= right; x++) if (terrain.IsSolid(x, (int)row)) return true;
        return false;
    }

    // Совмещает дальнюю сторону хитбокса с поверхностью без округления внутрь земли
    internal static float BeforeSurface(float surface, float size)
    {
        float position = surface - size;
        if ((double)position + size > surface) position = MathF.BitDecrement(position);
        return position;
    }

    // Обновляет опору, горизонтальное перемещение и свободное падение за один шаг
    internal static void Step(Character character, ITerrainReadOnly terrain, GameSettings settings,
        int moveDirection, bool controlled, double dt, Action<Character, double>? onLanding = null)
    {
        if (!character.IsAlive) return;
        TrackFall(character, terrain, onLanding);
        if (!character.IsAlive) return;
        // Потеря опоры сбрасывает ограничение подъёма на одном столбце
        if (!character.IsGrounded) character.LastStepColumn = null;
        if (character.IsGrounded)
        {
            character.JumpHorizontalVelocity = 0;
            // Скользящая составляющая затухает до точного нуля только на опоре
            float external = character.ImpulseVelocityX;
            character.ImpulseVelocityX = MathF.CopySign((float)Math.Max(0, Math.Abs((double)external) - settings.Physics.GroundImpulseDeceleration * dt), external);
            character.Velocity = new((controlled ? moveDirection * settings.Character.MoveSpeed : 0) + character.ImpulseVelocityX, 0);
        }
        else if (character.Velocity.Y < 0 && character.JumpHorizontalVelocity != 0)
        {
            // Повторная попытка использует только перемещение текущего шага подъёма
            character.Velocity = new(character.JumpHorizontalVelocity + character.ImpulseVelocityX, character.Velocity.Y);
        }

        MoveHorizontal(character, terrain, character.Velocity.X * dt,
            character.IsGrounded && controlled && moveDirection != 0 ? settings.Character.MaxStepUp : 0, onLanding);
        if (!character.IsAlive) return;

        // Опора после горизонтального перемещения определяет начало свободного падения
        character.IsGrounded = character.Velocity.Y >= 0 && HasSupport(terrain, character.Position, character.Size);
        if (!character.IsGrounded)
            character.Velocity = new(character.Velocity.X, character.Velocity.Y + (float)(settings.Physics.Gravity * dt));
        else character.Velocity = new(character.Velocity.X, 0);
        MoveVertical(character, terrain, character.Velocity.Y * dt, onLanding);
        if (!character.IsAlive) return;
        if (character.Velocity.Y >= 0) character.JumpHorizontalVelocity = 0;
        character.IsGrounded = character.Velocity.Y >= 0 && HasSupport(terrain, character.Position, character.Size);
        if (character.IsGrounded) character.Velocity = new(character.Velocity.X, 0);
    }

    // Запоминает верхнюю точку в воздухе и сообщает высоту при фактическом появлении опоры
    private static void TrackFall(Character character, ITerrainReadOnly terrain, Action<Character, double>? onLanding)
    {
        character.IsGrounded = character.Velocity.Y >= 0 && HasSupport(terrain, character.Position, character.Size);
        if (!character.IsGrounded)
        {
            character.FallStartY = Math.Min(character.FallStartY ?? character.Position.Y, character.Position.Y);
            return;
        }
        if (character.FallStartY is not { } startY) return;
        character.FallStartY = null;
        character.Velocity = new(character.Velocity.X, 0);
        onLanding?.Invoke(character, Math.Max(0, (double)character.Position.Y - startY));
    }

    // Проверяет горизонтальный путь отрезками длиной не более одного пикселя
    private static void MoveHorizontal(Character character, ITerrainReadOnly terrain, double distance, int maxStepUp,
        Action<Character, double>? onLanding)
    {
        int direction = Math.Sign(distance);
        double remaining = Math.Abs(distance);
        while (remaining > 0)
        {
            float amount = (float)Math.Min(1, remaining);
            var old = character.Position;
            var target = new Vector2(old.X + direction * amount, old.Y);
            if (IsFree(terrain, target, character.Size)) character.Position = target;
            else
            {
                int column = direction > 0 ? (int)Math.Ceiling((double)target.X + character.Size.X) - 1 : (int)Math.Floor(target.X);
                bool newColumn = character.LastStepColumn != column || character.LastStepDirection != direction;
                if (maxStepUp > 0 && newColumn && HasSupport(terrain, old, character.Size) && TryStepUp(character, terrain, target, maxStepUp))
                {
                    character.LastStepColumn = column;
                    character.LastStepDirection = direction;
                }
                else
                {
                    character.Position = Contact(terrain, old, target, character.Size, true);
                    character.Velocity = new(0, character.Velocity.Y);
                    character.ImpulseVelocityX = 0;
                    TrackFall(character, terrain, onLanding);
                    return;
                }
            }
            TrackFall(character, terrain, onLanding);
            if (!character.IsAlive) return;
            remaining -= amount;
            if (character.Position.X == old.X) return;
        }
    }

    // Проверяет весь вертикальный подъём и следующий горизонтальный отрезок
    private static bool TryStepUp(Character character, ITerrainReadOnly terrain, Vector2 target, int maximum)
    {
        Vector2 start = character.Position;
        for (int rise = 1; rise <= maximum; rise++)
        {
            var raised = new Vector2(start.X, start.Y - rise);
            if (!IsFree(terrain, raised, character.Size)) return false;
            var moved = new Vector2(target.X, raised.Y);
            if (!IsFree(terrain, moved, character.Size)) continue;
            character.Position = moved;
            return true;
        }
        return false;
    }

    // Проверяет вертикальный путь и останавливается на ближайшей поверхности
    private static void MoveVertical(Character character, ITerrainReadOnly terrain, double distance,
        Action<Character, double>? onLanding)
    {
        if (distance > 0)
            distance = Math.Min(distance, Math.Max(0, terrain.Height - ((double)character.Position.Y + character.Size.Y)));
        int direction = Math.Sign(distance);
        double remaining = Math.Abs(distance);
        while (remaining > 0)
        {
            float amount = (float)Math.Min(1, remaining);
            var old = character.Position;
            var target = new Vector2(old.X, old.Y + direction * amount);
            if (!IsFree(terrain, target, character.Size))
            {
                character.Position = Contact(terrain, old, target, character.Size, false);
                character.Velocity = new(character.Velocity.X, 0);
                TrackFall(character, terrain, onLanding);
                return;
            }
            character.Position = target;
            TrackFall(character, terrain, onLanding);
            if (!character.IsAlive) return;
            remaining -= amount;
            if (character.Position.Y == old.Y) return;
        }
    }

    // Совмещает хитбокс с ближайшим препятствием внутри проверяемого отрезка
    private static Vector2 Contact(ITerrainReadOnly terrain, Vector2 start, Vector2 target, Vector2 size, bool horizontal)
    {
        bool positive = horizontal ? target.X > start.X : target.Y > start.Y;
        float coordinate = horizontal ? target.X : target.Y;
        GetRange(terrain, target, size, out int left, out int top, out int right, out int bottom);
        for (int y = top; y <= bottom; y++)
            for (int x = left; x <= right; x++)
            {
                if (!terrain.IsSolid(x, y)) continue;
                float boundary = horizontal ? x : y;
                float limit = positive ? BeforeSurface(boundary, horizontal ? size.X : size.Y) : boundary + 1;
                coordinate = positive ? Math.Min(coordinate, limit) : Math.Max(coordinate, limit);
            }
        return horizontal ? new Vector2(coordinate, start.Y) : new Vector2(start.X, coordinate);
    }
}
