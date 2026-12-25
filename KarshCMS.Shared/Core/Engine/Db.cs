using System.Data.Common;
using Microsoft.Data.Sqlite;
using MySqlConnector;
using Npgsql;

namespace KarshCMS.Core.Engine;

/// <summary>Loosely typed value conversions shared by the whole engine.</summary>
public static class Val
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    public static string Str(object? v) => v switch
    {
        null or DBNull => "",
        string s => s,
        bool b => b ? "1" : "0",
        decimal d => d.ToString("0.####", Inv),
        double d => ((decimal)d).ToString("0.####", Inv),
        float d => ((decimal)d).ToString("0.####", Inv),
        DateTime d => d.ToString("yyyy-MM-ddTHH:mm", Inv),
        IFormattable f => f.ToString(null, Inv),
        _ => v.ToString() ?? ""
    };

    public static decimal Dec(object? v) => v switch
    {
        null or DBNull => 0m,
        decimal d => d,
        double d => (decimal)d,
        long l => l,
        int i => i,
        bool b => b ? 1 : 0,
        _ => decimal.TryParse(Str(v).Replace(",", ""), NumberStyles.Any, Inv, out var r) ? r : 0m
    };

    public static long Lng(object? v) => v switch
    {
        null or DBNull => 0,
        long l => l,
        int i => i,
        _ => (long)Dec(v)
    };

    public static bool Bool(object? v) => v switch
    {
        null or DBNull => false,
        bool b => b,
        string s => s is not ("" or "0" or "false" or "off" or "no"),
        _ => Dec(v) != 0
    };
}

/// <summary>A database record: case-insensitive column → value map with typed readers.</summary>
public sealed class Row : Dictionary<string, object?>
{
    public Row() : base(StringComparer.OrdinalIgnoreCase) { }
    public Row(IEnumerable<KeyValuePair<string, object?>> src) : base(StringComparer.OrdinalIgnoreCase)
    {
        foreach (var kv in src) this[kv.Key] = kv.Value;
    }
    public object? Get(string k) => TryGetValue(k, out var v) && v is not DBNull ? v : null;
    public string S(string k) => Val.Str(Get(k));
    public long L(string k) => Val.Lng(Get(k));
    public decimal D(string k) => Val.Dec(Get(k));
    public bool B(string k) => Val.Bool(Get(k));
    public bool Has(string k) => S(k) != "";
}

public enum DbKind { Sqlite, SqlServer, MySql, Postgres }

/// <summary>
/// Thin database layer. SQL uses {table} for prefixed table names (as Drupal does) and [column] for quoting,
/// so the same statement runs on SQLite, SQL Server, MySQL/MariaDB and PostgreSQL.
/// </summary>
public sealed class Db(DbKind kind, string connectionString, string prefix)
{
    /// <summary>Set by the web project and the Windows app. Microsoft's SQL Server driver doesn't run on phones.</summary>
    public static (Func<string, DbConnection> Open, Func<string, string, string, string, string> Build)? SqlServer;
    public DbKind Kind { get; } = kind;
    public string Prefix { get; } = prefix;
    public string Text => connectionString;

    /// <summary>The open transaction, and the rows already read in it, so rules and totals don't read the same product again and again.</summary>
    private sealed record Ambient(DbConnection Con, DbTransaction Tx) { public readonly Dictionary<(string, long), Row> Seen = []; public int Points; public readonly HashSet<string> Touched = new(StringComparer.OrdinalIgnoreCase); }
    private readonly AsyncLocal<Ambient?> _ambient = new();

