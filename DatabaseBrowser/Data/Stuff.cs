namespace DatabaseBrowser.Data;

sealed record TableColumn(string Table, string Column, bool IsKeyLike);

sealed class StringTupleComparer : IEqualityComparer<(string Table, string Column)>
{
    public static readonly StringTupleComparer Instance = new();

    public bool Equals((string Table, string Column) x, (string Table, string Column) y) =>
        x.Table.Equals(y.Table, StringComparison.OrdinalIgnoreCase) &&
        x.Column.Equals(y.Column, StringComparison.OrdinalIgnoreCase);

    public int GetHashCode((string Table, string Column) obj) =>
        HashCode.Combine(
            StringComparer.OrdinalIgnoreCase.GetHashCode(obj.Table),
            StringComparer.OrdinalIgnoreCase.GetHashCode(obj.Column));
}

public class DataNode
{
    public string Table { get; set; } = string.Empty;
    public string? RelationKey { get; set; }
    public string? RelationDescription { get; set; }
    public string? BaseWhereColumn { get; set; }
    public object? BaseWhereValue { get; set; }
    public string? QueryError { get; set; }
    public bool IsRoot { get; set; }
    public List<string> Columns { get; set; } = [];
    public List<Dictionary<string, object>> Rows { get; set; } = [];
    public List<DataNode> Children { get; set; } = [];
    public List<WhereClause> QueryWhereClauses { get; set; } = [new()];
    public List<SortClause> QuerySortClauses { get; set; } = [new()];
    public bool IsExpanded { get; set; }
    public Func<Task<DataNode>>? DeferredLoad { get; set; }
    public Dictionary<string, int> IncomingRelationCounts { get; set; } = [];
}

public sealed record ForeignKey(
    string FromTable,
    string FromColumn,
    string ToTable,
    string ToColumn,
    bool IsInferred = false,
    string? InferenceReason = null);

public record PrimaryKeyColumn(string Table, string Column, int Ordinal);

public record RelationLoadRequest(
    DataNode Node,
    Dictionary<string, object> Row,
    ForeignKey ForeignKey,
    RelationDirection Direction);

public record QueryUpdateRequest(DataNode Node);

public record PrimaryKeyFilterRequest(DataNode Node, Dictionary<string, object> Row);

public record ColumnVisibilityRequest(string Table, string Column);

public enum RelationDirection
{
    Outgoing,
    Incoming
}

public enum LogicalConnector
{
    And,
    Or
}

public enum WhereOperator
{
    Equals,
    NotEquals,
    GreaterThan,
    GreaterThanOrEqual,
    LessThan,
    LessThanOrEqual,
    Like,
    IsNull,
    IsNotNull
}

public enum SortDirection
{
    Ascending,
    Descending
}

public class WhereClause
{
    public LogicalConnector Connector { get; set; } = LogicalConnector.And;
    public string? Column { get; set; }
    public WhereOperator Operator { get; set; } = WhereOperator.Equals;
    public string? Value { get; set; }
}

public class SortClause
{
    public string? Column { get; set; }
    public SortDirection Direction { get; set; } = SortDirection.Ascending;
}