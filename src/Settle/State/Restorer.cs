using Settle.Files;
using Settle.Results;
using Settle.Settings;

namespace Settle.State;

/// <summary>
/// restore and forget, over the state of everything in the run's scope: each file type the run could
/// apply, and each browser's last-used profile.
/// </summary>
internal static class Restorer
{
    /// <summary>
    /// Puts back each tracked key's original if the key still holds what settle wrote, then stops tracking it.
    /// </summary>
    /// <param name="forceKey">The one key to restore even if it changed since settle wrote it, or null for all.</param>
    /// <param name="scope">The file types this run could apply.</param>
    public static void Restore(
        string? forceKey, IReadOnlyList<FileType> scope, Permissions allowed, SettingContext context, StateStore store, Report report)
    {
        if (forceKey is not null)
        {
            if (Tracked(forceKey, "restore", scope, context, store, report) is { } tracked)
                RestoreKeys([(tracked.State, [tracked.Setting])], force: true, allowed, context, store, report);
            return;
        }
        var states = new List<(StateFile, IReadOnlyList<Setting>)>();
        foreach (var target in Targets(scope, context, report).Where(store.Exists))
        {
            if (store.Load(target, report) is { } state)
                states.Add((state, [.. Catalog.All.Where(state.Applied.ContainsKey)]));
        }
        RestoreKeys(states, force: false, allowed, context, store, report);
    }

    /// <summary>Stops tracking one key, or every key in the scope; changes no settings.</summary>
    /// <param name="key">The key to forget, or null for all.</param>
    /// <param name="scope">The file types this run could apply.</param>
    public static void Forget(string? key, IReadOnlyList<FileType> scope, SettingContext context, StateStore store, Report report)
    {
        if (key is null)
        {
            foreach (var target in Targets(scope, context, report).Where(store.Exists))
                store.Save(new StateFile(target, store.PathFor(target)), report, $"Cannot delete {store.PathFor(target)}");
            return;
        }
        if (Tracked(key, "forget", scope, context, store, report) is { } tracked)
        {
            tracked.State.Drop(tracked.Setting);
            store.Save(tracked.State, report, $"Cannot update {tracked.State.Path}");
        }
    }

    /// <summary>Every state file restore and forget act on, whether or not it exists.</summary>
    static List<StateTarget> Targets(IReadOnlyList<FileType> scope, SettingContext context, Report report)
    {
        var targets = new List<StateTarget>();
        foreach (var setting in Catalog.All.Where(s => scope.Contains(s.FileType)))
        {
            try
            {
                if (setting.Target(context) is var target && !targets.Contains(target))
                    targets.Add(target);
            }
            catch (Exception e) when (Engine.IsStorageError(e))
            {
                report.AddOnce(new Finding(FindingKind.Failure, e.Message));
            }
        }
        return targets;
    }

    /// <summary>Decides every write before making any, so that a running browser stops the whole run.</summary>
    static void RestoreKeys(
        IReadOnlyList<(StateFile State, IReadOnlyList<Setting> Settings)> states,
        bool force, Permissions allowed, SettingContext context, StateStore store, Report report)
    {
        var writes = new List<(StateFile State, SettingWrite Write, Value? Current)>();
        foreach (var (state, setting) in states.SelectMany(s => s.Settings.Select(setting => (s.State, setting))))
        {
            var original = state.Original.GetValueOrDefault(setting);
            var applied = state.Applied[setting];
            Reading reading;
            Value? current, restored;
            string? why;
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
                reading = setting.Read(context);
                current = reading.Stored;
                restored = setting.Restorable(context, original);
                why = current != original && current != restored && restored is { } wanted ? setting.Unsatisfiable(context, wanted) : null;
            }
            catch (Exception e) when (Engine.IsStorageError(e))
            {
                Engine.ReportUnreadable(setting, e, report);
                continue;
            }

            if (current == original || current == restored)
            {
                if (reading.RestartPending)
                    report.AddOnce(Engine.RestartNeeded(setting, current));
                state.Drop(setting);
                continue;
            }
            if (why is not null)
            {
                report.Add(new Finding(FindingKind.ActionNeeded, why, setting.QualifiedKey));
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
            if (Engine.Plan(setting, restored, context, allowed, report) is { } write)
                writes.Add((state, write, current));
        }

        var brief = new List<(StateFile State, Setting Setting)>();
        using (var held = WritePrecondition.HoldAll(writes.Select(w => w.Write.Setting), context, allowed, report))
        {
            if (held is null || !RecordBrief())
                writes.Clear();
            Engine.ReportTargets(writes.Select(w => w.Write.Setting), context, report);
            if (held is not null)
                SettingWrite.AttemptAll([.. writes.Select(w => w.Write)], held, context);
        }
        Engine.FinishBrief(brief, context, report);
        Engine.ReportRestarts(writes.Select(w => w.Write), context, report);
        foreach (var (state, write, current) in writes.Where(w => !context.LeftOn.ContainsKey(w.Write.Setting)))
        {
            var key = write.Setting.QualifiedKey;
            if (write.Error is { } error)
            {
                report.Add(Engine.WriteFailure(write, error, "restore"));
                continue;
            }
            report.Add(new Finding(FindingKind.Changed, $"{Show(current)} -> {Show(write.Stored)}", key));
            state.Drop(write.Setting);
        }
        foreach (var (state, _) in states)
            store.Save(state, report, $"Cannot update {state.Path}");

        bool RecordBrief()
        {
            foreach (var group in writes.GroupBy(w => w.State))
            {
                var recorded = Engine.RecordBrief(group.Key, group.Select(w => w.Write), context);
                brief.AddRange(recorded);
                if (recorded.Count > 0 && !store.Save(group.Key, report, $"Cannot update {group.Key.Path}, so nothing was changed"))
                    return false;
            }
            return true;
        }
    }

    /// <summary>Resolves a key and finds it in its file type's state, reporting why not when it isn't there.</summary>
    static (StateFile State, Setting Setting)? Tracked(
        string key, string command, IReadOnlyList<FileType> scope, SettingContext context, StateStore store, Report report)
    {
        if (Resolve(key, scope, context.Env, report) is not { } setting)
            return null;
        StateTarget target;
        try
        {
            target = setting.Target(context);
        }
        catch (Exception e) when (Engine.IsStorageError(e))
        {
            Engine.ReportUnreadable(setting, e, report);
            return null;
        }
        if (store.Load(target, report) is not { } state)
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
    static Setting? Resolve(string key, IReadOnlyList<FileType> scope, AppEnvironment env, Report report)
    {
        var named = Catalog.All.Where(s => (key.Contains(':') ? s.QualifiedKey : s.Key) == key).ToList();
        var candidates = named.Where(s => scope.Contains(s.FileType)).ToList();
        switch (candidates.Count)
        {
            case 1:
                return candidates[0];
            case 0 when named.Count > 0:
                ContextCheck.Verify([named[0].FileType], env, report); // reports what this run lacks
                return null;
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
