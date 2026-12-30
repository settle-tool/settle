using Settle.Windows;

namespace Settle.Settings;

/// <summary>
/// One implementation that writes several keys, because their writes must happen in a set order or together. Each key is
/// still its own setting everywhere else: in files, in the state file, and in output.
/// </summary>
internal abstract class SettingBatch
{
    /// <summary>Makes the writes a run needs, which may be for only some of the batch's keys, attempting each one.</summary>
    public abstract void Write(SettingContext context, IReadOnlyList<SettingWrite> writes);
}

/// <summary>A value to write, and how writing it went.</summary>
/// <param name="stored">The stored value to write, or null to remove the storage.</param>
/// <param name="path">How to write it: directly or through the UI.</param>
internal sealed class SettingWrite(Setting setting, Value? stored, WritePath path)
{
    public Setting Setting { get; } = setting;
    public Value? Stored { get; } = stored;
    public WritePath Path { get; } = path;

    /// <summary>What the setting configures, for output, from before the write. The UI may change how that reads.</summary>
    public string? Target { get; private set; }

    /// <summary>Why the write failed, or null if it succeeded.</summary>
    public Exception? Error { get; private set; }

    /// <summary>Writes the value, keeping an error so that it does not stop the other writes.</summary>
    /// <param name="first">What a batch must do before this write, which fails the write the same way if it fails.</param>
    /// <param name="write">How a batch makes this write, instead of the setting's own.</param>
    public void Attempt(SettingContext context, Action? first = null, Action? write = null)
    {
        try
        {
            Target = Setting.DescribeTarget(context);
            first?.Invoke();
            if (write is null)
                Setting.Write(context, Stored);
            else
                write();
        }
        catch (Exception e) when (e is ByHandException || Engine.IsStorageError(e))
        {
            Error = e;
        }
    }

    /// <summary>Records why a write that a batch made with others failed.</summary>
    public void Fail(Exception error) => Error = error;

    /// <summary>Makes every write: the direct ones while the preconditions are held, and then the ones through the UI, which need them let go.</summary>
    /// <param name="held">What holds the preconditions, such as a closed browser. A browser cannot start while settle holds it closed.</param>
    public static void AttemptAll(IReadOnlyList<SettingWrite> writes, IDisposable held, SettingContext context)
    {
        context.Env.AppMenus.StopKeeping();
        var byPath = writes.ToLookup(w => w.Path);
        AttemptAll(byPath[WritePath.Direct], context);
        held.Dispose();
        AttemptAll(byPath[WritePath.Uia], context);
    }

    /// <summary>Makes writes, handing each batch all of its writes at once.</summary>
    static void AttemptAll(IEnumerable<SettingWrite> writes, SettingContext context)
    {
        foreach (var group in writes.GroupBy(w => (object?)w.Setting.Batch ?? w.Setting))
        {
            if (group.Key is SettingBatch batch)
                batch.Write(context, [.. group]);
            else
                group.Single().Attempt(context);
        }
    }
}
