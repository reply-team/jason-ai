using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Jason.Contracts;
using Jason.Contracts.Api;
using Jason.Contracts.Feedback;
using Jason.Contracts.Hosts;
using Jason.Contracts.Ids;
using Jason.Contracts.Plugins;
using Jason.Runtime.Feedback;
using Jason.Runtime.Journal;
using Jason.Runtime.Persistence;
using Jason.Runtime.Routing;
using Microsoft.EntityFrameworkCore;

namespace Jason.Runtime.Tests.Feedback;

/// <summary>
/// A person's feedback over the API: the preview that masks an item and shows it as it would go, sending nothing, and the
/// send that hands exactly that item to the account's plugin once, on the person's word.
/// </summary>
public sealed class FeedbackServiceTests
{
    private const string Sender = FeedbackWorld.Sender;
    private const string Other = FeedbackWorld.Other;

    private static readonly DateTimeOffset Noon = new(2026, 12, 2, 12, 0, 0, TimeSpan.Zero);

    private static readonly object Ada = new { type = "human", id = "Ada" };

    private static readonly JsonObject Work = FeedbackWorld.Work;

    private static readonly JsonObject Home = FeedbackWorld.Home;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>
    /// Catches a preview that leaves a contact, their company, their address, a token, a secret value the installation holds
    /// for a plugin, under its configuration or in a variable granted to it, written with no name, or the home directory in
    /// the item, numbers one person twice, loses the person's words or the facts, joins the facts by anything but a plain ASCII bar
    /// (a middle dot is the bell on a Central European console), names the plugin without the word that says it is one
    /// (a bare "reply 0.21.0" reads as the Reply CLI's version), picks an account other than the first a route binds
    /// at a plugin that sends feedback, or records a send. That it asks the provider nothing is held on the real package, in
    /// <c>ReplyFeedbackSendTests</c>.
    /// </summary>
    [Fact]
    [Critical(Family.S3, "a feedback item leaves the machine with a contact, a secret or the home directory in it")]
    public async Task A_preview_masks_the_item_adds_the_facts_and_sends_nothing()
    {
        // Decomposed, as a variable copied from a file listing may be: the text is compared composed.
        const string Granted = "Marlo\u0301w-Tessellate-5503";
        await using var api = await StartAsync();
        var home = api.Resolve<Jason.Runtime.Harness.HarnessHome>().Directory;
        await ContactAsync(api, "Ines", "Okafor", "Brightline Capital", "ines@brightline.example");

        FeedbackPreviewDto preview;
        Environment.SetEnvironmentVariable(FeedbackWorld.GrantedVariable, Granted);
        try
        {
            preview = await api.PostOkAsync<FeedbackPreviewDto>(
                Operations.FeedbackPreview,
                new
                {
                    kind = "problem",
                    title = "Ines Okafor's enrolment failed",
                    text = $"Enrolling Ines at Brightline Capital failed; the CLI said token=ghp_{new string('a', 36)} and wrote {home}/notes.txt. Mail ines@brightline.example bounced. The plugin printed {FeedbackWorld.ConfiguredSecret} and {Granted}.",
                    words = "Ines never got the first email",
                    host = "claude_code",
                },
                Ct);
        }
        finally
        {
            Environment.SetEnvironmentVariable(FeedbackWorld.GrantedVariable, null);
        }

        Assert.StartsWith("fbk_", preview.Mark, StringComparison.Ordinal);
        Assert.Equal("problem", preview.Kind);
        Assert.Equal("Contact-1's enrolment failed", preview.Title);
        Assert.Contains("Enrolling Contact-1 at Company-1 failed; the CLI said token=[secret] and wrote ~/notes.txt. Mail [Contact-1 email] bounced. The plugin printed [secret] and [secret].", preview.Description, StringComparison.Ordinal);
        Assert.Contains("> Contact-1 never got the first email", preview.Description, StringComparison.Ordinal);
        Assert.EndsWith(
            $"\n\nJason {JasonVersion.Current} | {PublicRepository.Platform} | plugin {Sender} 1.0.0 | host claude_code", preview.Description, StringComparison.Ordinal);
        Assert.DoesNotContain("Okafor", preview.Description, StringComparison.Ordinal);
        Assert.DoesNotContain("Brightline", preview.Description, StringComparison.Ordinal);
        Assert.Equal(new FeedbackMaskedDto(Machine: 1, Contacts: 4, Companies: 1, Emails: 0, Phones: 0, LinkedinAddresses: 0, Secrets: 3), preview.Masked);
        Assert.Equal(new FeedbackFactsDto(JasonVersion.Current, PublicRepository.Platform, Sender, "1.0.0", "claude_code"), preview.Facts);
        Assert.Equal(Sender, preview.Account!.Plugin);
        Assert.Equal(BindingIdentity.Of(Work), preview.Account.BindingIdentity);
        Assert.Equal([BindingIdentity.Of(Work), BindingIdentity.Of(Home)], preview.Accounts.Select(account => account.BindingIdentity));
        Assert.Null(preview.HandOver);
        Assert.Equal(Noon.AddHours(24), preview.ExpiresAt);
        Assert.Equal(0, await SentLinesAsync(api));
    }

