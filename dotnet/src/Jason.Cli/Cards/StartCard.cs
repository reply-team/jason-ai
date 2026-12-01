using System.Globalization;
using System.Text.Json.Nodes;
using Jason.Contracts.Api;
using Jason.Contracts.Operations;
using Jason.Contracts.Plugins;

namespace Jason.Cli.Cards;

/// <summary>
/// The Start card, <c>show_start</c>: Jason's own facts about whether an agent can start, every one from an operation a
/// verb has. The plan in the model's words; which plugin each of the plan's channels sends through and whether it can
/// (<c>route.resolve</c> for a campaign, <c>route.list</c> without one, the plugin's name and state from
/// <c>plugin.list</c>, whose manifest names it), and for Reply the profile the route's binding names; the accounts
/// <c>sender.list</c> reads for the campaign, a page per channel, each channel's only where its sends go through the
/// plugin and binding <c>sender.list</c>'s own route names; and the draft's status. The provider's own program, whether it
/// is installed or signed in and its pending connections, is never read here and never named: that is the connect
/// strip's, under the card.
/// </summary>
internal static class StartCard
{
    /// <summary>The channels a send takes, in the order the card shows them.</summary>
    private static readonly string[] Channels = ["email", "linkedin"];

    private const string Sends = "message.send";

    /// <summary>The Reply package's id: a route to it names a Reply account, the profile its binding names.</summary>
    private const string ReplyPlugin = "reply";

    public static async Task<CardAnswer> BuildAsync(CardReads reads, IReadOnlyDictionary<string, string?> given, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var campaignId = given.GetValueOrDefault("campaign_id");
        var channels = ChannelsOf(given.GetValueOrDefault("channels"));
        var plan = new JsonObject();
        foreach (var key in new[] { "who", "offer", "written_as", "channels" })
        {
            plan[key] = given.GetValueOrDefault(key);
        }

        JsonObject? campaign = null;
        JsonObject? modes = null;
        if (campaignId is not null)
        {
            var read = await reads.ReadAsync(Operations.CampaignGet, RequestBody.Empty().Set("campaign_id", campaignId), cancellationToken).ConfigureAwait(false);
            if (read.Code == "campaign_not_found")
            {
                return CardAnswer.Refused("This agent is not in this installation; `jason campaign list` lists the agents.");
            }

            campaign = new JsonObject
            {
                ["id"] = CardFacts.Text(read.Body?["id"]),
                ["name"] = CardFacts.Text(read.Body?["name"]),
                ["status"] = CardFacts.Text(read.Body?["status"]),
                ["said"] = Said(read),
            };
            modes = AgentCard.Modes(read.Body?["send_modes_in_force"] as JsonObject);
        }

        // The reads side by side: the plugins once, and per channel where its sends go; with no agent, how messages go for
        // every agent. A read on request such as sender.list is waited for within its own time, as its verb waits.
        var plugins = reads.ReadAsync(Operations.PluginList, RequestBody.Empty(), cancellationToken);
        var routes = campaignId is null ? reads.ReadAsync(Operations.RouteList, RequestBody.Empty(), cancellationToken) : null;
        var system = campaignId is null ? reads.ReadAsync(Operations.SystemInfo, RequestBody.Empty(), cancellationToken) : null;
        var resolved = campaignId is null
            ? []
            : channels.Select(channel => reads.ReadAsync(
                Operations.RouteResolve,
                RequestBody.Empty().Set("campaign_id", campaignId).Set("operation", Sends).Set("channel", channel),
                cancellationToken)).ToArray();

        var pluginList = await plugins.ConfigureAwait(false);
        var routeList = routes is null ? null : await routes.ConfigureAwait(false);
        if (system is not null)
        {
            modes = AgentCard.Modes((await system.ConfigureAwait(false)).Body?["send_modes"] as JsonObject);
        }

        var sending = new JsonArray();
        for (var at = 0; at < channels.Count; at++)
        {
            sending.Add(routeList is not null
                ? GlobalSending(channels[at], routeList, pluginList)
                : CampaignSending(channels[at], await resolved[at].ConfigureAwait(false), pluginList));
        }

        // Where no route names a plugin for any of the plan's channels, no provider is connected for the agent yet: the
        // normal state before set-up, not a failure, so its accounts are not asked for at all. Otherwise one read of the
        // accounts for every channel at once: a channel the provider account lacks then comes back under its channels as
        // not_included, where naming that channel alone would be the failure feature_unavailable.
        JsonArray? accounts = null;
        string? unread = null;
        if (campaignId is not null)
        {
            var unrouted = sending.OfType<JsonObject>().Where(each => each["plugin"] is null).ToList();
            if (unrouted.Count == sending.Count && unrouted.All(each => CardFacts.Text(each["said"]?["code"]) == "no_route"))
            {
                unread = "no_provider";
            }
            else if (unrouted.Count == sending.Count)
            {
                // Where the sends go could not be read: a real failure, not the state before set-up. No account is asked
                // for, since nothing says which plugin would answer.
                unread = "route_unread";
            }
            else
            {
                // Whose accounts sender.list reads: its own route, resolved as the read is routed, with no channel. A list
                // whose route cannot be read is not read either, since nothing could say whose accounts it holds.
                var listing = await reads.ReadAsync(
                    Operations.RouteResolve,
                    RequestBody.Empty().Set("campaign_id", campaignId).Set("operation", Operations.SenderList),
                    cancellationToken).ConfigureAwait(false);
                var from = RouteOf(listing);
                var (pages, failed) = from is null ? ([], null) : await SendersAsync(reads, campaignId, cancellationToken).ConfigureAwait(false);
                var said = from is null ? Said(listing) ?? Said(CardRead.Failed) : failed is null ? null : Said(failed, Operations.SenderList);
                accounts = [];
                for (var at = 0; at < channels.Count; at++)
                {
                    accounts.Add(AccountsOf(channels[at], pages, said, SameRoute(from, RouteOf(await resolved[at].ConfigureAwait(false)))));
                }
            }
        }

        var ready = Ready(campaign, sending, accounts);
        return CardAnswer.Of(new JsonObject
        {
            ["card"] = "start",
            ["summary"] = Summary(campaign, sending, accounts, ready, modes),
            ["as_of"] = CardReads.Moment(now),
            ["campaign"] = campaign,
            ["plan"] = plan,
            ["channels"] = new JsonArray(channels.Select(channel => (JsonNode)channel).ToArray()),
            ["ready"] = ready,
            ["send_modes"] = modes,
            ["sending"] = sending,
            ["accounts"] = accounts,
            ["accounts_unread"] = unread,
        });
    }

