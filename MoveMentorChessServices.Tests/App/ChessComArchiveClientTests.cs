using System.Net;
using System.Net.Http;
using MoveMentorChess.App.ViewModels;
using Xunit;

namespace MoveMentorChessServices.Tests.App;

public sealed class ChessComArchiveClientTests
{
    [Fact]
    public async Task DownloadsMonthlyPgnFromThePublicApi()
    {
        const string pgn = "[White \"Alice\"]\n[Black \"Bob\"]\n\n1. e4 e5 *";
        using HttpClient client = new(new ArchiveHandler(request =>
        {
            Assert.Equal(HttpMethod.Get, request.Method);
            Assert.Equal("https://api.chess.com/pub/player/alice-01/games/2026/02/pgn", request.RequestUri?.AbsoluteUri);
            Assert.Contains("MoveMentorChess", request.Headers.UserAgent.ToString(), StringComparison.Ordinal);
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(pgn) };
        }));

        string? actual = await new ChessComArchiveClient(client)
            .DownloadAsync("Alice-01", new DateOnly(2026, 2, 1), CancellationToken.None);

        Assert.Equal(pgn, actual);
    }

    [Theory]
    [InlineData(HttpStatusCode.NotFound)]
    [InlineData(HttpStatusCode.TooManyRequests)]
    public async Task RetainsApiErrorsForTheImportDialog(HttpStatusCode status)
    {
        using HttpClient client = new(new ArchiveHandler(_ => new HttpResponseMessage(status)));

        HttpRequestException error = await Assert.ThrowsAsync<HttpRequestException>(() =>
            new ChessComArchiveClient(client).DownloadAsync("alice", new DateOnly(2026, 2, 1), CancellationToken.None));

        Assert.Equal(status, error.StatusCode);
    }

    [Fact]
    public async Task RejectsUsernamesThatCouldChangeTheRequestPath()
    {
        using HttpClient client = new(new ArchiveHandler(_ => throw new InvalidOperationException("Unexpected HTTP request.")));

        await Assert.ThrowsAsync<ArgumentException>(() =>
            new ChessComArchiveClient(client).DownloadAsync("../alice", new DateOnly(2026, 2, 1), CancellationToken.None));
    }

    private sealed class ArchiveHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(respond(request));
    }
}
