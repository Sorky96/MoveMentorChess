using System.IO;
using MoveMentorChess.Localization;

namespace MoveMentorChess.App.ViewModels;

public sealed partial class MainWindowViewModel
{
    private const int MaxPastedPgnCharacters = 1_000_000;

    public async Task ImportPgnAsync(string pgnText)
    {
        if (IsBusy || string.IsNullOrWhiteSpace(pgnText))
        {
            return;
        }

        if (pgnText.Length > MaxPastedPgnCharacters)
        {
            StatusMessage = Localizer.Format(LocalizedStrings.MainPgnPasteTooLarge, MaxPastedPgnCharacters);
            return;
        }

        IsBusy = true;
        try
        {
            (ImportedGame game, bool saved) = await Task.Run(() =>
            {
                ImportedGame parsed = PgnGameParser.ParseForImport(pgnText);
                return (parsed, analysisDataService.TrySaveImportedGame(parsed));
            });

            LoadImportedGameCore(game);
            StatusMessage = saved
                ? Localizer.Format(LocalizedStrings.MainPgnPasteImported, importedGameReplay.ReplayCount)
                : Localizer.Text(LocalizedStrings.MainPgnNotSaved);
        }
        catch (Exception ex) when (ex is FormatException or NotSupportedException)
        {
            StatusMessage = Localizer.Format(LocalizedStrings.MainPgnParseError, ex.Message);
        }
        finally
        {
            IsBusy = false;
        }
    }

    internal async Task<PgnFileImportResult?> ImportPgnFileAsync(Func<Task<Stream>> openRead)
    {
        ArgumentNullException.ThrowIfNull(openRead);
        return await ImportPgnBatchAsync(() => PgnImportFileReader.ReadAsync(openRead));
    }

    internal Task<PgnFileImportResult?> ImportChessComPgnAsync(string pgnText) =>
        ImportPgnBatchAsync(() => Task.FromResult<string?>(pgnText));

    private async Task<PgnFileImportResult?> ImportPgnBatchAsync(Func<Task<string?>> readPgn)
    {
        if (IsBusy)
        {
            return null;
        }

        IsBusy = true;
        try
        {
            string? pgnText;
            try
            {
                pgnText = await readPgn();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or InvalidOperationException)
            {
                StatusMessage = Localizer.Text(LocalizedStrings.MainDialogCouldNotReadPgnFile);
                return new PgnFileImportResult([], 0, Saved: false);
            }

            if (pgnText is null)
            {
                StatusMessage = Localizer.Format(LocalizedStrings.MainPgnFileTooLarge, PgnImportFileReader.MaxMiB);
                return new PgnFileImportResult([], 0, Saved: false);
            }

            PgnFileImportResult result = await Task.Run(() =>
            {
                PgnBatchParseResult parsed = PgnGameParser.ParseManyForImport(pgnText);
                bool saved = parsed.Games.Count > 0 && analysisDataService.TrySaveImportedGames(parsed.Games);
                string? firstError = parsed.Errors.Count == 0 ? null : parsed.Errors[0].Message;
                return new PgnFileImportResult(parsed.Games, parsed.Errors.Count, saved, firstError);
            });

            if (result.ImportedGames == 0)
            {
                StatusMessage = Localizer.Text(LocalizedStrings.MainDialogNoReplayableGames);
            }
            else
            {
                LoadImportedGameCore(result.Games[0]);
                StatusMessage = result.Saved
                    ? Localizer.Format(LocalizedStrings.MainDialogLoadedGames, result.ImportedGames)
                    : Localizer.Text(LocalizedStrings.MainPgnNotSaved);
            }

            if (result.SkippedGames > 0)
            {
                StatusMessage += $" {Localizer.Format(LocalizedStrings.MainDialogSkippedGames, result.SkippedGames)}";
            }

            return result;
        }
        finally
        {
            IsBusy = false;
        }
    }
}