    /// <summary>
    /// What is left before Go, as three facts from the reads above: a provider is connected (a usable plugin is routed for
    /// a channel of the plan, named as its manifest names it); an account can send (an active account on such a channel,
    /// read through the same plugin and binding as the channel's sends; null with no agent, whose accounts are not read);
    /// and the draft is on record.
    /// </summary>
    private static JsonObject Ready(JsonObject? campaign, JsonArray sending, JsonArray? accounts)
    {
        var usable = sending.OfType<JsonObject>().Where(each => each["plugin"] is JsonObject && Flag(each["usable"]) == true).ToList();
        var first = usable.FirstOrDefault()?["plugin"];
        var routed = usable.Select(each => CardFacts.Text(each["channel"])).ToHashSet(StringComparer.Ordinal);
        bool? account = campaign is null
            ? null
            : (accounts ?? []).OfType<JsonObject>().Any(each => routed.Contains(CardFacts.Text(each["channel"]))
                && Flag(each["same_account"]) == true
                && (each["items"] as JsonArray ?? []).Any(item => CardFacts.Text(item?["status"]) == "active"));
        return new JsonObject
        {
            ["provider"] = new JsonObject
            {
                ["connected"] = usable.Count > 0,
                ["id"] = first is null ? null : CardFacts.Text(first["id"]),
                ["name"] = first is null ? null : CardFacts.Text(first["name"]) ?? CardFacts.Text(first["id"]),
            },
            ["account"] = account,
            ["draft"] = campaign is not null,
        };
    }

