using System.Diagnostics;

namespace Settle.Tests;

/// <summary>Reading files that another process, such as a browser, uses at the same moment, against files in a temporary folder.</summary>
public sealed class ReadAllTextTests : IDisposable
{
    const int SharingViolation = unchecked((int)0x80070020);

    readonly string folder = Directory.CreateTempSubdirectory("settle-read ").FullName;
    readonly Func<string, string> readAllText = AppEnvironment.Real().ReadAllText;

    public void Dispose() => Directory.Delete(folder, recursive: true);

    string CreateFile(string text)
    {
        var path = Path.Combine(folder, "Local State");
        File.WriteAllText(path, text);
        return path;
    }

    [Fact]
    public void A_file_in_use_for_a_moment_is_read_once_it_is_free()
    {
        var path = CreateFile("{}");
        using var held = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        // A thread of its own, because other tests can keep the thread pool, which timers use, busy for longer than settle waits.
        var release = new Thread(() =>
        {
            Thread.Sleep(300);
            held.Dispose();
        });
        release.Start();

        Assert.Equal("{}", readAllText(path));
        release.Join();
    }

    [Fact]
    public void A_file_that_stays_in_use_fails_with_the_sharing_error_after_the_time_limit()
    {
        var path = CreateFile("{}");
        using var held = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        var waited = Stopwatch.StartNew();

        var error = Assert.Throws<IOException>(() => readAllText(path));

        Assert.InRange(waited.Elapsed, TimeSpan.FromSeconds(1.9), TimeSpan.FromSeconds(10));
        Assert.Equal(SharingViolation, error.HResult);
        Assert.Equal($"The process cannot access the file '{path}' because it is being used by another process.", error.Message);
    }

    [Fact]
    public void A_missing_file_fails_at_once()
    {
        var waited = Stopwatch.StartNew();

        Assert.Throws<FileNotFoundException>(() => readAllText(Path.Combine(folder, "Local State")));

        Assert.InRange(waited.Elapsed, TimeSpan.Zero, TimeSpan.FromSeconds(1));
    }

    /// <summary>
    /// Replacing or deleting a file needs delete access, which a reader that does not share it blocks. Windows checks that both
    /// ways, so such a reader also cannot open a file that is open with delete access, as it is here.
    /// </summary>
    [Fact]
    public void Reading_shares_delete_access_so_that_a_browser_can_replace_the_file()
    {
        var path = CreateFile("{}");
        using var replacing = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete, 1, FileOptions.DeleteOnClose);

        Assert.Equal("{}", readAllText(path));
    }
}
