using System.Diagnostics;
using MoveMentorChess.Analysis;
using MoveMentorChess.Opening;
using MoveMentorChess.Persistence;

namespace MoveMentorChess.App.ViewModels;

internal sealed class DefaultMainWindowAnalysisDataService : IMainWindowAnalysisDataService
{
    private readonly Func<IAnalysisStore?> analysisStoreProvider;
    private readonly IAnalysisResultCache analysisResultCache;

    public DefaultMainWindowAnalysisDataService(Func<IAnalysisStore?> analysisStoreProvider)
        : this(analysisStoreProvider, GameAnalysisResultCacheAdapter.Instance)
    {
    }

    internal DefaultMainWindowAnalysisDataService(
        Func<IAnalysisStore?> analysisStoreProvider,
        IAnalysisResultCache analysisResultCache)
    {
        this.analysisStoreProvider = analysisStoreProvider ?? throw new ArgumentNullException(nameof(analysisStoreProvider));
        this.analysisResultCache = analysisResultCache ?? throw new ArgumentNullException(nameof(analysisResultCache));
    }

    public bool TrySaveImportedGame(ImportedGame game)
        => TrySave(store => store.SaveImportedGame(game));

    public bool TrySaveImportedGames(IReadOnlyList<ImportedGame> games)
        => games.Count > 0 && TrySave(store => store.SaveImportedGames(games));

    private bool TrySave(Action<IAnalysisStore> save)
    {
        try
        {
            IAnalysisStore? store = analysisStoreProvider();
            if (store is null)
            {
                return false;
            }

            save(store);
            return true;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Trace.TraceWarning("PGN save failed ({0}).", ex.GetType().Name);
            return false;
        }
    }

    public bool TryLoadImportedGame(string gameFingerprint, out ImportedGame? game)
    {
        IAnalysisStore? store = analysisStoreProvider();
        if (store is null)
        {
            game = null;
            return false;
        }

        return store.TryLoadImportedGame(gameFingerprint, out game) && game is not null;
    }

    public bool TryGetCachedAnalysis(ImportedGame game, PlayerSide side, EngineAnalysisOptions options, out GameAnalysisResult? result)
    {
        GameAnalysisCacheKey cacheKey = analysisResultCache.CreateKey(game, side, options);
        return analysisResultCache.TryGetResult(cacheKey, out result) && result is not null;
    }

    public void StoreAnalysisResult(ImportedGame game, PlayerSide side, EngineAnalysisOptions options, GameAnalysisResult result)
    {
        analysisResultCache.StoreResult(analysisResultCache.CreateKey(game, side, options), result);
    }

    public IPlayerMistakeProfileSource? CreatePlayerMistakeProfileSource()
    {
        return analysisStoreProvider() is null
            ? null
            : new StoreBackedPlayerMistakeProfileSource(() => analysisStoreProvider() as IAnalysisResultStore);
    }

    public OpeningTheoryQueryService? CreateOpeningTheory()
    {
        IAnalysisStore? store = analysisStoreProvider();
        return store is null ? null : PersistenceOpeningTheorySourceResolver.Create(store);
    }
}
