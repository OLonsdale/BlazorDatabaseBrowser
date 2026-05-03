using DatabaseBrowser.Data;
using Microsoft.Data.SqlClient;
using static DatabaseBrowser.Services.DatabaseBrowserQueryBuilder;
using static DatabaseBrowser.Data.Statics;

namespace DatabaseBrowser.Services;

public class DatabaseBrowserService
{
    static readonly Dictionary<(string Table, string Column), (string Table, string Column, string Reason)>
        TableColumnOverrides = new(StringTupleComparer.Instance)
            { [("PurchaseOrders", "DeliveryAddress")] = ("Addresses", "Address", "Manual override") };

    static readonly Dictionary<string, (string Table, string Column, string Reason)> ColumnOverrides =
        new(StringComparer.OrdinalIgnoreCase) { ["DeliveryAddress"] = ("Addresses", "Address", "Column override") };

    public Task<List<string>> LoadDatabases(string connectionString) => Query(connectionString, "master",
        "SELECT name FROM sys.databases ORDER BY name", null, r => r.GetString(0));

    public Task<List<string>> LoadTables(string connectionString, string database) => Query(connectionString, database,
        "SELECT name FROM sys.tables ORDER BY name", null, r => r.GetString(0));

    public Task<List<string>> LoadTableColumns(string connectionString, string database, string table) => Query(
        connectionString, database,
        """ SELECT c.name FROM sys.columns c JOIN sys.tables t ON c.object_id = t.object_id WHERE t.name = @table ORDER BY c.column_id """,
        p => p.AddWithValue("@table", table), r => r.GetString(0));

    public async Task<List<ForeignKey>> LoadForeignKeys(string connectionString, string database)
    {
        var real = await LoadRealForeignKeys(connectionString, database);
        var inferred = await LoadInferredForeignKeys(connectionString, database, real);
        return real.Concat(inferred).GroupBy(RelationKey, StringComparer.OrdinalIgnoreCase)
            .Select(group => group.OrderBy(fk => fk.IsInferred).First()).OrderBy(fk => fk.FromTable)
            .ThenBy(fk => fk.FromColumn).ThenBy(fk => fk.ToTable).ThenBy(fk => fk.ToColumn).ToList();
    }

    Task<List<ForeignKey>> LoadRealForeignKeys(string connectionString, string database) => Query(connectionString,
        database,
        """ SELECT tp.name, cp.name, tr.name, cr.name FROM sys.foreign_keys fk JOIN sys.foreign_key_columns fkc ON fk.object_id = fkc.constraint_object_id JOIN sys.tables tp ON fkc.parent_object_id = tp.object_id JOIN sys.columns cp ON fkc.parent_object_id = cp.object_id AND fkc.parent_column_id = cp.column_id JOIN sys.tables tr ON fkc.referenced_object_id = tr.object_id JOIN sys.columns cr ON fkc.referenced_object_id = cr.object_id AND fkc.referenced_column_id = cr.column_id """,
        null, r => new ForeignKey(r.GetString(0), r.GetString(1), r.GetString(2), r.GetString(3)));

    async Task<List<ForeignKey>> LoadInferredForeignKeys(string connectionString, string database,
        IReadOnlyList<ForeignKey> realForeignKeys)
    {
        var sourceColumns = await LoadBigIntColumns(connectionString, database);
        var targetColumns = await LoadPotentialTargetColumns(connectionString, database);
        var realKeys = realForeignKeys.Select(RelationKey).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var inferred = new List<ForeignKey>();
        foreach (var source in sourceColumns)
        {
            if (realForeignKeys.Any(fk =>
                    fk.FromTable.Equals(source.Table, StringComparison.OrdinalIgnoreCase) &&
                    fk.FromColumn.Equals(source.Column, StringComparison.OrdinalIgnoreCase)))
            {
                continue;
            }

            var relation = InferRelation(source, targetColumns);
            if (relation is null) continue;
            var key = RelationKey(relation);
            if (!realKeys.Contains(key)) inferred.Add(relation);
        }

        return inferred;
    }

