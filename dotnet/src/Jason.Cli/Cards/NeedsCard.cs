using System.Globalization;
using System.Text.Json.Nodes;
using Jason.Contracts.Api;

namespace Jason.Cli.Cards;

/// <summary>
/// The Needs you card, <c>show_needs</c>: every approval and question waiting, in every agent or in one, as rows with no
/// body, and AT MOST ONE item opened whole — the one the call names, else the first row — read by its kind's own get.
/// A pending item opened whole carries its <see cref="ItemMark"/>, which the strip under the card is handed; an item that
/// no longer waits carries none, so nothing can be decided from it.
/// </summary>
internal static class NeedsCard
{
    /// <summary>How many rows the card lists; the rest are counted.</summary>
    public const int Rows = 50;

    public static async Task<CardAnswer> BuildAsync(CardReads reads, string? campaignId, string? itemId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (itemId is not null && !itemId.StartsWith("apr_", StringComparison.Ordinal) && !itemId.StartsWith("dec_", StringComparison.Ordinal))
        {
            return CardAnswer.Refused("item_id names an approval (apr_...) or a question (dec_...).");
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
            };
        }

        var (approvals, questions) = await CardFacts.WaitingAsync(reads, campaignId, cancellationToken).ConfigureAwait(false);
        var rows = CardFacts.Rows(approvals, questions);
        var open = itemId ?? CardFacts.Text(rows.FirstOrDefault()?["id"]);

        JsonObject? opened = null;
        JsonObject? settled = null;
        if (open is not null)
        {
            var approval = open.StartsWith("apr_", StringComparison.Ordinal);
            var read = approval
                ? await reads.ReadAsync(Operations.ApprovalGet, RequestBody.Empty().Set("approval_id", open), cancellationToken).ConfigureAwait(false)
                : await reads.ReadAsync(Operations.DecisionGet, RequestBody.Empty().Set("decision_id", open), cancellationToken).ConfigureAwait(false);
            if (read.Body is JsonObject whole && CardFacts.Text(whole["status"]) != "pending")
            {
                // An item decided since the list was read is not opened: no body, no mark, only who settled it.
                settled = new JsonObject
                {
                    ["kind"] = approval ? "approval" : "question",
                    ["id"] = CardFacts.Text(whole["id"]),
                    ["status"] = CardFacts.Text(whole["status"]),
                    ["by"] = (whole["decided_by"] ?? whole["answered_by"])?.DeepClone(),
                };
            }
            else if (read.Body is JsonObject waiting)
            {
                opened = approval ? Letter(waiting, await FollowedAsync(reads, waiting, cancellationToken).ConfigureAwait(false)) : Question(waiting);
            }
            else if (itemId is not null)
            {
                return CardAnswer.Refused(read.Code is { } code
                    ? string.Create(CultureInfo.InvariantCulture, $"{open} could not be read; the runtime said {code}.")
                    : string.Create(CultureInfo.InvariantCulture, $"{open} could not be read."));
            }
        }

        var where = campaign is null ? string.Empty : $" in {CardFacts.Text(campaign["name"]) ?? campaignId}";
        var summary = CardFacts.NeedsSentence(approvals, questions, where) ?? "What waits for your decision could not be read.";
        if (settled is not null)
        {
            summary += string.Create(CultureInfo.InvariantCulture, $" {open} no longer waits: it is {CardFacts.Text(settled["status"])}.");
        }
        else if (opened is not null)
        {
            summary += opened["mark"] is null
                    ? string.Create(CultureInfo.InvariantCulture, $" {open} is shown, but the card does not draw all of it, so it is not decided under the card: it is decided in Jason Desktop, or in words.")
                    : string.Create(CultureInfo.InvariantCulture, $" {open} is shown whole. Right after this card, call mcp__jason__decide with exactly the decide member of this answer, so the person decides under the card; never decide it yourself.");
        }

