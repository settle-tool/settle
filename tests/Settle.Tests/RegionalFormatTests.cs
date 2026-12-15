using Settle.Results;
using Settle.Windows;

namespace Settle.Tests;

/// <summary>regionalFormat, the first batch and the first text values, against an in-memory registry.</summary>
public class RegionalFormatTests
{
    static readonly RegistryValueName ShortDate = FakeRegionalFormats.Location(RegionalFormatType.ShortDate);
    static readonly RegistryValueName LongDate = FakeRegionalFormats.Location(RegionalFormatType.LongDate);
    static readonly RegistryValueName ShortTime = FakeRegionalFormats.Location(RegionalFormatType.ShortTime);
    static readonly RegistryValueName LongTime = FakeRegionalFormats.Location(RegionalFormatType.LongTime);
    static readonly RegistryValueName UserPolicy = new(
        RegistryRoot.CurrentUser, @"Software\Policies\Microsoft\Control Panel\International", "PreventUserOverrides");
    static readonly RegistryValueName MachinePolicy = UserPolicy with { Root = RegistryRoot.LocalMachine };

    const string IsoDate = "\"shortDate\": \"yyyy-MM-dd\"";
    const string AllFormats = """
        "shortDate": "yyyy-MM-dd", "longDate": "dddd, dd MMMM yyyy", "shortTime": "HH:mm", "longTime": "HH:mm:ss"
        """;

    /// <summary>An account with en-US formats and a file that asks for the given ones.</summary>
    static FakeEnvironment With(string formats)
    {
        var env = new FakeEnvironment();
        foreach (var type in Enum.GetValues<RegionalFormatType>())
            env.Registry.Set(FakeRegionalFormats.Location(type), new StringData(env.RegionalFormats.LocaleDefault(type)));
        env.Files["u.json"] =
            $$"""{ "$schema": "https://settle-tool.github.io/schemas/windows-user/v1.json", "regionalFormat": { {{formats}} } }""";
        return env;
    }

    /// <summary>The same, after a successful apply, with the record of changes and output cleared.</summary>
    static FakeEnvironment Applied(string formats)
    {
        var env = With(formats);
        Assert.Equal(ExitCodes.Success, env.Run("apply", "u.json"));
        env.Registry.Changes.Clear();
        env.ClearOutput();
        return env;
    }

    [Fact]
    public void Apply_writes_every_format_and_notifies_apps_once()
    {
        var env = With(AllFormats);

        Assert.Equal(ExitCodes.Success, env.Run("apply", "u.json"));
        Assert.Equal(
            [
                $"set {ShortDate} = REG_SZ \"yyyy-MM-dd\"",
                $"set {LongDate} = REG_SZ \"dddd, dd MMMM yyyy\"",
                $"set {ShortTime} = REG_SZ \"HH:mm\"",
                $"set {LongTime} = REG_SZ \"HH:mm:ss\"",
            ],
            env.Registry.Changes);
        Assert.Equal(1, env.RegionalFormats.Notifications);
        Assert.Empty(env.Stdout.ToString());
        Assert.Empty(env.Stderr.ToString());
    }

    [Fact]
    public void Applying_again_changes_nothing_and_notifies_no_one()
    {
        var env = Applied(AllFormats);

        Assert.Equal(ExitCodes.Success, env.Run("apply", "u.json"));
        Assert.Empty(env.Registry.Changes);
        Assert.Equal(1, env.RegionalFormats.Notifications);
    }

    [Fact]
    public void A_file_changes_only_the_formats_it_names()
    {
        var env = With(IsoDate);

        Assert.Equal(ExitCodes.Success, env.Run("apply", "-v", "u.json"));
        Assert.Equal([$"set {ShortDate} = REG_SZ \"yyyy-MM-dd\""], env.Registry.Changes);
        Assert.Equal(
            "windows-user:regionalFormat.shortDate: \"M/d/yyyy\" -> \"yyyy-MM-dd\"", env.Stdout.ToString().Trim());
    }

    [Fact]
    public void Check_reports_drift_and_changes_nothing()
    {
        var env = With(IsoDate);

        Assert.Equal(ExitCodes.Incomplete, env.Run("check", "u.json"));
        Assert.Equal(
            "windows-user:regionalFormat.shortDate: is \"M/d/yyyy\"; the file wants \"yyyy-MM-dd\".",
            env.Stderr.ToString().Trim());
        Assert.Empty(env.Registry.Changes);
        Assert.Equal(0, env.RegionalFormats.Notifications);
    }

    [Fact]
    public void One_failed_format_does_not_stop_the_others()
    {
        var env = With(AllFormats);
        env.RegionalFormats.Rejected = "dddd, dd MMMM yyyy";

        Assert.Equal(ExitCodes.Error, env.Run("apply", "u.json"));
        Assert.Equal(
            "windows-user:regionalFormat.longDate: could not write \"dddd, dd MMMM yyyy\": The parameter is incorrect.",
            env.Stderr.ToString().Trim());
        Assert.Equal(3, env.Registry.Changes.Count);
        Assert.Equal(1, env.RegionalFormats.Notifications);
    }

