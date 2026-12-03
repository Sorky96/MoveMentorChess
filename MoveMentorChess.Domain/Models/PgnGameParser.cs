namespace MoveMentorChess.Domain;

public static class PgnGameParser
{
    private const int MaxImportedPlies = 4_096;

    public static ImportedGame Parse(string pgn) => ParseCore(pgn, validateForImport: false);

    public static ImportedGame ParseForImport(string pgn) => ParseCore(pgn, validateForImport: true);

    private static ImportedGame ParseCore(string pgn, bool validateForImport)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pgn);

        Dictionary<string, string> headers = new(StringComparer.OrdinalIgnoreCase);
        List<string> sanMoves = new();
        foreach (PgnTokenizer.Token token in PgnTokenizer.Read(pgn))
        {
            if (token.Tag is { } tag)
            {
                string key = tag.Groups["key"].Value;
                string value = tag.Groups["value"].Value;
                if (validateForImport && (key.Equals("FEN", StringComparison.OrdinalIgnoreCase)
                    || (key.Equals("SetUp", StringComparison.OrdinalIgnoreCase) && value != "0")))
                {
                    throw new NotSupportedException("PGN games with a custom starting position (SetUp/FEN) are not supported.");
                }

                headers[key] = value;
                continue;
            }

            if (token.Error is { } error)
            {
                if (validateForImport)
                    throw new FormatException(error);

                continue;
            }

            ReadOnlySpan<char> text = pgn.AsSpan(token.Start, token.Length);
            if (SanNotation.TryReadPgnMainLineToken(text, out string? san))
            {
                if (san is not null)
                {
                    if (validateForImport && sanMoves.Count == MaxImportedPlies)
                        throw new FormatException("The game exceeds the import limit of 4,096 half-moves.");

                    sanMoves.Add(san);
                }
            }
            else if (validateForImport)
            {
                string preview = text.Length <= 40 ? text.ToString() : text[..40].ToString() + "...";
                throw new FormatException($"Unrecognized PGN movetext token: '{preview}'.");
            }
        }

        if (validateForImport)
            ValidateMoves(sanMoves);

        return new ImportedGame(
            pgn,
            sanMoves,
            GetValue(headers, "White"),
            GetValue(headers, "Black"),
            ParseNullableInt(headers, "WhiteElo"),
            ParseNullableInt(headers, "BlackElo"),
            GetValue(headers, "Date"),
            GetValue(headers, "Result"),
            GetValue(headers, "ECO"),
            GetValue(headers, "Site"),
            new PgnGameMetadata(
                GetValue(headers, "Round"),
                GetValue(headers, "CurrentPosition"),
                GetValue(headers, "Timezone"),
                GetValue(headers, "ECOUrl"),
                GetValue(headers, "UTCDate"),
                GetValue(headers, "UTCTime"),
                GetValue(headers, "TimeControl"),
                GetValue(headers, "Termination"),
                GetValue(headers, "StartTime"),
                GetValue(headers, "EndDate"),
                GetValue(headers, "EndTime"),
                GetValue(headers, "Link"),
                ClassifyTimeControl(GetValue(headers, "TimeControl"))));
    }

    public static PgnBatchParseResult ParseMany(string pgnText) => ParseManyCore(pgnText, validateForImport: false);

    public static PgnBatchParseResult ParseManyForImport(string pgnText) => ParseManyCore(pgnText, validateForImport: true);

    private static PgnBatchParseResult ParseManyCore(string pgnText, bool validateForImport)
    {
        ArgumentNullException.ThrowIfNull(pgnText);
        if (!validateForImport)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(pgnText);
        }

        List<ImportedGame> games = new();
        List<PgnBatchParseError> errors = new();
        int ordinal = 0;

        foreach (string gameText in SplitGames(pgnText))
        {
            if (string.IsNullOrWhiteSpace(gameText))
            {
                continue;
            }

            ordinal++;
            try
            {
                games.Add(ParseCore(gameText, validateForImport));
            }
            catch (Exception ex) when (ex is FormatException or NotSupportedException)
            {
                errors.Add(new PgnBatchParseError(ordinal, ex.Message));
            }
        }

        return new PgnBatchParseResult(games, errors);
    }

    private static void ValidateMoves(List<string> sanMoves)
    {
        if (sanMoves.Count == 0)
        {
            throw new FormatException("No moves were found.");
        }

        ChessGame game = new();
        foreach (string san in sanMoves)
        {
            try
            {
                game.ApplySan(san);
            }
            catch (InvalidOperationException ex)
            {
                throw new FormatException(ex.Message, ex);
            }
        }
    }

    private static IEnumerable<string> SplitGames(string pgn)
    {
        int gameStart = 0;
        bool sawMoveText = false;
        bool sawEventHeader = false;
        foreach (PgnTokenizer.Token token in PgnTokenizer.Read(pgn))
        {
            if (token.Tag is not { } tag)
            {
                sawMoveText = true;
                continue;
            }

            bool isEventHeader = tag.Groups["key"].Value.Equals("Event", StringComparison.OrdinalIgnoreCase);
            if (sawMoveText || (sawEventHeader && isEventHeader))
            {
                yield return pgn[gameStart..token.Start].Trim();
                gameStart = token.Start;
                sawMoveText = false;
                sawEventHeader = false;
            }

            sawEventHeader |= isEventHeader;
        }

        if (gameStart < pgn.Length)
            yield return pgn[gameStart..].Trim();
    }

    private static string? GetValue(Dictionary<string, string> headers, string key)
    {
        return headers.TryGetValue(key, out string? value) ? value : null;
    }

    private static int? ParseNullableInt(Dictionary<string, string> headers, string key)
    {
        return headers.TryGetValue(key, out string? value) && int.TryParse(value, out int parsed)
            ? parsed
            : null;
    }

    public static GameTimeControlCategory ClassifyTimeControl(string? timeControl)
    {
        if (string.IsNullOrWhiteSpace(timeControl))
        {
            return GameTimeControlCategory.Unknown;
        }

        string trimmed = timeControl.Trim();
        if (trimmed.Contains('/', StringComparison.Ordinal))
        {
            return GameTimeControlCategory.Daily;
        }

        string baseSecondsText = trimmed.Split('+', StringSplitOptions.TrimEntries)[0];
        if (!int.TryParse(baseSecondsText, out int baseSeconds))
        {
            return GameTimeControlCategory.Unknown;
        }

        return baseSeconds switch
        {
            < 180 => GameTimeControlCategory.Bullet,
            < 600 => GameTimeControlCategory.Blitz,
            < 1800 => GameTimeControlCategory.Rapid,
            _ => GameTimeControlCategory.Classical
        };
    }
}
