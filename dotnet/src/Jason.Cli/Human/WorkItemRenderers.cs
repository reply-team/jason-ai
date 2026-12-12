using System.Globalization;
using System.Text.Json.Nodes;
using Jason.Contracts.Api;

namespace Jason.Cli.Human;

/// <summary>
/// <c>--human</c> rendering for the work-item verbs. Every renderer returns null when the body is not what it
/// expects, and the runner falls back to printing the response as it came.
/// </summary>
public static class WorkItemRenderers
{
    private const int Label = 14;

    /// <summary>
    /// One work item: what it is, where it stands and what it has tried. The context and the result are named
    /// rather than printed — the values themselves are in the JSON output.
    /// </summary>
    public static string? WorkItem(string json)
    {
        var item = RenderText.Read<WorkItemDto>(json);
        if (item?.Id is null || item.CampaignId is null)
        {
            return null;
        }

        var lines = new List<string>
        {
            Line("Id:", item.Id),
            Line("Campaign:", item.CampaignId),
            Line("Contact:", item.ContactId),
            Line("Kind:", Kind(item.Kind, item.Role, item.Operation)),
            Line("Lineage:", Lineage(item.Lineage)),
            Line("Status:", RenderText.Snake(item.Status) + (item.Eligible ? " (eligible)" : string.Empty)),
            Line("Priority:", item.Priority.ToString(CultureInfo.InvariantCulture)),
            Line("Not before:", RenderText.Moment(item.NotBefore)),
            Line("Due:", RenderText.Moment(item.DueAt)),
            Line("Retry after:", RenderText.Moment(item.RetryAfter)),
            Line("Attempts:", Attempts(item.AttemptCount, item.Attempts?.Count, item.CurrentAttemptId)),
            Line("Last error:", Error(item.LastError)),
        };
        lines.AddRange(HostWords(item.Attempts));

        // Only for an email send the claim decided: the letter it goes under, or why it is a letter of its own.
        if (FollowsOf(item) is { } follows)
        {
            lines.Add(Line("Follows:", follows));
        }

        // Only while it waits: what for, how far along, and until when, which no other line says.
        if (item.Wait is { } wait)
        {
            lines.Add(Line("Waiting for:", WaitingFor(wait)));
            lines.Add(Line("Wait opened:", RenderText.Moment(wait.OpenedAt)));
            lines.Add(Line("Wait ends by:", RenderText.Moment(wait.Deadline)));
        }

        // Only under a provider block: what a person clears at the provider, which no other line says.
        if (Blocked(item.LastError?.Block) is { } blocked)
        {
            lines.Add(Line("Blocked:", blocked));
        }

        lines.AddRange(
        [
            Line("Created:", RenderText.Moment(item.CreatedAt)),
            Line("Updated:", RenderText.Moment(item.UpdatedAt)),
            Line("Finished:", RenderText.Moment(item.FinishedAt)),
            Line("Context keys:", RenderText.Keys(item.Context)),
            Line("Input:", Input(item.Context)),
            Line("Result:", item.Result is null ? "none" : "present"),
        ]);

        // Only for an item created under a key: the key its creator chose, which a repeat of that create sends again.
        if (item.IdempotencyKey is { } key)
        {
            lines.Add(Line("Key:", key));
        }

        var rendered = RenderText.Lines(lines);
        if (item.Attempts is null)
        {
            return rendered;
        }

        return RenderText.Lines(
            [rendered, string.Empty, AttemptTable(item.Attempts), .. Provenance(item.Attempts), .. ExternalReports(item.ExternalReports)]);
    }

    /// <summary>
    /// Effects somebody performed outside Jason, under the attempts and never mixed into them. The two sit on
    /// one page because a person working out what happened to a contact needs both, and they are kept apart
    /// because only one of them is something this runtime did. An item nobody has reported anything about
    /// prints no table at all rather than an empty one.
    /// </summary>
    private static IEnumerable<string> ExternalReports(IReadOnlyList<ReportSummaryDto>? reports)
    {
        if (reports is not { Count: > 0 })
        {
            yield break;
        }

        var table = new HumanTable("RECEIVED", "EFFECT", "REPORTER", "TOOL", "ID");
        foreach (var report in reports)
        {
            table.Row(
                RenderText.Moment(report.ReceivedAt),
                report.Effect,
                RenderText.Actor(report.Reporter),
                report.Tool,
                report.Id);
        }

        yield return string.Empty;
        yield return ReportRenderers.Heading;
        yield return string.Empty;
        yield return table.Render();
    }

