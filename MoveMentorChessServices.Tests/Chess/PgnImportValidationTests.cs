using Xunit;

namespace MoveMentorChessServices.Tests.Chess;

public sealed class PgnImportValidationTests
{
    private const string ValidPgn = """
        [Event "Standard game"]
        [White "Alice"] [Black "Bob"]

        1. e4 e5 2. Nf3 Nc6 *
        """;

    [Fact]
    public void ParseForImport_AcceptsStandardGameWithAdjacentHeaders()
    {
        ImportedGame game = PgnGameParser.ParseForImport(ValidPgn);

        Assert.Equal("Alice", game.WhitePlayer);
        Assert.Equal("Bob", game.BlackPlayer);
        Assert.Equal(["e4", "e5", "Nf3", "Nc6"], game.SanMoves);
    }

    [Theory]
    [InlineData("[SetUp \"1\"]")]
    [InlineData("[FEN \"4k3/P7/8/8/8/8/8/4K3 w - - 0 1\"]")]
    [InlineData("  [Event \"Imported\"] [FEN \"4k3/P7/8/8/8/8/8/4K3 w - - 0 1\"]")]
    public void ParseForImport_RejectsCustomStartEvenIfMovesAreLegalOnDefaultBoard(string tags)
    {
        NotSupportedException error = Assert.Throws<NotSupportedException>(() =>
            PgnGameParser.ParseForImport(tags + "\n\n1. e4 e5 *"));

        Assert.Contains("SetUp/FEN", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ParseManyForImport_RejectsLaterInvalidGameAndKeepsFollowingValidGame()
    {
        PgnBatchParseResult result = PgnGameParser.ParseManyForImport(
            ValidPgn + "\n\n[Event \"Illegal\"]\n\n1. e5 *\n\n" + ValidPgn);

        Assert.Equal(2, result.Games.Count);
        Assert.Equal(2, Assert.Single(result.Errors).GameOrdinal);
    }

    [Fact]
    public void ParseForImport_RejectsGameWithNoMoves()
    {
        Assert.Throws<FormatException>(() => PgnGameParser.ParseForImport("[Event \"Empty\"]\n\n*"));
    }

    [Fact]
    public void ParseForImport_RejectsGameBeyondMoveLimit()
    {
        string pgn = string.Join(' ', Enumerable.Repeat("Nf3 Nf6 Ng1 Ng8", 1_025));

        Assert.Contains("4,096", Assert.Throws<FormatException>(() => PgnGameParser.ParseForImport(pgn)).Message,
            StringComparison.Ordinal);
    }
}
