using Settle.Results;
using Settle.Windows;

namespace Settle.Tests;

/// <summary>
/// The Windows Security warnings that Windows keeps for the whole PC, which settle reads from the registry but cannot dismiss,
/// against an in-memory registry. One of them is about the account, and so is in its file.
/// </summary>
public class DismissedWarningTests
{
    const string OneDrive = "ads.windowsSecurity";
    const string AppsAndFiles = "windowsSecurity.warnings.appsAndFilesSmartScreen";

    const string State = @"SOFTWARE\Microsoft\Windows Security Health\State";

    /// <summary>Each key, and where Windows stores its dismissal.</summary>
    static readonly IReadOnlyDictionary<string, RegistryValueName> Stored = Locations(FakeEnvironment.Sid);

    public static TheoryData<string> Keys => [.. Stored.Keys];
    public static TheoryData<string> KeysOfOthers => [.. Stored.Keys.Where(k => k != AppsAndFiles)];

    internal static IReadOnlyDictionary<string, RegistryValueName> Locations(string sid) => new Dictionary<string, RegistryValueName>
    {
        ["windowsSecurity.warnings.cloudDeliveredProtection"] = new(RegistryRoot.LocalMachine, State, "Defender_CloudProtectionDisabled"),
        ["windowsSecurity.warnings.automaticSampleSubmission"] = new(RegistryRoot.LocalMachine, State, "Defender_AutoSampleSubmissionDisabled"),
        [AppsAndFiles] = new(RegistryRoot.LocalMachine, State, "AppAndBrowser_AppRepSmartScreenOff"),
        [OneDrive] = new(RegistryRoot.LocalMachine, $@"{State}\Dynamic", OneDriveName(sid)),
    };

    static string OneDriveName(string sid) => $"{sid}!DataProtection_CloudBackupProviderSetupRequired!{{00000000-0000-0000-0000-000000000000}}";

    internal static string FileType(string key) => key == OneDrive ? "windows-user" : "windows-machine";

    /// <summary>The key with its value, nested as a file has it.</summary>
    internal static string Setting(string key, bool value) =>
        key.Split('.').Reverse().Aggregate(value ? "true" : "false", (inner, name) => $$"""{ "{{name}}": {{inner}} }""")[1..^1];

    static FakeEnvironment With(string key, bool value, RegistryData? stored)
    {
        var env = new FakeEnvironment { Elevated = FileType(key) == "windows-machine" };
        if (stored is not null)
            env.Registry.Set(Stored[key], stored);
        env.Files["f.json"] = $$"""
            { "$schema": "https://settle-tool.github.io/schemas/{{FileType(key)}}/v1.json", {{Setting(key, value)}} }
            """;
        return env;
    }

    [Theory]
    [MemberData(nameof(Keys))]
    public void Check_reads_a_dismissal_as_false(string key)
    {
        foreach (var value in (bool[])[true, false])
        {
            Assert.Equal(value ? ExitCodes.Success : ExitCodes.Incomplete, With(key, value, null).Run("check", "f.json"));
            Assert.Equal(value ? ExitCodes.Incomplete : ExitCodes.Success, With(key, value, new DwordData(0)).Run("check", "f.json"));
        }
    }

    /// <summary>Windows overwrites the values with what it keeps in memory, so settle leaves them alone.</summary>
    [Theory]
    [MemberData(nameof(Keys))]
    public void Apply_lists_the_steps_to_dismiss_and_changes_nothing(string key)
    {
        var env = With(key, false, null);

        Assert.Equal(ExitCodes.Incomplete, env.Run("apply", "--allow-uia", "f.json"));
        var error = env.Stderr.ToString();
        Assert.Contains($"{FileType(key)}:{key}: settle cannot change this to false, so do it by hand: Windows Security > ", error, StringComparison.Ordinal);
        Assert.Contains(" > Dismiss > Restart Windows, which stores the dismissal only then (windowsdefender://", error, StringComparison.Ordinal);
        AssertUntouched(env);
    }

    [Fact]
    public void A_warning_that_turning_its_switch_brings_back_has_steps_for_that()
    {
        var env = With(AppsAndFiles, true, new DwordData(0));

        Assert.Equal(ExitCodes.Incomplete, env.Run("apply", "f.json"));
        Assert.Contains("settle cannot change this to true, so do it by hand", env.Stderr.ToString(), StringComparison.Ordinal);
        Assert.Contains("Check apps and files > Turn it on and off again", env.Stderr.ToString(), StringComparison.Ordinal);
        AssertUntouched(env);
    }

    /// <summary>Steps that nobody has seen work would mislead.</summary>
    [Theory]
    [MemberData(nameof(KeysOfOthers))]
    public void The_other_warnings_cannot_come_back(string key)
    {
        foreach (var command in (string[])["check", "apply"])
        {
            var env = With(key, true, new DwordData(0));

            Assert.Equal(ExitCodes.Incomplete, env.Run(command, "f.json"));
            Assert.Contains("no way to bring this warning back is known, so true cannot take effect", env.Stderr.ToString(), StringComparison.Ordinal);
            AssertUntouched(env);
        }
    }

    [Theory]
    [MemberData(nameof(Keys))]
    public void Anything_but_0_is_an_error(string key)
    {
        foreach (var stored in (RegistryData[])[new DwordData(1), new StringData("0")])
        {
            var env = With(key, false, stored);

            Assert.Equal(ExitCodes.Error, env.Run("check", "f.json"));
            Assert.Contains($"{key}: cannot tell the current value", env.Stderr.ToString(), StringComparison.Ordinal);
        }
    }

    /// <summary>The value under Persist was there while Windows Security showed the warning.</summary>
    [Fact]
    public void Another_account_and_what_Persist_holds_do_not_count()
    {
        var env = With(OneDrive, true, null);
        env.Registry.Set(Stored[OneDrive] with { Name = OneDriveName("S-1-5-21-1-2-3-1002") }, new DwordData(0));
        env.Registry.Set(Stored[OneDrive] with { Key = $@"{State}\Persist" }, new DwordData(0));

        Assert.Equal(ExitCodes.Success, env.Run("check", "f.json"));
    }

    static void AssertUntouched(FakeEnvironment env)
    {
        Assert.Empty(env.Registry.Changes);
        Assert.False(env.Files.ContainsKey(FakeEnvironment.MachineState));
        Assert.False(env.Files.ContainsKey(FakeEnvironment.UserState));
    }
}
