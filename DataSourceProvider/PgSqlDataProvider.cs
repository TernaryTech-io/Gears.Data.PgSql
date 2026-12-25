using Microsoft.Extensions.Logging;

namespace Gears.Data.PgSql;

/// <summary>
/// The base data source provider for PostgreSQL data sources.
/// </summary>
/// <typeparam name="TData">The PostgreSQL data source type operations are delegated to.</typeparam>
/// <typeparam name="TRecord">The record interface (or base type) served by this provider.</typeparam>
[DataSourceProvider(DataSourceProvider.PgSql)]
public abstract class PgSqlDataProvider<TData, TRecord> : DataSourceProvider<TData, TRecord, Key>
    where TRecord : IRecord
    where TData : class, IDatabaseSource<TRecord, Key>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="PgSqlDataProvider{TData, TRecord}"/> class.
    /// </summary>
    /// <param name="logger">The logger used by the provider.</param>
    /// <param name="contextFactory">The factory used to open data source instances.</param>
    public PgSqlDataProvider(ILogger logger, IDataSourceFactory contextFactory) : base(logger, contextFactory)
    {
    }

    public override IFileStore OpenFileStore()
    {
        return ProviderFactory.OpenFileStore(typeof(PgSqlFileStore));
    }
}
