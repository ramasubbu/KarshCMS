using System.Data.Common;
using MySqlConnector;

namespace KarshCMS.Core.Engine;

/// <summary>Writes the tables of one site as a .sql file that the database's own tools can run.</summary>
public static class Backup
{
    public sealed record Options(bool Structure, bool Data, bool Replace, bool SkipLogs);
    /// <summary>Records nobody needs back: logs, sign-ins, answers kept from other services. Their tables are still written, empty.</summary>
    private static readonly HashSet<string> Passing = new(StringComparer.OrdinalIgnoreCase) { "watchdog", "sessions", "flood", "api_cache", "accesslog", "password_reset", "layout_draft" };
    private static readonly SemaphoreSlim One = new(1, 1);

    /// <summary>This site's tables, also those of products that are turned off. Tables of other sites in the same database are left out.</summary>
    public static async Task<List<string>> Tables(Site s, DbConnection? con = null)
    {
        await using var own = con == null ? await Connect(s.Db) : null; var use = con ?? own!;
        var all = (await Read(use, s.Db.Kind switch
        {
            DbKind.Sqlite => "SELECT name AS t FROM sqlite_master WHERE type='table' AND name NOT LIKE 'sqlite_%' ORDER BY name",
            DbKind.MySql => "SELECT table_name AS t FROM information_schema.tables WHERE table_schema=DATABASE() AND table_type='BASE TABLE' ORDER BY table_name",
            DbKind.Postgres => "SELECT table_name AS t FROM information_schema.tables WHERE table_schema=current_schema() AND table_type='BASE TABLE' ORDER BY table_name",
            _ => "SELECT table_name AS t FROM information_schema.tables WHERE table_schema=SCHEMA_NAME() AND table_type='BASE TABLE' ORDER BY table_name"
        })).Select(r => r.S("t")).ToList();
        var mine = s.Db.Prefix; var others = s.Manager.All.Where(o => o != s && o.Db.Kind == s.Db.Kind && o.Db.Text == s.Db.Text && o.Db.Prefix.Length > mine.Length && o.Db.Prefix.StartsWith(mine, StringComparison.OrdinalIgnoreCase)).Select(o => o.Db.Prefix).ToList();
        return all.Where(t => t.StartsWith(mine, StringComparison.OrdinalIgnoreCase) && !others.Any(o => t.StartsWith(o, StringComparison.OrdinalIgnoreCase))).ToList();
    }

