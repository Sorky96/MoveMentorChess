using System.Text;
using System.Text.RegularExpressions;

namespace MoveMentorChess.Domain;

public static partial class PgnGameParser
{
    private const int MaxImportedPlies = 4_096;

    [GeneratedRegex("""(?:^|(?<=\]))[ \t\uFEFF]*\[(?<key>[A-Za-z0-9_]+)[ \t]+"(?<value>(?:\\[^\r\n]|[^"\\\r\n])*)"[ \t]*\]""", RegexOptions.Multiline)]
    private static partial Regex HeaderRegex();

    public static ImportedGame Parse(string pgn) => ParseCore(pgn, validateForImport: false);

    public static ImportedGame ParseForImport(string pgn) => ParseCore(pgn, validateForImport: true);

    private static ImportedGame ParseCore(string pgn, bool validateForImport)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pgn);

        Dictionary<string, string> headers = new(StringComparer.OrdinalIgnoreCase);
        foreach (Match match in HeaderRegex().Matches(pgn))
        {
            string key = match.Groups["key"].Value;
            string value = match.Groups["value"].Value;
            headers[key] = value;
        }

        if (validateForImport && (headers.ContainsKey("FEN")
            || (headers.TryGetValue("SetUp", out string? setup) && !string.Equals(setup, "0", StringComparison.Ordinal))))
        {
            throw new NotSupportedException("PGN games with a custom starting position (SetUp/FEN) are not supported.");
        }

        List<string> sanMoves = ChessGame.ParsePgnMoves(pgn);
        if (validateForImport)
        {
            ValidateMoves(sanMoves);
        }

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

        using StringReader reader = new(pgnText);
        foreach (string gameText in SplitGames(reader))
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

        if (sanMoves.Count > MaxImportedPlies)
        {
            throw new FormatException("The game exceeds the import limit of 4,096 half-moves.");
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

    private static IEnumerable<string> SplitGames(TextReader reader)
    {
        StringBuilder currentGame = new();
        bool sawMoveText = false;
        bool sawEventHeader = false;

        while (reader.ReadLine() is { } line)
        {
            string trimmedStart = line.TrimStart();
            bool isHeaderLine = IsHeaderLine(trimmedStart);
            bool isEventHeader = isHeaderLine && HeaderRegex().Matches(trimmedStart)
                .Any(match => string.Equals(match.Groups["key"].Value, "Event", StringComparison.OrdinalIgnoreCase));
            bool startsNewGame = isHeaderLine && (sawMoveText || (sawEventHeader && isEventHeader));

            if (startsNewGame)
            {
                yield return currentGame.ToString().Trim();
                currentGame.Clear();
                sawMoveText = false;
                sawEventHeader = false;
            }

            currentGame.AppendLine(line);
            sawEventHeader |= isEventHeader;

            if (!string.IsNullOrWhiteSpace(trimmedStart) && !isHeaderLine && !trimmedStart.StartsWith('%'))
            {
                sawMoveText = true;
            }
        }

        if (currentGame.Length > 0)
        {
            yield return currentGame.ToString().Trim();
        }
    }

    private static bool IsHeaderLine(string trimmedLine)
    {
        return trimmedLine.StartsWith('[')
            && trimmedLine.EndsWith(']');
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
