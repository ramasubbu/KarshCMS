using System.Collections;
using System.Collections.Concurrent;
using System.Data;
using System.Data.Common;
using System.Diagnostics.CodeAnalysis;
using Microsoft.Data.Sqlite;

namespace KarshCMS.Core.Products.Sql;

// The applications were written for MySQL, against tables with short names. These classes carry the names of the MySQL driver's
// classes, so the applications' own code stays as it is, but they work on the CMS's database: every table gets the CMS prefix and
// the product's short form, and on phones and computers without a server the same statements run on SQLite.

/// <summary>Knows which site and which product a connection string of an application stands for.</summary>
public static class AppDatabase
{
    private static readonly ConcurrentDictionary<string, (Site Site, string Prefix)> Known = new();
    private static readonly ConcurrentDictionary<string, SemaphoreSlim> Locks = new();
    private static readonly ConcurrentDictionary<string, bool> Done = new();

    /// <summary>The connection string to give to an application. It holds no password.</summary>
    public static string For(Site site, string shortName)
    {
        var key = $"karsh={site.Config.Host};{shortName}"; Known[key] = (site, site.Db.Prefix + shortName + "_"); return key;
    }
    internal static (Site Site, string Prefix) Find(string connection) => Known.TryGetValue(connection, out var s) ? s : throw new UserError("Open this product from KarshCMS.");

    /// <summary>Creates an application's tables once. Tables that are there are kept. Lists of the same name that an earlier version of the module made are kept too, under the name {table}_old.</summary>
    public static async Task Prepare(Site site, string shortName, string[] tables, Func<Task> create)
    {
        if (site.Db.Kind is not (DbKind.MySql or DbKind.Sqlite)) throw new UserError("This product works on MySQL and SQLite. The rest of the site can stay on this database.");
        var key = For(site, shortName); var id = key + site.Db.Prefix; if (Done.ContainsKey(id)) return; var gate = Locks.GetOrAdd(id, _ => new(1, 1)); await gate.WaitAsync();
        try
        {
            if (Done.ContainsKey(id)) return;
            await using (var c = new MySqlConnection(key))
            {
                await c.OpenAsync();
                foreach (var t in tables)
                {
                    var cols = await Columns(c, site.Db.Prefix + shortName + "_" + t); if (!cols.Contains("published") || !cols.Contains("alias")) continue;
                    var to = $"{site.Db.Prefix}{shortName}_{t}_old"; if ((await Columns(c, to)).Count > 0) to += Passwords.Random(2);
                    await using var x = c.Raw.CreateCommand(); x.CommandText = $"ALTER TABLE `{site.Db.Prefix}{shortName}_{t}` RENAME TO `{to}`"; await x.ExecuteNonQueryAsync(); site.Db.Changed?.Invoke(x.CommandText);
                }
            }
            await create(); Done[id] = true;
        }
        finally { gate.Release(); }
    }

    private static async Task<HashSet<string>> Columns(MySqlConnection c, string table)
    {
        await using var x = c.Raw.CreateCommand(); var p = x.CreateParameter(); p.ParameterName = "@t"; p.Value = table; x.Parameters.Add(p);
        x.CommandText = c.Lite ? "SELECT name FROM pragma_table_info(@t)" : "SELECT COLUMN_NAME FROM information_schema.columns WHERE TABLE_SCHEMA=DATABASE() AND TABLE_NAME=@t";
        var l = new HashSet<string>(StringComparer.OrdinalIgnoreCase); await using var r = await x.ExecuteReaderAsync(); while (await r.ReadAsync()) l.Add(r.GetString(0)); return l;
    }
}

public sealed class MySqlConnection(string connectionString) : DbConnection
{
    private readonly (Site Site, string Prefix) _at = AppDatabase.Find(connectionString);
    private DbConnection? _in;
    internal DbConnection Raw => _in ?? throw new InvalidOperationException("The connection is closed.");
    internal bool Lite => _at.Site.Db.Kind == DbKind.Sqlite;
    /// <summary>Changes to tables go into the site's schema script.</summary>
    internal void Record(string sql) { if (SchemaScripts.Is(sql)) _at.Site.Db.Changed?.Invoke(sql); }
    internal string Text(string sql) => Dialect.Translate(sql, _at.Prefix, Lite);

    [AllowNull] public override string ConnectionString { get => connectionString; set { } }
    public override string Database => _in?.Database ?? "";
    public override string DataSource => "KarshCMS";
    public override string ServerVersion => _in?.ServerVersion ?? "";
    public override ConnectionState State => _in?.State ?? ConnectionState.Closed;
    public override void ChangeDatabase(string databaseName) { }
    public override async Task OpenAsync(CancellationToken stop) { if (_in != null) return; var c = await _at.Site.Db.OpenAsync().ConfigureAwait(false); if (c is SqliteConnection s) Dialect.Teach(s); _in = c; }
    public override void Open() => Task.Run(() => OpenAsync(CancellationToken.None)).GetAwaiter().GetResult();
    public override void Close() { _in?.Dispose(); _in = null; }
    public override async Task CloseAsync() { if (_in != null) await _in.DisposeAsync(); _in = null; }
    protected override void Dispose(bool disposing) { if (disposing) Close(); base.Dispose(disposing); }
    public override async ValueTask DisposeAsync() { await CloseAsync(); GC.SuppressFinalize(this); }

    protected override DbTransaction BeginDbTransaction(IsolationLevel level) => new MySqlTransaction(this, Lite ? Raw.BeginTransaction() : Raw.BeginTransaction(level));
    public new MySqlTransaction BeginTransaction() => (MySqlTransaction)BeginDbTransaction(IsolationLevel.Unspecified);
    public new MySqlTransaction BeginTransaction(IsolationLevel level) => (MySqlTransaction)BeginDbTransaction(level);
    public new async ValueTask<MySqlTransaction> BeginTransactionAsync(CancellationToken stop = default) => new(this, await Raw.BeginTransactionAsync(stop));
    public new async ValueTask<MySqlTransaction> BeginTransactionAsync(IsolationLevel level, CancellationToken stop = default) => new(this, Lite ? await Raw.BeginTransactionAsync(stop) : await Raw.BeginTransactionAsync(level, stop));
    protected override DbCommand CreateDbCommand() => new MySqlCommand("", this);
    public new MySqlCommand CreateCommand() => new("", this);
}