    /// <summary>Writes the backup to a file. Returns how many tables and records it holds.</summary>
    public static async Task<(int Tables, long Rows)> Write(Site s, string file, Options o)
    {
        if (!await One.WaitAsync(0)) throw new UserError("Another backup is being made. Try again in a moment.");
        try
        {
            await using var con = await Connect(s.Db); await using var w = new StreamWriter(file, false, new UTF8Encoding(false), 1 << 16); w.NewLine = "\n"; var kind = s.Db.Kind; var rows = 0L;
            var tables = await Tables(s, con); var stamp = DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
            await w.WriteLineAsync($"-- KarshCMS backup\n-- Site: {Line(await s.Var("site_name"))} ({Line(s.Config.Host)})\n-- Made: {stamp} UTC\n-- Database: {kind}, version {Line(con.ServerVersion)}\n-- Tables: {tables.Count}, prefix: {(s.Db.Prefix == "" ? "none" : s.Db.Prefix)}\n-- Keep this file private: it holds the accounts and settings of the site.\n");
            await w.WriteLineAsync(kind switch
            {
                DbKind.MySql => "SET NAMES utf8mb4;\nSET @OLD_FK=@@FOREIGN_KEY_CHECKS, FOREIGN_KEY_CHECKS=0;\nSET @OLD_UK=@@UNIQUE_CHECKS, UNIQUE_CHECKS=0;\nSET @OLD_MODE=@@SQL_MODE, SQL_MODE='NO_AUTO_VALUE_ON_ZERO';\nSET @OLD_ZONE=@@TIME_ZONE, TIME_ZONE='+00:00';\n",
                DbKind.Postgres => "SET client_encoding = 'UTF8';\nSET standard_conforming_strings = on;\n", DbKind.Sqlite => "PRAGMA foreign_keys=OFF;\nBEGIN TRANSACTION;\n", _ => "SET NOCOUNT ON;\nSET QUOTED_IDENTIFIER ON;\nSET ANSI_NULLS ON;\n"
            });
            // Everything is read as it was at one moment, while people go on working.
            if (kind == DbKind.MySql) { await Run(con, "SET SESSION TRANSACTION ISOLATION LEVEL REPEATABLE READ"); await Run(con, "SET SESSION time_zone='+00:00'"); await Run(con, "START TRANSACTION WITH CONSISTENT SNAPSHOT"); }
            else if (kind == DbKind.Postgres) await Run(con, "BEGIN ISOLATION LEVEL REPEATABLE READ READ ONLY"); else if (kind == DbKind.Sqlite) await Run(con, "BEGIN");
            try
            {
                foreach (var t in tables)
                {
                    await w.WriteLineAsync($"\n-- {t}"); var after = o.Structure ? await Shape(con, s.Db, t, w, o.Replace) : new List<string>(); if (kind == DbKind.SqlServer) await w.WriteLineAsync("GO");
                    if (o.Data && !(o.SkipLogs && Passing.Contains(t[s.Db.Prefix.Length..]))) rows += await Records(con, s.Db, t, w);
                    foreach (var x in after) await w.WriteLineAsync(x);
                }
            }
            finally { if (kind != DbKind.SqlServer) await Run(con, "ROLLBACK"); }
            if (kind == DbKind.MySql) await w.WriteLineAsync("\nSET TIME_ZONE=@OLD_ZONE;\nSET SQL_MODE=@OLD_MODE;\nSET UNIQUE_CHECKS=@OLD_UK;\nSET FOREIGN_KEY_CHECKS=@OLD_FK;"); if (kind == DbKind.Sqlite) await w.WriteLineAsync("\nCOMMIT;\nPRAGMA foreign_keys=ON;");
            await w.WriteLineAsync($"\n-- End of backup: {tables.Count} tables, {rows} records"); return (tables.Count, rows);
        }
        finally { One.Release(); }
    }

    // ---- reading ---------------------------------------------------------------------------------------------------------------
    private static async Task<DbConnection> Connect(Db db)
    {
        if (db.Kind != DbKind.MySql) return await db.OpenAsync();
        // Values are wanted exactly as they are stored: small numbers as numbers, ids as text, and empty dates as they are.
        var c = new MySqlConnection(new MySqlConnectionStringBuilder(db.Text) { TreatTinyAsBoolean = false, GuidFormat = MySqlGuidFormat.None, AllowZeroDateTime = true, ConvertZeroDateTime = false, AllowPublicKeyRetrieval = true, DefaultCommandTimeout = 0, Pooling = false }.ConnectionString); await c.OpenAsync(); return c;
    }
    private static DbCommand Command(DbConnection con, string sql, string? table = null)
    {
        var c = con.CreateCommand(); c.CommandText = sql; c.CommandTimeout = 0; if (table != null) { var p = c.CreateParameter(); p.ParameterName = "@x"; p.Value = table; c.Parameters.Add(p); } return c;
    }
    private static async Task Run(DbConnection con, string sql) { await using var c = Command(con, sql); await c.ExecuteNonQueryAsync(); }
    private static async Task<List<Row>> Read(DbConnection con, string sql, string? table = null)
    {
        await using var c = Command(con, sql, table); await using var r = await c.ExecuteReaderAsync(); var l = new List<Row>();
        while (await r.ReadAsync()) { var row = new Row(); for (var i = 0; i < r.FieldCount; i++) row[r.GetName(i)] = r.IsDBNull(i) ? null : r.GetValue(i); l.Add(row); } return l;
    }

