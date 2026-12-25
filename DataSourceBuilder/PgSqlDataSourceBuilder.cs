using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Gears.Data.PgSql;

/// <summary>
/// Creates, deletes and migrates the PostgreSQL database behind a data source.
/// </summary>
/// <typeparam name="TData">The PostgreSQL data source type.</typeparam>
[DataSourceProvider(DataSourceProvider.PgSql)]
public class PgSqlDataSourceBuilder<TData> : EFCoreDataSourceBuilder<TData>
    where TData : DbContext, IDatabaseSource
{
    /// <summary>
    /// Initializes a new instance of the <see cref="PgSqlDataSourceBuilder{TData}"/> class.
    /// </summary>
    /// <param name="logger">The logger used by the builder.</param>
    /// <param name="contextFactory">The factory used to open data source instances.</param>
    public PgSqlDataSourceBuilder(ILogger<PgSqlDataSourceBuilder<TData>> logger, PgSqlDataSourceFactory contextFactory)
        : base(logger, contextFactory)
    {
    }

}
