using System.IO;
using System.Text;
using MoveMentorChess.App.Composition;
using MoveMentorChess.App.ViewModels;
using MoveMentorChess.Analysis;
using MoveMentorChess.Engine;
using MoveMentorChess.Localization;
using MoveMentorChess.Opening;
using MoveMentorChess.Persistence;
using Xunit;

namespace MoveMentorChessServices.Tests.App;

public sealed class MainWindowImportReplayTests
{
    private const string FourPlyPgn = """
[Event "Import replay test"]
[Site "Local"]
[Date "2026.06.14"]
[White "Alice"]
[Black "Bob"]
[Result "*"]
[ECO "C20"]

1. e4 e5 2. Nf3 Nc6 *
""";

    private const string QueenPawnPgn = """
[Event "Import replay test 2"]
[Site "Local"]
[Date "2026.06.15"]
[White "Carol"]
[Black "Drew"]
[Result "*"]
[ECO "D06"]

1. d4 d5 2. c4 e6 *
""";

    private const string CustomPositionPgn = """
[SetUp "1"] [FEN "4k3/P7/8/8/8/8/8/4K3 w - - 0 1"]
[Event "Custom position"]

1. a8=Q+ *
""";

    [Fact]
    public async Task ImportPgn_LoadsReplayAndSavesGame()
    {
        RecordingMainWindowAnalysisDataService dataService = new();
        MainWindowViewModel viewModel = CreateViewModel(dataService);

        await viewModel.ImportPgnAsync(FourPlyPgn);

        Assert.True(viewModel.HasImportedGame);
        Assert.Equal(4, viewModel.ImportedMoves.Count);
        Assert.Equal("Imported 4 plies from PGN.", viewModel.StatusMessage);
        Assert.Contains("Alice", viewModel.ImportedGameSummary, StringComparison.Ordinal);
        Assert.Contains("Bob", viewModel.ImportedGameSummary, StringComparison.Ordinal);
        Assert.Single(dataService.SavedGames);
    }

    [Fact]
    public async Task ImportPgnFile_SavesOnlyReplayableGamesAndCountsAllRejections()
    {
        RecordingMainWindowAnalysisDataService dataService = new();
        MainWindowViewModel viewModel = CreateViewModel(dataService);
        string pgn = string.Join("\n\n",
            """[Event "Empty"]""", FourPlyPgn,
            """[Event "Illegal"]""" + "\n\n1. e5 *",
            CustomPositionPgn, QueenPawnPgn);

        PgnFileImportResult? result = await viewModel.ImportPgnFileAsync(() => OpenPgnTextAsync(pgn));

        Assert.NotNull(result);
        Assert.Equal(2, result.ImportedGames);
        Assert.Equal(3, result.SkippedGames);
        Assert.True(result.Saved);
        Assert.Equal(["Alice", "Carol"], result.Games.Select(game => game.WhitePlayer));
        Assert.Equal(4, viewModel.ImportedMoves.Count);
        Assert.Contains("Alice", viewModel.ImportedGameSummary, StringComparison.Ordinal);
        Assert.Contains(Localizer.Format(LocalizedStrings.MainDialogSkippedGames, 3), viewModel.StatusMessage, StringComparison.Ordinal);
        Assert.Equal(result.Games, Assert.Single(dataService.SavedGameBatches));
    }