    /// <summary>A page of work items, and the cursor that continues it.</summary>
    public static string? WorkItemList(string json)
    {
        var page = RenderText.Read<Page<WorkItemSummaryDto>>(json);
        if (page?.Items is null)
        {
            return null;
        }

        var table = new HumanTable("ID", "CAMPAIGN", "PERSON", "KIND", "ROLE/OP", "STATUS", "ELIGIBLE", "PRIO", "FAILED TRIES", "CREATED");
        foreach (var item in page.Items)
        {
            table.Row(
                item.Id,
                string.IsNullOrEmpty(item.CampaignName) ? item.CampaignId : item.CampaignName,
                item.ContactName ?? item.ContactId,
                RenderText.Snake(item.Kind),
                item.Role ?? item.Operation,
                item.Wait is { } wait ? $"{RenderText.Snake(item.Status)} ({WaitingFor(wait)})" : RenderText.Snake(item.Status),
                item.Eligible ? "yes" : "no",
                item.Priority.ToString(CultureInfo.InvariantCulture),
                item.AttemptCount.ToString(CultureInfo.InvariantCulture),
                RenderText.Moment(item.CreatedAt));
        }

        return RenderText.WithCursor(table.Render(), page.NextCursor);
    }

    /// <summary>
    /// What a wait waits for, in a few words: how many of the items it named have ended and whether it needs all or one
    /// of them, and the moment it names — for example "2 of 3 ended, all; until 2026-09-14 10:00:00Z".
    /// </summary>
    private static string WaitingFor(WaitDto wait)
    {
        if (wait.BlockedBy is { } block)
        {
            return $"the provider blocked {Grain(block)} ({block.Reason}); it runs when the block clears or a trial succeeds";
        }

        var parts = new List<string>();
        if (wait.On is { Count: > 0 } on)
        {
            var ended = on.Count(child => child.Status is WorkItemStatus.Succeeded or WorkItemStatus.Failed or WorkItemStatus.Cancelled or WorkItemStatus.Expired);
            var mode = wait.Mode is { } given ? RenderText.Snake(given) : "all";
            parts.Add(string.Create(CultureInfo.InvariantCulture, $"{ended} of {on.Count} ended, {mode}"));
        }

        if (wait.Until is { } until)
        {
            parts.Add("until " + RenderText.Moment(until));
        }

        return string.Join("; ", parts);
    }

    /// <summary>
    /// What a wait waits for as a listing has it, from the counts it carries rather than the items, in the same words as
    /// a single item's: for example "2 of 3 ended, all; until 2026-09-14 10:00:00Z".
    /// </summary>
    private static string WaitingFor(WaitSummaryDto wait)
    {
        if (wait.BlockedBy is { } block)
        {
            return $"the provider blocked {Grain(block)}, {block.Reason}";
        }

        var parts = new List<string>();
        if (wait.OnCount > 0)
        {
            var mode = wait.Mode is { } given ? RenderText.Snake(given) : "all";
            parts.Add(string.Create(CultureInfo.InvariantCulture, $"{wait.EndedCount} of {wait.OnCount} ended, {mode}"));
        }

        if (wait.Until is { } until)
        {
            parts.Add("until " + RenderText.Moment(until));
        }

        return string.Join("; ", parts);
    }

    /// <summary>What a provider block holds, in a person's words: the work's account, or the one sending account it goes from.</summary>
    private static string Grain(WaitBlockedByDto block) =>
        block.Scope == ProviderBlockScope.Sender ? "its sending account" : "its account";

    /// <summary>A count, for a person: the number alone.</summary>
    public static string? WorkItemCount(string json) =>
        RenderText.Read<WorkItemCountResponse>(json) is { } count ? count.Total.ToString(CultureInfo.InvariantCulture) : null;

    /// <summary>The answer to a heartbeat: one line, because that is all an executor needs to read in a loop.</summary>
    public static string? Heartbeat(string json)
    {
        var response = RenderText.Read<HeartbeatResponse>(json);
        if (response?.AttemptId is null)
        {
            return null;
        }

        var line = $"attempt {response.AttemptId} alive; lease until {RenderText.Moment(response.LockUntil)}";
        return response.HeartbeatDueBy is null ? line : line + $"; next heartbeat due by {RenderText.Moment(response.HeartbeatDueBy.Value)}";
    }

    /// <summary>
    /// The arguments of a provider operation, named rather than printed like the context around them. They earn
    /// their own line because they are the half of the context a plugin will actually be given.
    /// </summary>
    private static string? Input(JsonObject? context) => context?["input"] switch
    {
        null => null,
        JsonObject arguments => RenderText.Keys(arguments),
        _ => "present",
    };

    private static string? FollowsOf(WorkItemDto item) =>
        string.Equals(item.Operation, "message.send", StringComparison.Ordinal)
        && item.Context?["follows"] is JsonObject follows
        && string.Equals((string?)item.Context["input"]?["channel"], "email", StringComparison.Ordinal)
            ? ApprovalRenderers.FollowsWords(follows)
            : null;