    [Fact]
    public void Nothing_written_means_no_notification()
    {
        var env = With(AllFormats);
        env.Registry.FailWrites = true;

        Assert.Equal(ExitCodes.Error, env.Run("apply", "u.json"));
        Assert.Equal(0, env.RegionalFormats.Notifications);
    }

    [Fact]
    public void State_records_the_formats_as_the_file_writes_them()
    {
        var env = Applied("\"longDate\": \"dddd d 'de' MMMM\"");

        Assert.Equal(
            """
            {
              "original": {
                "$schema": "https://settle-tool.github.io/schemas/windows-user/v1.json",
                "regionalFormat": {
                  "longDate": "dddd, MMMM d, yyyy"
                }
              },
              "applied": {
                "$schema": "https://settle-tool.github.io/schemas/windows-user/v1.json",
                "regionalFormat": {
                  "longDate": "dddd d 'de' MMMM"
                }
              }
            }

            """.ReplaceLineEndings("\n"),
            env.Files[FakeEnvironment.UserState]);
    }

    [Fact]
    public void Restore_puts_back_every_format_and_notifies_apps_once()
    {
        var env = Applied(AllFormats);

        Assert.Equal(ExitCodes.Success, env.Run("restore"));
        foreach (var type in Enum.GetValues<RegionalFormatType>())
            Assert.Equal(new StringData(env.RegionalFormats.LocaleDefault(type)), env.Registry.Read(FakeRegionalFormats.Location(type)));
        Assert.Equal(2, env.RegionalFormats.Notifications);
        Assert.False(env.Files.ContainsKey(FakeEnvironment.UserState));
    }

    [Fact]
    public void One_format_restores_on_its_own()
    {
        var env = Applied(AllFormats);

        Assert.Equal(ExitCodes.Success, env.Run("restore", "--force", "regionalFormat.shortDate"));
        Assert.Equal([$"set {ShortDate} = REG_SZ \"M/d/yyyy\""], env.Registry.Changes);
        Assert.Equal(2, env.RegionalFormats.Notifications);
        var state = env.Files[FakeEnvironment.UserState];
        Assert.DoesNotContain("shortDate", state, StringComparison.Ordinal);
        Assert.Contains("longDate", state, StringComparison.Ordinal);
    }

    [Fact]
    public void A_format_changed_since_settle_wrote_it_does_not_stop_the_others_restoring()
    {
        var env = Applied(AllFormats);
        env.Registry.Set(ShortDate, new StringData("dd/MM/yyyy"));

        Assert.Equal(ExitCodes.Incomplete, env.Run("restore"));
        Assert.StartsWith(
            "windows-user:regionalFormat.shortDate: is \"dd/MM/yyyy\", but settle wrote \"yyyy-MM-dd\" and the original was \"M/d/yyyy\".",
            env.Stderr.ToString(), StringComparison.Ordinal);
        Assert.Equal(3, env.Registry.Changes.Count);
        Assert.Contains("shortDate", env.Files[FakeEnvironment.UserState], StringComparison.Ordinal);
        Assert.DoesNotContain("longDate", env.Files[FakeEnvironment.UserState], StringComparison.Ordinal);
    }

    [Fact]
    public void An_absent_format_is_the_locales_own()
    {
        var env = With("\"shortDate\": \"M/d/yyyy\"");
        env.Registry.Delete(ShortDate);

        Assert.Equal(ExitCodes.Success, env.Run("check", "u.json"));
    }

    /// <summary>
    /// A new account stores no formats, nor the values Windows derives from them. Windows makes the change first, so a
    /// policy can refuse it.
    /// </summary>
    [Theory]
    [InlineData("shortDate", "yyyy-MM-dd", RegionalFormatType.ShortDate, "iDate,sDate")]
    [InlineData("longDate", "d MMMM yyyy", RegionalFormatType.LongDate, "")]
    [InlineData("shortTime", "HH:mm", RegionalFormatType.ShortTime, "")]
    [InlineData("longTime", "HH:mm:ss", RegionalFormatType.LongTime, "iTime,iTimePrefix,iTLZero,sTime")]
    public void Restoring_an_absent_format_resets_it_then_deletes_it(string key, string format, object type, string derived)
    {
        var location = FakeRegionalFormats.Location((RegionalFormatType)type);
        var env = With($"\"{key}\": \"{format}\"");
        env.Registry.Delete(location);
        Assert.Equal(ExitCodes.Success, env.Run("apply", "u.json"));
        env.Registry.Changes.Clear();

        Assert.Equal(ExitCodes.Success, env.Run("restore"));
        Assert.Equal(
            [
                $"set {location} = REG_SZ \"{env.RegionalFormats.LocaleDefault((RegionalFormatType)type)}\"",
                $"delete {location}",
                .. derived.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(n => $"delete {location with { Name = n }}"),
            ],
            env.Registry.Changes);
    }