    /// <summary>One connection for everything a request asks, instead of fetching and resetting one for each question.</summary>
    private sealed class Session { public DbConnection? Con; public int Busy; public bool Closed; public int Asked; public long Ticks; }
    private readonly AsyncLocal<Session?> _session = new();
    public sealed class Work(Action end, Func<(int, double)> cost) : IDisposable, IAsyncDisposable
    {
        /// <summary>How many statements ran, and how many milliseconds they took together.</summary>
        public (int Asked, double Ms) Cost => cost();
        public void Dispose() => end();
        public ValueTask DisposeAsync() { end(); return ValueTask.CompletedTask; }
    }
    /// <summary>Starts a piece of work that shares one connection. Statements that run side by side still get their own.</summary>
    public Work Share()
    {
        var s = new Session(); _session.Value = s;
        return new Work(() => { s.Closed = true; if (Interlocked.CompareExchange(ref s.Busy, 1, 0) == 0) { s.Con?.Dispose(); s.Con = null; } }, () => (s.Asked, s.Ticks * 1000.0 / System.Diagnostics.Stopwatch.Frequency));
    }
    private async Task<T> With<T>(Func<DbConnection, Task<T>> body)
    {
        if (_session.Value is { Closed: false } s && Interlocked.CompareExchange(ref s.Busy, 1, 0) == 0)
        {
            var from = System.Diagnostics.Stopwatch.GetTimestamp();
            try
            {
                if (s.Con is { State: not System.Data.ConnectionState.Open }) { s.Con.Dispose(); s.Con = null; }
                s.Con ??= await OpenAsync(); return await body(s.Con);
            }
            finally
            {
                s.Asked++; s.Ticks += System.Diagnostics.Stopwatch.GetTimestamp() - from;
                // The request may have ended while this was running.
                if (s.Closed) { s.Con?.Dispose(); s.Con = null; } else Volatile.Write(ref s.Busy, 0);
            }
        }
        await using var own = await OpenAsync(); return await body(own);
    }

