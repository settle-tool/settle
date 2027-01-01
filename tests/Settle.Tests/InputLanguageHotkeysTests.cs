using Settle.Results;
using Settle.Windows;

namespace Settle.Tests;

/// <summary>
/// inputLanguageHotkeys, systemAccounts.inputLanguageHotkeys, and newUserAccounts.inputLanguageHotkeys, against an in-memory
/// registry. While Layout Hotkey is absent, the dialog derives the layout's hotkey from the language's, so changing one may
/// need the other kept in place.
/// </summary>
public class InputLanguageHotkeysTests
{
    const string Toggle = @"Keyboard Layout\Toggle";
    const string LanguageKey = "windows-user:inputLanguageHotkeys.switchInputLanguage";
    const string LayoutKey = "windows-user:inputLanguageHotkeys.switchKeyboardLayout";
    static readonly string[] Hives = [".DEFAULT", "S-1-5-19", "S-1-5-20"];

    static readonly RegistryValueName Language = new(RegistryRoot.CurrentUser, Toggle, "Language Hotkey");
    static readonly RegistryValueName Layout = new(RegistryRoot.CurrentUser, Toggle, "Layout Hotkey");
    static readonly RegistryValueName Legacy = new(RegistryRoot.CurrentUser, Toggle, "Hotkey");

    static RegistryValueName InHive(string hive, RegistryValueName value) => value with { Root = RegistryRoot.Users, Key = $@"{hive}\{Toggle}" };

    /// <summary>A stock account, whose Toggle key holds no values, and a user file with these hotkeys.</summary>
    static FakeEnvironment User(string hotkeys, string? language = null, string? layout = null)
    {
        var env = new FakeEnvironment();
        env.Registry.AddKey(RegistryRoot.CurrentUser, Toggle);
        if (language is not null)
            env.Registry.Set(Language, new StringData(language));
        if (layout is not null)
            env.Registry.Set(Layout, new StringData(layout));
        env.Files["u.json"] = $$"""
            { "$schema": "https://settle-tool.github.io/schemas/windows-user/v1.json", "inputLanguageHotkeys": { {{hotkeys}} } }
            """;
        return env;
    }

    /// <summary>A stock PC, whose system accounts have no Toggle key, and a machine file with these hotkeys.</summary>
    static FakeEnvironment Machine(string hotkeys)
    {
        var env = new FakeEnvironment { Elevated = true };
        foreach (var hive in Hives)
            env.Registry.AddKey(RegistryRoot.Users, hive);
        env.Files["m.json"] = $$"""
            { "$schema": "https://settle-tool.github.io/schemas/windows-machine/v1.json", "systemAccounts": { "inputLanguageHotkeys": { {{hotkeys}} } } }
            """;
        return env;
    }

    const string DefaultHive = FakeEnvironment.DefaultProfile + @"\NTUSER.DAT";
    const string NewUserLanguageKey = "windows-machine:newUserAccounts.inputLanguageHotkeys.switchInputLanguage";

    static RegistryValueName InDefaultProfile(RegistryValueName value) => FakeRegistry.InHive(DefaultHive, Toggle, value.Name);

    /// <summary>A stock PC, whose Default profile stores no hotkeys, and a machine file with these ones for new accounts.</summary>
    static FakeEnvironment NewUsers(string hotkeys)
    {
        var env = new FakeEnvironment { Elevated = true };
        env.Registry.HiveFiles.Add(DefaultHive);
        env.Files["m.json"] = $$"""
            { "$schema": "https://settle-tool.github.io/schemas/windows-machine/v1.json", "newUserAccounts": { "inputLanguageHotkeys": { {{hotkeys}} } } }
            """;
        return env;
    }

    static string Both(string language, string layout) => $"\"switchInputLanguage\": {language}, \"switchKeyboardLayout\": {layout}";

    [Fact]
    public void Apply_turns_both_hotkeys_off_and_restore_removes_what_it_wrote()
    {
        var env = User(Both("false", "false"));

        Assert.Equal(ExitCodes.Incomplete, env.Run("check", "u.json"));
        env.Stderr.GetStringBuilder().Clear();
        Assert.Equal(ExitCodes.Success, env.Run("apply", "u.json"));
        Assert.Equal(new StringData("3"), env.Registry.Read(Language));
        Assert.Equal(new StringData("3"), env.Registry.Read(Layout));
        Assert.Null(env.Registry.Read(Legacy));
        Assert.Equal(ExitCodes.Success, env.Run("check", "u.json"));
        env.Registry.Changes.Clear();
        Assert.Equal(ExitCodes.Success, env.Run("apply", "u.json"));
        Assert.Empty(env.Registry.Changes);

        Assert.Equal(ExitCodes.Success, env.Run("restore"));
        Assert.Null(env.Registry.Read(Language));
        Assert.Null(env.Registry.Read(Layout));
        Assert.False(env.Files.ContainsKey(FakeEnvironment.UserState));
        Assert.Empty(env.Stderr.ToString());
    }