    // ---- structure -------------------------------------------------------------------------------------------------------------
    /// <summary>Writes the CREATE statement. Returns what has to come after the records: indexes and counters.</summary>
    private static async Task<List<string>> Shape(DbConnection con, Db db, string t, StreamWriter w, bool replace)
    {
        var q = db.Q(t); var after = new List<string>(); if (replace) await w.WriteLineAsync($"DROP TABLE IF EXISTS {q};");
        switch (db.Kind)
        {
            case DbKind.MySql: await w.WriteLineAsync((await Read(con, $"SHOW CREATE TABLE {q}"))[0].Skip(1).Select(x => Val.Str(x.Value)).First() + ";"); break;
            case DbKind.Sqlite:
                foreach (var r in await Read(con, "SELECT type,sql FROM sqlite_master WHERE tbl_name=@x AND sql IS NOT NULL ORDER BY type DESC", t)) if (r.S("type") == "table") await w.WriteLineAsync(r.S("sql") + ";"); else if (r.S("type") == "index") after.Add(r.S("sql") + ";"); break;
            case DbKind.Postgres:
            {
                var cols = new List<string>();
                foreach (var r in await Read(con, "SELECT a.attname AS c, format_type(a.atttypid,a.atttypmod) AS t, a.attnotnull AS n, COALESCE(pg_get_expr(d.adbin,d.adrelid),'') AS d, a.attidentity::text AS i, a.attgenerated::text AS g FROM pg_attribute a LEFT JOIN pg_attrdef d ON d.adrelid=a.attrelid AND d.adnum=a.attnum WHERE a.attrelid=to_regclass(@x) AND a.attnum>0 AND NOT a.attisdropped ORDER BY a.attnum", q))
                {
                    var type = r.S("t"); var tail = r.B("n") ? " NOT NULL" : ""; var c = r.S("c"); var set = r.S("d"); var counts = set.StartsWith("nextval(") || r.Has("i");
                    if (set.StartsWith("nextval(")) type = type switch { "bigint" => "bigserial", "smallint" => "smallserial", _ => "serial" }; else if (r.Has("i")) tail += " GENERATED BY DEFAULT AS IDENTITY"; else if (r.S("g") == "s") tail += $" GENERATED ALWAYS AS ({set}) STORED"; else if (set != "") tail = $" DEFAULT {set}{tail}";
                    cols.Add($"  {db.Q(c)} {type}{tail}"); if (counts) after.Add($"SELECT setval(pg_get_serial_sequence({Text(q, db.Kind)},{Text(c, db.Kind)}), GREATEST(COALESCE(MAX({db.Q(c)}),1),1)) FROM {q};");
                }
                foreach (var r in await Read(con, "SELECT pg_get_constraintdef(oid) AS d FROM pg_constraint WHERE conrelid=to_regclass(@x) AND contype IN ('p','u') ORDER BY contype", q)) cols.Add("  " + r.S("d"));
                await w.WriteLineAsync($"CREATE TABLE {q} (\n{string.Join(",\n", cols)}\n);");
                foreach (var r in await Read(con, "SELECT pg_get_indexdef(i.indexrelid) AS d FROM pg_index i WHERE i.indrelid=to_regclass(@x) AND NOT EXISTS (SELECT 1 FROM pg_constraint c WHERE c.conindid=i.indexrelid)", q)) after.Add(r.S("d") + ";"); break;
            }
            default:
            {
                var cols = new List<string>();
                foreach (var r in await Read(con, "SELECT c.name AS c, y.name AS t, c.max_length AS l, c.precision AS p, c.scale AS s, c.is_nullable AS n, c.is_identity AS i, COALESCE(m.definition,'') AS g, COALESCE(d.definition,'') AS d FROM sys.columns c JOIN sys.types y ON y.user_type_id=c.user_type_id LEFT JOIN sys.default_constraints d ON d.object_id=c.default_object_id LEFT JOIN sys.computed_columns m ON m.object_id=c.object_id AND m.column_id=c.column_id WHERE c.object_id=OBJECT_ID(@x) ORDER BY c.column_id", q))
                {
                    if (r.Has("g")) { cols.Add($"  {db.Q(r.S("c"))} AS {r.S("g")}"); continue; }
                    var type = r.S("t"); var len = r.L("l"); type = type switch { "nvarchar" or "nchar" => $"{type}({(len < 0 ? "MAX" : (len / 2).ToString())})", "varchar" or "char" or "varbinary" or "binary" => $"{type}({(len < 0 ? "MAX" : len.ToString())})", "decimal" or "numeric" => $"{type}({r.L("p")},{r.L("s")})", "datetime2" or "time" or "datetimeoffset" => $"{type}({r.L("s")})", _ => type };
                    cols.Add($"  {db.Q(r.S("c"))} {type.ToUpperInvariant()}{When(r.B("i"), " IDENTITY(1,1)")}{(r.B("n") ? " NULL" : " NOT NULL")}{When(r.Has("d"), $" DEFAULT {r.S("d")}")}");
                }
                var idx = await Read(con, "SELECT i.name AS n, i.is_primary_key AS pk, i.is_unique AS u, c.name AS c, k.is_descending_key AS d, k.is_included_column AS inc, COALESCE(i.filter_definition,'') AS f FROM sys.indexes i JOIN sys.index_columns k ON k.object_id=i.object_id AND k.index_id=i.index_id JOIN sys.columns c ON c.object_id=k.object_id AND c.column_id=k.column_id WHERE i.object_id=OBJECT_ID(@x) AND i.type IN (1,2) ORDER BY i.index_id, k.key_ordinal", q);
                foreach (var g in idx.GroupBy(r => r.S("n")))
                {
                    var f = g.First(); var keys = string.Join(",", g.Where(r => !r.B("inc")).Select(r => db.Q(r.S("c")) + When(r.B("d"), " DESC"))); var more = string.Join(",", g.Where(r => r.B("inc")).Select(r => db.Q(r.S("c"))));
                    if (f.B("pk")) cols.Add($"  PRIMARY KEY ({keys})"); else after.Add($"CREATE {When(f.B("u"), "UNIQUE ")}INDEX {db.Q(g.Key)} ON {q} ({keys}){When(more != "", $" INCLUDE ({more})")}{When(f.Has("f"), $" WHERE {f.S("f")}")};");
                }
                await w.WriteLineAsync($"CREATE TABLE {q} (\n{string.Join(",\n", cols)}\n);"); break;
            }
        }
        return after;
    }

