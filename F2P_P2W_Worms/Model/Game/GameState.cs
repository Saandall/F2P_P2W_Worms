using F2P_P2W_Worms.Model.Contracts;
using F2P_P2W_Worms.Model.Entities;

namespace F2P_P2W_Worms.Model.Game;

// Хранит внутреннее состояние матча и формирует снимки
internal sealed class GameState
{
    private readonly IReadOnlyList<ProjectileSnapshot> projectiles = Array.AsReadOnly(Array.Empty<ProjectileSnapshot>());
    internal List<Character> Characters { get; }
    internal int? ActiveCharacterId { get; set; }
    internal int MoveDirection { get; set; }
    internal string SelectedWeaponId { get; set; } = "";
    internal bool HasAttackedThisTurn { get; set; }
    internal int[] NextCharacterIndexes { get; } = [1, 0];
    internal Character? ActiveCharacter => Characters.Find(character => character.Id == ActiveCharacterId && character.IsAlive);

    // Сохраняет полный состав и назначает первого персонажа первого игрока
    internal GameState(List<Character> characters)
    {
        Characters = characters;
        ActiveCharacterId = characters[0].Id;
    }

    // Возвращает снимок без изменяемых игровых сущностей
    internal GameSnapshot GetSnapshot() => new(
        MatchPhase.TurnActive,
        ActiveCharacter?.PlayerId ?? -1,
        0,
        SelectedWeaponId,
        WeaponFireMode.StraightRaycast,
        false,
        0,
        HasAttackedThisTurn,
        Array.AsReadOnly(Characters.Select(character => character.GetSnapshot()).ToArray()),
        projectiles,
        MatchOutcome.InProgress,
        null)
    {
        ActiveCharacterId = ActiveCharacter?.Id
    };
}
