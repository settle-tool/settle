using Settle.Results;
using Settle.Windows;

namespace Settle.Tests;

/// <summary>start.allAppsView, which Start's host reads only when it starts, against an in-memory registry.</summary>
public class StartViewTests
{
    const string Key = "windows-user:start.allAppsView";
    const string Policy = @"Software\Policies\Microsoft\Windows\Explorer";
    static readonly RegistryValueName View = new(RegistryRoot.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Start", "AllAppsViewMode");
    static readonly string Host = Features.WindowsUser.StartPlaceholders.Host;

    /// <summary>A PC whose Start has the choice, with its host running, this number stored, and a file with this value.</summary>
    static FakeEnvironment With(string value, uint? stored, bool present = true)
    {
        var env = new FakeEnvironment();
        env.Programs.Running[Host] = false;
        if (present)
            env.Registry.AddKey(RegistryRoot.LocalMachine, @"SOFTWARE\Microsoft\SystemSettings\SettingId\SystemSettings_Start_LayoutOptions_All");
        if (stored is { } number)
            env.Registry.Set(View, new DwordData(number));
        env.Files["u.json"] = $$"""
            { "$schema": "https://settle-tool.github.io/schemas/windows-user/v1.json", "start": { "allAppsView": "{{value}}" } }
            """;
        return env;
    }

    [Theory]
    [InlineData("category", 0u, 2u)]
    [InlineData("grid", 1u, 0u)]
    [InlineData("list", 2u, 0u)]
    public void Apply_stores_the_view_and_restarts_Start_s_host_without_a_flag(string value, uint number, uint before)
    {
        var env = With(value, before);
        Assert.Equal(ExitCodes.Incomplete, env.Run("check", "u.json"));
        Assert.Empty(env.Programs.Ended);
        env.Stderr.GetStringBuilder().Clear();

        Assert.Equal(ExitCodes.Success, env.Run("apply", "u.json"));
        Assert.Equal(new DwordData(number), env.Registry.Read(View));
        Assert.Equal([Host], env.Programs.Ended);
        Assert.Empty(env.Stderr.ToString());

        Assert.Equal(ExitCodes.Success, env.Run("apply", "u.json"));
        Assert.Equal([Host], env.Programs.Ended);

        Assert.Equal(ExitCodes.Success, env.Run("restore"));
        Assert.Equal(new DwordData(before), env.Registry.Read(View));
        Assert.Equal([Host, Host], env.Programs.Ended);
    }

    [Fact]
    public void Where_nothing_is_stored_Start_shows_categories_and_restore_removes_the_value()
    {
        var category = With("category", null);
        Assert.Equal(ExitCodes.Success, category.Run("apply", "u.json"));
        Assert.Empty(category.Registry.Changes);
        Assert.Empty(category.Programs.Ended);

        var list = With("list", null);
        Assert.Equal(ExitCodes.Success, list.Run("apply", "u.json"));
        Assert.Equal(ExitCodes.Success, list.Run("restore"));
        Assert.Null(list.Registry.Read(View));
    }

    [Fact]
    public void A_number_settle_does_not_know_is_an_error()
    {
        var env = With("list", 3);

        Assert.Equal(ExitCodes.Error, env.Run("apply", "u.json"));
        Assert.Contains($"{Key}: cannot tell the current value", env.Stderr.ToString(), StringComparison.Ordinal);
        Assert.Empty(env.Registry.Changes);
        Assert.Empty(env.Programs.Ended);
    }

    /// <summary>Under the policy, the number counts only the views that are left, so 1 means the list, and settle leaves it alone.</summary>
    [Theory]
    [InlineData("category", 0u)]
    [InlineData("grid", 1u)]
    [InlineData("list", 2u)]
    public void Hiding_the_category_view_by_policy_conflicts_with_every_value(string value, uint stored)
    {
        foreach (var root in (RegistryRoot[])[RegistryRoot.LocalMachine, RegistryRoot.CurrentUser])
        {
            var env = With(value, stored);
            env.Registry.Set(new(root, Policy, "HideCategoryView"), new DwordData(1));

            Assert.Equal(ExitCodes.Incomplete, env.Run("apply", "u.json"));
            Assert.Contains($"{Key}: a policy keeps \"{value}\" from taking effect", env.Stderr.ToString(), StringComparison.Ordinal);
            Assert.Empty(env.Registry.Changes);
            Assert.Empty(env.Programs.Ended);
            Assert.Equal(ExitCodes.Success, env.Run("apply", "--skip-policy-controlled", "u.json"));
        }
    }

    [Fact]
    public void The_policy_set_to_0_has_no_effect()
    {
        var env = With("list", null);
        env.Registry.Set(new(RegistryRoot.LocalMachine, Policy, "HideCategoryView"), new DwordData(0));

        Assert.Equal(ExitCodes.Success, env.Run("apply", "u.json"));
        Assert.Equal(new DwordData(2), env.Registry.Read(View));
    }

    [Fact]
    public void A_Start_menu_without_the_choice_cannot_take_a_view()
    {
        var env = With("list", null, present: false);

        Assert.Equal(ExitCodes.Incomplete, env.Run("apply", "u.json"));
        Assert.Contains($"{Key}: this PC does not have the feature", env.Stderr.ToString(), StringComparison.Ordinal);
        Assert.Empty(env.Registry.Changes);
        Assert.Empty(env.Programs.Ended);
    }
}