    static ForeignKey? InferRelation(TableColumn source, IReadOnlyList<TableColumn> targets)
    {
        if (TableColumnOverrides.TryGetValue((source.Table, source.Column), out var tableColumnOverride))
        {
            return targets.Any(target =>
                target.Table.Equals(tableColumnOverride.Table, StringComparison.OrdinalIgnoreCase) &&
                target.Column.Equals(tableColumnOverride.Column, StringComparison.OrdinalIgnoreCase))
                ? new ForeignKey(source.Table, source.Column, tableColumnOverride.Table, tableColumnOverride.Column,
                    true, tableColumnOverride.Reason)
                : null;
        }

        if (ColumnOverrides.TryGetValue(source.Column, out var columnOverride))
        {
            return targets.Any(target =>
                target.Table.Equals(columnOverride.Table, StringComparison.OrdinalIgnoreCase) &&
                target.Column.Equals(columnOverride.Column, StringComparison.OrdinalIgnoreCase))
                ? new ForeignKey(source.Table, source.Column, columnOverride.Table, columnOverride.Column, true,
                    columnOverride.Reason)
                : null;
        }

        var candidates = targets
            .Where(target => !(target.Table.Equals(source.Table, StringComparison.OrdinalIgnoreCase) &&
                               target.Column.Equals(source.Column, StringComparison.OrdinalIgnoreCase)))
            .Select(target => new { Target = target, Score = GetInferenceScore(source, target) })
            .Where(x => x.Score > 0).OrderByDescending(x => x.Score).ThenBy(x => x.Target.Table)
            .ThenBy(x => x.Target.Column).ToList();
        var best = candidates.FirstOrDefault();
        if (best is null) return null;
        if (candidates.Count > 1 && candidates[1].Score == best.Score) return null;
        return new ForeignKey(source.Table, source.Column, best.Target.Table, best.Target.Column, true,
            GetInferenceReason(source, best.Target, best.Score));
    }

    static int GetInferenceScore(TableColumn source, TableColumn target)
    {
        if (!target.Column.Equals(source.Column, StringComparison.OrdinalIgnoreCase)) return 0;
        if (target.Table.Equals(Pluralize(source.Column), StringComparison.OrdinalIgnoreCase) &&
            target.IsKeyLike) return 100;
        if (target.Table.Equals(source.Column, StringComparison.OrdinalIgnoreCase) && target.IsKeyLike) return 95;
        if (target.Table.Equals(Pluralize(source.Column), StringComparison.OrdinalIgnoreCase)) return 90;
        if (target.Table.Equals(source.Column, StringComparison.OrdinalIgnoreCase)) return 85;
        if (target.IsKeyLike) return 70;
        return 50;
    }

    static string GetInferenceReason(TableColumn source, TableColumn target, int score) => score switch
    {
        >= 100 => "Plural table + matching key column", >= 95 => "Matching table + matching key column",
        >= 90 => "Plural table + matching column", >= 85 => "Matching table + matching column",
        >= 70 => "Matching key column", _ => "Matching column"
    };

    static string Pluralize(string value)
    {
        if (value.EndsWith("y", StringComparison.OrdinalIgnoreCase)) return value[..^1] + "ies";
        if (value.EndsWith("s", StringComparison.OrdinalIgnoreCase)) return value;
        if (value.EndsWith("x", StringComparison.OrdinalIgnoreCase) ||
            value.EndsWith("ch", StringComparison.OrdinalIgnoreCase) ||
            value.EndsWith("sh", StringComparison.OrdinalIgnoreCase))
        {
            return value + "es";
        }

        return value + "s";
    }

    Task<List<TableColumn>> LoadBigIntColumns(string connectionString, string database) => Query(connectionString,
        database,
        """ SELECT t.name, c.name, CAST(0 AS bit) FROM sys.tables t JOIN sys.columns c ON c.object_id = t.object_id JOIN sys.types ty ON ty.user_type_id = c.user_type_id WHERE ty.name = 'bigint' ORDER BY t.name, c.column_id """,
        null, r => new TableColumn(r.GetString(0), r.GetString(1), r.GetBoolean(2)));

