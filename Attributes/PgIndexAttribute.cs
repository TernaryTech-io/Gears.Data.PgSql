using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

namespace Gears.Data.PgSql;

/// <summary>
/// A <see cref="DbIndexAttribute"/> with PostgreSQL specific index options. When grouping
/// properties into one index, the options may be set on any one of the group's attributes.
/// </summary>
public class PgSqlIndexAttribute : DbIndexAttribute
{
    private NullSortOrder[]? _sortOrder;
    private string[]? _operators;
    private bool? _nullAreDistinct;
    private string? _method;
    private string? _storageParameter;
    private object? _storageParameterValue;
    private bool? _createdConcurrently;
    private string[]? _collation;

    /// <summary>
    /// Per-column collations, in index column order.
    /// </summary>
    public string[] Collation
    {
        get => _collation ?? [];
        set => _collation = value;
    }

    /// <summary>Whether <see cref="Collation"/> has been set.</summary>
    public bool UseCollation => _collation != null;

    /// <summary>
    /// Build the index with <c>CREATE INDEX CONCURRENTLY</c>. Defaults to <see langword="true"/>.
    /// Concurrent index creation can't run inside a transaction.
    /// </summary>
    public bool CreatedConcurrently
    {
        get => _createdConcurrently ?? true;
        set => _createdConcurrently = value;
    }

    /// <summary>
    /// The name of a storage parameter to set on the index (e.g. <c>fillfactor</c>).
    /// </summary>
    /// <exception cref="ArgumentException">The value is null or empty.</exception>
    public string StorageParamter
    {
        get => _storageParameter ?? string.Empty;
        set
        {
            ArgumentException.ThrowIfNullOrEmpty(value);
            _storageParameter = value;
        }
    }

    /// <summary>
    /// The value of <see cref="StorageParamter"/>.
    /// </summary>
    public object? StorageParameterValue
    {
        get => _storageParameterValue;
        set => _storageParameterValue = value;
    }

    /// <summary>Whether <see cref="StorageParamter"/> has been set.</summary>
    public bool HasStorageParameter => _storageParameter != null;

    /// <summary>
    /// Returns the storage parameter's name and value.
    /// </summary>
    public (string, object?) GetStorageParamter()
        => (StorageParamter, StorageParameterValue);

    /// <summary>
    /// The index method (e.g. <c>btree</c>, <c>hash</c>, <c>gin</c>, <c>gist</c>).
    /// </summary>
    public string? Method
    {
        get => _method;
        set => _method = value;
    }

    /// <summary>Whether <see cref="Method"/> has been set.</summary>
    public bool HasMethod => _method != null;

    /// <summary>
    /// Whether null values are treated as distinct for uniqueness. Defaults to <see langword="true"/>;
    /// <see langword="false"/> emits <c>NULLS NOT DISTINCT</c>.
    /// </summary>
    public bool NullsAreDistinct
    {
        get => _nullAreDistinct ?? true;
        set => _nullAreDistinct = value;
    }

    /// <summary>
    /// Per-column operator classes, in index column order.
    /// </summary>
    public string[] Operators
    {
        get => _operators ?? [];
        set => _operators = value;
    }

    /// <summary>Whether <see cref="Operators"/> has been set.</summary>
    public bool HasOperators => _operators != null;

    /// <summary>
    /// Per-column null sort orders, in index column order.
    /// </summary>
    public NullSortOrder[] NullSortOrder
    {
        get => _sortOrder ?? [];
        set => _sortOrder = value;
    }

    /// <summary>Whether <see cref="NullSortOrder"/> has been set.</summary>
    public bool HasNullSortOrder => _sortOrder != null;
}
