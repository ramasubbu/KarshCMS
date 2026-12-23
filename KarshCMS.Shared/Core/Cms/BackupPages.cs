namespace KarshCMS.Core.Cms;

/// <summary>Configuration > Back up the database.</summary>
public static class BackupPages
{
    private const string Perm = "back up database", Here = "admin/config/system/backup";
    public static void Map() { Router.Get(Here, Perm, Form); Router.Post(Here, Perm, Download); }

    private static async Task<Page?> Form(Ctx c)
    {
        var tables = await Backup.Tables(c.Site); var last = Val.Lng(await c.Site.Var("backup_last")); c.NoCache = true;
        var how = c.Db.Kind switch { DbKind.MySql => "mysql -u user -p database < backup.sql", DbKind.Postgres => "psql -U user -d database -f backup.sql", DbKind.Sqlite => "sqlite3 karsh.db < backup.sql", _ => "sqlcmd -S server -d database -i backup.sql -f 65001" };
        var form = $"<form method=\"post\" class=\"form\" action=\"{c.U(Here)}\" data-download><input type=\"hidden\" name=\"_token\" value=\"{c.Token()}\">" + Ui.Radios(c, "what", "What to save", "all", [("all", "Everything", "The tables and all their records. Choose this for a backup."), ("structure", "Tables only", "Empty tables, without records."), ("data", "Records only", "For a database that already has the tables.")])
            + Ui.Check(c, "logs", "Leave out log messages, sign-ins and temporary records", true, "Makes the file smaller. Nothing people wrote is left out.") + Ui.Check(c, "replace", "Replace the tables when the file is run", true, "Tables of this site that are already there are removed first.") + $"<div class=\"form-actions\"><button class=\"btn btn-primary\">{H(c.T("Download .sql file"))}</button></div></form>";
        return new Page("Back up the database", $"<dl class=\"facts\"><div><dt>{H(c.T("Type"))}</dt><dd>{c.Db.Kind}</dd></div><div><dt>{H(c.T("Table prefix"))}</dt><dd>{H(c.Db.Prefix == "" ? "–" : c.Db.Prefix)}</dd></div><div><dt>{H(c.T("Tables"))}</dt><dd>{tables.Count}</dd></div><div><dt>{H(c.T("Last backup"))}</dt><dd>{(last == 0 ? H(c.T("never")) : H(await Dates.Unix(c.Site, last, "short")))}</dd></div></dl>" + Ui.Card(c.T("Download a backup"), form)
            + $"<div class=\"msg msg-warn\">{H(c.T("Keep the file in a safe place. It holds the accounts, the encrypted passwords and everything people entered."))}</div>" + Ui.Card(c.T("Putting it back"), $"<p>{H(c.T("Run the file with your database program, or with this command:"))}</p><pre><code>{H(how)}</code></pre><p>{H(c.T("Uploaded pictures and files aren't in the database. Copy this folder as well:"))} <code>{H(Path.Combine("sites", Path.GetFileName(c.Site.Dir)))}</code>. {H(c.T("Its settings.json and the folder sites/_keys are needed to read saved passwords and payment keys on another computer."))}</p>")) { Crumbs = ConfigPages.Crumb };
    }

    private static async Task<Page?> Download(Ctx c)
    {
        var what = c.F("what"); var file = Path.Combine(Path.GetTempPath(), $"karsh-{Guid.NewGuid():N}.sql");
        try
        {
            var made = await Backup.Write(c.Site, file, new(what != "data", what != "structure", c.Form["replace"].LastOrDefault() == "1", c.Form["logs"].LastOrDefault() == "1"));
            await c.Site.SetVar("backup_last", Site.Now.ToString()); await c.Site.Log("backup", $"Downloaded a backup: {made.Tables} tables, {made.Rows} records.", c.Uid, "notice");
            var host = Regex.Replace(c.Site.Config.Host, @"[^\w.-]", "_"); var res = c.Http.Response; res.Headers.CacheControl = "no-store"; res.Headers.ContentDisposition = $"attachment; filename=\"{host}-{DateTime.Now:yyyy-MM-dd-HHmm}.sql\""; await res.SendFileAsync(c.Http.Request, file, "application/sql");
        }
        finally { try { File.Delete(file); } catch (IOException) { /* the system clears its temporary folder */ } }
        return null;
    }
}