    [Theory]
    [InlineData("banana", "holds REG_SZ \"banana\"; expected a date format")]
    [InlineData(null, "holds 1; expected a date format")]
    public void A_stored_format_settle_does_not_understand_is_an_error(string? stored, string reason)
    {
        var env = With(IsoDate);
        env.Registry.Set(ShortDate, stored is null ? new DwordData(1) : new StringData(stored));

        Assert.Equal(ExitCodes.Error, env.Run("apply", "u.json"));
        Assert.Equal(
            $"windows-user:regionalFormat.shortDate: cannot tell the current value: {ShortDate} {reason}.",
            env.Stderr.ToString().Trim());
        Assert.Empty(env.Registry.Changes);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_policy_against_overrides_conflicts_with_any_other_format(bool machine)
    {
        var policy = machine ? MachinePolicy : UserPolicy;
        var env = With(IsoDate);
        env.Registry.Set(policy, new DwordData(1));

        Assert.Equal(ExitCodes.Incomplete, env.Run("apply", "u.json"));
        Assert.Equal(
            $"windows-user:regionalFormat.shortDate: a policy keeps \"yyyy-MM-dd\" from taking effect ({policy} is 1).",
            env.Stderr.ToString().Trim());
        Assert.Empty(env.Registry.Changes);
        Assert.Equal(ExitCodes.Success, env.Run("apply", "--skip-policy-controlled", "u.json"));
        Assert.Empty(env.Registry.Changes);
    }

    [Fact]
    public void A_policy_against_overrides_is_satisfied_by_the_format_it_freezes()
    {
        var env = With("\"shortDate\": \"M/d/yyyy\"");
        env.Registry.Set(UserPolicy, new DwordData(1));

        Assert.Equal(ExitCodes.Success, env.Run("check", "u.json"));
    }

    [Fact]
    public void A_disabled_policy_against_overrides_changes_nothing()
    {
        var env = With(IsoDate);
        env.Registry.Set(UserPolicy, new DwordData(0));

        Assert.Equal(ExitCodes.Success, env.Run("apply", "u.json"));
        Assert.Single(env.Registry.Changes);
    }

    [Theory]
    [InlineData("shortDate", "d/M/yy")]
    [InlineData("shortDate", "yyyy. M. d.")]
    [InlineData("longDate", "dddd, d 'de' MMMM 'de' yyyy")]
    [InlineData("longDate", "yyyy年M月d日")]
    [InlineData("longDate", "gg y")]
    [InlineData("shortTime", "h:mm tt")]
    [InlineData("shortTime", "HH'h'mm")]
    [InlineData("longTime", "tt h:mm:ss")]
    public void A_format_may_use_pictures_punctuation_and_quoted_text(string key, string format)
    {
        Assert.NotEqual(ExitCodes.Error, With($"\"{key}\": \"{format}\"").Run("check", "u.json"));
    }

    [Theory]
    [InlineData("shortDate", "\"YYYY-MM-DD\"")]
    [InlineData("shortDate", "\"yyyy-mm-dd\"")]
    [InlineData("shortDate", "\"\"")]
    [InlineData("shortDate", "\"'d'\"")]
    [InlineData("longDate", "\"d de MMMM\"")]
    [InlineData("longDate", "\"d 'de MMMM\"")]
    [InlineData("longDate", "false")]
    public void A_date_format_rejects_anything_else(string key, string json)
    {
        var env = With($"\"{key}\": {json}");

        Assert.Equal(ExitCodes.Error, env.Run("apply", "u.json"));
        Assert.Equal(
            $"u.json: 'regionalFormat.{key}' must be a date format of at most 79 characters, built from d, M, y, g, "
            + $"punctuation, and text in 'single quotes', such as \"yyyy-MM-dd\", not {json}.",
            env.Stderr.ToString().Trim());
    }

    [Theory]
    [InlineData("shortTime", "\"banana\"")]
    [InlineData("shortTime", "\"yyyy-MM-dd\"")]
    [InlineData("longTime", "\"HH:MM:SS\"")]
    [InlineData("longTime", "\"\"")]
    public void A_time_format_rejects_anything_else(string key, string json)
    {
        var env = With($"\"{key}\": {json}");

        Assert.Equal(ExitCodes.Error, env.Run("apply", "u.json"));
        Assert.Equal(
            $"u.json: 'regionalFormat.{key}' must be a time format of at most 79 characters, built from h, H, m, s, t, "
            + $"punctuation, and text in 'single quotes', such as \"HH:mm\", not {json}.",
            env.Stderr.ToString().Trim());
    }

    /// <summary>Windows stores at most 79 characters.</summary>
    [Theory]
    [InlineData(79, ExitCodes.Incomplete)]
    [InlineData(80, ExitCodes.Error)]
    public void A_format_has_a_maximum_length(int length, int exitCode)
    {
        var format = "yyyy-MM-dd".PadRight(length, '.');
        Assert.Equal(exitCode, With($"\"shortDate\": \"{format}\"").Run("check", "u.json"));
    }
}