    /// <summary>The channels the plan's words name, in the card's order; every channel a send takes when they name none.</summary>
    internal static IReadOnlyList<string> ChannelsOf(string? words)
    {
        if (words is null)
        {
            return Channels;
        }

        var named = Channels.Where(channel => words.Contains(channel, StringComparison.OrdinalIgnoreCase)
            || (channel == "email" && words.Contains("e-mail", StringComparison.OrdinalIgnoreCase))).ToList();
        return named.Count == 0 ? Channels : named;
    }

    /// <summary>
    /// The runtime's refusal as it gave it: its code, its words and whether to try again; null for a read that answered.
    /// Where the code is one the operation's own contract declares, its class is that contract's, read from the published
    /// document (the runtime holds a plugin's failure to that list); a code the contract does not declare has none here.
    /// </summary>
    private static JsonObject? Said(CardRead read, string? operation = null)
    {
        if (read.Body is not null)
        {
            return null;
        }

        var error = read.Error;
        var declared = operation is null || read.Code is null
            ? null
            : OperationCatalog.Find(operation)?.FailureCodes.FirstOrDefault(each => string.Equals(each.Code, read.Code, StringComparison.Ordinal));
        var said = new JsonObject { ["code"] = read.Code };
        // A read a plugin performs answers with the plugin's own words, which may quote its provider: those never ride. The
        // runtime's own operations keep their message.
        if (operation is null || !PluginReads.Contains(operation))
        {
            said["message"] = CardFacts.Text(error?["message"]);
        }

        said["retryable"] = error?["retryable"] is JsonValue retryable && retryable.TryGetValue<bool>(out var again) ? again : null;
        said["class"] = declared is null ? null : ClassWord(declared.Class);
        if (operation is not null && PluginReads.Contains(operation))
        {
            // In the plugin's words' place, what the class means, in the server's own.
            said["meaning"] = declared is null ? null : ClassMeaning(ClassWord(declared.Class));
        }

        return said;
    }

    /// <summary>The reads a plugin performs on request: their failure's words are the plugin's, not the runtime's.</summary>
    private static readonly HashSet<string> PluginReads = new(StringComparer.Ordinal) { Operations.SenderList };

    /// <summary>A failure class in the contract's own word.</summary>
    private static string ClassWord(FailureClass failure) => failure switch
    {
        FailureClass.Transient => "transient",
        FailureClass.Permanent => "permanent",
        FailureClass.Validation => "validation",
        FailureClass.Ambiguous => "ambiguous",
        _ => "blocked",
    };

    /// <summary>What a class means for a read asked again, as the plugin contract defines the five.</summary>
    internal static string ClassMeaning(string failure) => failure switch
    {
        "transient" => "asking again later may work",
        "permanent" => "asking again gives the same answer until what it names changes",
        "validation" => "the request itself was refused, and the same request is refused again",
        "ambiguous" => "no answer arrived, and a read changes nothing, so asking again simply reads again",
        _ => "the provider refuses it until a person clears what it names",
    };

    /// <summary>
    /// Pages of accounts the card reads at most, a hundred a page. Each page is a run of the provider's program within its
    /// own time budget, so the card reads three and says there are more where the provider still holds more.
    /// </summary>
    private const int SenderPages = 3;

    /// <summary>The person's own accounts on every channel, page after page while the provider says it holds more; the pages read, or the read that failed.</summary>
    private static async Task<(List<JsonObject> Pages, CardRead? Failed)> SendersAsync(CardReads reads, string campaignId, CancellationToken cancellationToken)
    {
        var pages = new List<JsonObject>();
        var offset = 0;
        for (var page = 0; page < SenderPages; page++)
        {
            var read = await reads.ReadAsync(
                Operations.SenderList,
                RequestBody.Empty().Set("campaign_id", campaignId).Set("owners", "own").Set("limit", 100).Set("offset", offset),
                cancellationToken).ConfigureAwait(false);
            if (read.Body is not JsonObject body)
            {
                return (pages, read);
            }

            pages.Add(body);
            var count = (body["items"] as JsonArray)?.Count ?? 0;
            if (count == 0 || Flag(body["has_more"]) != true)
            {
                break;
            }

            offset += count;
        }

        return (pages, null);
    }

