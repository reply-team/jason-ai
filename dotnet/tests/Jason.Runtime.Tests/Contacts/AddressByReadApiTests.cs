using System.Net;
using System.Text.Json.Nodes;
using Jason.Cli;
using Jason.Contracts.Api;
using Jason.Contracts.Ids;
using Jason.Runtime.Persistence;
using Jason.Runtime.Tests.Replies;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static Jason.Runtime.Tests.Replies.ConversationReads;

namespace Jason.Runtime.Tests.Contacts;

/// <summary>
/// The contact list and the do-not-contact register asked by a read, and an entry lifted by its id, over the API and typed
/// on the command line against a running runtime: what each answers, what each refuses, and what neither an answer that
/// refuses nor the runtime's log ever repeats.
/// </summary>
public class AddressByReadApiTests
{
    /// <summary>Who wrote the letter: a text found nowhere else, so an answer or a log that repeats it is noticed.</summary>
    private const string Writer = "letter-from-7a20";

    private const string Address = Writer + "@example.test";

    /// <summary>The rest of the letter, as <see cref="Page"/> and <see cref="Message"/> write it.</summary>
    private static readonly string[] Letter = [Writer, "Marta Example", "Thursday at 10", "r1@mail.example.test", InThread];

    private static readonly DateTimeOffset Noon = new(2026, 9, 14, 12, 0, 0, TimeSpan.Zero);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>
    /// Every reason a read gives no address, for the list and for the register: a 400 with a code of its own over the API, and
    /// on the command line the same answer printed whole with exit 1. Nothing is written.
    /// </summary>
    [Fact]
    public async Task Each_refusal_of_a_read_has_its_code_writes_nothing_and_says_nothing_of_the_letter()
    {
        await using var api = await RuntimeApiFixture.StartAsync(Ct, clock: new FixedClock(Noon));
        var refusals = new List<(string Read, string Code)> { (PublicId.New("wi"), "read_not_a_conversation") };
        await using (var scope = api.Resolve<IServiceScopeFactory>().CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<JasonDbContext>();
            var campaign = await OptOutRegisterTests.CampaignAsync(db);
            var running = Asked(campaign);
            running.Status = WorkItemStatus.Processing;
            running.Result = PageFrom("email", Address);
            db.WorkItems.Add(running);
            await db.SaveChangesAsync(Ct);
            var more = PageFrom("email", Address);
            more["has_more"] = true;

            refusals.Add((running.PublicId, "read_not_succeeded"));
            refusals.Add(((await SucceededAsync(db, campaign, more)).PublicId, "read_not_whole"));
            refusals.Add(((await SucceededAsync(db, campaign, Page(Message("outbound", SentAt, from: Address)))).PublicId, "read_names_no_reply"));
            refusals.Add(((await SucceededAsync(db, campaign, PageFrom("email", Writer + " Example"))).PublicId, "read_names_no_address"));
            refusals.Add(((await SucceededAsync(db, campaign, PageFrom("linkedin", Writer))).PublicId, "read_names_no_address"));
            refusals.Add(((await SucceededAsync(db, campaign, PageFrom("other", Address))).PublicId, "read_names_no_address"));
            refusals.Add(((await SucceededAsync(db, campaign, PageFrom("email", null))).PublicId, "read_names_no_address"));
        }

        var before = await RowsAsync(api);
        foreach (var (read, code) in refusals)
        {
            foreach (var (operation, typed) in ((string, string[])[])[(Operations.ContactList, ["contact", "list"]), (Operations.SuppressionAdd, ["suppression", "add"])])
            {
                var refused = await api.PostErrorAsync(operation, new { read }, HttpStatusCode.BadRequest, Ct);
                var (exit, output) = await CliAsync(api, [.. typed, "--read", read]);

                Assert.Equal((code, false), (refused.Code, refused.Retryable));
                Assert.Equal(ExitCodes.ApiError, exit);
                var printed = JsonNode.Parse(output)!["error"]!;
                Assert.Equal((code, refused.Message), ((string?)printed["code"], (string?)printed["message"]));
                AssertSaysNothingOfTheLetter(refused.Message + output);
            }
        }

        Assert.Equal(before, await RowsAsync(api));
        AssertSaysNothingOfTheLetter(await LogsAsync(api, Operations.ContactList, Operations.SuppressionAdd));
    }