    /// <summary>
    /// Catches a host other than an agent host Jason knows — a sentence, the machine's name, a token — carried into the line
    /// of facts, which no check reads; an item far above what may go masked in full before it is refused; and a title
    /// counted otherwise than the provider counts it, in UTF-16 units, where an emoji is two.
    /// </summary>
    [Fact]
    public async Task A_preview_holds_the_item_to_what_may_go_counted_as_the_provider_counts_it()
    {
        await using var api = await StartAsync();
        const string Face = "\U0001F600";

        var token = "ghp" + "_" + string.Concat(Enumerable.Repeat("A1b2C3", 6));
        var host = await api.PostErrorAsync(Operations.FeedbackPreview, new { kind = "problem", title = "Campaign list hangs", text = "It waits.", host = "claude code" }, HttpStatusCode.BadRequest, Ct);
        var machine = await api.PostErrorAsync(Operations.FeedbackPreview, new { kind = "problem", title = "Campaign list hangs", text = "It waits.", host = "ada-thinkpad" }, HttpStatusCode.BadRequest, Ct);
        var secret = await api.PostErrorAsync(Operations.FeedbackPreview, new { kind = "problem", title = "Campaign list hangs", text = "It waits.", host = token }, HttpStatusCode.BadRequest, Ct);
        var title = await api.PostErrorAsync(Operations.FeedbackPreview, new { kind = "problem", title = new string('a', (4 * FeedbackContract.TitleMaxLength) + 1), text = "It waits." }, HttpStatusCode.BadRequest, Ct);
        var text = await api.PostErrorAsync(Operations.FeedbackPreview, new { kind = "problem", title = "Campaign list hangs", text = new string('a', 4 * FeedbackContract.DescriptionMaxLength), words = "It waits." }, HttpStatusCode.BadRequest, Ct);
        var atLimit = await api.PostOkAsync<FeedbackPreviewDto>(Operations.FeedbackPreview, new { kind = "idea", title = string.Concat(Enumerable.Repeat(Face, 127)) + "!", text = "More faces." }, Ct);
        var overLimit = await api.PostErrorAsync(Operations.FeedbackPreview, new { kind = "idea", title = string.Concat(Enumerable.Repeat(Face, 128)), text = "More faces." }, HttpStatusCode.BadRequest, Ct);

        Assert.Equal(("host", "enum"), Refused(host));
        Assert.Equal(("host", "enum"), Refused(machine));
        Assert.Equal(("host", "enum"), Refused(secret));
        Assert.Contains(AgentHosts.Vocabulary, Assert.Single(machine.Details!).Message, StringComparison.Ordinal);
        Assert.DoesNotContain("thinkpad", machine.Message + Assert.Single(machine.Details!).Message, StringComparison.Ordinal);
        Assert.DoesNotContain(token, secret.Message + Assert.Single(secret.Details!).Message, StringComparison.Ordinal);
        Assert.Equal(("title", "max_length"), Refused(title));
        Assert.Contains("as written", Assert.Single(title.Details!).Message, StringComparison.Ordinal);
        Assert.Equal(("text", "max_length"), Refused(text));
        Assert.Contains("as written", Assert.Single(text.Details!).Message, StringComparison.Ordinal);
        Assert.Equal(FeedbackContract.TitleMaxLength, atLimit.Title.Length);
        Assert.Equal(("title", "max_length"), Refused(overLimit));
        Assert.Contains("once masked", Assert.Single(overLimit.Details!).Message, StringComparison.Ordinal);

        static (string Field, string Code) Refused(ErrorBody error)
        {
            var detail = Assert.Single(error.Details!);
            return (detail.Field, detail.Code);
        }
    }

    /// <summary>
    /// Catches a preview that refuses when no account sends feedback, or that hands an item over without its masked text,
    /// its public place or the word that the place is public; and a hand-over that says nothing of the item's files, which
    /// the person then adds to the place themselves, or does not tell them that the files were never masked, so each is
    /// read first and a file the journal's entries went into is never added.
    /// </summary>
    [Fact]
    public async Task With_no_account_the_preview_and_the_send_hand_the_item_to_the_person()
    {
        await using var api = await StartAsync(routes: false);
        var mockup = FileOf(api, "mockup.png", 12);

        var preview = await api.PostOkAsync<FeedbackPreviewDto>(Operations.FeedbackPreview, new { kind = "idea", title = "A dark theme", text = "A dark theme for the desktop.", files = new[] { mockup } }, Ct);
        var sent = await api.PostOkAsync<FeedbackSendDto>(Operations.FeedbackSend, new { mark = preview.Mark, actor = Ada }, Ct);

        Assert.Null(preview.Account);
        Assert.Empty(preview.Accounts);
        var handOver = preview.HandOver!;
        Assert.Equal(FeedbackHandOverReason.NoAccount, handOver.Reason);
        Assert.Equal((preview.Title, preview.Description), (handOver.Title, handOver.Description));
        Assert.Equal((FeedbackHandOver.DiscussionsPlace, PublicRepository.Discussions, true), (handOver.Place, handOver.Link, handOver.Public));
        Assert.Equal([FeedbackHandOver.PublicNote, FeedbackHandOver.FilesNote], handOver.Notes);
        Assert.Equal(FeedbackOutcome.HandedOver, sent.Outcome);
        Assert.Equal(JsonSerializer.Serialize(handOver), JsonSerializer.Serialize(sent.HandOver));
        Assert.Null(sent.Request);
        Assert.Equal(new FeedbackFileSentDto("mockup.png", 12, FeedbackFileOutcome.NotAttached), Assert.Single(sent.Files));
        Assert.Equal(0, await SentLinesAsync(api));
    }