    /// <summary>Tells the site which table was written, so that what it remembered about it is dropped.</summary>
    public Action<string>? Wrote;
    /// <summary>Gets every statement that changed the tables themselves, after it ran.</summary>
    public Action<string>? Changed;
    private static readonly Regex WroteRx = new(@"^\s*(?:UPDATE|INSERT\s+INTO|DELETE\s+FROM)\s+\{(\w+)\}", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    // MySQL on the same computer is reached fastest by number, without encryption, and without a reset for every use: the CMS leaves nothing behind in a connection.
    private readonly string _fast = Faster(kind, connectionString);
    private bool _plain;
    private static string Faster(DbKind kind, string con)
    {
        try
        {
            if (kind == DbKind.MySql)
            {
                var b = new MySqlConnectionStringBuilder(con) { ConnectionReset = false, Pooling = true, MaximumPoolSize = 100, ConnectionIdleTimeout = 600, AllowPublicKeyRetrieval = true, UseCompression = false };
                if (b.Server.ToLowerInvariant() is "localhost" or "127.0.0.1" or "::1" or ".") { if (b.Server != "::1") b.Server = "127.0.0.1"; b.SslMode = MySqlSslMode.None; }
                return b.ConnectionString;
            }
            if (kind == DbKind.Postgres) return new NpgsqlConnectionStringBuilder(con) { NoResetOnClose = true, ConnectionIdleLifetime = 600, MaxAutoPrepare = 200 }.ConnectionString;
        }
        catch (ArgumentException) { /* an unusual connection string is used as it is */ }
        return con;
    }

    private DbConnection Create(string connectionString) => Kind switch
    {
        DbKind.SqlServer => (SqlServer ?? throw new UserError("SQL Server can't be used on this device. Choose SQLite, MySQL or PostgreSQL.")).Open(connectionString),
        DbKind.MySql => new MySqlConnection(connectionString),
        DbKind.Postgres => new NpgsqlConnection(connectionString),
        _ => new SqliteConnection(connectionString)
    };

    public async Task<DbConnection> OpenAsync()
    {
        var c = Create(_plain ? connectionString : _fast);
        try { await c.OpenAsync(); }
        catch (DbException) when (!_plain && _fast != connectionString)
        {
            // A server that insists on its own terms gets the connection exactly as it was entered.
            await c.DisposeAsync(); c = Create(connectionString); await c.OpenAsync(); _plain = true;
        }
        if (Kind == DbKind.Sqlite)
        {
            // Connections are pooled and keep these settings, so each one is tuned once.
            if (((SqliteConnection)c).Handle is not { } h || Tuned.TryAdd(h, ""))
            {
                using var p = c.CreateCommand(); p.CommandText = "PRAGMA journal_mode=WAL; PRAGMA busy_timeout=15000; PRAGMA synchronous=NORMAL; PRAGMA temp_store=MEMORY; PRAGMA cache_size=-16000; PRAGMA wal_autocheckpoint=2000;";
                await p.ExecuteNonQueryAsync();
            }
        }
        return c;
    }

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<object, string> Tuned = new();
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, string> _sql = new();
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<Type, System.Reflection.PropertyInfo[]> Props = new();
    private static readonly Regex TableRx = new(@"\{(\w+)\}", RegexOptions.Compiled);
    private static readonly Regex ColRx = new(@"\[(\w+)\]", RegexOptions.Compiled);

    public string Q(string ident) => Kind switch
    {
        DbKind.SqlServer => "[" + ident + "]",
        DbKind.MySql => "`" + ident + "`",
        _ => "\"" + ident + "\""
    };

    /// <summary>The same statement for this database. Remembered, because the application repeats the same few hundred.</summary>
    public string Sql(string sql) { if (_sql.TryGetValue(sql, out var done)) return done; if (_sql.Count > 5000) _sql.Clear(); return _sql[sql] = Translate(sql); }
    private string Translate(string sql) => ColRx.Replace(TableRx.Replace(sql, m => Q(Prefix + m.Groups[1].Value).Replace("[", "\u0001").Replace("]", "\u0002")),
        m => Q(m.Groups[1].Value)).Replace('\u0001', '[').Replace('\u0002', ']');

    private DbCommand Cmd(DbConnection c, DbTransaction? tx, string sql, object? args)
    {
        var cmd = c.CreateCommand();
        cmd.CommandText = Sql(sql);
        cmd.Transaction = tx;
        if (args is IEnumerable<KeyValuePair<string, object?>> map)
            foreach (var kv in map) Add(cmd, kv.Key, kv.Value);
        else if (args != null)
            foreach (var p in Props.GetOrAdd(args.GetType(), t => t.GetProperties())) Add(cmd, p.Name, p.GetValue(args));
        return cmd;
    }

    private static void Add(DbCommand cmd, string name, object? v)
    {
        var p = cmd.CreateParameter();
        p.ParameterName = "@" + name;
        p.Value = v switch { null => DBNull.Value, bool b => b ? 1L : 0L, int i => (long)i, _ => v };
        cmd.Parameters.Add(p);
    }

    private async Task<T> Run<T>(string sql, object? args, Func<DbCommand, Task<T>> body)
    {
        if (_ambient.Value is { } a)
        {
            using var cmd = Cmd(a.Con, a.Tx, sql, args);
            return await body(cmd);
        }
        return await With(async con => { using var one = Cmd(con, null, sql, args); return await body(one); });
    }

    // ---- answers already known ------------------------------------------------------------------
    // What a statement returned is remembered until one of its tables is written. A server that is far away is then asked once, not for every page.
    private sealed record Kept(object? Value, long Epoch, long[] Seen, DateTime Until);
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, Kept> _kept = new();
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, long> _writes = new(StringComparer.OrdinalIgnoreCase);
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, string[]> _reads = new();
    private long _epoch;
    private static readonly int Most = OperatingSystem.IsAndroid() || OperatingSystem.IsIOS() ? 800 : 5000;

    /// <summary>The tables a statement reads, or none when its answer mustn't be remembered.</summary>
    private string[] Reads(string sql)
    {
        if (_reads.TryGetValue(sql, out var t)) return t; if (_reads.Count > 5000) _reads.Clear(); var s = sql.TrimStart();
        t = !s.StartsWith("SELECT", StringComparison.OrdinalIgnoreCase) || Regex.IsMatch(s, @"FOR UPDATE|UPDLOCK|RAND\(|RANDOM\(|LAST_INSERT|CURRENT_|NOW\(", RegexOptions.IgnoreCase) ? [] : TableRx.Matches(s).Select(m => m.Groups[1].Value).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        return _reads[sql] = t;
    }
    private static string KeyOf(string sql, object? args)
    {
        if (args == null) return sql; var b = new StringBuilder(sql); void Add(string n, object? v) => b.Append('\u0001').Append(n).Append('=').Append(v?.GetType().Name).Append(':').Append(Val.Str(v));
        if (args is IEnumerable<KeyValuePair<string, object?>> map) foreach (var kv in map) Add(kv.Key, kv.Value); else foreach (var p in Props.GetOrAdd(args.GetType(), t => t.GetProperties())) Add(p.Name, p.GetValue(args)); return b.ToString();
    }
    private async Task<T> Keep<T>(string sql, object? args, Func<Task<T>> read, Func<T, T> copy, Func<T, bool> small)
    {
        var tables = Reads(sql); var a = _ambient.Value; if (tables.Length == 0 || a != null && tables.Any(a.Touched.Contains)) return await read();
        var key = (typeof(T) == typeof(object) ? "1" : "") + KeyOf(sql, args); var epoch = Interlocked.Read(ref _epoch); var seen = tables.Select(t => _writes.GetValueOrDefault(t)).ToArray();
        if (_kept.TryGetValue(key, out var k) && k.Epoch == epoch && k.Until > DateTime.UtcNow && k.Seen.AsSpan().SequenceEqual(seen)) return copy((T)k.Value!);
        var v = await read(); if (a != null || !small(v)) return v;
        if (_kept.Count >= Most) { foreach (var old in _kept.Where(x => x.Value.Until < DateTime.UtcNow || x.Value.Epoch != epoch).Select(x => x.Key).ToList()) _kept.TryRemove(old, out _); if (_kept.Count >= Most) _kept.Clear(); }
        _kept[key] = new(copy(v), epoch, seen, DateTime.UtcNow.AddMinutes(5)); return v;
    }
    private void Touch(string table) { _writes.AddOrUpdate(table, 1, (_, n) => n + 1); _ambient.Value?.Touched.Add(table); Wrote?.Invoke(table); }

    public Task<List<Row>> Query(string sql, object? args = null) => Keep(sql, args, () => Ask(sql, args), l => l.ConvertAll(r => new Row(r)), l => l.Count <= 1000);
    private Task<List<Row>> Ask(string sql, object? args) => Run(sql, args, async cmd =>
    {
        var list = new List<Row>();
        await using var r = await cmd.ExecuteReaderAsync();
        var names = Enumerable.Range(0, r.FieldCount).Select(r.GetName).ToArray();
        while (await r.ReadAsync())
        {
            var row = new Row();
            for (var i = 0; i < names.Length; i++) row[names[i]] = r.IsDBNull(i) ? null : r.GetValue(i);
            list.Add(row);
        }
        return list;
    });

    public async Task<Row?> One(string sql, object? args = null) => (await Query(sql, args)).FirstOrDefault();

    public Task<object?> Scalar(string sql, object? args = null) => Keep(sql, args, () => AskOne(sql, args), v => v, _ => true);
    private Task<object?> AskOne(string sql, object? args) => Run(sql, args, async cmd =>
    {
        var v = await cmd.ExecuteScalarAsync();
        return v is DBNull ? null : v;
    });

    public async Task<int> Exec(string sql, object? args = null)
    {
        _ambient.Value?.Seen.Clear(); if (sql.Contains("DROP TABLE", StringComparison.OrdinalIgnoreCase)) _schema = null; var n = await Run(sql, args, cmd => cmd.ExecuteNonQueryAsync()); if (SchemaScripts.Is(sql)) Changed?.Invoke(Sql(sql));
        if (WroteRx.Match(sql) is { Success: true } m) Touch(m.Groups[1].Value); else Interlocked.Increment(ref _epoch); return n;
    }

    /// <summary>One record by its number. Inside a transaction it is read once and remembered; with hold, nobody else can change it until the transaction ends.</summary>
    public async Task<Row?> Load(string table, long id, bool hold = false)
    {
        var a = _ambient.Value; if (a != null && !hold && a.Seen.TryGetValue((table, id), out var seen)) return new Row(seen); var held = a != null && hold;
        var sql = $"SELECT * FROM {{{table}}}{(held && Kind == DbKind.SqlServer ? " WITH (UPDLOCK,ROWLOCK)" : "")} WHERE [id]=@id{(held && Kind is DbKind.MySql or DbKind.Postgres && held ? " FOR UPDATE" : "")}"; var r = hold ? (await Ask(sql, new { id })).FirstOrDefault() : await One(sql, new { id }); if (a != null && r != null) a.Seen[(table, id)] = new Row(r); return r;
    }
    public bool InTx => _ambient.Value != null;

    /// <summary>Adds many rows with the same columns in a few statements.</summary>
    public async Task InsertMany(string table, List<Row> rows)
    {
        if (rows.Count == 0) return; var cols = rows[0].Keys.ToList(); var size = Math.Max(1, Math.Min(500, (Kind == DbKind.SqlServer ? 2000 : 30000) / cols.Count));
        await Tx(async () => { foreach (var part in rows.Chunk(size)) { var args = new Row(); var vals = part.Select((r, i) => "(" + string.Join(",", cols.Select(c => { args[c + "_" + i] = r.Get(c); return "@" + c + "_" + i; })) + ")").ToList(); await Exec($"INSERT INTO {{{table}}} ({string.Join(",", cols.Select(c => "[" + c + "]"))}) VALUES {string.Join(",", vals)}", args); } });
    }

    public async Task<long> Insert(string table, Row values)
    {
        var cols = values.Keys.ToList();
        var names = string.Join(",", cols.Select(c => "[" + c + "]"));
        var pars = string.Join(",", cols.Select(c => "@" + c));
        var sql = Kind switch
        {
            DbKind.SqlServer => $"INSERT INTO {{{table}}} ({names}) OUTPUT INSERTED.[id] VALUES ({pars})",
            DbKind.Postgres => $"INSERT INTO {{{table}}} ({names}) VALUES ({pars}) RETURNING [id]",
            DbKind.MySql => $"INSERT INTO {{{table}}} ({names}) VALUES ({pars}); SELECT LAST_INSERT_ID()",
            _ => $"INSERT INTO {{{table}}} ({names}) VALUES ({pars}); SELECT last_insert_rowid()"
        };
        var id = Val.Lng(await Scalar(sql, values)); Touch(table); return id;
    }

    public async Task<int> Update(string table, long id, Row values)
    {
        if (values.Count == 0) return 0;
        var set = string.Join(",", values.Keys.Where(k => k != "id").Select(c => $"[{c}]=@{c}"));
        var args = new Row(values) { ["id"] = id };
        _ambient.Value?.Seen.Remove((table, id)); var n = await Run($"UPDATE {{{table}}} SET {set} WHERE [id]=@id", args, cmd => cmd.ExecuteNonQueryAsync()); Touch(table); return n;
    }

    /// <summary>Runs the body in a transaction; nested calls join the outer transaction.</summary>
    public async Task Tx(Func<Task> body)
    {
        if (_ambient.Value != null) { await body(); return; }
        await With(async con => { await InTransaction(con, body); return true; });
    }
    private async Task InTransaction(DbConnection con, Func<Task> body)
    {
        await using var tx = Kind == DbKind.Sqlite ? await con.BeginTransactionAsync() : await con.BeginTransactionAsync(System.Data.IsolationLevel.ReadCommitted);
        var mine = _ambient.Value = new Ambient(con, tx);
        try
        {
            await body();
            await tx.CommitAsync();
        }
        catch
        {
            try { await tx.RollbackAsync(); } catch { /* connection already gone */ }
            throw;
        }
        // Others may have read the old values while this was going on.
        finally { _ambient.Value = null; foreach (var t in mine.Touched) Touch(t); }
    }

    /// <summary>A step inside a larger transaction that can fail alone, such as one row of an import. Without a transaction it simply gets its own.</summary>
    public async Task Point(Func<Task> body)
    {
        if (_ambient.Value is not { } a) { await Tx(body); return; } var name = "p" + ++a.Points; await a.Tx.SaveAsync(name);
        try { await body(); } catch { await a.Tx.RollbackAsync(name); a.Seen.Clear(); throw; }
    }

    public string Limit(int take, int skip = 0) => Kind == DbKind.SqlServer
        ? $" OFFSET {skip} ROWS FETCH NEXT {take} ROWS ONLY"
        : $" LIMIT {take} OFFSET {skip}";

    // ---- schema -------------------------------------------------------------------------------

    public string SqlType(string t) => (t, Kind) switch
    {
        ("pk", DbKind.Sqlite) => "INTEGER PRIMARY KEY AUTOINCREMENT",
        ("pk", DbKind.SqlServer) => "BIGINT IDENTITY(1,1) PRIMARY KEY",
        ("pk", DbKind.MySql) => "BIGINT AUTO_INCREMENT PRIMARY KEY",
        ("pk", _) => "BIGSERIAL PRIMARY KEY",
        ("int", DbKind.Sqlite) => "INTEGER",
        ("int", _) => "BIGINT",
        ("dec", DbKind.Sqlite) => "NUMERIC",
        ("dec", _) => "DECIMAL(18,4)",
        ("text", DbKind.SqlServer) => "NVARCHAR(MAX)",
        ("text", DbKind.MySql) => "LONGTEXT",
        ("text", _) => "TEXT",
        (_, DbKind.Sqlite) => "TEXT",
        (_, DbKind.SqlServer) => "NVARCHAR(255)",
        _ => "VARCHAR(255)"
    };

    /// <summary>Every table with its columns, and every index, read in one go and remembered for a while.</summary>
    private sealed record Shape(Dictionary<string, HashSet<string>> Tables, HashSet<string> Indexes, DateTime At);
    private Shape? _schema;
    private async Task<Shape> Schema(bool fresh = false)
    {
        if (!fresh && _schema is { } have && DateTime.UtcNow - have.At < TimeSpan.FromMinutes(2)) return have;
        var cols = await Query(Kind switch
        {
            DbKind.Sqlite => "SELECT m.name AS t, p.name AS c FROM sqlite_master m, pragma_table_info(m.name) p WHERE m.type IN ('table','view')",
            DbKind.MySql => "SELECT table_name AS t, column_name AS c FROM information_schema.columns WHERE table_schema=DATABASE()",
            DbKind.Postgres => "SELECT table_name AS t, column_name AS c FROM information_schema.columns WHERE table_schema=current_schema()",
            _ => "SELECT table_name AS t, column_name AS c FROM information_schema.columns WHERE table_schema=SCHEMA_NAME()"
        });
        var idx = await Query(Kind switch
        {
            DbKind.Sqlite => "SELECT name AS i FROM sqlite_master WHERE type='index'",
            DbKind.MySql => "SELECT DISTINCT index_name AS i FROM information_schema.statistics WHERE table_schema=DATABASE()",
            DbKind.Postgres => "SELECT indexname AS i FROM pg_indexes WHERE schemaname=current_schema()",
            _ => "SELECT name AS i FROM sys.indexes WHERE name IS NOT NULL"
        });
        var d = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
        foreach (var r in cols) { var t = r.S("t"); if (!t.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase)) continue; t = t[Prefix.Length..]; if (!d.TryGetValue(t, out var l)) d[t] = l = new(StringComparer.OrdinalIgnoreCase); l.Add(r.S("c")); }
        return _schema = new(d, idx.Select(r => r.S("i")).ToHashSet(StringComparer.OrdinalIgnoreCase), DateTime.UtcNow);
    }

