using Settle.Results;
using Settle.Windows;

namespace Settle.Tests;

/// <summary>
/// newUserAccounts.regionalFormat, which writes the Default profile's hive that new accounts start from, against an
/// in-memory registry.
/// </summary>
public class NewUserAccountsTests
{
    const string Key = "windows-machine:newUserAccounts.regionalFormat.shortDate";
    const string Hive = FakeEnvironment.DefaultProfile + @"\NTUSER.DAT";
    const string International = @"Control Panel\International";

    const string AllFormats = """
        "shortDate": "yyyy-MM-dd", "longDate": "dddd, dd MMMM yyyy", "shortTime": "HH:mm", "longTime": "HH:mm:ss"
        """;

    static RegistryValueName Value(string name) => FakeRegistry.InHive(Hive, International, name);

    /// <summary>An elevated run on a PC whose Default profile stores no formats, as on a clean install, and a file that asks for the given ones.</summary>
    static FakeEnvironment With(string formats)
    {
        var env = new FakeEnvironment { Elevated = true };
        env.Registry.HiveFiles.Add(Hive);
        env.Files["m.json"] = $$"""
            { "$schema": "https://settle-tool.github.io/schemas/windows-machine/v1.json", "newUserAccounts": { "regionalFormat": { {{formats}} } } }
            """;
        return env;
    }

    static FakeEnvironment WithShortDate(string wanted, string? stored = null)
    {
        var env = With($"\"shortDate\": \"{wanted}\"");
        if (stored is not null)
            env.Registry.Set(Value("sShortDate"), new StringData(stored));
        return env;
    }

    [Fact]
    public void Apply_writes_each_format_and_what_derives_from_it_to_the_Default_profile()
    {
        var env = With(AllFormats);

        Assert.Equal(ExitCodes.Success, env.Run("apply", "m.json"));
        foreach (var (name, value) in new[]
        {
            ("sShortDate", "yyyy-MM-dd"), ("iDate", "2"), ("sDate", "-"), ("sLongDate", "dddd, dd MMMM yyyy"), ("sShortTime", "HH:mm"),
            ("sTimeFormat", "HH:mm:ss"), ("iTime", "1"), ("iTLZero", "1"), ("iTimePrefix", "0"), ("sTime", ":"),
        })
        {
            Assert.Equal(new StringData(value), env.Registry.Read(Value(name)));
        }
        Assert.Equal(10, env.Registry.Changes.Count);
        Assert.Empty(env.Registry.LoadedHives);
        Assert.Equal(0, env.RegionalFormats.Notifications);
        Assert.Empty(env.Stderr.ToString());

        env.Registry.Changes.Clear();
        Assert.Equal(ExitCodes.Success, env.Run("apply", "m.json"));
        Assert.Empty(env.Registry.Changes);
        Assert.Empty(env.Registry.LoadedHives);
    }

    /// <summary>Absent means don't touch, in the Default profile too: no other value, not even the locale, is written.</summary>
    [Fact]
    public void Apply_writes_only_the_formats_the_file_names()
    {
        var env = WithShortDate("yyyy-MM-dd");

        Assert.Equal(ExitCodes.Success, env.Run("apply", "m.json"));
        Assert.Equal(
            [$"set {Value("sShortDate")} = REG_SZ \"yyyy-MM-dd\"", $"set {Value("iDate")} = REG_SZ \"2\"", $"set {Value("sDate")} = REG_SZ \"-\""],
            env.Registry.Changes);
    }

    [Fact]
    public void Restore_deletes_formats_that_were_absent_and_what_derives_from_them()
    {
        var env = With(AllFormats);
        Assert.Equal(ExitCodes.Success, env.Run("apply", "m.json"));

        Assert.Equal(ExitCodes.Success, env.Run("restore"));
        foreach (var name in (string[])["sShortDate", "iDate", "sDate", "sLongDate", "sShortTime", "sTimeFormat", "iTime", "iTLZero", "iTimePrefix", "sTime"])
            Assert.Null(env.Registry.Read(Value(name)));
        Assert.False(env.Files.ContainsKey(FakeEnvironment.MachineState));
        Assert.Empty(env.Registry.LoadedHives);
    }