    /// <summary>The plugin as the card names it: its id, the name its manifest gives, its state and its problems as <c>plugin.list</c> lists them.</summary>
    private static JsonObject Plugin(string id, CardRead plugins)
    {
        var listed = (plugins.Body?["plugins"] as JsonArray ?? []).OfType<JsonObject>().FirstOrDefault(each => CardFacts.Text(each["id"]) == id);
        return new JsonObject
        {
            ["id"] = id,
            ["name"] = CardFacts.Text(listed?["name"]),
            ["listed"] = listed is not null,
            ["status"] = CardFacts.Text(listed?["status"]),
            ["sends"] = (listed?["operations"] as JsonArray ?? []).Any(each => CardFacts.Text(each) == Sends),
            ["problems"] = Problems(listed?["problems"]),
        };
    }

    private static JsonArray Problems(JsonNode? problems) =>
        new((problems as JsonArray ?? []).OfType<JsonObject>()
            .Select(each => (JsonNode)new JsonObject { ["code"] = CardFacts.Text(each["code"]), ["message"] = CardFacts.Text(each["message"]) })
            .ToArray());

    private static JsonObject Unrouted(string channel, JsonObject? said) =>
        new() { ["channel"] = channel, ["plugin"] = null, ["usable"] = null, ["problems"] = new JsonArray(), ["said"] = said, ["reply_account"] = null };

    /// <summary>
    /// The Reply account a route to the Reply package sends as: the profile its binding names, or null for a binding that
    /// names none, whose sends follow the Reply CLI's current profile, which the card never reads. Null for any other plugin.
    /// </summary>
    private static JsonObject? ReplyAccount(string pluginId, JsonNode? binding) =>
        pluginId != ReplyPlugin
            ? null
            : new JsonObject { ["profile"] = binding is JsonObject named && CardFacts.Text(named["profile"]) is { Length: > 0 } profile ? profile : null };

    /// <summary>A resolved route by what tells two accounts apart, as the runtime tells them: the plugin's id and the binding's identity.</summary>
    private static (string PluginId, string? Identity)? RouteOf(CardRead resolved) =>
        resolved.Body is JsonObject route && CardFacts.Text(route["plugin_id"]) is { } pluginId
            ? (pluginId, CardFacts.Text(route["binding_identity"]))
            : null;

    /// <summary>Whether a channel's sends go through the route sender.list was read through; null where either is not known.</summary>
    private static bool? SameRoute((string PluginId, string? Identity)? listed, (string PluginId, string? Identity)? sends) =>
        listed is null || sends is null ? null : listed == sends;

    /// <summary>
    /// Where a campaign's sends on a channel go, as the claim reads it: the plugin and whether it can send now with each
    /// problem the claim would name; or, where no route sends them, the route's own words.
    /// </summary>
    private static JsonObject CampaignSending(string channel, CardRead resolved, CardRead plugins)
    {
        if (resolved.Body is not JsonObject route || CardFacts.Text(route["plugin_id"]) is not { } pluginId)
        {
            return Unrouted(channel, Said(resolved));
        }

        return new JsonObject
        {
            ["channel"] = channel,
            ["plugin"] = Plugin(pluginId, plugins),
            ["usable"] = route["usable"] is JsonValue usable && usable.TryGetValue<bool>(out var can) ? can : null,
            ["problems"] = Problems(route["problems"]),
            ["said"] = null,
            ["reply_account"] = ReplyAccount(pluginId, route["binding"]),
        };
    }

    /// <summary>
    /// Where a new agent's sends on a channel would go, in the order the claim reads the global routes: the channel's own
    /// route, then the route of <c>message.send</c>, then the default. Whether that plugin can be used is its state: valid,
    /// and performing <c>message.send</c>.
    /// </summary>
    private static JsonObject GlobalSending(string channel, CardRead routes, CardRead plugins)
    {
        if (routes.Body?["global"] is not JsonObject global)
        {
            return Unrouted(channel, Said(routes));
        }

        var level = new[] { global["channels"]?[Sends]?[channel], global["operations"]?[Sends], global["default"] }
            .FirstOrDefault(each => CardFacts.Text(each?["plugin_id"]) is not null);
        if (CardFacts.Text(level?["plugin_id"]) is not { } pluginId)
        {
            return Unrouted(channel, null);
        }

        var plugin = Plugin(pluginId, plugins);
        return new JsonObject
        {
            ["channel"] = channel,
            ["plugin"] = plugin,
            ["usable"] = plugins.Body is null ? null : CardFacts.Text(plugin["status"]) == "valid" && plugin["sends"]!.GetValue<bool>(),
            ["problems"] = plugin["problems"]!.DeepClone(),
            ["said"] = plugins.Body is null ? Said(plugins) : null,
            ["reply_account"] = ReplyAccount(pluginId, level!["binding"]),
        };
    }

