namespace Settle.Files;

internal sealed record FileType(string Name)
{
    public const string SchemaBase = "https://settle-tool.github.io/";
    public const int SchemaVersion = 1;

    public static readonly FileType WindowsMachine = new("windows-machine");
    public static readonly FileType WindowsUser = new("windows-user");
    public static readonly FileType Edge = new("edge");
    public static readonly FileType Chrome = new("chrome");

    public static IReadOnlyList<FileType> All { get; } = [WindowsMachine, WindowsUser, Edge, Chrome];

    public string SchemaUrl => $"{SchemaBase}{Name}/v{SchemaVersion}.json";
}
