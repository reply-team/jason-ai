using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using Jason.Contracts;
using Jason.Contracts.Api;
using Jason.Contracts.Feedback;
using Jason.Contracts.Hosts;
using Jason.Contracts.Ids;
using Jason.Runtime.Domain;
using Jason.Runtime.Feedback.Masking;
using Jason.Runtime.Persistence;
using Jason.Runtime.Plugins.Registry;
using Jason.Runtime.Routing;

namespace Jason.Runtime.Feedback;

/// <summary>
/// A person's feedback on Jason: <c>feedback.preview</c> composes one item, masks it and shows it as it would go, sending
/// nothing; <c>feedback.send</c> sends exactly what a preview showed, by its mark, on the person's word.
/// </summary>
/// <remarks>
/// <para>
/// <b>The item.</b> The title, the text and the person's words are masked together, so one person reads as the same
/// <c>Contact-N</c> throughout; the description is the masked text, the person's words quoted under it, and a line of
/// facts the runtime adds after masking — its own version, the system, the plugin and its version, and the host where
/// stated, one of the agent hosts' fixed words — which are Jason's and never masked: nothing of that line is the agent's
/// free text.
/// </para>
/// <para>
/// <b>The account.</b> The global default route's account where its plugin sends feedback, else the first account a route
/// binds at one that does (<see cref="FeedbackAccounts"/>); the person may name another of them. With none, the preview
/// answers the hand-over: where the person posts the item themselves, in public.
/// </para>
/// </remarks>
public sealed class FeedbackService(
    FeedbackMaskingSource masking,
    FeedbackPreviews previews,
    FeedbackSender sender,
    RouteRegistry routes,
    PluginRegistry plugins,
    TimeProvider clock)
{
    public const string MarkPrefix = "fbk";

    public const int MaxReasonLength = 2000;

    /// <summary>
    /// The longest title, and the longest text and words together, read as written: far above what may go once masked,
    /// which a mark longer than the name it replaces can make of an item near its limit, so masking never reads a body it
    /// would refuse whatever it wrote.
    /// </summary>
    public const int MaxWrittenTitleLength = 4 * FeedbackContract.TitleMaxLength;

    /// <inheritdoc cref="MaxWrittenTitleLength"/>
    public const int MaxWrittenTextLength = 4 * FeedbackContract.DescriptionMaxLength;

    public async Task<FeedbackPreviewDto> PreviewAsync(FeedbackPreviewRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var errors = new ValidationErrors();
        var kind = request.Kind?.Trim();
        if (string.IsNullOrEmpty(kind))
        {
            errors.Add("kind", "required", "kind is required: problem, idea or question.");
        }
        else if (!FeedbackContract.Kinds.Contains(kind, StringComparer.Ordinal))
        {
            errors.Add("kind", "enum", "kind is problem, idea or question.");
        }

        var title = request.Title?.Trim();
        if (string.IsNullOrEmpty(title))
        {
            errors.Add("title", "required", "title is required: one line saying what the item is about.");
        }
        else if (title.Contains('\n', StringComparison.Ordinal) || title.Contains('\r', StringComparison.Ordinal))
        {
            errors.Add("title", "one_line", "title is one line.");
        }

        var text = request.Text?.Trim();
        if (string.IsNullOrEmpty(text))
        {
            errors.Add("text", "required", "text is required: the item, as the agent wrote it with the person.");
        }

        var words = string.IsNullOrWhiteSpace(request.Words) ? null : request.Words.Trim();
        string? host = null;
        if (!string.IsNullOrWhiteSpace(request.Host))
        {
            if (AgentHosts.Parse(request.Host) is { } stated)
            {
                host = AgentHosts.Word(stated);
            }
            else
            {
                errors.Add("host", "enum", $"host is the agent host the person works in, one of {AgentHosts.Vocabulary}, or absent where it is not one of them.");
            }
        }

        if (title is { Length: > MaxWrittenTitleLength })
        {
            errors.Add("title", "max_length", string.Create(CultureInfo.InvariantCulture, $"title is at most {FeedbackContract.TitleMaxLength} characters once masked, so one of more than {MaxWrittenTitleLength} as written is refused unread."));
        }

        if (!string.IsNullOrEmpty(text) && text.Length + (words?.Length ?? 0) > MaxWrittenTextLength)
        {
            errors.Add("text", "max_length", string.Create(CultureInfo.InvariantCulture, $"the text and the person's words are at most {FeedbackContract.DescriptionMaxLength} characters together once masked, so more than {MaxWrittenTextLength} as written are refused unread."));
        }

        if (request.Binding is not null && string.IsNullOrWhiteSpace(request.Plugin))
        {
            errors.Add("plugin", "required", "plugin is required with a binding: the two name an account together.");
        }

        var files = FeedbackFiles.Read(request.Files, errors);
        errors.ThrowIfAny();

        var accounts = FeedbackAccounts.Bound(routes.Snapshot, plugins.Snapshot);
        var account = Chosen(accounts, request.Plugin?.Trim(), request.Binding);

        var masker = await masking.CreateAsync(cancellationToken).ConfigureAwait(false);
        var scope = new MaskingScope();
        var maskedTitle = masker.Mask(title!, scope);
        var maskedText = masker.Mask(text!, scope);
        var maskedWords = words is null ? null : masker.Mask(words, scope);

        var facts = new FeedbackFactsDto(JasonVersion.Current, PublicRepository.Platform, account?.Plugin.Manifest.Id, account?.Plugin.Manifest.Version, host);
        var description = Compose(maskedText, maskedWords, facts);
        string[] parts = maskedWords is null ? [maskedTitle, maskedText] : [maskedTitle, maskedText, maskedWords];
        if (masker.StillFound(parts, scope.Written) is { Count: > 0 } found)
        {
            throw FeedbackErrors.Unmasked(found, atPreview: true);
        }

        if (maskedTitle.Length > FeedbackContract.TitleMaxLength)
        {
            errors.Add("title", "max_length", string.Create(CultureInfo.InvariantCulture, $"title is at most {FeedbackContract.TitleMaxLength} characters once masked."));
        }

        if (description.Length > FeedbackContract.DescriptionMaxLength)
        {
            errors.Add("text", "max_length", string.Create(CultureInfo.InvariantCulture, $"the text, the person's words and the facts are at most {FeedbackContract.DescriptionMaxLength} characters together once masked."));
        }

        errors.ThrowIfAny();

        var mark = PublicId.New(MarkPrefix);
        var expiresAt = clock.GetUtcNow() + FeedbackPreviews.Lifetime;
        var handOver = account is null ? HandOver(FeedbackHandOverReason.NoAccount, kind!, maskedTitle, description) : null;
        var item = new FeedbackItem(
            mark,
            kind!,
            maskedTitle,
            description,
            parts,
            scope.Written.ToHashSet(StringComparer.Ordinal),
            account?.ToDto(),
            account?.Binding,
            handOver,
            expiresAt,
            files,
            FeedbackFiles.Key(kind!, maskedTitle, description));
        previews.Add(item);

        return new FeedbackPreviewDto(
            mark,
            kind!,
            maskedTitle,
            description,
            Masked(scope.Counts),
            facts,
            item.Account,
            [.. accounts.OrderBy(other => other == account ? 0 : 1).Select(other => other.ToDto())],
            handOver,
            expiresAt,
            [.. files.Select(file => new FeedbackFileDto(file.Name, file.Size))],
            files.Count == 0 ? null : false);
    }

    public Task<FeedbackSendDto> SendAsync(FeedbackSendRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var actor = Person(request.Actor);
        var errors = new ValidationErrors();
        if (string.IsNullOrWhiteSpace(request.Mark))
        {
            errors.Add("mark", "required", "mark is required: the one a preview answered.");
        }

        if (request.Reason is { Length: > MaxReasonLength })
        {
            errors.Add("reason", "max_length", string.Create(CultureInfo.InvariantCulture, $"reason is at most {MaxReasonLength} characters."));
        }

        errors.ThrowIfAny();

        var slot = previews.Find(request.Mark!.Trim()) ?? throw FeedbackErrors.PreviewUnknown();
        return sender.SendAsync(slot, actor, string.IsNullOrWhiteSpace(request.Reason) ? null : request.Reason.Trim(), cancellationToken);
    }

    /// <summary>Where the person posts an item themselves, the item as it would have gone with it.</summary>
    internal static FeedbackHandOverDto HandOver(FeedbackHandOverReason reason, string kind, string title, string description)
    {
        var place = FeedbackHandOver.For(kind, JasonVersion.Current, PublicRepository.Platform);
        return new FeedbackHandOverDto(reason, title, description, place.Place, place.Link, Public: true, place.AsksForDoctorFile, place.Notes);
    }

    private static FeedbackAccount? Chosen(IReadOnlyList<FeedbackAccount> accounts, string? plugin, JsonObject? binding)
    {
        if (string.IsNullOrEmpty(plugin))
        {
            return accounts.Count > 0 ? accounts[0] : null;
        }

        var identity = BindingIdentity.Of(binding) ?? EventSource.NoBinding;
        return accounts.FirstOrDefault(account => account.Plugin.Manifest.Id == plugin && account.BindingIdentity == identity)
            ?? throw FeedbackErrors.AccountUnknown();
    }

    private static string Compose(string text, string? words, FeedbackFactsDto facts)
    {
        var description = new StringBuilder(text);
        if (words is not null)
        {
            description.Append("\n\nIn the person's words:\n");
            description.AppendJoin('\n', words.ReplaceLineEndings("\n").Split('\n').Select(line => line.Length == 0 ? ">" : "> " + line));
        }

        var line = new List<string> { "Jason " + facts.JasonVersion, facts.Platform };
        if (facts.Plugin is not null)
        {
            line.Add($"plugin {facts.Plugin} {facts.PluginVersion}");
        }

        if (facts.Host is not null)
        {
            line.Add("host " + facts.Host);
        }

        return description.Append("\n\n").AppendJoin(" | ", line).ToString();
    }

    private static FeedbackMaskedDto Masked(IReadOnlyDictionary<MaskKind, int> counts) =>
        new(
            counts.GetValueOrDefault(MaskKind.Machine),
            counts.GetValueOrDefault(MaskKind.Contact),
            counts.GetValueOrDefault(MaskKind.Company),
            counts.GetValueOrDefault(MaskKind.Email),
            counts.GetValueOrDefault(MaskKind.Phone),
            counts.GetValueOrDefault(MaskKind.LinkedIn),
            counts.GetValueOrDefault(MaskKind.Secret));

    private static ActorRef Person(ActorRef? claimed)
    {
        var actor = Actors.Resolve(claimed);
        if (actor.Type != ActorType.Human)
        {
            throw FeedbackErrors.NotHuman(actor.Type);
        }

        return string.IsNullOrWhiteSpace(actor.Id) ? throw FeedbackErrors.ActorRequired() : actor;
    }
}
