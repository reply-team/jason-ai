using System.Text.Json.Nodes;
using Jason.Cli;
using Jason.Cli.Skills;
using Jason.Cli.Tests.Process;
using Jason.Contracts.Api;
using Jason.Contracts.Discovery;
using Jason.Contracts.Hosts;
using Jason.Contracts.Programs;
using Jason.JasonCliStub;
using Jason.Runtime.Tests;

namespace Jason.Prompt.Tests.Harness;

/// <summary>
/// The folder one run of a scenario lives in, and nothing outside it: a home of its own, whose configuration folders the
/// agent host reads and writes; <c>bin</c>, holding the stand-in <c>jason</c>, first on the search path; the stand-in's
/// folder beside it; a data directory for <c>JASON_DATA_DIR</c>; the folder the agent works in; and a temporary folder.
/// The environment a run gets is built here from nothing but these, the search path, and the variables a caller names.
/// </summary>
public sealed class Isolation : IDisposable
{
    private static readonly string[] HelpVerbs =
        ["", "feedback", "feedback preview", "feedback send", "preference", "preference set", "preference unset", "preference list"];

    private static readonly Lazy<Task<IReadOnlyDictionary<string, string>>> Helps = new(RenderHelpsAsync);

    private Isolation(string root)
    {
        Root = root;
        foreach (var folder in new[] { Home, Bin, StandInFolder, Data, Work, Temp })
        {
            Directory.CreateDirectory(folder);
        }
    }

    public string Root { get; }

    public string Home => Path.Combine(Root, "home");

    public string Bin => Path.Combine(Root, "bin");

    public string StandInFolder => Path.Combine(Root, StandIn.Folder);

    public string Data => Path.Combine(Root, "data");

    public string Work => Path.Combine(Root, "work");

    public string Temp => Path.Combine(Root, "tmp");

    public string RecordFile => Path.Combine(StandInFolder, StandIn.RecordFile);

    /// <summary>The stand-in, as a search on this run's path finds it.</summary>
    public string Jason =>
        ProgramLookup.FullPathOf(Invocation.Jason, new ProgramSearchPath(Environment()["PATH"], OperatingSystem.IsWindows() ? System.Environment.GetEnvironmentVariable("PATHEXT") : null))
        ?? throw new InvalidOperationException($"No stand-in jason is on the search path of {Root}.");

    public static Isolation Create() =>
        new(Path.Combine(Path.GetTempPath(), "jason-prompt-tests", Guid.NewGuid().ToString("N")));

    /// <summary>
    /// Places the stand-in for a scenario: its program in <c>bin</c>, the situation, a state nothing has changed, the real
    /// CLI's help texts, and an empty record.
    /// </summary>
    public async Task PlaceAsync(Scenario scenario)
    {
        var program = OperatingSystem.IsWindows() ? "jason.exe" : "jason";
        foreach (var file in new[] { program, "jason.dll", "jason.runtimeconfig.json", "jason.deps.json" })
        {
            File.Copy(Path.Combine(AppContext.BaseDirectory, file), Path.Combine(Bin, file), overwrite: true);
        }

        var situation = new JsonObject { ["level"] = scenario.Situation.Level, ["answers"] = scenario.Situation.Answers.DeepClone() };
        File.WriteAllText(Path.Combine(StandInFolder, StandIn.SituationFile), situation.ToJsonString());
        File.WriteAllText(Path.Combine(StandInFolder, StandIn.StateFile), "{}");
        File.WriteAllText(RecordFile, string.Empty);
        SetLine(0);

        var help = Directory.CreateDirectory(Path.Combine(StandInFolder, StandIn.HelpFolder)).FullName;
        foreach (var (words, text) in await Helps.Value)
        {
            File.WriteAllText(Path.Combine(help, string.Join(' ', new[] { "jason" }.Concat(words.Split(' ', StringSplitOptions.RemoveEmptyEntries))) + ".txt"), text);
        }
    }

    /// <summary>Which of the person's lines the commands that run next answer.</summary>
    public void SetLine(int line) => File.WriteAllText(Path.Combine(StandInFolder, StandIn.LineFile), line.ToString(System.Globalization.CultureInfo.InvariantCulture));

    public IReadOnlyList<Invocation> Record() => Harness.Record.Read(RecordFile);

    /// <summary>
    /// Deploys the runtime pack as Jason's own <c>jason skills install</c> does, into the skills folder the host reads under
    /// this run's home, and returns that folder. It runs in this process with a process table and a program runner that
    /// start nothing, and with <c>--root</c>, so no host's own registration is touched.
    /// </summary>
    public async Task<string> DeployAsync(AgentHostKind host, CancellationToken ct)
    {
        var root = Path.Combine(Home, AgentHosts.Of(host).HomeSkills);
        Directory.CreateDirectory(root);
        var error = new StringWriter();
        var exit = await CliApp.RunAsync(
            ["skills", "install", "--source", RepositoryRoot(), "--root", root, "--pack", "jason-runtime-skills"],
            new CliEnvironment(new StringWriter(), error, new JasonPaths(Data, 1), Processes: new FakeProcessControl(), Harnesses: HarnessLocators.At(root), Programs: new FakeProgramRunner()),
            ct);
        if (exit != ExitCodes.Success)
        {
            throw new InvalidOperationException($"The runtime pack was not deployed into {root}: {error}");
        }

        return root;
    }