    /// <summary>
    /// Catches a preview that takes a file it should refuse — a relative path, which the runtime would read against a
    /// folder of its own choosing; one that is not there; a folder, or a link to one; an empty file, or a device, which
    /// says no size either and must not be called empty alone; one over 25 MB; the same file twice; more than ten —, a
    /// path holding a NUL, which no file system holds, answered as a failure of the runtime rather than refused by a rule,
    /// or a refusal that names the folder a file is in rather than its base name alone. And a preview that lists a file
    /// otherwise than by its base name and size, or that says nothing of its going unmasked.
    /// </summary>
    [Fact]
    public async Task A_preview_takes_files_by_absolute_path_and_names_each_by_its_base_name_alone()
    {
        const string Folder = "Quillfeather-drafts";
        await using var api = await StartAsync();
        var log = FileOf(api, Path.Combine(Folder, "campaign.log"), 5);
        var empty = FileOf(api, Path.Combine(Folder, "empty.txt"), 0);
        var large = FileOf(api, Path.Combine(Folder, "huge.bin"), FeedbackContract.MaxFileBytes + 1);
        var folder = Path.GetDirectoryName(log)!;
        var nested = Directory.CreateDirectory(Path.Combine(folder, "older")).FullName;
        List<(string Path, string? Refused)> rows =
        [
            (Path.Combine(Folder, "campaign.log"), "not_absolute"),
            (Path.Combine(folder, "gone.log"), "not_found"),
            (nested, "not_a_file"),
            (empty, "empty"),
            (large, "too_large"),
            (log, null),
            (log, "duplicate"),
            (Path.Combine(folder, "notes\0.txt"), "not_found"),
        ];
        if (LinkTo(Path.Combine(folder, "older-link"), nested) is { } linked)
        {
            rows.Add((linked, "not_a_file"));
        }

        if (!OperatingSystem.IsWindows())
        {
            rows.Add(("/dev/null", "empty"));
        }

        var preview = await api.PostOkAsync<FeedbackPreviewDto>(Operations.FeedbackPreview, new { kind = "problem", title = "Campaign list hangs", text = "It waits.", files = new[] { log } }, Ct);
        var plain = await PreviewAsync(api, "Campaign list hangs", "It waits.");
        var refused = await api.PostErrorAsync(
            Operations.FeedbackPreview,
            new { kind = "problem", title = "Campaign list hangs", text = "It waits.", files = rows.Select(row => row.Path).ToArray() },
            HttpStatusCode.BadRequest,
            Ct);
        var many = await api.PostErrorAsync(
            Operations.FeedbackPreview, new { kind = "problem", title = "Campaign list hangs", text = "It waits.", files = Enumerable.Repeat(log, FeedbackContract.MaxFiles + 1) }, HttpStatusCode.BadRequest, Ct);

        Assert.Equal(new FeedbackFileDto("campaign.log", 5), Assert.Single(preview.Files));
        Assert.False(preview.FilesMasked);
        Assert.Empty(plain.Files);
        Assert.Null(plain.FilesMasked);
        Assert.Equal(
            rows.Select((row, index) => (Field: $"files[{index}]", Code: row.Refused)).Where(row => row.Code is not null),
            refused.Details!.Select(detail => (detail.Field, (string?)detail.Code)));
        Assert.Contains("'gone.log'", refused.Details![1].Message, StringComparison.Ordinal);
        Assert.Contains("'huge.bin'", refused.Details![4].Message, StringComparison.Ordinal);
        Assert.All(refused.Details!.Where(detail => detail.Code == "empty"), detail => Assert.Contains("is not a regular file", detail.Message, StringComparison.Ordinal));
        Assert.DoesNotContain(Folder, refused.Message + string.Concat(refused.Details!.Select(detail => detail.Message)), StringComparison.Ordinal);
        Assert.Equal(("files", "too_many"), (Assert.Single(many.Details!).Field, many.Details![0].Code));
    }

