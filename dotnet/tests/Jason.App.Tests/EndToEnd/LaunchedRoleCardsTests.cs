using System.Text.Json.Nodes;
using Jason.Cli;
using Jason.Cli.Cards;
using Jason.Contracts.Api;
using Jason.Contracts.Discovery;
using Jason.Contracts.Execution;
using Jason.Runtime.Execution.Hosts;
using Jason.Runtime.Persistence;

namespace Jason.App.Tests.EndToEnd;

/// <summary>
/// A role Jason launches on Claude Code never gets Claude Code's plugin jason, even with the plugin registered for the account:
/// the two halves of the rule, the launch's and the plugin's, held together where both can be seen.
/// </summary>
/// <remarks>
/// <para>
/// The plugin is registered at user scope, which Claude Code reads from the account's own settings. A launched role is
/// started with <c>--setting-sources project</c>, so the account's settings, and every plugin they enable, do not arrive;
/// <c>--strict-mcp-config</c> keeps out every server but the launch's own, which names none; and no flag that would add a
/// plugin directory, a settings file or another MCP configuration is on the command line.
/// </para>
/// <para>
/// And should a later host load it anyway: the launch puts the attempt's id in the child's environment, and the plugin's
/// server, which inherits that environment whole, lists no tool there. The hooks module's own half of that rule, that it
/// registers no tool under the same variables, is held by its tests beside it in <c>embedded/claude-code/hooks/</c>.
/// </para>
/// </remarks>
public class LaunchedRoleCardsTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_launched_role_does_not_get_Claude_Codes_plugin_registered_for_the_account()
    {
        var revision = new ExecutionProfileRevision { Number = 1, Host = AgentHostKind.ClaudeCode, Program = "claude", Args = [] };
        var launch = new ClaudeCodeHost().Compose(revision, ["claude"], new MemoryFileLocations(null, null, null));

        var command = launch.Command.ToList();
        var sources = command.IndexOf("--setting-sources");
        Assert.True(sources >= 0, "a launched role would read the account's settings, and the plugins they enable");
        Assert.Equal("project", command[sources + 1]);
        Assert.Contains("--strict-mcp-config", command);
        Assert.DoesNotContain("--mcp-config", command);
        Assert.DoesNotContain("--plugin-dir", command);
        Assert.DoesNotContain("--settings", command);

        var environment = new Dictionary<string, string?>(StringComparer.Ordinal);
        LaunchEnvironment.Apply(environment, Path.GetTempPath(), "att_01JLAUNCHEDROLE00000000000", "wi_01JLAUNCHEDROLE00000000000", null);
        Assert.Equal("att_01JLAUNCHEDROLE00000000000", environment[ExecutionEnvironment.AttemptIdVariable]);

        // The plugin's server as it would start inside that launch, its whole environment inherited: no tool.
        var variables = environment.Where(pair => pair.Value is not null).ToDictionary(pair => pair.Key, pair => pair.Value!, StringComparer.Ordinal);
        var env = new CliEnvironment(TextWriter.Null, TextWriter.Null, new JasonPaths(Path.Combine(Path.GetTempPath(), "jason-launched-role-cards", Guid.NewGuid().ToString("N")), 1), Variables: variables);
        using var output = new StringWriter();
        await McpServer.RunAsync(env, new StringReader("{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"tools/list\"}\n"), output, Ct);

        var answer = JsonNode.Parse(output.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries)[0])!;
        Assert.Empty(answer["result"]!["tools"]!.AsArray());
    }
}
