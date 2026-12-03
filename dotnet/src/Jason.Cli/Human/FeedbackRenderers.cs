using System.Globalization;
using Jason.Contracts.Api;

namespace Jason.Cli.Human;

/// <summary>How an item of feedback reads to a person: the item as it would go, and what became of it.</summary>
public static class FeedbackRenderers
{
    private const int Label = 13;

    /// <summary>
    /// The item whole, as the provider would be handed it — the title, then the description line by line — what was
    /// masked, the account it goes under, and the mark that sends it, or, with no account, where the person posts it.
    /// </summary>
    public static string? Preview(string json)
    {
        var preview = RenderText.Read<FeedbackPreviewDto>(json);
        if (preview?.Mark is null || preview.Title is null || preview.Description is null || preview.Masked is null)
        {
            return null;
        }

        var lines = new List<string>
        {
            "Kind:".PadRight(Label) + RenderText.Shown(preview.Kind),
            "Title:".PadRight(Label) + RenderText.Shown(preview.Title),
            "Description:",
        };
        lines.AddRange(RenderText.ShownLines(preview.Description).Select(line => "  " + line));
        lines.Add("Masked:".PadRight(Label) + Masked(preview.Masked));
        if (preview.Account is { } account)
        {
            lines.Add("Account:".PadRight(Label) + Account(account));
            lines.Add("Mark:".PadRight(Label) + preview.Mark + ", until " + RenderText.Moment(preview.ExpiresAt));
            lines.Add($"Nothing is sent yet. On the person's word: jason feedback send {preview.Mark}");
        }
        else if (preview.HandOver is { } handOver)
        {
            lines.AddRange(HandOver(handOver));
        }

        return RenderText.Lines(lines) + Environment.NewLine;
    }

    /// <summary>The request the provider made, or why the item is handed over and where the person posts it.</summary>
    public static string? Send(string json)
    {
        var sent = RenderText.Read<FeedbackSendDto>(json);
        if (sent?.Mark is null)
        {
            return null;
        }

        if (sent.Request is { } request)
        {
            var lines = new List<string>
            {
                "Sent. The answer comes by the provider's email.",
                "Request:".PadRight(Label) + RenderText.Shown(request.Id) + " (" + RenderText.Shown(request.Status) + ")",
                "Made:".PadRight(Label) + RenderText.Moment(request.CreatedAt),
            };
            if (sent.Account is { } account)
            {
                lines.Add("Account:".PadRight(Label) + Account(account));
            }

            return RenderText.Lines(lines) + Environment.NewLine;
        }

        if (sent.HandOver is not { } handOver)
        {
            return null;
        }

        var handed = new List<string>
        {
            "Title:".PadRight(Label) + RenderText.Shown(handOver.Title),
            "Description:",
        };
        handed.AddRange(RenderText.ShownLines(handOver.Description).Select(line => "  " + line));
        handed.AddRange(HandOver(handOver));
        return RenderText.Lines(handed) + Environment.NewLine;
    }

    private static IEnumerable<string> HandOver(FeedbackHandOverDto handOver)
    {
        yield return "Not sent: " + Why(handOver.Reason) + ".";
        yield return "Post it yourself at " + RenderText.Shown(handOver.Link);
        foreach (var note in handOver.Notes ?? [])
        {
            yield return RenderText.Shown(note)!;
        }
    }

    private static string Why(FeedbackHandOverReason reason) => reason switch
    {
        FeedbackHandOverReason.NoAccount => "no connected account sends feedback",
        FeedbackHandOverReason.Refused => "the provider does not take feedback from this account for now",
        FeedbackHandOverReason.RequesterUnresolved => "the provider could not take this account as the one who asks",
        _ => "the provider could not make the request",
    };

    private static string Masked(FeedbackMaskedDto masked)
    {
        var counts = new (int Count, string One, string Many)[]
        {
            (masked.Machine, "name or folder of this machine", "names or folders of this machine"),
            (masked.Contacts, "contact", "contacts"),
            (masked.Companies, "company", "companies"),
            (masked.Emails, "email address", "email addresses"),
            (masked.Phones, "phone number", "phone numbers"),
            (masked.LinkedinAddresses, "LinkedIn address", "LinkedIn addresses"),
            (masked.Secrets, "secret", "secrets"),
        };
        var said = counts
            .Where(entry => entry.Count > 0)
            .Select(entry => entry.Count.ToString(CultureInfo.InvariantCulture) + " " + (entry.Count == 1 ? entry.One : entry.Many))
            .ToList();
        return said.Count == 0 ? "nothing" : string.Join(", ", said);
    }

    private static string Account(FeedbackAccountDto account)
    {
        var binding = account.Binding is null ? string.Empty : " " + RenderText.Shown(RenderText.Compact(account.Binding));
        return RenderText.Shown(account.Plugin) + " " + RenderText.Shown(account.PluginVersion) + binding;
    }
}