    /// <summary>
    /// Catches a send that makes a request for an item whose file is no longer what the preview showed — grown, gone or
    /// turned into a folder —, a refusal of it that names the folder, a request made again for a file that did not go, an
    /// end of a file the provider gave lost or read otherwise, and a journal line without the counts or with a file's name.
    /// An answer whose files are not the item's, one by one in order, is outside the contract, so the mark is held as one
    /// that may have made its request.
    /// </summary>
    [Fact]
    public async Task A_send_reads_each_file_again_and_answers_what_became_of_each()
    {
        await using var api = await StartAsync();
        var invoker = api.Resolve<FakeFeedbackInvoker>();
        var log = FileOf(api, Path.Combine("Quillfeather-drafts", "campaign.log"), 5);
        var shot = FileOf(api, Path.Combine("Quillfeather-drafts", "screen.png"), 3);
        var grows = FileOf(api, Path.Combine("Quillfeather-drafts", "grows.log"), 4);
        var goes = FileOf(api, Path.Combine("Quillfeather-drafts", "goes.log"), 4);
        var turns = FileOf(api, Path.Combine("Quillfeather-drafts", "turns.log"), 4);
        var sent = await FilesPreviewAsync(api, "Campaign list hangs", log, shot);
        var changed = await FilesPreviewAsync(api, "Campaign list hangs again", grows);
        var gone = await FilesPreviewAsync(api, "Campaign list hangs at noon", goes);
        var folder = await FilesPreviewAsync(api, "Campaign list hangs at dusk", turns);
        var unread = await FilesPreviewAsync(api, "Campaign list hangs at night", log);
        File.AppendAllText(grows, "!");
        File.Delete(goes);
        File.Delete(turns);
        Directory.CreateDirectory(turns);

        invoker.Answer((request, _) => Task.FromResult(FakeFeedbackInvoker.MadeWith(request, "FB-5", FeedbackContract.Attached, FeedbackContract.NotAttached)));
        var first = await api.PostOkAsync<FeedbackSendDto>(Operations.FeedbackSend, new { mark = sent.Mark, actor = Ada }, Ct);
        var again = await api.PostOkAsync<FeedbackSendDto>(Operations.FeedbackSend, new { mark = sent.Mark, actor = Ada }, Ct);
        var stopped = await api.PostErrorAsync(Operations.FeedbackSend, new { mark = changed.Mark, actor = Ada }, HttpStatusCode.Conflict, Ct);
        var vanished = await api.PostErrorAsync(Operations.FeedbackSend, new { mark = gone.Mark, actor = Ada }, HttpStatusCode.Conflict, Ct);
        var turned = await api.PostErrorAsync(Operations.FeedbackSend, new { mark = folder.Mark, actor = Ada }, HttpStatusCode.Conflict, Ct);
        invoker.Answer(FakeFeedbackInvoker.Made("FB-6"));
        var outside = await api.PostErrorAsync(Operations.FeedbackSend, new { mark = unread.Mark, actor = Ada }, HttpStatusCode.BadGateway, Ct);

        Assert.Equal(("FB-5", FeedbackOutcome.Sent), (first.Request!.Id, first.Outcome));
        Assert.Equal(
            [new FeedbackFileSentDto("campaign.log", 5, FeedbackFileOutcome.Attached), new FeedbackFileSentDto("screen.png", 3, FeedbackFileOutcome.NotAttached)],
            first.Files);
        Assert.Equal(first.Files, again.Files);
        Assert.Equal(
            [(FeedbackErrors.FileChangedCode, true), (FeedbackErrors.FileChangedCode, true), (FeedbackErrors.FileChangedCode, true)],
            new[] { (stopped, "'grows.log'"), (vanished, "'goes.log'"), (turned, "'turns.log'") }.Select(end => (end.Item1.Code, end.Item1.Message.Contains(end.Item2, StringComparison.Ordinal))));
        Assert.DoesNotContain("Quillfeather", stopped.Message + vanished.Message + turned.Message, StringComparison.Ordinal);
        Assert.Equal(FeedbackContract.OutcomeUnknown, outside.Code);
        await using var db = Open(api);
        var line = Assert.Single(await db.Journal.AsNoTracking().Where(entry => entry.Kind == JournalKinds.FeedbackSent).ToListAsync(Ct));
        Assert.Equal(sent.Mark, line.Key);
        Assert.Equal((2, 1), ((int)line.New!["files"]!, (int)line.New["files_attached"]!));
        Assert.DoesNotContain("campaign.log", line.New.ToJsonString(), StringComparison.Ordinal);
    }

    /// <summary>
    /// Catches a send under another account than the preview named, a second request for a repeat — the provider's next
    /// answer would show it —, a journal line holding the item's words, or a repeat answered differently, or not known
    /// at all once as many later previews as the runtime holds have been made within the mark's day; a moment the
    /// provider gives with more digits of a second than .NET keeps, which the contract allows, not read; the item's
    /// subject, Jason, masked or refused because a contact is named so; and a preview refused, or the facts line
    /// masked, for what the runtime itself added after masking: the plugin's id, which a word of a contact's company
    /// may be. That the provider is handed exactly what the preview showed, once, is held on the real package, in
    /// <c>ReplyFeedbackSendTests</c>.
    /// </summary>
    [Fact]
    public async Task A_send_hands_over_exactly_what_the_preview_showed_and_a_repeat_makes_no_second_request()
    {
        await using var api = await StartAsync();
        await ContactAsync(api, "Jason", "Pike", "Sender Ceramics", "jason@pike.example");
        var preview = await PreviewAsync(api, "Campaign list hangs", "After an update, Jason hangs: jason campaign list waits and never answers.");

        api.Resolve<FakeFeedbackInvoker>().Answer(FakeFeedbackInvoker.Made("FB-1", createdAt: "2026-12-02T10:15:00.123456789Z"), FakeFeedbackInvoker.Made("FB-2"));

        var first = await api.PostOkAsync<FeedbackSendDto>(Operations.FeedbackSend, new { mark = preview.Mark, actor = Ada }, Ct);
        await PreviewsAsync(api, FeedbackPreviews.Capacity);
        var again = await api.PostOkAsync<FeedbackSendDto>(Operations.FeedbackSend, new { mark = preview.Mark, actor = Ada }, Ct);

        Assert.Contains("After an update, Jason hangs: jason campaign list waits", preview.Description, StringComparison.Ordinal);
        Assert.EndsWith($"\n\nJason {JasonVersion.Current} | {PublicRepository.Platform} | plugin {Sender} 1.0.0", preview.Description, StringComparison.Ordinal);
        Assert.Equal(FeedbackOutcome.Sent, first.Outcome);
        Assert.Equal(new FeedbackRequestDto("FB-1", "new", new DateTimeOffset(2026, 12, 2, 10, 15, 0, TimeSpan.Zero).AddMilliseconds(123)), first.Request);
        Assert.Equal(JsonSerializer.Serialize(preview.Account), JsonSerializer.Serialize(first.Account));
        Assert.Equal(first.Request, again.Request);
        Assert.Equal(first.Outcome, again.Outcome);

        await using var db = Open(api);
        var line = Assert.Single(await db.Journal.AsNoTracking().Where(entry => entry.Kind == JournalKinds.FeedbackSent).ToListAsync(Ct));
        Assert.Equal(preview.Mark, line.Key);
        Assert.Equal("Ada", line.ActorId);
        Assert.Equal("FB-1", (string?)line.New!["request"]);
        Assert.Equal(Sender, (string?)line.New["plugin"]);
        Assert.Equal(BindingIdentity.Of(Work), (string?)line.New["binding_identity"]);
        Assert.Equal(System.Text.Encoding.UTF8.GetByteCount(preview.Description), (long)line.New["description"]!["bytes"]!);
        Assert.DoesNotContain("never answers", line.New.ToJsonString(), StringComparison.Ordinal);
        Assert.DoesNotContain("hangs", line.New.ToJsonString(), StringComparison.Ordinal);
    }

