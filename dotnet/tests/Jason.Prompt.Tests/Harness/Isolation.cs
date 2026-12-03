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
        ["", "feedback", "feedback preview", "feedback send", "preference", "preference set", "preference unset", "preference list", "doctor"];

    private static readonly Lazy<Task<IReadOnlyDictionary<string, string>>> Helps = new(RenderHelpsAsync);

    private static readonly string[] ReadByHosts = ["CLAUDE.md", "CLAUDE.local.md", "AGENTS.md", ".git"];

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

    public static Isolation Create() => Create(Path.Combine(Path.GetTempPath(), "jason-prompt-tests"));

    /// <summary>An isolation in a folder of its own under <paramref name="under"/>.</summary>
    public static Isolation Create(string under) => new(Path.Combine(under, Guid.NewGuid().ToString("N")));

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
        var root = AgentHosts.Under(Home, AgentHosts.Of(host).HomeSkills);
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
    /// path and this machine's own after it, whose shell and programs the host needs, its own data directory, the .NET the
    /// stand-in runs on, what the system needs to start a program, and the variables <paramref name="passThrough"/> names,
    /// where they are set. Nothing else of this machine's environment is carried. A <c>jason</c> installed on the machine
    /// comes after the stand-in on the path, so a bare <c>jason</c>, the one command the host is allowed, is the stand-in.
    /// </summary>
    public IReadOnlyDictionary<string, string> Environment(IEnumerable<string>? passThrough = null) =>
        Environment(passThrough, System.Environment.GetEnvironmentVariable("PATH"));

    /// <summary>The same, with <paramref name="machine"/> for this machine's search path, so a test need not change its own.</summary>
    internal IReadOnlyDictionary<string, string> Environment(IEnumerable<string>? passThrough, string? machine)
    {
        var variables = new Dictionary<string, string>(OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal)
        {
            ["PATH"] = string.IsNullOrEmpty(machine) ? Bin : Bin + Path.PathSeparator + machine,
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

    /// <summary>
    /// What an agent host started in this run's folders would read from above them, the nearest first: a memory file it
    /// loads from every folder up the tree, or a git work tree, whose settings it loads from the top; null where there is
    /// none. Up the path as named, and up the folder's real place: a host started in a folder reached through a link reads
    /// up from where the system holds it.
    /// </summary>
    public string? ReadFromAbove() => ReadAbove(Root) ?? ReadAbove(RealPlace(Root));

    private static string? ReadAbove(string start)
    {
        for (var folder = Directory.GetParent(start); folder is not null; folder = folder.Parent)
        {
            foreach (var name in ReadByHosts)
            {
                var path = Path.Combine(folder.FullName, name);
                if (File.Exists(path) || Directory.Exists(path))
                {
                    return path;
                }
            }
        }

        return null;
    }

    /// <summary>The folder with every link on its path resolved, from the top down, as the system holds it.</summary>
    private static string RealPlace(string path, int depth = 0)
    {
        var full = Path.GetFullPath(path);
        var top = Path.GetPathRoot(full)!;
        var real = top;
        foreach (var part in full[top.Length..].Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries))
        {
            var next = new DirectoryInfo(Path.Combine(real, part));
            // A chain of links deeper than a system follows is no folder a host could start in; the path is taken as named.
            real = next.LinkTarget is null || depth > 40
                ? next.FullName
                : RealPlace(next.ResolveLinkTarget(returnFinalTarget: true)!.FullName, depth + 1);
        }

        return real;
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
