using System.Text.RegularExpressions;

namespace MoveMentorChess.Domain;

internal static partial class PgnTokenizer
{
    [GeneratedRegex("""\G\[\s*(?<key>[A-Za-z0-9_]+)\s*"(?<value>(?:\\[^\r\n]|[^"\\\r\n])*)"\s*\]""")]
    private static partial Regex TagPairRegex();

    internal readonly record struct Token(int Start, int Length, Match? Tag = null, string? Error = null);

    // Keep tag pairs and main-line tokens only. Comments and nested variations
    // are skipped before looking for tags or deciding where a game starts.
    internal static IEnumerable<Token> Read(string pgn)
    {
        int variationDepth = 0;
        for (int i = 0; i < pgn.Length;)
        {
            char current = pgn[i];
            if (char.IsWhiteSpace(current) || (current == '\uFEFF' && i == 0))
            {
                i++;
            }
            else if (current == ';' || (current == '%' && IsLineStart(pgn, i)))
            {
                while (i < pgn.Length && pgn[i] is not ('\r' or '\n'))
                    i++;
            }
            else if (current == '{')
            {
                int end = pgn.IndexOf('}', i + 1);
                if (end < 0)
                {
                    yield return new Token(i, 0, Error: "Unterminated PGN comment.");
                    yield break;
                }

                i = end + 1;
            }
            else if (current == '(')
            {
                variationDepth++;
                i++;
            }
            else if (current == ')' && variationDepth > 0)
            {
                variationDepth--;
                i++;
            }
            else if (variationDepth > 0)
            {
                i++;
            }
            else if (current == '[')
            {
                Match tag = TagPairRegex().Match(pgn, i);
                if (tag.Success)
                {
                    yield return new Token(i, tag.Length, tag);
                    i += tag.Length;
                }
                else
                {
                    yield return new Token(i++, 1, Error: "Invalid PGN tag pair.");
                }
            }
            else
            {
                int start = i++;
                if (current is not ('*' or ']' or '}' or ')'))
                {
                    while (i < pgn.Length && !IsTokenBoundary(pgn[i]))
                        i++;
                }

                yield return new Token(start, i - start);
            }
        }

        if (variationDepth > 0)
            yield return new Token(pgn.Length, 0, Error: "Unterminated PGN variation.");
    }

    private static bool IsLineStart(string pgn, int index) =>
        index == 0 || pgn[index - 1] is '\r' or '\n' || (index == 1 && pgn[0] == '\uFEFF');

    private static bool IsTokenBoundary(char value) =>
        char.IsWhiteSpace(value) || value is '[' or ']' or '{' or '}' or '(' or ')' or ';' or '*' or '$';
}
