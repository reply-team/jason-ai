using System.Text.Json.Nodes;

namespace Jason.Contracts.Api;

/// <summary>
/// <c>feedback.preview</c>: compose one item a person wants to send the team that makes Jason, mask it, and show it as it
/// would go. It sends nothing, and it works with no account.
/// </summary>
/// <param name="Kind"><c>problem</c>, <c>idea</c> or <c>question</c>.</param>
/// <param name="Title">One line saying what the item is about.</param>
/// <param name="Text">The item, as the agent wrote it with the person.</param>
/// <param name="Words">The person's own words, quoted as they said them; null where the item has none.</param>
/// <param name="Host">The agent host the person works in, where it is stated: one of the words of <see cref="Jason.Contracts.Hosts.AgentHosts.Vocabulary"/>.</param>
/// <param name="Plugin">With <paramref name="Binding"/>, another account to send under than the one the runtime chooses: a plugin that sends feedback.</param>
/// <param name="Binding">The binding of that account, as a route names it.</param>
/// <param name="Files">
/// The files the person named, each by its absolute path, in the order they named them: at most ten, each a file of 1 byte
/// to 25 MB, which go as they are, unmasked. The runtime reads what the file system says of each, and never opens one.
/// </param>
public sealed record FeedbackPreviewRequest(
    string? Kind,
    string? Title,
    string? Text,
    string? Words,
    string? Host,
    string? Plugin,
    JsonObject? Binding,
    IReadOnlyList<string?>? Files = null);

/// <summary>
/// One item as it would go, under the mark that sends exactly it: the kind, the title and the description the provider
/// would be handed, already masked; how much was masked of each kind; the facts the runtime added; the account it would go
/// under and the others it could, or, with none, the hand-over; and when the mark stops sending.
/// </summary>
/// <param name="Mark">What <c>feedback.send</c> names to send this item, and nothing but this item.</param>
/// <param name="Description">The text, the person's words and the facts line, as the provider would be handed them.</param>
/// <param name="Account">The account it goes under, or null where there is none and the item is handed over.</param>
/// <param name="Accounts">Every account it could go under, the chosen one first; empty where there is none.</param>
/// <param name="HandOver">Where the person posts it themselves, when it cannot be sent for them; null otherwise.</param>
/// <param name="Files">The files that go with the item, by base name and size, in the order given; empty where there are none.</param>
/// <param name="FilesMasked">
/// <c>false</c> where the item has files: each goes as it is, and nothing in it is masked. Null where there are none.
/// </param>
public sealed record FeedbackPreviewDto(
    string Mark,
    string Kind,
    string Title,
    string Description,
    FeedbackMaskedDto Masked,
    FeedbackFactsDto Facts,
    FeedbackAccountDto? Account,
    IReadOnlyList<FeedbackAccountDto> Accounts,
    FeedbackHandOverDto? HandOver,
    DateTimeOffset ExpiresAt,
    IReadOnlyList<FeedbackFileDto> Files,
    bool? FilesMasked);

/// <summary>A file that goes with an item: its base name, the last part of its path, and its size in bytes.</summary>
public sealed record FeedbackFileDto(string Name, long Size);

/// <summary>How many places of each kind the masking replaced, in the title, the text and the person's words together.</summary>
/// <param name="Machine">Names and directories of this machine and the account Jason runs as.</param>
/// <param name="Contacts">Contacts' names and their ways to be reached.</param>
/// <param name="Companies">Contacts' companies.</param>
/// <param name="Emails">Anybody else's email addresses.</param>
/// <param name="Phones">Anybody else's phone numbers.</param>
/// <param name="LinkedinAddresses">Anybody else's LinkedIn addresses.</param>
/// <param name="Secrets">Keys, tokens, passwords and private keys.</param>
public sealed record FeedbackMaskedDto(int Machine, int Contacts, int Companies, int Emails, int Phones, int LinkedinAddresses, int Secrets);

/// <summary>What the runtime adds to an item: its own version, the system, the plugin's version and the host where stated.</summary>
public sealed record FeedbackFactsDto(string JasonVersion, string Platform, string? Plugin, string? PluginVersion, string? Host);

/// <summary>An account an item can go under: the plugin, its version and name, and the binding a route names, with its identity.</summary>
public sealed record FeedbackAccountDto(string Plugin, string? PluginName, string PluginVersion, JsonObject? Binding, string BindingIdentity);

/// <summary>
/// An item handed to the person to post themselves, in public: why, the item as it would have gone, where to post it, that
/// the place is public, whether it asks for the file <c>jason doctor</c> writes, and what the person is told about it.
/// </summary>
public sealed record FeedbackHandOverDto(
    FeedbackHandOverReason Reason,
    string Title,
    string Description,
    string Place,
    string Link,
    bool Public,
    bool AsksForDoctorFile,
    IReadOnlyList<string> Notes);

/// <summary>
/// <c>feedback.send</c>: send the item a preview showed, by its mark, on the person's word. Sending it again makes no
/// second request: a mark that made one is answered with what it made.
/// </summary>
public sealed record FeedbackSendRequest(string? Mark, ActorRef? Actor, string? Reason);

/// <summary>
/// What became of an item: the request it made and the account it went under, or the hand-over; and what became of each of
/// its files, in the order the preview listed them, empty where it has none.
/// </summary>
public sealed record FeedbackSendDto(
    string Mark,
    FeedbackOutcome Outcome,
    FeedbackRequestDto? Request,
    FeedbackAccountDto? Account,
    FeedbackHandOverDto? HandOver,
    IReadOnlyList<FeedbackFileSentDto> Files);

/// <summary>A file of the item, by base name and size, and what became of it.</summary>
public sealed record FeedbackFileSentDto(string Name, long Size, FeedbackFileOutcome Outcome);

/// <summary>The request the provider made: its own id, which its email to the person names, where it stands, and when it was made.</summary>
public sealed record FeedbackRequestDto(string Id, string Status, DateTimeOffset CreatedAt);
