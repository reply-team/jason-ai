using System.Globalization;
using System.Text.Json.Nodes;
using Jason.Contracts.Api;

namespace Jason.Cli.Cards;

/// <summary>
/// The Start card, <c>show_start</c>: the plan in the model's words, the draft agent's state when one is named, and the
/// accounts its route can send from (<c>sender.list</c>, the person's own). A first cut: the sign-in state and the
/// sending lines come later.
/// </summary>
internal static class StartCard
{
    public static async Task<CardAnswer> BuildAsync(CardReads reads, IReadOnlyDictionary<string, string?> given, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var campaignId = given.GetValueOrDefault("campaign_id");
        JsonObject? campaign = null;
        JsonObject? accounts = null;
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
            };
            var senders = await reads.ReadAsync(
                Operations.SenderList,
                RequestBody.Empty().Set("campaign_id", campaignId).Set("owners", "own").Set("limit", 100),
                cancellationToken).ConfigureAwait(false);
            accounts = Accounts(senders);
        }

        var plan = new JsonObject();
        foreach (var key in new[] { "who", "offer", "written_as", "channels" })
        {
            plan[key] = given.GetValueOrDefault(key);
        }

        var said = new List<string>
        {
            campaign is null ? "Start: a new agent." : $"Start: {CardFacts.Text(campaign["name"]) ?? campaignId} is {CardFacts.Text(campaign["status"]) ?? "not read"}.",
        };
        if (accounts is not null)
        {
            var email = (accounts["email"] as JsonArray)?.Count ?? 0;
            var linkedin = (accounts["linkedin"] as JsonArray)?.Count ?? 0;
            said.Add(string.Create(CultureInfo.InvariantCulture, $"It can send from {CardFacts.Count(email, "email account", "email accounts")} and {CardFacts.Count(linkedin, "LinkedIn account", "LinkedIn accounts")}."));
        }

        said.Add("Every message waits for the person's yes.");
        return CardAnswer.Of(new JsonObject
        {
            ["card"] = "start",
            ["summary"] = string.Join(' ', said),
            ["as_of"] = CardReads.Moment(now),
            ["campaign"] = campaign,
            ["plan"] = plan,
            ["accounts"] = accounts,
        });
    }

    /// <summary>The accounts by channel, each with its name, address and the states the runtime and the provider give; null where the read failed.</summary>
    private static JsonObject? Accounts(CardRead senders)
    {
        if (senders.Body?["items"] is not JsonArray items)
        {
            return null;
        }

        var email = new JsonArray();
        var linkedin = new JsonArray();
        foreach (var item in items.OfType<JsonObject>())
        {
            var account = new JsonObject
            {
                ["name"] = CardFacts.Text(item["name"]),
                ["address"] = CardFacts.Text(item["address"]),
                ["status"] = CardFacts.Text(item["status"]),
                ["vendor_status"] = CardFacts.Text(item["vendor"]?["status"]),
            };
            (CardFacts.Text(item["channel"]) == "linkedin" ? linkedin : email).Add(account);
        }

        return new JsonObject
        {
            ["plugin_id"] = CardFacts.Text(senders.Body["plugin_id"]),
            ["email"] = email,
            ["linkedin"] = linkedin,
            ["channels"] = senders.Body["channels"]?.DeepClone(),
        };
    }
}
