using System.IO;
using System.Net;
using System.Net.Http;
using Avalonia.Controls;
using Avalonia.Interactivity;
using MoveMentorChess.App.ViewModels;
using MoveMentorChess.Localization;

namespace MoveMentorChess.App.Views;

public partial class ChessComImportWindow : Window
{
    internal sealed record DownloadResult(string Username, string Pgn);

    private readonly ChessComArchiveClient archiveClient;
    private CancellationTokenSource? activeDownload;
    private bool closed;

    internal ChessComImportWindow(ChessComArchiveClient archiveClient)
    {
        this.archiveClient = archiveClient;
        InitializeComponent();
        DateTime now = DateTime.UtcNow;
        YearInput.Maximum = now.Year;
        YearInput.Value = now.Year;
        MonthInput.Value = now.Month;
        Opened += (_, _) => UsernameInput.Focus();
        Closed += (_, _) =>
        {
            closed = true;
            activeDownload?.Cancel();
        };
    }

    private async void Import_Click(object? sender, RoutedEventArgs e)
    {
        if (activeDownload is not null)
        {
            return;
        }

        string username = UsernameInput.Text?.Trim() ?? string.Empty;
        if (!ChessComArchiveClient.IsValidUsername(username))
        {
            ImportStatus.Text = Localizer.Text(LocalizedStrings.ChessComImportInvalidUsername);
            return;
        }

        if (YearInput.Value is not decimal year || MonthInput.Value is not decimal month
            || year != decimal.Truncate(year) || month != decimal.Truncate(month)
            || year is < 2000 or > 9999 || month is < 1 or > 12
            || new DateOnly((int)year, (int)month, 1) > DateOnly.FromDateTime(DateTime.UtcNow))
        {
            ImportStatus.Text = Localizer.Text(LocalizedStrings.ChessComImportInvalidDate);
            return;
        }

        using CancellationTokenSource download = new(TimeSpan.FromSeconds(30));
        activeDownload = download;
        ImportButton.IsEnabled = false;
        ImportStatus.Text = Localizer.Text(LocalizedStrings.ChessComImportDownloading);
        try
        {
            string? pgn = await archiveClient.DownloadAsync(
                username, new DateOnly((int)year, (int)month, 1), download.Token);
            if (closed)
            {
                return;
            }

            if (pgn is null)
            {
                ImportStatus.Text = Localizer.Format(LocalizedStrings.MainPgnFileTooLarge, PgnImportFileReader.MaxMiB);
            }
            else if (string.IsNullOrWhiteSpace(pgn))
            {
                ImportStatus.Text = Localizer.Text(LocalizedStrings.ChessComImportNoGames);
            }
            else
            {
                Close(new DownloadResult(username, pgn));
            }
        }
        catch (OperationCanceledException)
        {
            if (!closed)
            {
                ImportStatus.Text = Localizer.Text(LocalizedStrings.ChessComImportTimeout);
            }
        }
        catch (HttpRequestException ex)
        {
            if (!closed)
            {
                ImportStatus.Text = Localizer.Text(ex.StatusCode switch
                {
                    HttpStatusCode.NotFound => LocalizedStrings.ChessComImportNoGames,
                    HttpStatusCode.TooManyRequests => LocalizedStrings.ChessComImportRateLimited,
                    _ => LocalizedStrings.ChessComImportFailed
                });
            }
        }
        catch (IOException)
        {
            if (!closed)
            {
                ImportStatus.Text = Localizer.Text(LocalizedStrings.ChessComImportFailed);
            }
        }
        finally
        {
            activeDownload = null;
            if (!closed)
            {
                ImportButton.IsEnabled = true;
            }
        }
    }

    private void Cancel_Click(object? sender, RoutedEventArgs e) => Close();
}
