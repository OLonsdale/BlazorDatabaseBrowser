using DatabaseBrowser.Data;
using Microsoft.Data.SqlClient;
using static DatabaseBrowser.Data.Statics;
using SortDirection = DatabaseBrowser.Data.SortDirection;

namespace DatabaseBrowser.Services;

public static class DatabaseBrowserQueryBuilder
{
    public static string? ValidateNodeQuery(DataNode node)
    {
        if (node.QueryWhereClauses.Any(clause => IsInvalidWhereClause(clause, node.Columns)))
            return "Each active filter needs a valid column and, except for IS NULL operators, a value.";

        if (node.QuerySortClauses.Any(clause =>
                !string.IsNullOrWhiteSpace(clause.Column) &&
                !node.Columns.Contains(clause.Column, StringComparer.OrdinalIgnoreCase)))
        {
            return "Each active sort needs a valid column.";
        }

        return null;
    }

    public static bool IsInvalidWhereClause(WhereClause clause, IReadOnlyList<string> columns) =>
        !string.IsNullOrWhiteSpace(clause.Column) &&
        (!columns.Contains(clause.Column, StringComparer.OrdinalIgnoreCase) ||
         (OperatorRequiresValue(clause.Operator) && string.IsNullOrWhiteSpace(clause.Value)));

    public static string BuildWhereSql(
        IReadOnlyList<WhereClause> clauses,
        SqlCommand cmd,
        IReadOnlyList<string> columns,
        string parameterPrefix)
    {
        var activeClauses = clauses
            .Where(clause => !string.IsNullOrWhiteSpace(clause.Column))
            .ToList();

        return string.Join(" ", activeClauses.Select((clause, i) =>
        {
            var connector = i == 0 ? "" : $"{GetConnectorSql(clause.Connector)} ";
            var columnSql = QuoteIdentifier(FindMatchingColumn(columns, clause.Column!));
            var operatorSql = GetOperatorSql(clause.Operator);

            if (!OperatorRequiresValue(clause.Operator))
                return $"{connector}{columnSql} {operatorSql}";

            var parameterName = $"@{parameterPrefix}{i}";
            cmd.Parameters.AddWithValue(parameterName, clause.Value ?? string.Empty);

            return $"{connector}{columnSql} {operatorSql} {parameterName}";
        }));
    }

    public static string BuildOrderBySql(IReadOnlyList<SortClause> clauses, IReadOnlyList<string> columns) =>
        string.Join(", ", clauses
            .Where(clause => !string.IsNullOrWhiteSpace(clause.Column))
            .Select(clause =>
                $"{QuoteIdentifier(FindMatchingColumn(columns, clause.Column!))} {(clause.Direction == SortDirection.Descending ? "DESC" : "ASC")}"));

    public static List<WhereClause> BuildPrimaryKeyClauses(
        IReadOnlyList<PrimaryKeyColumn> primaryKeys,
        string table,
        Dictionary<string, object> row)
    {
        var keys = primaryKeys
            .Where(pk => string.Equals(pk.Table, table, StringComparison.OrdinalIgnoreCase))
            .OrderBy(pk => pk.Ordinal)
            .ToList();

        if (keys.Count == 0)
            return [];

        var clauses = new List<WhereClause>();

        foreach (var key in keys)
        {
            if (!row.TryGetValue(key.Column, out var value) || value is null or DBNull)
                return [];

            clauses.Add(new WhereClause { Column = key.Column, Value = value.ToString() });
        }

        return clauses;
    }
}