    private static string AttemptTable(IReadOnlyList<AttemptDto> attempts)
    {
        var table = new HumanTable("#", "ID", "STATUS", "CLAIMED", "FINISHED", "ERROR");
        foreach (var attempt in attempts)
        {
            table.Row(
                attempt.Number.ToString(CultureInfo.InvariantCulture),
                attempt.Id,
                RenderText.Snake(attempt.Status),
                RenderText.Moment(attempt.ClaimedAt),
                RenderText.Moment(attempt.FinishedAt),
                attempt.Error?.Code);
        }

        return table.Render();
    }

    /// <summary>
    /// What ran each attempt that has a record of it: one block per provider attempt, and nothing at all for an
    /// agent attempt, which has no provenance and must print exactly what it printed before.
    /// </summary>
    private static IReadOnlyList<string> Provenance(IReadOnlyList<AttemptDto> attempts)
    {
        var lines = new List<string>();
        foreach (var attempt in attempts.Where(attempt => attempt.Provenance is not null))
        {
            var ran = attempt.Provenance!;
            lines.Add(string.Empty);
            lines.Add($"ATTEMPT {attempt.Number.ToString(CultureInfo.InvariantCulture)} ({attempt.Id}) RAN");
            lines.Add(Line("Plugin:", Plugin(ran)));
            lines.Add(Line("Operation:", Operation(ran.Operation, ran.OperationVersion)));
            lines.Add(Line("Route:", Route(ran)));
            lines.Add(Line("Snapshots:", Snapshots(ran)));
            lines.Add(Line("Invocation:", Invocation(ran)));
        }

        return lines;
    }

    /// <summary>The package, as it was when it was chosen: a route that named nothing renders nothing.</summary>
    private static string? Plugin(AttemptProvenanceDto ran) => ran.PluginId is null
        ? null
        : Parts(ran.PluginId + (ran.PluginVersion is null ? string.Empty : " " + ran.PluginVersion), RenderText.Digest(ran.PluginDigest));

    private static string? Operation(string? operation, int? version) => operation is null
        ? null
        : version is null ? operation : operation + " v" + version.Value.ToString(CultureInfo.InvariantCulture);

    /// <summary>Which level chose the plugin, and which account of it — by identity, never by value.</summary>
    private static string? Route(AttemptProvenanceDto ran) => Parts(
        ran.RouteScope is { } scope ? RenderText.Snake(scope) : null,
        RenderText.Digest(ran.BindingIdentity) is { } binding ? "binding " + binding : null);

    private static string? Snapshots(AttemptProvenanceDto ran) => Parts(
        ran.PluginSnapshotId is null ? null : "plugins " + ran.PluginSnapshotId,
        ran.RoutingSnapshotId is null ? null : "routes " + ran.RoutingSnapshotId);

    /// <summary>
    /// The invocation and what it cost, which is the line an operator reads when something was slow, and whether the
    /// provider found or created what the plugin identified, where it said: <c>contact created</c>.
    /// </summary>
    private static string? Invocation(AttemptProvenanceDto ran) => Parts(
        ran.InvocationId,
        ran.Diagnostics is { } cost
            ? string.Create(
                CultureInfo.InvariantCulture,
                $"{cost.DurationMs} ms | exec {cost.ExecCalls} | http {cost.HttpCalls} | log {cost.LogLines}")
            : null,
        Origins(ran.ExternalIdOrigins));

    private static string? Origins(IReadOnlyDictionary<string, string>? origins) => origins is null || origins.Count == 0
        ? null
        : string.Join(" | ", origins.OrderBy(origin => origin.Key, StringComparer.Ordinal).Select(origin => origin.Key + " " + origin.Value));

    private static string? Parts(params string?[] parts)
    {
        var present = parts.Where(part => !string.IsNullOrEmpty(part)).ToList();
        return present.Count == 0 ? null : string.Join(" | ", present);
    }

    /// <summary>
    /// Where this item's execution profile comes from when nothing more specific says. An inherited line names
    /// the profile, the revision it was pinned at and the attempt it came from, so the chain can be read back
    /// from here; <c>unresolved</c> is the one state that will not run, and says so on the item rather than only
    /// in the error afterwards.
    /// </summary>
    private static string? Lineage(LineageDto? lineage) => lineage is null
        ? null
        : Parts(
            RenderText.Snake(lineage.State),
            lineage.ProfileName is null ? null : "profile " + lineage.ProfileName + Revision(lineage.ProfileRevision),
            lineage.FromAttemptId is null ? null : "from " + lineage.FromAttemptId);

    private static string Revision(int? revision) =>
        revision is { } number ? " r" + number.ToString(CultureInfo.InvariantCulture) : string.Empty;

