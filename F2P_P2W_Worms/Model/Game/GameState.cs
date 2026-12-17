using F2P_P2W_Worms.Model.Contracts;
using F2P_P2W_Worms.Model.Entities;

namespace F2P_P2W_Worms.Model.Game;

// Хранит внутреннее состояние матча и формирует снимки
internal sealed class GameState
{
    internal List<Projectile> Projectiles { get; } = [];
    internal int NextProjectileId { get; set; }
    internal bool IsShotCharging { get; set; }
    internal double ChargeElapsed { get; set; }
    internal float ShotCharge01 { get; set; }
    internal WeaponFireMode SelectedWeaponFireMode { get; set; }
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
        Projectiles.Count > 0 ? MatchPhase.ProjectileFlying : MatchPhase.TurnActive,
        ActiveCharacter?.PlayerId ?? -1,
        0,
        SelectedWeaponId,
        SelectedWeaponFireMode,
        IsShotCharging,
        ShotCharge01,
        HasAttackedThisTurn,
        Array.AsReadOnly(Characters.Select(character => character.GetSnapshot()).ToArray()),
        Array.AsReadOnly(Projectiles.Select(projectile => projectile.GetSnapshot()).ToArray()),
        MatchOutcome.InProgress,
        null)
    {
        ActiveCharacterId = ActiveCharacter?.Id
    };
}
