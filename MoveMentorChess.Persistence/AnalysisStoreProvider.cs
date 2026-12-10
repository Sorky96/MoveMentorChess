namespace MoveMentorChess.Persistence;

public static class AnalysisStoreProvider
{
    private static readonly object Sync = new();
    private static readonly Lazy<IAnalysisStore?> DefaultStore = new(CreateDefaultStoreSafely);

    private static IAnalysisStore? overrideStore;
    private static bool overrideEnabled;

    public static IAnalysisStore? GetStore()
    {
        lock (Sync)
        {
            if (overrideEnabled)
            {
                return overrideStore;
            }
        }

        return DefaultStore.Value;
    }

    public static void Override(IAnalysisStore? store)
    {
        lock (Sync)
        {
            overrideStore = store;
            overrideEnabled = true;
        }
    }

    public static void ResetOverride()
    {
        lock (Sync)
        {
            overrideStore = null;
            overrideEnabled = false;
        }
    }

    private static SqliteAnalysisStore? CreateDefaultStoreSafely()
        => CreateStoreSafely(null, SystemOpeningSeedRuntimeEnvironment.Instance);

    internal static SqliteAnalysisStore? CreateStoreSafely(
        string? localDatabasePath,
        IOpeningSeedRuntimeEnvironment runtimeEnvironment)
    {
        SqliteAnalysisStore localStore;
        try
        {
            localDatabasePath ??= SqliteAnalysisStore.GetDefaultDatabasePath();
            localStore = new SqliteAnalysisStore(localDatabasePath);
        }
#pragma warning disable CA1031
        catch (Exception ex)
#pragma warning restore CA1031
        {
            PersistenceDiagnostics.Warning(
                nameof(AnalysisStoreProvider),
                "Failed to create the default analysis store. Persistent analysis data will be unavailable.",
                ex);
            return null;
        }

        try
        {
            OpeningSeedBootstrapper bootstrapper = new(
                localDatabasePath,
                OpeningSeedBootstrapper.GetDefaultBundledSeedPath(runtimeEnvironment),
                runtimeEnvironment);
            bootstrapper.EnsureSeedImported(localStore);
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or UnauthorizedAccessException)
        {
            PersistenceDiagnostics.Warning(
                nameof(AnalysisStoreProvider),
                "Failed to import the bundled opening seed. Keeping the local analysis store available.",
                ex);
        }

        return localStore;
    }
}
