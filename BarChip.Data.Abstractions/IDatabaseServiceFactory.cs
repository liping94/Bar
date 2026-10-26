namespace BarChip.Data.Abstractions;

/// <summary>Inject this factory and explicitly select a database connection when needed.</summary>
public interface IDatabaseServiceFactory
{
    /// <summary>
    /// Get the shared service for the selected provider and optional connection name.
    /// A name is required when multiple configured connections use the same provider.
    /// The factory owns the returned service's lifetime; consumers should not dispose it.
    /// </summary>
    IDataService Create(DatabaseProvider provider, string? connectionName = null);

    /// <summary>Explicitly select the configured default connection.</summary>
    IDataService CreateDefault();
}