    /// <summary>
    /// What names the same thing twice is a 400 at the field that names it alone, and an entry nobody holds a 404; the command
    /// line refuses the first itself, before any request, which its own tests hold.
    /// </summary>
    [Fact]
    public async Task A_read_or_an_entry_beside_another_name_is_refused_at_its_field_and_an_unknown_entry_is_not_found()
    {
        await using var api = await RuntimeApiFixture.StartAsync(Ct, clock: new FixedClock(Noon));
        var read = await ReadAsync(api);
        var entry = (await api.PostOkAsync<SuppressionDto>(Operations.SuppressionAdd, new { read }, Ct)).Id;
        var before = await RowsAsync(api);
        const string reason = "asked again";

        (string Operation, object Body, string Field)[] twice =
        [
            (Operations.ContactList, new { read, channel = "email" }, "read"),
            (Operations.ContactList, new { read, channel = "email", value = Address }, "read"),
            (Operations.ContactList, new { read, query = Writer }, "read"),
            (Operations.ContactList, new { read, channel = string.Empty }, "read"),
            (Operations.ContactList, new { read, value = string.Empty }, "read"),
            (Operations.ContactList, new { read, query = string.Empty }, "read"),
            (Operations.SuppressionAdd, new { read, channel = "email" }, "read"),
            (Operations.SuppressionAdd, new { read, value = Address }, "read"),
            (Operations.SuppressionRemove, new { entry_id = entry, channel = "email", reason }, "entry_id"),
            (Operations.SuppressionRemove, new { entry_id = entry, value = Address, reason }, "entry_id"),
        ];
        foreach (var (operation, body, field) in twice)
        {
            var (status, text) = await api.PostAsync(operation, body, Ct);
            Assert.Equal(HttpStatusCode.BadRequest, status);
            var error = JsonNode.Parse(text)!["error"]!;
            var detail = Assert.Single(error["details"]!.AsArray())!;
            Assert.Equal(("validation_failed", field, "conflict"), ((string?)error["code"], (string?)detail["field"], (string?)detail["code"]));
            AssertSaysNothingOfTheLetter(text);
        }

        var summary = await api.PostErrorAsync(Operations.ContactList, new { read, summary = "waiting" }, HttpStatusCode.BadRequest, Ct);
        Assert.Equal(("summary", "invalid"), (Assert.Single(summary.Details!).Field, summary.Details![0].Code));
        var unknown = await api.PostErrorAsync(Operations.SuppressionRemove, new { entry_id = PublicId.New("sup"), reason }, HttpStatusCode.NotFound, Ct);
        Assert.Equal(("suppression_not_found", false), (unknown.Code, unknown.Retryable));
        var (exit, output) = await CliAsync(api, "suppression", "remove", "--entry", PublicId.New("sup"), "--reason", reason, "--actor", "human:ada");
        Assert.Equal((ExitCodes.ApiError, "suppression_not_found"), (exit, (string?)JsonNode.Parse(output)!["error"]!["code"]));
        Assert.Equal(before, await RowsAsync(api));
    }

    /// <summary>
    /// A blank read or entry is refused on the command line too, and never taken for one left out, which would list
    /// everybody as the people who hold the address.
    /// </summary>
    [Fact]
    public async Task A_blank_read_or_entry_typed_on_the_command_line_is_refused()
    {
        await using var api = await RuntimeApiFixture.StartAsync(Ct, clock: new FixedClock(Noon));
        await api.PostOkAsync<ContactDto>(Operations.ContactCreate, new { first_name = "Marta" }, Ct);

        foreach (var (field, typed) in ((string, string[])[])
            [("read", ["contact", "list", "--read", ""]), ("read", ["suppression", "add", "--read", " "]), ("entry_id", ["suppression", "remove", "--entry", "", "--reason", "asked again", "--actor", "human:ada"])])
        {
            var (exit, output) = await CliAsync(api, typed);

            Assert.Equal(ExitCodes.ApiError, exit);
            var detail = Assert.Single(JsonNode.Parse(output)!["error"]!["details"]!.AsArray())!;
            Assert.Equal((field, "invalid"), ((string?)detail["field"], (string?)detail["code"]));
        }
    }