public sealed class MySqlTransaction(MySqlConnection con, DbTransaction inner) : DbTransaction
{
    internal DbTransaction Raw => inner;
    public new MySqlConnection Connection => con;
    protected override DbConnection DbConnection => con;
    public override IsolationLevel IsolationLevel => inner.IsolationLevel;
    public override void Commit() => inner.Commit();
    public override void Rollback() => inner.Rollback();
    public override Task CommitAsync(CancellationToken stop = default) => inner.CommitAsync(stop);
    public override Task RollbackAsync(CancellationToken stop = default) => inner.RollbackAsync(stop);
    protected override void Dispose(bool disposing) { if (disposing) inner.Dispose(); base.Dispose(disposing); }
    public override async ValueTask DisposeAsync() { await inner.DisposeAsync(); GC.SuppressFinalize(this); }
}

public sealed class MySqlParameter : DbParameter
{
    public MySqlParameter() { }
    public MySqlParameter(string name, object? value) { ParameterName = name; Value = value; }
    public override DbType DbType { get; set; } = DbType.String;
    public override ParameterDirection Direction { get; set; } = ParameterDirection.Input;
    public override bool IsNullable { get; set; }
    [AllowNull] public override string ParameterName { get; set; } = "";
    public override int Size { get; set; }
    [AllowNull] public override string SourceColumn { get; set; } = "";
    public override bool SourceColumnNullMapping { get; set; }
    public override object? Value { get; set; }
    public override void ResetDbType() { }
}

public sealed class MySqlParameterCollection : DbParameterCollection
{
    private readonly List<MySqlParameter> _l = [];
    private static MySqlParameter As(object v) => v as MySqlParameter ?? (v is DbParameter p ? new(p.ParameterName, p.Value) : throw new ArgumentException("Not a parameter."));
    private static string Bare(string n) => n.TrimStart('@', '?', ':');
    public MySqlParameter AddWithValue(string name, object? value) { var p = new MySqlParameter(name, value); _l.Add(p); return p; }
    public MySqlParameter Add(MySqlParameter p) { _l.Add(p); return p; }
    public override int Add(object value) { _l.Add(As(value)); return _l.Count - 1; }
    public override void AddRange(Array values) { foreach (var v in values) Add(v); }
    public override int Count => _l.Count;
    public override object SyncRoot => _l;
    public override void Clear() => _l.Clear();
    public override bool Contains(object value) => _l.Contains(value);
    public override bool Contains(string value) => IndexOf(value) >= 0;
    public override void CopyTo(Array array, int index) => ((ICollection)_l).CopyTo(array, index);
    public override IEnumerator GetEnumerator() => _l.GetEnumerator();
    public override int IndexOf(object value) => _l.IndexOf((MySqlParameter)value);
    public override int IndexOf(string name) => _l.FindIndex(p => Bare(p.ParameterName).Equals(Bare(name), StringComparison.OrdinalIgnoreCase));
    public override void Insert(int index, object value) => _l.Insert(index, As(value));
    public override void Remove(object value) => _l.Remove((MySqlParameter)value);
    public override void RemoveAt(int index) => _l.RemoveAt(index);
    public override void RemoveAt(string name) => _l.RemoveAt(IndexOf(name));
    public new MySqlParameter this[int i] { get => _l[i]; set => _l[i] = value; }
    public new MySqlParameter this[string n] { get => _l[IndexOf(n)]; set => _l[IndexOf(n)] = value; }
    protected override DbParameter GetParameter(int index) => _l[index];
    protected override DbParameter GetParameter(string name) => _l[IndexOf(name)];
    protected override void SetParameter(int index, DbParameter value) => _l[index] = As(value);
    protected override void SetParameter(string name, DbParameter value) => _l[IndexOf(name)] = As(value);
}

public sealed class MySqlCommand : DbCommand
{
    public MySqlCommand() { }
    public MySqlCommand(string? sql, MySqlConnection? con = null, MySqlTransaction? tx = null) { CommandText = sql ?? ""; Connection = con; Transaction = tx; }
    [AllowNull] public override string CommandText { get; set; } = "";
    public override int CommandTimeout { get; set; } = 60;
    public override CommandType CommandType { get; set; } = CommandType.Text;
    public override bool DesignTimeVisible { get; set; }
    public override UpdateRowSource UpdatedRowSource { get; set; }
    public new MySqlConnection? Connection { get; set; }
    public new MySqlTransaction? Transaction { get; set; }
    public new MySqlParameterCollection Parameters { get; } = new();
    /// <summary>The number given to the last row that this command added.</summary>
    public long LastInsertedId { get; private set; }
    protected override DbConnection? DbConnection { get => Connection; set => Connection = (MySqlConnection?)value; }
    protected override DbTransaction? DbTransaction { get => Transaction; set => Transaction = (MySqlTransaction?)value; }
    protected override DbParameterCollection DbParameterCollection => Parameters;
    protected override DbParameter CreateDbParameter() => new MySqlParameter();
    public override void Cancel() { }
    public override void Prepare() { }