    /// <summary>
    /// One channel's accounts as <c>sender.list</c> read them for the campaign, or the failure's code and class as the
    /// runtime and the contract give them. A channel whose sends go through another route than the one the accounts were
    /// read through lists none of them: they are another account's, so they are neither drawn nor counted as its own.
    /// </summary>
    private static JsonObject AccountsOf(string channel, List<JsonObject> pages, JsonObject? said, bool? same)
    {
        if (same == false || said is not null)
        {
            return new JsonObject { ["channel"] = channel, ["plugin_id"] = null, ["state"] = null, ["items"] = new JsonArray(), ["has_more"] = false, ["said"] = same == false ? null : said, ["same_account"] = same };
        }

        var page = pages.LastOrDefault();
        var items = new JsonArray();
        foreach (var item in pages.SelectMany(each => (each["items"] as JsonArray ?? []).OfType<JsonObject>()))
        {
            if (CardFacts.Text(item["channel"]) != channel)
            {
                continue;
            }

            items.Add(new JsonObject
            {
                ["name"] = CardFacts.Text(item["name"]),
                ["address"] = CardFacts.Text(item["address"]),
                ["status"] = CardFacts.Text(item["status"]),
                ["owner"] = CardFacts.Text(item["owner"]),
                ["vendor_status"] = CardFacts.Text(item["vendor"]?["status"]),
            });
        }

        return new JsonObject
        {
            ["channel"] = channel,
            ["plugin_id"] = CardFacts.Text(page?["plugin_id"]),
            ["state"] = CardFacts.Text(page?["channels"]?[channel]),
            ["items"] = items,
            ["has_more"] = Flag(page?["has_more"]) == true,
            ["said"] = null,
            ["same_account"] = same,
        };
    }

    private static string ChannelWord(string? channel) => channel == "linkedin" ? "LinkedIn" : "email";

    private static bool? Flag(JsonNode? node) => node is JsonValue value && value.TryGetValue<bool>(out var flag) ? flag : null;