    Task<List<TableColumn>> LoadPotentialTargetColumns(string connectionString, string database) => Query(
        connectionString, database,
        """ SELECT t.name, c.name, CAST(CASE WHEN pk.column_id IS NOT NULL OR uq.column_id IS NOT NULL THEN 1 ELSE 0 END AS bit) FROM sys.tables t JOIN sys.columns c ON c.object_id = t.object_id JOIN sys.types ty ON ty.user_type_id = c.user_type_id OUTER APPLY ( SELECT TOP 1 ic.column_id FROM sys.indexes i JOIN sys.index_columns ic ON i.object_id = ic.object_id AND i.index_id = ic.index_id WHERE i.object_id = t.object_id AND i.is_primary_key = 1 AND ic.column_id = c.column_id ) pk OUTER APPLY ( SELECT TOP 1 ic.column_id FROM sys.indexes i JOIN sys.index_columns ic ON i.object_id = ic.object_id AND i.index_id = ic.index_id WHERE i.object_id = t.object_id AND i.is_unique = 1 AND ic.column_id = c.column_id ) uq WHERE ty.name = 'bigint' ORDER BY t.name, c.column_id """,
        null, r => new TableColumn(r.GetString(0), r.GetString(1), r.GetBoolean(2)));

    static string RelationKey(ForeignKey fk) => $"{fk.FromTable}|{fk.FromColumn}|{fk.ToTable}|{fk.ToColumn}";

    public Task<List<PrimaryKeyColumn>> LoadPrimaryKeys(string connectionString, string database) => Query(
        connectionString, database,
        """ SELECT t.name, c.name, ic.key_ordinal FROM sys.key_constraints kc JOIN sys.tables t ON kc.parent_object_id = t.object_id JOIN sys.index_columns ic ON kc.parent_object_id = ic.object_id AND kc.unique_index_id = ic.index_id JOIN sys.columns c ON ic.object_id = c.object_id AND ic.column_id = c.column_id WHERE kc.type = 'PK' ORDER BY t.name, ic.key_ordinal """,
        null, r => new PrimaryKeyColumn(r.GetString(0), r.GetString(1), r.GetByte(2)));

    public async Task<DataNode> LoadTableNode(string connectionString, string database, string table,
        string? baseWhereColumn = null, object? baseWhereValue = null, IReadOnlyList<WhereClause>? clauses = null,
        IReadOnlyList<SortClause>? sortClauses = null)
    {
        var columns = await LoadTableColumns(connectionString, database, table);
        await using var connection = await OpenConnection(connectionString, database);
        await using var cmd = new SqlCommand { Connection = connection };
        var sql = $"SELECT TOP 100 * FROM {QuoteIdentifier(table)}";
        var conditions = new List<string>();
        if (baseWhereColumn is not null)
        {
            conditions.Add($"{QuoteIdentifier(FindMatchingColumn(columns, baseWhereColumn))} = @baseVal");
            cmd.Parameters.AddWithValue("@baseVal", baseWhereValue ?? DBNull.Value);
        }

        var whereSql = BuildWhereSql(clauses ?? [], cmd, columns, "where");
        if (whereSql.Length > 0) conditions.Add($"({whereSql})");
        if (conditions.Count > 0) sql += $" WHERE {string.Join(" AND ", conditions)}";
        var orderSql = BuildOrderBySql(sortClauses ?? [], columns);
        if (orderSql.Length > 0) sql += $" ORDER BY {orderSql}";
        cmd.CommandText = sql;
        var node = await ReadDataNode(table, cmd);
        node.BaseWhereColumn = baseWhereColumn;
        node.BaseWhereValue = baseWhereValue;
        node.QueryWhereClauses = CloneWhereClauses(clauses ?? []);
        node.QuerySortClauses = CloneSortClauses(sortClauses ?? [new()]);
        return node;
    }

    public async Task<DataNode?> LoadRelationNode(string connectionString, string database, RelationDirection direction,
        ForeignKey foreignKey, Dictionary<string, object> row)
    {
        return direction == RelationDirection.Outgoing
            ? await LoadOutgoingRelation(connectionString, database, foreignKey, row)
            : await LoadIncomingRelation(connectionString, database, foreignKey, row);
    }

    public async Task<int> CountRows(string connectionString, string database, string table, string column,
        object? value)
    {
        var sql = $"SELECT COUNT(1) FROM {QuoteIdentifier(table)} WHERE {QuoteIdentifier(column)} = @val";
        var result = await Scalar(connectionString, database, sql, p => p.AddWithValue("@val", value ?? DBNull.Value));
        return Convert.ToInt32(result);
    }