    [Theory]
    [InlineData(null, null, "\"leftAltShift\"", "\"ctrlShift\"")]
    [InlineData("1", null, "\"leftAltShift\"", "\"ctrlShift\"")]
    [InlineData("2", null, "\"ctrlShift\"", "\"leftAltShift\"")]
    [InlineData("3", null, "false", "\"leftAltShift\"")]
    [InlineData("4", null, "\"graveAccent\"", "\"leftAltShift\"")]
    [InlineData(null, "1", "\"leftAltShift\"", "\"leftAltShift\"")]
    [InlineData("2", "2", "\"ctrlShift\"", "\"ctrlShift\"")]
    [InlineData("1", "3", "\"leftAltShift\"", "false")]
    [InlineData("3", "4", "false", "\"graveAccent\"")]
    public void Each_stored_value_reads_as_the_dialog_shows_it(string? language, string? layout, string expectedLanguage, string expectedLayout)
    {
        var env = User($"\"switchInputLanguage\": {expectedLanguage}", language, layout);
        Assert.Equal(ExitCodes.Success, env.Run("check", "u.json"));

        env.Files["u.json"] = env.Files["u.json"].Replace($"\"switchInputLanguage\": {expectedLanguage}", $"\"switchKeyboardLayout\": {expectedLayout}", StringComparison.Ordinal);
        Assert.Equal(ExitCodes.Success, env.Run("check", "u.json"));
    }

    /// <summary>The dialog falls back to the legacy value, which settle never writes, so restoring "absent" brings it back.</summary>
    [Fact]
    public void Without_a_language_hotkey_the_legacy_value_applies()
    {
        var env = User(Both("false", "false"));
        env.Registry.Set(Legacy, new StringData("2"));
        env.Files["c.json"] = env.Files["u.json"].Replace(Both("false", "false"), Both("\"ctrlShift\"", "\"leftAltShift\""), StringComparison.Ordinal);
        Assert.Equal(ExitCodes.Success, env.Run("check", "c.json"));

        Assert.Equal(ExitCodes.Success, env.Run("apply", "u.json"));
        Assert.Equal(new StringData("2"), env.Registry.Read(Legacy));
        Assert.Equal(ExitCodes.Success, env.Run("restore"));
        Assert.Equal(ExitCodes.Success, env.Run("check", "c.json"));
    }

    [Fact]
    public void A_missing_Toggle_key_holds_the_stock_hotkeys()
    {
        var env = new FakeEnvironment();
        env.Files["u.json"] = User(Both("\"leftAltShift\"", "\"ctrlShift\"")).Files["u.json"];

        Assert.Equal(ExitCodes.Success, env.Run("check", "u.json"));
    }

    [Theory]
    [InlineData("Language Hotkey", "5")]
    [InlineData("Layout Hotkey", "5")]
    [InlineData("Language Hotkey", "")]
    public void A_stored_value_settle_does_not_understand_is_an_error(string name, string data)
    {
        var env = User(Both("false", "false"));
        env.Registry.Set(new RegistryValueName(RegistryRoot.CurrentUser, Toggle, name), new StringData(data));

        Assert.Equal(ExitCodes.Error, env.Run("apply", "u.json"));
        Assert.Contains($@"cannot tell the current value: HKCU\Keyboard Layout\Toggle\{name} holds REG_SZ ""{data}"", which settle does not recognize.", env.Stderr.ToString(), StringComparison.Ordinal);
        Assert.Empty(env.Registry.Changes);
    }

