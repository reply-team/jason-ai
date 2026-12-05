using Jason.Cli.Uninstall;

namespace Jason.Cli.Tests.Uninstall;

/// <summary>
/// The machine, as far as an uninstall ever needs one: what it was asked to remove, in order, and nothing
/// actually removed unless this says otherwise.
/// </summary>
/// <remarks>
/// The counterpart of <c>RecordingRegistrar</c>, and here for the same reason with a sharper edge. These
/// tests — and the three guards that type documented command lines for real — run against a machine whose
/// PATH and whose executable belong to whoever started the suite. A remover that acted would act on them.
/// </remarks>
public sealed class RecordingRemover(StepLog? log = null) : IInstallationRemover
{
    /// <summary>Every call, in order, as <c>verb path</c>. The order is the safety property, so it is recorded.</summary>
    public List<string> Calls { get; } = [];

    /// <summary>Whether this platform pretends it can delete its own running image.</summary>
    public bool CanRemoveRunningImage { get; init; } = true;

    /// <summary>Paths this remover refuses, for the tests about a file that cannot go.</summary>
    public HashSet<string> Refuses { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Paths on which the file system itself fails — a file somebody holds open, one marked read-only — the way
    /// this machine's remover does: with the exception the operating system raises, not with a refusal.
    /// </summary>
    public HashSet<string> Locked { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Paths another program holds open for the whole of the wait, failed the way this machine's remover fails them once
    /// the wait is over.
    /// </summary>
    public HashSet<string> HeldOpen { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Paths the operating system refuses with an access-denied: a permission, or a file marked read-only.</summary>
    public HashSet<string> Denied { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// What a failure of this remover says, in words of its own: the system words these failures in the machine's
    /// language, and a fact matching its English would pass only where that is the language.
    /// </summary>
    public static string Said(string path, string failure) => $"'{path}' {failure}, the stand-in says.";

    /// <summary>
    /// Whether the file operations really happen. Off by default: most of these tests are about what was
    /// <em>asked</em>, and a test that wants the tree afterwards says so rather than every test risking it.
    /// </summary>
    public bool ReallyRemoves { get; init; }

    public void RemoveFile(string path)
    {
        Record("file.remove", path);
        if (ReallyRemoves && File.Exists(path))
        {
            File.Delete(path);
        }
    }

    /// <summary>Whether a moved image is pretended to have been left with no cleanup to remove it.</summary>
    public bool LeavesACopy { get; init; }

    /// <summary>Where a running image is pretended to have been moved, when this platform cannot delete one.</summary>
    public string? MovesTo { get; set; }

    public ExecutableOutcome RemoveExecutable(string path)
    {
        Record("executable.remove", path);

        if (!File.Exists(path))
        {
            return new ExecutableOutcome(true, null, "It was already gone.");
        }

        if (CanRemoveRunningImage)
        {
            if (ReallyRemoves)
            {
                File.Delete(path);
            }

            return new ExecutableOutcome(true, null, null);
        }

        var moved = MovesTo ?? path + ".moved";
        if (ReallyRemoves)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(moved)!);
            File.Move(path, moved, overwrite: true);
        }

        return LeavesACopy
            ? new ExecutableOutcome(false, moved, $"It is the running image, so it was moved to '{moved}'; but no cleanup could be started to remove it.", LeftBehind: true)
            : new ExecutableOutcome(false, moved, $"It is the running image, so it was moved to '{moved}'.");
    }

    public bool RemoveDirectoryIfEmpty(string path)
    {
        Record("directory.remove_if_empty", path);
        if (!ReallyRemoves || !Directory.Exists(path) || Directory.EnumerateFileSystemEntries(path).Any())
        {
            return false;
        }

        Directory.Delete(path, recursive: false);
        return true;
    }

    /// <summary>
    /// Trees this remover removes and then fails on, each with the failure it is given, as .NET's recursive delete fails on
    /// a junction an elevated Windows account cannot unmount: the link is gone by the time the error comes, and here
    /// nothing at all is left.
    /// </summary>
    public Dictionary<string, Exception> FailsOnceGone { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// What happens on the machine as a tree's removal begins, before anything else this remover does: a test that needs
    /// the machine changed at that moment, after the entries were read, says what.
    /// </summary>
    public Action<string>? AsATreeGoes { get; init; }

    public void RemoveTree(string path)
    {
        AsATreeGoes?.Invoke(path);
        Record("tree.remove", path);
        if (ReallyRemoves && Directory.Exists(path))
        {
            Directory.Delete(path, recursive: true);
        }

        if (FailsOnceGone.TryGetValue(path, out var failure))
        {
            throw failure;
        }
    }

    /// <summary>What this pretend machine's PATH carries. A test that cares sets it.</summary>
    public PathEntryPlan? PathEntry { get; set; }

    /// <summary>Directories this was asked about. Separate from <see cref="Calls"/>: reading is not removing, and a test asserting that nothing was removed must not be tripped by a question.</summary>
    public List<string> Reads { get; } = [];

    public PathEntryPlan ReadPathEntry(string directory)
    {
        Reads.Add(directory);
        return PathEntry ?? new PathEntryPlan(directory, [], null, Ours: false);
    }

    public PathEntryOutcome RemovePathEntry(PathEntryPlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);
        Record("path.remove", plan.Directory);
        return new PathEntryOutcome(plan.Ours, plan.Ours ? [.. plan.Profiles] : [], plan.Ours ? null : "not ours");
    }

    /// <summary>The keys of the toast's registration this fake says are present; none unless a test says so.</summary>
    public List<string> NotificationKeys { get; init; } = [];

    /// <summary>Keys a toast writes after the first read: what a runtime still running when the plan was read leaves.</summary>
    public List<string> KeysWrittenAfterTheFirstRead { get; init; } = [];

    /// <summary>Whether reading the registry fails, as a registry this account cannot read would.</summary>
    public bool RegistryUnreadable { get; init; }

    private int _registryReads;

    public IReadOnlyList<string> ReadNotificationRegistration()
    {
        if (RegistryUnreadable)
        {
            throw new IOException("the registry refused to be read");
        }

        if (++_registryReads == 2)
        {
            NotificationKeys.AddRange(KeysWrittenAfterTheFirstRead);
        }

        return [.. NotificationKeys];
    }

    public void RemoveNotificationKey(string key)
    {
        Record("notifications.remove", key);
        if (ReallyRemoves)
        {
            NotificationKeys.Remove(key);
        }
    }

    /// <summary>The <c>jason:</c> link registration this fake says is there; none unless a test says so.</summary>
    public LinkRegistrationRead? Link { get; set; }

    /// <summary>The registration a last toast writes after the first read: what a runtime still running when the plan was read leaves.</summary>
    public LinkRegistrationRead? LinkWrittenAfterTheFirstRead { get; init; }

    /// <summary>Whether reading the link registration fails, as classes this account cannot read would.</summary>
    public bool LinkUnreadable { get; init; }

    /// <summary>The command each removal of the link registration was asked to remove it for.</summary>
    public List<string?> LinkRemovedFor { get; } = [];

    private int _linkReads;

    public LinkRegistrationRead? ReadLinkRegistration()
    {
        if (LinkUnreadable)
        {
            throw new IOException("the classes refused to be read");
        }

        if (++_linkReads == 2 && LinkWrittenAfterTheFirstRead is { } written)
        {
            Link = written;
        }

        return Link;
    }

    public void RemoveLinkRegistration(string? command)
    {
        Record("link.remove", Jason.Contracts.Notifications.LinkRegistration.Key);
        LinkRemovedFor.Add(command);
        if (ReallyRemoves)
        {
            Link = null;
        }
    }

    /// <summary>Where this pretend build unpacked its native libraries. A test that cares sets it.</summary>
    public string? ExtractedLibraries { get; set; }

    public string? ReadExtractedLibraries(string executable)
    {
        Reads.Add(executable);
        return ExtractedLibraries;
    }

    public void RemoveExtractedLibraries(string directory)
    {
        Record("extracted.remove", directory);
        if (ReallyRemoves && Directory.Exists(directory))
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    /// <summary>
    /// Paths on which this remover fails with something nobody planned for, rather than refusing: the shape of
    /// an exception an uninstall did not expect, part-way through a run that has already removed things.
    /// </summary>
    /// <summary>The processes said to run each executable: the application open, for the uninstall that must not remove it from under itself.</summary>
    public Dictionary<string, int[]> Running { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>What a look at an executable answers, where a test says, given how many looks came before it; else <see cref="Running"/>.</summary>
    public Func<string, int, IReadOnlyList<int>>? Looks { get; set; }

    public IReadOnlyList<int> RunningFrom(string executable)
    {
        Reads.Add(executable);
        return Looks?.Invoke(executable, Reads.Count - 1) ?? Running.GetValueOrDefault(executable) ?? [];
    }

    /// <summary>
    /// The processes said to run each executable in any session, where a test says so apart from <see cref="Running"/>: a
    /// jason in another session, which this session's look does not see.
    /// </summary>
    public Dictionary<string, int[]> RunningInAnySession { get; } = new(StringComparer.OrdinalIgnoreCase);

    public IReadOnlyList<int> RunningFromInAnySession(string executable)
    {
        Reads.Add($"any-session {executable}");
        return Looks?.Invoke(executable, Reads.Count - 1) ?? RunningInAnySession.GetValueOrDefault(executable) ?? Running.GetValueOrDefault(executable) ?? [];
    }

    /// <summary>
    /// The file each process runs and the command line it was started with, as the system would hand them over, where a test
    /// says; any other process's cannot be read.
    /// </summary>
    public Dictionary<int, (string Image, string CommandLine)> CommandLines { get; } = [];

    /// <summary>Every process whose command line was asked for, in order; apart from <see cref="Reads"/>, which counts the looks.</summary>
    public List<int> CommandLinesAsked { get; } = [];

    public string? CommandLineOf(int pid, string executable)
    {
        CommandLinesAsked.Add(pid);
        return CommandLines.TryGetValue(pid, out var read) && string.Equals(read.Image, executable, StringComparison.OrdinalIgnoreCase) ? read.CommandLine : null;
    }

    /// <summary>The process that started each, where a test says; any other has none that can be told.</summary>
    public Dictionary<int, int> Parents { get; } = [];

    public int? ParentOf(int pid) => Parents.TryGetValue(pid, out var parent) ? parent : null;

    public void UnloadLaunchAgent(string file, string label) => Record("launchagent.unload", file);

    public void DeletePreferences(string domain) => Record("preferences.delete", domain);

    /// <summary>
    /// What launchd says of the job at each read, in order, the last said again once they run out; none, unless a test says,
    /// is a job that is not there.
    /// </summary>
    public List<Jason.Cli.Autostart.LaunchdJob> Jobs { get; } = [];

    /// <summary>The labels launchd was asked about, in order: apart from <see cref="Reads"/>, whose count the looks go by.</summary>
    public List<string> LaunchdReads { get; } = [];

    /// <summary>
    /// launchctl, as a test says it answers, where one does: each read then goes through
    /// <see cref="Jason.Cli.Autostart.LaunchdJobs.Read"/> on the login domain of the user id 501, as this machine's remover
    /// reads this account's, in place of <see cref="Jobs"/>.
    /// </summary>
    internal Jason.Cli.Autostart.BoundedRun? Launchctl { get; set; }

    public Jason.Cli.Autostart.LaunchdJob ReadLaunchdJob(string label)
    {
        LaunchdReads.Add(label);
        if (Launchctl is { } launchctl)
        {
            return Jason.Cli.Autostart.LaunchdJobs.Read(Jason.Cli.Autostart.LaunchdJobs.LoginDomain(501), label, launchctl);
        }

        return Jobs.Count == 0 ? Jason.Cli.Autostart.LaunchdJob.Absent : Jobs[Math.Min(LaunchdReads.Count, Jobs.Count) - 1];
    }

    public void BootOutLaunchdJob(string label) => Record("launchd.bootout", label);

    /// <summary>The waiter's id this pretends to have started, or null for one that could not be.</summary>
    public int? Waiter { get; init; } = 4242;

    /// <summary>The log folder the uninstall handed the waiter, once it did.</summary>
    public string? WaiterLogs { get; private set; }

    public int? HandToUninstaller(string application, int waitFor, string logs)
    {
        Record("application.uninstaller", application);
        WaiterLogs = logs;
        return Waiter;
    }

    /// <summary>What apt's purge of a package answers, where a test says; else the package taken off.</summary>
    public Func<string, Jason.Cli.Update.PackageRun>? Purges { get; set; }

    /// <summary>The bound each purge was given, in order.</summary>
    public List<TimeSpan> PurgeBounds { get; } = [];

    public Task<Jason.Cli.Update.PackageRun> PurgePackageAsync(string package, TimeSpan bound, Action<string> progress, CancellationToken cancellationToken)
    {
        Record("package.purge", package);
        PurgeBounds.Add(bound);
        return Task.FromResult(Purges?.Invoke(package) ?? new Jason.Cli.Update.PackageRun(true, 0, string.Empty));
    }

    public HashSet<string> Breaks { get; } = new(StringComparer.OrdinalIgnoreCase);

    private void Record(string verb, string path)
    {
        if (Breaks.Contains(path))
        {
            throw new InvalidOperationException($"nobody planned for '{path}'.", new FileNotFoundException(string.Empty, "Some.Assembly"));
        }

        if (Refuses.Contains(path))
        {
            throw new RemovalRefused(CliErrors.UninstallRefused, $"'{path}' could not be removed.");
        }

        if (Locked.Contains(path))
        {
            throw new IOException(Said(path, "is locked"));
        }

        if (HeldOpen.Contains(path))
        {
            throw new Jason.Cli.Uninstall.HeldOpen(
                path,
                verb is "directory.remove_if_empty" or "tree.remove" or "extracted.remove",
                InstallationRemovers.HeldFiles,
                new IOException(Said(path, "is in use"), unchecked((int)0x80070020)));
        }

        if (Denied.Contains(path))
        {
            throw new UnauthorizedAccessException(Said(path, "is denied"));
        }

        Calls.Add($"{verb} {path}");
        log?.Add(verb);
    }
}

/// <summary>
/// One ordered list several fakes append to, so a test can assert the order the machine would have seen
/// rather than the order one fake happened to record.
/// </summary>
public sealed class StepLog
{
    private readonly Lock gate = new();

    public List<string> Steps { get; } = [];

    public void Add(string step)
    {
        lock (gate)
        {
            Steps.Add(step);
        }
    }
}
