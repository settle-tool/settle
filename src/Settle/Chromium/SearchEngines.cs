using System.Runtime.InteropServices;

namespace Settle.Chromium;

/// <summary>
/// The built-in search engines in a profile's Web Data database: rows of its keywords table, each with the ID the engine has in
/// the browser's built-in list (prepopulate_id). Each row also holds a hash of its other columns, which the browser checks and
/// settle cannot compute, so settle never edits or adds a row; it only deletes them.
/// </summary>
internal interface ISearchEngines
{
    /// <summary>
    /// The IDs of the built-in engines the database holds. While the browser runs, it holds the database, and this reads what it
    /// last saved.
    /// </summary>
    /// <exception cref="IOException">SQLite failed.</exception>
    IReadOnlySet<int> BuiltIns(string database);

    /// <summary>The country whose list of engines the database was made from, as the browser encodes it, or null if it does not say.</summary>
    /// <exception cref="IOException">SQLite failed.</exception>
    long? Country(string database);

    /// <summary>Deletes a built-in engine's rows. Only while the browser is closed.</summary>
    /// <exception cref="IOException">SQLite failed.</exception>
    void Delete(string database, int prepopulateId);

    /// <summary>
    /// Makes the browser add every missing built-in engine at its next launch, as it does after an update that changes its list:
    /// lowers the list's version in the meta table by one. Only while the browser is closed.
    /// </summary>
    /// <exception cref="IOException">SQLite failed.</exception>
    void AddMissingAtNextLaunch(string database);
}

/// <summary>The search engines in Web Data, through the SQLite that Windows includes (winsqlite3.dll).</summary>
internal sealed class WebDataSearchEngines : ISearchEngines
{
    public IReadOnlySet<int> BuiltIns(string database)
    {
        using var db = SqliteDatabase.OpenForReading(database);
        return BuiltIns(db);
    }

    public long? Country(string database)
    {
        using var db = SqliteDatabase.OpenForReading(database);
        return Country(db);
    }

    /// <summary>
    /// The country and the built-in engines in a database that a browser is creating, or null while it has not saved them. This takes
    /// no lock: if another program locks the database for a moment meanwhile, Chrome 159 can give up on it, and never fill it.
    /// </summary>
    public static (long Country, IReadOnlySet<int> BuiltIns)? Saved(string database)
    {
        try
        {
            if (!File.Exists(database) || IsChanging(database))
                return null;
            using var db = SqliteDatabase.OpenWithoutLock(database);
            return Country(db) is { } country && BuiltIns(db) is { Count: > 0 } builtIns && !IsChanging(database) ? (country, builtIns) : null;
        }
        catch (IOException)
        {
            return null; // it has no tables yet, or changed meanwhile
        }
    }

    /// <summary>
    /// Whether the file can hold part of a change. SQLite first writes what undoes the change to a journal, which Chromium empties when
    /// the change is complete.
    /// </summary>
    static bool IsChanging(string database) => new FileInfo(database + "-journal") is { Exists: true, Length: > 0 };

    static HashSet<int> BuiltIns(SqliteDatabase db) =>
        db.Integers("SELECT prepopulate_id FROM keywords WHERE prepopulate_id > 0").Select(id => (int)id).ToHashSet();

    static long? Country(SqliteDatabase db) =>
        db.Integers("SELECT value FROM meta WHERE key = 'Builtin Keyword Country' AND value > 0") is [var country] ? country : null;

    public void Delete(string database, int prepopulateId)
    {
        using var db = SqliteDatabase.Open(database);
        db.Execute($"DELETE FROM keywords WHERE prepopulate_id = {prepopulateId}");
    }

    /// <summary>Without the version, the browser adds its missing engines anyway, so a database without one is left as it is.</summary>
    public void AddMissingAtNextLaunch(string database)
    {
        using var db = SqliteDatabase.Open(database);
        db.Execute("UPDATE meta SET value = value - 1 WHERE key = 'Builtin Keyword Version'");
    }
}

