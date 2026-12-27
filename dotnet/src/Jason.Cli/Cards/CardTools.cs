using System.Text.Json.Nodes;
using Jason.Contracts.Execution;

namespace Jason.Cli.Cards;

/// <summary>
/// What a card's builder gives: the card, or a sentence that says why there is none; and what rides in the result's
/// <c>_meta</c>, the channel the page reads and the model is not handed.
/// </summary>
internal sealed record CardAnswer(JsonObject? Card, string? Refusal)
{
    public JsonObject? Meta { get; init; }

    public static CardAnswer Of(JsonObject card) => new(card, null);

    public static CardAnswer Refused(string sentence) => new(null, sentence);
}

/// <summary>
/// The seven tools <c>jason mcp-server</c> offers, every one a read: each answer is ONE object, <c>structuredContent</c>,
/// that the model and the page read alike — the card's name, a summary sentence for the model, the moment it was read
/// and the card's facts — with the summary repeated as the text content for a host that reads only text. Each tool names
/// the page that draws it, <see cref="CardsPage.Uri"/>. Whether the client draws pages changes one thing alone: the
/// reports a page moves between, which <c>show_agents</c> and <c>show_agent</c> read and carry in <c>_meta</c> only for a
/// client that does (<see cref="DrawsPage"/>).
/// </summary>
internal sealed class CardTools(CliEnvironment env)
{
    /// <summary>
    /// Whether this server's client declared the MCP Apps extension at <c>initialize</c>, the last one it sent; false until
    /// one is sent. Where it is false, <c>show_agents</c> and <c>show_agent</c> neither read nor carry the rows' reports
    /// nor, for the latter, the Agents card it carries for the page: a client that draws no page would only put them into
    /// its transcript.
    /// </summary>
    public bool DrawsPage { get; set; }

    public const string Today = "show_today";

    public const string Agent = "show_agent";

    public const string Needs = "show_needs";

    public const string Start = "show_start";

    public const string Agents = "show_agents";

    public const string Plugins = "show_plugins";

    public const string Plugin = "show_plugin";

    /// <summary>The card strip's tool, as the model sees the one Claude Code's plugin registers: a card's own buttons, under it.</summary>
    public const string StripTool = "mcp__jason__card";

    /// <summary>
    /// How the strip a summary names is called: alone, since Claude Code's desktop app folds two or more tool calls in a run
    /// into one line, which hides the strip's buttons, so the strip is the turn's last call; and once for each card, since a
    /// strip draws the last card's buttons.
    /// </summary>
    internal const string Alone = " Call it alone, never in one batch with another tool call, and let it be the turn's last call: a further one hides its buttons. Only another card the person asked for comes next, with its own call of its strip, be it the same tool. End with a short line of text to the person.";

    /// <summary>
    /// What the summary of a card no other strip belongs to ends with, for a client that draws the page: the card strip. One
    /// summary names one strip: where another belongs to the card, that one draws the card strip's buttons in its own row,
    /// and that one alone is named.
    /// </summary>
    internal const string Strip = $" Right after this card, call {StripTool} so the person's own buttons for the card stand under it.{Alone}";

    /// <summary>What the summary of every Start card ends with: the one strip that draws the account buttons, Refresh, and Go where it stands.</summary>
    internal const string StartStrip = $" Right after this card, call mcp__jason__connect: under the card it draws the buttons to sign in to the provider or add an account, Refresh, and Go where the agent can be created or started.{Alone}";

    /// <summary>
    /// What every card's description ends with, read before a card is asked for. A strip stands open where no tool call follows
    /// it in the turn, so the ask's other work comes first and the card last; a card whose answer the work itself needs is
    /// shown when it is needed.
    /// </summary>
    private const string CardLast = " Do any other work the ask needs first, all of it: the card, its strip and your words to the person come last in the turn. Show it earlier only where the work itself needs the card. Call the card alone, then alone the one strip its answer names, never in one batch with another tool call: a call after the strip hides its buttons. End with a short line of text to the person. Show several cards one at a time, each with its strip, all of them last.";

    /// <summary>The Start card's next step before the card strip's, at every Start card: the person's sign-in and accounts, under it.</summary>
    private const string ConnectStrip = " Right after this card, call mcp__jason__connect so the person can sign in to the provider or add an account under it.";

    private static readonly string[] Names = [Today, Agent, Needs, Start, Agents, Plugins, Plugin];

