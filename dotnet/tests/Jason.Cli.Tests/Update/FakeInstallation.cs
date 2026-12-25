using System.IO.Compression;
using System.Net;
using System.Text;
using System.Text.Json;
using Jason.Cli;
using Jason.Cli.Commands;
using Jason.Cli.Process;
using Jason.Cli.Skills;
using Jason.Cli.Tests.Process;
using Jason.Cli.Update;
using Jason.Contracts.Api;
using Jason.Contracts.Discovery;
using Jason.Contracts.Json;
using Jason.Contracts.Plugins;
using Jason.Contracts.Ui;
using Jason.Contracts.Update;
using Jason.Runtime.Tests;

namespace Jason.Cli.Tests.Update;

/// <summary>
/// A whole installation a test can update: an install directory with an executable in it, a data directory, a
/// release to update to, and a runtime that answers as whichever version is installed.
/// </summary>
/// <remarks>
/// Nothing here starts a process or opens a socket. The runtime is the handler below: it answers
/// <c>system.info</c> as the version whose file is at the install path, which is what makes the health check a
/// real check — an applier that swapped nothing gets the old version back and fails, exactly as it would on a
/// machine.
/// </remarks>
public sealed class FakeInstallation : HttpMessageHandler
{
    private readonly TempTree _tree = new();
    private readonly FakeRelease _release;
    private readonly string _dataFolder;

