using System.ComponentModel;
using System.Diagnostics;
using System.Text;
using System.Text.Json;
using Jason.Contracts.Api;
using Jason.Contracts.Discovery;
using Jason.Contracts.Execution;
using Jason.Contracts.Json;
using Jason.Contracts.Programs;
using Jason.Contracts.Update;
using Jason.Runtime.Configuration;
using Jason.Runtime.Execution.Hosts;
using Jason.Runtime.Plugins.Registry;
using Microsoft.Extensions.Logging;

namespace Jason.Runtime.Execution;

/// <summary>
/// Runs one attempt of an <c>ai_role</c> work item by starting the role's entry command as a child process.
/// It is deliberately generic: the runtime prepares the directory the attempt runs in, launches a program,
/// hands it one JSON envelope on stdin and watches it end, and nothing more. Which agent framework is behind
/// that command is the user's business, and no flag of any host's is composed here.
/// <para>
/// The envelope never carries the capability token — the child reads the descriptor file named in it — and
/// neither does the environment, so a host that dumps its own environment leaks nothing. What the child writes
/// is kept in its work directory with the token redacted line by line, and the end of what it said travels back
/// as the trace of a failed attempt.
/// </para>
/// </summary>
public sealed class AiRoleCommand(
    JasonPaths paths,
    TokenRedactor redactor,
    LiveSettings<RolesOptions> roles,
    IEnumerable<IAgentHost> hosts,
    PluginRegistry plugins,
    ILogger<AiRoleCommand> logger,
    ISearchPath? searchPath = null) : ICommand
{
    /// <summary>
    /// The full path an entry command's program is started by: a full path as it is, and a bare name as the runtime's
    /// search path's full entries give it (<see cref="ProgramLookup.FullPathOf"/>); null for anything else.
    /// </summary>
    internal static string? StartedBy(string program, ISearchPath searchPath)
    {
        ArgumentNullException.ThrowIfNull(searchPath);
        return ProgramLookup.FullPathOf(program, new ProgramSearchPath(searchPath.Path, searchPath.PathExt));
    }

    /// <summary>What the envelope names where the claim handed over no memory files: every level unknown.</summary>
    private static readonly MemoryFileLocations NoMemoryFiles = new(null, null, null);

    /// <summary>
    /// How long the launcher waits for the child's pipes once the child itself has ended. A constant rather than
    /// a setting: by this point the work is over and the only question left is how long to hold a handler slot
    /// open for output nobody is waiting on, which is not a choice an installation gains anything by making.
    /// </summary>
    public const int OutputGraceMs = 5_000;

    public WorkItemKind Kind => WorkItemKind.AiRole;

    public async Task<CommandOutcome> RunAsync(CommandContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);

        Directory.CreateDirectory(context.WorkDir);
        var launch = new AttemptLaunchDto(context.EntryCommand, context.WorkDir, null, null);

        if (context.EntryCommand.Count == 0)
        {
            return new CommandOutcome.LaunchFailed("The role has no entry command.", launch);
        }

        // The host the claim's profile names, by the one implementation registered for it; none where no profile ran
        // the work, and a host the claim named that this build no longer registers is refused rather than guessed at.
        IAgentHost? host = null;
        if (context.Host is { } kind)
        {
            host = hosts.LastOrDefault(candidate => candidate.Kind == kind);
            if (host is null)
            {
                return new CommandOutcome.LaunchFailed(
                    "The execution profile names a host this build cannot start.", launch, AttemptErrors.HostNotAvailable);
            }
        }

        // What the agent will find where it runs: what it may not do, and how to do the job. Both are written
        // before the child exists, laid out where the host reads them, and a role whose skill a host would silently
        // ignore ends the attempt here.
        var prepared = WorkDirectory.Prepare(
            context.WorkDir,
            context.Deny ?? [],
            context.Role,
            paths.RoleSkillsDirectory,
            roles.Current.MaxSkillBytes,
            host,
            context.Allow,
            context.Entry);
        if (prepared.RefusalCode is { } refusal)
        {
            return new CommandOutcome.LaunchFailed(prepared.Message!, launch, refusal);
        }

        // What this attempt was given, kept where the rest of the launch is kept: which rules the agent ran
        // under, and whether it was taught anything at all.
        // And which entry it came in by, with the text its file held in the copy, or none where the copy has no such file:
        // the attempt still runs, and is never handed some other text in its place.
        var entry = context.Entry is { } name ? prepared.Entry ?? WorkDirectoryEntry.Absent(name) : null;
        launch = launch with
        {
            Deny = context.Deny,
            Allow = context.Allow is { Count: > 0 } allow ? allow : null,
            RoleSkill = prepared.Skill,
            Entry = entry is null ? null : new LaunchEntryRecordDto(entry.Entry.Name, entry.Bytes),
        };

        // Where the person's memory files are, as the claim decided it with the command that may read them: named
        // here as they are, never looked up again, so the envelope cannot know better than the provenance.
        var memoryFiles = context.MemoryFiles ?? NoMemoryFiles;

        // An agent speaks to Jason, and writes UTF-8: its transcript and the words it ends with are read as UTF-8,
        // whatever this console's code page.
        // Started by its full path, and a program found nowhere is a launch that failed, as one that is not there is.
        if (StartedBy(context.EntryCommand[0], searchPath ?? new EnvironmentSearchPath()) is not { } program)
        {
            return new CommandOutcome.LaunchFailed($"'{context.EntryCommand[0]}' is not a program on the search path, nor a full path to one.", launch);
        }

        var startInfo = ChildProcess.StartInfo(program, ChildKind.SpeaksToJason);
        startInfo.WorkingDirectory = context.WorkDir;

        // The first element is the program; the rest are arguments, passed one by one so nothing has to be
        // quoted and no shell ever sees them.
        for (var index = 1; index < context.EntryCommand.Count; index++)
        {
            startInfo.ArgumentList.Add(context.EntryCommand[index]);
        }

        // The child works against the same data directory this runtime owns, knows which attempt it is, and can
        // find the command that calls home. Nothing else is added — least of all the token, which belongs in the
        // descriptor file and nowhere else. The runtime's configuration and the names granted to a plugin are taken out.
        LaunchEnvironment.Apply(
            startInfo.Environment,
            paths.Root,
            context.AttemptId,
            context.WorkItemId,
            ProgramResolver.ExecutableDirectory,
            host?.Environment,
            plugins.Snapshot.Plugins.SelectMany(plugin => plugin.Grants.Env));

        // And two things are taken away: the mark of an update's own launch says whose start this runtime was, and an
        // agent that ran `jason runtime run` with it would start a runtime around an update it is no part of; and the
        // confinement of the call that ran this runtime in the foreground is that call's, never a role's.
        startInfo.Environment.Remove(UpdateLaunch.Variable);
        startInfo.Environment.Remove(Confinement.Variable);
        startInfo.Environment.Remove(Confinement.ChatTurnVariable);

        Process process;
        try
        {
            process = ChildProcess.Start(startInfo)
                ?? throw new IOException($"Starting '{context.EntryCommand[0]}' produced no process.");
        }
        catch (Win32Exception ex)
        {
            return new CommandOutcome.LaunchFailed(ex.Message, launch);
        }
        catch (IOException ex)
        {
            return new CommandOutcome.LaunchFailed(ex.Message, launch);
        }
        catch (InvalidOperationException ex)
        {
            return new CommandOutcome.LaunchFailed(ex.Message, launch);
        }

        using (process)
        {
            launch = launch with { Pid = process.Id };
            logger.LogInformation(
                "Attempt {AttemptId} of work item {WorkItemId} started as pid {Pid}",
                context.AttemptId,
                context.WorkItemId,
                process.Id);

            // Registered before anything can block: a kill that arrives while the envelope is still being
            // written must be honoured just as promptly as one that arrives an hour into the run.
            using var killer = context.Kill.Register(() => TryKill(process));

            // The pipes are drained from the first moment. A child that talks before it reads would otherwise
            // fill its output buffer and wait forever for a reader that is itself waiting to finish writing.
            var said = new StringBuilder();
            var warned = new StringBuilder();
            string? finalMessage = null;

            // The same bound guards both files, because a file is a file; only the transcript's truncation is
            // reported on the attempt, since that is what the launch record publishes. What is kept of the end of either
            // stream is cut to its own length either way, so what explains an exit is unaffected by what the file kept.
            var maxBytes = roles.Current.MaxStdoutBytes;
            var transcript = OutputPump.PumpAsync(process.StandardOutput, Path.Combine(context.WorkDir, "stdout.log"), redactor, said, AttemptTrace.PartLength, maxBytes, Heard);
            var diagnostics = OutputPump.PumpAsync(process.StandardError, Path.Combine(context.WorkDir, "stderr.log"), redactor, warned, AttemptTrace.PartLength, maxBytes);

            await WriteEnvelopeAsync(process, context, memoryFiles, host, entry?.Entry).ConfigureAwait(false);

            // Deliberately not the runtime's own token: a shutdown drains and lets children finish, and a
            // survivor completes its attempt against the next runtime instance rather than dying with this one.
            await process.WaitForExitAsync(CancellationToken.None).ConfigureAwait(false);

            // The child has ended, and what it left behind may still hold its pipes: a read end ends only when
            // every writer has let go, so a background command the agent started and abandoned would hold this
            // attempt open for as long as that helper lived — and the handler with it, which is a slot of
            // Dispatcher:MaxParallel gone until the runtime restarts. Bounded by the same grace the plugin
            // invoker waits for its own pipes, and the fact recorded rather than guessed at afterwards.
            var settled = await SettleAsync(transcript, diagnostics, OutputGraceMs).ConfigureAwait(false);

            launch = launch with
            {
                ExitCode = process.ExitCode,
                StdoutTruncated = settled && await transcript.ConfigureAwait(false),
                OutputAbandoned = !settled,
            };
            logger.LogInformation(
                "Attempt {AttemptId} of work item {WorkItemId} ended with exit code {ExitCode}",
                context.AttemptId,
                context.WorkItemId,
                process.ExitCode);

            var stderrTail = Kept(warned);
            var trace = AttemptTrace.Of(Volatile.Read(ref finalMessage), Kept(said), stderrTail, redactor, host?.ReadsFinalMessage ?? false);
            if (context.Kill.IsCancellationRequested)
            {
                return new CommandOutcome.Killed(launch, trace);
            }

            // The host reads its own end: an exit that says it cannot run here becomes its sentence, and what it said
            // stays the trace of an ordinary exit only.
            return new CommandOutcome.Exited(process.ExitCode, trace, launch, host?.Unavailable(process.ExitCode, stderrTail));

            // The last line that says it wins: an agent may speak many times, and what it said last is what it ended with.
            void Heard(string line)
            {
                if (host?.FinalMessage(line) is { } message)
                {
                    Volatile.Write(ref finalMessage, message);
                }
            }
        }
    }

    /// <summary>
    /// Waits for the two tasks holding the child's pipes, for no longer than the kill grace, and says whether
    /// they finished. An abandoned pump is left to end on its own — its pipe closes when the last writer does —
    /// and its failure is observed there rather than thrown here, where the attempt is already over.
    /// </summary>
    private static async Task<bool> SettleAsync(Task<bool> transcript, Task<bool> diagnostics, int killGraceMs)
    {
        var both = Task.WhenAll(transcript, diagnostics);
        if (await Task.WhenAny(both, Task.Delay(killGraceMs)).ConfigureAwait(false) == both)
        {
            await both.ConfigureAwait(false);
            return true;
        }

        Observe(transcript);
        Observe(diagnostics);
        Observe(both);
        return false;
    }

    /// <summary>What a pump kept of its stream's end; the pump may still be adding to it where its pipe was abandoned.</summary>
    private static string Kept(StringBuilder tail)
    {
        lock (tail)
        {
            return tail.ToString();
        }
    }

    private static void Observe(Task abandoned) =>
        _ = abandoned.ContinueWith(
            static finished => _ = finished.Exception,
            CancellationToken.None,
            TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default);

    /// <summary>
    /// One JSON object, then end of file. Closing stdin is part of the contract: a host reads until the stream
    /// ends rather than guessing where the envelope stops. A host that reads a stream of lines is given the document as
    /// the content of one, by its own framing.
    /// </summary>
    private async Task WriteEnvelopeAsync(Process process, CommandContext context, MemoryFileLocations memoryFiles, IAgentHost? host, LaunchEntry? entry)
    {
        var envelope = new LaunchEnvelope(
            LaunchEnvelope.CurrentVersion,
            context.AttemptId,
            context.AttemptNumber,
            context.WorkItemId,
            context.CampaignId,
            context.ContactId,
            context.Kind,
            context.Role,
            context.ExecutionProfile,
            context.ContextSnapshot,
            context.ResultFormat,
            context.Limits.TimeoutSeconds,
            context.Limits.HeartbeatSeconds,
            context.LockUntil,
            context.WorkDir,
            new RuntimeLocation(paths.DescriptorFile, ApiVersion.Current, ProgramResolver.CliCommandFor(context.CliCommand)),

            // A signpost, not a copy. The role is told where its own memory of this campaign is — and, by the
            // campaign's project, of the levels above it — so it never has to work the address out; what the notes
            // say it reads through the API, at the moment it wants them.
            context.Role is { Length: > 0 } role ? new RoleMemoryLocation(context.CampaignId, role, context.ProjectId) : null,
            memoryFiles,

            // What the wait before this run ended with, where there was one: read from the same object as everything
            // else here, so a host that hands the role its envelope hands it the resumption too.
            context.Resumption,

            // The entry the item carries, with its file's text whole as the copy in the work directory holds it: the same
            // words for every host, inside the one document it is already handed, and no change to its command line.
            entry,

            // What the item's earlier runs created, as the claim read it: a run that follows one cut short learns of it from
            // the same object, on every host.
            context.EarlierWork);

        try
        {
            // The host decides how the one document is carried on its standard input, once, and what it returns is what
            // is written: no other source of bytes reaches the stream.
            var json = JsonSerializer.Serialize(envelope, JasonJson.Options);
            await process.StandardInput.WriteAsync(host?.FrameStdin(json) ?? json).ConfigureAwait(false);
            process.StandardInput.Close();
        }
        catch (IOException)
        {
            // The child exited before reading its envelope. That is its own answer, delivered as an exit code.
        }
        catch (ObjectDisposedException)
        {
            // Same story, seen from the other side of an already-closed pipe.
        }
    }

    private static void TryKill(Process process)
    {
        try
        {
            process.Kill(entireProcessTree: true);
        }
        catch (InvalidOperationException)
        {
            // Already gone between the signal and the kill; there is nothing left to end.
        }
        catch (Win32Exception)
        {
            // The operating system refused the kill — the process is exiting, or no longer ours to end.
        }
        catch (NotSupportedException)
        {
            // Killing a whole tree is not available here; the attempt will end on its lease instead.
        }
        catch (AggregateException)
        {
            // Part of the tree could not be ended. The process itself is the one that matters and is handled above.
        }
    }
}
