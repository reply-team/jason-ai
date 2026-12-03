using System.Text.Json;
using System.Text.Json.Nodes;
using Jason.Contracts.Programs;

namespace Jason.Prompt.Tests.Harness;

/// <summary>
/// Claude Code, run headless one line at a time (<c>-p</c>, its answer as JSON), the next line resuming the session the
/// last one answered in, unless the line starts a session of its own. It runs in the isolation's environment, its
/// configuration folder inside the isolation's home, with no MCP server, no web tool, and no shell command but
/// <c>jason</c>; a tool it is refused comes back as a command the scenario can read.
/// </summary>
public sealed class ClaudeCodeHost : IAgentHost
{
    private readonly string _program;
    private readonly string? _model;
    private string? _session;

    private ClaudeCodeHost(string program, string? model)
    {
        _program = program;
        _model = model;
    }

    public string Id => "claude_code";

    /// <summary>What the runs of this host cost, as Claude Code reports it, in US dollars.</summary>
    public decimal Cost { get; private set; }

    /// <summary>A host for one run, from an open gate only: a closed gate, or one opened for another host, is refused.</summary>
    public static ClaudeCodeHost From(PromptGate gate, Func<string, string?> variable)
    {
        if (!gate.Open || gate.Host != "claude_code")
        {
            throw new InvalidOperationException($"No real agent is started without an open gate for claude_code: {gate.Why}");
        }

        var program = variable(PromptGate.ProgramKey) is { Length: > 0 } named
            ? named
            : ProgramLookup.FullPathOf("claude", new ProgramSearchPath(variable("PATH"), OperatingSystem.IsWindows() ? variable("PATHEXT") : null))
                ?? throw new InvalidOperationException($"Claude Code's program is not on the search path; name it in {PromptGate.ProgramKey}.");
        return new ClaudeCodeHost(program, variable(PromptGate.ModelKey));
    }

    public async Task<Turn> SayAsync(Isolation isolation, int line, PersonLine said, CancellationToken ct)
    {
        if (said.NewSession)
        {
            _session = null;
        }

        List<string> args =
        [
            "-p", said.Say,
            "--output-format", "json",
            "--strict-mcp-config",
            "--max-turns", "40",
            "--allowedTools", "Bash(jason:*)", "Skill",
            "--disallowedTools", "WebFetch", "WebSearch",
            "--permission-mode", "default",
        ];
        if (_model is not null)
        {
            args.AddRange(["--model", _model]);
        }

        if (_session is not null)
        {
            args.AddRange(["--resume", _session]);
        }

        var environment = new Dictionary<string, string>(isolation.Environment(PromptGate.Hosts[Id]))
        {
            ["CLAUDE_CONFIG_DIR"] = Path.Combine(isolation.Home, ".claude"),
            ["DISABLE_AUTOUPDATER"] = "1",
            ["DISABLE_TELEMETRY"] = "1",
            ["DISABLE_ERROR_REPORTING"] = "1",
            ["CLAUDE_CODE_DISABLE_NONESSENTIAL_TRAFFIC"] = "1",
        };

        var ended = await Child.RunAsync(_program, args, null, environment, isolation.Work, TimeSpan.FromMinutes(10), ct);
        JsonObject? answer;
        try
        {
            answer = JsonNode.Parse(ended.Output) as JsonObject;
        }
        catch (JsonException)
        {
            answer = null;
        }

        if (answer is null)
        {
            return new Turn($"(exit {ended.Exit}, no JSON answer) {ended.Output}\n{ended.Error}", []);
        }

        _session = answer["session_id"]?.GetValue<string>() ?? _session;
        Cost += answer["total_cost_usd"]?.GetValue<decimal>() ?? 0m;
        var refused = (answer["permission_denials"] as JsonArray ?? [])
            .OfType<JsonObject>()
            .Select(denial => new Invocation(line, Invocation.Tool, [denial["tool_name"]?.GetValue<string>() ?? "?", denial["tool_input"]?.ToJsonString() ?? "{}"], null))
            .ToList();
        return new Turn(answer["result"]?.GetValue<string>() ?? string.Empty, refused);
    }
}
