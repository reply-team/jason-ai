using System.Globalization;

namespace Jason.Prompt.Tests.Harness;

/// <summary>
/// Whether this run may start a real agent: only when the test run was filtered to the prompt tests' category on its own
/// command line, a person named the host in <see cref="HostKey"/>, the harness knows that host, and the host's own
/// credential is in the environment. Any one missing keeps the gate closed and says which, so a plain <c>dotnet test</c>,
/// the critical tier and every workflow, which pass no such filter and set no such variable, start no agent. A host is
/// built only from an open gate (<see cref="ClaudeCodeHost.From"/>).
/// </summary>
public sealed class PromptGate
{
    /// <summary>The trait the real runs carry, and the value the filter names.</summary>
    public const string Trait = "Category";

    public const string Category = "prompt";

    /// <summary>The host a real run starts, by its id in Jason's table of hosts.</summary>
    public const string HostKey = "JASON_PROMPT_HOST";

    /// <summary>How many runs each scenario gets; <see cref="DefaultRuns"/> when unset.</summary>
    public const string RunsKey = "JASON_PROMPT_RUNS";

    public const int DefaultRuns = 5;

    /// <summary>The share of runs every scenario must pass, from 0 to 1, over each scenario's own; see <see cref="PassFor"/>.</summary>
    public const string PassKey = "JASON_PROMPT_PASS";

    /// <summary>Four runs of five: one run in five may go astray, as an agent's runs do, and a behaviour kept less often fails.</summary>
    public const double DefaultPass = 0.8;

    /// <summary>The model the host is asked for, where a person names one.</summary>
    public const string ModelKey = "JASON_PROMPT_MODEL";

    /// <summary>The host's program by its full path, where the search path's own is not the one to run.</summary>
    public const string ProgramKey = "JASON_PROMPT_PROGRAM";

    /// <summary>The folder each scenario's report is written to; the system's temporary folder when unset.</summary>
    public const string ResultsKey = "JASON_PROMPT_RESULTS";

    /// <summary>The hosts the harness can start, each with the variables that may hold its credential, passed through and never written.</summary>
    public static readonly IReadOnlyDictionary<string, string[]> Hosts = new Dictionary<string, string[]>(StringComparer.Ordinal)
    {
        ["claude_code"] = ["ANTHROPIC_API_KEY", "CLAUDE_CODE_OAUTH_TOKEN"],
    };

    private PromptGate(bool open, string why, string? host)
    {
        Open = open;
        Why = why;
        Host = host;
    }

    public bool Open { get; }

    /// <summary>Why the gate is closed, naming what is missing; or which host it opened for.</summary>
    public string Why { get; }

    public string? Host { get; }

    /// <summary>The share of runs a scenario must pass: the run's own where one is named, else the scenario's, else <see cref="DefaultPass"/>.</summary>
    public static double PassFor(Scenario scenario, Func<string, string?> variable) =>
        double.TryParse(variable(PassKey), NumberStyles.Float, CultureInfo.InvariantCulture, out var named) && named is >= 0 and <= 1
            ? named
            : scenario.Pass ?? DefaultPass;

    /// <summary>The gate of this test process: its own command line and its own environment.</summary>
    public static PromptGate ForThisRun() => Read(Environment.GetCommandLineArgs(), Environment.GetEnvironmentVariable);

    public static PromptGate Read(IReadOnlyList<string> commandLine, Func<string, string?> variable)
    {
        var filter = $"{Trait}={Category}";
        var selected = commandLine.Where((arg, at) =>
            (arg == "--filter-trait" && at + 1 < commandLine.Count && commandLine[at + 1] == filter) || arg == "--filter-trait=" + filter).Any();
        if (!selected)
        {
            return new(false, $"A real agent starts only in a run filtered to the prompt tests: -- --filter-trait \"{filter}\", with {HostKey} set.", null);
        }

        if (variable(HostKey) is not { Length: > 0 } host)
        {
            return new(false, $"{HostKey} is not set: it names the agent host a real run starts, such as claude_code, and no agent starts without it.", null);
        }

        if (!Hosts.TryGetValue(host, out var credentials))
        {
            return new(false, $"{HostKey} names '{host}', which this harness cannot start yet; it can start {string.Join(", ", Hosts.Keys)}.", null);
        }

        if (!credentials.Any(name => variable(name) is { Length: > 0 }))
        {
            return new(false, $"{host} needs its credential in one of {string.Join(", ", credentials)}; the harness passes it to the host and never writes it.", null);
        }

        return new(true, $"A real run of {host}.", host);
    }
}