    [Fact]
    public void Restore_puts_back_a_stored_format_and_what_derives_from_it()
    {
        var env = WithShortDate("yyyy-MM-dd", "dd.MM.yyyy");
        Assert.Equal(ExitCodes.Success, env.Run("apply", "m.json"));

        Assert.Equal(ExitCodes.Success, env.Run("restore"));
        Assert.Equal(new StringData("dd.MM.yyyy"), env.Registry.Read(Value("sShortDate")));
        Assert.Equal(new StringData("1"), env.Registry.Read(Value("iDate")));
        Assert.Equal(new StringData("."), env.Registry.Read(Value("sDate")));
    }

    /// <summary>A clean install's Default profile has no International key at all.</summary>
    [Fact]
    public void An_absent_format_is_the_profiles_locales_or_else_the_systems()
    {
        Assert.Equal(ExitCodes.Success, WithShortDate("M/d/yyyy").Run("check", "m.json"));
        Assert.Equal(ExitCodes.Incomplete, WithShortDate("yyyy-MM-dd").Run("check", "m.json"));

        var german = WithShortDate("dd.MM.yyyy");
        german.Registry.Set(Value("LocaleName"), new StringData("de-DE"));
        Assert.Equal(ExitCodes.Success, german.Run("check", "m.json"));
    }

    [Fact]
    public void Check_loads_the_hive_and_unloads_it_again()
    {
        var env = WithShortDate("yyyy-MM-dd", "yyyy-MM-dd");

        Assert.Equal(ExitCodes.Success, env.Run("check", "m.json"));
        Assert.Empty(env.Registry.LoadedHives);
        Assert.Empty(env.Registry.Changes);
    }

    [Fact]
    public void A_stored_format_settle_does_not_understand_is_an_error()
    {
        var env = WithShortDate("yyyy-MM-dd", "banana");

        Assert.Equal(ExitCodes.Error, env.Run("apply", "m.json"));
        Assert.Contains("sShortDate holds REG_SZ \"banana\"; expected a date format.", env.Stderr.ToString(), StringComparison.Ordinal);
        Assert.Empty(env.Registry.Changes);
        Assert.Empty(env.Registry.LoadedHives);
    }

    [Fact]
    public void A_hive_another_program_has_loaded_is_an_error()
    {
        var env = WithShortDate("yyyy-MM-dd");
        env.Registry.HivesLoadedElsewhere.Add(Hive);

        Assert.Equal(ExitCodes.Error, env.Run("check", "m.json"));
        Assert.Equal(
            $"{Key}: cannot tell the current value: Cannot load {Hive}, because another program has it loaded.",
            env.Stderr.ToString().Trim());
    }

    [Fact]
    public void A_failed_write_still_unloads_the_hive()
    {
        var env = WithShortDate("yyyy-MM-dd");
        env.Registry.FailWrites = true;

        Assert.Equal(ExitCodes.Error, env.Run("apply", "m.json"));
        Assert.Contains($"{Key}: could not write \"yyyy-MM-dd\": Access is denied.", env.Stderr.ToString(), StringComparison.Ordinal);
        Assert.Empty(env.Registry.LoadedHives);
    }

    [Fact]
    public void The_accounts_that_exist_keep_their_formats()
    {
        var env = With(AllFormats);
        env.Registry.AddKey(RegistryRoot.Users, $@".DEFAULT\{International}");

        Assert.Equal(ExitCodes.Success, env.Run("apply", "m.json"));
        Assert.All(env.Registry.Changes, c => Assert.StartsWith($@"set HKU\<{Hive}>\{International}\", c, StringComparison.Ordinal));
    }

    [Fact]
    public void Changing_what_new_accounts_start_with_needs_elevation()
    {
        var env = WithShortDate("yyyy-MM-dd");
        env.Elevated = false;

        Assert.Equal(ExitCodes.Error, env.Run("apply", "m.json"));
        Assert.Empty(env.Registry.Changes);
    }
}
