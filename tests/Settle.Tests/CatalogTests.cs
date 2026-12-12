using Settle.Settings;

namespace Settle.Tests;

public class CatalogTests
{
    [Fact]
    public void Every_setting_class_is_in_the_catalog_exactly_once()
    {
        // Reflection is fine here: tests run on regular .NET, not Native AOT.
        var classes = typeof(Setting).Assembly.GetTypes()
            .Where(t => t.IsSubclassOf(typeof(Setting)) && !t.IsAbstract)
            .OrderBy(t => t.FullName)
            .ToList();
        var listed = Catalog.All.Select(s => s.GetType()).OrderBy(t => t.FullName).ToList();
        Assert.Equal(classes, listed);
    }

    [Fact]
    public void No_two_settings_share_a_key()
    {
        var duplicates = Catalog.All.GroupBy(s => s.QualifiedKey).Where(g => g.Count() > 1).Select(g => g.Key);
        Assert.Empty(duplicates);
    }

    [Fact]
    public void No_setting_key_is_a_group_of_another()
    {
        var overlaps =
            from a in Catalog.All
            from b in Catalog.All
            where a.FileType == b.FileType && b.Key.StartsWith(a.Key + ".", StringComparison.Ordinal)
            select $"{a.QualifiedKey} contains {b.QualifiedKey}";
        Assert.Empty(overlaps);
    }
}
