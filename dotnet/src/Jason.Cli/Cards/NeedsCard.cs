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
        if (open is not null)
        {
            var approval = open.StartsWith("apr_", StringComparison.Ordinal);
            var read = approval
                ? await reads.ReadAsync(Operations.ApprovalGet, RequestBody.Empty().Set("approval_id", open), cancellationToken).ConfigureAwait(false)
                : await reads.ReadAsync(Operations.DecisionGet, RequestBody.Empty().Set("decision_id", open), cancellationToken).ConfigureAwait(false);
            if (read.Body is JsonObject whole)
            {
                opened = approval ? Letter(whole) : Question(whole);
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
        if (opened is not null)
        {
            summary += opened["mark"] is null
                ? string.Create(CultureInfo.InvariantCulture, $" {open} is shown; it no longer waits.")
                : string.Create(CultureInfo.InvariantCulture, $" {open} is shown whole; call mcp__jason__decide with its id and mark {CardFacts.Text(opened["mark"])}.");
        }

        return CardAnswer.Of(new JsonObject
        {
            ["card"] = "needs",
            ["summary"] = summary,
            ["as_of"] = CardReads.Moment(now),
            ["campaign"] = campaign,
            ["approvals"] = approvals.Body is null ? null : CardFacts.Items(approvals).Count,
            ["questions"] = questions.Body is null ? null : CardFacts.Items(questions).Count,
            ["more"] = CardFacts.More(approvals) || CardFacts.More(questions),
            ["rows"] = new JsonArray(rows.Take(Rows).Select(row => (JsonNode)row).ToArray()),
            ["not_shown"] = Math.Max(0, rows.Count - Rows),
            ["opened"] = opened,
        });
    }

    /// <summary>
    /// An approval whole, from what its preview highlights, as Desktop's detail reads it: from, to, the channel, the thread
    /// a reply follows or the letter a send follows, the subject, the body, what it does where there is no letter, and the
    /// reviewers' doubts.
    /// </summary>
    private static JsonObject Letter(JsonObject whole)
    {
        var preview = whole["preview"] as JsonObject;
        var highlights = preview?["highlights"] as JsonObject;
        var message = highlights?["/args/message"] as JsonObject;
        var sender = highlights?["/args/sender"] as JsonObject;
        var thread = highlights?["/args/thread"] as JsonObject;
        var contact = preview?["contact"] as JsonObject;
        var address = CardFacts.Text(contact?["value"]) ?? CardFacts.Text(highlights?["/contacts/0/channels/0/value"]);
        var name = CardFacts.Text(contact?["name"]);

        var to = address is null ? CardFacts.Text(whole["contact_name"]) : name is null ? address : $"{name}, {address}";
        var from = CardFacts.Text(sender?["address"]) ?? CardFacts.Text(sender?["external_id"]);
        var channel = CardFacts.Text(highlights?["/args/channel"]);
        var threadId = CardFacts.Text(thread?["external_id"]);
        var follows = highlights?["/follows"] as JsonObject;
        var followsItem = CardFacts.Text(follows?["work_item"]);
        var subject = CardFacts.Text(message?["subject"]);
        var body = CardFacts.Text(message?["body"]) ?? CardFacts.Text(highlights?["/args/body"]);
        var pending = CardFacts.Text(whole["status"]) == "pending";
        var operation = CardFacts.Text(whole["operation"]) ?? string.Empty;

        return new JsonObject
        {
            ["kind"] = "approval",
            ["id"] = CardFacts.Text(whole["id"]),
            ["status"] = CardFacts.Text(whole["status"]),
            ["operation"] = operation,
            ["title"] = CardFacts.Words(operation),
            ["campaign"] = new JsonObject { ["id"] = CardFacts.Text(whole["campaign_id"]), ["name"] = CardFacts.Text(whole["campaign_name"]) },
            ["since"] = CardFacts.Text(whole["requested_at"]),
            ["reason"] = CardFacts.Text(whole["reason"]),
            ["from"] = from,
            // A reply names the thread it answers and no account: it goes from the one the conversation is in.
            ["from_the_thread"] = thread is not null && sender is null,
            ["to"] = to,
            ["channel"] = channel,
            ["thread"] = threadId is null ? null : new JsonObject { ["external_id"] = threadId },
            ["follows"] = follows is null ? null : new JsonObject { ["work_item"] = followsItem, ["because"] = CardFacts.Text(follows["because"]) },
            ["subject"] = subject,
            ["body"] = body,
            ["intent"] = subject is null && body is null ? CardFacts.Text(preview?["intent"]) : null,
            ["doubts"] = Doubts(preview?["doubts"] as JsonArray),
            ["decided_by"] = whole["decided_by"]?.DeepClone(),
            ["mark"] = pending ? ItemMark.Of(from, to, channel, threadId, followsItem, subject, body) : null,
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
        var marked = new List<string?> { question };
        foreach (var option in options)
        {
            marked.Add(CardFacts.Text(option["label"]));
            marked.Add(CardFacts.Text(option["detail"]));
        }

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
            ["mark"] = pending ? ItemMark.Of([.. marked]) : null,
        };
    }

    private static JsonArray Doubts(JsonArray? doubts) =>
        new((doubts ?? []).OfType<JsonObject>().Select(doubt => (JsonNode)new JsonObject
        {
            ["source"] = CardFacts.Text(doubt["source"]),
            ["role"] = CardFacts.Text(doubt["role"]),
            ["code"] = CardFacts.Text(doubt["code"]),
            ["note"] = CardFacts.Text(doubt["note"]),
        }).ToArray());
}