        return CardAnswer.Of(new JsonObject
        {
            ["card"] = "needs",
            ["summary"] = summary,
            ["as_of"] = CardReads.Moment(now),
            ["campaign"] = campaign,
            ["approvals"] = approvals.Body is null ? null : CardFacts.Items(approvals).Count,
            ["questions"] = questions.Body is null ? null : CardFacts.Items(questions).Count,
            ["approvals_more"] = CardFacts.More(approvals),
            ["questions_more"] = CardFacts.More(questions),
            ["rows"] = new JsonArray(rows.Take(Rows).Select(row => (JsonNode)row).ToArray()),
            ["not_shown"] = Math.Max(0, rows.Count - Rows),
            ["opened"] = opened,
            ["settled"] = settled,
            // Exactly the input of the strip's tool, for the agent to pass on as it is: the opened item, where it has a mark.
            ["decide"] = new JsonObject
            {
                ["items"] = opened?["mark"] is JsonValue mark
                    ? new JsonArray(new JsonObject { ["id"] = CardFacts.Text(opened["id"]), ["mark"] = mark.DeepClone() })
                    : new JsonArray(),
            },
        });
    }

    /// <summary>
    /// The operations whose letter the page draws whole: a message and a reply. Any other approval is shown as what it is,
    /// and decided in Jason Desktop or in words.
    /// </summary>
    private static readonly HashSet<string> Letters = new(StringComparer.Ordinal) { "message.send", "conversation.reply" };

    /// <summary>
    /// The highlights of a letter the page has a drawing for. The operation's contract lists what a person reads before
    /// deciding as its preview's highlights; a highlight that holds a value and is not here is not drawn, so the item gets
    /// no mark and nothing is decided under the card.
    /// </summary>
    private static readonly HashSet<string> Drawn = new(StringComparer.Ordinal)
    {
        "/contacts/0/channels/0/value",
        "/args/channel",
        "/args/sender",
        "/args/message",
        "/args/message/compose",
        "/args/send_after",
        "/follows",
        "/args/thread",
        "/args/reply_to_message",
        "/args/body",
    };

    /// <summary>The message formats drawn as they go: an email and a LinkedIn message. An InMail or a voice message is not.</summary>
    private static readonly HashSet<string> Formats = new(StringComparer.Ordinal) { "email", "linkedin_message" };

    /// <summary>
    /// What the card does not draw of an approval: each highlight holding a value it has no drawing for, a composed template,
    /// a format it does not draw, or the operation itself when it is not a letter. Empty when the card draws it whole.
    /// </summary>
    public static List<string> NotDrawn(JsonObject whole)
    {
        ArgumentNullException.ThrowIfNull(whole);
        var operation = CardFacts.Text(whole["operation"]);
        if (operation is null || !Letters.Contains(operation))
        {
            return ["operation"];
        }

        if (whole["preview"]?["highlights"] is not JsonObject highlights)
        {
            return ["highlights"];
        }

        var missing = highlights.Where(pair => pair.Value is not null && !Drawn.Contains(pair.Key)).Select(pair => pair.Key).ToList();
        var message = highlights["/args/message"] as JsonObject;
        foreach (var compose in new[] { highlights["/args/message/compose"], message?["compose"] })
        {
            // "text", or absent, is a letter that goes out as written; a template is filled in by the provider.
            if (compose is not null && CardFacts.Text(compose) != "text")
            {
                missing.Add("/args/message/compose");
                break;
            }
        }

        if (message is not null && (CardFacts.Text(message["format"]) is not { } format || !Formats.Contains(format)))
        {
            missing.Add("/args/message/format");
        }

        return missing;
    }

    /// <summary>
    /// An approval whole: its preview as the runtime gives it (without the subject, which repeats the input), which the page
    /// draws in Desktop's own words, and the letter it follows as that letter's work item says it. It carries a mark only
    /// while it waits and only where the card draws every highlight of it.
    /// </summary>
    private static JsonObject Letter(JsonObject whole, JsonObject? followed)
    {
        var preview = whole["preview"]?.DeepClone() as JsonObject ?? [];
        preview.Remove("subject");
        var pending = CardFacts.Text(whole["status"]) == "pending";
        var notDrawn = NotDrawn(whole);

        return new JsonObject
        {
            ["kind"] = "approval",
            ["id"] = CardFacts.Text(whole["id"]),
            ["status"] = CardFacts.Text(whole["status"]),
            ["operation"] = CardFacts.Text(whole["operation"]),
            ["reason"] = CardFacts.Text(whole["reason"]),
            ["campaign"] = new JsonObject { ["id"] = CardFacts.Text(whole["campaign_id"]), ["name"] = CardFacts.Text(whole["campaign_name"]) },
            ["since"] = CardFacts.Text(whole["requested_at"]),
            ["to"] = CardFacts.Text(whole["contact_name"]),
            ["preview"] = preview,
            ["followed"] = followed,
            ["whole"] = notDrawn.Count == 0,
            ["not_drawn"] = new JsonArray(notDrawn.Select(each => (JsonNode)each).ToArray()),
            ["decided_by"] = whole["decided_by"]?.DeepClone(),
            ["mark"] = pending && notDrawn.Count == 0 ? ItemMark.Of(whole) : null,
        };
    }

    /// <summary>
    /// The letter an email send follows, as its work item holds it: its subject, and its moment, which is its send_after
    /// where it has one, else when it finished. Null where it follows none or the work item could not be read.
    /// </summary>
    private static async Task<JsonObject?> FollowedAsync(CardReads reads, JsonObject whole, CancellationToken cancellationToken)
    {
        var highlights = whole["preview"]?["highlights"] as JsonObject;
        if (CardFacts.Text(highlights?["/args/channel"]) != "email" || CardFacts.Text(highlights?["/follows"]?["work_item"]) is not { } workItem)
        {
            return null;
        }

        var read = await reads.ReadAsync(Operations.WorkItemGet, RequestBody.Empty().Set("work_item_id", workItem), cancellationToken).ConfigureAwait(false);
        if (read.Body is not JsonObject item)
        {
            return null;
        }

        var input = item["context"]?["input"];
        return new JsonObject
        {
            ["subject"] = CardFacts.Text(input?["message"]?["subject"]),
            ["at"] = CardFacts.Text(input?["send_after"]) ?? CardFacts.Text(item["finished_at"]),
        };
    }

    /// <summary>A question whole: its sentence and its options with each option's detail.</summary>
    private static JsonObject Question(JsonObject whole)
    {
        var question = CardFacts.Text(whole["question"]);
        var options = (whole["options"] as JsonArray ?? []).OfType<JsonObject>()
            .Select(option => new JsonObject { ["label"] = CardFacts.Text(option["label"]), ["detail"] = CardFacts.Text(option["detail"]) })
            .ToList();
        var pending = CardFacts.Text(whole["status"]) == "pending";

        return new JsonObject
        {
            ["kind"] = "question",
            ["id"] = CardFacts.Text(whole["id"]),
            ["status"] = CardFacts.Text(whole["status"]),
            ["campaign"] = new JsonObject { ["id"] = CardFacts.Text(whole["campaign_id"]), ["name"] = CardFacts.Text(whole["campaign_name"]) },
            ["since"] = CardFacts.Text(whole["raised_at"]),
            ["to"] = CardFacts.Text(whole["contact_name"]),
            ["question"] = question,
            ["options"] = new JsonArray(options.Select(option => (JsonNode)option).ToArray()),
            ["answered_by"] = whole["answered_by"]?.DeepClone(),
            ["mark"] = pending ? ItemMark.Of(whole) : null,
        };
    }
}
