using System.IO;
using MoveMentorChess.App.ViewModels;
using MoveMentorChess.Opening;
using MoveMentorChess.Persistence;
using Xunit;

namespace MoveMentorChessServices.Tests.App;

public sealed class OpeningTrainerSessionControllerTests
{
    private const string StartFen = "rnbqkbnr/pppppppp/8/8/8/8/PPPPPPPP/RNBQKBNR w KQkq - 0 1";

    [Fact]
    public void MoveNext_ResetsHintProgressionForNewPosition()
    {
        OpeningTrainerWorkspaceService workspace = new(
            new EmptyAnalysisStore(),
            new EmptyAnalysisStore(),
            new EmptyAnalysisStore());
        CapturingCallbacks callbacks = new();
        OpeningTrainerSessionController controller = new(workspace, callbacks);
        OpeningTrainingSession session = CreateSession(
            CreatePosition(
                "position-1",
                [
                    new TrainingCoachHint(TrainingCoachHintLevel.Light, "First light", "First light hint."),
                    new TrainingCoachHint(TrainingCoachHintLevel.Plan, "First plan", "First plan hint.")
                ]),
            CreatePosition(
                "position-2",
                [
                    new TrainingCoachHint(TrainingCoachHintLevel.Light, "Second light", "Second light hint."),
                    new TrainingCoachHint(TrainingCoachHintLevel.Plan, "Second plan", "Second plan hint.")
                ]));

        controller.StartSession(session, "test", recommendationId: null);
        Assert.Equal(TrainingCoachHintLevel.Light, controller.ShowNextHint().Hint?.Level);
        Assert.Equal(TrainingCoachHintLevel.Plan, controller.ShowNextHint().Hint?.Level);

        controller.MoveNext();

        OpeningTrainerSessionController.HintResult nextPositionHint = controller.ShowNextHint();
        Assert.Equal("position-2", callbacks.LastPositionId);
        Assert.Equal(TrainingCoachHintLevel.Light, nextPositionHint.Hint?.Level);
    }

    [Fact]
    public void MoveNext_RetriesClosingTheReminderWithoutSavingTheResultAgain()
    {
        EmptyAnalysisStore store = new() { FailReviewCompletionOnce = true };
        OpeningTrainerWorkspaceService workspace = new(store, store, store, historyStore: store);
        CapturingCallbacks callbacks = new();
        OpeningTrainerSessionController controller = new(workspace, callbacks);
        OpeningTrainingPosition position = CreatePosition("review-position", []) with
        {
            OpeningBranchKey = new OpeningBranchKey("review-branch")
        };
        OpeningTrainingSession session = CreateSession(position);
        OpeningTrainingScheduledAction review = new("reminder", session.PlayerKey, "prior-session",
            TrainingNextActionKind.ReturnTomorrow, position.OpeningLineKey, position.OpeningBranchKey, position.OpeningPositionKey,
            session.CreatedUtc.AddDays(-1), session.CreatedUtc, OpeningTrainingScheduledActionStatus.Pending);
        controller.StartSession(session, "today_recommendation", position.OpeningLineKey.Value, scheduledReview: review);
        Assert.True(controller.EvaluateMove("e2e4").Accepted);

        controller.MoveNext();

        OpeningTrainingSessionResult persisted = Assert.Single(store.SavedResults);
        Assert.Equal(1, store.ReviewSaveCalls);
        Assert.True(controller.IsScheduledReviewCompletionPending);
        Assert.Equal(1, callbacks.ReviewCompletionFailures);
        Assert.Null(callbacks.CompletedResult);
        Assert.False(controller.EvaluateMove("e2e4").HasValue);

        controller.MoveNext();

        Assert.False(controller.IsScheduledReviewCompletionPending);
        Assert.Same(persisted, callbacks.CompletedResult);
        Assert.Single(store.SavedResults);
        Assert.Equal(1, store.ReviewSaveCalls);
        Assert.Equal(2, store.ReminderCompletionCalls);
        Assert.Equal((review.PlayerKey, review.Id, persisted.CompletedUtc), store.CompletedReminder);
    }