    /// <summary>Column names of a table, or null when it does not exist.</summary>
    public async Task<HashSet<string>?> Columns(string table) => (await Schema()).Tables.GetValueOrDefault(table);

    /// <summary>How many records each table holds, asked in a few statements.</summary>
    public async Task<Dictionary<string, long>> Counts(IEnumerable<string> tables)
    {
        var have = (await Schema()).Tables; var d = new Dictionary<string, long>();
        foreach (var part in tables.Where(t => have.ContainsKey(t) && Regex.IsMatch(t, @"^\w+$")).Distinct().Chunk(50)) foreach (var r in await Query(string.Join(" UNION ALL ", part.Select(t => $"SELECT '{t}' AS t, COUNT(*) AS n FROM {{{t}}}")))) d[r.S("t")] = r.L("n");
        return d;
    }

    private List<string>? _making;
    /// <summary>Collects the new tables of the body and makes them together, twenty at a time.</summary>
    public async Task Together(Func<Task> body)
    {
        if (_making != null) { await body(); return; } var all = _making = [];
        try { await body(); } finally { _making = null; }
        try { foreach (var part in all.Chunk(20)) await Exec(string.Join(";\n", part)); } catch { _schema = null; throw; }
    }

    private string IndexName(string table, string cols) { var n = $"ix_{Prefix}{table}_{cols.Replace("+", "_")}"; return n.Length <= 60 ? n : n[..48] + "_" + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(n)))[..10].ToLowerInvariant(); }

    /// <summary>Creates a table with its indexes, or adds the columns and indexes it misses. Never drops anything. An index over several columns is written a+b.</summary>
    public async Task Ensure(string table, IEnumerable<(string Name, string Type)> cols, IEnumerable<string>? index = null)
    {
        var shape = await Schema(); var list = cols.ToList(); var want = (index ?? []).Distinct().ToList(); string Keys(string i) => string.Join(",", i.Split('+').Select(x => $"[{x}]"));
        if (!shape.Tables.TryGetValue(table, out var have))
        {
            var body = string.Join(", ", list.Select(c => $"[{c.Name}] {SqlType(c.Type)}"));
            // One statement for the table and its indexes: the server writes to disk once instead of once for each.
            if (_making is { } all) { all.Add(Kind == DbKind.MySql ? $"CREATE TABLE {{{table}}} ({body}{string.Concat(want.Select(i => $", KEY `{IndexName(table, i)}` ({Keys(i)})"))})" : $"CREATE TABLE {{{table}}} ({body})" + string.Concat(want.Select(i => $";\nCREATE INDEX [{IndexName(table, i)}] ON {{{table}}} ({Keys(i)})"))); }
            else if (Kind == DbKind.MySql) await Exec($"CREATE TABLE {{{table}}} ({body}{string.Concat(want.Select(i => $", KEY `{IndexName(table, i)}` ({Keys(i)})"))})");
            else await Exec($"CREATE TABLE {{{table}}} ({body})" + string.Concat(want.Select(i => $";\nCREATE INDEX [{IndexName(table, i)}] ON {{{table}}} ({Keys(i)})")));
            shape.Tables[table] = list.Select(c => c.Name).ToHashSet(StringComparer.OrdinalIgnoreCase); foreach (var i in want) shape.Indexes.Add(IndexName(table, i)); return;
        }
        var add = list.Where(c => !have.Contains(c.Name)).ToList(); string Col((string Name, string Type) c) => $"[{c.Name}] {SqlType(c.Type)}";
        var keys = want.Where(i => !shape.Indexes.Contains(IndexName(table, i)) && !shape.Indexes.Contains($"ix_{Prefix}{table}_{i}")).ToList();
        // On a site in use the new indexes are added afterwards, so nobody waits for them.
        if (Later is { } later && keys.Count > 0) { var wait = keys; later.Enqueue(() => AddKeys(table, wait)); keys = []; }
        if (Kind == DbKind.MySql) { var parts = add.Select(c => "ADD COLUMN " + Col(c)).Concat(keys.Select(i => $"ADD KEY `{IndexName(table, i)}` ({Keys(i)})")).ToList(); if (parts.Count > 0) await Exec($"ALTER TABLE {{{table}}} {string.Join(", ", parts)}"); }
        else
        {
            foreach (var c in add) await Exec($"ALTER TABLE {{{table}}} ADD {(Kind == DbKind.SqlServer ? "" : "COLUMN ")}{Col(c)}");
            foreach (var i in keys) await Exec($"CREATE INDEX [{IndexName(table, i)}] ON {{{table}}} ({Keys(i)})");
        }
        foreach (var c in add) have.Add(c.Name); foreach (var i in keys) shape.Indexes.Add(IndexName(table, i));
    }
    /// <summary>While this is set, indexes for tables that already exist are put here instead of being made at once.</summary>
    public Queue<Func<Task>>? Later;
    private async Task AddKeys(string table, List<string> keys)
    {
        string Keys(string i) => string.Join(",", i.Split('+').Select(x => $"[{x}]"));
        if (Kind == DbKind.MySql) await Exec($"ALTER TABLE {{{table}}} {string.Join(", ", keys.Select(i => $"ADD KEY `{IndexName(table, i)}` ({Keys(i)})"))}");
        else foreach (var i in keys) await Exec($"CREATE INDEX [{IndexName(table, i)}] ON {{{table}}} ({Keys(i)})");
    }

    public Task Ensure(string table, string spec, params string[] index) =>
        Ensure(table, spec.Split(',').Select(p => p.Trim().Split(':')).Select(p => (p[0], p.Length > 1 ? p[1] : "str")), index);

    public static string Build(DbKind kind, string server, string port, string database, string user, string password) => kind switch
    {
        DbKind.SqlServer => (SqlServer ?? throw new UserError("SQL Server can't be used on this device. Choose SQLite, MySQL or PostgreSQL.")).Build(port is "" or "1433" ? server : server + "," + port, database, user, password),
        DbKind.MySql => new MySqlConnectionStringBuilder
        {
            Server = server, Port = uint.TryParse(port, out var p) ? p : 3306, Database = database, UserID = user, Password = password, CharacterSet = "utf8mb4", AllowPublicKeyRetrieval = true, ConnectionTimeout = 10
        }.ConnectionString,
        DbKind.Postgres => new NpgsqlConnectionStringBuilder
        {
            Host = server, Port = int.TryParse(port, out var p) ? p : 5432, Database = database, Username = user, Password = password, MaxAutoPrepare = 200, Timeout = 10
        }.ConnectionString,
        _ => new SqliteConnectionStringBuilder { DataSource = database, DefaultTimeout = 30 }.ConnectionString
    };

    /// <summary>Creates the database itself when the server allows it.</summary>
    public static async Task CreateDatabase(DbKind kind, string server, string port, string database, string user, string password)
    {
        if (kind == DbKind.Sqlite) return;
        if (!Regex.IsMatch(database, @"^\w+$")) throw new UserError("The database name can only contain letters, numbers and underscores.");
        var admin = new Db(kind, Build(kind, server, port, kind switch { DbKind.SqlServer => "master", DbKind.Postgres => "postgres", _ => "" }, user, password), "");
        var sql = kind switch
        {
            DbKind.SqlServer => $"IF DB_ID('{database}') IS NULL CREATE DATABASE [{database}]",
            DbKind.MySql => $"CREATE DATABASE IF NOT EXISTS [{database}] CHARACTER SET utf8mb4",
            _ => $"CREATE DATABASE [{database}]"
        };
        if (kind == DbKind.Postgres && await admin.Scalar("SELECT 1 FROM pg_database WHERE datname=@d", new { d = database }) != null) return;
        await admin.Exec(sql);
    }
}

/// <summary>An error whose message is safe and useful to show to the person using the site.</summary>
public sealed class UserError(string message) : Exception(message);
public sealed class Forbidden() : Exception("Access denied");
public sealed class NotFound() : Exception("Not found");
