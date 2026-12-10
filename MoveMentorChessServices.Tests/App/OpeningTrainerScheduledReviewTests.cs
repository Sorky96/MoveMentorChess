using MoveMentorChess.App.ViewModels;
using MoveMentorChess.Localization;
using MoveMentorChess.Opening;
using MoveMentorChess.Persistence;
using Xunit;

namespace MoveMentorChessServices.Tests.App;

public sealed class OpeningTrainerScheduledReviewTests : IDisposable
{
    private const string Player = "review-player";
    private static readonly DateTime Now = new(2026, 12, 9, 8, 0, 0, DateTimeKind.Utc);
    private readonly DirectoryInfo temp = Directory.CreateTempSubdirectory();
    private readonly SqliteAnalysisStore store;
    private readonly OpeningTrainerWorkspaceService workspace;
    private readonly OpeningLineCatalogItem line;
    private readonly OpeningPositionKey target;

    public OpeningTrainerScheduledReviewTests()
    {
        store = new(Path.Join(temp.FullName, "trainer.db"));
        const string pgn = """
            [Event "Training fixture"]
            [White "White"]
            [Black "Black"]
            [Result "*"]
            [ECO "B22"]
            [Opening "Sicilian Defense"]
            [Variation "Alapin Variation"]

            1. e4 c5 2. c3 Nf6 3. e5 Nd5 *
            """;
        const string unrelatedPgn = """
            [Event "Unrelated book position"]
            [White "White"]
            [Black "Black"]
            [Result "*"]

            1. d4 d5 2. c4 e6 *
            """;
        ImportedGame game = PgnGameParser.Parse(pgn);
        ImportedGame unrelatedGame = PgnGameParser.Parse(unrelatedPgn);
        OpeningGameParser parser = new();
        OpeningTreeBuildResult tree = new OpeningTreeBuilder().Build([
                new OpeningParsedGame(game, parser.Parse(game)) { Metadata = OpeningPgnMetadataParser.Parse(pgn) },
                new OpeningParsedGame(unrelatedGame, parser.Parse(unrelatedGame))
            ]);
        ChessGame board = new();
        OpeningPositionKey start = OpeningPositionKeyBuilder.BuildKey(board.GetFen());
        Guid whiteRoot = Assert.Single(tree.Nodes, node => node.PositionKey == start.Value).Id;
        Assert.True(board.TryApplyUci("e2e4", out _, out _));
        OpeningPositionKey afterE4 = OpeningPositionKeyBuilder.BuildKey(board.GetFen());
        Guid blackRoot = Assert.Single(tree.Nodes, node => node.PositionKey == afterE4.Value).Id;
        // The fixture uses one catalog root per side; equal-frequency tags must not pick a different ply.
        store.SaveOpeningTree(new OpeningTreePostProcessor().Process(tree with
        {
            Tags = tree.Tags.Where(tag => tag.NodeId == whiteRoot || tag.NodeId == blackRoot).ToList(),
            // Keep the unrelated position in the book without changing the catalog's main route.
            Edges = tree.Edges.Where(edge => edge.FromNodeId != whiteRoot || edge.MoveUci == "e2e4").ToList()
        }));
        workspace = new(store, new FixedClock());
        line = Assert.Single(workspace.ListOpeningLines(null, RepertoireSide.White));
        Assert.True(board.TryApplyUci("c7c5", out _, out _));
        target = OpeningPositionKeyBuilder.BuildKey(board.GetFen());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Today_ReviewsTheSavedPositionAndCompletesOnlyTheSelectedAction(bool viaBriefing)
    {
        OpeningTrainingScheduledAction selected = Schedule("selected", target, priority: 10);
        OpeningTrainingScheduledAction other = Schedule("other", target, priority: 1);
        OpeningTrainingScheduledAction anotherPlayer = Schedule("other-player", target) with { PlayerKey = "another-player" };
        store.SaveOpeningTrainingScheduledActions(Player, [selected, other]);
        store.SaveOpeningTrainingScheduledActions(anotherPlayer.PlayerKey, [anotherPlayer]);
        OpeningTrainerWindowViewModel trainer = CreateTrainer();

        Assert.Equal(selected.Id, trainer.TodayRecommendation?.ScheduledAction?.Id);
        StartToday(trainer, viaBriefing);

        Assert.True(trainer.IsStudyPageVisible);
        Assert.Equal(target, OpeningPositionKeyBuilder.BuildKey(trainer.PreviewFen));
        trainer.MoveInput = "c2c3";
        trainer.EvaluateMoveCommand.Execute(null);

        Assert.True(trainer.IsResultsPageVisible);
        Assert.Equal(other.Id, Assert.Single(store.ListDueOpeningTrainingScheduledActions(Player, Now)).Id);
        Assert.Equal(anotherPlayer.Id, Assert.Single(store.ListDueOpeningTrainingScheduledActions(anotherPlayer.PlayerKey, Now)).Id);
        Assert.Contains(selected.Id, Assert.Single(store.ListOpeningTrainingSessionResults(Player)).CompletedNextActionIds!);
    }

    [Theory]
    [InlineData(RepertoireSide.White, "White to move")]
    [InlineData(RepertoireSide.Black, "Black to move")]
    public void Today_UsesTheSavedBranchAndTheBoardsSideToMove(RepertoireSide side, string expectedSide)
    {
        OpeningLineCatalogItem branchLine = Assert.Single(workspace.ListOpeningLines(null, side));
        Assert.True(workspace.TryGetOverview(branchLine, Player, out OpeningTrainerOverview? overview));
        OpeningTrainingBranch branch = Assert.Single(overview!.CommonBranches);
        OpeningTrainingScheduledAction review = Schedule("branch", branch.ResultingPositionKey!.Value)
            with { LineKey = branchLine.LineKey, BranchKey = branch.BranchKey };
        store.SaveOpeningTrainingScheduledActions(Player, [review]);

        OpeningTrainerWindowViewModel trainer = CreateTrainer(side);
        StartToday(trainer, viaBriefing: false);

        Assert.Contains("selected opponent reply", trainer.CurrentPrompt);
        Assert.Equal(expectedSide, trainer.StudySideToMoveText);
        trainer.MoveInput = branch.OpponentMoveUci!;
        trainer.EvaluateMoveCommand.Execute(null);

        Assert.True(trainer.IsResultsPageVisible);
        Assert.Empty(store.ListDueOpeningTrainingScheduledActions(Player, Now));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Today_ReplaysTheExactLaterBranchPrompt(bool viaBriefing)
    {
        Assert.True(workspace.TryGetOverview(line, Player, out OpeningTrainerOverview? overview));
        OpeningTrainingBranch branch = Assert.Single(overview!.CommonBranches);
        OpeningTrainingSession session = workspace.BuildGuidedStudySession(
            line, overview, Player, OpeningTrainingStrictness.BookFlexible, null,
            new OpeningTrainingSessionTarget("practice", TrainingPriorityAction.TrainThisBranch, line.LineKey, branch.BranchKey, null));
        OpeningTrainingPosition first = session.Positions[0];
        OpeningTrainingAttemptResult played = workspace.Evaluate(first, branch.OpponentMoveUci!);
        Assert.Equal(OpeningTrainingScore.Correct, played.Score);
        OpeningTrainingPosition later = workspace.RebuildContinuationAfterAcceptedMove(session, 0, first, played)
            .Positions.Single(position => position.OpeningBranchKey == branch.BranchKey && position.BetterMove == "e5");
        Assert.NotEqual(branch.ResultingPositionKey, later.OpeningPositionKey);
        OpeningTrainingAttemptResult missed = workspace.Evaluate(later, "d2d4");
        Assert.Equal(OpeningTrainingScore.Wrong, missed.Score);
        OpeningTrainingSessionResult source = workspace.SaveSessionResult(
            session with { Positions = [later] }, [missed], OpeningTrainingSessionOutcome.Completed);

        OpeningTrainingScheduledAction review = Schedule("later-branch", later.OpeningPositionKey, priority: 10)
            with { SessionId = source.SessionId, BranchKey = later.OpeningBranchKey };
        store.SaveOpeningTrainingScheduledActions(Player, [review, review with { Id = "other", Priority = 1 }]);
        OpeningTrainerWindowViewModel trainer = CreateTrainer();

        Assert.Equal(review.Id, trainer.TodayRecommendation?.ScheduledAction?.Id);
        StartToday(trainer, viaBriefing);

        Assert.True(trainer.IsStudyPageVisible);
        Assert.Equal(later.OpeningPositionKey, OpeningPositionKeyBuilder.BuildKey(trainer.PreviewFen));
        Assert.Equal("White to move", trainer.StudySideToMoveText);
        trainer.MoveInput = "e4e5";
        trainer.EvaluateMoveCommand.Execute(null);

        Assert.True(trainer.IsResultsPageVisible);
        Assert.Equal("other", Assert.Single(store.ListDueOpeningTrainingScheduledActions(Player, Now)).Id);
        OpeningTrainingSessionResult completed = Assert.Single(
            store.ListOpeningTrainingSessionResults(Player), result => result.SessionId != source.SessionId);
        Assert.Contains(review.Id, completed.CompletedNextActionIds!);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SavedPositionWithoutBranch_CanBeRebuiltOffTheMainLineOnlyWithMatchingHistory(bool matchingHistory)
    {
        Assert.True(workspace.TryGetOverview(line, Player, out OpeningTrainerOverview? overview));
        ChessGame board = new();
        board.ApplyPgn("1. e4 c5 2. c3 Nf6");
        OpeningPositionKey savedPosition = OpeningPositionKeyBuilder.BuildKey(board.GetFen());
        Assert.Contains(overview!.MainLine, move => move.FromPositionKey == savedPosition);
        OpeningTrainerOverview changed = overview with
        {
            MainLine = overview.MainLine.TakeWhile(move => move.FromPositionKey != savedPosition).ToList()
        };

        OpeningTrainingScheduledAction action = Schedule("position-only", savedPosition);
        store.SaveOpeningTrainingSessionResult(new OpeningTrainingSessionResult
        {
            SessionId = action.SessionId,
            PlayerKey = Player,
            CompletedUtc = Now.AddDays(-1),
            Attempts = [new OpeningTrainingRecordedAttempt
            {
                OpeningLineKey = line.LineKey,
                PositionKey = matchingHistory ? savedPosition : target
            }]
        });

        OpeningTrainingSession? result = workspace.BuildScheduledReviewSession(
            line, changed, Player, OpeningTrainingStrictness.BookFlexible, action);
        if (!matchingHistory)
        {
            Assert.Null(result);
            return;
        }

        OpeningTrainingPosition prompt = Assert.Single(Assert.IsType<OpeningTrainingSession>(result).Positions);
        Assert.Equal(savedPosition, OpeningPositionKeyBuilder.BuildKey(prompt.Fen));
        Assert.Equal(line.LineKey, prompt.OpeningLineKey);
        Assert.Null(prompt.OpeningBranchKey);
        Assert.Equal(PlayerSide.White, prompt.SideToMove);
        Assert.Equal(OpeningTrainingScore.Correct, workspace.Evaluate(prompt, "e4e5").Score);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Today_RequiresTheExactBranchPositionInThePlayersOwnSession(bool foreignSession)
    {
        Assert.True(workspace.TryGetOverview(line, Player, out OpeningTrainerOverview? overview));
        OpeningTrainingBranch branch = Assert.Single(overview!.CommonBranches);
        ChessGame board = new();
        board.ApplyPgn("1. d4 d5");
        OpeningPositionKey unrelated = OpeningPositionKeyBuilder.BuildKey(board.GetFen());
        Assert.NotEmpty(new OpeningTheoryQueryService(store).GetTopMovesForPositionKey(unrelated.Value));

        OpeningTrainingRecordedAttempt attempt = new()
        {
            OpeningLineKey = line.LineKey,
            PositionKey = unrelated,
            BranchKey = foreignSession ? branch.BranchKey : null,
            RecordedUtc = Now.AddDays(-1)
        };
        OpeningTrainingSessionResult source = new()
        {
            SessionId = "legacy-source",
            PlayerKey = foreignSession ? "another-player" : Player,
            CompletedUtc = Now.AddDays(-1),
            Attempts = [attempt],
            ReviewItems = [new OpeningReviewItem(branch.BranchKey, target, null, Now, 2, 0, 1, 1, OpeningLineKey: line.LineKey)]
        };
        store.SaveOpeningTrainingSessionResult(source);
        OpeningTrainingScheduledAction review = Schedule("legacy-mixed", unrelated)
            with { SessionId = source.SessionId, BranchKey = branch.BranchKey };
        store.SaveOpeningTrainingScheduledActions(Player, [review]);

        OpeningTrainerWindowViewModel trainer = CreateTrainer();
        StartToday(trainer, viaBriefing: false);

        Assert.False(trainer.IsStudyPageVisible);
        Assert.True(trainer.HasScheduledReviewMessage);
        Assert.Equal(review.Id, Assert.Single(store.ListDueOpeningTrainingScheduledActions(Player, Now)).Id);
    }

    [Theory]
    [InlineData("missing-position")]
    [InlineData("missing-branch")]
    [InlineData("no-answer")]
    public void Today_LeavesAnUnreconstructableBranchPromptPending(string reason)
    {
        Assert.True(workspace.TryGetOverview(line, Player, out OpeningTrainerOverview? overview));
        OpeningTrainingBranch branch = Assert.Single(overview!.CommonBranches);
        ChessGame board = new();
        board.ApplyPgn("1. e4 c5 2. c3 Nf6 3. e5 Nd5");
        OpeningPositionKey key = reason switch
        {
            "missing-position" => new OpeningPositionKey("missing"),
            "no-answer" => OpeningPositionKeyBuilder.BuildKey(board.GetFen()),
            _ => target
        };
        OpeningTrainingScheduledAction review = Schedule(reason, key) with
        {
            BranchKey = reason == "missing-branch" ? new OpeningBranchKey("missing") : branch.BranchKey
        };
        store.SaveOpeningTrainingSessionResult(new OpeningTrainingSessionResult
        {
            SessionId = review.SessionId,
            PlayerKey = Player,
            CompletedUtc = Now.AddDays(-1),
            Attempts = [new OpeningTrainingRecordedAttempt
            {
                OpeningLineKey = review.LineKey,
                BranchKey = review.BranchKey,
                PositionKey = review.PositionKey
            }]
        });
        store.SaveOpeningTrainingScheduledActions(Player, [review]);
        OpeningTrainerWindowViewModel trainer = CreateTrainer();

        StartToday(trainer, viaBriefing: false);

        Assert.False(trainer.IsStudyPageVisible);
        Assert.True(trainer.HasScheduledReviewMessage);
        Assert.Equal(review.Id, Assert.Single(store.ListDueOpeningTrainingScheduledActions(Player, Now)).Id);
        Assert.Equal(review.SessionId, Assert.Single(store.ListOpeningTrainingSessionResults(Player)).SessionId);
    }

    [Fact]
    public void ReviewRetryStaysAvailableAfterLeavingAndStartingDifferentStudy()
    {
        store.SaveOpeningTrainingScheduledActions(Player, [Schedule("retry", target)]);
        OpeningTrainerWindowViewModel trainer = CreateTrainerWithPendingCompletion();
        trainer.GoToSelectionCommand.Execute(null);
        Assert.True(trainer.IsSelectionPageVisible);
        Assert.True(trainer.CanRetryScheduledReviewCompletion);
        trainer.StartGuidedStudyCommand.Execute(null);
        Assert.True(trainer.IsStudyPageVisible);
        Assert.True(trainer.HasScheduledReviewMessage);
        OpeningPositionKey current = OpeningPositionKeyBuilder.BuildKey(trainer.PreviewFen);
        Assert.NotEqual(target, current);

        trainer.RetryScheduledReviewCompletionCommand.Execute(null);

        Assert.True(trainer.IsStudyPageVisible);
        Assert.Equal(current, OpeningPositionKeyBuilder.BuildKey(trainer.PreviewFen));
        Assert.False(trainer.CanRetryScheduledReviewCompletion);
        Assert.False(trainer.HasScheduledReviewMessage);
        Assert.Empty(store.ListDueOpeningTrainingScheduledActions(Player, Now));
        Assert.Single(store.ListOpeningTrainingSessionResults(Player));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ReviewRetry_ClosesOnlyTheMatchingBriefingAfterTheWriteSucceeds(bool useRetryButton)
    {
        store.SaveOpeningTrainingScheduledActions(Player, [Schedule("retry", target)]);
        OpeningTrainerWindowViewModel trainer = CreateTrainerWithPendingCompletion(completionFailures: 2);
        trainer.GoToSelectionCommand.Execute(null);
        trainer.StartRecommendedStudyCommand.Execute(null);
        Assert.True(trainer.IsOverviewPageVisible);

        var retry = useRetryButton ? trainer.RetryScheduledReviewCompletionCommand : trainer.StartGuidedStudyCommand;
        retry.Execute(null);
        Assert.True(trainer.IsOverviewPageVisible);
        Assert.True(trainer.CanRetryScheduledReviewCompletion);
        Assert.Equal("retry", Assert.Single(store.ListDueOpeningTrainingScheduledActions(Player, Now)).Id);

        retry.Execute(null);
        Assert.True(trainer.IsSelectionPageVisible);
        Assert.False(trainer.CanRetryScheduledReviewCompletion);
        Assert.Empty(store.ListDueOpeningTrainingScheduledActions(Player, Now));
        Assert.Single(store.ListOpeningTrainingSessionResults(Player));

        trainer.StartGuidedStudyCommand.Execute(null);
        Assert.NotEqual(target, OpeningPositionKeyBuilder.BuildKey(trainer.PreviewFen));
        Assert.Single(store.ListOpeningTrainingSessionResults(Player));
    }

    [Fact]
    public void ReviewRetry_DoesNotCloseAnotherPlayersBriefing()
    {
        const string otherPlayer = "another-player";
        store.SaveOpeningTrainingScheduledActions(Player, [Schedule("retry", target)]);
        store.SaveOpeningTrainingScheduledActions(otherPlayer, [Schedule("other-review", target) with { PlayerKey = otherPlayer }]);
        OpeningTrainerWindowViewModel trainer = CreateTrainerWithPendingCompletion();
        trainer.GoToSelectionCommand.Execute(null);
        trainer.AdvancedPlayerKey = otherPlayer;
        trainer.StartRecommendedStudyCommand.Execute(null);
        Assert.True(trainer.IsOverviewPageVisible);

        trainer.RetryScheduledReviewCompletionCommand.Execute(null);

        Assert.True(trainer.IsOverviewPageVisible);
        Assert.False(trainer.CanRetryScheduledReviewCompletion);
        Assert.Empty(store.ListDueOpeningTrainingScheduledActions(Player, Now));
        Assert.Equal("other-review", Assert.Single(store.ListDueOpeningTrainingScheduledActions(otherPlayer, Now)).Id);
        trainer.StartGuidedStudyCommand.Execute(null);
        Assert.True(trainer.IsStudyPageVisible);
        Assert.Equal(target, OpeningPositionKeyBuilder.BuildKey(trainer.PreviewFen));
    }

    [Fact]
    public void UnavailableReviewMessage_StaysVisibleWithAnEarlierPendingCompletion()
    {
        const string otherPlayer = "another-player";
        store.SaveOpeningTrainingScheduledActions(Player, [Schedule("retry", target)]);
        store.SaveOpeningTrainingScheduledActions(otherPlayer,
            [Schedule("unavailable", new OpeningPositionKey("missing")) with { PlayerKey = otherPlayer }]);
        OpeningTrainerWindowViewModel trainer = CreateTrainerWithPendingCompletion();
        trainer.GoToSelectionCommand.Execute(null);
        trainer.AdvancedPlayerKey = otherPlayer;
        StartToday(trainer, viaBriefing: false);

        string unavailable = Localizer.Text(LocalizedStrings.OpeningTrainerReviewPositionUnavailable);
        Assert.Equal(unavailable, trainer.ScheduledReviewMessage);
        Assert.True(trainer.RetryScheduledReviewCompletionCommand.CanExecute(null));

        trainer.RetryScheduledReviewCompletionCommand.Execute(null);

        Assert.Equal(unavailable, trainer.ScheduledReviewMessage);
        Assert.False(trainer.CanRetryScheduledReviewCompletion);
        Assert.Empty(store.ListDueOpeningTrainingScheduledActions(Player, Now));
        Assert.Equal("unavailable", Assert.Single(store.ListDueOpeningTrainingScheduledActions(otherPlayer, Now)).Id);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RestartStudy_RetainsTheScheduledTargetAndReminder(bool viaBriefing)
    {
        store.SaveOpeningTrainingScheduledActions(Player, [Schedule("restart", target)]);
        OpeningTrainerWindowViewModel trainer = CreateTrainer();
        StartToday(trainer, viaBriefing);
        trainer.MoveInput = "e2e4";
        trainer.EvaluateMoveCommand.Execute(null);

        trainer.RestartStudyCommand.Execute(null);

        Assert.True(trainer.IsStudyPageVisible);
        Assert.Equal(target, OpeningPositionKeyBuilder.BuildKey(trainer.PreviewFen));
        trainer.MoveInput = "c2c3";
        trainer.EvaluateMoveCommand.Execute(null);

        Assert.True(trainer.IsResultsPageVisible);
        Assert.Empty(store.ListDueOpeningTrainingScheduledActions(Player, Now));
        OpeningTrainingSessionResult completed = Assert.Single(store.ListOpeningTrainingSessionResults(Player));
        Assert.Equal(0, completed.WrongCount);
        Assert.Contains("restart", completed.CompletedNextActionIds!);
    }

    [Theory]
    [InlineData("skip")]
    [InlineData("wrong")]
    [InlineData("leave")]
    public void Today_KeepsTheReminderPendingWithoutASuccessfulAnswer(string action)
    {
        store.SaveOpeningTrainingScheduledActions(Player, [Schedule("pending", target)]);
        OpeningTrainerWindowViewModel trainer = CreateTrainer();
        StartToday(trainer, viaBriefing: false);

        if (action == "wrong")
        {
            trainer.MoveInput = "e2e4";
            trainer.EvaluateMoveCommand.Execute(null);
        }

        if (action == "leave")
        {
            trainer.GoToSelectionCommand.Execute(null);
        }
        else
        {
            trainer.NextStepCommand.Execute(null);
        }

        Assert.Equal("pending", Assert.Single(store.ListDueOpeningTrainingScheduledActions(Player, Now)).Id);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Today_PrioritizesALaunchableReviewWithoutClosingAnUnavailableOne(bool viaBriefing)
    {
        store.SaveOpeningTrainingScheduledActions(Player,
        [
            Schedule("unavailable", new OpeningPositionKey("missing"), priority: 10),
            Schedule("valid", target, priority: 1)
        ]);
        OpeningTrainerWindowViewModel trainer = CreateTrainer();

        Assert.Equal("valid", trainer.TodayRecommendation?.ScheduledAction?.Id);
        StartToday(trainer, viaBriefing);
        Assert.True(trainer.IsStudyPageVisible);
        Assert.Equal(target, OpeningPositionKeyBuilder.BuildKey(trainer.PreviewFen));

        trainer.MoveInput = "c2c3";
        trainer.EvaluateMoveCommand.Execute(null);

        Assert.Equal("unavailable", Assert.Single(store.ListDueOpeningTrainingScheduledActions(Player, Now)).Id);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Today_LaunchesARareReviewBeyondTheCatalogAndDueQueueLimits(bool viaBriefing)
    {
        OpeningLineCatalogItem blackLine = Assert.Single(workspace.ListOpeningLines(null, RepertoireSide.Black));
        OpeningTreeBuildResult tree = store.LoadOpeningTree();
        Guid rootId = Assert.Single(tree.Nodes, node => node.PositionKey == line.RootPositionKey.Value).Id;
        OpeningNodeTag tag = Assert.Single(tree.Tags, item => item.NodeId == rootId);
        OpeningNodeTag[] popularTags = Enumerable.Range(0, 130)
            .Select(index => new OpeningNodeTag
            {
                Id = Guid.NewGuid(),
                NodeId = tag.NodeId,
                Eco = tag.Eco,
                OpeningName = tag.OpeningName,
                VariationName = FormattableString.Invariant($"000 Variation {index:000}"),
                SourceKind = tag.SourceKind
            }).ToArray();
        store.ReplaceOpeningTree(tree with { Tags = [.. tree.Tags, .. popularTags] });

        OpeningTrainingScheduledAction[] crowdedQueue = Enumerable.Range(0, 52)
            .Select(index => Schedule(FormattableString.Invariant($"earlier-{index:000}"), target, priority: 10) with
            {
                LineKey = index % 2 == 0 ? blackLine.LineKey : new OpeningLineKey("missing|opening|line|White|missing")
            }).ToArray();
        OpeningTrainingScheduledAction wanted = Schedule("rare-review", target, priority: 1);
        store.SaveOpeningTrainingScheduledActions(Player, [.. crowdedQueue, wanted]);

        Assert.DoesNotContain(workspace.ListOpeningLines(null, RepertoireSide.White, 120), item => item.LineKey == line.LineKey);
        Assert.DoesNotContain(store.ListDueOpeningTrainingScheduledActions(Player, Now), action => action.Id == wanted.Id);
        ObservedTrainingHistory history = new(store);
        OpeningTrainerWorkspaceService observedWorkspace = new(store, store, store, store, history, null, new FixedClock());
        OpeningTrainerSelectionViewModel selection = new(observedWorkspace) { AdvancedPlayerKey = Player, SelectedSide = RepertoireSide.White };
        selection.RefreshTodayRecommendation();

        Assert.Equal(wanted.Id, selection.TodayRecommendation?.ScheduledAction?.Id);
        Assert.Equal(line.Eco, selection.TodayPlanItems[^1].Eco);
        Assert.Equal(1, history.ReviewListReads);
        Assert.Equal(1, history.SessionListReads);
        Assert.Collection(history.DuePageOffsets, first => Assert.Equal(0, first), second => Assert.Equal(50, second));

        OpeningTrainerWindowViewModel trainer = CreateTrainer();
        Assert.Equal(wanted.Id, trainer.TodayRecommendation?.ScheduledAction?.Id);
        StartToday(trainer, viaBriefing);
        Assert.True(trainer.IsStudyPageVisible);
        Assert.Equal(target, OpeningPositionKeyBuilder.BuildKey(trainer.PreviewFen));

        trainer.MoveInput = "c2c3";
        trainer.EvaluateMoveCommand.Execute(null);

        Assert.Contains(wanted.Id, Assert.Single(store.ListOpeningTrainingSessionResults(Player)).CompletedNextActionIds!);
        Assert.Equal(crowdedQueue.Select(action => action.Id),
            store.ListDueOpeningTrainingScheduledActions(Player, Now, limit: 100).Select(action => action.Id));
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void Today_ReadsHistoryOnceAcrossCandidateLines(bool usePlan, bool sourceOutsideRecentHistory)
    {
        OpeningLineCatalogItem blackLine = Assert.Single(workspace.ListOpeningLines(null, RepertoireSide.Black));
        OpeningPositionKey missing = new("missing");
        OpeningTrainingScheduledAction unavailable = Schedule("unavailable", missing, priority: 10)
            with { LineKey = blackLine.LineKey };
        OpeningTrainingScheduledAction valid = Schedule("valid", target);
        store.SaveOpeningTrainingScheduledActions(Player, [unavailable, valid]);
        store.SaveOpeningTrainingSessionResult(new OpeningTrainingSessionResult
        {
            SessionId = unavailable.SessionId,
            PlayerKey = Player,
            CompletedUtc = Now.AddDays(-1),
            Attempts = [new OpeningTrainingRecordedAttempt { OpeningLineKey = blackLine.LineKey, PositionKey = missing }]
        });
        ObservedTrainingHistory history = new(store, omitRecentSession: sourceOutsideRecentHistory ? unavailable.SessionId : null);
        OpeningTrainerWorkspaceService observedWorkspace = new(store, store, store, store, history, null, new FixedClock());

        if (usePlan)
        {
            PlayerOpeningPlan plan = observedWorkspace.GetPlayerOpeningPlan(Player, RepertoireSide.Both);
            Assert.NotEmpty(plan.Today);
        }
        else
        {
            Assert.Equal(valid.Id, observedWorkspace.GetRecommendationForToday(Player, RepertoireSide.Both)?.ScheduledAction?.Id);
        }

        Assert.Equal(1, history.ReviewListReads);
        Assert.Equal(1, history.SessionListReads);
        Assert.Equal(sourceOutsideRecentHistory ? 1 : 0, history.SessionPointReads);
        Assert.Equal(2, store.ListDueOpeningTrainingScheduledActions(Player, Now).Count);
    }

    [Fact]
    public void Today_DoesNotReplaceAnUnavailableTargetWithTheMainLine()
    {
        store.SaveOpeningTrainingScheduledActions(Player, [Schedule("unavailable", new OpeningPositionKey("missing"))]);
        OpeningTrainerWindowViewModel trainer = CreateTrainer();
        StartToday(trainer, viaBriefing: false);

        Assert.False(trainer.IsStudyPageVisible);
        Assert.True(trainer.HasScheduledReviewMessage);
        Assert.Equal("unavailable", Assert.Single(store.ListDueOpeningTrainingScheduledActions(Player, Now)).Id);
        Assert.Empty(store.ListOpeningTrainingSessionResults(Player));
    }

    private OpeningTrainerWindowViewModel CreateTrainer(RepertoireSide side = RepertoireSide.White)
        => new(workspace) { AdvancedPlayerKey = Player, SelectedSide = side };

    private OpeningTrainerWindowViewModel CreateTrainerWithPendingCompletion(int completionFailures = 1)
    {
        OpeningTrainerWorkspaceService failingWorkspace = new(
            store, store, store, store, new ObservedTrainingHistory(store, completionFailures), null, new FixedClock());
        OpeningTrainerWindowViewModel trainer = new(failingWorkspace) { AdvancedPlayerKey = Player, SelectedSide = RepertoireSide.White };
        StartToday(trainer, viaBriefing: false);
        trainer.MoveInput = "c2c3";
        trainer.EvaluateMoveCommand.Execute(null);
        Assert.True(trainer.HasScheduledReviewMessage);
        Assert.True(trainer.RetryScheduledReviewCompletionCommand.CanExecute(null));
        Assert.Single(store.ListOpeningTrainingSessionResults(Player));
        return trainer;
    }

    private static void StartToday(OpeningTrainerWindowViewModel trainer, bool viaBriefing)
    {
        if (viaBriefing)
        {
            trainer.StartRecommendedStudyCommand.Execute(null);
            Assert.True(trainer.IsOverviewPageVisible);
            trainer.StartGuidedStudyCommand.Execute(null);
        }
        else
        {
            trainer.StartRecommendedPracticeNowCommand.Execute(null);
        }
    }

    private OpeningTrainingScheduledAction Schedule(string id, OpeningPositionKey position, int priority = 5)
        => new(id, Player, $"past:{id}", TrainingNextActionKind.ReturnTomorrow, line.LineKey, null, position,
            Now.AddDays(-1), Now.AddMinutes(-1), OpeningTrainingScheduledActionStatus.Pending, Priority: priority);

    public void Dispose() => temp.Delete(recursive: true);

    private sealed class ObservedTrainingHistory(
        SqliteAnalysisStore store,
        int failuresRemaining = 0,
        string? omitRecentSession = null) : IOpeningTrainingHistoryStore
    {
        public int ReviewListReads { get; private set; }
        public int SessionListReads { get; private set; }
        public int SessionPointReads { get; private set; }
        public List<int> DuePageOffsets { get; } = [];

        public void SaveOpeningTrainingSessionResult(OpeningTrainingSessionResult result)
            => store.SaveOpeningTrainingSessionResult(result);

        public IReadOnlyList<OpeningReviewItem> ListOpeningReviewItems(string? playerKey = null, int limit = 1000)
        {
            ReviewListReads++;
            return store.ListOpeningReviewItems(playerKey, limit);
        }

        public IReadOnlyList<OpeningTrainingSessionResult> ListOpeningTrainingSessionResults(string? playerKey = null, int limit = 200)
        {
            SessionListReads++;
            return store.ListOpeningTrainingSessionResults(playerKey, limit)
                .Where(result => result.SessionId != omitRecentSession)
                .ToList();
        }

        public OpeningTrainingSessionResult? FindOpeningTrainingSessionResult(string playerKey, string sessionId)
        {
            SessionPointReads++;
            return store.FindOpeningTrainingSessionResult(playerKey, sessionId);
        }

        public IReadOnlyList<OpeningTrainingScheduledAction> ListDueOpeningTrainingScheduledActions(string? playerKey, DateTime nowUtc, int limit = 50)
            => store.ListDueOpeningTrainingScheduledActions(playerKey, nowUtc, limit);

        public IReadOnlyList<OpeningTrainingScheduledAction> ListDueOpeningTrainingScheduledActionsPage(
            string? playerKey, DateTime nowUtc, int limit, int offset)
        {
            DuePageOffsets.Add(offset);
            return store.ListDueOpeningTrainingScheduledActionsPage(playerKey, nowUtc, limit, offset);
        }

        public void MarkOpeningTrainingScheduledActionCompleted(string playerKey, string actionId, DateTime completedUtc)
        {
            if (failuresRemaining > 0)
            {
                failuresRemaining--;
                throw new InvalidOperationException("Simulated SQLite busy error.");
            }

            store.MarkOpeningTrainingScheduledActionCompleted(playerKey, actionId, completedUtc);
        }
    }

    private sealed class FixedClock : IClock
    {
        public DateTime UtcNow => Now;
    }
}
