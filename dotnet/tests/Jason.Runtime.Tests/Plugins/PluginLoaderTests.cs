using Jason.Contracts.Discovery;
using Jason.Contracts.Harness;
using Jason.Contracts.Plugins;
using Jason.Runtime.Configuration;
using Jason.Runtime.Harness;
using Jason.Runtime.Plugins.Manifest;
using Jason.Runtime.Plugins.Registry;
using Microsoft.Extensions.Logging.Abstractions;

namespace Jason.Runtime.Tests.Plugins;

/// <summary>
/// One load of the plugins directory: what becomes a snapshot, what holds the whole set out, and what holds back
/// only the plugin it belongs to. The distinction is the point — an autostarted runtime sees a different search
/// path than a shell does, and one uninstalled vendor tool must never empty the registry.
/// </summary>
[Collection(ProcessEnvironmentCollection.Name)]
public class PluginLoaderTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Nothing_installed_is_an_empty_snapshot_that_still_activates()
    {
        using var dir = new TempDataDir();
        using var programs = new TestPrograms();

        var load = await NewLoader(dir.Paths, programs).LoadAsync(SnapshotSource.Startup, Ct);

        Assert.NotNull(load.Snapshot);
        Assert.Empty(load.Snapshot.Plugins);
        Assert.StartsWith("snp_", load.Snapshot.Id, StringComparison.Ordinal);
        Assert.Equal(SnapshotSource.Startup, load.Snapshot.Source);
        Assert.True(load.Report.Activated);
        Assert.Empty(load.Report.Candidates);
    }

    [Fact]
    public async Task The_checked_in_package_loads_with_its_digest_and_its_operations()
    {
        using var dir = new TempDataDir();
        using var programs = new TestPrograms();
        programs.AddProgram(FakeProviderCli.ExecutableName);
        var root = TestPlugins.InstallFakeProvider(dir.Paths);

        var load = await NewLoader(dir.Paths, programs).LoadAsync(SnapshotSource.Reload, Ct);

        var plugin = Assert.Single(load.Snapshot!.Plugins);
        Assert.Equal(TestPlugins.FakeProviderId, plugin.Manifest.Id);
        Assert.Equal(PluginStatus.Valid, plugin.Status);
        Assert.Equal(root, plugin.Root);
        Assert.StartsWith("sha256:", plugin.Digest, StringComparison.Ordinal);
        Assert.Equal(PackageDigest.Compute(root).Digest, plugin.Digest);
        Assert.True(plugin.Supports("echo.run"));
        Assert.False(plugin.Supports("nothing.here"));
        Assert.Empty(plugin.Problems);

        // Declared and found, but never started: the user granted nothing, so no version was asked for.
        var executable = Assert.Single(plugin.Executables);
        Assert.Equal(FakeProviderCli.ExecutableName, executable.Name);
        Assert.NotNull(executable.Path);
        Assert.Null(executable.Version);
        Assert.Empty(plugin.Grants.Exec);

        // The manifest's own limits, inside what this installation allows.
        Assert.Equal(new EffectivePluginLimits(20_000, 64), plugin.Limits);
        Assert.Equal(plugin, load.Snapshot.Find(TestPlugins.FakeProviderId));
        Assert.Null(load.Snapshot.Find("nobody"));
    }

    [Fact]
    public async Task A_package_with_no_limits_of_its_own_runs_under_the_installation_defaults()
    {
        using var dir = new TempDataDir();
        using var programs = new TestPrograms();
        TestPlugins.Write(dir.Paths, "plain", TestPlugins.Manifest("plain"), "export function invoke() { return { result: {} }; }");

        var load = await NewLoader(dir.Paths, programs, options => options.Limits.TimeoutMs = 45_000).LoadAsync(SnapshotSource.Reload, Ct);

        Assert.Equal(new EffectivePluginLimits(45_000, 64), Assert.Single(load.Snapshot!.Plugins).Limits);
    }

    [Fact]
    [Critical(Family.R1, "package problems reject the reload")]
    public async Task One_broken_package_keeps_the_whole_set_out()
    {
        using var dir = new TempDataDir();
        using var programs = new TestPrograms();
        programs.AddProgram(FakeProviderCli.ExecutableName);
        TestPlugins.InstallFakeProvider(dir.Paths);
        TestPlugins.Write(dir.Paths, "broken", TestPlugins.Manifest("broken").Replace("kind: provider", "kind: bogus", StringComparison.Ordinal), "export function invoke() {}");

        var load = await NewLoader(dir.Paths, programs).LoadAsync(SnapshotSource.Reload, Ct);

        Assert.Null(load.Snapshot);
        Assert.False(load.Report.Activated);
        var broken = Assert.Single(load.Report.Candidates, candidate => candidate.Directory == "broken");
        Assert.Equal(CandidateStatus.Invalid, broken.Status);
        Assert.Equal(ProblemCodes.KindInvalid, Assert.Single(broken.Problems).Code);
        Assert.Equal("kind", Assert.Single(broken.Problems).Path);
        Assert.Equal(CandidateStatus.Valid, Assert.Single(load.Report.Candidates, candidate => candidate.Directory == TestPlugins.FakeProviderId).Status);
    }

    /// <summary>
    /// A package that promises to settle by the work item's key an operation whose document does not rest on the key
    /// is a package problem like any other: the reload is refused and the previous set stays.
    /// </summary>
    [Fact]
    public async Task A_package_settling_by_the_key_what_no_document_settles_so_keeps_the_whole_set_out()
    {
        using var dir = new TempDataDir();
        using var programs = new TestPrograms();
        programs.AddProgram(FakeProviderCli.ExecutableName);
        TestPlugins.InstallFakeProvider(dir.Paths);
        TestPlugins.Write(dir.Paths, "misplaced", TestPlugins.Manifest("misplaced", "[message.send, contact.update]", "settles_by_key: [contact.update]"), "export function invoke() {}");

        var load = await NewLoader(dir.Paths, programs).LoadAsync(SnapshotSource.Reload, Ct);

        Assert.Null(load.Snapshot);
        Assert.False(load.Report.Activated);
        var misplaced = Assert.Single(load.Report.Candidates, candidate => candidate.Directory == "misplaced");
        Assert.Equal(CandidateStatus.Invalid, misplaced.Status);
        var problem = Assert.Single(misplaced.Problems);
        Assert.Equal((ProblemCodes.SettlesByKeyInvalid, "settles_by_key[0]"), (problem.Code, problem.Path));
    }

    [Fact]
    [Critical(Family.R1, "environmental problems are local")]
    public async Task A_plugin_whose_program_is_missing_holds_back_only_itself()
    {
        using var dir = new TempDataDir();
        using var programs = new TestPrograms();
        programs.AddProgram(FakeProviderCli.ExecutableName);
        TestPlugins.InstallFakeProvider(dir.Paths);
        TestPlugins.Write(
            dir.Paths,
            "needs-a-tool",
            TestPlugins.Manifest("needs-a-tool", extra: "capabilities:\n  exec:\n    executables:\n      - name: not-installed-anywhere\n"),
            "export function invoke() { return { result: {} }; }");

        var load = await NewLoader(dir.Paths, programs).LoadAsync(SnapshotSource.Reload, Ct);

        Assert.True(load.Report.Activated);
        Assert.Equal(2, load.Snapshot!.Plugins.Count);
        Assert.Equal(PluginStatus.Valid, load.Snapshot.Find(TestPlugins.FakeProviderId)!.Status);

        var held = load.Snapshot.Find("needs-a-tool")!;
        Assert.Equal(PluginStatus.Unavailable, held.Status);
        Assert.Equal(ProblemCodes.ExecutableMissing, Assert.Single(held.Problems).Code);
        Assert.Equal(CandidateStatus.Unavailable, Assert.Single(load.Report.Candidates, c => c.Directory == "needs-a-tool").Status);
    }

    [Fact]
    public async Task A_repaired_search_path_makes_the_same_package_valid()
    {
        using var dir = new TempDataDir();
        using var programs = new TestPrograms();
        var search = new TestSearchPath { Path = programs.Root };
        TestPlugins.Write(
            dir.Paths,
            "needs-a-tool",
            TestPlugins.Manifest("needs-a-tool", extra: "capabilities:\n  exec:\n    executables:\n      - name: not-installed-anywhere\n"),
            "export function invoke() { return { result: {} }; }");
        var loader = NewLoader(dir.Paths, search);
        Assert.Equal(PluginStatus.Unavailable, Assert.Single((await loader.LoadAsync(SnapshotSource.Reload, Ct)).Snapshot!.Plugins).Status);

        programs.AddProgram("not-installed-anywhere");

        var load = await loader.LoadAsync(SnapshotSource.Reload, Ct);

        Assert.Equal(PluginStatus.Valid, Assert.Single(load.Snapshot!.Plugins).Status);
    }

    [Fact]
    public async Task A_directory_that_is_not_a_package_is_skipped_rather_than_blamed()
    {
        using var dir = new TempDataDir();
        using var programs = new TestPrograms();
        Directory.CreateDirectory(Path.Combine(dir.Paths.PluginsDirectory, "notes"));
        File.WriteAllText(Path.Combine(dir.Paths.PluginsDirectory, "notes", "README.md"), "a stray folder");
        Directory.CreateDirectory(Path.Combine(dir.Paths.PluginsDirectory, ".hidden"));
        File.WriteAllText(Path.Combine(dir.Paths.PluginsDirectory, ".hidden", "plugin.yaml"), "not even read");

        var load = await NewLoader(dir.Paths, programs).LoadAsync(SnapshotSource.Reload, Ct);

        Assert.True(load.Report.Activated);
        Assert.Empty(load.Snapshot!.Plugins);
        var skipped = Assert.Single(load.Report.Candidates);
        Assert.Equal("notes", skipped.Directory);
        Assert.Equal(CandidateStatus.Skipped, skipped.Status);
        Assert.Equal(ProblemCodes.ManifestMissing, Assert.Single(skipped.Problems).Code);
    }

    [Fact]
    public async Task A_grant_the_manifest_never_asked_for_is_a_warning_the_plugin_carries()
    {
        using var dir = new TempDataDir();
        using var programs = new TestPrograms();
        programs.AddProgram(FakeProviderCli.ExecutableName);
        TestPlugins.InstallFakeProvider(dir.Paths);

        var load = await NewLoader(dir.Paths, programs, options =>
            options.Grants[TestPlugins.FakeProviderId] = new PluginGrant { Http = ["evil.test"] }).LoadAsync(SnapshotSource.Reload, Ct);

        var plugin = Assert.Single(load.Snapshot!.Plugins);
        Assert.Equal(PluginStatus.Valid, plugin.Status);
        Assert.Equal(ProblemCodes.GrantUnrequested, Assert.Single(plugin.Problems).Code);
        Assert.Empty(plugin.Grants.Http);
    }

    private const string AppendsId = "appends";

    private static void InstallAppendingPackage(JasonPaths paths) => TestPlugins.Write(
        paths,
        AppendsId,
        TestPlugins.Manifest(AppendsId, extra: """
            capabilities:
              files:
                append: true
            """),
        "export function invoke() { return { result: {} }; }");

    /// <summary>Where a grant may not be, each named by what it is to this test's own home and data directory.</summary>
    public static TheoryData<string> RefusedPlaces() =>
    [
        "home", "top", "holds-home", "data", "inside-data", "holds-data",
        "default-harness-root", "inside-default-harness-root", "relative", "dotted", "tilde", "star", "blank",
    ];

    private static string Place(string name, TempDataDir dir) => name switch
    {
        "home" => dir.Home,
        "top" => Path.GetPathRoot(dir.Paths.Root)!,
        "holds-home" => Path.GetDirectoryName(dir.Home)!,
        "data" => dir.Paths.Root,
        "inside-data" => Path.Combine(dir.Paths.Root, "logs", "lines"),
        "holds-data" => Path.GetDirectoryName(dir.Paths.Root)!,
        "default-harness-root" => Path.Combine(dir.Home, HarnessOptions.DefaultFolder),
        "inside-default-harness-root" => Path.Combine(dir.Home, HarnessOptions.DefaultFolder, "projects", "acme"),
        "relative" => Path.Combine("logs", "lines"),
        "dotted" => "./lines",
        "tilde" => "~/lines",
        "star" => "*",
        "blank" => " ",
        _ => throw new ArgumentOutOfRangeException(nameof(name)),
    };

    /// <summary>
    /// A file grant in a place the runtime keeps for itself, or one that says nowhere, is a package problem: the whole load
    /// is refused, as any package problem refuses it, and a reload keeps the snapshot before it. The sentence describes
    /// the grant and never says it back, since a path names the account it is in.
    /// </summary>
    [Theory]
    [MemberData(nameof(RefusedPlaces))]
    public async Task A_file_grant_in_a_refused_place_rejects_the_load(string place)
    {
        using var dir = new TempDataDir();
        using var programs = new TestPrograms();
        Directory.CreateDirectory(dir.Home);
        InstallAppendingPackage(dir.Paths);
        var written = Place(place, dir);

        var load = await NewLoader(dir.Paths, programs, options => options.Grants[AppendsId] = new PluginGrant { Files = [written] }, dir.Home)
            .LoadAsync(SnapshotSource.Reload, Ct);

        Assert.Null(load.Snapshot);
        Assert.False(load.Report.Activated);
        var candidate = Assert.Single(load.Report.Candidates);
        Assert.Equal(CandidateStatus.Invalid, candidate.Status);
        var problem = Assert.Single(candidate.Problems);
        Assert.Equal(ProblemCodes.GrantPathRefused, problem.Code);
        Assert.Equal("grants.files[0]", problem.Path);
        if (!string.IsNullOrWhiteSpace(written))
        {
            Assert.DoesNotContain(written, problem.Message, StringComparison.Ordinal);
        }
    }

    /// <summary>
    /// A project's and a campaign's folders hold the memory files the runtime promises never to write a word of, so its door
    /// does not write there for a plugin either: the root the settings name, what stands in it and what holds it.
    /// </summary>
    [Theory]
    [InlineData("root")]
    [InlineData("inside")]
    [InlineData("holds")]
    public async Task A_file_grant_at_the_harness_root_the_settings_name_rejects_the_load(string place)
    {
        using var dir = new TempDataDir();
        using var programs = new TestPrograms();
        Directory.CreateDirectory(dir.Home);
        InstallAppendingPackage(dir.Paths);
        var root = Path.Combine(dir.Home, "clients", "acme");
        var written = place switch
        {
            "root" => root,
            "inside" => Path.Combine(root, "projects", "launch", "campaigns"),
            _ => Path.GetDirectoryName(root)!,
        };

        var load = await NewLoader(dir.Paths, programs, options => options.Grants[AppendsId] = new PluginGrant { Files = [written] }, dir.Home, root)
            .LoadAsync(SnapshotSource.Reload, Ct);

        Assert.Null(load.Snapshot);
        var problem = Assert.Single(Assert.Single(load.Report.Candidates).Problems);
        Assert.Equal(ProblemCodes.GrantPathRefused, problem.Code);
        Assert.DoesNotContain(written, problem.Message, StringComparison.Ordinal);
    }

    /// <summary>What is compared is the root in force and where it leads: the default one is free once the settings name another.</summary>
    [Fact]
    public async Task A_file_grant_beside_the_harness_root_is_taken()
    {
        using var dir = new TempDataDir();
        using var programs = new TestPrograms();
        Directory.CreateDirectory(dir.Home);
        InstallAppendingPackage(dir.Paths);
        var beside = Path.Combine(dir.Home, HarnessOptions.DefaultFolder);

        var load = await NewLoader(dir.Paths, programs, options => options.Grants[AppendsId] = new PluginGrant { Files = [beside] }, dir.Home, Path.Combine(dir.Home, "clients", "acme"))
            .LoadAsync(SnapshotSource.Reload, Ct);

        Assert.NotNull(load.Snapshot);
    }

    [Fact]
    public async Task Every_refused_file_grant_of_a_package_is_named_and_a_good_one_beside_them_does_not_save_the_load()
    {
        using var dir = new TempDataDir();
        using var programs = new TestPrograms();
        InstallAppendingPackage(dir.Paths);
        var good = Path.Combine(dir.Home, "lines");

        var load = await NewLoader(dir.Paths, programs, options => options.Grants[AppendsId] = new PluginGrant { Files = ["relative", good, dir.Paths.Root] }, dir.Home)
            .LoadAsync(SnapshotSource.Reload, Ct);

        Assert.Null(load.Snapshot);
        Assert.Equal(["grants.files[0]", "grants.files[2]"], Assert.Single(load.Report.Candidates).Problems.Select(problem => problem.Path));
    }

    [Fact]
    public async Task A_file_grant_to_a_package_that_does_not_ask_stays_a_warning_wherever_it_points()
    {
        using var dir = new TempDataDir();
        using var programs = new TestPrograms();
        programs.AddProgram(FakeProviderCli.ExecutableName);
        TestPlugins.InstallFakeProvider(dir.Paths);

        var load = await NewLoader(
            dir.Paths,
            programs,
            options => options.Grants[TestPlugins.FakeProviderId] = new PluginGrant { Files = [dir.Paths.Root] },
            dir.Home).LoadAsync(SnapshotSource.Reload, Ct);

        var plugin = Assert.Single(load.Snapshot!.Plugins);
        Assert.Equal(PluginStatus.Valid, plugin.Status);
        Assert.Equal(ProblemCodes.GrantUnrequested, Assert.Single(plugin.Problems).Code);
        Assert.Empty(plugin.Grants.FileDirectories);
    }

    [Fact]
    public async Task A_file_grant_is_frozen_as_written_and_as_it_leads_though_the_directory_is_not_there_yet()
    {
        using var dir = new TempDataDir();
        using var programs = new TestPrograms();
        InstallAppendingPackage(dir.Paths);
        var there = Path.Combine(dir.Home, "lines");
        var notYet = Path.Combine(dir.Home, "made", "later");
        Directory.CreateDirectory(there);

        var load = await NewLoader(
            dir.Paths,
            programs,
            options => options.Grants[AppendsId] = new PluginGrant { Files = [there + Path.DirectorySeparatorChar, notYet] },
            dir.Home).LoadAsync(SnapshotSource.Reload, Ct);

        var plugin = Assert.Single(load.Snapshot!.Plugins);
        Assert.Equal(PluginStatus.Valid, plugin.Status);
        Assert.Empty(plugin.Problems);
        Assert.Equal(
            [new FileDirectoryGrant(there + Path.DirectorySeparatorChar, FolderPaths.Real(there)), new FileDirectoryGrant(notYet, FolderPaths.Real(notYet))],
            plugin.Grants.FileDirectories);
        Assert.False(Directory.Exists(notYet), "a load makes no directory; the first write does.");
    }

    /// <summary>A link does not make the data directory another folder, and a path that ends in nothing is read at the nearest part that is there.</summary>
    [Fact]
    public async Task A_file_grant_is_refused_by_where_it_leads_through_a_link_in_an_ancestor()
    {
        using var dir = new TempDataDir();
        using var programs = new TestPrograms();
        InstallAppendingPackage(dir.Paths);
        Directory.CreateDirectory(dir.Home);
        var link = Path.Combine(dir.Home, "looks-like-mine");
        MakeLink(link, dir.Paths.Root);

        var load = await NewLoader(
            dir.Paths,
            programs,
            options => options.Grants[AppendsId] = new PluginGrant { Files = [Path.Combine(link, "not", "there")] },
            dir.Home).LoadAsync(SnapshotSource.Reload, Ct);

        Assert.Null(load.Snapshot);
        Assert.Equal(ProblemCodes.GrantPathRefused, Assert.Single(Assert.Single(load.Report.Candidates).Problems).Code);
    }

    /// <summary>A link to a folder: a junction on Windows, which an account without the link privilege may still make.</summary>
    private static void MakeLink(string link, string target)
    {
        if (OperatingSystem.IsWindows())
        {
            Assert.True(ExecutableResolverTests.TryJunction(link, target), "a junction could not be made.");
            return;
        }

        Directory.CreateSymbolicLink(link, target);
    }

    /// <summary>
    /// A plugin's configuration is frozen as its grants are: what the settings said at this load, copied, so an edit
    /// reaches a plugin at the next load and never under a running one. A key written as nothing reads as unset.
    /// </summary>
    [Fact]
    public async Task A_plugins_configuration_is_frozen_at_the_load_and_a_key_written_as_nothing_is_no_key()
    {
        using var dir = new TempDataDir();
        using var programs = new TestPrograms();
        programs.AddProgram(FakeProviderCli.ExecutableName);
        TestPlugins.InstallFakeProvider(dir.Paths);
        var settings = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["url"] = "https://receiver.example.test/in",
            ["empty"] = string.Empty,
            ["unset"] = null!,
        };

        var load = await NewLoader(dir.Paths, programs, options =>
        {
            options.Config[TestPlugins.FakeProviderId] = settings;
            options.Config["not-installed"] = new(StringComparer.OrdinalIgnoreCase) { ["url"] = "https://other.example.test/in" };
        }).LoadAsync(SnapshotSource.Reload, Ct);
        settings["url"] = "https://later.example.test/in";

        var plugin = Assert.Single(load.Snapshot!.Plugins);
        Assert.Equal(PluginStatus.Valid, plugin.Status);
        Assert.Empty(plugin.Problems);
        Assert.Equal(2, plugin.Config.Count);
        Assert.Equal("https://receiver.example.test/in", plugin.Config["URL"]);
        Assert.Equal(string.Empty, plugin.Config["empty"]);
        Assert.False(plugin.Config.ContainsKey("unset"));
    }

    [Fact]
    public async Task A_plugin_nobody_configured_has_an_empty_configuration()
    {
        using var dir = new TempDataDir();
        using var programs = new TestPrograms();
        programs.AddProgram(FakeProviderCli.ExecutableName);
        TestPlugins.InstallFakeProvider(dir.Paths);

        var load = await NewLoader(dir.Paths, programs).LoadAsync(SnapshotSource.Reload, Ct);

        Assert.Empty(Assert.Single(load.Snapshot!.Plugins).Config);
    }

    [Fact]
    public async Task A_version_command_runs_for_a_granted_program()
    {
        var (variable, record) = NewRecording();
        try
        {
            using var dir = new TempDataDir();
            InstallRecordingPackage(dir.Paths, variable);

            var load = await NewLoader(dir.Paths, new TestSearchPath { Path = TestPlugins.FakeCliDirectory }, options =>
                options.Grants["records"] = new PluginGrant { Exec = ["*"], Env = ["*"] }).LoadAsync(SnapshotSource.Reload, Ct);

            var plugin = Assert.Single(load.Snapshot!.Plugins);
            Assert.Equal(PluginStatus.Valid, plugin.Status);
            Assert.Equal("1.2.3", Assert.Single(plugin.Executables).Version);
            Assert.Single(await File.ReadAllLinesAsync(record, Ct));
        }
        finally
        {
            Environment.SetEnvironmentVariable(variable, null);
            File.Delete(record);
        }
    }

    [Fact]
    public async Task A_version_command_never_runs_for_a_program_the_user_did_not_grant()
    {
        var (variable, record) = NewRecording();
        try
        {
            using var dir = new TempDataDir();
            InstallRecordingPackage(dir.Paths, variable);

            // The environment is granted, so the program would record itself if it ran at all. It must not run:
            // a reload never starts a program the user has not consented to.
            var load = await NewLoader(dir.Paths, new TestSearchPath { Path = TestPlugins.FakeCliDirectory }, options =>
                options.Grants["records"] = new PluginGrant { Env = ["*"] }).LoadAsync(SnapshotSource.Reload, Ct);

            var plugin = Assert.Single(load.Snapshot!.Plugins);
            Assert.Equal(PluginStatus.Valid, plugin.Status);
            var executable = Assert.Single(plugin.Executables);
            Assert.NotNull(executable.Path);
            Assert.Null(executable.Version);
            Assert.False(File.Exists(record), "an ungranted executable was started at reload");
        }
        finally
        {
            Environment.SetEnvironmentVariable(variable, null);
            File.Delete(record);
        }
    }

    /// <summary>
    /// A validation reads a manifest from any folder, so it never runs a version command, even for a program the settings
    /// grant its id: the arguments would be the folder's to choose. The program is looked for and its version left unread.
    /// </summary>
    [Fact]
    public async Task A_validation_never_runs_a_version_command_even_for_a_granted_program()
    {
        var (variable, record) = NewRecording();
        try
        {
            using var dir = new TempDataDir();
            InstallRecordingPackage(dir.Paths, variable);

            var (report, plugin) = await NewLoader(dir.Paths, new TestSearchPath { Path = TestPlugins.FakeCliDirectory }, options =>
                options.Grants["records"] = new PluginGrant { Exec = ["*"], Env = ["*"] }).ValidateAsync(dir.Paths.PluginPackageDirectory("records"), Ct);

            Assert.Equal(CandidateStatus.Valid, report.Status);
            var executable = Assert.Single(plugin!.Executables);
            Assert.NotNull(executable.Path);
            Assert.Null(executable.Version);
            Assert.False(File.Exists(record), "a validation started a program");
        }
        finally
        {
            Environment.SetEnvironmentVariable(variable, null);
            File.Delete(record);
        }
    }

    private static (string Variable, string Record) NewRecording()
    {
        var variable = "FAKE_CLI_RECORD_" + Guid.NewGuid().ToString("N").ToUpperInvariant();
        var record = Path.Combine(Path.GetTempPath(), "jason-tests", variable + ".txt");
        Directory.CreateDirectory(Path.GetDirectoryName(record)!);
        Environment.SetEnvironmentVariable(variable, record);
        return (variable, record);
    }

    private static void InstallRecordingPackage(JasonPaths paths, string variable) => TestPlugins.Write(
        paths,
        "records",
        TestPlugins.Manifest("records", extra: $"""
            capabilities:
              exec:
                executables:
                  - name: {FakeProviderCli.ExecutableName}
                    version_command: ["--version"]
              env:
                variables: [{variable}]
            """),
        "export function invoke() { return { result: {} }; }");

    private static PluginLoader NewLoader(JasonPaths paths, TestPrograms programs, Action<PluginsOptions>? configure = null, string? home = null, string? harnessRoot = null) =>
        NewLoader(paths, new TestSearchPath { Path = programs.Root }, configure, home, harnessRoot);

    private static PluginLoader NewLoader(JasonPaths paths, TestSearchPath search, Action<PluginsOptions>? configure = null, string? home = null, string? harnessRoot = null)
    {
        var options = new PluginsOptions();
        configure?.Invoke(options);
        return new PluginLoader(
            paths,
            new ExecutableResolver(search),
            new TestOptionsMonitor<PluginsOptions>(options),
            TimeProvider.System,
            NullLogger<PluginLoader>.Instance,
            home: home is null ? null : new HarnessHome(home),
            harness: harnessRoot is null ? null : Folders(harnessRoot, home!));
    }

    private static HarnessFolders Folders(string root, string home) =>
        new(
            new LiveSettings<HarnessOptions>(
                new TestOptionsMonitor<HarnessOptions>(new HarnessOptions { Root = root }),
                NullLogger<LiveSettings<HarnessOptions>>.Instance,
                HarnessOptions.Section),
            new HarnessHome(home));
}
