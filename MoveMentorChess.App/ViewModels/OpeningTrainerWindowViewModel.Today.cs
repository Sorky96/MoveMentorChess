using MoveMentorChess.Localization;

namespace MoveMentorChess.App.ViewModels;

public sealed partial class OpeningTrainerWindowViewModel
{
    private TrainingRecommendationCard? briefingRecommendation;
    private string? scheduledReviewMessage;

    public string? ScheduledReviewMessage
    {
        get => scheduledReviewMessage;
        private set
        {
            if (SetProperty(ref scheduledReviewMessage, value))
            {
                OnPropertyChanged(nameof(HasScheduledReviewMessage));
                OnPropertyChanged(nameof(CanRetryScheduledReviewCompletion));
            }
        }
    }

    public bool HasScheduledReviewMessage => !string.IsNullOrEmpty(ScheduledReviewMessage);

    public bool CanRetryScheduledReviewCompletion
        => HasScheduledReviewMessage && sessionController.IsScheduledReviewCompletionPending;

    private void StartRecommendedStudy()
    {
        TrainingRecommendationCard? recommendation = PrepareTodayRecommendationForStudy();
        if (recommendation is null)
        {
            return;
        }

        briefingRecommendation = recommendation;
        SetPage(OverviewPageIndex);
    }

    private void StartRecommendedPracticeNow()
    {
        TrainingRecommendationCard? recommendation = PrepareTodayRecommendationForStudy();
        if (recommendation is not null)
        {
            briefingRecommendation = null;
            StartTodayStudy(recommendation);
        }
    }

    private TrainingRecommendationCard? PrepareTodayRecommendationForStudy()
    {
        TrainingRecommendationCard? recommendation = TodayRecommendation;
        if (recommendation is null)
        {
            return null;
        }

        ScheduledReviewMessage = null;
        SelectedOpening = recommendation.OpeningLine;
        if (overview is null && recommendation.ScheduledAction is not null)
        {
            ShowUnavailableScheduledReview();
            return null;
        }

        workspaceService.TrackTelemetry(
            OpeningTrainingTelemetryEvents.OpeningDailyLessonStarted,
            PlayerKey,
            SelectedOpening,
            recommendationId: recommendation.OpeningLine.LineKey.Value,
            properties: BuildRecommendationTelemetryProperties(recommendation));
        return recommendation;
    }

    private void StartTodayStudy(TrainingRecommendationCard recommendation)
        => StartGuidedStudy(null, "today_recommendation", recommendation.OpeningLine.LineKey.Value,
            null, recommendation.ScheduledAction);

    private void RestartStudy()
    {
        if (IsStudyPageVisible && sessionController.CurrentScheduledReview is { } review)
        {
            if (sessionController.IsScheduledReviewCompletionPending)
            {
                sessionController.MoveNext();
                return;
            }

            StartGuidedStudy(null, "today_recommendation", sessionController.CurrentRecommendationId, null, review);
            return;
        }

        StartGuidedStudy();
    }

    private void ShowUnavailableScheduledReview()
    {
        ScheduledReviewMessage = Localizer.Text(LocalizedStrings.OpeningTrainerReviewPositionUnavailable);
    }
}
