using System.Globalization;
using System.Net;
using System.Net.Http;

namespace MoveMentorChess.App.ViewModels;

internal sealed class ChessComArchiveClient(HttpClient client)
{
    internal static ChessComArchiveClient Shared { get; } = new(new HttpClient(new SocketsHttpHandler
    {
        AllowAutoRedirect = false,
        AutomaticDecompression = DecompressionMethods.All,
        PooledConnectionLifetime = TimeSpan.FromMinutes(10)
    }));

    internal static bool IsValidUsername(string username) =>
        username.Length is > 0 and <= 32
        && username.All(character => char.IsAsciiLetterOrDigit(character) || character is '_' or '-');

    internal async Task<string?> DownloadAsync(string username, DateOnly month, CancellationToken cancellationToken)
    {
        if (!IsValidUsername(username))
        {
            throw new ArgumentException("Expected a Chess.com username.", nameof(username));
        }

        string archive = month.ToString("yyyy/MM", CultureInfo.InvariantCulture);
        Uri url = new($"https://api.chess.com/pub/player/{username.ToLowerInvariant()}/games/{archive}/pgn");
        using HttpRequestMessage request = new(HttpMethod.Get, url);
        request.Headers.UserAgent.ParseAdd("MoveMentorChess (+https://github.com/Sorky96/MoveMentorChess/issues)");
        using HttpResponseMessage response = await client.SendAsync(
            request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();

        return await PgnImportFileReader.ReadAsync(
            () => response.Content.ReadAsStreamAsync(cancellationToken), cancellationToken).ConfigureAwait(false);
    }
}
