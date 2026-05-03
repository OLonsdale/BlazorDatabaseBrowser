namespace DatabaseBrowser.Services;

public class BrowserPersistenceService(LocalStorageService localStorage)
{
    const string StorageKey = "databaseBrowser.persistence.v1";

    public async ValueTask<BrowserPersistenceState> LoadAsync()
    {
        return await localStorage.GetItemAsync<BrowserPersistenceState>(StorageKey) ?? new BrowserPersistenceState();
    }

    public async ValueTask SaveAsync(BrowserPersistenceState state)
    {
        await localStorage.SetItemAsync(StorageKey, state);
    }
}

public class BrowserPersistenceState
{
    public string? LastDatabase { get; set; }
    public Dictionary<string, DatabasePersistenceState> Databases { get; set; } = [];
    public string? LastTable { get; set; }
    public Dictionary<string, List<string>> HiddenColumns { get; set; } = [];
    public Dictionary<string, TablePersistenceState> Tables { get; set; } = [];
    public Dictionary<string, Dictionary<string, ColumnPersistenceState>> Columns { get; set; } = [];
}

public class DatabasePersistenceState
{
    public string? LastTable { get; set; }
    public Dictionary<string, List<string>> HiddenColumns { get; set; } = [];
    public Dictionary<string, TablePersistenceState> Tables { get; set; } = [];
}

public class ColumnPersistenceState
{
    public Dictionary<string, string> Aliases { get; set; } = [];
    public PersistedRelationOverride? RelationOverride { get; set; }
}

public class PersistedRelationOverride
{
    public string ToTable { get; set; } = "";
    public string ToColumn { get; set; } = "";
    public string Reason { get; set; } = "Manual override";
}

public class TablePersistenceState
{
    public List<PersistedWhereClause> WhereClauses { get; set; } = [new()];
    public List<PersistedSortClause> SortClauses { get; set; } = [new()];
}

public class PersistedWhereClause
{
    public string Connector { get; set; } = "And";
    public string? Column { get; set; }
    public string Operator { get; set; } = "Equals";
    public string? Value { get; set; }
}

public class PersistedSortClause
{
    public string? Column { get; set; }
    public string Direction { get; set; } = "Ascending";
}