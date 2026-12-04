using System.Globalization;
using Jason.Contracts.Api;

namespace Jason.Cli.Human;

/// <summary>How an item of feedback reads to a person: the item as it would go, and what became of it.</summary>
public static class FeedbackRenderers
{
    private const int Label = 13;

    /// <summary>
    /// The item whole, as the provider would be handed it — the title, then the description line by line — what was
    /// masked, the account it goes under, each other one it could and how to name one, and the mark that sends it, or, with
    /// no account, where the person posts it.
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
        lines.Add(string.Empty.PadRight(Label) + "A nickname or a misspelling of a name is not recognised.");
        if (preview.Files is { Count: > 0 } files)
        {
            lines.Add("Files:");
            lines.AddRange(files.Select(file => "  " + Named(file.Name, file.Size)));
            lines.Add("The files go as they are: nothing in them is masked.");
        }

        if (preview.Account is { } account)
        {
            lines.Add("Account:".PadRight(Label) + Account(account));
            var others = (preview.Accounts ?? [])
                .Where(other => other.Plugin != account.Plugin || other.BindingIdentity != account.BindingIdentity)
                .ToList();
            if (others.Count > 0)
            {
                lines.AddRange(others.Select((other, index) => (index == 0 ? "Also:" : string.Empty).PadRight(Label) + Account(other)));
                lines.Add("To send it under another, preview it again naming that account, for example: " + Naming(others[0]));
            }

            lines.Add("Mark:".PadRight(Label) + preview.Mark + ", until " + RenderText.Moment(preview.ExpiresAt));
            lines.Add($"Nothing is sent yet. On the person's word: jason feedback send {preview.Mark} --reason 'the person said to send the item shown'");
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

            if (sent.Files is { Count: > 0 } files)
            {
                lines.Add("Files:");
                lines.AddRange(files.Select(file => "  " + Named(file.Name, file.Size) + ": " + Became(file.Outcome)));
                if (files.Any(file => file.Outcome != FeedbackFileOutcome.Attached))
                {
                    lines.Add("The request stands without what did not go, and the item is not sent again for it.");
                }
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
        if (sent.Files is { Count: > 0 } handedFiles)
        {
            handed.Add("Add its files there yourself:");
            handed.AddRange(handedFiles.Select(file => "  " + Named(file.Name, file.Size)));
        }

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

    private static string Became(FeedbackFileOutcome outcome) => outcome switch
    {
        FeedbackFileOutcome.Attached => "attached",
        FeedbackFileOutcome.NotAttached => "not attached",
        _ => "may have been attached; not tried again",
    };

    /// <summary>A file by its base name and its size, in the unit a person reads it in.</summary>
    private static string Named(string? name, long size)
    {
        const double Kilobyte = 1024;
        const double Megabyte = 1024 * 1024;
        var said = size switch
        {
            1 => "1 byte",
            < 1024 => size.ToString(CultureInfo.InvariantCulture) + " bytes",
            < 1024 * 1024 => (size / Kilobyte).ToString("0.#", CultureInfo.InvariantCulture) + " KB",
            _ => (size / Megabyte).ToString("0.#", CultureInfo.InvariantCulture) + " MB",
        };
        return RenderText.Shown(name) + " (" + said + ")";
    }

    /// <summary>
    /// Each kind by the places it was replaced in, which is what the runtime counts: one contact named twice is two places,
    /// and so is a contact's name with their address.
    /// </summary>
    private static string Masked(FeedbackMaskedDto masked)
    {
        var counts = new (int Count, string One, string Many)[]
        {
            (masked.Machine, "a name or folder of this machine", "names or folders of this machine"),
            (masked.Contacts, "a contact", "contacts"),
            (masked.Companies, "a company", "companies"),
            (masked.Emails, "an email address", "email addresses"),
            (masked.Phones, "a phone number", "phone numbers"),
            (masked.LinkedinAddresses, "a LinkedIn address", "LinkedIn addresses"),
            (masked.Secrets, "a secret", "secrets"),
        };
        var said = counts
            .Where(entry => entry.Count > 0)
            .Select((entry, index) => (entry.Count == 1 ? entry.One : entry.Many) + " in " + entry.Count.ToString(CultureInfo.InvariantCulture)
                + (index > 0 ? string.Empty : entry.Count == 1 ? " place" : " places"))
            .ToList();
        return said.Count == 0 ? "nothing" : string.Join(", ", said);
    }

    private static string Account(FeedbackAccountDto account)
    {
        var binding = account.Binding is null ? string.Empty : " " + RenderText.Shown(RenderText.Compact(account.Binding));
        return RenderText.Shown(account.Plugin) + " " + RenderText.Shown(account.PluginVersion) + binding;
    }

    /// <summary>The options of <c>jason feedback preview</c> that name this account, as a POSIX shell takes them.</summary>
    private static string Naming(FeedbackAccountDto account)
    {
        var binding = account.Binding is null ? string.Empty : " --binding '" + RenderText.Shown(RenderText.Compact(account.Binding)) + "'";
        return "--plugin " + RenderText.Shown(account.Plugin) + binding;
    }
}