    /// <param name="from">The version installed.</param>
    /// <param name="to">The version the release offers.</param>
    /// <param name="releaseNotices">
    /// The notices the release's archive carries beside the executable, by their names in the archive, with their text. A
    /// release carries its licence alone when not given, as releases before 0.6.0 do.
    /// </param>
    /// <param name="installedIn">
    /// Where under the test's own tree the executable is installed: <c>install</c> when not given, or the folder an application
    /// carries its jason in, for an installation Jason Desktop carries (<see cref="FakeDesktop"/>).
    /// </param>
    /// <param name="dataFolder">
    /// Where under the test's own tree the data directory is: <c>data</c> when not given, or <c>home/.jason</c> for the
    /// account's own installation, whose data directory is the one the account's home names.
    /// </param>
    public FakeInstallation(SemanticVersion? from = null, SemanticVersion? to = null, IReadOnlyDictionary<string, string>? releaseNotices = null, string? installedIn = null, string? dataFolder = null)
    {
        _dataFolder = dataFolder ?? "data";
        _installedIn = installedIn ?? "install";
        From = from ?? SemanticVersion.Current;
        To = to ?? SemanticVersion.Parse("9.9.9");
        ReleaseNotices = releaseNotices ?? new Dictionary<string, string> { ["LICENSE"] = "MIT" };
        _release = new FakeRelease(
            To,
            archive: FakeRelease.Archive(
                ReleaseAssets.For(FakeRelease.Rid),
                [(ReleaseAssets.ExecutableName, Encoding.UTF8.GetBytes($"jason {To}")), .. ReleaseNotices.Select(notice => (notice.Key, Encoding.UTF8.GetBytes(notice.Value)))]));

        Directory.CreateDirectory(InstallDirectory);
        Directory.CreateDirectory(Paths.RunDirectory);
        File.WriteAllText(InstallPath, $"jason {From}");

        Processes = new FakeProcessControl
        {
            OnLaunch = _ =>
            {
                // What a launch does here is what it does on a machine: a runtime comes up and publishes a
                // descriptor. Which version it is, is whatever file is at the install path.
                OnStart?.Invoke();

                // A version put back from DataNewer.FirstRefusing on, on the database the newer one migrated: its runtime
                // refuses before it changes the database, says so in the envelope a refused start writes, and exits.
                if (PutBackRefusesTheDatabase && Installed() == From.ToString())
                {
                    StartsHandedOver.Add(_handedOver);
                    return new FakeProcessHandle(4242)
                    {
                        HasExited = true,
                        ExitCode = 1,
                        Said = PutBackSays ?? JsonSerializer.Serialize(new ErrorResponse(new ErrorBody(DataNewer.Code, DataNewer.Sentence(From.ToString(), Paths.Root), Retryable: false)), JasonJson.Options),
                    };
                }

                // What a first start of a new version does before it listens: it backs the database up and
                // migrates it. The file is real here, because a rollback is going to copy it back.
                if (Migrates && Installed() == To.ToString())
                {
                    WriteBackup(BackupStamp);
                }

                StartsHandedOver.Add(_handedOver);

                // A version that migrates and then never listens publishes no descriptor: from outside, the
                // start happened and nothing answers.
                if (!StartsButNeverServes)
                {
                    Running = true;
                    Publish();
                }

                return new FakeProcessHandle(4242);
            },

            // What the executable at the install path does when an update hands it the rest: `jason update apply` typed
            // into it, against the data directory it was given. Here that program is this build, which is the build
            // under test; what a real one is made of is the update job's to prove.
            OnRunUnder = async (paths, command, error, updateLock, cancellationToken) =>
            {
                // The application, where Jason Desktop carries this installation: its own start, never `jason`.
                if (Desktop is { } desktop && desktop.IsStartOf(command))
                {
                    return await desktop.RunAsync(paths, command, cancellationToken);
                }

                var arguments = command.ToList();
                var feed = arguments[arguments.IndexOf("--feed") + 1];
                var drain = arguments.IndexOf("--drain-seconds") is >= 0 and var at ? int.Parse(arguments[at + 1], System.Globalization.CultureInfo.InvariantCulture) : (int?)null;
                var said = new StringWriter();
                OnHandOver?.Invoke(command);
                _handedOver = true;
                try
                {
                    // The program run is the one the command names: the new build at the install path, or the copy of a carried
                    // jason under the data directory, which reads where it runs from as itself.
                    // The child is handed the update's lock in its environment, and in that alone, as a real child is.
                    var exit = await UpdateCommands.ApplyAsync(
                        (Machine ?? Env!) with { Out = said, Error = error, Paths = paths, InstallPath = command[0], Variables = Handed((Machine ?? Env!).Variables, updateLock) },
                        feed,
                        null,
                        drain,
                        human: false,
                        finish: arguments.Contains("--finish"),
                        cancellationToken);
                    return new FinishedCommand(exit, said.ToString());
                }
                finally
                {
                    _handedOver = false;
                }
            },
        };

        Out = new StringWriter();
        Error = new StringWriter();
        // Including which file this installation is installed as. A verb that worked that out for itself here
        // would work out the test host, and replace it. And where its agent harnesses are: a home directory of its
        // own, with none in it, so the skills an update redeploys are only ever ones a test put there.
        Env = new CliEnvironment(Out, Error, Paths, this, null, Processes, InstallPath, Harnesses: HarnessLocators.ForHome(Path.Combine(_tree.Root, "home")));
    }

    /// <summary>
    /// The variables a child run with the update's lock is handed: the environment's own, the lock's variable taken out, and
    /// put back with the nonce where one was handed.
    /// </summary>
    private static Dictionary<string, string> Handed(IReadOnlyDictionary<string, string>? variables, string? updateLock)
    {
        var handed = variables is null ? new Dictionary<string, string>() : new Dictionary<string, string>(variables);
        handed.Remove(UpdateLock.Variable);
        if (updateLock is not null)
        {
            handed[UpdateLock.Variable] = updateLock;
        }

        return handed;
    }

    public SemanticVersion From { get; }

    public SemanticVersion To { get; }

    /// <summary>The notices the release's archive carries, by their names in the archive.</summary>
    public IReadOnlyDictionary<string, string> ReleaseNotices { get; }

    /// <summary>The notices beside an executable, by the names they are kept under there, with their text.</summary>
    public static Dictionary<string, string> NoticesBeside(string executable) =>
        ReleaseAssets.Notices
            .Select(notice => ReleaseAssets.NoticeBeside(executable, notice))
            .Where(File.Exists)
            .ToDictionary(path => Path.GetFileName(path), File.ReadAllText, StringComparer.Ordinal);

