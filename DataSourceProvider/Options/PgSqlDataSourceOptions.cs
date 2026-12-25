using Microsoft.EntityFrameworkCore;

namespace Gears.Data.PgSql;

/// <summary>
/// PostgreSQL provider options: database settings plus the action that configures the
/// <see cref="DbContextOptionsBuilder"/> (e.g. calling <c>UseNpgsql</c>).
/// </summary>
public class PgSqlDataSourceOptions : EntityFrameworkProviderOptions<DbContextOptionsBuilder>
{
}
