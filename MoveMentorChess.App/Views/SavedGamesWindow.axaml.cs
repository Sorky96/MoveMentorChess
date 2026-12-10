using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using MoveMentorChess.App.ViewModels;
using MoveMentorChess.Localization;
using MoveMentorChess.Persistence;

namespace MoveMentorChess.App.Views;

public partial class SavedGamesWindow : Window
{
    private readonly ISavedLibraryDataService dataService;
    private List<SavedGameItemViewModel> items = [];
    private SavedGamesSortColumn sortColumn = SavedGamesSortColumn.Player;
    private bool sortAscending = true;

    public SavedGamesWindow()
        : this(new DefaultSavedLibraryDataService(() => null))
    {
    }

    public SavedGamesWindow(IAnalysisStore analysisStore)
        : this(new StoreBackedSavedLibraryDataService(analysisStore))
    {
    }

    internal SavedGamesWindow(ISavedLibraryDataService dataService)
    {
        this.dataService = dataService ?? throw new ArgumentNullException(nameof(dataService));
        InitializeComponent();
        RefreshList();
    }

    public ImportedGame? SelectedGame { get; private set; }

    internal event EventHandler<string>? GameDeleted;

    private void FilterTextBox_OnTextChanged(object? sender, TextChangedEventArgs e)
    {
        RefreshList();
    }

    private void ColumnFilterTextBox_OnTextChanged(object? sender, TextChangedEventArgs e)
    {
        RefreshList();
    }

