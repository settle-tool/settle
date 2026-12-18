using Settle.Results;

namespace Settle.Settings;

/// <summary>What must hold before settings can be written, and keep holding while they are, such as a closed browser.</summary>
internal abstract class WritePrecondition
{
    /// <summary>Makes the precondition hold until the result is disposed, or returns null if it does not.</summary>
    /// <param name="allowed">The changes with side effects that the user allowed, which may make it hold.</param>
    /// <param name="unmet">What to tell the user when it does not hold.</param>
    protected abstract IDisposable? TryHold(SettingContext context, Permissions allowed, out string unmet);

    /// <summary>Holds every precondition these settings have. If any does not hold, none is held, and each is reported.</summary>
    /// <returns>What to dispose after the writes (again is harmless), or null if nothing may be written.</returns>
    public static IDisposable? HoldAll(IEnumerable<Setting> settings, SettingContext context, Permissions allowed, Report report)
    {
        var held = new Held();
        var met = true;
        foreach (var precondition in settings.Select(s => s.WritePrecondition).OfType<WritePrecondition>().Distinct())
        {
            try
            {
                if (precondition.TryHold(context, allowed, out var unmet) is { } hold)
                {
                    held.Add(hold);
                    continue;
                }
                report.Add(new Finding(FindingKind.ActionNeeded, unmet));
            }
            catch (Exception e) when (Engine.IsStorageError(e))
            {
                report.Add(new Finding(FindingKind.Failure, $"Nothing was changed: {e.Message}"));
            }
            met = false;
        }
        if (met)
            return held;
        held.Dispose();
        return null;
    }

    sealed class Held : IDisposable
    {
        readonly List<IDisposable> holds = [];

        public void Add(IDisposable hold) => holds.Add(hold);

        public void Dispose()
        {
            holds.ForEach(h => h.Dispose());
            holds.Clear();
        }
    }
}