    /// <summary>Notices beside an executable, as an install or an earlier update would have left them.</summary>
    public static void WriteNoticesBeside(string executable, IReadOnlyDictionary<string, string> notices)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(executable)!);
        foreach (var (notice, text) in notices)
        {
            File.WriteAllText(ReleaseAssets.NoticeBeside(executable, notice), text);
        }
    }

    public JasonPaths Paths => new(Path.Combine(_tree.Root, _dataFolder));

    /// <summary>The test's own tree, for a fake that lays things beside the installation.</summary>
    public string Root => _tree.Root;

    private readonly string _installedIn;

    /// <summary>The application that carries this installation, where a test made one: its starts are answered by it.</summary>
    public FakeDesktop? Desktop { get; set; }

    /// <summary>What to do as a command an update hands the rest to is run, before it runs: for a test about one that fails.</summary>
    public Action<IReadOnlyList<string>>? OnHandOver { get; set; }

    public UpdatePaths Update => new(Paths);

    public string InstallDirectory => Path.Combine(_tree.Root, _installedIn);

    public string InstallPath => Path.Combine(InstallDirectory, ReleaseAssets.ExecutableName);

    public CliEnvironment Env { get; }

    public StringWriter Out { get; }

    public StringWriter Error { get; }

    public FakeProcessControl Processes { get; }

    /// <summary>Whether the update has been handed to the executable at the install path, and is being run there.</summary>
    private bool _handedOver;

    /// <summary>For each start of a runtime, in order, whether the executable the update was handed to made it.</summary>
    public List<bool> StartsHandedOver { get; } = [];

    /// <summary>
    /// The machine the executable an update is handed to runs on: <see cref="Env"/>, unless a test gave the verb an
    /// environment of its own — a runner for its programs, a harness to find — which a program started on that machine
    /// would see as well, and so says so here.
    /// </summary>
    public CliEnvironment? Machine { get; set; }

    /// <summary>The process id the runtime here names in its descriptor and in its answers.</summary>
    public const int Pid = 77;

    private bool _running;

    /// <summary>
    /// Whether a runtime is answering. A stopped installation is the ordinary case for an update. For as long as one
    /// answers, its process is in the process table under the id its descriptor names, started when the descriptor says.
    /// </summary>
    public bool Running
    {
        get => _running;
        private set
        {
            _running = value;
            if (value)
            {
                Processes.RunningPids.Add(Pid);
                Processes.StartTimes.Remove(Pid);
            }
            else
            {
                Processes.RunningPids.Remove(Pid);
            }
        }
    }

    /// <summary>How many attempts the runtime says are still running, until a drain takes them away.</summary>
    public int RunningAttempts { get; set; }

    /// <summary>What the dispatcher says it is doing, so a test can see the drain and the resume land.</summary>
    public DispatcherState State { get; private set; } = DispatcherState.Running;

    /// <summary>Every operation the applier asked the runtime for, in order.</summary>
    public List<string> Operations { get; } = [];

    /// <summary>
    /// What the ledger on disk said at the moment each operation arrived, and whether the install path held an
    /// executable then. The ledger is written before the step it names is taken, so this is how a test sees that
    /// promise kept: the runtime is asked to drain only after the file says "drained". The install path is
    /// recorded beside it because the window where that path is empty is the one window a person cannot get out
    /// of by typing <c>jason update</c>, and it must be nowhere but between the keeping and the swap.
    /// </summary>
    public List<(string Operation, UpdateStep? Step, bool Installed)> Witnessed { get; } = [];

    /// <summary>Something to do when the applier starts a runtime, for a test about a start going wrong.</summary>
    public Action? OnStart { get; set; }

    /// <summary>
    /// Something to do when the applier stops the runtime — the last moment a test can reach into an update,
    /// because nothing is asked of any runtime between there and the swap.
    /// </summary>
    public Action? OnStop { get; set; }

    /// <summary>
    /// A new version that migrates the database and then never answers: the case a rollback exists for, and the
    /// one where nothing can be asked of the runtime because it never listened.
    /// </summary>
    public bool StartsButNeverServes { get; set; }

    /// <summary>
    /// Whether the version this update replaced refuses to start once it is put back, as one from
    /// <see cref="DataNewer.FirstRefusing"/> on does on a database the newer one migrated and a rollback left as it is.
    /// </summary>
    public bool PutBackRefusesTheDatabase { get; set; }

    /// <summary>What that refusing start says on its standard error, where it is not the refusal's own envelope.</summary>
    public string? PutBackSays { get; set; }

    /// <summary>
    /// What the runtime says it is, when that has to differ from whatever file is at the install path.
    /// </summary>
    /// <remarks>
    /// By default the runtime here answers as the file, which is what makes the ordinary tests realistic — but
    /// it also means a health check that read the file instead of asking the runtime would pass them all. This
    /// separates the two, so the health check can be shown to ask.
    /// </remarks>
    public string? ServesVersion { get; set; }

    /// <summary>The API the runtime says it speaks in <c>system.info</c>, for a test about a build made for another.</summary>
    public string SpeaksApi { get; set; } = "v1";

    /// <summary>Set to have the runtime stop answering once the ledger says <c>complete</c>: it went away after it was healthy.</summary>
    public bool GoesSilentOnceComplete { get; set; }

    /// <summary>
    /// Whether the runtime refuses to stop. It is the one failure that leaves a runtime up and answering, which
    /// is what makes it the case where an update's own stop has something to print.
    /// </summary>
    public bool RefusesToStop { get; set; }

    /// <summary>Whether the runtime answers a drain with an error envelope rather than draining.</summary>
    public bool RefusesToDrain { get; set; }

    /// <summary>
    /// Whether the runtime stops and leaves its descriptor behind, as one does when another program holds the file:
    /// the process goes, the address answers nothing, and the file stays.
    /// </summary>
    public bool LeavesItsDescriptorOnStop { get; set; }

    private int _starts;

    /// <summary>The instance the runtime here is: <c>rt_FAKE</c> for the first start, and an id of its own for each after.</summary>
    public string InstanceId => _starts <= 1 ? "rt_FAKE" : $"rt_FAKE{_starts}";

    /// <summary>
    /// Whether a drain really ends the work in flight. A runtime whose children outlive the bound is the case
    /// the drain's own give-up exists for, and it never ran while the drain here zeroed the count.
    /// </summary>
    public bool DrainEndsTheWork { get; set; } = true;

    /// <summary>The newest line in the chronicle, as this runtime would report it.</summary>
    public string Chronicle { get; set; } = "jrn_01M2XVJ84TFRG54VKC291A53F2";

    /// <summary>What a restored backup contains, so a test can see that the file really came back.</summary>
    public const string BackupContent = "the database as it was before the update";

    /// <summary>
    /// A rollback over this installation, on the system clock: every wait it takes is over in milliseconds,
    /// because the runtime here publishes its descriptor the moment it is launched and the wait for it is read
    /// before the first delay.
    /// </summary>
    public UpdateRollback Rollback() => new(Env, Update, TimeProvider.System);

    /// <summary>
    /// A rollback whose waits are on a clock the test moves. The one wait that is not over in milliseconds is
    /// the wait for a runtime that never answers — a minute of every suite run, spent proving a message.
    /// </summary>
    public UpdateRollback Rollback(TimeProvider clock) => new(Env, Update, clock);

    /// <summary>Whatever the database is supposed to contain at this point in a test.</summary>
    public void WriteDatabase(string content)
    {
        Directory.CreateDirectory(Paths.StateDirectory);
        File.WriteAllText(Paths.DatabaseFile, content);
    }

    /// <summary>
    /// A backup as the migrator writes one: the name carries whole seconds, which is the point of the test that
    /// uses this — a backup written inside the same second as the stop still belongs to this update. The copy a start
    /// takes for another reason than a migration has <paramref name="named"/> after the seconds.
    /// </summary>
    public string WriteBackup(DateTimeOffset stamp, string named = "before-20260920000000_Next")
    {
        Directory.CreateDirectory(Paths.BackupsDirectory);
        var name = $"jason-{stamp.UtcDateTime:yyyyMMdd'T'HHmmss'Z'}-{named}.db";
        var path = Path.Combine(Paths.BackupsDirectory, name);
        File.WriteAllText(path, BackupContent);
        return path;
    }

    /// <summary>
    /// Every address the update fetched for itself, in order: the feed and the archive. The UI's two files are left
    /// out, because its step fetches them after every update, resumed or not, and so is all the <c>plugins</c> step
    /// fetches, for the same reason; <see cref="FakeRelease.Requested"/> has everything.
    /// </summary>
    public List<string> Fetched =>
    [
        .. _fetched.Where(fetched => fetched.Step != UpdateStep.Plugins).Select(fetched => fetched.Path).Where(path =>
            !path.EndsWith("/" + ReleaseAssets.Checksums, StringComparison.Ordinal) && !path.EndsWith("/" + UiAssetLayout.AssetName, StringComparison.Ordinal)),
    ];

    /// <summary>
    /// Every address asked of the release, the step the ledger on disk named when it was asked, and whether the executable
    /// an update handed the rest to asked it.
    /// </summary>
    private readonly List<(string Path, UpdateStep? Step, bool HandedOver)> _fetched = [];

    /// <summary>Everything the <c>plugins</c> step asked of the release, in order, and whether a handed-over run asked it.</summary>
    public List<(string Path, bool HandedOver)> FetchedForPlugins =>
        [.. _fetched.Where(fetched => fetched.Step == UpdateStep.Plugins).Select(fetched => (fetched.Path, fetched.HandedOver))];

    /// <summary>A plugin package a test made: its files, the archive a release publishes and the digest of the tree.</summary>
    public sealed record PluginPackage(string Id, SemanticVersion Version, IReadOnlyList<(string Name, string Text)> Files, byte[] Zip, string Digest);

    /// <summary>The package <paramref name="id"/> at <paramref name="version"/>, its files saying which version they are.</summary>
    public static PluginPackage Plugin(string id, string version)
    {
        (string Name, string Text)[] files =
        [
            ("plugin.yaml", $"id: {id}\nversion: {version}\n"),
            ("main.js", $"export default {{ version: \"{version}\" }};\n"),
            ("modules/send.js", $"// send, as {version} does it\n"),
        ];
        var digest = PackageDigest.Compute(files.Select(file => new PackageFile(file.Name, Encoding.UTF8.GetByteCount(file.Text), () => new MemoryStream(Encoding.UTF8.GetBytes(file.Text))))).Digest;

        using var memory = new MemoryStream();
        using (var zip = new ZipArchive(memory, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (name, text) in files)
            {
                using var stream = zip.CreateEntry(name).Open();
                stream.Write(Encoding.UTF8.GetBytes(text));
            }
        }

        return new PluginPackage(id, SemanticVersion.Parse(version), files, memory.ToArray(), digest);
    }

    /// <summary>What <c>plugin.reload</c> answers, the registry's JSON; a test sets the plugins it lists.</summary>
    public string ReloadAnswer { get; set; } = "{\"plugins\":[]}";

    /// <summary>The package placed in the plugins directory, as an install of it leaves it.</summary>
    public FakeInstallation WithInstalledPlugin(PluginPackage package)
    {
        var directory = Paths.PluginPackageDirectory(package.Id);
        foreach (var (name, text) in package.Files)
        {
            var file = Path.Combine(directory, name);
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllText(file, text);
        }

        return this;
    }

    /// <summary>
    /// The release this installation updates to publishes <paramref name="package"/>, its record holding <paramref name="earlier"/>
    /// beside it.
    /// </summary>
    public FakeInstallation PublishingPlugin(PluginPackage package, params PluginPackage[] earlier)
    {
        _release.WithPlugin(package.Id, package.Version, package.Zip, package.Digest, earlier: earlier.Select(before => (before.Version, before.Digest)));
        return this;
    }

    /// <summary>The digest of what is installed as <paramref name="id"/>, or null when nothing is.</summary>
    public string? PluginDigest(string id)
    {
        var directory = Paths.PluginPackageDirectory(id);
        return Directory.Exists(directory) ? PackageDigest.Compute(directory).Digest : null;
    }

    public Uri Feed => _release.Feed;

    /// <summary>The release this installation can update to, for tests that need its bytes or its digest.</summary>
    public FakeRelease Release => _release;

    /// <summary>Serves this installation's release from a plain directory, the way CI serves one.</summary>
    public FakeInstallation ServedFromADirectory()
    {
        _release.ServedFromADirectory();
        return this;
    }

    /// <summary>
    /// The runtime goes away without being asked: stopped by hand, crashed, or a machine that was rebooted.
    /// Everything an update left on disk stays exactly as it was.
    /// </summary>
    public void RuntimeGoesAway()
    {
        Running = false;
        File.Delete(Paths.DescriptorFile);
    }

    /// <summary>
    /// The runtime's process ends without being stopped: it crashed, or the sign-out that ended its session ended it.
    /// Its descriptor stays behind, naming a process that has gone, and nothing answers at the address it names.
    /// </summary>
    public void RuntimeDies() => Running = false;

    /// <summary>The runtime stopped as <c>jason runtime stop</c> stops it, by a program other than the verb under test.</summary>
    public void RuntimeStopped()
    {
        Running = false;
        File.Delete(Paths.DescriptorFile);
    }

    /// <summary>Starts with a runtime already up, which is what an update usually finds.</summary>
    public FakeInstallation WithRuntime(int runningAttempts = 0)
    {
        Running = true;
        RunningAttempts = runningAttempts;
        Publish();
        return this;
    }

    /// <summary>An applier over this installation, on the system clock: the waits here are milliseconds.</summary>
    public UpdateApplier Applier() => new(Env, Update, TimeProvider.System, InstallPath);

    /// <summary>
    /// An applier whose waits are on a clock the test moves, for the one case where a wait is not milliseconds:
    /// a new version that starts and never listens, which the applier waits a full minute for.
    /// </summary>
    public UpdateApplier Applier(TimeProvider clock) => new(Env, Update, clock, InstallPath);

    /// <summary>
    /// When a killed update began. A fixed moment in the past, so that a run which carries that update on can
    /// be told from a run which quietly started a new one: the second would stamp its own clock.
    /// </summary>
    public static DateTimeOffset Interrupted { get; } = new(2026, 9, 19, 7, 0, 0, TimeSpan.Zero);

    /// <summary>
    /// Puts this installation in the state a process dying at <paramref name="step"/> leaves behind: every step
    /// up to and including that one performed, and the ledger that names it on disk.
    /// </summary>
    /// <remarks>
    /// The ledger is written <em>before</em> the step it names, so "the ledger says <c>kept</c>" is what a
    /// process arriving after the kill sees whether or not the keeping finished. The effects below are the
    /// applier's own, performed here rather than mocked: what a test calls a kill point has to be a state a
    /// machine really reaches.
    /// </remarks>
    public UpdateLedger Killed(UpdateStep step)
    {
        var ledger = new UpdateLedger(
            SemanticVersion.Current,
            To,
            step,
            Interrupted,
            InstallPath,
            Update.StagedExecutable(To),
            Update.PreviousExecutable);

        if (step >= UpdateStep.Staged)
        {
            Directory.CreateDirectory(Update.StagedFor(To));
            File.WriteAllText(Update.StagedExecutable(To), $"jason {To}");
            WriteNoticesBeside(Update.StagedExecutable(To), ReleaseNotices);
        }

        if (step >= UpdateStep.Drained && Running)
        {
            State = DispatcherState.Draining;
            RunningAttempts = 0;
        }

        if (step >= UpdateStep.Stopped)
        {
            if (Running)
            {
                Running = false;
                File.Delete(Paths.DescriptorFile);
            }

            ledger = ledger with { StoppedAt = Interrupted };
        }

        if (step >= UpdateStep.Kept)
        {
            Directory.CreateDirectory(Update.Previous);
            Directory.CreateDirectory(Update.Applier);
            File.Copy(InstallPath, Path.Combine(Update.Applier, ReleaseAssets.ExecutableName), overwrite: true);
            foreach (var notice in ReleaseAssets.Notices)
            {
                File.Delete(ReleaseAssets.NoticeBeside(Update.PreviousExecutable, notice));
            }

            File.Move(InstallPath, Update.PreviousExecutable, overwrite: true);
            foreach (var notice in ReleaseAssets.Notices.Where(notice => File.Exists(ReleaseAssets.NoticeBeside(InstallPath, notice))))
            {
                File.Move(ReleaseAssets.NoticeBeside(InstallPath, notice), ReleaseAssets.NoticeBeside(Update.PreviousExecutable, notice));
            }
        }

        if (step >= UpdateStep.Swapped)
        {
            File.Move(Update.StagedExecutable(To), InstallPath);
            foreach (var notice in ReleaseAssets.Notices.Where(notice => File.Exists(ReleaseAssets.NoticeBeside(Update.StagedExecutable(To), notice))))
            {
                File.Move(ReleaseAssets.NoticeBeside(Update.StagedExecutable(To), notice), ReleaseAssets.NoticeBeside(InstallPath, notice));
            }
        }

        if (step >= UpdateStep.Started)
        {
            Running = true;
            Publish();
        }

        ledger.Write(Update.Ledger);
        return ledger;
    }

    /// <summary>The version the file at the install path claims to be, which is what a runtime here reports.</summary>
    public string Installed() => File.Exists(InstallPath)
        ? File.ReadAllText(InstallPath).Replace("jason ", string.Empty, StringComparison.Ordinal).Trim()
        : "nothing";

    public UpdateLedger? Ledger() => UpdateLedger.ReadFile(Update.Ledger);

    /// <summary>The step the ledger on disk names, or null when there is none or it cannot be read as one.</summary>
    private UpdateStep? StepOnDisk()
    {
        try
        {
            return Ledger()?.Step;
        }
        catch (Exception unread) when (unread is UpdateLedgerException or IOException)
        {
            return null;
        }
    }

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var url = request.RequestUri!;
        if (url.Port == 5000)
        {
            return Task.FromResult(Answer(url.AbsolutePath));
        }

        // Anything else is the release feed, which has its own rules about what it will serve.
        _fetched.Add((url.AbsolutePath, StepOnDisk(), _handedOver));
        return Task.FromResult(_release.Answer(request));
    }

    private HttpResponseMessage Answer(string path)
    {
        var operation = path[(path.LastIndexOf('/') + 1)..];
        Operations.Add(operation);
        Witnessed.Add((operation, Ledger()?.Step, File.Exists(InstallPath)));

        if (!Running || (GoesSilentOnceComplete && Ledger()?.Step == UpdateStep.Complete))
        {
            throw new HttpRequestException("connection refused");
        }

        switch (operation)
        {
            case "system.drain":
                if (RefusesToDrain)
                {
                    return new HttpResponseMessage(HttpStatusCode.InternalServerError)
                    {
                        Content = new StringContent(
                            "{\"error\":{\"code\":\"internal\",\"message\":\"the dispatcher could not be paused\",\"retryable\":true}}",
                            Encoding.UTF8,
                            "application/json"),
                    };
                }

                State = DispatcherState.Draining;

                // A drain ends the work in flight the way the runtime's own enforcer would — unless the test is
                // about an attempt that outlives it, which is what the drain's bound is for.
                if (DrainEndsTheWork)
                {
                    RunningAttempts = 0;
                }

                return Json(new DrainResponse(State, RunningAttempts));

            case "system.resume":
                State = DispatcherState.Running;
                return Json(new DrainResponse(State, RunningAttempts));

            case "plugin.reload":
                // The registry a reload answers: no plugin unless a test names what it lists.
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(ReloadAnswer, Encoding.UTF8, "application/json") };

            case "system.shutdown":
                if (RefusesToStop)
                {
                    // What a runtime answers when it will not go: an error envelope, which `jason runtime stop`
                    // prints - and which an update has to keep off the stdout its own document goes to.
                    return new HttpResponseMessage(HttpStatusCode.InternalServerError)
                    {
                        Content = new StringContent(
                            "{\"error\":{\"code\":\"internal\",\"message\":\"the runtime would not stop\",\"retryable\":false}}",
                            Encoding.UTF8,
                            "application/json"),
                    };
                }

                Running = false;
                if (!LeavesItsDescriptorOnStop)
                {
                    File.Delete(Paths.DescriptorFile);
                }

                OnStop?.Invoke();
                return Json(new ShutdownResponse(InstanceId, Pid, Stopping: true));

            case "system.info":
                return Json(Info());

            case "journal.list":
                return Json(new Page<JournalEntryDto>(
                    [new JournalEntryDto(Chronicle, DateTimeOffset.UnixEpoch, new ActorRef(ActorType.System), "work_item_created", null, null, null, null, null, null, null)],
                    null));

            default:
                return new HttpResponseMessage(HttpStatusCode.NotFound) { Content = new StringContent("{}") };
        }
    }

    private SystemInfoResponse Info() => new(
        ServesVersion ?? Installed(),
        SpeaksApi,
        InstanceId,
        Pid,
        DateTimeOffset.UnixEpoch,
        Paths.Root,
        new DatabaseInfo(["20260913225419_InitialCreate"], MigratedOnStart(), BackupOnStart()),
        new DispatcherInfo(State, 10, 4, RunningAttempts, null, 1, 0),
        new PluginsInfo(0, "snp_EMPTY", DateTimeOffset.UnixEpoch, true),
        new RoutesInfo("rts_EMPTY", DateTimeOffset.UnixEpoch, null, 0, 0),
        null);

    /// <summary>What the new version's first start applied, when this installation is set up to have migrated.</summary>
    public IReadOnlyList<string> MigratedOnStart() => Migrates && Installed() == To.ToString() ? ["20260920000000_Next"] : [];

    /// <summary>The moment in the backup's name, fixed so a test can name the file it expects.</summary>
    public static DateTimeOffset BackupStamp { get; } = new(2026, 9, 19, 12, 0, 0, TimeSpan.Zero);

    private string? BackupOnStart() => MigratedOnStart().Count == 0
        ? null
        : Path.Combine(Paths.BackupsDirectory, $"jason-{BackupStamp.UtcDateTime:yyyyMMdd'T'HHmmss'Z'}-before-20260920000000_Next.db");

    /// <summary>Whether the new version's first start migrates the database, as a real new version may.</summary>
    public bool Migrates { get; set; }

    private HttpResponseMessage Json<T>(T body) => new(HttpStatusCode.OK)
    {
        Content = new StringContent(JsonSerializer.Serialize(body, JasonJson.Options), Encoding.UTF8, "application/json"),
    };

    /// <summary>The executable the runtime names in its descriptor as the one it runs from; none where a test names none.</summary>
    public string? RunsFrom { get; set; }

    private void Publish()
    {
        // Each start is an instance of its own, as on a machine: a descriptor left behind by the last one names that
        // one, and the next names itself.
        _starts++;
        Directory.CreateDirectory(Paths.RunDirectory);
        File.WriteAllText(
            Paths.DescriptorFile,
            JsonSerializer.Serialize(
                new RuntimeDescriptor("v1", Installed(), InstanceId, Pid, "http://127.0.0.1:5000", "the-token", DateTimeOffset.UnixEpoch, RunsFrom),
                JasonJson.Options));
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _release.Dispose();
            _tree.Dispose();
        }

        base.Dispose(disposing);
    }
}
