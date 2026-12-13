using F2P_P2W_Worms.Model.Contracts;

namespace F2P_P2W_Worms.Model.Game;

// Хранит внутреннее состояние матча и формирует снимки
internal sealed class GameState
{
    private readonly IReadOnlyList<CharacterSnapshot> characters = Array.AsReadOnly(Array.Empty<CharacterSnapshot>());
    private readonly IReadOnlyList<ProjectileSnapshot> projectiles = Array.AsReadOnly(Array.Empty<ProjectileSnapshot>());

    // Возвращает снимок без изменяемых игровых сущностей
    internal GameSnapshot GetSnapshot() => new(
        MatchPhase.NotStarted,
        -1,
        0,
        string.Empty,
        WeaponFireMode.StraightRaycast,
        false,
        0,
        false,
        characters,
        projectiles,
        MatchOutcome.InProgress,
        null);
}