    /// <summary>
    /// The one sentence for the model: the agent, what is left before Go and the next step, where each channel's sends go,
    /// the accounts, and how messages go as the send modes say.
    /// </summary>
    private static string Summary(JsonObject? campaign, JsonArray sending, JsonArray? accounts, JsonObject ready, JsonObject? modes)
    {
        var said = new List<string>
        {
            campaign is null
                ? "Start: no agent is created yet."
                : $"Start: the agent {CardFacts.Text(campaign["id"]) ?? "whose id was not read"} is {CardFacts.Text(campaign["status"]) ?? "not read"}.",
        };
        var connected = Flag(ready["provider"]?["connected"]) == true;
        // The summary names a plugin by its id: its manifest's name is its author's text.
        var provider = CardFacts.Text(ready["provider"]?["id"]);
        var account = Flag(ready["account"]);
        var draft = Flag(ready["draft"]) == true;
        // A plugin a route names that cannot be used now: never said as no provider, which would send the model to route one.
        var unusable = sending.OfType<JsonObject>().FirstOrDefault(each => each["plugin"] is JsonObject && Flag(each["usable"]) == false);
        var unusableId = CardFacts.Text(unusable?["plugin"]?["id"]);
        // The channels a usable plugin sends whose accounts were read through another route: none of them is listed.
        var elsewhere = (accounts ?? []).OfType<JsonObject>()
            .Where(each => Flag(each["same_account"]) == false)
            .Select(each => sending.OfType<JsonObject>().FirstOrDefault(sends => CardFacts.Text(sends["channel"]) == CardFacts.Text(each["channel"])))
            .OfType<JsonObject>()
            .Where(each => Flag(each["usable"]) == true)
            .ToList();
        // What is left before Go is said for two states alone, no agent yet and a draft: every other status, paused among
        // them, is told no Go and no next step, since resuming is the person's own word.
        if (campaign is null || CardFacts.Text(campaign["status"]) == "draft")
        {
            said.Add(string.Join("; ", new[]
            {
                connected ? $"Before Go: a provider is connected ({provider})"
                    : unusableId is not null ? $"Before Go: {unusableId} is routed but cannot be used now"
                    : "Before Go: no provider is connected",
                account switch
                {
                    true => "an account can send",
                    false => elsewhere.Count > 0 ? "no account listed here can send" : "no account can send",
                    null => "the accounts are read once there is a draft agent",
                },
                draft ? "the draft is on record." : "no draft is on record yet.",
            }));
            var failed = sending.OfType<JsonObject>().Select(each => each["said"]).OfType<JsonObject>()
                .Select(each => CardFacts.Text(each["code"])).FirstOrDefault(code => code is not null && code != "no_route");
            var problems = sending.OfType<JsonObject>().Where(each => CardFacts.Text(each["plugin"]?["id"]) == unusableId)
                .SelectMany(each => (each["problems"] as JsonArray ?? []).Select(problem => CardFacts.Text(problem?["code"])).OfType<string>())
                .Distinct(StringComparer.Ordinal).ToList();
            said.Add(failed is not null && !connected
                ? $"Next: where sends go could not be read ({failed}); call show_start again, and `jason status` checks the installation."
                : !connected && unusableId is not null
                ? $"Next: the route already names {unusableId}, which cannot be used now{(problems.Count == 0 ? string.Empty : $" ({string.Join(", ", problems)})")}: `jason plugin list` says what to fix, and you write no route."
                : !connected
                ? "Next: the person signs in to the provider with the buttons under the card (call mcp__jason__connect), then you wire its plugin, the plugin's grant and its route."
                : !draft
                    ? "Next: create the draft agent from the proposal, once the person says Go."
                    : account != true && elsewhere.Count > 0
                        ? $"Next: the card does not list the accounts this agent's {Sent(elsewhere)} through, so whether one can send is not known here{(elsewhere.Any(each => each["reply_account"] is JsonObject) ? "; the person checks them on Jason Desktop's Accounts page" : string.Empty)}."
                    : account != true
                        ? "Next: the person adds an account with the buttons under the card (call mcp__jason__connect), then call show_start again."
                        : "Next: the person presses Go on the card.");
        }

        foreach (var each in sending.OfType<JsonObject>())
        {
            var channel = ChannelWord(CardFacts.Text(each["channel"]));
            if (each["plugin"] is JsonObject plugin)
            {
                var name = CardFacts.Text(plugin["id"]);
                var problems = string.Join(", ", (each["problems"] as JsonArray ?? []).Select(problem => CardFacts.Text(problem?["code"])).OfType<string>());
                var can = Flag(each["usable"]) switch
                {
                    true => "can send now",
                    false => problems.Length == 0 ? "cannot send now" : $"cannot send now ({problems})",
                    null => "whose state could not be read",
                };
                said.Add($"Sends on {channel} go through {name}{(each["reply_account"] is JsonObject reply ? $" ({ReplyAccountWords(reply)})" : string.Empty)}, which {can}.");
            }
            else if (each["said"] is JsonObject refused && CardFacts.Text(refused["code"]) != "no_route")
            {
                // A failure by its code alone: no free text stands beside the server's own instructions.
                said.Add($"Where sends on {channel} go could not be read: {CardFacts.Text(refused["code"]) ?? "the runtime gave no code"}.");
            }
            else
            {
                // No route names a plugin: the state before a provider is connected, not a failure.
                said.Add(campaign is null ? $"No plugin is routed to send {channel} yet." : $"No plugin is routed to send {channel} for this agent yet.");
            }
        }

        if (campaign is null)
        {
            said.Add("Accounts are read for an agent: call show_start with its campaign_id once there is one.");
        }
        else if (accounts is not null)
        {
            foreach (var each in accounts.OfType<JsonObject>())
            {
                said.Add(AccountsSentence(each, sending));
            }
        }

        // How messages go is said only where the modes were read: never a guessed sentence.
        if (ModesSentence(modes) is { } goes)
        {
            said.Add(goes);
        }

        return string.Join(' ', said);
    }