    [Fact]
    public async Task ImportPgnFile_WithOnlyInvalidGameDoesNotSaveOrReplaceCurrentGame()
    {
        RecordingMainWindowAnalysisDataService dataService = new();
        MainWindowViewModel viewModel = CreateViewModel(dataService);
        await viewModel.ImportPgnAsync(FourPlyPgn);

        PgnFileImportResult? result = await viewModel.ImportPgnFileAsync(() => OpenPgnTextAsync(CustomPositionPgn));

        Assert.NotNull(result);
        Assert.Empty(result.Games);
        Assert.Equal(1, result.SkippedGames);
        Assert.Contains("SetUp/FEN", result.FirstError, StringComparison.Ordinal);
        Assert.Empty(dataService.SavedGameBatches);
        Assert.Contains("Alice", viewModel.ImportedGameSummary, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ImportPgnFile_WhenFileCannotOpenReportsFailureAndClearsBusyState()
    {
        RecordingMainWindowAnalysisDataService dataService = new();
        MainWindowViewModel viewModel = CreateViewModel(dataService);

        PgnFileImportResult? result = await viewModel.ImportPgnFileAsync(
            () => Task.FromException<Stream>(new FileNotFoundException()));

        Assert.NotNull(result);
        Assert.False(result.Saved);
        Assert.Empty(result.Games);
        Assert.Equal(Localizer.Text(LocalizedStrings.MainDialogCouldNotReadPgnFile), viewModel.StatusMessage);
        Assert.False(viewModel.IsBusy);
        Assert.Empty(dataService.SavedGameBatches);
    }

    [Fact]
    public async Task ImportPgnFile_ReportsReadFailureAfterOpeningStream()
    {
        MainWindowViewModel viewModel = CreateViewModel(new RecordingMainWindowAnalysisDataService());

        PgnFileImportResult? result = await viewModel.ImportPgnFileAsync(
            () => Task.FromResult<Stream>(new FailingReadStream()));

        Assert.NotNull(result);
        Assert.Empty(result.Games);
        Assert.Equal(Localizer.Text(LocalizedStrings.MainDialogCouldNotReadPgnFile), viewModel.StatusMessage);
        Assert.False(viewModel.IsBusy);
    }

    [Fact]
    public async Task ImportPgnFile_RejectsOversizeNonSeekableStreamWithoutSaving()
    {
        RecordingMainWindowAnalysisDataService dataService = new();
        MainWindowViewModel viewModel = CreateViewModel(dataService);

        PgnFileImportResult? result = await viewModel.ImportPgnFileAsync(
            () => Task.FromResult<Stream>(new NonSeekablePgnStream(PgnImportFileReader.MaxBytes + 1)));

        Assert.NotNull(result);
        Assert.Empty(result.Games);
        Assert.Equal(Localizer.Format(LocalizedStrings.MainPgnFileTooLarge, PgnImportFileReader.MaxMiB), viewModel.StatusMessage);
        Assert.Empty(dataService.SavedGameBatches);
    }

    [Fact]
    public async Task ImportPgn_RejectsCustomStartingPositionWithoutSaving()
    {
        RecordingMainWindowAnalysisDataService dataService = new();
        MainWindowViewModel viewModel = CreateViewModel(dataService);

        await viewModel.ImportPgnAsync(CustomPositionPgn);

        Assert.False(viewModel.HasImportedGame);
        Assert.Contains("SetUp/FEN", viewModel.StatusMessage, StringComparison.Ordinal);
        Assert.Empty(dataService.SavedGames);
    }

    [Fact]
    public async Task ImportPgn_RejectsUnknownMoveInsteadOfSavingTruncatedGame()
    {
        RecordingMainWindowAnalysisDataService dataService = new();
        MainWindowViewModel viewModel = CreateViewModel(dataService);

        await viewModel.ImportPgnAsync("1. e4 e5 2. Nf9 *");

        Assert.False(viewModel.HasImportedGame);
        Assert.Contains("Nf9", viewModel.StatusMessage, StringComparison.Ordinal);
        Assert.Empty(dataService.SavedGames);
    }

    [Fact]
    public async Task ImportPgnFile_WhenStorageIsUnavailableReportsUnsavedAndKeepsReplay()
    {
        ThrowingAnalysisStore store = new();
        DefaultMainWindowAnalysisDataService dataService = new(() => store, new RecordingAnalysisResultCache());
        MainWindowViewModel viewModel = CreateViewModel(dataService);

        PgnFileImportResult? result = await viewModel.ImportPgnFileAsync(() => OpenPgnTextAsync(FourPlyPgn));

        Assert.NotNull(result);
        Assert.Equal(1, result.ImportedGames);
        Assert.False(result.Saved);
        Assert.Equal(4, viewModel.ImportedMoves.Count);
        Assert.Equal(Localizer.Text(LocalizedStrings.MainPgnNotSaved), viewModel.StatusMessage);
    }

    [Fact]
    public async Task ImportPgnGames_ClearsCachedAnalysisWhenBatchLoadsAnotherGame()
    {
        MainWindowViewModel viewModel = CreateViewModel(new RecordingMainWindowAnalysisDataService());
        ImportedGame firstGame = PgnGameParser.Parse(FourPlyPgn);
        await viewModel.ImportPgnAsync(FourPlyPgn);
        viewModel.LoadAnalysisResult(CreateAnalysisResultWithBlunder(firstGame));

        Assert.Single(viewModel.AnalysisMistakes);

        await viewModel.ImportPgnFileAsync(() => OpenPgnTextAsync(QueenPawnPgn));
        viewModel.SelectedAnalysisFilter = "Blunder";

        Assert.Empty(viewModel.AnalysisMistakes);
        Assert.All(viewModel.ImportedMoves, item => Assert.False(item.HasAnalysisLabel));
    }

    [Fact]
    public async Task ForgetDeletedGameAnalysis_ClearsOnlyMatchingAnalysisWithoutUnloadingReplay()
    {
        MainWindowViewModel viewModel = CreateViewModel(new RecordingMainWindowAnalysisDataService());
        ImportedGame game = PgnGameParser.Parse(FourPlyPgn);
        viewModel.LoadAnalysisResult(CreateAnalysisResultWithBlunder(game));

        await viewModel.HandleSquareClickAsync("e2");
        string boardFen = viewModel.BoardFen;
        PieceMoveOptionViewModel evaluatedMove = Assert.Single(viewModel.PieceMoveOptions, option => option.Uci == "e2e4");
        Assert.NotEmpty(evaluatedMove.EvalText);

        viewModel.ForgetDeletedGameAnalysis("unrelated-game");
        Assert.Same(evaluatedMove, Assert.Single(viewModel.PieceMoveOptions, option => option.Uci == "e2e4"));
        Assert.Single(viewModel.AnalysisMistakes);

        viewModel.ForgetDeletedGameAnalysis(GameFingerprint.Compute(game.PgnText));
        Assert.Empty(viewModel.AnalysisMistakes);
        Assert.DoesNotContain(viewModel.PieceMoveOptions, option => option.Uci == "e2e4");
        Assert.Equal(boardFen, viewModel.BoardFen);
        Assert.True(viewModel.HasImportedGame);
        Assert.Equal(4, viewModel.ImportedMoves.Count);
        Assert.All(viewModel.ImportedMoves, item => Assert.False(item.HasAnalysisLabel));

        await viewModel.HandleSquareClickAsync("e2");
        Assert.Empty(Assert.Single(viewModel.PieceMoveOptions, option => option.Uci == "e2e4").EvalText);
    }

    [Fact]
    public async Task ImportPgn_WhenReplayFailsReportsParseFailureAndDoesNotReplaceState()
    {
        RecordingMainWindowAnalysisDataService dataService = new();
        MainWindowViewModel viewModel = CreateViewModel(dataService);

        await viewModel.ImportPgnAsync("1. e5 *");

        Assert.False(viewModel.HasImportedGame);
        Assert.Empty(viewModel.ImportedMoves);
        Assert.StartsWith("Could not parse PGN:", viewModel.StatusMessage, StringComparison.Ordinal);
        Assert.Empty(dataService.SavedGames);
    }

    [Fact]
    public async Task ReplayCommandsAdvanceBoardSelectionAndCanExecuteState()
    {
        MainWindowViewModel viewModel = CreateViewModel(new RecordingMainWindowAnalysisDataService());
        ImportedGame game = PgnGameParser.Parse(FourPlyPgn);
        IReadOnlyList<ReplayPly> replay = new GameReplayService().Replay(game);
        await viewModel.ImportPgnAsync(FourPlyPgn);

        Assert.True(viewModel.ApplyNextImportedMoveCommand.CanExecute(null));
        Assert.False(viewModel.ApplySelectedImportedMoveCommand.CanExecute(null));

        viewModel.ApplyNextImportedMoveCommand.Execute(null);

        Assert.Equal(replay[0].FenAfter, viewModel.BoardFen);
        Assert.Equal(viewModel.ImportedMoves[0], viewModel.SelectedImportedMove);
        Assert.True(viewModel.ApplySelectedImportedMoveCommand.CanExecute(null));

        viewModel.ApplyNextImportedMoveCommand.Execute(null);
        viewModel.ApplyNextImportedMoveCommand.Execute(null);
        viewModel.ApplyNextImportedMoveCommand.Execute(null);

        Assert.Equal(replay[3].FenAfter, viewModel.BoardFen);
        Assert.Equal(viewModel.ImportedMoves[3], viewModel.SelectedImportedMove);
        Assert.False(viewModel.ApplyNextImportedMoveCommand.CanExecute(null));
    }

    [Fact]
    public async Task ApplySelectedImportedMoveProjectsSelectedReplayPlyToBoard()
    {
        MainWindowViewModel viewModel = CreateViewModel(new RecordingMainWindowAnalysisDataService());
        ImportedGame game = PgnGameParser.Parse(FourPlyPgn);
        IReadOnlyList<ReplayPly> replay = new GameReplayService().Replay(game);
        await viewModel.ImportPgnAsync(FourPlyPgn);

        viewModel.SelectedImportedMove = viewModel.ImportedMoves[2];
        viewModel.ApplySelectedImportedMoveCommand.Execute(null);

        Assert.Equal(replay[2].FenAfter, viewModel.BoardFen);
        Assert.Equal(viewModel.ImportedMoves[2], viewModel.SelectedImportedMove);
        Assert.Contains("Moved board to", viewModel.StatusMessage, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ImportPgn_ReportsUnsavedWhenProductionPersistenceSaveFails()
    {
        ThrowingAnalysisStore store = new();
        DefaultMainWindowAnalysisDataService dataService = new(() => store, new RecordingAnalysisResultCache());
        MainWindowViewModel viewModel = CreateViewModel(dataService);

        await viewModel.ImportPgnAsync(FourPlyPgn);

        Assert.True(viewModel.HasImportedGame);
        Assert.Equal(4, viewModel.ImportedMoves.Count);
        Assert.Equal(Localizer.Text(LocalizedStrings.MainPgnNotSaved), viewModel.StatusMessage);
        Assert.Equal(1, store.SaveImportedGameCallCount);
    }

    [Fact]
    public async Task AnalyzeImportedGamesAsync_UsesInjectedEngineSessionAndAnalysisWorkflow()
    {
        RecordingMainWindowAnalysisDataService dataService = new();
        RecordingEngineAnalyzer engineAnalyzer = new();
        RecordingMainWindowAnalysisWorkflow analysisWorkflow = new();
        MainWindowViewModel viewModel = new(
            new RecordingMainWindowEngineSession(engineAnalyzer),
            dataService,
            analysisWorkflow);
        ImportedGame game = PgnGameParser.Parse(FourPlyPgn);

        BulkPgnAnalysisResult result = await viewModel.AnalyzeImportedGamesAsync([game, game]);

        Assert.Equal(2, result.AnalyzedGames);
        Assert.Same(engineAnalyzer, analysisWorkflow.LastEngineAnalyzer);
        Assert.Equal(1, analysisWorkflow.RunCreationCount);
        Assert.Equal([game, game], analysisWorkflow.AnalyzedGames);
        Assert.All(analysisWorkflow.UsedOptions, options => Assert.Equal(analysisWorkflow.BulkOptions, options));
        Assert.Equal(2, dataService.StoredResults.Count);
        Assert.Equal(game, dataService.StoredResults[0].Game);
        Assert.Equal(PlayerSide.White, dataService.StoredResults[0].Side);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ChessComBulkAnalysis_UsesRequestedAccountForEngineAndCache(bool includeReturnGame)
    {
        const string requestedPlayer = "zULUoWNER";
        string firstGame = FourPlyPgn.Replace("Alice", "AlphaOpponent").Replace("Bob", "ZuluOwner");
        string returnGame = QueenPawnPgn.Replace("Carol", "ZULUOWNER").Replace("Drew", "AlphaOpponent");
        string pgn = includeReturnGame ? firstGame + "\n\n" + returnGame : firstGame;
        RecordingMainWindowAnalysisDataService dataService = new();
        RecordingMainWindowAnalysisWorkflow workflow = new();
        MainWindowViewModel viewModel = new(new RecordingMainWindowEngineSession(new RecordingEngineAnalyzer()),
            dataService, workflow);

        PgnFileImportResult imported = Assert.IsType<PgnFileImportResult>(await viewModel.ImportChessComPgnAsync(pgn));

        Assert.True(imported.Saved);
        Assert.Equal(includeReturnGame ? 2 : 1, imported.ImportedGames);
        Assert.Equal("AlphaOpponent", MainWindowViewModel.DetectPrimaryPlayer(imported.Games));
        Assert.True(MainWindowViewModel.HasGamesForAnalysisPlayer(imported.Games, requestedPlayer));

        BulkPgnAnalysisResult result = await viewModel.AnalyzeImportedGamesAsync(imported.Games, requestedPlayer);

        PlayerSide[] expectedSides = includeReturnGame ? [PlayerSide.Black, PlayerSide.White] : [PlayerSide.Black];
        Assert.Equal(requestedPlayer, result.PrimaryPlayer);
        Assert.Equal(expectedSides.Length, result.AnalyzedGames);
        Assert.Equal(0, result.SkippedGames);
        Assert.Equal(expectedSides, workflow.AnalyzedSides);
        Assert.Equal(expectedSides, dataService.StoredResults.Select(entry => entry.Side));
        Assert.Equal(expectedSides, dataService.CacheLookups
            .Where(entry => entry.Options == workflow.BulkOptions).Select(entry => entry.Side));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ChessComBulkAnalysis_SavesButNeverAnalyzesUnmatchedOrAmbiguousGames(bool includeMatchingGame)
    {
        const string requestedPlayer = "ZuluOwner";
        string ambiguousGame = FourPlyPgn.Replace("Alice", "ZuluOwner").Replace("Bob", "zuluowner");
        string pgn = FourPlyPgn + "\n\n" + ambiguousGame;
        if (includeMatchingGame)
        {
            pgn += "\n\n" + QueenPawnPgn.Replace("Drew", "ZuluOwner");
        }

        RecordingMainWindowAnalysisDataService dataService = new();
        RecordingMainWindowAnalysisWorkflow workflow = new();
        MainWindowViewModel viewModel = new(new RecordingMainWindowEngineSession(new RecordingEngineAnalyzer()),
            dataService, workflow);

        PgnFileImportResult imported = Assert.IsType<PgnFileImportResult>(await viewModel.ImportChessComPgnAsync(pgn));

        Assert.True(imported.Saved);
        Assert.Equal(includeMatchingGame ? 3 : 2, Assert.Single(dataService.SavedGameBatches).Count);
        Assert.Equal(includeMatchingGame, MainWindowViewModel.HasGamesForAnalysisPlayer(imported.Games, requestedPlayer));

        BulkPgnAnalysisResult result = await viewModel.AnalyzeImportedGamesAsync(imported.Games, requestedPlayer);

        Assert.Equal(requestedPlayer, result.PrimaryPlayer);
        Assert.Equal(2, result.SkippedGames);
        Assert.Equal(includeMatchingGame ? 1 : 0, result.AnalyzedGames);
        Assert.Equal(includeMatchingGame ? 1 : 0, workflow.RunCreationCount);
        PlayerSide[] expectedSides = includeMatchingGame ? [PlayerSide.Black] : [];
        Assert.Equal(expectedSides, workflow.AnalyzedSides);
        Assert.Equal(expectedSides, dataService.CacheLookups
            .Where(entry => entry.Options == workflow.BulkOptions).Select(entry => entry.Side));
    }

    private static MainWindowViewModel CreateViewModel(IMainWindowAnalysisDataService dataService)
        => new(new MissingStockfishPathResolver(), dataService);

    private static Task<Stream> OpenPgnTextAsync(string pgn)
        => Task.FromResult<Stream>(new MemoryStream(Encoding.UTF8.GetBytes(pgn)));

    private sealed class NonSeekablePgnStream(int byteCount) : MemoryStream(new byte[byteCount])
    {
        public override bool CanSeek => false;
    }

    private sealed class FailingReadStream : MemoryStream
    {
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
            => ValueTask.FromException<int>(new IOException("Simulated read failure."));
    }

    private static GameAnalysisResult CreateAnalysisResultWithBlunder(ImportedGame game, PlayerSide side = PlayerSide.White)
    {
        ReplayPly replay = new GameReplayService().Replay(game)[0];
        EngineAnalysis before = new(
            replay.FenBefore,
            [new EngineLine(replay.Uci, 40, null, [replay.Uci])],
            replay.Uci);
        EngineAnalysis after = new(
            replay.FenAfter,
            [new EngineLine(replay.Uci, -220, null, [replay.Uci])],
            replay.Uci);
        MoveAnalysisResult move = new(
            replay,
            before,
            after,
            EvalBeforeCp: 40,
            EvalAfterCp: -220,
            BestMateIn: null,
            PlayedMateIn: null,
            CentipawnLoss: 260,
            MoveQualityBucket.Blunder,
            MaterialDeltaCp: 0,
            MistakeTag: new MistakeTag("hanging_piece", 0.9, []),
            Explanation: new MoveExplanation("short", "hint"));
        SelectedMistake mistake = new(
            [move],
            MoveQualityBucket.Blunder,
            move.MistakeTag,
            move.Explanation!);

        return new GameAnalysisResult(game, side, [replay], [move], [mistake]);
    }

    private sealed class MissingStockfishPathResolver : IStockfishPathResolver
    {
        public string? Resolve() => null;
    }

    private sealed class RecordingMainWindowAnalysisDataService : IMainWindowAnalysisDataService
    {
        public List<ImportedGame> SavedGames { get; } = [];

        public List<IReadOnlyList<ImportedGame>> SavedGameBatches { get; } = [];

        public List<(ImportedGame Game, PlayerSide Side, EngineAnalysisOptions Options, GameAnalysisResult Result)> StoredResults { get; } = [];

        public List<(PlayerSide Side, EngineAnalysisOptions Options)> CacheLookups { get; } = [];

        public bool TrySaveImportedGame(ImportedGame game)
        {
            SavedGames.Add(game);
            return true;
        }

        public bool TrySaveImportedGames(IReadOnlyList<ImportedGame> games)
        {
            SavedGameBatches.Add(games);
            return true;
        }

        public bool TryLoadImportedGame(string gameFingerprint, out ImportedGame? game)
        {
            game = null;
            return false;
        }

        public bool TryGetCachedAnalysis(ImportedGame game, PlayerSide side, EngineAnalysisOptions options, out GameAnalysisResult? result)
        {
            CacheLookups.Add((side, options));
            result = null;
            return false;
        }

        public void StoreAnalysisResult(ImportedGame game, PlayerSide side, EngineAnalysisOptions options, GameAnalysisResult result)
        {
            StoredResults.Add((game, side, options, result));
        }

        public IPlayerMistakeProfileSource? CreatePlayerMistakeProfileSource() => null;

        public OpeningTheoryQueryService? CreateOpeningTheory() => null;
    }

    private sealed class RecordingMainWindowEngineSession(IEngineAnalyzer analyzer) : IMainWindowEngineSession
    {
        public bool IsAvailable => true;

        public IEngineAnalyzer? Analyzer => analyzer;

        public string Reload() => "Engine ready.";

        public MainWindowEngineSummary RefreshSummary(string fen)
            => new([], null);

        public EngineAnalysis AnalyzePosition(string fen, EngineAnalysisOptions options)
            => analyzer.AnalyzePosition(fen, options);

        public void Dispose()
        {
        }
    }

    private sealed class RecordingMainWindowAnalysisWorkflow : IMainWindowAnalysisWorkflow
    {
        public EngineAnalysisOptions BulkOptions { get; } = new(Depth: 9, MultiPv: 2, MoveTimeMs: 120);

        public IEngineAnalyzer? LastEngineAnalyzer { get; private set; }

        public int RunCreationCount { get; private set; }

        public List<ImportedGame> AnalyzedGames { get; } = [];

        public List<PlayerSide> AnalyzedSides { get; } = [];

        public List<EngineAnalysisOptions> UsedOptions { get; } = [];

        public EngineAnalysisOptions CreateDefaultAnalysisOptions()
            => new();

        public EngineAnalysisOptions CreateBulkAnalysisOptions()
            => BulkOptions;

        public IMainWindowAnalysisRun CreateAnalysisRun(IEngineAnalyzer engineAnalyzer)
        {
            LastEngineAnalyzer = engineAnalyzer;
            RunCreationCount++;
            return new RecordingMainWindowAnalysisRun(this);
        }

        private sealed class RecordingMainWindowAnalysisRun(RecordingMainWindowAnalysisWorkflow owner) : IMainWindowAnalysisRun
        {
            public Task<GameAnalysisResult> AnalyzeGameAsync(
                ImportedGame game,
                PlayerSide side,
                EngineAnalysisOptions options,
                IProgress<GameAnalysisProgress>? progress,
                CancellationToken cancellationToken = default)
            {
                owner.AnalyzedGames.Add(game);
                owner.AnalyzedSides.Add(side);
                owner.UsedOptions.Add(options);
                return Task.FromResult(CreateAnalysisResultWithBlunder(game, side));
            }

            public void Dispose()
            {
            }
        }
    }

    private sealed class RecordingEngineAnalyzer : IEngineAnalyzer
    {
        public EngineAnalysis AnalyzePosition(string fen, EngineAnalysisOptions options)
            => new(fen, [new EngineLine("e2e4", 20, null, ["e2e4"])], "e2e4");
    }

    private sealed class RecordingAnalysisResultCache : IAnalysisResultCache
    {
        public GameAnalysisCacheKey CreateKey(ImportedGame game, PlayerSide side, EngineAnalysisOptions options)
            => new(GameFingerprint.Compute(game.PgnText), side, options.Depth, options.MultiPv, options.MoveTimeMs);

        public bool TryGetResult(GameAnalysisCacheKey key, out GameAnalysisResult? result)
        {
            result = null;
            return false;
        }

        public void StoreResult(GameAnalysisCacheKey key, GameAnalysisResult result)
        {
        }

        public void RemoveGame(string gameFingerprint)
        {
        }

        public bool TryGetWindowState(ImportedGame importedGame, out AnalysisWindowState? state)
        {
            state = null;
            return false;
        }

        public void StoreWindowState(ImportedGame importedGame, AnalysisWindowState state)
        {
        }
    }

    private sealed class ThrowingAnalysisStore : IAnalysisStore
    {
        public int SaveImportedGameCallCount { get; private set; }

        public void SaveImportedGame(ImportedGame game)
        {
            SaveImportedGameCallCount++;
            throw new InvalidOperationException("Storage is unavailable.");
        }

        public void SaveImportedGames(IReadOnlyList<ImportedGame> games)
        {
            throw new InvalidOperationException("Storage is unavailable.");
        }

        public bool TryLoadImportedGame(string gameFingerprint, out ImportedGame? game)
        {
            game = null;
            return false;
        }

        public bool DeleteImportedGame(string gameFingerprint) => false;

        public IReadOnlyList<SavedImportedGameSummary> ListImportedGames(string? filterText = null, int limit = 200)
            => [];

        public IReadOnlyList<GameAnalysisResult> ListResults(string? filterText = null, int limit = 500)
            => [];

        public bool TryLoadResult(GameAnalysisCacheKey key, out GameAnalysisResult? result)
        {
            result = null;
            return false;
        }

        public void SaveResult(GameAnalysisCacheKey key, GameAnalysisResult result)
        {
        }

        public IReadOnlyList<StoredMoveAnalysis> ListMoveAnalyses(string? filterText = null, int limit = 5000)
            => [];

        public IReadOnlyList<MoveAdviceFeedback> ListMoveAdviceFeedback(string? filterText = null, int limit = 5000)
            => [];

        public bool TryLoadWindowState(string gameFingerprint, out AnalysisWindowState? state)
        {
            state = null;
            return false;
        }

        public void SaveWindowState(string gameFingerprint, AnalysisWindowState state)
        {
        }
    }
}