    /// <summary>What a tool says with no runtime to read: what <c>jason status</c> says of a runtime that is not running, and its fix.</summary>
    public const string NotRunning =
        "Jason's runtime is not running, so there is nothing to show. `jason runtime start` starts it (opening Jason Desktop does too); `jason status` checks the installation.";

    /// <summary>What a tool says where the runtime's descriptor is there and closed to this account.</summary>
    public const string DescriptorDenied =
        "Jason's runtime cannot be asked: its descriptor is there, but this account may not read it. `jason status` checks the installation.";

    /// <summary>What a tool says where the runtime refused the descriptor's token.</summary>
    public const string TokenRefused =
        "Jason's runtime refused this installation's token, so there is nothing to show. `jason status` checks the installation.";

    public const string InertRefusal =
        "Jason's cards are not offered inside a run Jason launched or a chat turn of Jason Desktop.";

    public static bool Knows(string name) => Names.Contains(name, StringComparer.Ordinal);

    /// <summary>
    /// Inside a run Jason launched (<c>JASON_ATTEMPT_ID</c>), a confined call (<c>JASON_CONFINED</c>) or a chat turn of Jason
    /// Desktop (<c>JASON_CHAT_TURN</c>) the server offers nothing: a card is for a person's own session, and the session that
    /// started the server passed its whole environment on.
    /// </summary>
    public bool Inert => env.ChatTurn() || env.Confined() || Confinement.Confines(env.AttemptFromEnvironment());

    public JsonArray List()
    {
        if (Inert)
        {
            return [];
        }

        return
        [
            Tool(
                Today,
                "Today",
                "Show Jason's Today card: what waits for the person's decision (approvals and questions) and the last 14 days of outreach across every agent, by day: contacted, replied and the reply rate, interested, meetings booked and bounced; all but bounced with the last 24 hours against the 24 before. Call it when the person asks how things are going, what is new today, or for an overview. Right after it, call mcp__jason__card so the person can open what waits or refresh the card with one press under it. Read-only. After that call, end with a short line; the card shows the rest.",
                []),
            Tool(
                Agent,
                "Agent report",
                "Show the report card of one Jason agent (a campaign): its status, where its people stand now, the last 30 days of activity with Contacted and Replied by day, how its messages are decided, and what waits in it. Call it when the person asks how one agent or campaign is doing. Right after it, call mcp__jason__card so the person can review what waits in the agent or refresh the card with one press under it. Read-only. After that call, end with a short line; the card shows the rest.",
                new JsonObject { ["campaign_id"] = Property("The agent's campaign id, cmp_...") },
                "campaign_id"),
            Tool(
                Needs,
                "Needs you",
                "Show the Needs you card: the approvals and questions waiting for the person's decision, in every agent or in one, with one item opened whole: a letter with its sender, recipient, channel, the thread it follows, subject, body and the reviewers' doubts, or a question with its options; every other item is a row. Call it when the person asks what waits for them or wants to see an item. Right after it, only when its summary gives the items to decide, call mcp__jason__decide with exactly those, so the person decides, or refreshes the card, under it; never approve, reject or answer yourself. Otherwise call mcp__jason__card so the person can refresh the card with one press under it. Read-only.",
                new JsonObject
                {
                    ["campaign_id"] = Property("Only this agent's items: a campaign id, cmp_..."),
                    ["item_id"] = Property("The item to open whole: an approval apr_... or a question dec_...; the first waiting item when absent."),
                }),
            Tool(
                Start,
                "Start",
                "Show the Start card: which plugin each of the plan's channels sends through, the account it sends as, and whether it can send now; the accounts Jason reads for the draft agent on each channel with their states; the plan in the words you give; and the draft's status. Call it when the person is setting up or about to start an agent, with the plan's words; with no campaign_id it shows the plugin and the plan, and accounts are read once there is a draft agent. Right after it, call mcp__jason__connect so the person can sign in to the provider or add an account under the card, and press Go there, where the agent can be created or started, which sends their own go; call show_start again when they say they signed in or added an account. Read-only.",
                new JsonObject
                {
                    ["campaign_id"] = Property("The draft agent's campaign id, cmp_..., when there is one."),
                    ["who"] = Property("Who the agent writes to, in the plan's words."),
                    ["offer"] = Property("What we offer, in the plan's words."),
                    ["written_as"] = Property("Who the messages are written as."),
                    ["channels"] = Property("The channels it writes on, such as Email and LinkedIn."),
                }),
            Tool(
                Agents,
                "Agents",
                "Show the Agents card: every Jason agent (campaign) not archived, counted by status, with the people waiting on the person, and up to 50 rows, most people waiting first, each with its project, status, people, waiting, and Contacted and Replied in the last 30 days. Call it when the person asks which agents or campaigns there are, or for the list of them; with status, the rows are that status's. Right after it, call mcp__jason__agents so the person can start a new agent or refresh the list under the card. A status the card lists only part of has a button of its own there. The card is for the person to see: an id or a fact you need yourself you read with `jason campaign list`, and never ask the person for. Read-only. After that call, end with a short line; the card shows the rest.",
                new JsonObject
                {
                    ["status"] = new JsonObject
                    {
                        ["type"] = "string",
                        ["enum"] = new JsonArray(AgentsCard.Statuses.Select(each => (JsonNode)each).ToArray()),
                        ["description"] = "Only the agents of this status as rows: draft, active or paused; every agent when absent.",
                    },
                }),
            Tool(
                Plugins,
                "Plugins",
                "Show the Plugins card: every entry of the plugin store's catalog, with its state (ready, or coming soon: planned, not installable yet), kind and tags, Official where it is Jason's own, and which plugins are placed here. Call it when the person asks what Jason connects to or which plugins there are. It reads the catalog from Jason's own address and asks the runtime which plugins it has loaded; nothing the person said is sent. Right after it, call mcp__jason__card so the person can refresh the card with one press under it. Read-only: it installs nothing. After that call, end with a short line; the card shows the rest.",
                [],
                openWorld: true),
            Tool(
                Plugin,
                "Plugin",
                "Show the card of one plugin of the plugin store's catalog: its name and description, its state (ready, or coming soon: planned, not installable yet), kind and tags, Official where it is Jason's own, whether it is placed here with the version placed, and for a ready plugin of Jason's own the one command that installs it where it is not placed here, or the one that updates it where the catalog lists a newer version. Call it when you offer the person a plugin, with the id `jason plugin search` gave. Read-only: it installs nothing. Right after it, where its summary says to, call mcp__jason__plugin so the person can install the plugin with one press under the card, and otherwise mcp__jason__card, so they can open the Plugins card from there; the person's yes is asked in words, or is the sentence that press sends, as its summary says. After that call, end with a short line; the card shows the rest.",
                new JsonObject { ["plugin_id"] = Property("The plugin's id, as the catalog names it, such as reply.") },
                openWorld: true,
                "plugin_id"),
        ];
    }

