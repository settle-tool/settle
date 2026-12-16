using Settle.Results;
using Settle.Windows;

namespace Settle.Tests;

/// <summary>systemAccounts.regionalFormat, which keeps three accounts' hives the same, against an in-memory registry.</summary>
public class SystemAccountsTests
{
    const string Key = "windows-machine:systemAccounts.regionalFormat.shortDate";
    static readonly string[] Hives = [".DEFAULT", "S-1-5-19", "S-1-5-20"];

    const string AllFormats = """
        "shortDate": "yyyy-MM-dd", "longDate": "dddd, dd MMMM yyyy", "shortTime": "HH:mm", "longTime": "HH:mm:ss"
        """;

    static RegistryValueName Value(string hive, string name) => new(RegistryRoot.Users, $@"{hive}\Control Panel\International", name);

    /// <summary>An elevated run on a PC whose system accounts store no formats, and a file that asks for the given ones.</summary>
    static FakeEnvironment With(string formats)
    {
        var env = new FakeEnvironment { Elevated = true };
        foreach (var hive in Hives)
            env.Registry.AddKey(RegistryRoot.Users, $@"{hive}\Control Panel\International");
        env.Files["m.json"] = $$"""
            { "$schema": "https://settle-tool.github.io/schemas/windows-machine/v1.json", "systemAccounts": { "regionalFormat": { {{formats}} } } }
            """;
        return env;
    }

    static FakeEnvironment WithShortDate(string wanted, params string?[] stored)
    {
        var env = With($"\"shortDate\": \"{wanted}\"");
        foreach (var (hive, format) in Hives.Zip(stored))
        {
            if (format is not null)
                env.Registry.Set(Value(hive, "sShortDate"), new StringData(format));
        }
        return env;
    }

    [Fact]
    public void Apply_writes_each_format_and_what_derives_from_it_for_every_system_account()
    {
        var env = With(AllFormats);

        Assert.Equal(ExitCodes.Success, env.Run("apply", "m.json"));
        foreach (var hive in Hives)
        {
            foreach (var (name, value) in new[]
            {
                ("sShortDate", "yyyy-MM-dd"), ("iDate", "2"), ("sDate", "-"), ("sLongDate", "dddd, dd MMMM yyyy"), ("sShortTime", "HH:mm"),
                ("sTimeFormat", "HH:mm:ss"), ("iTime", "1"), ("iTLZero", "1"), ("iTimePrefix", "0"), ("sTime", ":"),
            })
            {
                Assert.Equal(new StringData(value), env.Registry.Read(Value(hive, name)));
            }
        }
        Assert.Equal(30, env.Registry.Changes.Count);
        Assert.Equal(0, env.RegionalFormats.Notifications);
        Assert.Empty(env.Stderr.ToString());
        env.Registry.Changes.Clear();
        Assert.Equal(ExitCodes.Success, env.Run("apply", "m.json"));
        Assert.Empty(env.Registry.Changes);
    }

    [Fact]
    public void Restore_puts_back_the_stored_format_and_what_derives_from_it()
    {
        var env = WithShortDate("yyyy-MM-dd", "M/d/yyyy", "M/d/yyyy", "M/d/yyyy");
        Assert.Equal(ExitCodes.Success, env.Run("apply", "m.json"));

        Assert.Equal(ExitCodes.Success, env.Run("restore"));
        foreach (var hive in Hives)
        {
            Assert.Equal(new StringData("M/d/yyyy"), env.Registry.Read(Value(hive, "sShortDate")));
            Assert.Equal(new StringData("0"), env.Registry.Read(Value(hive, "iDate")));
            Assert.Equal(new StringData("/"), env.Registry.Read(Value(hive, "sDate")));
        }
        Assert.False(env.Files.ContainsKey(FakeEnvironment.MachineState));
    }

    [Fact]
    public void Restore_deletes_formats_that_were_absent_and_what_derives_from_them()
    {
        var env = With(AllFormats);
        Assert.Equal(ExitCodes.Success, env.Run("apply", "m.json"));

        Assert.Equal(ExitCodes.Success, env.Run("restore"));
        foreach (var hive in Hives)
        {
            foreach (var name in (string[])["sShortDate", "iDate", "sDate", "sLongDate", "sShortTime", "sTimeFormat", "iTime", "iTLZero", "iTimePrefix", "sTime"])
                Assert.Null(env.Registry.Read(Value(hive, name)));
        }
    }

