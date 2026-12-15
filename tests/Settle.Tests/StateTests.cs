using Settle.Results;
using Settle.Windows;

namespace Settle.Tests;

/// <summary>What apply records in the user scope's state file.</summary>
public class StateTests
{
    internal static string State(string original, string applied) => $$"""
        {
          "original": {
            "$schema": "https://settle-tool.github.io/schemas/windows-user/v1.json"{{original}}
          },
          "applied": {
            "$schema": "https://settle-tool.github.io/schemas/windows-user/v1.json"{{applied}}
          }
        }

        """.ReplaceLineEndings("\n");

    internal const string AutoPlayTrue = ",\n    \"autoPlay\": true";
    internal const string AutoPlayFalse = ",\n    \"autoPlay\": false";

    [Fact]
    public void Apply_records_the_stored_original_and_the_value_it_wrote()
    {
        var env = ApplyTests.WithAutoPlay("false", new DwordData(0));

        Assert.Equal(ExitCodes.Success, env.Run("apply", "u.json"));
        Assert.Equal(State(AutoPlayTrue, AutoPlayFalse), env.Files[FakeEnvironment.UserState]);
    }

    [Fact]
    public void An_absent_original_is_left_out()
    {
        var env = ApplyTests.WithAutoPlay("false", null);

        Assert.Equal(ExitCodes.Success, env.Run("apply", "u.json"));
        Assert.Equal(State("", AutoPlayFalse), env.Files[FakeEnvironment.UserState]);
    }

    [Fact]
    public void A_later_apply_keeps_the_first_original()
    {
        var env = ApplyTests.WithAutoPlay("false", null);
        env.Run("apply", "u.json");
        env.Files["u.json"] = """{ "$schema": "https://settle-tool.github.io/schemas/windows-user/v1.json", "autoPlay": true }""";

        Assert.Equal(ExitCodes.Success, env.Run("apply", "u.json"));
        Assert.Equal(State("", AutoPlayTrue), env.Files[FakeEnvironment.UserState]);
    }

    [Fact]
    public void A_satisfied_file_records_nothing()
    {
        var env = ApplyTests.WithAutoPlay("false", new DwordData(1));

        Assert.Equal(ExitCodes.Success, env.Run("apply", "u.json"));
        Assert.False(env.Files.ContainsKey(FakeEnvironment.UserState));
    }

    [Fact]
    public void Check_records_nothing()
    {
        var env = ApplyTests.WithAutoPlay("false", new DwordData(0));

        env.Run("check", "u.json");
        Assert.False(env.Files.ContainsKey(FakeEnvironment.UserState));
    }

    [Fact]
    public void Nothing_is_written_when_the_state_file_cannot_be()
    {
        var env = ApplyTests.WithAutoPlay("false", new DwordData(0));
        env.FailFileWrites = true;

        Assert.Equal(ExitCodes.Error, env.Run("apply", "u.json"));
        Assert.Equal(
            $"Cannot record original values in {FakeEnvironment.UserState}, so nothing was changed: Access is denied.",
            env.Stderr.ToString().Trim());
        Assert.Empty(env.Registry.Changes);
    }

    [Theory]
    [InlineData("""{ "original": {}, "applied": {} }""", "(original): Missing \"$schema\".")]
    [InlineData("""{ "applied": { "$schema": "https://settle-tool.github.io/schemas/windows-user/v1.json" } }""", "Missing \"original\".")]
    [InlineData("""{ "original": { "$schema": "https://settle-tool.github.io/schemas/windows-user/v1.json" }, "applied": { "$schema": "https://settle-tool.github.io/schemas/windows-user/v1.json" }, "version": 1 }""", "Unknown key 'version'.")]
    [InlineData("""{ "original": { "$schema": "https://settle-tool.github.io/schemas/windows-user/v1.json" }, "applied": { "$schema": "https://settle-tool.github.io/schemas/edge/v1.json" } }""", "(applied): \"$schema\" is edge, but this is the windows-user state file.")]
    [InlineData("""{ "original": { "$schema": "https://settle-tool.github.io/schemas/windows-user/v1.json", "autoPlay": true }, "applied": { "$schema": "https://settle-tool.github.io/schemas/windows-user/v1.json" } }""", "'autoPlay' has an original but no applied value.")]
    [InlineData("""{ "original": { "$schema": "https://settle-tool.github.io/schemas/windows-user/v1.json" }, "applied": { "$schema": "https://settle-tool.github.io/schemas/windows-user/v1.json", "autoPlay": 1 } }""", "(applied): 'autoPlay' must be true or false, not 1.")]
    public void An_invalid_state_file_stops_apply_before_any_write(string state, string problem)
    {
        var env = ApplyTests.WithAutoPlay("false", new DwordData(0));
        env.Files[FakeEnvironment.UserState] = state;

        Assert.Equal(ExitCodes.Error, env.Run("apply", "u.json"));
        Assert.Contains(problem, env.Stderr.ToString(), StringComparison.Ordinal);
        Assert.StartsWith(FakeEnvironment.UserState, env.Stderr.ToString(), StringComparison.Ordinal);
        Assert.Empty(env.Registry.Changes);
        Assert.Equal(state, env.Files[FakeEnvironment.UserState]);
    }
}
