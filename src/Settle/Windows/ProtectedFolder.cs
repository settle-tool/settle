using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;

namespace Settle.Windows;

/// <summary>
/// A folder under %ProgramData% that only administrators can change. Any account may create folders there, and by default
/// may add files to the ones others create, so settle sets its own permissions and refuses a folder it cannot trust.
/// </summary>
[SupportedOSPlatform("windows")]
internal static class ProtectedFolder
{
    /// <summary>Owned by Administrators, inheriting nothing: full control for SYSTEM and Administrators, read for users.</summary>
    const string Permissions = "O:BAD:P(A;OICI;FA;;;SY)(A;OICI;FA;;;BA)(A;OICI;0x1200a9;;;BU)";

    /// <summary>Creates the folder, or verifies that an existing one is settle's.</summary>
    /// <exception cref="UnauthorizedAccessException">Another account could have changed what is in the folder.</exception>
    public static void Ensure(string path)
    {
        var folder = new DirectoryInfo(path);
        if (!folder.Exists)
        {
            var security = new DirectorySecurity();
            security.SetSecurityDescriptorSddlForm(Permissions);
            folder.Create(security);
            folder.Refresh();
        }
        // A link is checked first, because reading its permissions would read its target's.
        if (folder.Attributes.HasFlag(FileAttributes.ReparsePoint) || !IsTrusted(folder.GetAccessControl()))
        {
            throw new UnauthorizedAccessException(
                $"another account could have changed what is in {path}. Delete that folder, which also discards the original values in it, then run settle again.");
        }
    }

    static bool IsTrusted(DirectorySecurity security) =>
        security.AreAccessRulesProtected
        && security.GetOwner(typeof(SecurityIdentifier)) is SecurityIdentifier owner
        && (owner.IsWellKnown(WellKnownSidType.BuiltinAdministratorsSid) || owner.IsWellKnown(WellKnownSidType.LocalSystemSid));
}