    /// <summary>
    /// Catches a send of a text nobody previewed, of a preview past its day, or one made by anybody but a named person; and
    /// a refusal of a mark the runtime no longer knows that sends the session to preview again an item whose earlier send
    /// may have made a request, since that mark is forgotten too at a restart or at the end of its day.
    /// </summary>
    [Fact]
    [Critical(Family.S2, "a feedback item goes on no person's word, or one nobody was shown")]
    public async Task Only_a_person_sends_and_only_a_preview_of_this_runtime_within_its_day()
    {
        var clock = new FixedClock(Noon);
        await using var api = await StartAsync(clock: clock);
        var preview = await PreviewAsync(api, "Campaign list hangs", "It waits.");

        var unknown = await api.PostErrorAsync(Operations.FeedbackSend, new { mark = PublicId.New("fbk"), actor = Ada }, HttpStatusCode.NotFound, Ct);
        var role = await api.PostErrorAsync(Operations.FeedbackSend, new { mark = preview.Mark, actor = new { type = "role", id = "manager" } }, HttpStatusCode.BadRequest, Ct);
        clock.Advance(TimeSpan.FromHours(24) + TimeSpan.FromSeconds(1));
        var expired = await api.PostErrorAsync(Operations.FeedbackSend, new { mark = preview.Mark, actor = Ada }, HttpStatusCode.NotFound, Ct);

        Assert.Equal("feedback_preview_unknown", unknown.Code);
        Assert.Equal("feedback_not_human", role.Code);
        Assert.Equal("feedback_preview_unknown", expired.Code);
        Assert.Contains("unless a send of this mark may have made a request: that item is not sent again, by this mark or by a new preview.", expired.Message, StringComparison.Ordinal);
        Assert.Equal(0, await SentLinesAsync(api));
    }

