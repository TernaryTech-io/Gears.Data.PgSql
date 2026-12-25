using System.ComponentModel.DataAnnotations;
using System.Data;
using System.Data.Common;
using System.Reflection;
using System.Text;
using Gears.Data.Conversion.Extensions;

namespace Gears.Data.PgSql.DataSourceBuilder;

/// <summary>
/// Generates CREATE/ALTER TABLE and index scripts from a record's Db* attributes, the same
/// way <c>MsSqlScriptGenerator</c>/<c>SqlLiteScriptGenerator</c> do for their engines, adapted
/// for Postgres: schemas are real here (unlike SQLite) and default to "public", matching
/// <c>PgSqlDataSourceBuilder.DeleteSchema</c>'s hard-coded schema; the primary key column is
/// <c>bit(96)</c> to match <c>PgSqlDataSource.ConfigureKey</c>'s <c>KeyBitArrayConverter</c>
/// mapping; and indexes read the Postgres-specific <see cref="PgSqlIndexAttribute"/> for the
/// options that map cleanly onto plain SQL text (<c>USING</c> method, <c>CONCURRENTLY</c>,
/// <c>NULLS [NOT] DISTINCT</c>, a single storage parameter, per-column collation). Operator
/// classes and per-column null ordering (<see cref="PgSqlIndexAttribute.Operators"/>/
/// <see cref="PgSqlIndexAttribute.NullSortOrder"/>) and row-level security are explicitly out
/// of scope for now, same as every other early-stage piece of this generator (relationships
/// aren't emitted either) - basics first.
/// </summary>
public class PgSqlScriptBuilder
{
    private const string DefaultSchema = "public";

    /// <summary>
    /// The table and index script generators.
    /// </summary>
    public static class SqlTableGenerator
    {
        /// <summary>
        /// Generates a comprehensive CREATE TABLE script with indexes, driven entirely by
        /// this record type's Db* attributes.
        /// </summary>
        public static string GenerateCompleteScript<T>(SqlGenerationOptions? options = null)
            where T : class, IRecord
        {
            options ??= new SqlGenerationOptions();

            var sql = new StringBuilder();
            sql.AppendLine(GenerateCreateTableScript<T>(options));

            if (options.GenerateIndexes)
            {
                foreach (var indexScript in GenerateIndexScripts<T>(options))
                {
                    sql.AppendLine();
                    sql.AppendLine(indexScript);
                }
            }

            return sql.ToString();
        }

        /// <summary>
        /// Inspects the live database via <paramref name="connection"/> and generates either a
        /// CREATE TABLE script (table does not exist yet) or an ALTER TABLE script (table
        /// exists and needs to catch up to the current record definition).
        /// </summary>
        public static string GenerateCreateOrAlterScript<T>(DbConnection connection, SqlGenerationOptions? options = null)
            where T : class, IRecord
        {
            options ??= new SqlGenerationOptions();
            var (schemaName, tableName) = ResolveTableName(typeof(T), options);

            return TableExists(connection, schemaName, tableName)
                ? GenerateAlterTableScript<T>(connection, options)
                : GenerateCompleteScript<T>(options);
        }

