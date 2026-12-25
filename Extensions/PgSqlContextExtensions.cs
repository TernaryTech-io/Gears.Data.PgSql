namespace Gears.Data.PgSql.Extensions;

/// <summary>
/// Placeholder for PostgreSQL context helpers. The drafts below are not yet in use.
/// </summary>
public static class PgSqlContextExtensions
{
    //public static int DropTable<TData,TRecord>(this PgSqlDataSource _this)
    //    where T : class, IRecord
    //    => _this.DropTable(typeof(T));
    //public static int DropTable(this PgSqlDataSource _this, Type type)
    //{
    //    var entityType = _this.Model.FindEntityType(type);
    //    if (entityType == null)
    //        throw new InvalidOperationException($"The type {type.Name} does not exist in this context.");
    //    var tableName = entityType.GetTableName();
    //    var query = string.Format(PgSqlQueries.DropTable, tableName);
    //    return _this.Database.ExecuteSqlRaw(query);
    //}
    //public static int DropSchema(this PgSqlDataSource _this)
    //{
    //    var query = string.Format(PgSqlQueries.DropSchema, _this.Schema);
    //    return _this.Database.ExecuteSqlRaw(query);
    //}
    //public static bool DropDatabase(this PgSqlDataSource _this)
    //{
    //    return _this.Database.EnsureDeleted();
    //}
    //public static bool CreateSchema(this PgSqlDataSource _this)
    //{
    //    if(!_this.Database.EnsureCreated())
    //    {
    //        var dbCreator = _this.GetService<IRelationalDatabaseCreator>();
    //        if (dbCreator == null)
    //            throw new Exception($"{_this.Model.GetDatabaseName() ?? string.Empty} Database Creator is null");
    //        if (dbCreator.HasTables())
    //        {
    //            var output = _this.DropSchema();
    //            if (output != -1)
    //                throw new Exception("Failed to drop the schema.");
    //        }

    //        dbCreator.CreateTables();
    //    }
    //    return true;
    //}
}
