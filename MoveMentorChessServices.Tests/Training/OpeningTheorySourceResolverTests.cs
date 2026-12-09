using MoveMentorChess.Opening;
using MoveMentorChess.App.ViewModels;
using MoveMentorChess.Persistence;
using Xunit;

namespace MoveMentorChessServices.Tests.Training;

public sealed class PersistenceOpeningTheorySourceResolverTests
{
    private const string StartFen = "rnbqkbnr/pppppppp/8/8/8/8/PPPPPPPP/RNBQKBNR w KQkq - 0 1";
    private const string E4Fen = "rnbqkbnr/pppppppp/8/8/4P3/8/PPPP1PPP/RNBQKBNR b KQkq e3 0 1";

    [Fact]
    public void Create_UsesLocalSqliteStoreWhenBundledSeedIsMissing()
    {
        string localDatabasePath = CreateTempDatabasePath();
        FakeOpeningSeedRuntimeEnvironment environment = new(@"C:\app-root");

        try
        {
            SqliteAnalysisStore localStore = new(localDatabasePath);
            localStore.ReplaceOpeningTree(CreateSingleNodeTree(StartFen));

            OpeningTheoryQueryService service = PersistenceOpeningTheorySourceResolver.Create((IOpeningTheoryStore)localStore, environment);

            Assert.True(service.TryGetPositionByFen(StartFen, out OpeningTheoryPosition? position));
            Assert.NotNull(position);
            Assert.Contains(
                OpeningSeedBootstrapper.BundledSeedRelativePath,
                Assert.Single(environment.FileExistenceChecks),
                StringComparison.Ordinal);
        }
        finally
        {
            DeleteTempDatabase(localDatabasePath);
        }
    }

    [Fact]
    public void Create_UsesBundledSeedStoreWhenSeedExists()
    {
        string localDatabasePath = CreateTempDatabasePath();
        string seedRoot = Path.Join(Path.GetTempPath(), $"MoveMentorChessServices-seed-{Guid.NewGuid():N}");
        FakeOpeningSeedRuntimeEnvironment environment = new(seedRoot);
        string seedPath = OpeningSeedBootstrapper.GetDefaultBundledSeedPath(environment);

        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(seedPath)!);
            SqliteAnalysisStore localStore = new(localDatabasePath);
            localStore.ReplaceOpeningTree(CreateSingleNodeTree(StartFen));
            SqliteAnalysisStore seedStore = new(seedPath);
            seedStore.ReplaceOpeningTree(CreateSeedTree());
            environment.AddFile(seedPath, new DateTime(2026, 6, 1, 16, 0, 0, DateTimeKind.Utc));

            OpeningTheoryQueryService service = PersistenceOpeningTheorySourceResolver.Create((IOpeningTheoryStore)localStore, environment);

