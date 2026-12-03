namespace MoveMentorChess.App.ViewModels;

internal sealed record PgnFileImportResult(
    IReadOnlyList<ImportedGame> Games,
    int SkippedGames,
    bool Saved,
    string? FirstError = null)
{
    internal int ImportedGames => Games.Count;
}