    [Fact]
    public void RetryScheduledReviewCompletions_ClosesTheOriginalReminderAfterStartingAnotherStudy()
    {
        EmptyAnalysisStore store = new() { FailReviewCompletionOnce = true };
        OpeningTrainerWorkspaceService workspace = new(store, store, store, historyStore: store);
        CapturingCallbacks callbacks = new();
        OpeningTrainerSessionController controller = new(workspace, callbacks);
        OpeningTrainingPosition position = CreatePosition("review-position", []) with
        {
            OpeningBranchKey = new OpeningBranchKey("review-branch")
        };
        OpeningTrainingSession session = CreateSession(position);
        OpeningTrainingScheduledAction review = new("reminder", session.PlayerKey, "prior-session",
            TrainingNextActionKind.ReturnTomorrow, position.OpeningLineKey, position.OpeningBranchKey, position.OpeningPositionKey,
            session.CreatedUtc.AddDays(-1), session.CreatedUtc, OpeningTrainingScheduledActionStatus.Pending);
        controller.StartSession(session, "today_recommendation", position.OpeningLineKey.Value, scheduledReview: review);
        Assert.True(controller.EvaluateMove("e2e4").Accepted);
        controller.MoveNext();
        OpeningTrainingSessionResult persisted = Assert.Single(store.SavedResults);

        OpeningTrainingSession next = CreateSession(CreatePosition("next-study", []))
            with { SessionId = "next-session", PlayerKey = "another-player" };
        controller.TrackAbandonmentIfLeavingStudy(2, 0, 2, 3);
        controller.StartSession(next, "manual", null);
        Assert.False(controller.IsScheduledReviewCompletionPending);
        Assert.True(controller.HasPendingReviewCompletions);
        Assert.True(controller.HasPendingReviewCompletion(review));

        controller.RetryScheduledReviewCompletions();
        controller.RetryScheduledReviewCompletions();

        Assert.False(controller.HasPendingReviewCompletions);
        Assert.Equal("next-study", controller.CurrentPosition?.PositionId);
        Assert.Empty(controller.CurrentSessionAttempts);
        Assert.Null(callbacks.CompletedResult);
        Assert.Same(persisted, Assert.Single(store.SavedResults));
        Assert.Equal(1, store.ReviewSaveCalls);
        Assert.Equal(2, store.ReminderCompletionCalls);
        Assert.Equal((review.PlayerKey, review.Id, persisted.CompletedUtc), store.CompletedReminder);
    }

    [Fact]
    public void EvaluateMove_RestoresSelectedLineAfterReturningFromAnAlternative()
    {
        DirectoryInfo temp = Directory.CreateTempSubdirectory();
        try
        {
            OpeningGameParser parser = new();
            OpeningParsedGame Parse(string pgn)
            {
                ImportedGame game = PgnGameParser.Parse(pgn);
                return new OpeningParsedGame(game, parser.Parse(game));
            }

            OpeningTreeBuildResult tree = new OpeningTreePostProcessor().Process(new OpeningTreeBuilder().Build(
                [
                    Parse("1. Nf3 d5 2. c4 dxc4 3. e3 Nf6 *"),
                    Parse("1. Nf3 d5 2. d4 Nf6 3. Nc3 e6 *")
                ]));
            Guid retiRootId = Assert.Single(tree.Edges, edge => edge.MoveUci == "d5c4").ToNodeId;
            OpeningPositionNode root = Assert.Single(tree.Nodes, node => node.Id == retiRootId);
            SqliteAnalysisStore store = new(Path.Join(temp.FullName, "trainer.db"));
            store.SaveOpeningTree(tree);
            OpeningLineCatalogItem line = OpeningLineCatalogBuilder.CreateItem(
                "A09", "Reti Accepted", string.Empty, RepertoireSide.White,
                new OpeningPositionKey(root.PositionKey), root.Fen, 1, 1);
            OpeningTrainerWorkspaceService workspace = new(store);
            Assert.True(workspace.TryGetOverview(line, "player", out OpeningTrainerOverview? overview));
            Assert.NotNull(overview);
            OpeningTrainingSession session = workspace.BuildGuidedStudySession(
                line, overview, "player", OpeningTrainingStrictness.BookFlexible);
            Assert.Equal("e3", session.Positions[2].BetterMove);

            OpeningTrainerSessionController controller = new(workspace, new CapturingCallbacks());
            controller.StartSession(session, "test", recommendationId: null);
            Assert.Equal(OpeningTrainingScore.Correct, controller.EvaluateMove("g1f3").Attempt.Score);
            Assert.Same(session, controller.GuidedSession);
            controller.MoveNext();

            Assert.Equal(OpeningTrainingScore.Playable, controller.EvaluateMove("d2d4").Attempt.Score);
            controller.MoveNext();
            Assert.Equal("Nc3", controller.CurrentPosition?.BetterMove);
            Assert.NotEqual(session.Positions[2].Fen, controller.CurrentPosition?.Fen);

            controller.MovePrevious();
            Assert.Equal(OpeningTrainingScore.Correct, controller.EvaluateMove("c2c4").Attempt.Score);
            controller.MoveNext();
            Assert.Same(session.Positions[2], controller.CurrentPosition);
            Assert.Equal(root.Fen, controller.CurrentPosition?.Fen);
        }
        finally
        {
            temp.Delete(recursive: true);
        }
    }

