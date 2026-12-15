using Settle.Files;
using Settle.Results;

namespace Settle.Settings;

/// <summary>Verifies that settle runs in the context every file in the run requires.</summary>
internal static class ContextCheck
{
    /// <returns>Whether every file's context holds.</returns>
    public static bool Verify(IReadOnlyList<SettingsFile> files, AppEnvironment env, Report report) =>
        Verify([.. files.Select(f => f.Type)], env, report);

    /// <summary>Verifies the context for acting on these file types, as restore and forget do.</summary>
    /// <returns>Whether every file type's context holds.</returns>
    public static bool Verify(IReadOnlyList<FileType> types, AppEnvironment env, Report report)
    {
        if (!types.Any(t => t.ConfiguresSignedInAccount))
            return true;

        // A user file run as another account, for example after a standard user enters an admin's
        // credentials at a UAC prompt, would configure that account's hive instead.
        var accounts = env.GetAccounts();
        if (accounts.Session is null)
        {
            report.Add(new Finding(
                FindingKind.Failure,
                "User files configure the account signed in to this session, but no account is signed in to it. Run settle from a signed-in desktop session."));
            return false;
        }
        if (!string.Equals(accounts.Process, accounts.Session, StringComparison.OrdinalIgnoreCase))
        {
            report.Add(new Finding(
                FindingKind.Failure,
                $"User files configure the account signed in to this session, {accounts.Session}, but settle is running as {accounts.Process}. Run settle without 'Run as administrator'."));
            return false;
        }
        return true;
    }
}
