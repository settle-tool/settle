namespace Settle.Files;

/// <param name="ConfiguresSignedInAccount">
/// Whether files of this type must run as the account signed in to the session. The others configure the PC, and must run
/// elevated.
/// </param>
internal sealed record FileType(string Name, bool ConfiguresSignedInAccount)
{
    public const string SchemaBase = "https://settle-tool.github.io/schemas/";
    public const int SchemaVersion = 1;

    public static readonly FileType WindowsMachine = new("windows-machine", ConfiguresSignedInAccount: false);
    public static readonly FileType WindowsUser = new("windows-user", ConfiguresSignedInAccount: true);
    public static readonly FileType Edge = new("edge", ConfiguresSignedInAccount: true);
    public static readonly FileType Chrome = new("chrome", ConfiguresSignedInAccount: true);

    public static IReadOnlyList<FileType> All { get; } = [WindowsMachine, WindowsUser, Edge, Chrome];

    public string SchemaUrl => $"{SchemaBase}{Name}/v{SchemaVersion}.json";
}