    /// <summary>How messages go, as the send modes in force say: a first message, then one to someone who replied.</summary>
    private static string? ModesSentence(JsonObject? modes)
    {
        var cold = CardFacts.Text(modes?["cold"]?["mode"]);
        var warm = CardFacts.Text(modes?["warm"]?["mode"]);
        if (cold is null || warm is null)
        {
            return null;
        }

        if (cold == "every_message" && warm == "every_message")
        {
            return "Every message waits for the person's yes.";
        }

        static string Goes(string mode) => mode switch
        {
            "every_message" => "waits for the person's yes",
            "automatic" => "goes automatically",
            _ => $"goes as its mode {mode} says",
        };
        return $"A first message {Goes(cold)}; a message to someone who replied {Goes(warm)}.";
    }

    /// <summary>
    /// A Reply account as the model is told it: never by its profile, text anybody with the run token writes into a route,
    /// which the page draws; a binding that names none follows the Reply CLI's current profile.
    /// </summary>
    private static string ReplyAccountWords(JsonObject reply) =>
        CardFacts.Text(reply["profile"]) is null ? "whichever Reply account the Reply CLI is set to" : "the Reply account the card names";

    /// <summary>What the channels' sends are, with their verb: "email goes", "LinkedIn messages go", "email and LinkedIn messages go".</summary>
    private static string Sent(IReadOnlyList<JsonObject> sending)
    {
        var words = sending.Select(each => CardFacts.Text(each["channel"]) == "linkedin" ? "LinkedIn messages" : "email").ToList();
        return $"{string.Join(" and ", words)} {(words is ["email"] ? "goes" : "go")}";
    }

    private static string AccountsSentence(JsonObject each, JsonArray sending)
    {
        var channel = ChannelWord(CardFacts.Text(each["channel"]));
        if (Flag(each["same_account"]) == false
            && sending.OfType<JsonObject>().FirstOrDefault(sends => CardFacts.Text(sends["channel"]) == CardFacts.Text(each["channel"])) is { } sends)
        {
            var kind = CardFacts.Text(each["channel"]) == "linkedin" ? "LinkedIn accounts" : "mailboxes";
            return sends["reply_account"] is JsonObject reply
                ? $"This agent's {Sent([sends])} through {ReplyAccountWords(reply)}, whose {kind} are not listed here, since the card's accounts are read through another route: Jason Desktop's Accounts page shows them."
                : $"This agent's {Sent([sends])} through {CardFacts.Text(sends["plugin"]?["id"]) ?? "another plugin"}, whose {kind} are not listed here, since the card's accounts are read through another route.";
        }

        if (each["said"] is JsonObject failed)
        {
            var again = CardFacts.Text(failed["class"]) is { } failure
                ? $", class {failure}: {ClassMeaning(failure)}"
                : Flag(failed["retryable"]) switch { true => ", retryable", false => ", not retryable", null => string.Empty };
            return $"The {channel} accounts could not be read: {CardFacts.Text(failed["code"]) ?? "no code"}{again}.";
        }

        if (CardFacts.Text(each["state"]) == "not_included")
        {
            return $"The provider account's plan or role does not include {channel}.";
        }

        var items = (each["items"] as JsonArray ?? []).OfType<JsonObject>().ToList();
        var active = items.Count(item => CardFacts.Text(item["status"]) == "active");
        if (Flag(each["has_more"]) == true)
        {
            // Read in part: the counts are floors, as the card writes them.
            return string.Create(CultureInfo.InvariantCulture, $"{items.Count}+ {channel} accounts, {active}+ active; the provider holds more than the card read.");
        }

        return items.Count == 0
            ? $"No {channel} account to send from."
            : string.Create(CultureInfo.InvariantCulture, $"{CardFacts.Count(items.Count, $"{channel} account", $"{channel} accounts")}, {active} active.");
    }
}