    private static OpeningTrainingSession CreateSession(params OpeningTrainingPosition[] positions)
    {
        return new OpeningTrainingSession(
            "session-1",
            "player",
            "Player",
            new DateTime(2026, 5, 23, 12, 0, 0, DateTimeKind.Utc),
            [OpeningTrainingMode.LineRecall],
            [OpeningTrainingSourceKind.ExampleGame],
            [],
            [],
            positions);
    }

    private static OpeningTrainingPosition CreatePosition(string positionId, IReadOnlyList<TrainingCoachHint> hints)
    {
        return new OpeningTrainingPosition(
            positionId,
            OpeningTrainingMode.LineRecall,
            OpeningTrainingSourceKind.ExampleGame,
            "B01",
            "Scandinavian Defense",
            StartFen,
            1,
            1,
            PlayerSide.White,
            "Prompt",
            "Instruction",
            100,
            null,
            null,
            "e4",
            "Keep the repertoire connected.",
            [],
            [new OpeningTrainingMoveOption("e4", "e2e4", OpeningTrainingMoveRole.Expected, true, "Book move")],
            [],
            new OpeningTrainingReference("game", PlayerSide.White, "Opponent", null, null, "Example", null, null),
            positionId) with
        {
            CoachHints = hints
        };
    }

    private sealed class CapturingCallbacks : OpeningTrainerSessionController.ISessionFlowCallbacks
    {
        public string PlayerKey => "player";
        public string? LastPositionId { get; private set; }
        public int ReviewCompletionFailures { get; private set; }
        public OpeningTrainingSessionResult? CompletedResult { get; private set; }

        public void OnStepLoaded(OpeningTrainingPosition? position, int stepIndex, OpeningTrainingSession? session)
        {
            LastPositionId = position?.PositionId;
        }

        public void OnStudyNavigationStateChanged()
        {
        }

        public void OnScheduledReviewCompletionFailed() => ReviewCompletionFailures++;

        public void OnSessionCompleted(
            TrainingSessionOutcomeSummary summary,
            OpeningTrainingSession? session,
            OpeningTrainingSessionResult? savedResult,
            string? recommendationId,
            string? startSource,
            int completedSteps,
            int wrongAttempts,
            int hintUseCount,
            int dontKnowCount,
            int timeToFirstMoveSeconds,
            IReadOnlyList<OpeningTrainingAttemptResult> attempts)
        {
            CompletedResult = savedResult;
        }

        public void OnSessionAbandoned(
            OpeningTrainingSession session,
            string? recommendationId,
            string? startSource,
            int completedSteps,
            int timeToFirstMoveSeconds)
        {
        }
    }

    private sealed class EmptyAnalysisStore :
        IImportedGameStore,
        IAnalysisResultStore,
        IStoredMoveAnalysisStore,
        IOpeningTrainingHistoryStore
    {
        public bool FailReviewCompletionOnce { get; init; }
        public List<OpeningTrainingSessionResult> SavedResults { get; } = [];
        public int ReviewSaveCalls { get; private set; }
        public int ReminderCompletionCalls { get; private set; }
        public (string PlayerKey, string ActionId, DateTime CompletedUtc) CompletedReminder { get; private set; }

        public void SaveOpeningTrainingSessionResult(OpeningTrainingSessionResult result) => SavedResults.Add(result);
        public IReadOnlyList<OpeningTrainingSessionResult> ListOpeningTrainingSessionResults(string? playerKey = null, int limit = 200) => SavedResults;
        public void SaveOpeningReviewItems(string playerKey, IReadOnlyList<OpeningReviewItem> items) => ReviewSaveCalls++;

        public void MarkOpeningTrainingScheduledActionCompleted(string playerKey, string actionId, DateTime completedUtc)
        {
            ReminderCompletionCalls++;
            if (FailReviewCompletionOnce && ReminderCompletionCalls == 1)
            {
                throw new InvalidOperationException("Simulated SQLite busy error.");
            }

            CompletedReminder = (playerKey, actionId, completedUtc);
        }

        public void SaveImportedGame(ImportedGame game) { }
        public void SaveImportedGames(IReadOnlyList<ImportedGame> games) { }
        public bool TryLoadImportedGame(string gameFingerprint, out ImportedGame? game) { game = null; return false; }
        public bool DeleteImportedGame(string gameFingerprint) => false;
        public IReadOnlyList<SavedImportedGameSummary> ListImportedGames(string? filterText = null, int limit = 200) => [];
        public IReadOnlyList<GameAnalysisResult> ListResults(string? filterText = null, int limit = 500) => [];
        public bool TryLoadResult(GameAnalysisCacheKey key, out GameAnalysisResult? result) { result = null; return false; }
        public void SaveResult(GameAnalysisCacheKey key, GameAnalysisResult result) { }
        public IReadOnlyList<StoredMoveAnalysis> ListMoveAnalyses(string? filterText = null, int limit = 5000) => [];
    }
}
