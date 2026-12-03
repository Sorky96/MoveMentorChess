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
    [InlineData("[ SetUp \"1\" ]")]
    [InlineData("[\tFEN \"4k3/P7/8/8/8/8/8/4K3 w - - 0 1\" ]")]
    [InlineData("[FEN \"4k3/P7/8/8/8/8/8/4K3 w - - 0 1\"]")]
    [InlineData("  [Event \"Imported\"] [FEN \"4k3/P7/8/8/8/8/8/4K3 w - - 0 1\"]")]
    public void ParseForImport_RejectsCustomStartEvenIfMovesAreLegalOnDefaultBoard(string tags)
    {
        NotSupportedException error = Assert.Throws<NotSupportedException>(() =>
            PgnGameParser.ParseForImport(tags + "\n\n1. e4 e5 *"));

        Assert.Contains("SetUp/FEN", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ParseForImport_PreservesMovesAndMetadataWhenCommentsContainFakeTags()
    {
        const string pgn = """
            [ White "Alice [analysis]" ]
            [ SetUp "0" ]

            1.e4! $1 {
            [FEN "diagram"]
            [White "Not Alice"]
            } e5 (1... c5 (1... d5) 2.Nf3) 2.Nf3 ; [FEN "also a comment"]
            Nc6 *
            """;

        ImportedGame imported = PgnGameParser.ParseForImport(pgn);
        ImportedGame reopened = PgnGameParser.Parse(imported.PgnText);

        Assert.Equal("Alice [analysis]", imported.WhitePlayer);
        Assert.Equal(imported.WhitePlayer, reopened.WhitePlayer);
        Assert.Equal(["e4", "e5", "Nf3", "Nc6"], imported.SanMoves);
        Assert.Equal(imported.SanMoves, reopened.SanMoves);
    }

    [Theory]
    [InlineData("1. e4 e5 2. Nf9 *", "Nf9")]
    [InlineData("1.e4 e5 2.not_a_move Nc6 *", "not_a_move")]
    public void ParseForImport_RejectsUnrecognizedMainLineTokens(string pgn, string token)
    {
        Assert.Contains(token, Assert.Throws<FormatException>(() => PgnGameParser.ParseForImport(pgn)).Message,
            StringComparison.Ordinal);
    }

    [Fact]
    public void ParseManyForImport_DoesNotSplitOnCommentTagsAndSkipsUnknownMoves()
    {
        const string annotated = """
            [Event "Annotation"]

            1.e4 {
            [Event "Not a game"]
            [FEN "diagram"]
            } e5 *
            """;
        const string invalid = """
            [Event "Invalid"]

            1.e4 e5 2.Nf9 *
            """;

        PgnBatchParseResult result = PgnGameParser.ParseManyForImport(
            string.Join("\n\n", annotated, invalid, ValidPgn));

        Assert.Equal(2, result.Games.Count);
        Assert.Equal(["e4", "e5"], result.Games[0].SanMoves);
        Assert.Equal(2, Assert.Single(result.Errors).GameOrdinal);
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