    /// <summary>Writing only the language's hotkey would change the layout's, which the dialog derives while it is absent.</summary>
    [Fact]
    public void Changing_one_hotkey_keeps_the_other_where_it_was()
    {
        var env = User("\"switchInputLanguage\": false");

        Assert.Equal(ExitCodes.Success, env.Run("apply", "u.json"));
        Assert.Equal(new StringData("3"), env.Registry.Read(Language));
        Assert.Equal(new StringData("2"), env.Registry.Read(Layout));
        env.Files["l.json"] = env.Files["u.json"].Replace("\"switchInputLanguage\": false", "\"switchKeyboardLayout\": \"ctrlShift\"", StringComparison.Ordinal);
        Assert.Equal(ExitCodes.Success, env.Run("check", "l.json"));

        // The layout's hotkey was never changed, so restore leaves it, and it still means what it meant.
        Assert.Equal(ExitCodes.Success, env.Run("restore"));
        Assert.Null(env.Registry.Read(Language));
        Assert.Equal(ExitCodes.Success, env.Run("check", "l.json"));
    }

    /// <summary>The batch writes both, so a combination can move from one hotkey to the other in one run.</summary>
    [Fact]
    public void Hotkeys_can_swap_combinations()
    {
        var env = User(Both("\"ctrlShift\"", "\"leftAltShift\""), language: "1", layout: "2");

        Assert.Equal(ExitCodes.Success, env.Run("apply", "u.json"));
        Assert.Equal(new StringData("2"), env.Registry.Read(Language));
        Assert.Equal(new StringData("1"), env.Registry.Read(Layout));
        Assert.Empty(env.Stderr.ToString());
    }

    /// <summary>
    /// One combination cannot switch both. The dialog would take it from the other hotkey, but the file did not ask for
    /// that, so settle changes neither.
    /// </summary>
    [Fact]
    public void A_combination_the_other_hotkey_already_uses_is_left_to_the_user()
    {
        var env = User("\"switchInputLanguage\": \"ctrlShift\"");

        Assert.Equal(ExitCodes.Incomplete, env.Run("apply", "u.json"));
        Assert.Contains(
            $"{LanguageKey}: settle could not change this to \"ctrlShift\", because switchKeyboardLayout already uses \"ctrlShift\", and one key combination can switch only one of them. Do it by hand:",
            env.Stderr.ToString(), StringComparison.Ordinal);
        Assert.Empty(env.Registry.Changes);
    }

    [Theory]
    [InlineData("\"ctrlShift\"")]
    [InlineData("\"leftAltShift\"")]
    [InlineData("\"graveAccent\"")]
    public void The_same_combination_for_both_is_an_invalid_file(string combination)
    {
        var env = User(Both(combination, combination));

        Assert.Equal(ExitCodes.Error, env.Run("check", "u.json"));
        Assert.Equal(
            $"u.json: 'inputLanguageHotkeys.switchInputLanguage' and 'inputLanguageHotkeys.switchKeyboardLayout' are both {combination}, but one key combination can switch only one of them.",
            env.Stderr.ToString().Trim());
    }

