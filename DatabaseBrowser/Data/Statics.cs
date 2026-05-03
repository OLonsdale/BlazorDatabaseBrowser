using DatabaseBrowser.Services;

namespace DatabaseBrowser.Data;

public static class Statics
{
    public static Dictionary<string, List<string>> CloneHiddenColumns(Dictionary<string, List<string>> source) =>
        source.ToDictionary(x => x.Key, x => x.Value.ToList());
    
    public static List<WhereClause> CloneWhereClauses(IReadOnlyList<WhereClause>? clauses) =>
        MapOrDefault(clauses, clause => new WhereClause
        {
            Connector = clause.Connector,
            Column = clause.Column,
            Operator = clause.Operator,
            Value = clause.Value
        });

    public static List<WhereClause> FromPersistedWhereClauses(IReadOnlyList<PersistedWhereClause>? clauses) =>
        MapOrDefault(clauses, clause => new WhereClause
        {
            Connector = ParseEnum(clause.Connector, LogicalConnector.And),
            Column = clause.Column,
            Operator = ParseEnum(clause.Operator, WhereOperator.Equals),
            Value = clause.Value
        });

    public static List<PersistedWhereClause> ToPersistedWhereClauses(IReadOnlyList<WhereClause> clauses) =>
        MapOrDefault(clauses, clause => new PersistedWhereClause
        {
            Connector = clause.Connector.ToString(),
            Column = clause.Column,
            Operator = clause.Operator.ToString(),
            Value = clause.Value
        });

    public static List<SortClause> CloneSortClauses(IReadOnlyList<SortClause>? clauses) =>
        MapOrDefault(clauses, clause => new SortClause { Column = clause.Column, Direction = clause.Direction });

    public static List<SortClause> FromPersistedSortClauses(IReadOnlyList<PersistedSortClause>? clauses) =>
        MapOrDefault(clauses, clause => new SortClause
        {
            Column = clause.Column,
            Direction = ParseEnum(clause.Direction, SortDirection.Ascending)
        });

    public static List<PersistedSortClause> ToPersistedSortClauses(IReadOnlyList<SortClause> clauses) =>
        MapOrDefault(clauses, clause => new PersistedSortClause
        {
            Column = clause.Column,
            Direction = clause.Direction.ToString()
        });

    public static List<TOut> MapOrDefault<TIn, TOut>(IEnumerable<TIn>? items, Func<TIn, TOut> map) where TOut : new()
    {
        var list = items?.Select(map).ToList() ?? [];
        return list.Count == 0 ? [new()] : list;
    }

    public static T ParseEnum<T>(string? value, T fallback) where T : struct =>
        Enum.TryParse<T>(value, out var parsed) ? parsed : fallback;

    public static bool IsEmptyRelationValue(object? value) =>
        value is null or DBNull || string.IsNullOrWhiteSpace(value.ToString());

    public static bool OperatorRequiresValue(WhereOperator op) =>
        op is not WhereOperator.IsNull and not WhereOperator.IsNotNull;

    public static string GetConnectorSql(LogicalConnector connector) =>
        connector == LogicalConnector.Or ? "OR" : "AND";

    public static string GetOperatorSql(WhereOperator op) => op switch
    {
        WhereOperator.NotEquals => "<>",
        WhereOperator.GreaterThan => ">",
        WhereOperator.GreaterThanOrEqual => ">=",
        WhereOperator.LessThan => "<",
        WhereOperator.LessThanOrEqual => "<=",
        WhereOperator.Like => "LIKE",
        WhereOperator.IsNull => "IS NULL",
        WhereOperator.IsNotNull => "IS NOT NULL",
        _ => "="
    };

    public static string FindMatchingColumn(IReadOnlyList<string> columns, string column) =>
        columns.First(c => string.Equals(c, column, StringComparison.OrdinalIgnoreCase));

    public static string BuildRelationKey(RelationDirection direction, ForeignKey fk, object value) =>
        $"{direction}|{fk.FromTable}|{fk.FromColumn}|{fk.ToTable}|{fk.ToColumn}|{value}";

    public static string QuoteIdentifier(string identifier) =>
        $"[{identifier.Replace("]", "]]")}]";
}