    private void GamesListBox_OnSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        DeleteGameButton.IsEnabled = GamesListBox.SelectedItem is SavedGameItemViewModel;
    }

    private void GamesListBox_OnDoubleTapped(object? sender, TappedEventArgs e)
    {
        LoadSelectedGame();
    }

    private void SortPlayerButton_Click(object? sender, RoutedEventArgs e)
    {
        ToggleSort(SavedGamesSortColumn.Player);
    }

    private void SortDateButton_Click(object? sender, RoutedEventArgs e)
    {
        ToggleSort(SavedGamesSortColumn.Date);
    }

    private void LoadSelectedButton_Click(object? sender, RoutedEventArgs e)
    {
        LoadSelectedGame();
    }

    private async void DeleteSelectedButton_Click(object? sender, RoutedEventArgs e)
    {
        if (GamesListBox.SelectedItem is not SavedGameItemViewModel item)
        {
            return;
        }

        string fingerprint = item.Summary.GameFingerprint;
        DeleteErrorText.IsVisible = false;
        DeleteGameButton.IsEnabled = false;
        bool deleted;
        try
        {
            deleted = await DeleteConfirmedGameAsync(dataService, fingerprint, () => ConfirmGameDeletionAsync(item.Summary));
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or UnauthorizedAccessException)
        {
            PersistenceDiagnostics.Logger.WriteWarning(nameof(SavedGamesWindow), "Failed to delete the saved game.", ex);
            DeleteErrorText.IsVisible = true;
            return;
        }
        finally
        {
            DeleteGameButton.IsEnabled = GamesListBox.SelectedItem is SavedGameItemViewModel;
        }

        if (deleted)
        {
            GameDeleted?.Invoke(this, fingerprint);
            RefreshList();
        }
    }

    internal static async Task<bool> DeleteConfirmedGameAsync(
        ISavedLibraryDataService dataService, string fingerprint, Func<Task<bool?>> confirm)
        => await confirm() == true && dataService.DeleteGameAndCachedAnalysis(fingerprint);

    private Task<bool?> ConfirmGameDeletionAsync(SavedImportedGameSummary game)
    {
        string white = string.IsNullOrWhiteSpace(game.WhitePlayer) ? Localizer.Text(LocalizedStrings.CommonWhite) : game.WhitePlayer;
        string black = string.IsNullOrWhiteSpace(game.BlackPlayer) ? Localizer.Text(LocalizedStrings.CommonBlack) : game.BlackPlayer;
        string date = string.IsNullOrWhiteSpace(game.DateText) ? Localizer.Text(LocalizedStrings.CommonUnknown) : game.DateText;
        string title = Localizer.Text(LocalizedStrings.SavedGamesDeleteGameTitle);
        Button cancel = new() { Content = Localizer.Text(LocalizedStrings.SettingsCancel), IsCancel = true };
        Button delete = new() { Content = title };
        Window dialog = new()
        {
            Title = title,
            Width = 480,
            SizeToContent = SizeToContent.Height,
            CanResize = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Content = new StackPanel
            {
                Margin = new Thickness(20),
                Spacing = 16,
                Children =
                {
                    new TextBlock
                    {
                        Text = Localizer.Format(LocalizedStrings.SavedGamesDeleteGameWarning, white, black, date),
                        TextWrapping = TextWrapping.Wrap
                    },
                    new StackPanel
                    {
                        Orientation = Orientation.Horizontal,
                        HorizontalAlignment = HorizontalAlignment.Right,
                        Spacing = 8,
                        Children = { cancel, delete }
                    }
                }
            }
        };
        cancel.Click += (_, _) => dialog.Close(false);
        delete.Click += (_, _) => dialog.Close(true);
        dialog.Opened += (_, _) => cancel.Focus();
        return dialog.ShowDialog<bool?>(this);
    }

    private void CancelButton_Click(object? sender, RoutedEventArgs e)
    {
        Close(false);
    }

    private void RefreshList()
    {
        IEnumerable<SavedGameItemViewModel> query = dataService.ListImportedGames(null)
            .Select(summary => new SavedGameItemViewModel(summary));

        string filter = FilterTextBox.Text?.Trim() ?? string.Empty;
        string playerFilter = PlayerFilterTextBox.Text?.Trim() ?? string.Empty;
        string dateFilter = DateFilterTextBox.Text?.Trim() ?? string.Empty;

        if (!string.IsNullOrWhiteSpace(filter))
        {
            query = query.Where(item =>
                item.Player.Contains(filter, StringComparison.OrdinalIgnoreCase)
                || item.Date.Contains(filter, StringComparison.OrdinalIgnoreCase)
                || item.DisplayTitle.Contains(filter, StringComparison.OrdinalIgnoreCase));
        }

        if (!string.IsNullOrWhiteSpace(playerFilter))
        {
            query = query.Where(item => item.Player.Contains(playerFilter, StringComparison.OrdinalIgnoreCase));
        }

        if (!string.IsNullOrWhiteSpace(dateFilter))
        {
            query = query.Where(item => item.Date.Contains(dateFilter, StringComparison.OrdinalIgnoreCase));
        }

        query = sortColumn switch
        {
            SavedGamesSortColumn.Player => sortAscending
                ? query.OrderBy(item => item.Player, StringComparer.OrdinalIgnoreCase)
                : query.OrderByDescending(item => item.Player, StringComparer.OrdinalIgnoreCase),
            SavedGamesSortColumn.Date => sortAscending
                ? query.OrderBy(item => item.Date, StringComparer.OrdinalIgnoreCase)
                : query.OrderByDescending(item => item.Date, StringComparer.OrdinalIgnoreCase),
            _ => query
        };

        items = query.ToList();
        GamesListBox.ItemsSource = items;
        GamesListBox.SelectedIndex = -1;
        DeleteGameButton.IsEnabled = false;
    }

    private void ToggleSort(SavedGamesSortColumn column)
    {
        if (sortColumn == column)
        {
            sortAscending = !sortAscending;
        }
        else
        {
            sortColumn = column;
            sortAscending = true;
        }

        RefreshList();
    }

    private void LoadSelectedGame()
    {
        if (GamesListBox.SelectedItem is not SavedGameItemViewModel item)
        {
            return;
        }

        if (!dataService.TryLoadImportedGame(item.Summary.GameFingerprint, out ImportedGame? game) || game is null)
        {
            return;
        }

        SelectedGame = game;
        Close(true);
    }

    private enum SavedGamesSortColumn
    {
        Player,
        Date
    }
}