    [Fact]
    public void True_is_not_a_hotkey()
    {
        var env = User("\"switchInputLanguage\": true");

        Assert.Equal(ExitCodes.Error, env.Run("check", "u.json"));
        Assert.Contains("must be false or one of \"leftAltShift\", \"ctrlShift\", \"graveAccent\"", env.Stderr.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void The_system_accounts_get_the_hotkeys_in_each_hive_and_restore_removes_them()
    {
        var env = Machine(Both("false", "false"));

        Assert.Equal(ExitCodes.Incomplete, env.Run("check", "m.json"));
        env.Stderr.GetStringBuilder().Clear();
        Assert.Equal(ExitCodes.Success, env.Run("apply", "m.json"));
        foreach (var hive in Hives)
        {
            Assert.Equal(new StringData("3"), env.Registry.Read(InHive(hive, Language)));
            Assert.Equal(new StringData("3"), env.Registry.Read(InHive(hive, Layout)));
        }
        Assert.Equal(6, env.Registry.Changes.Count);
        Assert.Equal(ExitCodes.Success, env.Run("check", "m.json"));

        Assert.Equal(ExitCodes.Success, env.Run("restore"));
        foreach (var hive in Hives)
        {
            Assert.Null(env.Registry.Read(InHive(hive, Language)));
            Assert.Null(env.Registry.Read(InHive(hive, Layout)));
        }
        Assert.False(env.Files.ContainsKey(FakeEnvironment.MachineState));
        Assert.Empty(env.Stderr.ToString());
    }

    [Fact]
    public void System_accounts_that_differ_are_an_error()
    {
        var env = Machine(Both("false", "false"));
        env.Registry.Set(InHive("S-1-5-19", Language), new StringData("2"));

        Assert.Equal(ExitCodes.Error, env.Run("apply", "m.json"));
        Assert.Contains(
            "windows-machine:systemAccounts.inputLanguageHotkeys.switchInputLanguage: cannot tell the current value: the system accounts' hotkeys differ "
            + "(the welcome screen has none of its own, LocalService has \"ctrlShift\", and NetworkService has none of its own), and settle could restore only one. "
            + "Make them the same with 'Copy settings...' on the Administrative tab of the Region control panel, then run settle again.",
            env.Stderr.ToString(), StringComparison.Ordinal);
        Assert.Empty(env.Registry.Changes);
    }

    /// <summary>A hive that is not loaded must not read as one without hotkeys.</summary>
    [Fact]
    public void A_system_account_whose_hive_is_missing_is_an_error()
    {
        var env = new FakeEnvironment { Elevated = true };
        env.Files["m.json"] = Machine(Both("false", "false")).Files["m.json"];

        Assert.Equal(ExitCodes.Error, env.Run("check", "m.json"));
        Assert.Contains(@"cannot tell the current value: HKU\.DEFAULT does not exist.", env.Stderr.ToString(), StringComparison.Ordinal);
    }

    /// <summary>Only the Default profile's hive changes, so the accounts that exist keep their hotkeys.</summary>
    [Fact]
    public void New_accounts_get_the_hotkeys_from_the_Default_profile_and_restore_removes_them()
    {
        var env = NewUsers(Both("false", "false"));

        Assert.Equal(ExitCodes.Incomplete, env.Run("check", "m.json"));
        Assert.Empty(env.Registry.LoadedHives);
        env.Stderr.GetStringBuilder().Clear();
        Assert.Equal(ExitCodes.Success, env.Run("apply", "m.json"));
        Assert.Equal(
            [$"set {InDefaultProfile(Language)} = REG_SZ \"3\"", $"set {InDefaultProfile(Layout)} = REG_SZ \"3\""],
            env.Registry.Changes);
        Assert.Empty(env.Registry.LoadedHives);
        Assert.Equal(ExitCodes.Success, env.Run("check", "m.json"));
        env.Registry.Changes.Clear();
        Assert.Equal(ExitCodes.Success, env.Run("apply", "m.json"));
        Assert.Empty(env.Registry.Changes);

        Assert.Equal(ExitCodes.Success, env.Run("restore"));
        Assert.Null(env.Registry.Read(InDefaultProfile(Language)));
        Assert.Null(env.Registry.Read(InDefaultProfile(Layout)));
        Assert.False(env.Files.ContainsKey(FakeEnvironment.MachineState));
        Assert.Empty(env.Registry.LoadedHives);
        Assert.Empty(env.Stderr.ToString());
    }

    [Fact]
    public void Changing_one_hotkey_of_new_accounts_keeps_the_other_where_it_was()
    {
        var env = NewUsers("\"switchInputLanguage\": false");

        Assert.Equal(ExitCodes.Success, env.Run("apply", "m.json"));
        Assert.Equal(new StringData("3"), env.Registry.Read(InDefaultProfile(Language)));
        Assert.Equal(new StringData("2"), env.Registry.Read(InDefaultProfile(Layout)));
        Assert.Empty(env.Registry.LoadedHives);
    }

    [Fact]
    public void A_Default_profile_another_program_has_loaded_is_an_error()
    {
        var env = NewUsers("\"switchInputLanguage\": false");
        env.Registry.HivesLoadedElsewhere.Add(DefaultHive);

        Assert.Equal(ExitCodes.Error, env.Run("check", "m.json"));
        Assert.Equal(
            $"{NewUserLanguageKey}: cannot tell the current value: Cannot load {DefaultHive}, because another program has it loaded.",
            env.Stderr.ToString().Trim());
    }

    [Theory]
    [InlineData("\"switchInputLanguage\": false")]
    [InlineData("\"switchInputLanguage\": false, \"switchKeyboardLayout\": false")]
    public void A_failed_write_for_new_accounts_still_unloads_the_hive(string hotkeys)
    {
        var env = NewUsers(hotkeys);
        env.Registry.FailWrites = true;

        Assert.Equal(ExitCodes.Error, env.Run("apply", "m.json"));
        Assert.Contains($"{NewUserLanguageKey}: could not write false: Access is denied.", env.Stderr.ToString(), StringComparison.Ordinal);
        Assert.Empty(env.Registry.LoadedHives);
    }
}
