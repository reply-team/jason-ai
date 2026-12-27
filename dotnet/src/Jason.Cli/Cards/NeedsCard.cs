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
    /// <summary>Whether a Needs you card hands the decide strip an item: then its summary names that strip, which draws Refresh too.</summary>
    public static bool Decides(JsonObject? card) => card?["decide"]?["items"] is JsonArray { Count: > 0 };

    /// <summary>How many rows the card carries; the rest are counted.</summary>
    public const int Rows = 50;

    /// <summary>
    /// How many of those rows the page draws in the conversation, beside the item it opened: the page's <c>cardRows</c> and
    /// the card strip's <c>rowsListed</c>, held equal by a test. The agent is handed every row the card carries.
    /// </summary>
    public const int ListedRows = 10;

    /// <summary>How many rows, at most, are read to find the first that still waits when no item is named.</summary>
    private const int WalkRows = 5;

    public static async Task<CardAnswer> BuildAsync(CardReads reads, string? campaignId, string? itemId, DateTimeOffset now, CancellationToken cancellationToken)
    {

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
                ["id"] = CardFacts.Text(read.Body?["id"]),
                ["name"] = CardFacts.Text(read.Body?["name"]),
                ["status"] = CardFacts.Text(read.Body?["status"]),
            };
        }

        var (approvals, questions) = await CardFacts.WaitingAsync(reads, campaignId, cancellationToken).ConfigureAwait(false);
        var rows = CardFacts.Rows(approvals, questions);
        JsonObject? opened = null;
        JsonObject? settled = null;
        string? note = null;
        if (itemId is not null)
        {
            var read = await ReadItemAsync(reads, itemId, cancellationToken).ConfigureAwait(false);
            if (read.Body is not JsonObject whole)
            {
                return CardAnswer.Refused(read.Code is { } code
                    ? string.Create(CultureInfo.InvariantCulture, $"{itemId} could not be read; the runtime said {code}.")
                    : string.Create(CultureInfo.InvariantCulture, $"{itemId} could not be read."));
            }

            if (campaignId is not null && CardFacts.Text(whole["campaign_id"]) != campaignId)
            {
                // A card asked for one agent shows only that agent's items.
                note = string.Create(CultureInfo.InvariantCulture, $" {CardFacts.Text(whole["id"]) ?? "The item"} is not in this agent, so it is not opened; show_needs without campaign_id opens it.");
            }
            else if (CardFacts.Text(whole["status"]) != "pending")
            {
                // An item decided since the list was read is not opened: no body, no mark, only who settled it.
                settled = new JsonObject
                {
                    ["kind"] = itemId.StartsWith("apr_", StringComparison.Ordinal) ? "approval" : "question",
                    ["id"] = CardFacts.Text(whole["id"]),
                    ["status"] = CardFacts.Text(whole["status"]),
                    ["by"] = (whole["decided_by"] ?? whole["answered_by"])?.DeepClone(),
                };
                note = string.Create(CultureInfo.InvariantCulture, $" {CardFacts.Text(whole["id"]) ?? "The item"} no longer waits: it is {CardFacts.Text(whole["status"])}.");
            }
            else
            {
                opened = await OpenAsync(reads, whole, cancellationToken).ConfigureAwait(false);
            }
        }
        else
        {
            // With no item named, the first row that still waits is opened; one decided meanwhile is passed over, silently.
            // The walk reads the first few rows at most, and a read the runtime took and did not answer ends it: a runtime
            // that answers slowly must never hold the call for the length of the lists.
            var timedOut = false;
            foreach (var id in rows.Select(row => CardFacts.Text(row["id"])).OfType<string>().Take(WalkRows))
            {
                var read = await ReadItemAsync(reads, id, cancellationToken).ConfigureAwait(false);
                if (read.Code == CliErrors.RequestTimedOut)
                {
                    timedOut = true;
                    break;
                }

                if (read.Body is JsonObject whole && CardFacts.Text(whole["status"]) == "pending")
                {
                    opened = await OpenAsync(reads, whole, cancellationToken).ConfigureAwait(false);
                    break;
                }
            }

            if (opened is null && rows.Count > 0)
            {
                note = timedOut
                    ? " The first item listed could not be read: the runtime did not answer in time."
                    : " None of the first items listed still waits: each was decided meanwhile, or could not be read.";
            }
        }

        // The agent by its id: its name is free text, a member of the object where it reads as data.
        var where = campaign is null ? string.Empty : $" in the agent {CardFacts.Text(campaign["id"]) ?? "whose id was not read"}";
        var summary = CardFacts.NeedsSentence(approvals, questions, where) ?? "What waits for your decision could not be read.";
        summary += note + Unseen(rows, opened, CardFacts.More(approvals) || CardFacts.More(questions));
        // The strip's input: the opened item by its id and its mark, where it has one, and nothing else of the item.
        var decide = new JsonObject
        {
            ["items"] = opened?["mark"] is JsonValue mark
                ? new JsonArray(new JsonObject { ["id"] = CardFacts.Text(opened["id"]), ["mark"] = mark.DeepClone() })
                : new JsonArray(),
        };
        if (opened is not null)
        {
            var id = CardFacts.Text(opened["id"]);
            summary += opened["mark"] is null
                ? string.Create(CultureInfo.InvariantCulture, $" {id} is shown, but the card does not draw all of it, so it is not decided under the card: it is decided in Jason Desktop, or in words, and has no strip to decide it by.")
                : string.Create(CultureInfo.InvariantCulture, $" {id} is shown whole. Right after this card, call mcp__jason__decide with {decide.ToJsonString()}, so the person decides under the card; never decide it yourself.{CardTools.Alone}");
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
            // Exactly the input of the strip's tool; the summary carries the same, for an agent handed the summary alone.
            ["decide"] = decide,
        });
    }

    /// <summary>How many of the items the person has not seen the summary names by id; the ones past them are the lists'.</summary>
    private const int NamedUnseen = 10;

    /// <summary>
    /// Where more waits than the page lists: how many it lists of how many, that the person has not seen the others, and
    /// which they are, by their ids and nothing else of them, so that a request for the rest is answered with them by an
    /// agent handed the summary alone. Empty where the page lists every item. The page draws the opened item apart and lists
    /// the others in the rows' order.
    /// </summary>
    private static string Unseen(List<JsonObject> rows, JsonObject? opened, bool further)
    {
        var openedId = CardFacts.Text(opened?["id"]);
        var others = rows.Select(row => CardFacts.Text(row["id"])).Where(id => openedId is null || id != openedId).ToList();
        var unseen = others.Skip(ListedRows).OfType<string>().ToList();
        if (unseen.Count == 0)
        {
            return string.Empty;
        }

        var plus = further ? "+" : string.Empty;
        return string.Create(CultureInfo.InvariantCulture, $" Of the {rows.Count}{plus} that wait, the card lists {ListedRows} in the conversation{(others.Count < rows.Count ? " beside the item it opened" : string.Empty)}, and the person has not seen the other {unseen.Count}{plus} there.")
            + $" Asked for the rest, give those, each read with `jason approval get` or `jason decision get`: {string.Join(", ", unseen.Take(NamedUnseen))}"
            + (further || unseen.Count > NamedUnseen ? ", and then the ones past them in `jason approval list` and `jason decision list`." : ".");
    }

    /// <summary>
    /// The operations whose letter the page draws whole: a message and a reply. Any other approval is shown as what it is,
    /// and decided in Jason Desktop or in words.
    /// </summary>
    private static readonly HashSet<string> Letters = new(StringComparer.Ordinal) { "message.send", "conversation.reply" };

    /// <summary>
    /// The highlights of a letter the page has a drawing for, from <c>drawn-highlights.txt</c> beside this file, which the
    /// page's tests read too and hold to a drawing for each. The operation's contract lists what a person reads before
    /// deciding as its preview's highlights; a highlight that holds a value and is not here is not drawn, so the item gets
    /// no mark and nothing is decided under the card. The file's rules (lines starting with "!") are checked below.
    /// </summary>
    private static readonly HashSet<string> Drawn = ReadDrawn();

    private const string Compose = "/args/message/compose";

    private static HashSet<string> ReadDrawn()
    {
        using var stream = typeof(NeedsCard).Assembly.GetManifestResourceStream("Jason.Cli.Cards.drawn-highlights.txt")
            ?? throw new InvalidOperationException("The list of drawn highlights is not embedded in the CLI.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd().Split('\n')
            .Select(line => line.Trim())
            .Where(line => line.Length > 0 && line[0] is not '#' and not '!')
            .ToHashSet(StringComparer.Ordinal);
    }

    public static IReadOnlyCollection<string> DrawnHighlights => Drawn;

    /// <summary>The message formats drawn as they go: an email and a LinkedIn message. An InMail or a voice message is not.</summary>
    private static readonly HashSet<string> Formats = new(StringComparer.Ordinal) { "email", "linkedin_message" };

    /// <summary>
    /// What the card does not draw of an approval: each highlight holding a value it has no drawing for, a composed template,
    /// a format it does not draw, or the operation itself when it is not a letter. Empty when the card draws it whole.
    /// </summary>
    public static List<string> NotDrawn(JsonObject whole, JsonObject? followed = null)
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

        var missing = highlights.Where(pair => pair.Value is not null && pair.Key != Compose && !Drawn.Contains(pair.Key)).Select(pair => pair.Key).ToList();
        var message = highlights["/args/message"] as JsonObject;

        // A follow-up is drawn on email alone; on any other channel only "a new letter" (work_item null) is.
        if (highlights["/follows"] is JsonObject follows && CardFacts.Text(highlights["/args/channel"]) != "email" && CardFacts.Text(follows["work_item"]) is not null)
        {
            missing.Add("/follows");
        }

        foreach (var compose in new[] { highlights[Compose], message?["compose"] })
        {
            // "text", or absent, is a letter that goes out as written; a template is filled in by the provider.
            if (compose is not null && CardFacts.Text(compose) != "text")
            {
                missing.Add(Compose);
                break;
            }
        }

        if (message is not null && (CardFacts.Text(message["format"]) is not { } format || !Formats.Contains(format)))
        {
            missing.Add("/args/message/format");
        }

        // An email that follows an earlier letter goes under that letter's subject: where the letter could not be read, or
        // holds no subject, the card cannot show what the person's letter goes under.
        if (highlights["/follows"] is JsonObject follow && CardFacts.Text(highlights["/args/channel"]) == "email"
            && CardFacts.Text(follow["work_item"]) is not null && CardFacts.Text(followed?["subject"]) is null)
        {
            missing.Add("/follows");
        }

        // The page draws the contact's address where the preview gives one: it must be the address the subject reaches.
        var preview = whole["preview"] as JsonObject;
        if (CardFacts.Text(preview?["contact"]?["value"]) is { } shown && shown != CardFacts.Text(highlights["/contacts/0/channels/0/value"]))
        {
            missing.Add("/contacts/0/channels/0/value");
        }

        // The page draws a doubt only of its shape, an object with a source and a code as text: any other is not drawn.
        if (preview?["doubts"] is { } doubts && (doubts is not JsonArray list
            || list.Any(doubt => doubt is not JsonObject one || CardFacts.Text(one["source"]) is null || CardFacts.Text(one["code"]) is null)))
        {
            missing.Add("doubts");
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
        // The contract's summary sentence repeats the letter whole; the mark is computed from the read, never from this.
        preview.Remove("summary");
        var pending = CardFacts.Text(whole["status"]) == "pending";
        var notDrawn = NotDrawn(whole, followed);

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

    private static Task<CardRead> ReadItemAsync(CardReads reads, string id, CancellationToken cancellationToken) =>
        id.StartsWith("apr_", StringComparison.Ordinal)
            ? reads.ReadAsync(Operations.ApprovalGet, RequestBody.Empty().Set("approval_id", id), cancellationToken)
            : reads.ReadAsync(Operations.DecisionGet, RequestBody.Empty().Set("decision_id", id), cancellationToken);

    private static async Task<JsonObject> OpenAsync(CardReads reads, JsonObject whole, CancellationToken cancellationToken) =>
        CardFacts.Text(whole["id"])?.StartsWith("apr_", StringComparison.Ordinal) == true
            ? Letter(whole, await FollowedAsync(reads, whole, cancellationToken).ConfigureAwait(false))
            : Question(whole);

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
