using Settle.Files;
using Settle.Results;
using Settle.Settings;

namespace Settle.State;

/// <summary>restore and forget, over the state of every file type in the scope.</summary>
internal static class Restorer
{
    /// <summary>
    /// Puts back each tracked key's original if the key still holds what settle wrote, then stops tracking it.
    /// </summary>
    /// <param name="forceKey">The one key to restore even if it changed since settle wrote it, or null for all.</param>
    public static void Restore(string? forceKey, SettingContext context, StateStore store, Report report)
    {
        if (forceKey is not null)
        {
            if (Tracked(forceKey, "restore", store, report) is { } tracked)
                RestoreKeys(tracked.State, [tracked.Setting], force: true, context, store, report);
            return;
        }
        foreach (var type in StateStore.Scope.Where(store.Exists))
        {
            if (store.Load(type, report) is { } state)
                RestoreKeys(state, [.. Catalog.All.Where(state.Applied.ContainsKey)], force: false, context, store, report);
        }
    }

    /// <summary>Stops tracking one key, or every key in the scope; changes no settings.</summary>
    /// <param name="key">The key to forget, or null for all.</param>
    public static void Forget(string? key, StateStore store, Report report)
    {
        if (key is null)
        {
            foreach (var type in StateStore.Scope.Where(store.Exists))
                store.Save(new StateFile(type, store.PathFor(type)), report, $"Cannot delete {store.PathFor(type)}");
            return;
        }
        if (Tracked(key, "forget", store, report) is { } tracked)
        {
            tracked.State.Drop(tracked.Setting);
            store.Save(tracked.State, report, $"Cannot update {tracked.State.Path}");
        }
    }

    static void RestoreKeys(
        StateFile state, IReadOnlyList<Setting> settings, bool force, SettingContext context, StateStore store, Report report)
    {
        var writes = new List<(SettingWrite Write, Value? Current)>();
        foreach (var setting in settings)
        {
            var original = state.Original.GetValueOrDefault(setting);
            var applied = state.Applied[setting];
            Value? current;
            try
            {
                if (!setting.IsPresent(context))
                {
                    report.Add(new Finding(
                        FindingKind.ActionNeeded,
                        $"this PC no longer has the feature, so settle cannot restore {Show(original)}.",
                        setting.QualifiedKey));
                    continue;
                }
                current = setting.Read(context).Stored;
            }
            catch (Exception e) when (Engine.IsStorageError(e))
            {
                report.Add(new Finding(FindingKind.Failure, $"cannot tell the current value: {e.Message}", setting.QualifiedKey));
                continue;
            }

            if (current == original)
            {
                state.Drop(setting);
                continue;
            }
            if (current != applied && !force)
            {
                var key = setting.QualifiedKey;
                report.Add(new Finding(
                    FindingKind.ActionNeeded,
                    $"is {Show(current)}, but settle wrote {applied} and the original was {Show(original)}. "
                    + $"Run 'settle restore --force {key}' to restore it anyway, or 'settle forget {key}' to keep the current value.",
                    key));
                continue;
            }
            writes.Add((new SettingWrite(setting, original), current));
        }

        SettingWrite.AttemptAll([.. writes.Select(w => w.Write)], context);
        foreach (var (write, current) in writes)
        {
            var key = write.Setting.QualifiedKey;
            if (write.Error is { } error)
            {
                report.Add(new Finding(FindingKind.Failure, $"could not restore {Show(write.Stored)}: {error.Message}", key));
                continue;
            }
            report.Add(new Finding(FindingKind.Changed, $"{Show(current)} -> {Show(write.Stored)}", key));
            state.Drop(write.Setting);
        }
        store.Save(state, report, $"Cannot update {state.Path}");
    }

    /// <summary>Resolves a key and finds it in its file type's state, reporting why not when it isn't there.</summary>
    static (StateFile State, Setting Setting)? Tracked(string key, string command, StateStore store, Report report)
    {
        if (Resolve(key, report) is not { } setting)
            return null;
        if (store.Load(setting.FileType, report) is not { } state)
            return null;
        if (!state.Applied.ContainsKey(setting))
        {
            report.Add(new Finding(FindingKind.Failure, $"settle has no original value to {command}.", setting.QualifiedKey));
            return null;
        }
        return (state, setting);
    }

    /// <summary>
    /// Finds the setting a key names: qualified as "windows-user:autoPlay", or unqualified when exactly one file type in
    /// the scope has it.
    /// </summary>
    static Setting? Resolve(string key, Report report)
    {
        var inScope = Catalog.All.Where(s => StateStore.Scope.Contains(s.FileType)).ToList();
        var candidates = key.Contains(':')
            ? inScope.Where(s => s.QualifiedKey == key).ToList()
            : inScope.Where(s => s.Key == key).ToList();
        switch (candidates.Count)
        {
            case 1:
                return candidates[0];
            case 0:
                report.Add(new Finding(FindingKind.Failure, $"Unknown key '{key}'."));
                return null;
            default:
                report.Add(new Finding(
                    FindingKind.Failure,
                    $"'{key}' is ambiguous. Qualify it as one of {string.Join(", ", candidates.Select(c => c.QualifiedKey))}."));
                return null;
        }
    }

    static string Show(Value? value) => value?.ToJson() ?? "absent";
}
