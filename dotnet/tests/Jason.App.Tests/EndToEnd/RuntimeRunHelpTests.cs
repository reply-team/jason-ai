using Jason.Cli;

namespace Jason.App.Tests.EndToEnd;

/// <summary>
/// <c>jason runtime run</c> read by the shipped program: <c>--help</c> says what the verb takes and starts nothing, and a flag
/// it does not know is refused rather than ignored.
/// </summary>
public class RuntimeRunHelpTests
{
    [Theory]
    [InlineData("--help")]
    [InlineData("-h")]
    [InlineData("-?")]
    public async Task Help_prints_the_usage_on_stdout_and_starts_nothing(string help)
    {
        using var it = GoldenPath.Create("run-help");
        var before = Entries(it);

        var result = await GoldenPath.JasonAsync(it, "runtime", "run", help);

        Assert.Equal(0, result.ExitCode);
        Assert.StartsWith("usage: jason runtime run [--detached] [--data-dir <path>]", result.Output, StringComparison.Ordinal);
        Assert.Contains("jason runtime start", result.Output, StringComparison.Ordinal);
        Assert.Equal(string.Empty, result.Error);
        Assert.Equal(before, Entries(it));
        Assert.Null(GoldenPath.ReadDescriptor(it.Paths));
    }

    [Fact]
    public async Task A_flag_it_does_not_know_is_refused_and_creates_nothing()
    {
        using var it = GoldenPath.Create("run-unknown-flag");
        var before = Entries(it);

        var result = await GoldenPath.JasonAsync(it, "runtime", "run", "--bogus");

        Assert.Equal(2, result.ExitCode);
        Assert.Equal(string.Empty, result.Output);
        Assert.Contains("usage: jason runtime run [--detached] [--data-dir <path>]", result.Error, StringComparison.Ordinal);
        Assert.Contains("--bogus", result.Error, StringComparison.Ordinal);
        Assert.Equal(before, Entries(it));
        Assert.Null(GoldenPath.ReadDescriptor(it.Paths));
    }

    /// <summary>Every file and directory under the installation's root, so "no database, log or descriptor" is a comparison and not a list of names.</summary>
    private static string[] Entries(Installation it) =>
        [.. Directory.EnumerateFileSystemEntries(it.Root, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal)];
}

/// <summary>
/// Inside a run, where the environment names an attempt in <c>JASON_ATTEMPT_ID</c>, the shipped program starts no runtime
/// and is no runtime's child: <c>runtime run</c> is refused as <c>runtime start</c> is, exit 1, before anything is prepared
/// or created; and the plugin host and the toast host, which only a runtime starts and always from an environment that
/// names no attempt, are refused, exit 3, before their arguments or their standard input are read. Outside a run nothing changes.
/// </summary>
public class InsideARunModesTests
{
    private static readonly Dictionary<string, string> InsideARun = new()
    {
        ["JASON_ATTEMPT_ID"] = "att_01K7QN0000000000000000000R",
        ["JASON_WORK_ITEM_ID"] = "wi_01K7QN0000000000000000000W",
    };

    /// <summary>What a refused child mode says on standard error, in one line.</summary>
    private static string ChildRefusal(string mode) =>
        $"jason {mode}: refused: inside a run (JASON_ATTEMPT_ID names an attempt) this mode is never started; only a runtime starts it, and nothing of it was read.";

    /// <summary>The runtime in the foreground and detached, as a logon registration and <c>runtime start</c> run it.</summary>
    public static TheoryData<string> Runs => ["runtime run", "runtime run --detached"];

    /// <summary>Inside a run, <c>runtime run</c> is refused before anything is prepared: no database, log or descriptor is made.</summary>
    [Theory]
    [MemberData(nameof(Runs))]
    public async Task Inside_a_run_runtime_run_is_refused_and_creates_nothing(string words)
    {
        var args = words.Split(' ');
        using var it = GoldenPath.Create("run-inside-a-run");
        var before = Entries(it);

        var result = await GoldenPath.JasonAsync(it, InsideARun, args);

        Assert.True(result.ExitCode == ExitCodes.ApiError, $"exit {result.ExitCode}: {result.Error}");
        Assert.Equal(RunVerbs.Sentence, result.Error);
        Assert.Equal(string.Empty, result.Output);
        Assert.Equal(before, Entries(it));
        Assert.Null(GoldenPath.ReadDescriptor(it.Paths));
    }

    /// <summary>
    /// The two modes only a runtime starts: the plugin host by the words it is started with, and the toast host in a
    /// protocol it refuses, so that no run of this test could ever show a toast.
    /// </summary>
    public static TheoryData<string> Children =>
    [
        "plugin-host --protocol 1 --plugin fake-provider --operation contact.get --correlation cor_1",
        "toast-host --protocol 2",
    ];

    /// <summary>Inside a run, the plugin host and the toast host are refused in one line, exit 3, and write nothing on standard output.</summary>
    [Theory]
    [MemberData(nameof(Children))]
    public async Task Inside_a_run_a_mode_only_a_runtime_starts_is_refused(string words)
    {
        var args = words.Split(' ');
        using var it = GoldenPath.Create("child-inside-a-run");

        var result = await GoldenPath.JasonAsync(it, InsideARun, args);

        Assert.True(result.ExitCode == 3, $"exit {result.ExitCode}: {result.Error}");
        Assert.Equal(ChildRefusal(args[0]), result.Error);
        Assert.Equal(string.Empty, result.Output);
    }

    /// <summary>
    /// Outside a run the same modes answer as ever: the plugin host rejects an empty standard input for what it is, and the
    /// toast host a protocol it does not speak.
    /// </summary>
    [Theory]
    [MemberData(nameof(Children))]
    public async Task Outside_a_run_a_mode_only_a_runtime_starts_answers_as_before(string words)
    {
        var args = words.Split(' ');
        using var it = GoldenPath.Create("child-outside-a-run");

        var result = await GoldenPath.JasonAsync(it, args);

        Assert.True(result.ExitCode == (args[0] == "plugin-host" ? 3 : 2), $"exit {result.ExitCode}: {result.Error}");
        Assert.DoesNotContain("inside a run", result.Error, StringComparison.Ordinal);
    }

    private static string[] Entries(Installation it) =>
        [.. Directory.EnumerateFileSystemEntries(it.Root, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal)];
}