    /// <summary>
    /// Catches a send that reads the contacts again, or checks the masking again, once the person was shown the item: a
    /// person added after the preview, and named in it, changes nothing of what goes, sent under an account or handed over
    /// with none, as the preview showed it. And a preview that gives a mark to an item its own check still finds something
    /// in. The check reads across a contact's or a company's mark and masking does not, so it finds what masking left in a
    /// few known ways: a name masking keeps word by word (two everyday words, as here, a company's words, a name of two
    /// letters) with another contact's name masked between its words; and a contact's name or company standing first in a
    /// secret's place, after which the check reads one word further than masking did. And a preview refused, or masked,
    /// for a word of a company's name the masking leaves: a command of Jason's the person ran.
    /// </summary>
    [Fact]
    public async Task A_contact_added_after_the_preview_changes_nothing_of_what_goes()
    {
        const string Title = "Rosalind's reply was lost";
        const string Text = "The reply from Rosalind Thackery never showed up.";
        await using var api = await StartAsync();
        await using var bare = await StartAsync(routes: false);
        var preview = await PreviewAsync(api, Title, Text);
        var handed = await PreviewAsync(bare, Title, Text);
        foreach (var runtime in new[] { api, bare })
        {
            await ContactAsync(runtime, "Rosalind", "Thackery", "Bramblewood Tiles", "rosalind@bramblewood.example");
        }

        var sent = await api.PostOkAsync<FeedbackSendDto>(Operations.FeedbackSend, new { mark = preview.Mark, actor = Ada }, Ct);
        var handedOver = await bare.PostOkAsync<FeedbackSendDto>(Operations.FeedbackSend, new { mark = handed.Mark, actor = Ada }, Ct);

        Assert.Contains("Rosalind Thackery", preview.Description, StringComparison.Ordinal);
        Assert.Equal(FeedbackOutcome.Sent, sent.Outcome);
        await using (var db = Open(api))
        {
            var line = Assert.Single(await db.Journal.AsNoTracking().Where(entry => entry.Kind == JournalKinds.FeedbackSent).ToListAsync(Ct));
            Assert.Equal(Digest(preview.Title), (string?)line.New!["title"]!["hash"]);
            Assert.Equal(Digest(preview.Description), (string?)line.New["description"]!["hash"]);
        }

        Assert.Equal(FeedbackOutcome.HandedOver, handedOver.Outcome);
        Assert.Equal((handed.Title, handed.Description), (handedOver.HandOver!.Title, handedOver.HandOver.Description));
        Assert.Contains("Rosalind Thackery", handedOver.HandOver.Description, StringComparison.Ordinal);

        await ContactAsync(api, "Rose", "Long", "Quarry Lane Glass", "rose@quarrylane.example");
        var (status, body) = await api.PostAsync(Operations.FeedbackPreview, new { kind = "problem", title = "Prices look wrong", text = "The price rose Rosalind Thackery long ago." }, Ct);

        Assert.Equal(HttpStatusCode.Conflict, status);
        var atPreview = JsonNode.Parse(body)!["error"]!;
        Assert.Equal("feedback_unmasked", (string?)atPreview["code"]);
        Assert.Contains("no mark is given", (string?)atPreview["message"], StringComparison.Ordinal);
        Assert.DoesNotContain("price", (string?)atPreview["message"], StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(FeedbackService.MarkPrefix + "_", body, StringComparison.Ordinal);

        // A word of a company's name written otherwise than the contact list writes it is the person's: the masking keeps
        // it and the check agrees, so the command they ran goes as they wrote it, under a mark.
        await ContactAsync(api, "Mara", "Vence", "Campaign Monitor", "mara@campaignmonitor.example");
        var command = await PreviewAsync(api, "jason campaign list hangs", "Since the import, jason campaign list hangs and never answers.");
        Assert.StartsWith(FeedbackService.MarkPrefix + "_", command.Mark, StringComparison.Ordinal);
        Assert.Equal("jason campaign list hangs", command.Title);
        Assert.StartsWith("Since the import, jason campaign list hangs and never answers.", command.Description, StringComparison.Ordinal);
        Assert.Equal(1, await SentLinesAsync(api));
    }

    /// <summary>
    /// Catches a refusal of the person read as an error rather than a hand-over, a hand-over without the item, or a code
    /// mapped to the wrong reason.
    /// </summary>
    [Theory]
    [InlineData(FeedbackContract.Refused, FailureClass.Permanent, FeedbackHandOverReason.Refused)]
    [InlineData(FeedbackContract.RequesterUnresolved, FailureClass.Permanent, FeedbackHandOverReason.RequesterUnresolved)]
    [InlineData(FeedbackContract.Failed, FailureClass.Permanent, FeedbackHandOverReason.SendFailed)]
    [InlineData("provider_something_new", FailureClass.Permanent, FeedbackHandOverReason.SendFailed)]
    public async Task A_provider_that_refuses_the_person_hands_the_item_over(string code, FailureClass failureClass, FeedbackHandOverReason reason)
    {
        await using var api = await StartAsync();
        var preview = await PreviewAsync(api, "Campaign list hangs", "It waits.");
        api.Resolve<FakeFeedbackInvoker>().Answer(FakeFeedbackInvoker.Failure(code, failureClass));

        var sent = await api.PostOkAsync<FeedbackSendDto>(Operations.FeedbackSend, new { mark = preview.Mark, actor = Ada }, Ct);

        Assert.Equal(FeedbackOutcome.HandedOver, sent.Outcome);
        Assert.Equal(reason, sent.HandOver!.Reason);
        Assert.Equal((preview.Title, preview.Description), (sent.HandOver.Title, sent.HandOver.Description));
        Assert.Equal(PublicRepository.ProblemFormUrl(JasonVersion.Current, PublicRepository.Platform), sent.HandOver.Link);
        Assert.True(sent.HandOver.AsksForDoctorFile);
        Assert.Null(sent.Request);
    }

    /// <summary>
    /// Catches a mark sent again after an end that may have made a request — the provider said it could not confirm one, or
    /// answered that it made one at a moment the contract allows and .NET cannot read, a leap second —, even after as many
    /// later previews as the runtime holds, or one kept from
    /// going again after an end that made none; a refusal that reads as if the runtime kept the item from going under any
    /// mark, where it keeps only this one, rather than telling the person not to send it by this mark or by a new preview,
    /// which may make a second request, and that the provider's email, said once, tells whether the first arrived; and a
    /// limit that does not say when the next may go, or says it in seconds rather than as a person reads a wait, or sooner
    /// than the provider's wait; and a wait of none said as one of 0 seconds.
    /// </summary>
    [Fact]
    public async Task A_mark_whose_request_may_have_been_made_is_never_sent_again_and_one_refused_for_a_limit_may_be()
    {
        await using var api = await StartAsync();
        var invoker = api.Resolve<FakeFeedbackInvoker>();
        var unsettled = await PreviewAsync(api, "Campaign list hangs", "It waits.");
        var limited = await PreviewAsync(api, "Campaign list hangs again", "It still waits.");
        var leap = await PreviewAsync(api, "Campaign list hangs at midnight", "It waits a second longer.");
        var busy = await PreviewAsync(api, "Campaign list hangs while busy", "It waits for nothing.");
        invoker.Answer(
            FakeFeedbackInvoker.Failure(FeedbackContract.OutcomeUnknown, FailureClass.Ambiguous),
            FakeFeedbackInvoker.Failure(FeedbackContract.LimitReached, FailureClass.Permanent, new JsonObject { [FeedbackContract.RetryAfterSeconds] = 86200 }));

        var unknown = await api.PostErrorAsync(Operations.FeedbackSend, new { mark = unsettled.Mark, actor = Ada }, HttpStatusCode.BadGateway, Ct);
        var spent = await api.PostErrorAsync(Operations.FeedbackSend, new { mark = unsettled.Mark, actor = Ada }, HttpStatusCode.Conflict, Ct);
        var limit = await api.PostErrorAsync(Operations.FeedbackSend, new { mark = limited.Mark, actor = Ada }, HttpStatusCode.TooManyRequests, Ct);
        var later = await api.PostOkAsync<FeedbackSendDto>(Operations.FeedbackSend, new { mark = limited.Mark, actor = Ada }, Ct);
        invoker.Answer(FakeFeedbackInvoker.Made("FB-9", createdAt: "2026-12-31T23:59:60Z"));
        var unread = await api.PostErrorAsync(Operations.FeedbackSend, new { mark = leap.Mark, actor = Ada }, HttpStatusCode.BadGateway, Ct);
        var unreadAgain = await api.PostErrorAsync(Operations.FeedbackSend, new { mark = leap.Mark, actor = Ada }, HttpStatusCode.Conflict, Ct);
        invoker.Answer(FakeFeedbackInvoker.Failure(FeedbackContract.Busy, FailureClass.Transient, new JsonObject { [FeedbackContract.RetryAfterSeconds] = 0 }));
        var noWait = await api.PostErrorAsync(Operations.FeedbackSend, new { mark = busy.Mark, actor = Ada }, HttpStatusCode.TooManyRequests, Ct);
        await PreviewsAsync(api, FeedbackPreviews.Capacity);
        var spentLater = await api.PostErrorAsync(Operations.FeedbackSend, new { mark = unsettled.Mark, actor = Ada }, HttpStatusCode.Conflict, Ct);
        var laterAgain = await api.PostOkAsync<FeedbackSendDto>(Operations.FeedbackSend, new { mark = limited.Mark, actor = Ada }, Ct);

        Assert.Equal((FeedbackContract.OutcomeUnknown, false), (unknown.Code, unknown.Retryable));
        Assert.Equal((FeedbackContract.OutcomeUnknown, false), (spent.Code, spent.Retryable));
        Assert.StartsWith("An earlier send of this mark may have made a request, so this send made none. ", spent.Message, StringComparison.Ordinal);
        foreach (var said in new[] { unknown.Message, spent.Message })
        {
            Assert.EndsWith(
                "Do not send this item again, by this mark or by a new preview: a new preview may make a second request. If the first request arrived, the provider's email says so.",
                said,
                StringComparison.Ordinal);
            Assert.Equal(1, Regex.Count(said, "email"));
            Assert.DoesNotContain("under this mark or another", said, StringComparison.Ordinal);
        }

        Assert.Equal((FeedbackContract.LimitReached, true), (limit.Code, limit.Retryable));
        Assert.EndsWith(" The next may go in 23 hours and 57 minutes.", limit.Message, StringComparison.Ordinal);
        Assert.Equal(FeedbackOutcome.Sent, later.Outcome);
        Assert.Equal((FeedbackContract.OutcomeUnknown, FeedbackContract.OutcomeUnknown), (unread.Code, unreadAgain.Code));
        Assert.Equal((FeedbackContract.Busy, "the provider said no"), (noWait.Code, noWait.Message));
        Assert.Equal(FeedbackContract.OutcomeUnknown, spentLater.Code);
        Assert.Equal(later.Request, laterAgain.Request);
        await using var db = Open(api);
        Assert.Equal([limited.Mark], await db.Journal.AsNoTracking().Where(entry => entry.Kind == JournalKinds.FeedbackSent).Select(entry => entry.Key).ToListAsync(Ct));
    }

    /// <summary>
    /// Catches an account a person names that is ignored, or one accepted that no route binds at a plugin that sends
    /// feedback.
    /// </summary>
    [Fact]
    public async Task A_person_may_name_another_account_that_sends_feedback_and_no_other()
    {
        await using var api = await StartAsync();

        var named = await api.PostOkAsync<FeedbackPreviewDto>(
            Operations.FeedbackPreview, new { kind = "question", title = "Where are campaigns kept?", text = "Where?", plugin = Sender, binding = Home }, Ct);
        var unknown = await api.PostErrorAsync(
            Operations.FeedbackPreview, new { kind = "question", title = "Where?", text = "Where?", plugin = Other, binding = Work }, HttpStatusCode.BadRequest, Ct);
        var sent = await api.PostOkAsync<FeedbackSendDto>(Operations.FeedbackSend, new { mark = named.Mark, actor = Ada }, Ct);

        Assert.Equal(BindingIdentity.Of(Home), named.Account!.BindingIdentity);
        Assert.Equal("feedback_account_unknown", unknown.Code);
        Assert.Equal(BindingIdentity.Of(Home), sent.Account!.BindingIdentity);
        Assert.True(JsonNode.DeepEquals(Home, sent.Account.Binding));
        await using var db = Open(api);
        var line = Assert.Single(await db.Journal.AsNoTracking().Where(entry => entry.Kind == JournalKinds.FeedbackSent).ToListAsync(Ct));
        Assert.Equal(BindingIdentity.Of(Home), (string?)line.New!["binding_identity"]);
    }

    /// <summary>
    /// Catches a send that dies with the request that started it: the caller gives up while the provider is still making
    /// the request, the send runs to its end, and the next send of the mark is answered from it with no second request. And
    /// catches that next send answered from it before the first send's journal line is written.
    /// </summary>
    [Fact]
    public async Task A_send_runs_to_its_end_when_the_caller_gives_up()
    {
        await using var api = await StartAsync();
        var invoker = api.Resolve<FakeFeedbackInvoker>();
        var preview = await PreviewAsync(api, "Campaign list hangs", "It waits.");
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        invoker.Answer(async (_, ct) =>
        {
            started.SetResult();
            await release.Task.WaitAsync(ct);
            return FakeFeedbackInvoker.Made("FB-77");
        });

        using (var gaveUp = CancellationTokenSource.CreateLinkedTokenSource(Ct))
        {
            var send = api.PostAsync(Operations.FeedbackSend, new { mark = preview.Mark, actor = Ada }, gaveUp.Token);
            await started.Task.WaitAsync(Ct);
            await gaveUp.CancelAsync();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => send);
        }

        release.SetResult();
        var after = await api.PostOkAsync<FeedbackSendDto>(Operations.FeedbackSend, new { mark = preview.Mark, actor = Ada }, Ct);

        Assert.Equal("FB-77", after.Request!.Id);
        Assert.Equal(1, await SentLinesAsync(api));
    }