    private DbCommand Make()
    {
        var con = Connection ?? throw new InvalidOperationException("The command has no connection."); var c = con.Raw.CreateCommand(); c.CommandTimeout = CommandTimeout; c.Transaction = Transaction?.Raw; c.CommandText = con.Text(CommandText);
        foreach (MySqlParameter p in Parameters) { var q = c.CreateParameter(); q.ParameterName = p.ParameterName.StartsWith('@') ? p.ParameterName : "@" + p.ParameterName; q.Value = Value(p.Value, con.Lite); c.Parameters.Add(q); }
        return c;
    }
    private static object Value(object? v, bool lite) => v switch
    {
        null => DBNull.Value, Enum e => Convert.ToInt64(e), Guid g => g.ToString(), JsonNode n => n.ToJsonString(),
        decimal d when lite => (double)d, bool b when lite => b ? 1L : 0L, DateTimeOffset o => o.UtcDateTime, DateOnly d when lite => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), DateTime t when lite => t.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture), TimeSpan t when lite => t.ToString(@"hh\:mm\:ss", CultureInfo.InvariantCulture), TimeOnly t when lite => t.ToString("HH:mm:ss", CultureInfo.InvariantCulture), _ => v
    };
    private async Task After(DbCommand c)
    {
        if (c is MySqlConnector.MySqlCommand m) LastInsertedId = m.LastInsertedId;
        else if (CommandText.Contains("INSERT", StringComparison.OrdinalIgnoreCase)) { await using var x = Connection!.Raw.CreateCommand(); x.Transaction = Transaction?.Raw; x.CommandText = "SELECT last_insert_rowid()"; LastInsertedId = Val.Lng(await x.ExecuteScalarAsync()); }
    }
    public override int ExecuteNonQuery() => Task.Run(() => ExecuteNonQueryAsync()).GetAwaiter().GetResult();
    public override object? ExecuteScalar() => Task.Run(() => ExecuteScalarAsync()).GetAwaiter().GetResult();
    protected override DbDataReader ExecuteDbDataReader(CommandBehavior behavior) => Task.Run(() => ExecuteDbDataReaderAsync(behavior, CancellationToken.None)).GetAwaiter().GetResult();
    public override async Task<int> ExecuteNonQueryAsync(CancellationToken stop)
    {
        await using var c = Make(); if (string.IsNullOrWhiteSpace(c.CommandText)) return 0;
        try { var n = await c.ExecuteNonQueryAsync(stop); Connection?.Record(c.CommandText); await After(c); return n; } catch (DbException e) when (e is not MySqlException) { throw new MySqlException(e); }
    }
    public override async Task<object?> ExecuteScalarAsync(CancellationToken stop)
    {
        // Read through the reader, so that dates and yes/no values come back as such.
        await using var r = await ExecuteDbDataReaderAsync(CommandBehavior.Default, stop);
        do { if (await r.ReadAsync(stop)) return r.GetValue(0); } while (await r.NextResultAsync(stop)); return null;
    }
    protected override async Task<DbDataReader> ExecuteDbDataReaderAsync(CommandBehavior behavior, CancellationToken stop)
    {
        var c = Make(); try { return new MySqlDataReader(await c.ExecuteReaderAsync(behavior & ~CommandBehavior.CloseConnection, stop), c, Connection!.Lite); } catch (DbException e) when (e is not MySqlException) { await c.DisposeAsync(); throw new MySqlException(e); }
    }
    public new async Task<MySqlDataReader> ExecuteReaderAsync(CancellationToken stop = default) => (MySqlDataReader)await ExecuteDbDataReaderAsync(CommandBehavior.Default, stop);
    public new async Task<MySqlDataReader> ExecuteReaderAsync(CommandBehavior behavior, CancellationToken stop = default) => (MySqlDataReader)await ExecuteDbDataReaderAsync(behavior, stop);
    public new MySqlDataReader ExecuteReader() => (MySqlDataReader)ExecuteDbDataReader(CommandBehavior.Default);
}

public sealed class MySqlException(DbException e) : DbException(e.Message, e)
{
    /// <summary>MySQL's number for the fault. SQLite's faults that the applications ask about are given the same numbers.</summary>
    public int Number { get; } = e is MySqlConnector.MySqlException m ? m.Number : e is SqliteException { SqliteErrorCode: 19 } s ? s.Message.Contains("UNIQUE") ? 1062 : s.Message.Contains("FOREIGN") ? 1452 : 1048 : e.Message.Contains("no such table") ? 1146 : e.Message.Contains("duplicate column") ? 1060 : e.Message.Contains("already exists") ? 1061 : 0;
    public new MySqlErrorCode ErrorCode => (MySqlErrorCode)Number;
}
public enum MySqlErrorCode { None = 0, DuplicateFieldName = 1060, DuplicateKeyName = 1061, DuplicateKeyEntry = 1062, NoSuchTable = 1146, UnknownDatabase = 1049, AccessDenied = 1045, LockDeadlock = 1213, LockWaitTimeout = 1205, NoReferencedRow2 = 1452, RowIsReferenced2 = 1451, UnableToConnectToHost = 1042 }

/// <summary>Reads rows. SQLite keeps only text and numbers, so dates, amounts and yes/no values are turned back into what the column says.</summary>
public sealed class MySqlDataReader(DbDataReader r, DbCommand c, bool lite) : DbDataReader
{
    private enum As { Same, Date, Money, Flag, Int, Time }
    private As[]? _as;
    private As Kind(int i)
    {
        if (!lite) return As.Same;
        if (_as == null) { _as = new As[r.FieldCount]; for (var x = 0; x < _as.Length; x++) { var t = r.GetDataTypeName(x).ToUpperInvariant(); _as[x] = t == "TIME" ? As.Time : t.StartsWith("DATE") || t.StartsWith("TIMESTAMP") ? As.Date : t.StartsWith("DECIMAL") || t.StartsWith("NUMERIC") ? As.Money : t == "BOOLEAN" ? As.Flag : t.StartsWith("INT") && t != "INTEGER" ? As.Int : As.Same; } }
        return _as[i];
    }
    public override object GetValue(int i)
    {
        var v = r.GetValue(i); if (!lite || v is DBNull) return v;
        return Kind(i) switch
        {
            As.Date => v is string s && DateTime.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : v,
            As.Time => TimeSpan.TryParse(Val.Str(v), CultureInfo.InvariantCulture, out var at) ? at : v, As.Money => Val.Dec(v), As.Flag => Val.Lng(v) != 0, As.Int => v is long n && n is >= int.MinValue and <= int.MaxValue ? (int)n : v, _ => v
        };
    }
    public override Type GetFieldType(int i) => Kind(i) switch { As.Date => typeof(DateTime), As.Time => typeof(TimeSpan), As.Money => typeof(decimal), As.Flag => typeof(bool), As.Int => typeof(int), _ => r.GetFieldType(i) };
    public override T GetFieldValue<T>(int i) => GetValue(i) is T t ? t : r.GetFieldValue<T>(i);
    public override int GetValues(object[] values) { var n = Math.Min(values.Length, r.FieldCount); for (var i = 0; i < n; i++) values[i] = GetValue(i); return n; }
    public override object this[int i] => GetValue(i);
    public override object this[string n] => GetValue(r.GetOrdinal(n));
    public override int Depth => r.Depth;
    public override int FieldCount => r.FieldCount;
    public override bool HasRows => r.HasRows;
    public override bool IsClosed => r.IsClosed;
    public override int RecordsAffected => r.RecordsAffected;
    public override bool GetBoolean(int i) => Val.Lng(r.GetValue(i) is bool b ? b ? 1L : 0L : r.GetValue(i)) != 0;
    public override byte GetByte(int i) => (byte)Val.Lng(r.GetValue(i));
    public override long GetBytes(int i, long from, byte[]? to, int at, int n) => r.GetBytes(i, from, to, at, n);
    public override char GetChar(int i) => r.GetChar(i);
    public override long GetChars(int i, long from, char[]? to, int at, int n) => r.GetChars(i, from, to, at, n);
    public override string GetDataTypeName(int i) => r.GetDataTypeName(i);
    public override DateTime GetDateTime(int i) => GetValue(i) is DateTime d ? d : DateTime.Parse(Val.Str(r.GetValue(i)), CultureInfo.InvariantCulture);
    public override decimal GetDecimal(int i) => Val.Dec(r.GetValue(i));
    public override double GetDouble(int i) => Convert.ToDouble(r.GetValue(i), CultureInfo.InvariantCulture);
    public override float GetFloat(int i) => (float)GetDouble(i);
    public override Guid GetGuid(int i) => Guid.Parse(Val.Str(r.GetValue(i)));
    public override short GetInt16(int i) => (short)Val.Lng(r.GetValue(i));
    public override int GetInt32(int i) => (int)Val.Lng(r.GetValue(i) is bool b ? b ? 1L : 0L : r.GetValue(i));
    public override long GetInt64(int i) => Val.Lng(r.GetValue(i) is bool b ? b ? 1L : 0L : r.GetValue(i));
    public override string GetName(int i) => r.GetName(i);
    public override int GetOrdinal(string n) => r.GetOrdinal(n);
    public override string GetString(int i) => lite ? Val.Str(r.GetValue(i)) : r.GetString(i);
    public bool IsDBNull(string n) => r.IsDBNull(r.GetOrdinal(n));
    public string GetString(string n) => GetString(r.GetOrdinal(n));
    public int GetInt32(string n) => GetInt32(r.GetOrdinal(n));
    public long GetInt64(string n) => GetInt64(r.GetOrdinal(n));
    public bool GetBoolean(string n) => GetBoolean(r.GetOrdinal(n));
    public decimal GetDecimal(string n) => GetDecimal(r.GetOrdinal(n));
    public double GetDouble(string n) => GetDouble(r.GetOrdinal(n));
    public DateTime GetDateTime(string n) => GetDateTime(r.GetOrdinal(n));
    public override bool IsDBNull(int i) => r.IsDBNull(i);
    public override bool Read() => r.Read();
    public override Task<bool> ReadAsync(CancellationToken stop) => r.ReadAsync(stop);
    public override bool NextResult() { _as = null; return r.NextResult(); }
    public override Task<bool> NextResultAsync(CancellationToken stop) { _as = null; return r.NextResultAsync(stop); }
    public override IEnumerator GetEnumerator() => new DbEnumerator(this);
    public override void Close() { r.Close(); c.Dispose(); }
    protected override void Dispose(bool disposing) { if (disposing) { r.Dispose(); c.Dispose(); } base.Dispose(disposing); }
    public override async ValueTask DisposeAsync() { await r.DisposeAsync(); await c.DisposeAsync(); GC.SuppressFinalize(this); }
}