    public async Task<JsonObject> CallAsync(string name, JsonObject arguments, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        if (Inert)
        {
            return Failure(InertRefusal);
        }

        var checkedArguments = Arguments(name, arguments);
        if (checkedArguments.Refusal is { } wrong)
        {
            return Failure(wrong);
        }

        if (name is Plugins or Plugin)
        {
            return await PluginCardAsync(name, checkedArguments.Values, cancellationToken).ConfigureAwait(false);
        }

        CardReads? opened;
        try
        {
            opened = CardReads.Open(env, out var denied);
            if (opened is null)
            {
                return Failure(denied ? DescriptorDenied : NotRunning);
            }
        }
        catch (Exception unusable) when (unusable is ArgumentException or UriFormatException or InvalidOperationException)
        {
            // A descriptor cut short or written by another version: no address to ask, so no runtime to show anything from.
            return Failure(NotRunning);
        }

        using var reads = opened;

        var clock = env.Clock ?? TimeProvider.System;
        var now = clock.GetUtcNow();
        var zone = clock.LocalTimeZone;
        CardAnswer answer;
        try
        {
            var given = checkedArguments.Values;
            answer = name switch
            {
                Today => await TodayCard.BuildAsync(reads, now, zone, cancellationToken).ConfigureAwait(false),
                Agent => await AgentCard.BuildAsync(reads, given["campaign_id"]!, now, zone, DrawsPage, cancellationToken).ConfigureAwait(false),
                Needs => await NeedsCard.BuildAsync(reads, given.GetValueOrDefault("campaign_id"), given.GetValueOrDefault("item_id"), now, cancellationToken).ConfigureAwait(false),
                Agents => await AgentsCard.ReadAsync(reads, given.GetValueOrDefault("status"), now, zone, reports: DrawsPage, cancellationToken).ConfigureAwait(false),
                _ => await StartCard.BuildAsync(reads, given, now, cancellationToken).ConfigureAwait(false),
            };
        }
        catch (RuntimeGoneException)
        {
            return Failure(NotRunning);
        }
        catch (TokenRefusedException)
        {
            return Failure(TokenRefused);
        }
        catch (Exception unforeseen) when (unforeseen is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            // One call ends, never the server: the host would lose every card for the rest of its session. Its type alone
            // is said, since a message may carry what a read held.
            await env.Error.WriteLineAsync($"mcp-server: {name} failed with {unforeseen.GetType().Name}.").ConfigureAwait(false);
            return Failure("Jason's facts for this card could not be read. Asking again may work; `jason status` checks the installation.");
        }

        return Result(name switch
        {
            // The Agents card names its strip itself, and so does a Needs you card with an item to decide.
            Agents => answer,
            Needs when NeedsCard.Decides(answer.Card) => answer,
            Start => WithStrip(answer, StartStrip),
            _ => WithStrip(answer, Strip),
        });
    }