    /// <summary>
    /// Catches what a person typed reaching the runtime's log: a request line names the operation and never the body, and
    /// nothing the feedback operations write names the item.
    /// </summary>
    [Fact]
    [Critical(Family.B3, "a feedback item's words reach the log")]
    public async Task An_item_s_words_never_reach_the_log()
    {
        const string Title = "Quillfeather heron sketch";
        const string Words = "the heron drawing vanished from every draft";
        await using var api = await StartAsync();

        var preview = await api.PostOkAsync<FeedbackPreviewDto>(Operations.FeedbackPreview, new { kind = "problem", title = Title, text = Words, words = Words }, Ct);
        await api.PostOkAsync<FeedbackSendDto>(Operations.FeedbackSend, new { mark = preview.Mark, actor = Ada }, Ct);
        await api.PostErrorAsync(Operations.FeedbackPreview, new { kind = "praise", title = Title, text = Words }, HttpStatusCode.BadRequest, Ct);

        await api.Runtime.StopAsync();
        var log = string.Join('\n', Directory.GetFiles(api.Paths.LogsDirectory, "*", SearchOption.AllDirectories).SelectMany(File.ReadAllLines));

        Assert.Contains(Operations.Route(Operations.FeedbackSend), log, StringComparison.Ordinal);
        Assert.DoesNotContain("heron", log, StringComparison.Ordinal);
    }

