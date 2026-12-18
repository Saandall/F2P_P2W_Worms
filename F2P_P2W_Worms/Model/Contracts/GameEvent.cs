using System.Numerics;

namespace F2P_P2W_Worms.Model.Contracts;

// Свершившийся факт изменения игрового мира
public abstract record GameEvent;

// Прямоугольная область изменённой физической земли
public sealed record TerrainChanged(TerrainRect Area) : GameEvent;

// Прежнее и новое здоровье персонажа
public sealed record HealthChanged(int CharacterId, int OldHp, int NewHp) : GameEvent;

// Центр и радиус произошедшего взрыва
public sealed record ExplosionOccurred(Vector2 Center, float Radius) : GameEvent;

// Фактический отрезок прямого выстрела для отображения трассера
public sealed record RayShotOccurred(Vector2 Origin, Vector2 End, string WeaponId) : GameEvent;

// Выполненный выстрел с зафиксированной силой и начальной скоростью
public sealed record ShotFired(int CharacterId, string WeaponId, float Power01, float? InitialSpeed) : GameEvent;

// Игрок, которому передан ход
public sealed record TurnChanged(int ActivePlayerId) : GameEvent;

// Итог завершённого матча и победитель при его наличии
public sealed record MatchFinished(MatchOutcome Outcome, int? WinnerPlayerId) : GameEvent;
