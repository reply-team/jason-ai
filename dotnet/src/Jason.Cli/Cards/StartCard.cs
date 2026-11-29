using System.Globalization;
using System.Text.Json.Nodes;
using Jason.Contracts.Api;

namespace Jason.Cli.Cards;

/// <summary>
/// The Start card, <c>show_start</c>: Jason's own facts about whether an agent can start, every one from an operation a
/// verb has. The plan in the model's words; which plugin each of the plan's channels sends through and whether it can
/// (<c>route.resolve</c> for a campaign, <c>route.list</c> without one, the plugin's name and state from
/// <c>plugin.list</c>, whose manifest names it); the accounts <c>sender.list</c> reads for the campaign, a page per
/// channel; and the draft's status. The provider's own program, whether it is installed or signed in and its pending
/// connections, is never read here and never named: that is the connect strip's, under the card.
/// </summary>
internal static class StartCard
{
    /// <summary>The channels a send takes, in the order the card shows them.</summary>
    private static readonly string[] Channels = ["email", "linkedin"];

    private const string Sends = "message.send";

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
        if (campaignId is not null)
        {
            var read = await reads.ReadAsync(Operations.CampaignGet, RequestBody.Empty().Set("campaign_id", campaignId), cancellationToken).ConfigureAwait(false);
            if (read.Code == "campaign_not_found")
            {
                return CardAnswer.Refused("This agent is not in this installation; `jason campaign list` lists the agents.");
            }

            campaign = new JsonObject
            {
                ["id"] = campaignId,
                ["name"] = CardFacts.Text(read.Body?["name"]),
                ["status"] = CardFacts.Text(read.Body?["status"]),
                ["said"] = Said(read),
            };
        }

        // The reads side by side: the plugins once, and per channel where its sends go and, for a campaign, its accounts.
        // A read on request such as sender.list is waited for within its own time, as its verb waits.
        var plugins = reads.ReadAsync(Operations.PluginList, RequestBody.Empty(), cancellationToken);
        var routes = campaignId is null ? reads.ReadAsync(Operations.RouteList, RequestBody.Empty(), cancellationToken) : null;
        var resolved = campaignId is null
            ? []
            : channels.Select(channel => reads.ReadAsync(
                Operations.RouteResolve,
                RequestBody.Empty().Set("campaign_id", campaignId).Set("operation", Sends).Set("channel", channel),
                cancellationToken)).ToArray();
        var senders = campaignId is null
            ? []
            : channels.Select(channel => reads.ReadAsync(
                Operations.SenderList,
                RequestBody.Empty().Set("campaign_id", campaignId).Set("owners", "own").Set("sender_channel", channel).Set("limit", 100).Set("offset", 0),
                cancellationToken)).ToArray();

        var pluginList = await plugins.ConfigureAwait(false);
        var routeList = routes is null ? null : await routes.ConfigureAwait(false);
        var sending = new JsonArray();
        for (var at = 0; at < channels.Count; at++)
        {
            sending.Add(routeList is not null
                ? GlobalSending(channels[at], routeList, pluginList)
                : CampaignSending(channels[at], await resolved[at].ConfigureAwait(false), pluginList));
        }

        JsonArray? accounts = null;
        if (campaignId is not null)
        {
            accounts = [];
            for (var at = 0; at < channels.Count; at++)
            {
                accounts.Add(AccountsOf(channels[at], await senders[at].ConfigureAwait(false)));
            }
        }

        return CardAnswer.Of(new JsonObject
        {
            ["card"] = "start",
            ["summary"] = Summary(campaign, sending, accounts),
            ["as_of"] = CardReads.Moment(now),
            ["campaign"] = campaign,
            ["plan"] = plan,
            ["channels"] = new JsonArray(channels.Select(channel => (JsonNode)channel).ToArray()),
            ["sending"] = sending,
            ["accounts"] = accounts,
        });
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

