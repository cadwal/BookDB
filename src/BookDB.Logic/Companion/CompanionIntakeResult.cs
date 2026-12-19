namespace BookDB.Logic.Companion;

public sealed record CompanionIntakeResult(
    string ClientItemId,
    CompanionIntakeOutcome Outcome,
    int? BookId,
    int? BatchQueueItemId,
    CompanionIntakeFailure Failure);