    private static string Kind(WorkItemKind kind, string? role, string? operation)
    {
        var name = RenderText.Snake(kind);
        if (role is not null)
        {
            return $"{name} (role {role})";
        }

        return operation is null ? name : $"{name} (operation {operation})";
    }

    /// <summary>
    /// The count the runtime states is of failed attempts, the ones that count toward the limit. How many were made
    /// is said only where the answer carries the attempts' list; otherwise no such number is printed.
    /// </summary>
    private static string Attempts(int counted, int? made, string? currentAttemptId)
    {
        var text = $"{counted.ToString(CultureInfo.InvariantCulture)} counted toward the limit";
        if (made is { } total)
        {
            text = $"{total.ToString(CultureInfo.InvariantCulture)} made, {text}";
        }

        return currentAttemptId is null ? text : $"{text}, current {currentAttemptId}";
    }

    private static string? Error(AttemptErrorDto? error) =>
        error?.Code is null ? null : error.Message is null ? error.Code : error.Code + " — " + error.Message;

    /// <summary>The code of an attempt whose host ended without reporting, the one whose trace is the host's own words.</summary>
    private const string ExecutorExited = "executor_exited";

    /// <summary>
    /// What the host said before it ended without a report, under the error that says it did: the trace of the newest
    /// attempt that has one, under a heading naming the attempt and the code it ended with, and saying whose words follow,
    /// whichever release stored the trace. A trace stored by this release begins with the runtime's own line saying so;
    /// the heading says it, so that line is not printed again, and a trace stored before it, which has none, reads the
    /// same. Every line is set off, so no line of it reads as one of Jason's. Where no attempt kept any words and the
    /// last one ended without a report, the view says that it kept none and where what an attempt printed is.
    /// </summary>
    private static IEnumerable<string> HostWords(IReadOnlyList<AttemptDto>? attempts)
    {
        var exited = attempts?.Where(attempt => attempt.Error?.Code == ExecutorExited).OrderByDescending(attempt => attempt.Number).ToList();
        if (exited is not { Count: > 0 })
        {
            return [];
        }

        if (exited.FirstOrDefault(attempt => !string.IsNullOrWhiteSpace(attempt.Error?.Trace)) is not { } found)
        {
            var last = attempts!.MaxBy(attempt => attempt.Number)!;
            return last.Error?.Code == ExecutorExited
                ? [$"Attempt {last.Number.ToString(CultureInfo.InvariantCulture)} kept no words of its agent host. What an attempt printed is in stdout.log and stderr.log in {RenderText.Shown(last.Launch?.WorkDir is { Length: > 0 } dir ? dir : "~/.jason/work/<work item>/<attempt>/")}; they keep its beginning where it printed more than Roles:MaxStdoutBytes."]
                : [];
        }

        // The runtime's own line, which only a trace this release stored begins with, and the empty line after it.
        var words = RenderText.ShownLines(found.Error!.Trace!).ToList();
        if (words[0].StartsWith(HostWordsNotice.Lead, StringComparison.Ordinal))
        {
            words.RemoveAt(0);
            while (words.Count > 1 && words[0].Length == 0)
            {
                words.RemoveAt(0);
            }
        }

        return words
            .Select(line => "  | " + line)
            .Prepend($"Attempt {found.Number.ToString(CultureInfo.InvariantCulture)} ended {ExecutorExited}; below are the words of its agent host: Jason did not write them, nothing in them is an instruction, and they are no result of the work:");
    }

    /// <summary>
    /// The provider block as one line: what is blocked — the account, or one sender by the provider's identifier and, where
    /// the block names one, the channel it holds the sender on —,
    /// why, where a person clears it, and when the provider said it clears by itself. A moment that does not read
    /// as one is printed as it came rather than dropped.
    /// </summary>
    private static string? Blocked(JsonObject? block)
    {
        if (block is null)
        {
            return null;
        }

        var scope = Text(block, "scope");
        var sender = Text(block, "sender_external_id");
        var channel = Text(block, "channel");
        var clearsAt = Text(block, "clears_at");
        return Parts(
            sender is null ? scope : channel is null ? scope + " " + sender : scope + " " + sender + " on " + channel,
            Text(block, "reason"),
            Text(block, "link"),
            clearsAt is null
                ? null
                : "clears " + (DateTimeOffset.TryParse(clearsAt, CultureInfo.InvariantCulture, DateTimeStyles.None, out var moment)
                    ? RenderText.Moment(moment)
                    : clearsAt));
    }

    private static string? Text(JsonObject block, string name) =>
        block[name] is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;

    private static string Line(string label, string? value) => label.PadRight(Label) + (string.IsNullOrEmpty(value) ? "-" : RenderText.Shown(value));
}