/// <summary>A connection to an SQLite database, through winsqlite3.dll, which every supported Windows has.</summary>
internal sealed partial class SqliteDatabase : IDisposable
{
    const int Ok = 0, Busy = 5, Row = 100, Done = 101;
    const int ReadOnly = 0x1, ReadWrite = 0x2, Uri = 0x40;

    readonly nint handle;
    readonly string path;

    SqliteDatabase(nint handle, string path) => (this.handle, this.path) = (handle, path);

    /// <summary>Opens an existing database to read and write. A browser that holds it makes the first statement fail.</summary>
    /// <exception cref="IOException">SQLite failed.</exception>
    public static SqliteDatabase Open(string path) => Open(path, path, ReadWrite);

    /// <summary>
    /// Opens a database to read. Chromium holds its databases exclusively while it runs, but SQLite reads the file anyway when
    /// told that it does not change; that reads what the browser last saved.
    /// </summary>
    /// <exception cref="IOException">SQLite failed.</exception>
    public static SqliteDatabase OpenForReading(string path)
    {
        var db = Open(path, path, ReadOnly);
        try
        {
            db.Integers("SELECT count(*) FROM sqlite_master");
            return db;
        }
        catch (SqliteException e)
        {
            db.Dispose();
            if (e.Code != Busy)
                throw;
            return OpenWithoutLock(path);
        }
    }

    /// <summary>
    /// Opens a database to read, and takes no lock, because SQLite is told that the file does not change. If it does change, a query can
    /// fail or see part of the change.
    /// </summary>
    /// <exception cref="IOException">SQLite failed.</exception>
    public static SqliteDatabase OpenWithoutLock(string path) => Open($"{new System.Uri(path).AbsoluteUri}?immutable=1", path, ReadOnly | Uri);

    static SqliteDatabase Open(string name, string path, int flags)
    {
        if (!File.Exists(path))
            throw new FileNotFoundException($"{path} does not exist.", path);
        var code = Native.sqlite3_open_v2(name, out var handle, flags, 0);
        var db = new SqliteDatabase(handle, path);
        if (code != Ok)
        {
            var error = db.Error(code);
            db.Dispose();
            throw error;
        }
        return db;
    }

    /// <summary>Runs a statement that returns no rows.</summary>
    public void Execute(string sql) => Run(sql, _ => { });

    /// <summary>Runs a query, and returns its first column as integers.</summary>
    public List<long> Integers(string sql)
    {
        List<long> values = [];
        Run(sql, statement => values.Add(Native.sqlite3_column_int64(statement, 0)));
        return values;
    }

    void Run(string sql, Action<nint> eachRow)
    {
        var code = Native.sqlite3_prepare_v2(handle, sql, -1, out var statement, 0);
        if (code != Ok)
            throw Error(code);
        try
        {
            while ((code = Native.sqlite3_step(statement)) == Row)
                eachRow(statement);
            if (code != Done)
                throw Error(code);
        }
        finally
        {
            _ = Native.sqlite3_finalize(statement);
        }
    }

    SqliteException Error(int code) =>
        new(code, $"SQLite error {code} ({Marshal.PtrToStringUTF8(Native.sqlite3_errmsg(handle))}) in {path}.");

    public void Dispose() => _ = Native.sqlite3_close_v2(handle);

    static partial class Native
    {
        const string Library = "winsqlite3.dll";

        [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
        internal static partial int sqlite3_open_v2(string filename, out nint db, int flags, nint vfs);

        [LibraryImport(Library)]
        internal static partial int sqlite3_close_v2(nint db);

        [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
        internal static partial int sqlite3_prepare_v2(nint db, string sql, int bytes, out nint statement, nint tail);

        [LibraryImport(Library)]
        internal static partial int sqlite3_step(nint statement);

        [LibraryImport(Library)]
        internal static partial long sqlite3_column_int64(nint statement, int column);

        [LibraryImport(Library)]
        internal static partial int sqlite3_finalize(nint statement);

        [LibraryImport(Library)]
        internal static partial nint sqlite3_errmsg(nint db);
    }
}

/// <summary>SQLite failed, with this result code.</summary>
internal sealed class SqliteException(int code, string message) : IOException(message)
{
    public int Code { get; } = code;
}
