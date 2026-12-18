namespace F2P_P2W_Worms.Model.Contracts;

// Суммарное здоровье и постоянный состав команды
public sealed record TeamSnapshot(
    int PlayerId,
    long TotalHealth,
    long MaxHealth,
    int AliveCharacters,
    int TotalCharacters);