            Assert.False(service.TryGetPositionByFen(StartFen, out _));
            Assert.True(service.TryGetPositionByFen(E4Fen, out OpeningTheoryPosition? seedPosition));
            Assert.NotNull(seedPosition);
        }
        finally
        {
            DeleteTempDatabase(localDatabasePath);
            DeleteTempDatabase(seedPath);
            if (Directory.Exists(seedRoot))
            {
                Directory.Delete(seedRoot, recursive: true);
            }
        }
    }

    [Fact]
    public void ResolveTheoryStore_ReusesBundledSeedStoreForSameSeedPath()
    {
        string localDatabasePath = CreateTempDatabasePath();
        string seedRoot = Path.Join(Path.GetTempPath(), $"MoveMentorChessServices-seed-{Guid.NewGuid():N}");
        FakeOpeningSeedRuntimeEnvironment environment = new(seedRoot);
        string seedPath = OpeningSeedBootstrapper.GetDefaultBundledSeedPath(environment);

        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(seedPath)!);
            SqliteAnalysisStore localStore = new(localDatabasePath);
            SqliteAnalysisStore seedStore = new(seedPath);
            seedStore.ReplaceOpeningTree(CreateSeedTree());
            environment.AddFile(seedPath, new DateTime(2026, 6, 1, 16, 0, 0, DateTimeKind.Utc));

            IOpeningTheoryStore first = PersistenceOpeningTheorySourceResolver.ResolveTheoryStore(localStore, environment);
            IOpeningTheoryStore second = PersistenceOpeningTheorySourceResolver.ResolveTheoryStore(localStore, environment);

            Assert.NotSame(localStore, first);
            Assert.Same(first, second);
        }
        finally
        {
            DeleteTempDatabase(localDatabasePath);
            DeleteTempDatabase(seedPath);
            if (Directory.Exists(seedRoot))
            {
                Directory.Delete(seedRoot, recursive: true);
            }
        }
    }

    [Theory]
    [InlineData("corrupt")]
    [InlineData("schema-only")]
    [InlineData("node-only")]
    public void ResolveTheoryStore_FallsBackLocallyWithoutReusingAnUnrelatedCachedSeed(string seedKind)
    {
        DirectoryInfo directory = Directory.CreateTempSubdirectory();
        try
        {
            SqliteAnalysisStore local = new(Path.Join(directory.FullName, "local.db"));
            local.ReplaceOpeningTree(CreateSingleNodeTree(StartFen));
            FakeOpeningSeedRuntimeEnvironment validEnvironment = new(Path.Join(directory.FullName, "valid"));
            string validPath = PrepareSeedPath(validEnvironment);
            new SqliteAnalysisStore(validPath).ReplaceOpeningTree(CreateSeedTree());
            Assert.NotSame(local, PersistenceOpeningTheorySourceResolver.ResolveTheoryStore(local, validEnvironment));

            FakeOpeningSeedRuntimeEnvironment invalidEnvironment = new(Path.Join(directory.FullName, "invalid"));
            string invalidPath = PrepareSeedPath(invalidEnvironment);
            if (seedKind == "corrupt")
            {
                File.WriteAllText(invalidPath, "This is not a SQLite database.");
            }
            else
            {
                SqliteAnalysisStore invalidSeed = new(invalidPath);
                if (seedKind == "node-only")
                {
                    invalidSeed.ReplaceOpeningTree(CreateSingleNodeTree(E4Fen));
                }
            }

            Assert.Same(local, PersistenceOpeningTheorySourceResolver.ResolveTheoryStore(local, invalidEnvironment));
            Assert.Same(local, PersistenceOpeningTheorySourceResolver.ResolveTheoryStore(local, invalidEnvironment));
            Assert.True(local.TryGetOpeningPositionByKey(OpeningPositionKeyBuilder.BuildKey(StartFen).Value, out _));

            // A failed open must not cache an unusable seed.
            File.Delete(invalidPath);
            new SqliteAnalysisStore(invalidPath).ReplaceOpeningTree(CreateSeedTree());
            Assert.NotSame(local, PersistenceOpeningTheorySourceResolver.ResolveTheoryStore(local, invalidEnvironment));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    private static string PrepareSeedPath(FakeOpeningSeedRuntimeEnvironment environment)
    {
        string path = OpeningSeedBootstrapper.GetDefaultBundledSeedPath(environment);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        environment.AddFile(path, DateTime.UnixEpoch);
        return path;
    }

    private static OpeningTreeBuildResult CreateSeedTree()
    {
        ChessGame board = new();
        Assert.True(board.TryLoadFen(E4Fen, out _));
        Assert.True(board.TryApplyUci("e7e5", out _, out _));
        OpeningPositionNode from = Assert.Single(CreateSingleNodeTree(E4Fen).Nodes);
        OpeningPositionNode to = Assert.Single(CreateSingleNodeTree(board.GetFen()).Nodes);
        return new OpeningTreeBuildResult([from, to], [new OpeningMoveEdge
        {
            Id = Guid.NewGuid(),
            FromNodeId = from.Id,
            ToNodeId = to.Id,
            MoveUci = "e7e5",
            MoveSan = "e5",
            RankWithinPosition = 1
        }], []);
    }

    private static OpeningTreeBuildResult CreateSingleNodeTree(string fen)
    {
        OpeningPositionKey positionKey = OpeningPositionKeyBuilder.BuildKey(fen);
        OpeningPositionNode node = new()
        {
            Id = Guid.NewGuid(),
            PositionKey = positionKey.Value,
            Fen = fen,
            Ply = 0,
            MoveNumber = 1,
            SideToMove = fen.Contains(" b ", StringComparison.Ordinal) ? "Black" : "White",
            OccurrenceCount = 1,
            DistinctGameCount = 1
        };

        return new OpeningTreeBuildResult([node], [], []);
    }

    private static string CreateTempDatabasePath()
    {
        return Path.Join(Path.GetTempPath(), $"MoveMentorChessServices-theory-source-{Guid.NewGuid():N}.db");
    }

    private static void DeleteTempDatabase(string databasePath)
    {
        if (File.Exists(databasePath))
        {
            File.Delete(databasePath);
        }
    }

    private sealed class FakeOpeningSeedRuntimeEnvironment(string baseDirectory) : IOpeningSeedRuntimeEnvironment
    {
        private readonly HashSet<string> files = new(StringComparer.OrdinalIgnoreCase);

        public string BaseDirectory { get; } = baseDirectory;

        public List<string> FileExistenceChecks { get; } = [];

        public void AddFile(string path, DateTime lastWriteTimeUtc)
        {
            files.Add(path);
            LastWriteTimes[path] = lastWriteTimeUtc;
        }

        public Dictionary<string, DateTime> LastWriteTimes { get; } = new(StringComparer.OrdinalIgnoreCase);

        public bool FileExists(string path)
        {
            FileExistenceChecks.Add(path);
            return files.Contains(path);
        }

        public DateTime GetLastWriteTimeUtc(string path) => LastWriteTimes[path];
    }
}
