namespace F2P_P2W_Worms.Model.Contracts;

// Причина отклонения игровой команды
public enum ActionError
{
    None,
    InvalidArgument,
    MatchNotRunning,
    InvalidPhase,
    AlreadyAttacked,
    ChargingInProgress,
    NoAmmo,
    ItemUnavailable,
    CharacterUnavailable
}

// Результат проверки и выполнения игровой команды
public readonly record struct ActionResult(bool Success, ActionError Error)
{
    // Возвращает успешное выполнение без ошибки
    public static ActionResult Ok() => new(true, ActionError.None);

    // Возвращает отказ с указанной причиной
    public static ActionResult Reject(ActionError error) => new(false, error);
}