    /// <summary>The card with its summary followed by the words given, which name its strip, for a client that draws the page; any other answer as it is.</summary>
    private CardAnswer WithStrip(CardAnswer answer, string words)
    {
        if (DrawsPage && answer.Card is { } card)
        {
            card["summary"] = card["summary"]!.GetValue<string>() + words;
        }

        return answer;
    }

    /// <summary>
    /// The two cards of the catalog: the catalog is read whether a runtime runs or not, and the runtime, where there is one,
    /// is asked only which plugins are placed here; without it that alone is unknown, and the card says so.
    /// </summary>
    private async Task<JsonObject> PluginCardAsync(string name, Dictionary<string, string?> given, CancellationToken cancellationToken)
    {
        CardReads? reads = null;
        string? unread = null;
        try
        {
            reads = CardReads.Open(env, out var denied);
            if (reads is null)
            {
                unread = denied ? PluginsCard.PlacedDenied : PluginsCard.PlacedNotRunning;
            }
        }
        catch (Exception unusable) when (unusable is ArgumentException or UriFormatException or InvalidOperationException)
        {
            unread = PluginsCard.PlacedNotRunning;
        }

        using var opened = reads;
        var now = (env.Clock ?? TimeProvider.System).GetUtcNow();
        CardAnswer answer;
        try
        {
            answer = name == Plugins
                ? await PluginsCard.ListAsync(env, reads, unread, now, cancellationToken).ConfigureAwait(false)
                : await PluginsCard.OneAsync(env, reads, unread, given["plugin_id"]!, now, DrawsPage, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception unforeseen) when (unforeseen is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            await env.Error.WriteLineAsync($"mcp-server: {name} failed with {unforeseen.GetType().Name}.").ConfigureAwait(false);
            return Failure("Jason's facts for this card could not be read. Asking again may work; `jason status` checks the installation.");
        }

        return Result(PluginsCard.OffersInstall(answer.Card) ? answer : WithStrip(answer, Strip));
    }

    private static JsonObject Result(CardAnswer answer)
    {
        if (answer.Refusal is { } refusal)
        {
            return Failure(refusal);
        }

        var card = answer.Card!;
        var result = new JsonObject
        {
            ["content"] = new JsonArray(new JsonObject { ["type"] = "text", ["text"] = card["summary"]!.DeepClone() }),
            ["structuredContent"] = card,
            ["isError"] = false,
        };
        if (answer.Meta is { } meta)
        {
            result["_meta"] = meta;
        }

        return result;
    }

    /// <summary>Whether every argument given is one the tool's schema lists.</summary>
    public static bool TakesAll(string name, JsonObject arguments)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        var takes = Takes(name);
        return arguments.All(pair => takes.Contains(pair.Key, StringComparer.Ordinal));
    }

    private static string[] Takes(string name) => name switch
    {
        Agent => ["campaign_id"],
        Needs => ["campaign_id", "item_id"],
        Start => ["campaign_id", "who", "offer", "written_as", "channels"],
        Agents => ["status"],
        Plugin => ["plugin_id"],
        _ => [],
    };

