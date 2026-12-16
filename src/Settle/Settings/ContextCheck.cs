using Settle.Files;
using Settle.Results;

namespace Settle.Settings;

/// <summary>Verifies that settle runs in the context every file in the run requires.</summary>
internal static class ContextCheck
{
    /// <returns>Whether every file's context holds.</returns>
    public static bool Verify(IReadOnlyList<SettingsFile> files, AppEnvironment env, Report report) =>
        Verify([.. files.Select(f => f.Type)], env, report);

    /// <returns>Whether every file type's context holds.</returns>
    public static bool Verify(IReadOnlyList<FileType> types, AppEnvironment env, Report report)
    {
        if (types.Count == 0)
            return true;
        var accounts = env.GetAccounts();
        var configuresPc = types.Any(t => !t.ConfiguresSignedInAccount);
        var problem =
            types.Any(t => t.ConfiguresSignedInAccount) && !IsSignedIn(accounts) ? NotSignedIn(accounts, configuresPc)
            : configuresPc && !accounts.Elevated ? "Machine files configure this PC for every account, so settle must run elevated. Run it from a terminal opened with 'Run as administrator'."
            : null;
        if (problem is null)
            return true;
        report.Add(new Finding(FindingKind.Failure, problem));
        return false;
    }

    /// <summary>
    /// The file types this run could apply, whose state restore and forget act on: user ones as the signed-in account,
    /// machine ones when elevated.
    /// </summary>
    /// <returns>The file types, or null if there are none, which is reported.</returns>
    public static IReadOnlyList<FileType>? Scope(AppEnvironment env, Report report)
    {
        var accounts = env.GetAccounts();
        var types = FileType.All.Where(t => t.ConfiguresSignedInAccount ? IsSignedIn(accounts) : accounts.Elevated).ToList();
        if (types.Count > 0)
            return types;
        report.Add(new Finding(FindingKind.Failure, NotSignedIn(accounts, configuresPc: false)));
        return null;
    }

    /// <summary>
    /// A user file run as another account, for example after a standard user enters an admin's credentials at a UAC prompt,
    /// would configure that account's hive instead.
    /// </summary>
    static bool IsSignedIn(Accounts accounts) =>
        accounts.Session is not null && string.Equals(accounts.Process, accounts.Session, StringComparison.OrdinalIgnoreCase);

    /// <param name="configuresPc">Whether the run also has machine files, which that account may have to run elevated as another one.</param>
    static string NotSignedIn(Accounts accounts, bool configuresPc)
    {
        if (accounts.Session is null)
            return "User files configure the account signed in to this session, but no account is signed in to it. Run settle from a signed-in desktop session.";
        var advice = configuresPc
            ? "Run the machine files on their own, then the user files without 'Run as administrator'."
            : "Run settle without 'Run as administrator'.";
        return $"User files configure the account signed in to this session, {accounts.Session}, but settle is running as {accounts.Process}. {advice}";
    }
}