/// <summary>Turns a MySQL statement with short table names into one for the CMS's database.</summary>
public static class Dialect
{
    private static readonly ConcurrentDictionary<(string, string, bool), string> Seen = new();
    private const RegexOptions I = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
    private static readonly Regex Strings = new(@"'(?:[^'\\]|\\.|'')*'|""(?:[^""\\]|\\.|"""")*""|--[^\n]*|/\*.*?\*/", I | RegexOptions.Singleline | RegexOptions.Compiled);
    private static readonly Regex Names = new(@"(?<!\b(?:ON|KEY|FOR)\s+|\b(?:EXTRACT|TRIM)\s*\(\s*(?:\w+\s+)?(?:\S+\s+)?)\b(FROM|JOIN|INTO|UPDATE|(?:CREATE|ALTER|DROP|TRUNCATE)\s+TABLE(?:\s+IF\s+(?:NOT\s+)?EXISTS)?|REFERENCES|INSERT\s+IGNORE\s+INTO|RENAME\s+TO|COLUMNS\s+FROM|INDEX\s+FROM)(\s+)(`?)(?!IF\b|SELECT\b)([A-Za-z_]\w*)\3(?!\s*[.(]|\w)", I | RegexOptions.Compiled);
    private static readonly Regex Into = new(@"\b(INTO|(?:CREATE)\s+TABLE(?:\s+IF\s+NOT\s+EXISTS)?|REFERENCES)(\s+)(`?)(?!IF\b|SELECT\b)([A-Za-z_]\w*)\3(?=\s*\()", I | RegexOptions.Compiled);
    private static readonly Regex On = new(@"(\bCREATE\s+(?:UNIQUE\s+)?INDEX\s+(?:IF\s+NOT\s+EXISTS\s+)?`?\w+`?\s+ON\s+)(`?)(\w+)\2", I | RegexOptions.Compiled);

    public static string Translate(string sql, string prefix, bool lite)
    {
        if (Seen.TryGetValue((sql, prefix, lite), out var done)) return done; if (Seen.Count > 5000) Seen.Clear();
        // Texts are set aside first, so that nothing inside them is changed.
        var texts = new List<string>(); var s = Strings.Replace(sql, m => { if (m.Value[0] is '-' or '/') return " "; texts.Add(m.Value); return $"\u0001{texts.Count - 1}\u0002"; });
        var with = Regex.Matches(s, @"(?:\bWITH\s+(?:RECURSIVE\s+)?|,\s*)`?(\w+)`?\s*(?:\([^)]*\))?\s+AS\s*\(", I).Select(m => m.Groups[1].Value).ToHashSet(StringComparer.OrdinalIgnoreCase); var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        string Put(string n) { if (with.Contains(n) || n.Equals("dual", StringComparison.OrdinalIgnoreCase) || n.Equals("select", StringComparison.OrdinalIgnoreCase)) return n; used.Add(n); return "`\u0004" + prefix + n + "`"; } // the mark says: already done
        s = On.Replace(s, m => m.Groups[1].Value + Put(m.Groups[3].Value)); s = Into.Replace(s, m => m.Groups[1].Value + m.Groups[2].Value + Put(m.Groups[4].Value)); s = Names.Replace(s, m => m.Groups[1].Value + m.Groups[2].Value + Put(m.Groups[4].Value));
        if (used.Count > 0) { s = Regex.Replace(s, $@"(?<![\w.`])`?({string.Join("|", used.Select(Regex.Escape))})`?\.(?=[\w`*])", m => "`" + prefix + m.Groups[1].Value + "`.", I); s = s.Replace("\u0004", ""); }
        s = Regex.Replace(s, @"\bCONSTRAINT\s+`?(\w+)`?", m => $"CONSTRAINT `{Short(prefix + m.Groups[1].Value)}`", I);
        s = Regex.Replace(s, @"`?\binformation_schema`?\s*\.\s*`?(tables|columns|statistics)`?", m => Schema(m.Groups[1].Value.ToLowerInvariant(), prefix, lite), I);
        if (lite) s = Lite(s, prefix, texts);
        s = Regex.Replace(s, "\u0001(\\d+)\u0002", m => { var t = texts[int.Parse(m.Groups[1].Value)]; return lite ? Text(t) : t; });
        return Seen[(sql, prefix, lite)] = s;
    }

    private static string Short(string n) => n.Length <= 60 ? n : n[..48] + "_" + (n.Aggregate(17u, (h, c) => h * 31 + c) % 1000000);
    /// <summary>MySQL's backslashes become what SQLite reads: a doubled quote and the characters themselves.</summary>
    private static string Text(string t)
    {
        var q = t[0]; var b = new StringBuilder("'"); for (var i = 1; i < t.Length - 1; i++) { var c = t[i]; if (c == '\\' && i + 1 < t.Length - 1) { c = t[++i] switch { 'n' => '\n', 'r' => '\r', 't' => '\t', '0' => '\0', var x => x }; if (t[i] is '%' or '_') b.Append('\\'); } else if (c == q && t[i + 1] == q) i++; b.Append(c == '\'' ? "''" : c.ToString()); }
        return b.Append('\'').ToString();
    }
    private static string Schema(string what, string prefix, bool lite)
    {
        var n = prefix.Length + 1; var like = prefix.Replace("_", "\\_");
        if (!lite) return $"(SELECT {(what == "tables" ? "TABLE_SCHEMA,SUBSTRING(TABLE_NAME," + n + ") AS TABLE_NAME" : what == "columns" ? "TABLE_SCHEMA,SUBSTRING(TABLE_NAME," + n + ") AS TABLE_NAME,COLUMN_NAME,DATA_TYPE,COLUMN_TYPE,IS_NULLABLE,CHARACTER_MAXIMUM_LENGTH,ORDINAL_POSITION,COLUMN_KEY,EXTRA" : "TABLE_SCHEMA,SUBSTRING(TABLE_NAME," + n + ") AS TABLE_NAME,INDEX_NAME,COLUMN_NAME,NON_UNIQUE,SEQ_IN_INDEX")} FROM information_schema.{what} WHERE TABLE_SCHEMA=DATABASE() AND TABLE_NAME LIKE '{like}%') kc_schema";
        var t = $"substr(m.name,{n}) AS TABLE_NAME"; var w = $"m.type='table' AND m.name LIKE '{like}%' ESCAPE '\\'";
        return what switch
        {
            "tables" => $"(SELECT 'main' AS TABLE_SCHEMA,{t} FROM sqlite_master m WHERE {w}) kc_schema",
            "columns" => $"(SELECT 'main' AS TABLE_SCHEMA,{t},p.name AS COLUMN_NAME,lower(p.type) AS DATA_TYPE,lower(p.type) AS COLUMN_TYPE,CASE p.\"notnull\" WHEN 1 THEN 'NO' ELSE 'YES' END AS IS_NULLABLE,NULL AS CHARACTER_MAXIMUM_LENGTH,p.cid+1 AS ORDINAL_POSITION,CASE WHEN p.pk>0 THEN 'PRI' ELSE '' END AS COLUMN_KEY,'' AS EXTRA FROM sqlite_master m JOIN pragma_table_info(m.name) p WHERE {w}) kc_schema",
            _ => $"(SELECT 'main' AS TABLE_SCHEMA,{t},replace(l.name,m.name||'_','') AS INDEX_NAME,x.name AS COLUMN_NAME,1-l.\"unique\" AS NON_UNIQUE,x.seqno+1 AS SEQ_IN_INDEX FROM sqlite_master m JOIN pragma_index_list(m.name) l JOIN pragma_index_info(l.name) x WHERE {w}) kc_schema"
        };
    }

    // ---- SQLite ------------------------------------------------------------------------------------------------
    private static string Lite(string s, string prefix, List<string> texts)
    {
        var parts = Split(s, ';').Select(x => x.Trim()).Where(x => x != "").Select(x =>
        {
            if (Regex.IsMatch(x, @"^CREATE\s+TABLE", I)) return Table(x);
            if (Regex.IsMatch(x, @"^ALTER\s+TABLE", I)) return Alter(x);
            if (Regex.Match(x, @"^CREATE\s+(UNIQUE\s+)?INDEX\s+(?:IF\s+NOT\s+EXISTS\s+)?`?(\w+)`?\s+ON\s+`(\w+)`\s*(.*)$", I | RegexOptions.Singleline) is { Success: true } m) return Index(m.Groups[3].Value, m.Groups[2].Value, m.Groups[4].Value, m.Groups[1].Success);
            if (Regex.IsMatch(x, @"^(SET\s+(NAMES|SESSION|GLOBAL|FOREIGN_KEY_CHECKS|SQL_MODE|@@)|CREATE\s+DATABASE|USE\s|LOCK\s+TABLES|UNLOCK)", I)) return "SELECT 1 WHERE 0";
            return Query(Regex.Replace(x, @"^TRUNCATE\s+TABLE", "DELETE FROM", I));
        });
        return string.Join(";\n", parts);
    }

    private static string Query(string s)
    {
        string R(string p, string to) => s = Regex.Replace(s, p, to, I);
        R(@"\bINSERT\s+IGNORE\b", "INSERT OR IGNORE"); R(@"\bLAST_INSERT_ID\s*\(\s*\)", "last_insert_rowid()"); R(@"\s+FOR\s+UPDATE\b(\s+(SKIP\s+LOCKED|NOWAIT))?", ""); R(@"\s+LOCK\s+IN\s+SHARE\s+MODE\b", ""); R(@"<=>", " IS "); R(@"\bSTRAIGHT_JOIN\b", "JOIN"); R(@"\bCROSS\s+JOIN\b", "JOIN");
        R(@"\bBINARY\s+(?=[@`\w])", ""); R(@"\bCOLLATE\s+utf8\w*", "COLLATE NOCASE"); R(@"\bIF\s*\(", "IIF("); R(@"\b(LEFT|RIGHT)\s*\(", "kc_$1("); R(@"\bGREATEST\s*\(", "max("); R(@"\bLEAST\s*\(", "min("); R(@"\bAS\s+(SIGNED|UNSIGNED)(\s+INTEGER)?\s*\)", "AS INTEGER)"); R(@"\bAS\s+CHAR(\s*\(\d+\))?\s*\)", "AS TEXT)"); R(@"\bAS\s+DATE\s*\)", "AS TEXT)");
        R(@"\bEXTRACT\s*\(\s*(\w+)\s+FROM\s+", "kc_part('$1',"); R(@"\b(CURRENT_TIMESTAMP|UTC_TIMESTAMP|NOW|LOCALTIMESTAMP|SYSDATE)\s*\(\s*\d*\s*\)", "$1()"); R(@"\bCURRENT_TIMESTAMP\s*\(\)", "NOW()"); R(@"\bCURRENT_TIMESTAMP\b(?!\()", "NOW()"); R(@"\bCURRENT_DATE\s*(\(\s*\))?", "CURDATE()");
        s = Regex.Replace(s, @"\bGROUP_CONCAT\s*\(\s*(?:DISTINCT\s+)?([\w.`]+)(?:\s+ORDER\s+BY\s+([\w.`]+))?(?:\s+(?:ASC|DESC))?(?:\s+SEPARATOR\s+(\S+?))?\s*\)", m => $"kc_join({m.Groups[1].Value},{(m.Groups[2].Success ? m.Groups[2].Value : m.Groups[1].Value)},{(m.Groups[3].Success ? m.Groups[3].Value : "','")})", I);
        // DATE_ADD(x, INTERVAL n DAY) and x - INTERVAL n DAY
        for (var guard = 0; guard < 20 && Regex.Match(s, @"\b(DATE_ADD|DATE_SUB|ADDDATE|SUBDATE)\s*\(", I) is { Success: true } m; guard++)
        {
            var end = Close(s, m.Index + m.Length - 1); if (end < 0) break; var a = Split(s[(m.Index + m.Length)..end], ','); var iv = Regex.Match(a[^1].Trim(), @"^INTERVAL\s+(.+?)\s+(\w+)$", I | RegexOptions.Singleline); if (!iv.Success) break;
            var minus = m.Groups[1].Value.Contains("SUB", StringComparison.OrdinalIgnoreCase) ? "-" : ""; s = s[..m.Index] + $"kc_add({string.Join(",", a[..^1])},{minus}({iv.Groups[1].Value}),'{iv.Groups[2].Value.ToUpperInvariant()}')" + s[(end + 1)..];
        }
        s = Regex.Replace(s, @"((?:[\w`.]+\s*\(\s*\))|[@\w`.]+)\s*([+-])\s*INTERVAL\s+([@\w`.]+|\([^)]*\))\s+(\w+)", m => $"kc_add({m.Groups[1].Value},{(m.Groups[2].Value == "-" ? "-" : "")}({m.Groups[3].Value}),'{m.Groups[4].Value.ToUpperInvariant()}')", I);
        s = Regex.Replace(s, @"\bTIMESTAMPDIFF\s*\(\s*(\w+)\s*,", "kc_diff('$1',", I);
        if (Regex.Match(s, @"\bON\s+DUPLICATE\s+KEY\s+UPDATE\b", I) is { Success: true } d) s = s[..d.Index] + (Regex.IsMatch(s[..d.Index], @"\bSELECT\b", I) && !Regex.IsMatch(s[..d.Index], @"\bWHERE\b", I) ? " WHERE true " : "") + "ON CONFLICT DO UPDATE SET " + Regex.Replace(s[(d.Index + d.Length)..], @"\bVALUES\s*\(\s*(`?\w+`?)\s*\)", "excluded.$1", I);
        // UPDATE a JOIN b ON x SET y WHERE z
        if (Regex.Match(s, @"^\s*UPDATE\s+(`\w+`)\s+(?:AS\s+)?(\w+)\s+(?:INNER\s+)?JOIN\s+(`\w+`(?:\s+(?:AS\s+)?\w+)?)\s+ON\s+(.+?)\s+SET\s+(.+?)(?:\s+WHERE\s+(.+))?$", I | RegexOptions.Singleline) is { Success: true } j)
            s = $"UPDATE {j.Groups[1].Value} AS {j.Groups[2].Value} SET {Regex.Replace(j.Groups[5].Value, $@"(^|,)\s*{j.Groups[2].Value}\.(`?\w+`?\s*=)", "$1 $2", I)} FROM {j.Groups[3].Value} WHERE ({j.Groups[4].Value}){(j.Groups[6].Success ? $" AND ({j.Groups[6].Value})" : "")}";
        if (Regex.Match(s, @"^\s*(UPDATE|DELETE\s+FROM)\b.*?(\s+(ORDER\s+BY\s+[^()]*)?LIMIT\s+\d+\s*)$", I | RegexOptions.Singleline) is { Success: true } lim) s = s[..lim.Groups[2].Index];
        if (Regex.Match(s, @"^\s*SHOW\s+COLUMNS\s+FROM\s+`(\w+)`(?:\s+LIKE\s+(\S+))?", I) is { Success: true } sc) s = $"SELECT name AS Field,type AS Type FROM pragma_table_info('{sc.Groups[1].Value}'){(sc.Groups[2].Success ? " WHERE name LIKE " + sc.Groups[2].Value : "")}";
        return s;
    }

    private static string Table(string s)
    {
        var open = s.IndexOf('('); var end = open < 0 ? -1 : Close(s, open); if (end < 0) return s; var name = Regex.Match(s[..open], "`(\\w+)`\\s*$").Groups[1].Value;
        var body = Split(s[(open + 1)..end], ',').Select(x => x.Trim()).Where(x => x != "").ToList(); var cols = new List<string>(); var after = new List<string>(); var auto = "";
        foreach (var c in body) if (Regex.Match(c, @"^`?(\w+)`?\s.*\bAUTO_INCREMENT\b", I | RegexOptions.Singleline) is { Success: true } a) auto = a.Groups[1].Value;
        foreach (var c in body)
        {
            if (Regex.Match(c, @"^PRIMARY\s+KEY\s*\((.*)\)", I | RegexOptions.Singleline) is { Success: true } pk) { if (auto == "" || pk.Groups[1].Value.Contains(',')) cols.Add(auto == "" ? $"PRIMARY KEY ({Bare(pk.Groups[1].Value)})" : $"UNIQUE ({Bare(pk.Groups[1].Value)})"); continue; }
            if (Regex.Match(c, @"^(UNIQUE)\s*(?:KEY|INDEX)?\s*`?(\w*)`?\s*\((.*)\)", I | RegexOptions.Singleline) is { Success: true } u) { cols.Add($"UNIQUE ({Bare(u.Groups[3].Value)})"); continue; }
            if (Regex.Match(c, @"^(FULLTEXT|SPATIAL)\b", I).Success) continue;
            if (Regex.Match(c, @"^(?:KEY|INDEX)\s*`?(\w*)`?\s*(\(.*\))", I | RegexOptions.Singleline) is { Success: true } k) { after.Add(Index(name, k.Groups[1].Value == "" ? "ix" + after.Count : k.Groups[1].Value, k.Groups[2].Value, false)); continue; }
            cols.Add(Regex.IsMatch(c, @"^(CONSTRAINT|FOREIGN|CHECK)\b", I) ? Regex.Replace(c, @"^CONSTRAINT\s+`\w+`\s+UNIQUE\s*(KEY|INDEX)?\s*(`?\w+`?)?\s*\(", "UNIQUE (", I) : Column(c));
        }
        return s[..open] + "(" + string.Join(",\n", cols) + ")" + string.Concat(after.Select(x => ";\n" + x));
    }
    private static string Bare(string cols) => Regex.Replace(cols, @"\(\d+\)", "");
    private static string Index(string table, string name, string cols, bool unique) => $"CREATE {(unique ? "UNIQUE " : "")}INDEX IF NOT EXISTS `{table}_{name}` ON `{table}` {Bare(cols)}";
    private static string Column(string c)
    {
        if (Regex.IsMatch(c, @"\bAUTO_INCREMENT\b", I)) return Regex.Match(c, @"^`?\w+`?").Value + " INTEGER PRIMARY KEY AUTOINCREMENT";
        c = Regex.Replace(c, @"\bON\s+UPDATE\s+CURRENT_TIMESTAMP(\s*\(\d*\))?", "", I); c = Regex.Replace(c, @"\b(CHARACTER\s+SET|CHARSET)\s+\w+|\bCOLLATE\s+\w+|\bUNSIGNED\b|\bCOMMENT\s+\u0001\d+\u0002|\bAFTER\s+`?\w+`?|\bFIRST\b", "", I);
        // Dates are kept in the device's own time, like MySQL keeps the server's.
        c = Regex.Replace(c, @"\bDEFAULT\s+(CURRENT_TIMESTAMP|NOW)(\s*\(\d*\))?", "DEFAULT (datetime('now','localtime'))", I); c = Regex.Replace(c, @"\bENUM\s*\([^)]*\)", "VARCHAR(100)", I); c = Regex.Replace(c, @"\bSET\s*\([^)]*\)", "TEXT", I); c = Regex.Replace(c, @"\bJSON\b", "TEXT", I);
        c = Regex.Replace(c, @"\bTINYINT\s*\(\s*1\s*\)|\bBOOL\b", "BOOLEAN", I);
        // Names are compared without looking at capitals, as in MySQL.
        return Regex.Replace(c, @"(?<=^`?\w+`?\s+)(VARCHAR\s*\(\d+\)|CHAR\s*\(\d+\)|(TINY|MEDIUM|LONG)?TEXT)", "$1 COLLATE NOCASE", I);
    }
    private static string Alter(string s)
    {
        var m = Regex.Match(s, @"^ALTER\s+TABLE\s+`(\w+)`\s+(.*)$", I | RegexOptions.Singleline); if (!m.Success) return s; var t = m.Groups[1].Value; var l = new List<string>();
        foreach (var raw in Split(m.Groups[2].Value, ','))
        {
            var x = raw.Trim();
            if (Regex.Match(x, @"^ADD\s+(UNIQUE\s+)?(?:INDEX|KEY)\s+`?(\w+)`?\s*(\(.*\))", I | RegexOptions.Singleline) is { Success: true } i) l.Add(Index(t, i.Groups[2].Value, i.Groups[3].Value, i.Groups[1].Success));
            else if (Regex.IsMatch(x, @"^(MODIFY|CHANGE|ALTER|ENGINE|CONVERT|DEFAULT|ADD\s+(CONSTRAINT|FOREIGN|PRIMARY|FULLTEXT|UNIQUE)|DROP\s+(FOREIGN|PRIMARY|CONSTRAINT)|AUTO_INCREMENT)\b", I)) continue; // SQLite doesn't need it
            else if (Regex.Match(x, @"^DROP\s+(?:INDEX|KEY)\s+`?(\w+)`?", I) is { Success: true } di) l.Add($"DROP INDEX IF EXISTS `{t}_{di.Groups[1].Value}`");
            else if (Regex.Match(x, @"^ADD\s+(?:COLUMN\s+)?(?:IF\s+NOT\s+EXISTS\s+)?(.*)$", I | RegexOptions.Singleline) is { Success: true } a) l.Add($"ALTER TABLE `{t}` ADD COLUMN {Regex.Replace(Column(a.Groups[1].Value), @"DEFAULT \(datetime\('now','localtime'\)\)", "DEFAULT NULL").Replace("NOT NULL DEFAULT NULL", "DEFAULT NULL")}");
            else l.Add($"ALTER TABLE `{t}` {x}");
        }
        return l.Count == 0 ? "SELECT 1 WHERE 0" : string.Join(";\n", l);
    }

    private static int Close(string s, int open) { var d = 0; for (var i = open; i < s.Length; i++) { if (s[i] == '(') d++; else if (s[i] == ')' && --d == 0) return i; } return -1; }
    private static List<string> Split(string s, char at) { var l = new List<string>(); int d = 0, from = 0; for (var i = 0; i < s.Length; i++) { if (s[i] == '(') d++; else if (s[i] == ')') d--; else if (s[i] == at && d == 0) { l.Add(s[from..i]); from = i + 1; } } l.Add(s[from..]); return l; }

    // ---- MySQL's functions, for SQLite ----------------------------------------------------------------------------
    private static DateTime? When(object? v) => DateTime.TryParse(Val.Str(v), CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null;
    private static string Stamp(DateTime d) => d.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
    private static object? Part(string part, object? v) => When(v) is not { } d ? null : (object)(long)(part.ToUpperInvariant() switch { "YEAR" => d.Year, "MONTH" => d.Month, "DAY" => d.Day, "HOUR" => d.Hour, "MINUTE" => d.Minute, "SECOND" => d.Second, "QUARTER" => (d.Month + 2) / 3, "WEEK" => ISOWeek.GetWeekOfYear(d), _ => 0 });
    private static string? Format(object? v, string f)
    {
        if (When(v) is not { } d) return null; string C(string x) => d.ToString(x, CultureInfo.InvariantCulture); var b = new StringBuilder();
        for (var i = 0; i < f.Length; i++) b.Append(f[i] != '%' || i + 1 == f.Length ? f[i].ToString() : f[++i] switch { 'Y' => C("yyyy"), 'y' => C("yy"), 'm' => C("MM"), 'c' => d.Month.ToString(), 'd' => C("dd"), 'e' => d.Day.ToString(), 'H' => C("HH"), 'k' => d.Hour.ToString(), 'h' or 'I' => C("hh"), 'l' => ((d.Hour + 11) % 12 + 1).ToString(), 'i' => C("mm"), 's' or 'S' => C("ss"), 'p' => C("tt"), 'M' => C("MMMM"), 'b' => C("MMM"), 'W' => C("dddd"), 'a' => C("ddd"), 'T' => C("HH:mm:ss"), 'r' => C("hh:mm:ss tt"), 'j' => d.DayOfYear.ToString("000"), 'w' => ((int)d.DayOfWeek).ToString(), 'v' or 'u' or 'V' => ISOWeek.GetWeekOfYear(d).ToString("00"), 'x' or 'X' => ISOWeek.GetYear(d).ToString(), 'f' => C("ffffff"), var x => x.ToString() });
        return b.ToString();
    }
    private static object? Add(object? v, object? n, string unit)
    {
        if (When(v) is not { } d || n is null or DBNull) return null; var by = Convert.ToDouble(n, CultureInfo.InvariantCulture); var day = Val.Str(v).Length <= 10 && unit is "DAY" or "WEEK" or "MONTH" or "YEAR" or "QUARTER";
        d = unit switch { "SECOND" => d.AddSeconds(by), "MINUTE" => d.AddMinutes(by), "HOUR" => d.AddHours(by), "DAY" => d.AddDays(by), "WEEK" => d.AddDays(by * 7), "MONTH" => d.AddMonths((int)by), "QUARTER" => d.AddMonths((int)by * 3), "YEAR" => d.AddYears((int)by), _ => d };
        return day && Val.Str(v).Length <= 10 ? d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : Stamp(d);
    }
    internal static void Teach(SqliteConnection c)
    {
        c.CreateFunction("NOW", () => Stamp(DateTime.Now)); c.CreateFunction("SYSDATE", () => Stamp(DateTime.Now)); c.CreateFunction("LOCALTIMESTAMP", () => Stamp(DateTime.Now)); c.CreateFunction("UTC_TIMESTAMP", () => Stamp(DateTime.UtcNow)); c.CreateFunction("CURDATE", () => DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)); c.CreateFunction("CURTIME", () => DateTime.Now.ToString("HH:mm:ss", CultureInfo.InvariantCulture)); c.CreateFunction("UNIX_TIMESTAMP", () => Site.Now);
        foreach (var p in new[] { "YEAR", "MONTH", "DAY", "HOUR", "MINUTE", "SECOND", "QUARTER", "WEEK" }) c.CreateFunction(p, (object? v) => Part(p, v)); c.CreateFunction("DAYOFMONTH", (object? v) => Part("DAY", v)); c.CreateFunction("DAYOFWEEK", (object? v) => When(v) is { } d ? (object)(long)((int)d.DayOfWeek + 1) : null); c.CreateFunction("WEEKDAY", (object? v) => When(v) is { } d ? (object)(long)(((int)d.DayOfWeek + 6) % 7) : null);
        c.CreateFunction("kc_part", (string p, object? v) => Part(p, v)); c.CreateFunction("DATE_FORMAT", (object? v, string f) => Format(v, f)); c.CreateFunction("DAYNAME", (object? v) => Format(v, "%W")); c.CreateFunction("MONTHNAME", (object? v) => Format(v, "%M")); c.CreateFunction("kc_add", (object? v, object? n, string u) => Add(v, n, u)); c.CreateFunction("LAST_DAY", (object? v) => When(v) is { } d ? new DateTime(d.Year, d.Month, DateTime.DaysInMonth(d.Year, d.Month)).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : null);
        c.CreateFunction("DATEDIFF", (object? a, object? b) => When(a) is { } x && When(b) is { } y ? (object)(long)(x.Date - y.Date).TotalDays : null);
        c.CreateFunction("kc_diff", (string u, object? a, object? b) => When(a) is { } x && When(b) is { } y ? (object)(long)(u.ToUpperInvariant() switch { "SECOND" => (y - x).TotalSeconds, "MINUTE" => (y - x).TotalMinutes, "HOUR" => (y - x).TotalHours, "DAY" => (y - x).TotalDays, "WEEK" => (y - x).TotalDays / 7, "MONTH" => (y.Year - x.Year) * 12 + y.Month - x.Month - (y.Day < x.Day ? 1 : 0), _ => y.Year - x.Year - (y.Month < x.Month || y.Month == x.Month && y.Day < x.Day ? 1 : 0) }) : null);
        c.CreateAggregate("kc_join", (List<(string Text, string Order, string By)>?)null, (List<(string Text, string Order, string By)>? l, string? text, string? order, string by) => { l ??= []; if (text != null && !l.Any(x => x.Text == text)) l.Add((text, order ?? "", by)); return l; }, l => l is { Count: > 0 } ? string.Join(l[0].By, l.OrderBy(x => x.Order, StringComparer.OrdinalIgnoreCase).Select(x => x.Text)) : null);
        c.CreateFunction("CONCAT", (object?[] a) => a.Any(x => x is null or DBNull) ? null : string.Concat(a.Select(Val.Str))); c.CreateFunction("CONCAT_WS", (object?[] a) => a.Length == 0 ? null : string.Join(Val.Str(a[0]), a.Skip(1).Where(x => x is not (null or DBNull)).Select(Val.Str)));
        c.CreateFunction("kc_LEFT", (string? s, long n) => s == null ? null : s[..(int)Math.Clamp(n, 0, s.Length)]); c.CreateFunction("kc_RIGHT", (string? s, long n) => s == null ? null : s[(s.Length - (int)Math.Clamp(n, 0, s.Length))..]); c.CreateFunction("LOCATE", (string? f, string? s) => s == null || f == null ? 0L : s.IndexOf(f, StringComparison.OrdinalIgnoreCase) + 1L); c.CreateFunction("CHAR_LENGTH", (string? s) => s == null ? (long?)null : s.Length);
        c.CreateFunction("LPAD", (string? s, long n, string p) => s == null ? null : s.Length >= n ? s[..(int)n] : s.PadLeft((int)n, p.Length > 0 ? p[0] : ' ')); c.CreateFunction("FIELD", (object?[] a) => (long)Math.Max(0, Array.FindIndex(a, 1, x => a[0] != null && Val.Str(x).Equals(Val.Str(a[0]), StringComparison.OrdinalIgnoreCase)))); c.CreateFunction("FIND_IN_SET", (string? x, string? s) => x == null || s == null ? 0L : Array.IndexOf(s.Split(','), x) + 1L); c.CreateFunction("DATABASE", () => "main"); c.CreateFunction("VERSION", () => "8.0-karshcms"); c.CreateFunction("RAND", () => Random.Shared.NextDouble()); c.CreateFunction("UUID", () => Guid.NewGuid().ToString());
    }
}