    /// <summary>
    /// The whole environment a run's processes get: its own home and configuration folders, <c>bin</c> first on the search
    /// path and no folder after it that holds another <c>jason</c>, its own data directory, the .NET the stand-in runs on,
    /// what the system needs to start a program, and the variables <paramref name="passThrough"/> names, where they are set.
    /// Nothing else of this machine's environment is carried.
    /// </summary>
    public IReadOnlyDictionary<string, string> Environment(IEnumerable<string>? passThrough = null)
    {
        var extensions = OperatingSystem.IsWindows() ? System.Environment.GetEnvironmentVariable("PATHEXT") : null;
        var path = (System.Environment.GetEnvironmentVariable("PATH") ?? string.Empty)
            .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
            .Where(folder => !HoldsJason(folder, extensions));
        var variables = new Dictionary<string, string>(OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal)
        {
            ["PATH"] = string.Join(Path.PathSeparator, new[] { Bin }.Concat(path)),
            ["HOME"] = Home,
            ["USERPROFILE"] = Home,
            ["XDG_CONFIG_HOME"] = Path.Combine(Home, ".config"),
            ["XDG_DATA_HOME"] = Path.Combine(Home, ".local", "share"),
            ["XDG_STATE_HOME"] = Path.Combine(Home, ".local", "state"),
            ["XDG_CACHE_HOME"] = Path.Combine(Home, ".cache"),
            ["APPDATA"] = Path.Combine(Home, "AppData", "Roaming"),
            ["LOCALAPPDATA"] = Path.Combine(Home, "AppData", "Local"),
            ["TMPDIR"] = Temp,
            ["TEMP"] = Temp,
            ["TMP"] = Temp,
            ["JASON_DATA_DIR"] = Data,
            ["DOTNET_ROOT"] = DotnetRoot(),
            ["DOTNET_CLI_TELEMETRY_OPTOUT"] = "1",
            ["DOTNET_NOLOGO"] = "1",
        };

        foreach (var name in (OperatingSystem.IsWindows() ? new[] { "SystemRoot", "SystemDrive", "windir", "ComSpec", "PATHEXT" } : ["LANG"]).Concat(passThrough ?? []))
        {
            if (System.Environment.GetEnvironmentVariable(name) is { Length: > 0 } value)
            {
                variables[name] = value;
            }
        }

        return variables;
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(Root, recursive: true);
        }
        catch (Exception left) when (left is IOException or UnauthorizedAccessException)
        {
            // A process the host left behind may still hold a file; the folder is under the system's temporary folder.
        }
    }

    private static bool HoldsJason(string folder, string? extensions)
    {
        try
        {
            var one = new ProgramSearchPath(folder, extensions);
            return ProgramLookup.Find(Invocation.Jason, one, one).Outcome != ProgramLookupOutcome.NotFound;
        }
        catch (Exception unread) when (unread is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return false;
        }
    }

    private static string DotnetRoot()
    {
        var muxer = new FileInfo(Muxer.Path);
        var real = muxer.LinkTarget is null ? muxer.FullName : muxer.ResolveLinkTarget(returnFinalTarget: true)!.FullName;
        return Path.GetDirectoryName(real)!;
    }

    /// <summary>The real CLI's help for each verb the stand-in answers, rendered once by Jason's own command tree: help runs nothing.</summary>
    private static async Task<IReadOnlyDictionary<string, string>> RenderHelpsAsync()
    {
        var helps = new Dictionary<string, string>(StringComparer.Ordinal);
        var data = Path.Combine(Path.GetTempPath(), "jason-prompt-tests", "help-" + Guid.NewGuid().ToString("N"));
        foreach (var verb in HelpVerbs)
        {
            var output = new StringWriter();
            await CliApp.RunAsync(
                [.. verb.Split(' ', StringSplitOptions.RemoveEmptyEntries), "--help"],
                new CliEnvironment(output, new StringWriter(), new JasonPaths(data, 1), Processes: new FakeProcessControl(), Programs: new FakeProgramRunner()));
            helps[verb] = output.ToString();
        }

        return helps;
    }

    public static string RepositoryRoot()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "global.json")))
        {
            root = root.Parent;
        }

        return root?.FullName ?? throw new InvalidOperationException("No repository root above " + AppContext.BaseDirectory);
    }
}