    /// <summary>The runtime's refusal as it gave it: its code, its words and whether to try again; null for a read that answered.</summary>
    private static JsonObject? Said(CardRead read)
    {
        if (read.Body is not null)
        {
            return null;
        }

        var error = read.Error;
        return new JsonObject
        {
            ["code"] = read.Code,
            ["message"] = CardFacts.Text(error?["message"]),
            ["retryable"] = error?["retryable"] is JsonValue retryable && retryable.TryGetValue<bool>(out var again) ? again : null,
        };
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
        new() { ["channel"] = channel, ["plugin"] = null, ["usable"] = null, ["problems"] = new JsonArray(), ["said"] = said };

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

        var pluginId = CardFacts.Text(global["channels"]?[Sends]?[channel]?["plugin_id"])
            ?? CardFacts.Text(global["operations"]?[Sends]?["plugin_id"])
            ?? CardFacts.Text(global["default"]?["plugin_id"]);
        if (pluginId is null)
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
        };
    }

    /// <summary>One channel's accounts as <c>sender.list</c> read them for the campaign, or its failure's code and class as the runtime gave them.</summary>
    private static JsonObject AccountsOf(string channel, CardRead read)
    {
        if (read.Body is not JsonObject page)
        {
            return new JsonObject { ["channel"] = channel, ["plugin_id"] = null, ["state"] = null, ["items"] = new JsonArray(), ["has_more"] = false, ["said"] = Said(read) };
        }

        var items = new JsonArray();
        foreach (var item in (page["items"] as JsonArray ?? []).OfType<JsonObject>())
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
            ["plugin_id"] = CardFacts.Text(page["plugin_id"]),
            ["state"] = CardFacts.Text(page["channels"]?[channel]),
            ["items"] = items,
            ["has_more"] = page["has_more"] is JsonValue more && more.TryGetValue<bool>(out var has) && has,
            ["said"] = null,
        };
    }

    private static string ChannelWord(string? channel) => channel == "linkedin" ? "LinkedIn" : "email";

    private static bool? Flag(JsonNode? node) => node is JsonValue value && value.TryGetValue<bool>(out var flag) ? flag : null;

    /// <summary>The one sentence for the model: the draft, where each channel's sends go, the accounts, and that every message waits.</summary>
    private static string Summary(JsonObject? campaign, JsonArray sending, JsonArray? accounts)
    {
        var said = new List<string>
        {
            campaign is null
                ? "Start: no agent is created yet."
                : $"Start: {CardFacts.Text(campaign["name"]) ?? CardFacts.Text(campaign["id"])} is {CardFacts.Text(campaign["status"]) ?? "not read"}.",
        };
        foreach (var each in sending.OfType<JsonObject>())
        {
            var channel = ChannelWord(CardFacts.Text(each["channel"]));
            if (each["plugin"] is JsonObject plugin)
            {
                var name = CardFacts.Text(plugin["name"]) ?? CardFacts.Text(plugin["id"]);
                var problems = string.Join(", ", (each["problems"] as JsonArray ?? []).Select(problem => CardFacts.Text(problem?["code"])).OfType<string>());
                var can = Flag(each["usable"]) switch
                {
                    true => "can send now",
                    false => problems.Length == 0 ? "cannot send now" : $"cannot send now ({problems})",
                    null => "whose state could not be read",
                };
                said.Add($"Sends on {channel} go through {name}, which {can}.");
            }
            else if (each["said"] is JsonObject refused)
            {
                said.Add($"Where sends on {channel} go could not be read: {CardFacts.Text(refused["message"]) ?? CardFacts.Text(refused["code"]) ?? "the runtime gave no reason"}");
            }
            else
            {
                said.Add($"No plugin is routed to send {channel} yet.");
            }
        }

        if (accounts is null)
        {
            said.Add("Accounts are read for an agent: call show_start with its campaign_id once there is one.");
        }
        else
        {
            foreach (var each in accounts.OfType<JsonObject>())
            {
                said.Add(AccountsSentence(each));
            }
        }

        said.Add("Every message waits for the person's yes.");
        return string.Join(' ', said);
    }

    private static string AccountsSentence(JsonObject each)
    {
        var channel = ChannelWord(CardFacts.Text(each["channel"]));
        if (each["said"] is JsonObject failed)
        {
            var again = Flag(failed["retryable"]) switch { true => ", retryable", false => ", not retryable", null => string.Empty };
            return $"The {channel} accounts could not be read: {CardFacts.Text(failed["code"]) ?? "no code"}{again}.";
        }

        if (CardFacts.Text(each["state"]) == "not_included")
        {
            return $"The provider account's plan or role does not include {channel}.";
        }

        var items = (each["items"] as JsonArray ?? []).OfType<JsonObject>().ToList();
        var active = items.Count(item => CardFacts.Text(item["status"]) == "active");
        return items.Count == 0
            ? $"No {channel} account to send from."
            : string.Create(CultureInfo.InvariantCulture, $"{CardFacts.Count(items.Count, $"{channel} account", $"{channel} accounts")}, {active} active.");
    }
}
