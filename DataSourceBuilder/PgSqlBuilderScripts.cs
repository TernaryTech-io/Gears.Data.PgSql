namespace Gears.Data.PgSql;

/// <summary>
/// Raw SQL used by <see cref="PgSqlDataSourceBuilder{TData}"/>. Each is a format string taking
/// the object's name as <c>{0}</c>.
/// </summary>
public class PgSqlBuilderScripts
{
    /// <summary>Drops schema <c>{0}</c> and everything in it.</summary>
    public const string DropSchema = @"DROP SCHEMA IF EXISTS {0} CASCADE;";

    /// <summary>Drops table <c>{0}</c> and anything depending on it.</summary>
    public const string DropTable = @"DROP TABLE IF EXISTS {0} CASCADE;";

    /// <summary>Drops database <c>{0}</c>, terminating existing connections.</summary>
    public const string DropDatabase = @"DROP DATABASE {0} WITH (FORCE);";
}