    // ---- records ---------------------------------------------------------------------------------------------------------------
    /// <summary>The columns that can be written back: not the ones the database works out itself.</summary>
    private static async Task<(List<string> Names, bool Counter)> Columns(DbConnection con, Db db, string t)
    {
        if (db.Kind == DbKind.SqlServer) { var l = await Read(con, "SELECT c.name AS c, c.is_identity AS i FROM sys.columns c JOIN sys.types y ON y.user_type_id=c.user_type_id WHERE c.object_id=OBJECT_ID(@x) AND c.is_computed=0 AND y.name<>'timestamp' ORDER BY c.column_id", db.Q(t)); return (l.Select(r => r.S("c")).ToList(), l.Any(r => r.B("i"))); }
        if (db.Kind == DbKind.Postgres) return ((await Read(con, "SELECT a.attname AS c FROM pg_attribute a WHERE a.attrelid=to_regclass(@x) AND a.attnum>0 AND NOT a.attisdropped AND a.attgenerated='' ORDER BY a.attnum", db.Q(t))).Select(r => r.S("c")).ToList(), false);
        if (db.Kind == DbKind.Sqlite) return ((await Read(con, "SELECT name AS c FROM pragma_table_xinfo(@x) WHERE hidden=0 ORDER BY cid", t)).Select(r => r.S("c")).ToList(), false);
        return ((await Read(con, $"SHOW COLUMNS FROM {db.Q(t)}")).Where(r => !Regex.IsMatch(r.S("Extra"), @"\b(VIRTUAL|STORED|PERSISTENT)\b", RegexOptions.IgnoreCase)).Select(r => r.S("Field")).ToList(), false);
    }