    /// <summary>
    /// Only a read left out leaves the list to everybody. One given as null, as a program passes on what holds no read, is
    /// refused at its field as a blank one is, alone and beside what else a list takes.
    /// </summary>
    [Fact]
    public async Task A_list_given_no_read_where_one_is_named_is_refused_and_not_answered_with_everybody()
    {
        await using var api = await RuntimeApiFixture.StartAsync(Ct, clock: new FixedClock(Noon));
        await api.PostOkAsync<ContactDto>(Operations.ContactCreate, new { first_name = "Marta" }, Ct);

        foreach (var body in (object[])[new { read = (string?)null }, new { read = string.Empty }, new { read = (string?)null, limit = 1 }, new { read = (string?)null, channel = "email" }])
        {
            var refused = await api.PostErrorAsync(Operations.ContactList, body, HttpStatusCode.BadRequest, Ct);
            var detail = Assert.Single(refused.Details!);
            Assert.Equal(("validation_failed", "read", "invalid"), (refused.Code, detail.Field, detail.Code));
        }

        Assert.Single((await api.PostOkAsync<Page<ContactDto>>(Operations.ContactList, new { limit = 1 }, Ct)).Items);
    }

    /// <summary>
    /// The way a role walks it: who holds the address the reply came from, then the stop, said twice, then its lift by the
    /// entry's id. Each answer is the one the channel and the value give, and the log says which operations ran and nothing
    /// of the address.
    /// </summary>
    [Fact]
    public async Task The_people_the_stop_and_its_lift_are_reached_by_the_read_and_the_entry_alone()
    {
        await using var api = await RuntimeApiFixture.StartAsync(Ct, clock: new FixedClock(Noon));
        var read = await ReadAsync(api);

        var nobody = await OkAsync(api, "contact", "list", "--read", read);
        var held = await api.PostOkAsync<ContactDto>(Operations.ContactCreate, new { first_name = "Marta", channels = new[] { new { channel = "email", value = Address } } }, Ct);
        var holders = await OkAsync(api, "contact", "list", "--read", read, "--include-archived");
        var first = await OkAsync(api, "suppression", "add", "--read", read, "--reason", "replied asking to be taken off the list");
        var again = await OkAsync(api, "suppression", "add", "--read", read, "--reason", "asked twice");
        var listed = await OkAsync(api, "suppression", "list", "--channel", "email", "--value", Address);
        var lifted = await OkAsync(api, "suppression", "remove", "--entry", (string)first["id"]!, "--reason", "asked to hear from us again", "--actor", "human:ada");
        var after = await OkAsync(api, "suppression", "list");

        Assert.Empty(nobody["items"]!.AsArray());
        Assert.Equal(held.Id, (string?)Assert.Single(holders["items"]!.AsArray())!["id"]);
        Assert.Equal(("email", Address, "replied asking to be taken off the list"), ((string?)first["channel"], (string?)first["value"], (string?)first["reason"]));
        Assert.Equal(first.ToJsonString(), again.ToJsonString());
        Assert.Equal(first.ToJsonString(), Assert.Single(listed["items"]!.AsArray())!.ToJsonString());
        Assert.Equal($$"""{"channel":"email","value":"{{Address}}","removed":true}""", lifted.ToJsonString());
        Assert.Empty(after["items"]!.AsArray());

        AssertSaysNothingOfTheLetter(await LogsAsync(api, Operations.ContactList, Operations.SuppressionAdd, Operations.SuppressionRemove));
    }