    async Task<DataNode?> LoadOutgoingRelation(string connectionString, string database, ForeignKey fk,
        Dictionary<string, object> row)
    {
        if (!row.TryGetValue(fk.FromColumn, out var value) || IsEmptyRelationValue(value)) return null;
        var child = await LoadTableNode(connectionString, database, fk.ToTable, fk.ToColumn, value);
        SetRelation(child, $"{fk.FromColumn} -> {fk.ToTable}.{fk.ToColumn}{InferredSuffix(fk)}",
            RelationDirection.Outgoing, fk, value);
        return child;
    }

    async Task<DataNode?> LoadIncomingRelation(string connectionString, string database, ForeignKey fk,
        Dictionary<string, object> row)
    {
        if (!row.TryGetValue(fk.ToColumn, out var value) || IsEmptyRelationValue(value)) return null;
        var description = $"{fk.FromTable}.{fk.FromColumn} -> {fk.ToTable}.{fk.ToColumn}{InferredSuffix(fk)}";
        var key = BuildRelationKey(RelationDirection.Incoming, fk, value);
        if (await CountRows(connectionString, database, fk.FromTable, fk.FromColumn, value) is > 100 and var count)
        {
            return new DataNode
            {
                Table = fk.FromTable, Columns = ["Info"],
                Rows = [new Dictionary<string, object> { ["Info"] = $"{count} rows - expand to load" }],
                RelationDescription = description, RelationKey = key, DeferredLoad = async () =>
                {
                    var loaded = await LoadTableNode(connectionString, database, fk.FromTable, fk.FromColumn, value);
                    SetRelation(loaded, description, RelationDirection.Incoming, fk, value);
                    return loaded;
                }
            };
        }

        var child = await LoadTableNode(connectionString, database, fk.FromTable, fk.FromColumn, value);
        SetRelation(child, description, RelationDirection.Incoming, fk, value);
        return child;
    }

    static string InferredSuffix(ForeignKey fk) => fk.IsInferred ? " inferred" : "";

    static void SetRelation(DataNode node, string description, RelationDirection direction, ForeignKey fk, object value)
    {
        node.RelationDescription = description;
        node.RelationKey = BuildRelationKey(direction, fk, value);
    }

    static async Task<DataNode> ReadDataNode(string table, SqlCommand cmd)
    {
        await using var reader = await cmd.ExecuteReaderAsync();
        var columns = reader.GetColumnSchema().Select(c => c.ColumnName).ToList();
        var rows = new List<Dictionary<string, object>>();
        while (await reader.ReadAsync()) rows.Add(columns.ToDictionary(column => column, column => reader[column]));
        return new DataNode { Table = table, Columns = columns, Rows = rows };
    }

    static async Task<List<T>> Query<T>(string connectionString, string database, string sql,
        Action<SqlParameterCollection>? parameters, Func<SqlDataReader, T> map)
    {
        var list = new List<T>();
        await using var connection = await OpenConnection(connectionString, database);
        await using var cmd = new SqlCommand(sql, connection);
        parameters?.Invoke(cmd.Parameters);
        await using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync()) list.Add(map(reader));
        return list;
    }

    static async Task<object?> Scalar(string connectionString, string database, string sql,
        Action<SqlParameterCollection>? parameters)
    {
        await using var connection = await OpenConnection(connectionString, database);
        await using var cmd = new SqlCommand(sql, connection);
        parameters?.Invoke(cmd.Parameters);
        return await cmd.ExecuteScalarAsync();
    }

    static async Task<SqlConnection> OpenConnection(string connectionString, string database)
    {
        var connection = new SqlConnection(connectionString);
        await connection.OpenAsync();
        await connection.ChangeDatabaseAsync(database);
        return connection;
    }

    public async Task LoadIncomingRelationCounts(string connectionString, string database, DataNode node,
        IReadOnlyList<ForeignKey> foreignKeys)
    {
        node.IncomingRelationCounts.Clear();
        if (node.Rows.Count != 1) return;
        var row = node.Rows[0];
        var incomingKeys = foreignKeys.Where(fk => fk.ToTable.Equals(node.Table, StringComparison.OrdinalIgnoreCase))
            .ToList();
        foreach (var fk in incomingKeys)
        {
            if (!row.TryGetValue(fk.ToColumn, out var value) || IsEmptyRelationValue(value)) continue;
            var count = await CountRows(connectionString, database, fk.FromTable, fk.FromColumn, value);
            var key = BuildRelationKey(RelationDirection.Incoming, fk, value);
            node.IncomingRelationCounts[key] = count;
        }
    }
}