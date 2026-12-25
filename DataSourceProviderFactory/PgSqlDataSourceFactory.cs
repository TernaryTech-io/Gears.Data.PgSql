using Microsoft.Extensions.Logging;

namespace Gears.Data.PgSql;

/// <summary>
/// Creates PostgreSQL data sources.
/// </summary>
public class PgSqlDataSourceFactory : EFCoreDataSourceFactory
{
    /// <summary>
    /// Initializes a new instance of the <see cref="PgSqlDataSourceFactory"/> class.
    /// </summary>
    /// <param name="sp">The service provider used to resolve dependencies.</param>
    /// <param name="options">The PostgreSQL provider options.</param>
    /// <param name="logFactory">The logger factory used to create loggers.</param>
    public PgSqlDataSourceFactory(IServiceProvider sp, PgSqlDataSourceOptions options, ILoggerFactory logFactory)
        : base(sp, options, logFactory)
    {
    }
}