    private static Task<FeedbackPreviewDto> PreviewAsync(RuntimeApiFixture api, string title, string text) =>
        api.PostOkAsync<FeedbackPreviewDto>(Operations.FeedbackPreview, new { kind = "problem", title, text }, Ct);

    /// <summary>As many previews of other items, one after another, as <paramref name="count"/> says.</summary>
    private static async Task PreviewsAsync(RuntimeApiFixture api, int count)
    {
        for (var other = 0; other < count; other++)
        {
            await PreviewAsync(api, $"Campaign list hangs, take {other}", "It waits.");
        }
    }

    private static Task<FeedbackPreviewDto> FilesPreviewAsync(RuntimeApiFixture api, string title, params string[] files) =>
        api.PostOkAsync<FeedbackPreviewDto>(Operations.FeedbackPreview, new { kind = "problem", title, text = "It waits.", files }, Ct);

    /// <summary>A link at <paramref name="link"/> to the folder <paramref name="target"/>, or null where Windows refuses this account a link.</summary>
    private static string? LinkTo(string link, string target)
    {
        try
        {
            return Directory.CreateSymbolicLink(link, target).FullName;
        }
        catch (IOException refused) when (OperatingSystem.IsWindows() && refused.HResult == unchecked((int)0x80070522))
        {
            return null;
        }
    }

    /// <summary>A file of <paramref name="size"/> bytes under the test's own data directory, by its absolute path.</summary>
    private static string FileOf(RuntimeApiFixture api, string relative, long size)
    {
        var path = Path.Combine(api.Paths.Root, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using var stream = new FileStream(path, FileMode.Create, FileAccess.Write);
        stream.SetLength(size);
        return path;
    }

    private static Task<ContactDto> ContactAsync(RuntimeApiFixture api, string first, string last, string company, string email) =>
        api.PostOkAsync<ContactDto>(
            Operations.ContactCreate,
            new { first_name = first, last_name = last, company, channels = new[] { new { channel = "email", value = email } }, actor = Ada },
            Ct);

    private static Task<RuntimeApiFixture> StartAsync(bool routes = true, FixedClock? clock = null) =>
        FeedbackWorld.StartAsync(clock ?? new FixedClock(Noon), Ct, routes);

    private static JasonDbContext Open(RuntimeApiFixture api) => new(JasonDbContext.CreateOptions(api.Paths.DatabaseFile));

    /// <summary>A text as a <c>feedback_sent</c> line names it: the SHA-256 of its UTF-8, in lowercase hex.</summary>
    private static string Digest(string text) =>
        "sha256:" + Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(text)));

    /// <summary>How many sends the journal recorded: one line for each request a provider made.</summary>
    private static async Task<int> SentLinesAsync(RuntimeApiFixture api)
    {
        await using var db = Open(api);
        return await db.Journal.CountAsync(entry => entry.Kind == JournalKinds.FeedbackSent, Ct);
    }
}