        /// <summary>
        /// Generates CREATE TABLE script from the record's Db* attributes. Includes a
        /// <c>CREATE SCHEMA IF NOT EXISTS</c> up front since, unlike SQL Server, Postgres won't
        /// implicitly create a missing schema for you.
        /// </summary>
        public static string GenerateCreateTableScript<T>(SqlGenerationOptions? options = null)
            where T : class, IRecord
        {
            var entityType = typeof(T);
            options ??= new SqlGenerationOptions();
            var (schemaName, tableName) = ResolveTableName(entityType, options);
            var properties = GetMappedProperties(entityType);

            var sql = new StringBuilder();

            if (options.IncludeComments)
            {
                sql.AppendLine($"-- Table: \"{schemaName}\".\"{tableName}\"");
                sql.AppendLine($"-- Generated from: {entityType.FullName}");
                sql.AppendLine($"-- Generated on: {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
                sql.AppendLine();
            }

            if (options.DropIfExists)
            {
                sql.AppendLine($"DROP TABLE IF EXISTS \"{schemaName}\".\"{tableName}\" CASCADE;");
                sql.AppendLine();
            }

            sql.AppendLine($"CREATE SCHEMA IF NOT EXISTS \"{schemaName}\";");
            sql.AppendLine($"CREATE TABLE \"{schemaName}\".\"{tableName}\" (");

            var columnDefinitions = properties.Select(p => GenerateColumnDefinition(p, options)).ToList();
            sql.AppendLine(string.Join(",\n", columnDefinitions.Select(c => $"    {c}")));
            sql.AppendLine($",\n    PRIMARY KEY (\"{GetColumnName(properties.First(IsPrimaryKeyProperty))}\")");

            sql.AppendLine(");");

            return sql.ToString();
        }

        /// <summary>
        /// Generates ALTER TABLE/INDEX statements to bring an existing table in line with the
        /// record's current Db* attributes. Unlike SQLite, Postgres has a real
        /// <c>ALTER COLUMN ... TYPE/SET NOT NULL/DROP NOT NULL</c>, so changed columns are
        /// altered in place rather than rebuilding the table - gated the same as every other
        /// destructive change behind <see cref="SqlGenerationOptions.AllowDestructiveChanges"/>,
        /// which defaults to true since this generator targets early development rather than
        /// production migrations. Every index is dropped and recreated so the end state always
        /// matches the model.
        /// </summary>
        public static string GenerateAlterTableScript<T>(DbConnection connection, SqlGenerationOptions? options = null)
            where T : class, IRecord
        {
            var entityType = typeof(T);
            options ??= new SqlGenerationOptions();
            var (schemaName, tableName) = ResolveTableName(entityType, options);

            var snapshot = GetTableSnapshot(connection, schemaName, tableName)
                ?? throw new InvalidOperationException(
                    $"Table \"{schemaName}\".\"{tableName}\" does not exist; use GenerateCreateTableScript instead.");

            var properties = GetMappedProperties(entityType);
            var targetColumns = properties.ToDictionary(GetColumnName, p => p, StringComparer.OrdinalIgnoreCase);

            var sql = new StringBuilder();
            if (options.IncludeComments)
            {
                sql.AppendLine($"-- Altering table \"{schemaName}\".\"{tableName}\"");
                sql.AppendLine();
            }

            foreach (var (columnName, property) in targetColumns)
            {
                var existingColumn = snapshot.Columns.FirstOrDefault(c => string.Equals(c.Name, columnName, StringComparison.OrdinalIgnoreCase));
                if (existingColumn == null)
                {
                    sql.AppendLine($"ALTER TABLE \"{schemaName}\".\"{tableName}\" ADD COLUMN {GenerateColumnDefinition(property, options, forAlterAdd: true)};");
                    continue;
                }

                if (!options.AllowDestructiveChanges)
                    continue;

                var clauses = GenerateAlterColumnClauses(property, existingColumn);
                if (clauses.Count > 0)
                    sql.AppendLine($"ALTER TABLE \"{schemaName}\".\"{tableName}\" {string.Join(", ", clauses)};");
            }

            if (options.AllowDestructiveChanges)
            {
                foreach (var existingColumn in snapshot.Columns)
                {
                    if (!targetColumns.ContainsKey(existingColumn.Name))
                        sql.AppendLine($"ALTER TABLE \"{schemaName}\".\"{tableName}\" DROP COLUMN \"{existingColumn.Name}\";");
                }
            }

            if (options.GenerateIndexes)
            {
                if (options.AllowDestructiveChanges)
                {
                    foreach (var existingIndexName in snapshot.IndexNames)
                        sql.AppendLine($"DROP INDEX IF EXISTS \"{schemaName}\".\"{existingIndexName}\";");
                }

                foreach (var index in GetIndexDefinitions(entityType, tableName))
                    sql.AppendLine(GenerateIndexScript(index, schemaName, tableName));
            }

            return sql.ToString();
        }

        private static List<string> GenerateAlterColumnClauses(PropertyInfo property, ColumnSnapshot existing)
        {
            var columnName = GetColumnName(property);
            var targetType = GetSqlType(property);
            var targetNullable = IsNullableColumn(property);
            var clauses = new List<string>();

            if (!string.Equals(existing.SqlTypeBaseName, GetBaseTypeName(targetType), StringComparison.OrdinalIgnoreCase))
                clauses.Add($"ALTER COLUMN \"{columnName}\" TYPE {targetType} USING \"{columnName}\"::{targetType}");

            if (existing.IsNullable != targetNullable)
            {
                clauses.Add(targetNullable
                    ? $"ALTER COLUMN \"{columnName}\" DROP NOT NULL"
                    : $"ALTER COLUMN \"{columnName}\" SET NOT NULL");
            }

            return clauses;
        }

        /// <summary>
        /// The <c>Id</c> property is always the primary key (bit(96), NOT NULL) - it is
        /// generated application-side via <c>KeyValueGenerator</c>, not by the database,
        /// mirroring the convention <c>EFCoreDataSource.ConfigureKey</c> hard-codes
        /// for every provider (Postgres's own <c>ConfigureKey</c> override additionally applies
        /// a <c>KeyBitArrayConverter</c>, which only matters to EF - the raw column is still a
        /// fixed 96-bit string).
        /// </summary>
        private static string GenerateColumnDefinition(PropertyInfo property, SqlGenerationOptions options, bool forAlterAdd = false)
        {
            var isPrimaryKey = IsPrimaryKeyProperty(property);
            var columnName = GetColumnName(property);
            var sqlType = GetSqlType(property);
            var isNullable = !isPrimaryKey && IsNullableColumn(property);

            var parts = new List<string> { $"\"{columnName}\"", sqlType, isNullable ? "NULL" : "NOT NULL" };

            // Postgres refuses to add a NOT NULL column to a non-empty table without a default,
            // same as SQLite; a brand-new CREATE TABLE has no rows yet, so this is only needed
            // in the ALTER path.
            if (forAlterAdd && !isNullable)
                parts.Add($"DEFAULT {GetDefaultLiteralForAdd(sqlType)}");

            if (options.IncludeComments)
            {
                var summary = GetPropertySummary(property);
                if (!string.IsNullOrEmpty(summary))
                    return $"{string.Join(" ", parts)} -- {summary}";
            }

            return string.Join(" ", parts);
        }

        private static string GetDefaultLiteralForAdd(string sqlType) => GetBaseTypeName(sqlType) switch
        {
            "boolean" => "false",
            "smallint" or "integer" or "bigint" or "real" or "double precision" or "numeric" => "0",
            "bytea" => "'\\x'::bytea",
            "uuid" => "'00000000-0000-0000-0000-000000000000'::uuid",
            "date" => "'1970-01-01'",
            "timestamp with time zone" or "timestamp without time zone" => "'1970-01-01 00:00:00'",
            "time without time zone" => "'00:00:00'",
            "interval" => "'0'",
            // Only ever applies to the Key column, which is never added after table creation.
            "bit" => "B'0'::bit(96)",
            _ => "''"
        };

        /// <summary>
        /// Generates CREATE INDEX statements from <see cref="DbIndexAttribute"/>/
        /// <see cref="PgSqlIndexAttribute"/>, grouped by <c>GroupId</c> the same way
        /// <c>PgSqlDataSource.BuildIndexes</c> groups them for the EF model.
        /// </summary>
        private static List<string> GenerateIndexScripts<T>(SqlGenerationOptions options)
        {
            var entityType = typeof(T);
            var (schemaName, tableName) = ResolveTableName(entityType, options);
            return GetIndexDefinitions(entityType, tableName)
                .Select(idx => GenerateIndexScript(idx, schemaName, tableName))
                .ToList();
        }

        private static List<IndexDefinition> GetIndexDefinitions(Type entityType, string tableName)
        {
            var indexedProperties = GetMappedProperties(entityType)
                .Where(p => p.GetCustomAttribute<DbIndexAttribute>() != null)
                .ToList();

            var definitions = new List<IndexDefinition>();

            var individual = indexedProperties.Where(p => p.GetCustomAttribute<DbIndexAttribute>()!.GroupId < 0);
            foreach (var property in individual)
                definitions.Add(BuildIndexDefinition(new[] { property }, tableName));

            var groups = indexedProperties.Where(p => p.GetCustomAttribute<DbIndexAttribute>()!.GroupId >= 0)
                .GroupBy(p => p.GetCustomAttribute<DbIndexAttribute>()!.GroupId);
            foreach (var group in groups)
                definitions.Add(BuildIndexDefinition(group, tableName));

            return definitions;
        }

        private static IndexDefinition BuildIndexDefinition(IEnumerable<PropertyInfo> group, string tableName)
        {
            var properties = group.ToList();
            var columns = properties.Select(GetColumnName).ToArray();
            var indexAttributes = properties.Select(p => p.GetCustomAttribute<DbIndexAttribute>()!).ToList();
            var pgAttributes = properties.Select(p => p.GetCustomAttribute<PgSqlIndexAttribute>()).ToList();

            var name = indexAttributes.FirstOrDefault(a => !string.IsNullOrEmpty(a.Name))?.Name;
            var filterSql = indexAttributes.FirstOrDefault(a => a.IsFiltered)?.FilterSql;
            var storageAttribute = pgAttributes.FirstOrDefault(a => a?.HasStorageParameter == true);

            return new IndexDefinition(
                Name: !string.IsNullOrEmpty(name) ? name : $"IX_{tableName}_{string.Join('_', columns)}",
                Columns: columns,
                Unique: indexAttributes.Any(a => a.Unique),
                Descending: indexAttributes.Any(a => a.IsDecendng),
                FilterSql: filterSql,
                Concurrently: pgAttributes.Any(a => a?.CreatedConcurrently == true),
                NullsNotDistinct: pgAttributes.Any(a => a?.NullsAreDistinct == false),
                Method: pgAttributes.FirstOrDefault(a => a?.HasMethod == true)?.Method,
                StorageParameter: storageAttribute?.StorageParamter,
                StorageParameterValue: storageAttribute?.StorageParameterValue,
                Collation: pgAttributes.FirstOrDefault(a => a?.UseCollation == true)?.Collation);
        }

        /// <summary>
        /// Note: a statement with <c>CONCURRENTLY</c> cannot run inside a transaction block -
        /// callers that wrap a generated alter/create script in their own transaction need to
        /// run index statements separately when any <see cref="PgSqlIndexAttribute.CreatedConcurrently"/>
        /// is involved (it defaults to true on that attribute).
        /// </summary>
        private static string GenerateIndexScript(IndexDefinition index, string schemaName, string tableName)
        {
            var sql = new StringBuilder("CREATE ");
            if (index.Unique)
                sql.Append("UNIQUE ");
            sql.Append("INDEX ");
            if (index.Concurrently)
                sql.Append("CONCURRENTLY ");
            sql.Append($"\"{index.Name}\" ON \"{schemaName}\".\"{tableName}\"");

            if (!string.IsNullOrEmpty(index.Method))
                sql.Append($" USING {index.Method}");

            sql.Append(" (");
            sql.Append(string.Join(", ", index.Columns.Select((c, i) =>
            {
                var part = $"\"{c}\"";
                if (index.Collation != null && i < index.Collation.Length && !string.IsNullOrEmpty(index.Collation[i]))
                    part += $" COLLATE \"{index.Collation[i]}\"";
                if (index.Descending)
                    part += " DESC";
                return part;
            })));
            sql.Append(')');

            if (index.Unique && index.NullsNotDistinct)
                sql.Append(" NULLS NOT DISTINCT");

            if (!string.IsNullOrEmpty(index.StorageParameter))
            {
                sql.Append(index.StorageParameterValue != null
                    ? $" WITH ({index.StorageParameter} = {index.StorageParameterValue})"
                    : $" WITH ({index.StorageParameter})");
            }

            if (!string.IsNullOrEmpty(index.FilterSql))
                sql.Append($" WHERE {index.FilterSql}");

            sql.Append(';');
            return sql.ToString();
        }

        /// <summary>
        /// Extracts property summary from XML documentation comments
        /// </summary>
        private static string? GetPropertySummary(PropertyInfo property)
        {
            // This is a simplified version - you could use reflection to read XML docs
            // or implement a more sophisticated documentation reader
            return null;
        }

        /// <summary>
        /// Gets all properties that should be mapped to database columns: not ignored
        /// (<see cref="DbIgnoreAttribute"/>), not a navigation handled by
        /// <see cref="DbHasOneAttribute"/>/<see cref="DbHasManyAttribute"/>/
        /// <see cref="DbOwnsOneAttribute"/>/<see cref="DbOwnsManyAttribute"/> - this generator
        /// does not yet emit foreign keys or owned-type table splitting for those, same
        /// limitation as the MsSql/SqlLite generators.
        /// </summary>
        private static PropertyInfo[] GetMappedProperties(Type entityType)
        {
            return entityType.GetProperties(BindingFlags.Public | BindingFlags.Instance)
                .Where(p => p.CanRead && p.CanWrite)
                .Where(p => !p.Ignore())
                .Where(p => !HasRelationshipAttribute(p))
                .Where(IsScalarColumnType)
                .OrderBy(p => IsPrimaryKeyProperty(p) ? 0 : 1)
                .ThenBy(p =>
                {
                    var order = p.GetCustomAttribute<DbColumnAttribute>()?.Order ?? -1;
                    return order < 0 ? int.MaxValue : order;
                })
                .ToArray();
        }

        private static bool HasRelationshipAttribute(PropertyInfo property)
            => property.GetCustomAttribute<DbHasOneAttribute>() != null
            || property.GetCustomAttribute<DbHasManyAttribute>() != null
            || property.GetCustomAttribute<DbOwnsOneAttribute>() != null
            || property.GetCustomAttribute<DbOwnsManyAttribute>() != null;

        private static bool IsScalarColumnType(PropertyInfo property)
        {
            var underlyingType = Nullable.GetUnderlyingType(property.PropertyType) ?? property.PropertyType;
            if (underlyingType.IsEnum || underlyingType.IsPrimitive)
                return true;
            if (property.GetCustomAttribute<DbHasConversionAttribute>() != null)
                return true;
            return underlyingType == typeof(string)
                || underlyingType == typeof(byte[])
                || underlyingType == typeof(Key)
                || underlyingType == typeof(Guid)
                || underlyingType == typeof(decimal)
                || underlyingType == typeof(DateTime)
                || underlyingType == typeof(DateOnly)
                || underlyingType == typeof(TimeOnly)
                || underlyingType == typeof(TimeSpan);
        }

        private static bool IsPrimaryKeyProperty(PropertyInfo property)
            => property.Name == nameof(IRecord.Id) && property.PropertyType == typeof(Key);

        private static string GetColumnName(PropertyInfo property)
            => property.GetCustomAttribute<DbColumnAttribute>()?.Name?.ToSnakeCase() ?? property.Name;

        private static bool IsNullableColumn(PropertyInfo property)
        {
            if (IsPrimaryKeyProperty(property))
                return false;
            if (property.GetCustomAttribute<RequiredAttribute>() != null)
                return false;
            return IsNullableType(property.PropertyType);
        }

        private static (string Schema, string Table) ResolveTableName(Type entityType, SqlGenerationOptions options)
        {
            var tableAttribute = entityType.GetCustomAttribute<DbTableAttribute>();
            var tableName = options.TableName ?? tableAttribute?.Name ?? entityType.Name;
            var schemaName = options.SchemaName ?? tableAttribute?.Schema ?? DefaultSchema;
            return (schemaName, tableName);
        }

        /// <summary>
        /// Maps to Postgres's own canonical type names (e.g. "character varying" rather than
        /// the "varchar" alias, "timestamp with time zone" rather than "timestamptz") so a
        /// generated column's declared type lines up directly with what
        /// <c>information_schema.columns.data_type</c> reports back when diffing an existing
        /// table - see <see cref="GetBaseTypeName"/>. Honors an explicit
        /// <see cref="DbColumnAttribute.TypeName"/> first, then
        /// <see cref="DbHasConversionAttribute.ConvertToType"/> when the property has a value
        /// conversion, falling back to the property's own type.
        /// </summary>
        private static string GetSqlType(PropertyInfo property)
        {
            var columnAttribute = property.GetCustomAttribute<DbColumnAttribute>();
            if (!string.IsNullOrEmpty(columnAttribute?.TypeName))
                return columnAttribute.TypeName;

            if (IsPrimaryKeyProperty(property))
                return "bit(96)";

            var conversion = property.GetCustomAttribute<DbHasConversionAttribute>();
            var propertyType = conversion?.ConvertToType ?? property.PropertyType;
            var underlyingType = Nullable.GetUnderlyingType(propertyType) ?? propertyType;

            if (underlyingType == typeof(Key))
                return "bit(96)";
            if (underlyingType.IsEnum)
                return "integer";

            switch (Type.GetTypeCode(underlyingType))
            {
                case TypeCode.Boolean:
                    return "boolean";
                case TypeCode.Byte:
                case TypeCode.SByte:
                case TypeCode.Int16:
                case TypeCode.UInt16:
                    return "smallint";
                case TypeCode.Int32:
                case TypeCode.UInt32:
                    return "integer";
                case TypeCode.Int64:
                case TypeCode.UInt64:
                    return "bigint";
                case TypeCode.Single:
                    return "real";
                case TypeCode.Double:
                    return "double precision";
                case TypeCode.Decimal:
                    return "numeric(18,2)";
                case TypeCode.DateTime:
                    // CreatedDate/LastUpdate are stored as DateTime.UtcNow - timestamptz is the
                    // idiomatic Postgres type for a UTC instant.
                    return "timestamp with time zone";
                case TypeCode.String:
                    var maxLength = property.GetCustomAttribute<MaxLengthAttribute>()?.Length;
                    return maxLength.HasValue ? $"character varying({maxLength})" : "text";
                default:
                    break;
            }

            if (underlyingType == typeof(Guid))
                return "uuid";
            if (underlyingType == typeof(byte[]))
                return "bytea";
            if (underlyingType == typeof(DateOnly))
                return "date";
            if (underlyingType == typeof(TimeOnly))
                return "time without time zone";
            if (underlyingType == typeof(TimeSpan))
                return "interval";

            return "text";
        }

        /// <summary>
        /// The leading type keyword (e.g. "character varying" out of "character varying(100)"),
        /// used to compare a target column definition against
        /// <c>information_schema.columns.data_type</c>, which never includes the
        /// length/precision suffix.
        /// </summary>
        private static string GetBaseTypeName(string sqlType)
        {
            var parenIndex = sqlType.IndexOf('(');
            return parenIndex < 0 ? sqlType : sqlType[..parenIndex].TrimEnd();
        }

        /// <summary>
        /// Determines if a type is nullable
        /// </summary>
        private static bool IsNullableType(Type type)
        {
            return !type.IsValueType || Nullable.GetUnderlyingType(type) != null;
        }

        private static bool TableExists(DbConnection connection, string schema, string table)
        {
            var wasClosed = connection.State != ConnectionState.Open;
            if (wasClosed)
                connection.Open();
            try
            {
                using var command = connection.CreateCommand();
                command.CommandText = "SELECT COUNT(*) FROM information_schema.tables WHERE table_schema = @schema AND table_name = @table";
                AddParameter(command, "@schema", schema);
                AddParameter(command, "@table", table);
                return Convert.ToInt32(command.ExecuteScalar()) > 0;
            }
            finally
            {
                if (wasClosed)
                    connection.Close();
            }
        }

        private static TableSnapshot? GetTableSnapshot(DbConnection connection, string schema, string table)
        {
            var wasClosed = connection.State != ConnectionState.Open;
            if (wasClosed)
                connection.Open();
            try
            {
                if (!TableExists(connection, schema, table))
                    return null;

                var columns = new List<ColumnSnapshot>();
                using (var command = connection.CreateCommand())
                {
                    command.CommandText = "SELECT column_name, data_type, is_nullable FROM information_schema.columns WHERE table_schema = @schema AND table_name = @table";
                    AddParameter(command, "@schema", schema);
                    AddParameter(command, "@table", table);
                    using var reader = command.ExecuteReader();
                    while (reader.Read())
                    {
                        columns.Add(new ColumnSnapshot(
                            Name: reader.GetString(0),
                            SqlTypeBaseName: reader.GetString(1),
                            IsNullable: string.Equals(reader.GetString(2), "YES", StringComparison.OrdinalIgnoreCase)));
                    }
                }

                var indexNames = new List<string>();
                using (var command = connection.CreateCommand())
                {
                    command.CommandText = @"SELECT i.relname FROM pg_index ix
JOIN pg_class i ON i.oid = ix.indexrelid
JOIN pg_class t ON t.oid = ix.indrelid
JOIN pg_namespace n ON n.oid = t.relnamespace
WHERE n.nspname = @schema AND t.relname = @table AND ix.indisprimary = false";
                    AddParameter(command, "@schema", schema);
                    AddParameter(command, "@table", table);
                    using var reader = command.ExecuteReader();
                    while (reader.Read())
                        indexNames.Add(reader.GetString(0));
                }

                return new TableSnapshot(columns, indexNames);
            }
            finally
            {
                if (wasClosed)
                    connection.Close();
            }
        }

        private static void AddParameter(DbCommand command, string name, string value)
        {
            var parameter = command.CreateParameter();
            parameter.ParameterName = name;
            parameter.Value = value;
            command.Parameters.Add(parameter);
        }

        private record IndexDefinition(
            string Name,
            string[] Columns,
            bool Unique,
            bool Descending,
            string? FilterSql,
            bool Concurrently,
            bool NullsNotDistinct,
            string? Method,
            string? StorageParameter,
            object? StorageParameterValue,
            string[]? Collation);

        private record ColumnSnapshot(string Name, string SqlTypeBaseName, bool IsNullable);

        private record TableSnapshot(List<ColumnSnapshot> Columns, List<string> IndexNames);
    }    
}