    /// <summary>The tool's arguments as text, each one it takes; a missing required one or one that is not text refuses the call.</summary>
    private static (Dictionary<string, string?> Values, string? Refusal) Arguments(string name, JsonObject arguments)
    {
        var takes = Takes(name);
        var values = new Dictionary<string, string?>(StringComparer.Ordinal);
        foreach (var key in takes)
        {
            var node = arguments[key];
            if (node is null)
            {
                continue;
            }

            if (McpServer.Text(node) is not { } text)
            {
                return (values, $"{key} is text.");
            }

            values[key] = string.IsNullOrWhiteSpace(text) ? null : text.Trim();
        }

        if (name == Agent && values.GetValueOrDefault("campaign_id") is null)
        {
            return (values, "show_agent needs campaign_id, the agent's campaign id (cmp_...); `jason campaign list` lists them.");
        }

        // A plugin's id is held to the shape of one, so what the model gave is never repeated in the server's voice.
        if (name == Plugin && !Jason.Contracts.Plugins.PluginIds.IsWellFormed(values.GetValueOrDefault("plugin_id")))
        {
            return (values, "show_plugin needs plugin_id, a plugin's id as the catalog names it: a lowercase letter, then lowercase letters, digits or dashes; `jason plugin search` lists them.");
        }

        // An id the model gives is held to the runtime's shape on arrival, and refused otherwise with a fixed sentence: what
        // it gave is never repeated in the server's voice.
        if (values.GetValueOrDefault("campaign_id") is { } campaign && !IsId(campaign, "cmp_"))
        {
            return (values, "campaign_id names an agent by its id: cmp_ and 26 letters and digits; `jason campaign list` lists them.");
        }

        if (values.GetValueOrDefault("item_id") is { } item && !IsId(item, "apr_") && !IsId(item, "dec_"))
        {
            return (values, "item_id names an approval (apr_ and 26 letters and digits) or a question (dec_ and 26 letters and digits).");
        }

        // A status is one of three closed words, as the runtime writes them; archived agents are not on the card.
        if (values.GetValueOrDefault("status") is { } status && !AgentsCard.Statuses.Contains(status, StringComparer.Ordinal))
        {
            return (values, "status is one of draft, active or paused; without it the card lists every agent.");
        }

        return (values, null);
    }

    /// <summary>Whether a value is an id of the runtime's shape: its prefix and a ULID, 26 characters of Crockford's base 32 in capitals.</summary>
    internal static bool IsId(string value, string prefix) =>
        value.Length == prefix.Length + 26
        && value.StartsWith(prefix, StringComparison.Ordinal)
        && value.AsSpan(prefix.Length).IndexOfAnyExcept("0123456789ABCDEFGHJKMNPQRSTVWXYZ") < 0;

    private static JsonObject Failure(string sentence) => new()
    {
        ["content"] = new JsonArray(new JsonObject { ["type"] = "text", ["text"] = sentence }),
        ["isError"] = true,
    };

    private static JsonObject Property(string description) => new() { ["type"] = "string", ["description"] = description };

    private static JsonObject Tool(string name, string title, string description, JsonObject properties, params string[] required) =>
        Tool(name, title, description, properties, openWorld: false, required);

    /// <summary>A tool, with whether it reads beyond this machine: the catalog's two cards read the store's file on the web.</summary>
    private static JsonObject Tool(string name, string title, string description, JsonObject properties, bool openWorld, params string[] required)
    {
        var schema = new JsonObject
        {
            ["type"] = "object",
            ["properties"] = properties,
            ["additionalProperties"] = false,
        };
        if (required.Length > 0)
        {
            schema["required"] = new JsonArray(required.Select(each => (JsonNode)each).ToArray());
        }

        return new JsonObject
        {
            ["name"] = name,
            ["title"] = title,
            ["description"] = description + CardLast,
            ["inputSchema"] = schema,
            ["annotations"] = new JsonObject
            {
                ["title"] = title,
                ["readOnlyHint"] = true,
                ["destructiveHint"] = false,
                ["idempotentHint"] = true,
                ["openWorldHint"] = openWorld,
            },
            ["_meta"] = new JsonObject
            {
                ["ui"] = new JsonObject
                {
                    ["resourceUri"] = CardsPage.Uri,
                    ["visibility"] = new JsonArray("model", "app"),
                },
                // The flat key the MCP Apps specification still names for hosts that read it.
                ["ui/resourceUri"] = CardsPage.Uri,
            },
        };
    }
}