    /// <summary>The exchanges a consumer renders: the people a read finds, its stop, and the stop lifted by the entry's id.</summary>
    [Fact]
    public async Task The_exchanges_are_recorded()
    {
        await using var api = await RuntimeApiFixture.StartAsync(Ct, clock: new FixedClock(Noon));
        string read;
        await using (var scope = api.Resolve<IServiceScopeFactory>().CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<JasonDbContext>();
            await OptOutRegisterTests.ContactAsync(db, "cnt_01K52JR000000000000000000A", ("email", "marta@example.test"), ("phone", "+15555550100"));
            read = (await SucceededAsync(db, await OptOutRegisterTests.CampaignAsync(db))).PublicId;
        }

        var role = new { type = "role", id = "responder" };
        var people = await api.RecordAsync<Page<ContactDto>>(Operations.ContactList, "by-read", new { read }, Ct);
        var stop = await api.RecordAsync<SuppressionDto>(Operations.SuppressionAdd, "by-read", new { read, reason = "Replied asking to be taken off the list.", actor = role }, Ct);
        var lift = await api.RecordAsync<SuppressionRemovedDto>(
            Operations.SuppressionRemove, "by-entry", new { entry_id = stop.Id, reason = "Asked to hear from us again.", actor = new { type = "human", id = "ada" } }, Ct);

        Assert.Equal("Marta", Assert.Single(people.Items).FirstName);
        Assert.Equal(("email", "marta@example.test"), (stop.Channel, stop.Value));
        Assert.Equal(new SuppressionRemovedDto("email", "marta@example.test", true), lift);
    }

    private static void AssertSaysNothingOfTheLetter(string text) =>
        Assert.All(Letter, word => Assert.DoesNotContain(word, text, StringComparison.OrdinalIgnoreCase));

    /// <summary>A read of a thread that ends with a letter from <see cref="Address"/>, in a campaign of its own.</summary>
    private static async Task<string> ReadAsync(RuntimeApiFixture api)
    {
        await using var scope = api.Resolve<IServiceScopeFactory>().CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<JasonDbContext>();
        return (await SucceededAsync(db, await OptOutRegisterTests.CampaignAsync(db), PageFrom("email", Address))).PublicId;
    }

    /// <summary>How many lines and register entries there are: what a stop or its lift writes.</summary>
    private static async Task<(int Lines, int Entries)> RowsAsync(RuntimeApiFixture api)
    {
        await using var scope = api.Resolve<IServiceScopeFactory>().CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<JasonDbContext>();
        return (await db.Journal.CountAsync(Ct), await db.Suppressions.CountAsync(Ct));
    }

    /// <summary>Everything the runtime logged, which names each of these operations: stopping it flushes and closes the file.</summary>
    private static async Task<string> LogsAsync(RuntimeApiFixture api, params string[] operations)
    {
        await api.Runtime.StopAsync();
        var logs = string.Concat(Directory.GetFiles(api.Paths.LogsDirectory, "*", SearchOption.AllDirectories).Select(File.ReadAllText));
        Assert.All(operations, operation => Assert.Contains(Operations.Route(operation), logs, StringComparison.Ordinal));
        return logs;
    }

    private static async Task<JsonNode> OkAsync(RuntimeApiFixture api, params string[] args)
    {
        var (exit, output) = await CliAsync(api, args);
        Assert.True(exit == ExitCodes.Success, output);
        return JsonNode.Parse(output)!;
    }

    /// <summary>The command typed against the running runtime, with an environment of its own, empty; nothing goes to standard error.</summary>
    private static async Task<(int Exit, string Output)> CliAsync(RuntimeApiFixture api, params string[] args)
    {
        var output = new StringWriter();
        var error = new StringWriter();
        var exit = await CliApp.RunAsync(args, new CliEnvironment(output, error, api.Paths, Variables: new Dictionary<string, string>()), Ct);
        Assert.Equal(string.Empty, error.ToString());
        return (exit, output.ToString());
    }
}
