using Settle.Chromium;

namespace Settle.Tests;

/// <summary>The search engines in a Web Data database, through Windows' SQLite, against databases in a temporary folder.</summary>
public sealed class WebDataSearchEnginesTests : IDisposable
{
    readonly string folder = Directory.CreateTempSubdirectory("settle-webdata ").FullName;
    readonly WebDataSearchEngines engines = new();

    public void Dispose() => Directory.Delete(folder, recursive: true);

    /// <summary>A database with Chromium's two tables, reduced to the columns settle uses, holding these built-in engines.</summary>
    string Database(params int[] prepopulateIds)
    {
        var path = Path.Combine(folder, "Web Data");
        File.WriteAllBytes(path, []);
        using var db = SqliteDatabase.Open(path);
        db.Execute("CREATE TABLE meta(key LONGVARCHAR NOT NULL UNIQUE PRIMARY KEY, value LONGVARCHAR)");
        db.Execute("INSERT INTO meta VALUES ('Builtin Keyword Version', 216), ('Builtin Keyword Country', 23130)");
        db.Execute("CREATE TABLE keywords (id INTEGER PRIMARY KEY, short_name VARCHAR NOT NULL, prepopulate_id INTEGER DEFAULT 0, starter_pack_id INTEGER DEFAULT 0)");
        db.Execute("INSERT INTO keywords (short_name, starter_pack_id) VALUES ('Bookmarks', 1)");
        foreach (var id in prepopulateIds)
            db.Execute($"INSERT INTO keywords (short_name, prepopulate_id) VALUES ('Engine {id}', {id})");
        return path;
    }

    static List<long> Query(string path, string sql)
    {
        using var db = SqliteDatabase.OpenForReading(path);
        return db.Integers(sql);
    }

    [Fact]
    public void BuiltIns_lists_the_engines_from_the_browsers_list()
    {
        Assert.Equal([1, 2, 3], engines.BuiltIns(Database(1, 3, 2, 3)).Order());
    }

    [Fact]
    public void Delete_deletes_every_row_of_the_engine_and_nothing_else()
    {
        var path = Database(1, 2, 3, 2);

        engines.Delete(path, 2);

        Assert.Equal([1, 3], engines.BuiltIns(path).Order());
        Assert.Equal([1], Query(path, "SELECT count(*) FROM keywords WHERE starter_pack_id = 1"));
    }

    [Fact]
    public void AddMissingAtNextLaunch_lowers_the_lists_version_by_one()
    {
        var path = Database(1);

        engines.AddMissingAtNextLaunch(path);

        Assert.Equal([215], Query(path, "SELECT value FROM meta WHERE key = 'Builtin Keyword Version'"));
        Assert.Equal([23130], Query(path, "SELECT value FROM meta WHERE key = 'Builtin Keyword Country'"));
        Assert.Equal([1], engines.BuiltIns(path));
    }

    /// <summary>A running browser holds its database exclusively; check then reads what the browser last saved.</summary>
    [Fact]
    public void BuiltIns_reads_a_database_another_connection_holds()
    {
        var path = Database(1, 2);
        using var browser = SqliteDatabase.Open(path);
        browser.Execute("PRAGMA locking_mode = EXCLUSIVE");
        browser.Execute("BEGIN EXCLUSIVE");
        browser.Execute("DELETE FROM keywords WHERE prepopulate_id = 2");

        Assert.Equal([1, 2], engines.BuiltIns(path).Order());
        Assert.Throws<SqliteException>(() => engines.Delete(path, 1));
    }

    [Fact]
    public void A_file_that_is_not_a_database_is_an_IO_error()
    {
        var path = Path.Combine(folder, "Web Data");
        File.WriteAllText(path, "not a database, but long enough to have a header that SQLite reads and rejects as one");

        var error = Assert.Throws<SqliteException>(() => engines.BuiltIns(path));
        Assert.Equal($"SQLite error 26 (file is not a database) in {path}.", error.Message);
    }

    [Fact]
    public void A_database_without_the_table_is_an_IO_error()
    {
        var path = Path.Combine(folder, "Web Data");
        File.WriteAllBytes(path, []);

        var error = Assert.Throws<SqliteException>(() => engines.BuiltIns(path));
        Assert.Equal($"SQLite error 1 (no such table: keywords) in {path}.", error.Message);
    }

    [Fact]
    public void A_missing_database_is_never_created()
    {
        var path = Path.Combine(folder, "Web Data");

        Assert.Throws<FileNotFoundException>(() => engines.Delete(path, 1));
        Assert.False(File.Exists(path));
    }
}