    private static async Task<long> Records(DbConnection con, Db db, string t, StreamWriter w)
    {
        var (names, counter) = await Columns(con, db, t); if (names.Count == 0) return 0; var kind = db.Kind; var q = db.Q(t); var list = string.Join(",", names.Select(db.Q));
        // PostgreSQL writes every type as text itself, and reads it back the same way.
        await using var c = Command(con, $"SELECT {(kind == DbKind.Postgres ? string.Join(",", names.Select(n => db.Q(n) + "::text")) : list)} FROM {q}"); await using var r = await c.ExecuteReaderAsync(System.Data.CommandBehavior.SequentialAccess);
        var b = new StringBuilder(); long n = 0; var part = 0; var types = kind == DbKind.SqlServer ? Enumerable.Range(0, names.Count).Select(r.GetDataTypeName).ToArray() : Array.Empty<string>(); var end = kind == DbKind.SqlServer ? ";\nGO\n" : ";\n";
        while (await r.ReadAsync())
        {
            if (n == 0 && counter) b.Append("SET IDENTITY_INSERT ").Append(q).Append(" ON;\n"); b.Append(part == 0 ? $"INSERT INTO {q} ({list}) VALUES\n(" : ",\n(");
            for (var i = 0; i < names.Count; i++) { if (i > 0) b.Append(','); if (r.IsDBNull(i)) b.Append("NULL"); else Value(b, r.GetValue(i), kind, types.Length > 0 && types[i] is "datetime" or "smalldatetime"); }
            b.Append(')'); n++; part++; if (part < 500 && b.Length < 400_000) continue; b.Append(end); part = 0; await w.WriteAsync(b); b.Clear();
        }
        if (part > 0) b.Append(end); if (n > 0 && counter) b.Append("SET IDENTITY_INSERT ").Append(q).Append(" OFF;\n"); await w.WriteAsync(b); return n;
    }

    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    private static void Value(StringBuilder b, object v, DbKind kind, bool shortDate = false)
    {
        switch (v)
        {
            case string s: b.Append(Text(s, kind)); break;
            case bool x: b.Append(x ? '1' : '0'); break;
            case byte[] x: if (kind == DbKind.Sqlite) b.Append("X'").Append(Convert.ToHexString(x)).Append('\''); else if (x.Length == 0) b.Append(kind == DbKind.MySql ? "''" : "0x"); else b.Append("0x").Append(Convert.ToHexString(x)); break;
            case MySqlDateTime x: b.Append(x.IsValidDateTime ? $"'{x.GetDateTime().ToString("yyyy-MM-dd HH:mm:ss.ffffff", Inv)}'" : $"'{x.Year:0000}-{x.Month:00}-{x.Day:00} {x.Hour:00}:{x.Minute:00}:{x.Second:00}'"); break;
            case DateTime x: b.Append('\'').Append(x.ToString(kind == DbKind.SqlServer ? shortDate ? "yyyy-MM-ddTHH:mm:ss.fff" : "yyyy-MM-ddTHH:mm:ss.fffffff" : "yyyy-MM-dd HH:mm:ss.ffffff", Inv)).Append('\''); break;
            case DateTimeOffset x: b.Append('\'').Append(x.ToString("yyyy-MM-ddTHH:mm:ss.fffffffzzz", Inv)).Append('\''); break;
            case TimeSpan x: b.Append('\'').Append(x < TimeSpan.Zero ? "-" : "").Append(((int)Math.Abs(x.TotalHours)).ToString("00", Inv)).Append(x.ToString(@"\:mm\:ss\.ffffff", Inv)).Append('\''); break;
            case double x: b.Append(double.IsFinite(x) ? x.ToString("R", Inv) : "NULL"); break;
            case float x: b.Append(float.IsFinite(x) ? x.ToString("R", Inv) : "NULL"); break;
            case decimal or long or int or short or sbyte or byte or ulong or uint or ushort: b.Append(((IFormattable)v).ToString(null, Inv)); break;
            default: b.Append(Text(Convert.ToString(v, Inv) ?? "", kind)); break;
        }
    }
    /// <summary>Text between quotes, written so that nothing in it can end the statement.</summary>
    private static string Text(string s, DbKind kind) => kind switch
    {
        DbKind.MySql => "'" + s.Replace("\\", "\\\\").Replace("'", "''").Replace("\0", "\\0").Replace("\n", "\\n").Replace("\r", "\\r").Replace("\u001a", "\\Z") + "'",
        // A line with only GO would end the batch, even inside a text.
        DbKind.SqlServer => "N'" + (Regex.IsMatch(s, @"^\s*GO\b", RegexOptions.Multiline | RegexOptions.IgnoreCase) ? s.Replace("'", "''").Replace("\r", "'+NCHAR(13)+N'").Replace("\n", "'+NCHAR(10)+N'") : s.Replace("'", "''")) + "'",
        DbKind.Sqlite when s.Contains('\0') => $"CAST(X'{Convert.ToHexString(Encoding.UTF8.GetBytes(s))}' AS TEXT)",
        _ => "'" + s.Replace("'", "''") + "'"
    };
    private static string Line(string s) => Regex.Replace(s, @"[\r\n]+", " ");
}
