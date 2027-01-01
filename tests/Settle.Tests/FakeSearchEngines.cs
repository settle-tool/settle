using Settle.Chromium;

namespace Settle.Tests;

/// <summary>In-memory Web Data databases: the built-in engines each holds, and the version of the browser's list it was made from.</summary>
internal sealed class FakeSearchEngines : ISearchEngines
{
    /// <summary>The built-in engines' IDs in each database, by its path.</summary>
    public Dictionary<string, List<int>> Rows { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Each database's Builtin Keyword Version.</summary>
    public Dictionary<string, int> Versions { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Every change, in order.</summary>
    public List<string> Changes { get; } = [];

    /// <summary>Makes reading fail, as SQLite does for a damaged file.</summary>
    public bool FailReads { get; set; }

    public IReadOnlySet<int> BuiltIns(string database) =>
        FailReads ? throw new IOException($"SQLite error 11 (database disk image is malformed) in {database}.") : Rows[database].ToHashSet();

    /// <summary>The United States, as Chromium encodes a country from its two letters.</summary>
    public const long UnitedStates = ('U' << 8) | 'S';

    public long? Country(string database) => UnitedStates;

    public void Delete(string database, int prepopulateId)
    {
        Changes.Add($"delete {prepopulateId}");
        Rows[database].RemoveAll(id => id == prepopulateId);
    }

    public void AddMissingAtNextLaunch(string database)
    {
        Changes.Add("add missing at next launch");
        Versions[database]--;
    }
}
