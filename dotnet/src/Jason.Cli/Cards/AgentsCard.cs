using System.Globalization;
using System.Text.Json.Nodes;
using Jason.Contracts.Api;

namespace Jason.Cli.Cards;

/// <summary>
/// The Agents card, <c>show_agents</c>: every agent not archived, counted by status, with a row for each of the first
/// <see cref="Rows"/> in the card's order. Four reads, side by side, each an operation a verb has: <c>campaign.list</c>
/// (one page of <see cref="CardFacts.ListLimit"/>, archived left out by the list itself), <c>project.list</c> for the
/// projects' names, <c>campaign.summary</c> over every agent not archived for the people and those waiting on the person,
/// and <c>campaign.activity</c> over the Agent report's own window, the last <see cref="AgentCard.Days"/> days, for
/// Contacted and Replied. A read that failed leaves its numbers null; the page draws a dash there.
/// </summary>
/// <remarks>
/// Bounds: at most <see cref="Rows"/> rows, ordered by the people waiting on the person, most first; then by the people
/// contacted in the window, most first; then by the latest <c>updated_at</c>; ties by id. The counts of the header and of
/// every status are over every agent the list gave, not the rows carried; beyond the list's one page they are over its
/// first <see cref="CardFacts.ListLimit"/> agents, and <c>agents_more</c> says so (the page says "1000+"). With a status,
/// the rows are that status's first <see cref="Rows"/>, and the counts are still over every agent.
/// </remarks>
internal static class AgentsCard
{
    /// <summary>How many agents the card lists as rows.</summary>
    public const int Rows = 50;

    /// <summary>The statuses a person may ask the card for: archived agents are not on it (ruling 6).</summary>
    public static readonly string[] Statuses = ["draft", "active", "paused"];

    /// <summary>The picture's order of the filters after All; any other status the runtime has follows in the runtime's order.</summary>
    private static readonly string[] FilterOrder = ["active", "paused", "draft"];

    private static readonly string[] RuntimeOrder = [.. Enum.GetNames<CampaignStatus>().Select(name => name.ToLowerInvariant())];

    private const string Archived = "archived";

    public static async Task<CardAnswer> BuildAsync(CardReads reads, string? status, DateTimeOffset now, TimeZoneInfo zone, CancellationToken cancellationToken)
    {
        var zoneName = CardReads.ZoneName(zone);

        // A zone with no IANA name is asked for in UTC, so its window is cut in UTC too, as the Agent report cuts it.
        if (zoneName == "UTC")
        {
            zone = TimeZoneInfo.Utc;
        }

        var since = CardReads.MidnightBefore(now, zone, AgentCard.Days - 1);

        var list = reads.ReadAsync(Operations.CampaignList, RequestBody.Empty().Set("limit", CardFacts.ListLimit), cancellationToken);
        var projects = reads.ReadAsync(Operations.ProjectList, RequestBody.Empty().Set("limit", CardFacts.ListLimit), cancellationToken);
        var summary = reads.ReadAsync(Operations.CampaignSummary, RequestBody.Empty().Set("exclude_archived_contacts", true), cancellationToken);
        var activity = reads.ReadAsync(
            Operations.CampaignActivity,
            RequestBody.Empty().Set("since", CardReads.Moment(since)).Set("until", CardReads.Moment(now)).Set("exclude_archived_contacts", true),
            cancellationToken);
        await Task.WhenAll(list, projects, summary, activity).ConfigureAwait(false);

        var listed = await list.ConfigureAwait(false);
        var people = await summary.ConfigureAwait(false);
        var touched = await activity.ConfigureAwait(false);

        var names = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var project in CardFacts.Items(await projects.ConfigureAwait(false)).OfType<JsonObject>())
        {
            if (CardFacts.Text(project["id"]) is { } id && CardFacts.Text(project["name"]) is { } name)
            {
                names[id] = name;
            }
        }

        var standing = ById(people);
        var window = ById(touched);
        var agents = CardFacts.Items(listed).OfType<JsonObject>()
            .Select(campaign => Agent.Of(campaign, names, standing, window))
            .Where(agent => agent is not null && agent.Status != Archived)
            .Select(agent => agent!)
            .ToList();

        var ordered = agents
            .OrderByDescending(agent => agent.Waiting ?? 0)
            .ThenByDescending(agent => agent.Contacted ?? 0)
            .ThenByDescending(agent => agent.Updated ?? DateTimeOffset.MinValue)
            .ThenBy(agent => agent.Id, StringComparer.Ordinal)
            .Where(agent => status is null || agent.Status == status)
            .Take(Rows)
            .ToList();

        var read = listed.Body is not null;
        var more = CardFacts.More(listed);
        var counts = read ? StatusCounts(agents) : [];
        var waiting = CardFacts.Int(people.Body?["total"]?["waiting"]);
        var contacted = CardFacts.Int(touched.Body?["total"]?["contacted"]);
        var replied = CardFacts.Int(touched.Body?["total"]?["replied"]);