    [Fact]
    public void An_absent_format_is_the_accounts_locales_or_else_the_systems()
    {
        Assert.Equal(ExitCodes.Success, WithShortDate("M/d/yyyy").Run("check", "m.json"));

        var german = WithShortDate("dd.MM.yyyy");
        foreach (var hive in Hives)
            german.Registry.Set(Value(hive, "LocaleName"), new StringData("de-DE"));
        Assert.Equal(ExitCodes.Success, german.Run("check", "m.json"));
    }

    /// <summary>One original cannot restore different values, so settle leaves them alone.</summary>
    [Theory]
    [InlineData("yyyy-MM-dd", "M/d/yyyy", "M/d/yyyy", "the welcome screen has \"yyyy-MM-dd\", LocalService has \"M/d/yyyy\", and NetworkService has \"M/d/yyyy\"")]
    [InlineData("M/d/yyyy", null, "M/d/yyyy", "the welcome screen has \"M/d/yyyy\", LocalService has none of its own, and NetworkService has \"M/d/yyyy\"")]
    public void Accounts_that_differ_are_an_error(string welcome, string? local, string network, string difference)
    {
        var env = WithShortDate("yyyy-MM-dd", welcome, local, network);

        Assert.Equal(ExitCodes.Error, env.Run("apply", "m.json"));
        Assert.Equal(
            $"{Key}: cannot tell the current value: the system accounts' formats differ ({difference}), and settle could restore only one. "
            + "Make them the same with 'Copy settings...' on the Administrative tab of the Region control panel, then run settle again.",
            env.Stderr.ToString().Trim());
        Assert.Empty(env.Registry.Changes);
    }

    [Fact]
    public void Accounts_without_formats_but_with_different_locales_are_an_error()
    {
        var env = WithShortDate("yyyy-MM-dd");
        env.Registry.Set(Value("S-1-5-20", "LocaleName"), new StringData("de-DE"));

        Assert.Equal(ExitCodes.Error, env.Run("check", "m.json"));
        Assert.Contains("the system accounts' formats differ", env.Stderr.ToString(), StringComparison.Ordinal);
    }

    /// <summary>A hive that is not loaded must not read as one without formats.</summary>
    [Fact]
    public void An_account_whose_hive_is_missing_is_an_error()
    {
        var env = new FakeEnvironment { Elevated = true };
        env.Files["m.json"] = With("\"shortDate\": \"M/d/yyyy\"").Files["m.json"];

        Assert.Equal(ExitCodes.Error, env.Run("check", "m.json"));
        Assert.Equal(
            $@"{Key}: cannot tell the current value: HKU\.DEFAULT\Control Panel\International does not exist.",
            env.Stderr.ToString().Trim());
    }

    [Fact]
    public void A_stored_format_settle_does_not_understand_is_an_error()
    {
        var env = WithShortDate("yyyy-MM-dd", "banana", "banana", "banana");

        Assert.Equal(ExitCodes.Error, env.Run("apply", "m.json"));
        Assert.Contains("sShortDate holds REG_SZ \"banana\"; expected a date format.", env.Stderr.ToString(), StringComparison.Ordinal);
        Assert.Empty(env.Registry.Changes);
    }

    /// <summary>The policy stops users from overriding formats, but Windows still copies formats to the system accounts under it.</summary>
    [Fact]
    public void The_policy_against_user_overrides_does_not_apply()
    {
        var env = WithShortDate("yyyy-MM-dd");
        env.Registry.Set(
            new(RegistryRoot.LocalMachine, @"Software\Policies\Microsoft\Control Panel\International", "PreventUserOverrides"), new DwordData(1));

        Assert.Equal(ExitCodes.Success, env.Run("apply", "m.json"));
        Assert.NotEmpty(env.Registry.Changes);
    }

    [Fact]
    public void The_current_accounts_own_formats_stay_as_they_are()
    {
        var env = With(AllFormats);

        Assert.Equal(ExitCodes.Success, env.Run("apply", "m.json"));
        Assert.DoesNotContain(env.Registry.Changes, c => c.Contains("HKCU", StringComparison.Ordinal));
    }
}
