using System.Text.Json;

namespace MoveMentorChess.OpeningSeedTool;

internal static class SupportedOpeningLines
{
    internal static Dictionary<string, string> Load(string path)
    {
        using FileStream stream = File.OpenRead(path);
        Dictionary<string, string>? lines = JsonSerializer.Deserialize<Dictionary<string, string>>(stream);
        if (lines is null || lines.Count == 0 || lines.Any(line =>
            string.IsNullOrWhiteSpace(line.Key) || string.IsNullOrWhiteSpace(line.Value)))
        {
            throw new InvalidOperationException("Supported lines must map nonempty names to nonempty UCI routes.");
        }

        return lines;
    }

    internal static HashSet<Guid> Resolve(OpeningTreeBuildResult tree, Dictionary<string, string> lines)
    {
        OpeningPositionNode root = tree.Nodes.SingleOrDefault(node => node.Ply == 0)
            ?? throw new InvalidOperationException("Supported lines require an initial position in the corpus.");
        HashSet<string> requiredMoves = lines.Values.SelectMany(SplitRoute).ToHashSet(StringComparer.Ordinal);
        ILookup<(Guid FromNodeId, string MoveUci), OpeningMoveEdge> observedEdges = tree.Edges
            .Where(edge => requiredMoves.Contains(edge.MoveUci))
            .ToLookup(edge => (edge.FromNodeId, edge.MoveUci));
        HashSet<Guid> protectedEdgeIds = [];

        foreach ((string name, string route) in lines)
        {
            Guid current = root.Id;
            foreach (string move in SplitRoute(route))
            {
                OpeningMoveEdge? edge = observedEdges[(current, move)].SingleOrDefault();
                if (edge is null || edge.DistinctGameCount < 2)
                {
                    throw new InvalidOperationException(
                        $"Supported line '{name}' has fewer than two observed games at move '{move}'.");
                }

                protectedEdgeIds.Add(edge.Id);
                current = edge.ToNodeId;
            }
        }

        return protectedEdgeIds;
    }

    private static string[] SplitRoute(string route) =>
        route.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
}