        return CardAnswer.Of(new JsonObject
        {
            ["card"] = "agents",
            ["summary"] = Summary(read ? agents.Count : null, more, counts, waiting, contacted, replied, status),
            ["as_of"] = CardReads.Moment(now),
            ["zone"] = zoneName,
            ["window"] = new JsonObject { ["since"] = CardReads.Moment(since), ["until"] = CardReads.Moment(now), ["days"] = AgentCard.Days },
            ["status"] = status,
            ["agents"] = read ? agents.Count : null,
            ["agents_more"] = more,
            ["waiting"] = waiting,
            ["contacted"] = contacted,
            ["replied"] = replied,
            ["statuses"] = new JsonArray(counts.Select(pair => (JsonNode)new JsonObject { ["status"] = pair.Status, ["agents"] = pair.Agents }).ToArray()),
            ["rows"] = new JsonArray(ordered.Select(agent => (JsonNode)agent.Row()).ToArray()),
        });
    }

    /// <summary>A read's rows by their campaign id; null where the read failed, so every number of it is unknown.</summary>
    private static Dictionary<string, JsonObject>? ById(CardRead read)
    {
        if (read.Body?["campaigns"] is not JsonArray rows)
        {
            return null;
        }

        var byId = new Dictionary<string, JsonObject>(StringComparer.Ordinal);
        foreach (var row in rows.OfType<JsonObject>())
        {
            if (CardFacts.Text(row["campaign_id"]) is { } id)
            {
                byId[id] = row;
            }
        }

        return byId;
    }

    /// <summary>The count of agents of each status an agent has, All's being the header's: the picture's order, then the runtime's, then any other by name.</summary>
    private static List<(string Status, int Agents)> StatusCounts(List<Agent> agents)
    {
        var counted = agents.GroupBy(agent => agent.Status, StringComparer.Ordinal).ToDictionary(group => group.Key, group => group.Count(), StringComparer.Ordinal);
        var order = FilterOrder
            .Concat(RuntimeOrder.Where(each => !FilterOrder.Contains(each, StringComparer.Ordinal) && each != Archived))
            .Concat(counted.Keys.Where(each => !RuntimeOrder.Contains(each, StringComparer.Ordinal)).Order(StringComparer.Ordinal));
        return [.. order.Where(counted.ContainsKey).Select(each => (each, counted[each]))];
    }

    /// <summary>
    /// The model's sentence: counts only, never a name, which is free text: "3 agents: 1 active, 1 paused, 1 draft; 4 people
    /// waiting on you. In the last 30 days 16 contacted and 4 replied."
    /// </summary>
    private static string Summary(int? agents, bool more, List<(string Status, int Agents)> counts, int? waiting, int? contacted, int? replied, string? status)
    {
        if (agents is not { } all)
        {
            return "The agents could not be read. `jason status` checks the installation.";
        }

        if (all == 0 && !more)
        {
            return "No agents yet.";
        }

        var said = new List<string>();
        var head = string.Create(CultureInfo.InvariantCulture, $"{all}{(more ? "+" : string.Empty)} {(all == 1 && !more ? "agent" : "agents")}: ")
            + string.Join(", ", counts.Select(pair => string.Create(CultureInfo.InvariantCulture, $"{pair.Agents} {pair.Status}")));
        said.Add(waiting is { } w
            ? head + string.Create(CultureInfo.InvariantCulture, $"; {CardFacts.Count(w, "person", "people")} waiting on you.")
            : head + ".");

        if (contacted is { } c && replied is { } r)
        {
            said.Add(string.Create(CultureInfo.InvariantCulture, $"In the last {AgentCard.Days} days {c} contacted and {r} replied."));
        }

        if (status is not null)
        {
            said.Add($"The card lists the {status} ones.");
        }

        return string.Join(' ', said);
    }

    /// <summary>One agent as the card lists it: the list's row, with its project's name and the two reads' numbers, null where a read failed.</summary>
    private sealed record Agent(string Id, string? Name, string Status, string? ProjectId, string? Project, DateTimeOffset? Updated, int? People, int? Waiting, int? Contacted, int? Replied)
    {
        public static Agent? Of(JsonObject campaign, Dictionary<string, string> names, Dictionary<string, JsonObject>? standing, Dictionary<string, JsonObject>? window)
        {
            if (CardFacts.Text(campaign["id"]) is not { } id || CardFacts.Text(campaign["status"]) is not { } status)
            {
                return null;
            }

            var projectId = CardFacts.Text(campaign["project_id"]);
            var project = projectId is not null && names.TryGetValue(projectId, out var name) ? name : CardFacts.Text(campaign["project_slug"]);
            var updated = DateTimeOffset.TryParse(CardFacts.Text(campaign["updated_at"]), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var at) ? at : (DateTimeOffset?)null;

            // A read that succeeded and holds no row of this agent counted nothing of it; one that failed knows nothing.
            int? Of(Dictionary<string, JsonObject>? read, string key) =>
                read is null ? null : read.TryGetValue(id, out var row) ? CardFacts.Int(row[key]) : 0;

            return new Agent(
                id,
                CardFacts.Text(campaign["name"]),
                status,
                projectId,
                project,
                updated,
                Of(standing, "people"),
                Of(standing, "waiting"),
                Of(window, "contacted"),
                Of(window, "replied"));
        }

        public JsonObject Row() => new()
        {
            ["id"] = Id,
            ["name"] = Name,
            ["project"] = ProjectId is null && Project is null ? null : new JsonObject { ["id"] = ProjectId, ["name"] = Project },
            ["status"] = Status,
            ["people"] = People,
            ["waiting"] = Waiting,
            ["contacted"] = Contacted,
            ["replied"] = Replied,
        };
    }
}
