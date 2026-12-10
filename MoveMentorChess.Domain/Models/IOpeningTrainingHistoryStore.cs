namespace MoveMentorChess.Domain;

public interface IOpeningTrainingHistoryStore
{
    void SaveOpeningTrainingSessionResult(OpeningTrainingSessionResult result);
    IReadOnlyList<OpeningTrainingSessionResult> ListOpeningTrainingSessionResults(string? playerKey = null, int limit = 200);
    OpeningTrainingSessionResult? FindOpeningTrainingSessionResult(string playerKey, string sessionId)
        => ListOpeningTrainingSessionResults(playerKey)
            .FirstOrDefault(result => string.Equals(result.SessionId, sessionId, StringComparison.Ordinal));
    void SaveOpeningReviewItems(string playerKey, IReadOnlyList<OpeningReviewItem> items) { }
    IReadOnlyList<OpeningReviewItem> ListOpeningReviewItems(string? playerKey = null, int limit = 1000) => [];
    void SaveOpeningTrainingScheduledActions(string playerKey, IReadOnlyList<OpeningTrainingScheduledAction> actions) { }
    IReadOnlyList<OpeningTrainingScheduledAction> ListDueOpeningTrainingScheduledActions(string? playerKey, DateTime nowUtc, int limit = 50) => [];
    IReadOnlyList<OpeningTrainingScheduledAction> ListDueOpeningTrainingScheduledActionsPage(
        string? playerKey, DateTime nowUtc, int limit, int offset)
        => offset == 0 ? ListDueOpeningTrainingScheduledActions(playerKey, nowUtc, limit) : [];
    void MarkOpeningTrainingScheduledActionCompleted(string playerKey, string actionId, DateTime completedUtc) { }
}
