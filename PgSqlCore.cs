using Gears.Data;

[assembly: TernaryData(DataSourceProvider.PgSql | DataSourceProvider.EntityFramework)]

namespace Gears.Data.PgSql;

/// <summary>
/// Marker type for the Gears.Data.PgSql assembly.
/// </summary>
public class PgSqlCore
{
}
