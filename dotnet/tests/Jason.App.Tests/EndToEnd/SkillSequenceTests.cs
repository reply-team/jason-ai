using System.Text.Json.Nodes;
using Jason.App.Tests.Skills;
using Jason.Cli.Tests.Documentation;
using Jason.Contracts.Json;

namespace Jason.App.Tests.EndToEnd;

/// <summary>
/// The sequences the skills print, run. Parsing proves the vocabulary exists; it does not prove the order
/// works, that the identifiers flow from one line into the next, or that the thing the skill says will happen
/// happens. These do, against a real runtime with a real plugin behind it.
/// </summary>
/// <remarks>
/// <para>
/// Each line is asserted to appear verbatim in the skill before it is run, so this proves both directions: the
/// skill cannot change a line without this failing, and the line cannot stop working without this failing.
/// </para>
/// <para>
/// The skills print one canonical placeholder identifier per prefix, which is what makes the substitution
/// unambiguous — and <see cref="Substituted"/> refuses to run a line that still carries one.
/// </para>
/// </remarks>
public class SkillSequenceTests
{
    /// <summary>The one identifier every skill in this pack prints, whatever the prefix in front of it.</summary>
    private const string Placeholder = "01JB6K8TQ2W9V4MZ0C3Y7H5NRD";

    // This test's own fixture, not a copy of another test's that has to track it: the fake account below is
    // built from these four values and nothing outside this file reads them.
    private const int Sequence = 7;
    private const int Person = 1001;
    private const string Address = "marta@example.test";
    private const string FirstName = "Marta";

    // The managed path's first lines, as it prints them: the project of what is sold, the campaign under it with the
    // brief as its context, handed to the program on standard input in the line's here-document, and its people.
    private const string Brief = "{\"offer\":\"payroll for startups hiring in Latin America\","
        + "\"audience\":\"founders of seed-stage startups in Mexico and Colombia\","
        + "\"their_words\":\"Our best customers came through their accountants. We sell to founders, never to HR.\"}";
    private const string FindProject = "jason project list --query payroll";
    private const string MakeProject = "jason project create --name \"Payroll for Latin America\"";
    private const string Create = $"jason campaign create --name \"Q3 LatAm founders\" --project prj_{Placeholder} --idempotency-key q3-latam --file - <<'EOF'";
    private const string CreateBody = "{\"context\":" + Brief + "}";
    private const string Add = $"jason campaign add-contacts cmp_{Placeholder} --file contacts.json --match-by email";
    private const string List = $"jason campaign list-contacts cmp_{Placeholder}";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>
    /// The first run of a person who skipped the wiring check: no plugin is installed, and the project, the campaign under
    /// it and its people are still made by the lines the managed path prints. The skill's stop at an empty plugin list is
    /// for work that reaches a provider; a reading of it that stopped here would end the first run before it began.
    /// </summary>
    [Fact]
    public async Task The_managed_path_makes_a_project_a_campaign_and_its_people_with_no_plugin_installed()
    {
        using var it = GoldenPath.Create("skill-unplugged");
        await GoldenPath.WriteSettingsAsync(it, new SettingsShape());
        await GoldenPath.StartAsync(it);

        var printed = Prints("managed-campaign-work");
        foreach (var line in new[] { FindProject, MakeProject, Create, Add, List })
        {
            Assert.Contains(line, printed);
        }

        AssertPrintedWithBody("managed-campaign-work", Create, CreateBody);

        var plugins = GoldenPath.Json(await GoldenPath.Ok(GoldenPath.JasonAsync(it, "plugin", "list")));
        Assert.True(plugins["plugins"]?.AsArray().Count == 0, $"This installation was to have no plugin, and it lists {plugins.ToJsonString()}.");

        var nothing = new Dictionary<string, string>(StringComparer.Ordinal);
        var project = (string)GoldenPath.Json(await GoldenPath.Ok(GoldenPath.JasonAsync(it, [.. Substituted(MakeProject, nothing)])))["id"]!;
        var inProject = new Dictionary<string, string>(StringComparer.Ordinal) { ["prj_"] = project };
        var campaign = (string)GoldenPath.Json(await GoldenPath.Ok(GoldenPath.JasonAsync(it, Substituted(Create, inProject), CreateBody)))["id"]!;
        var ids = new Dictionary<string, string>(StringComparer.Ordinal) { ["cmp_"] = campaign };

        var contacts = await WriteContactsAsync(it);
        var added = GoldenPath.Json(await GoldenPath.Ok(GoldenPath.JasonAsync(
            it, [.. Substituted(Add, ids, ("contacts.json", contacts))])));
        Assert.Equal(1, (int)added["summary"]!["added"]!);
        var people = GoldenPath.Json(await GoldenPath.Ok(GoldenPath.JasonAsync(it, [.. Substituted(List, ids)])));
        Assert.Single(people["items"]!.AsArray());
    }

    /// <summary>
    /// The person's own file. The skill prints a relative name because that is what a person types; the child this
    /// harness starts does not inherit this installation's directory as its own, so what is typed is the absolute one.
    /// </summary>
    private static async Task<string> WriteContactsAsync(Installation it)
    {
        var contacts = Path.Combine(it.Root, "contacts.json");
        await File.WriteAllTextAsync(
            contacts,
            new JsonArray(new JsonObject
            {
                ["first_name"] = FirstName,
                ["channels"] = new JsonArray(new JsonObject { ["channel"] = "email", ["value"] = Address }),
            }).ToJsonString(JasonJson.Options),
            Ct);
        return contacts;
    }

    /// <summary>
    /// A campaign, the people it is about, and a unit of work, by the lines the managed path prints. The
    /// contacts file is written first because the CLI reads it while it parses — which is also what a person
    /// does, since a session has no file-writing tool under the shape this pack is measured in. The campaign is
    /// created with the person's brief as its context, as the skill prints it, and the brief is read back from the
    /// campaign before anybody is added to it; a change of direction is then written into it by the line the skill
    /// prints for that.
    /// </summary>
    [Fact]
    public async Task The_managed_path_creates_a_campaign_and_its_work_by_the_lines_it_prints()
    {
        using var it = GoldenPath.Create("skill-managed");
        it.Account.WithSequence(Sequence, "Q3 LatAm founders", "active", false, 11)
            .WithContact(Person, Address, FirstName);

        // A start summons nothing here: the listings below are read while nothing moves, and the review a start summons does.
        await GoldenPath.WriteSettingsAsync(it, new SettingsShape(StartSummons: false));
        await GoldenPath.StartAsync(it);
        GoldenPath.InstallReplyPackage(it);
        await GoldenPath.ReloadAsync(it, "installed the reply plugin", routed: true);

        var printed = Prints("managed-campaign-work");
        const string Work = $"jason workitem create cmp_{Placeholder} --kind provider_op --operation "
            + $"campaign.enroll --contact cnt_{Placeholder} --input \"{{\\\"campaign\\\":{{\\\"external_id\\\":"
            + "\\\"7\\\"},\\\"channel\\\":\\\"email\\\",\\\"collision\\\":\\\"skip\\\",\\\"start\\\":"
            + "{\\\"position\\\":\\\"first_step\\\"},\\\"first_touch\\\":\\\"authored_delay\\\"}\" --idempotency-key q3-latam-enrol-marta";
        const string Start = $"jason campaign start cmp_{Placeholder} --actor human:Marta --reason 'Marta said: start it'";
        const string Follow = $"jason workitem list --campaign cmp_{Placeholder}";
        const string Planned = $"jason workitem list --campaign cmp_{Placeholder} --status created --order due";
        const string HowMany = $"jason workitem count --campaign cmp_{Placeholder}";
        const string History = $"jason journal list --contact cnt_{Placeholder}";
        const string Moved = "jason contact list --order activity";
        const string Standing = $"jason campaign summary cmp_{Placeholder}";
        const string Lately = $"jason campaign activity cmp_{Placeholder} --since 2026-10-09T00:00:00Z --until now";
        const string Behind = $"jason campaign list-contacts cmp_{Placeholder} --summary failed";
        const string Widened = "founders of seed-stage startups in Mexico, Colombia and Chile";
        const string Change = $"jason campaign update-context cmp_{Placeholder} --reason 'the person widened the audience' --file - <<'EOF'";
        const string ChangeBody = $"{{\"set\":{{\"audience\":\"{Widened}\"}}}}";

        foreach (var line in new[] { FindProject, MakeProject, Create, Add, List, Work, Start, Follow, Planned, HowMany, History, Moved, Standing, Lately, Behind, Change })
        {
            Assert.Contains(line, printed);
        }

        AssertPrintedWithBody("managed-campaign-work", Create, CreateBody);
        AssertPrintedWithBody("managed-campaign-work", Change, ChangeBody);

        var contacts = await WriteContactsAsync(it);

        // What is sold is the project: looked for first, which on a fresh installation finds none, then made, and the
        // campaign goes under it by the id the create answered with.
        var nothing = new Dictionary<string, string>(StringComparer.Ordinal);
        var found = GoldenPath.Json(await GoldenPath.Ok(GoldenPath.JasonAsync(it, [.. Substituted(FindProject, nothing)])));
        Assert.True(found["items"]?.AsArray().Count == 0, $"A fresh installation already has a project for payroll: {found.ToJsonString()}");
        var project = (string)GoldenPath.Json(await GoldenPath.Ok(GoldenPath.JasonAsync(it, [.. Substituted(MakeProject, nothing)])))["id"]!;
        var inProject = new Dictionary<string, string>(StringComparer.Ordinal) { ["prj_"] = project };

        var campaign = (string)GoldenPath.Json(await GoldenPath.Ok(
            GoldenPath.JasonAsync(it, Substituted(Create, inProject), CreateBody)))["id"]!;
        var ids = new Dictionary<string, string>(StringComparer.Ordinal) { ["cmp_"] = campaign };

        // What the skill teaches about a lost answer: the same line again, key and all, answers with what the first
        // one made rather than making it twice.
        Assert.Equal(campaign, (string?)GoldenPath.Json(await GoldenPath.Ok(GoldenPath.JasonAsync(it, Substituted(Create, inProject), CreateBody)))["id"]);

        // The brief becomes the campaign: read back from the runtime, the campaign's context is the object the printed
        // line carried, key for key, the person's own words under the key the skill printed them under — and the
        // campaign holds nobody yet, because the brief is given before any contact is added.
        var made = GoldenPath.Json(await GoldenPath.Ok(GoldenPath.JasonAsync(it, "campaign", "get", campaign)));
        Assert.True(
            (string?)made["project_id"] == project,
            $"The campaign is in the project {made["project_id"]}, and the printed line named {project}, the one made for what is sold.");
        Assert.True(
            JsonNode.DeepEquals(JsonNode.Parse(Brief), made["context"]),
            $"The campaign's context reads {made["context"]?.ToJsonString()}, and the printed line carried {Brief}.");
        Assert.Equal(
            "Our best customers came through their accountants. We sell to founders, never to HR.",
            (string?)made["context"]!["their_words"]);
        var nobody = GoldenPath.Json(await GoldenPath.Ok(GoldenPath.JasonAsync(it, "campaign", "list-contacts", campaign)));
        Assert.Empty(nobody["items"]!.AsArray());

        // A change of direction goes into the context by the line the skill prints for it: the key it names is
        // written, and every key it does not name — the person's own words among them — reads as it did.
        GoldenPath.AssertSuccess(await GoldenPath.JasonAsync(it, Substituted(Change, ids), ChangeBody));
        var changed = GoldenPath.Json(await GoldenPath.Ok(GoldenPath.JasonAsync(it, "campaign", "get", campaign)))["context"]!;
        var expected = JsonNode.Parse(Brief)!;
        expected["audience"] = Widened;
        Assert.True(
            JsonNode.DeepEquals(expected, changed),
            $"After the printed update-context line the campaign's context reads {changed.ToJsonString()}, and it should read {expected.ToJsonString()}.");

        var added = GoldenPath.Json(await GoldenPath.Ok(GoldenPath.JasonAsync(
            it, [.. Substituted(Add, ids, ("contacts.json", contacts))])));
        Assert.Equal(1, (int)added["summary"]!["added"]!);

        // Where the campaign's people stand, by the line the skill prints for it: one person, and nothing done for them yet.
        var standing = GoldenPath.Json(await GoldenPath.Ok(GoldenPath.JasonAsync(it, [.. Substituted(Standing, ids)])))["campaigns"]!.AsArray();
        Assert.Equal((1, 1), ((int)Assert.Single(standing)!["people"]!, (int)standing[0]!["new"]!));
        Assert.Empty(GoldenPath.Json(await GoldenPath.Ok(GoldenPath.JasonAsync(it, [.. Substituted(Behind, ids)])))["items"]!.AsArray());

        var people = GoldenPath.Json(await GoldenPath.Ok(GoldenPath.JasonAsync(it, [.. Substituted(List, ids)])));
        var listed = Assert.Single(people["items"]!.AsArray())!;
        Assert.Equal(Address, (string?)listed["contact"]!["channels"]!.AsArray()[0]!["value"]);
        ids["cnt_"] = (string)listed["contact"]!["id"]!;

        // The unit of work itself, by the line the skill prints for it — which is the half that makes this a
        // managed path rather than an address book. It parks on a person at the claim, the way the walkthrough's
        // own does, so what is asserted afterwards is that it exists and is followed, not that it ran.
        var item = (string)GoldenPath.Json(await GoldenPath.Ok(
            GoldenPath.JasonAsync(it, [.. Substituted(Work, ids)])))["id"]!;
        Assert.StartsWith("wi_", item, StringComparison.Ordinal);
        Assert.Equal(item, (string?)GoldenPath.Json(await GoldenPath.Ok(GoldenPath.JasonAsync(it, [.. Substituted(Work, ids)])))["id"]);

        GoldenPath.AssertSuccess(await GoldenPath.JasonAsync(it, [.. Substituted(Start, ids)]));

        var work = GoldenPath.Json(await GoldenPath.Ok(GoldenPath.JasonAsync(it, [.. Substituted(Follow, ids)])));
        Assert.Contains(work["items"]!.AsArray(), listing => (string?)listing!["id"] == item);

        var parked = await GoldenPath.PollAsync(it, item, read => (string?)read["status"] == "awaiting_approval");
        Assert.Empty(parked["attempts"]!.AsArray());

        // With the work parked nothing moves, so what is planned and how many there are can be read against a listing.
        var planned = GoldenPath.Json(await GoldenPath.Ok(GoldenPath.JasonAsync(it, [.. Substituted(Planned, ids)])))["items"]!.AsArray();
        var all = GoldenPath.Json(await GoldenPath.Ok(GoldenPath.JasonAsync(it, [.. Substituted(Follow, ids)])))["items"]!.AsArray();
        Assert.Equal(
            all.Where(listing => (string?)listing!["status"] == "created").Select(listing => (string?)listing!["id"]),
            planned.Select(listing => (string?)listing!["id"]));
        var count = GoldenPath.Json(await GoldenPath.Ok(GoldenPath.JasonAsync(it, [.. Substituted(HowMany, ids)])));
        Assert.Equal(all.Count, (int)count["total"]!);

        // One person's history is the lines about them, and the people listed by what last happened to them start with her.
        var person = ids["cnt_"];
        var history = GoldenPath.Json(await GoldenPath.Ok(GoldenPath.JasonAsync(it, [.. Substituted(History, ids)])))["items"]!.AsArray();
        Assert.NotEmpty(history);
        Assert.All(history, line => Assert.Equal(person, (string?)line!["contact_id"]));
        var moved = GoldenPath.Json(await GoldenPath.Ok(GoldenPath.JasonAsync(it, [.. Substituted(Moved, ids)])))["items"]!.AsArray();
        Assert.Equal(person, (string?)moved[0]!["id"]);
        Assert.NotNull(moved[0]!["last_activity"]);
    }

    /// <summary>
    /// The approvals skill's own sequence, against a work item that really parked: list what is waiting, read
    /// what it would do, and record the person's decision. The item then moves — read back from the runtime
    /// rather than from what the command printed, because a skill whose lines all succeed and whose work never
    /// moves has taught nothing.
    /// </summary>
    [Fact]
    public async Task The_approvals_skill_decides_a_parked_item_by_the_lines_it_prints()
    {
        using var it = GoldenPath.Create("skill-approvals");
        var parked = await AnEnrolmentWaitingForAPersonAsync(it);

        var printed = Prints("approvals-and-questions");
        const string List = "jason approval list --human";
        const string Read = $"jason approval get apr_{Placeholder}";
        const string Approve =
            $"jason approval approve apr_{Placeholder} --actor human:ada --reason 'checked the list'";

        foreach (var line in new[] { List, Read, Approve })
        {
            Assert.Contains(line, printed);
        }

        var ids = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["apr_"] = parked.ApprovalId,
            ["cmp_"] = parked.CampaignId,
            ["wi_"] = parked.WorkItemId,
            ["cnt_"] = parked.ContactId,
        };

        foreach (var line in new[] { List, Read, Approve })
        {
            GoldenPath.AssertSuccess(await GoldenPath.JasonAsync(it, [.. Substituted(line, ids)]));
        }

        // The item the person decided about really left the gate.
        var released = await GoldenPath.PollAsync(
            it, parked.WorkItemId, read => (string?)read["status"] != "awaiting_approval");
        Assert.NotEqual("awaiting_approval", (string?)released["status"]);

        // And the decision is the person's, by name. `decided_by` is an actor reference and not a string — a
        // type and an id — so it is read the way the walkthrough's own test reads it.
        var decided = GoldenPath.Json(await GoldenPath.Ok(
            GoldenPath.JasonAsync(it, "approval", "get", parked.ApprovalId)));
        Assert.Equal("approved", (string?)decided["status"]);
        Assert.Equal("human", (string?)decided["decided_by"]!["type"]);
        Assert.Equal("ada", (string?)decided["decided_by"]!["id"]);
    }

    /// <summary>
    /// The golden path's own opening, up to the moment a person is asked: an installation with the official
    /// package routed, a campaign, the person it is about, and one enrolment parked at the claim.
    /// </summary>
    private static async Task<(string CampaignId, string ContactId, string WorkItemId, string ApprovalId)>
        AnEnrolmentWaitingForAPersonAsync(Installation it)
    {
        it.Account.WithSequence(Sequence, "Q3 LatAm founders", "active", false, 11)
            .WithContact(Person, Address, FirstName);

        await GoldenPath.WriteSettingsAsync(it, new SettingsShape());
        await GoldenPath.StartAsync(it);
        GoldenPath.InstallReplyPackage(it);
        await GoldenPath.ReloadAsync(it, "installed the reply plugin", routed: true);

        var campaign = (string)GoldenPath.Json(await GoldenPath.Ok(
            GoldenPath.JasonAsync(it, "campaign", "create", "--name", "Q3 LatAm founders")))["id"]!;

        var contacts = Path.Combine(it.Root, "approval-contacts.json");
        await File.WriteAllTextAsync(
            contacts,
            new JsonArray(new JsonObject
            {
                ["first_name"] = FirstName,
                ["channels"] = new JsonArray(new JsonObject { ["channel"] = "email", ["value"] = Address }),
            }).ToJsonString(JasonJson.Options),
            Ct);
        GoldenPath.AssertSuccess(await GoldenPath.JasonAsync(
            it, "campaign", "add-contacts", campaign, "--file", contacts, "--match-by", "email"));

        var contact = (string)Assert.Single(GoldenPath.Json(await GoldenPath.Ok(
            GoldenPath.JasonAsync(it, "campaign", "list-contacts", campaign)))["items"]!.AsArray())!["contact"]!["id"]!;

        var enrolment = new JsonObject
        {
            ["campaign"] = new JsonObject { ["external_id"] = Sequence.ToString(System.Globalization.CultureInfo.InvariantCulture) },
            ["channel"] = "email",
            ["collision"] = "skip",
            ["start"] = new JsonObject { ["position"] = "first_step" },
            ["first_touch"] = "authored_delay",
        };

        var item = (string)GoldenPath.Json(await GoldenPath.Ok(GoldenPath.JasonAsync(
            it,
            "workitem",
            "create",
            campaign,
            "--kind",
            "provider_op",
            "--operation",
            "campaign.enroll",
            "--contact",
            contact,
            "--input",
            enrolment.ToJsonString(JasonJson.Options))))["id"]!;

        GoldenPath.AssertSuccess(await GoldenPath.JasonAsync(it, "campaign", "start", campaign));
        await GoldenPath.PollAsync(it, item, read => (string?)read["status"] == "awaiting_approval");

        var waiting = Assert.Single(GoldenPath.Json(await GoldenPath.Ok(
            GoldenPath.JasonAsync(it, "approval", "list")))["items"]!.AsArray())!;

        return (campaign, contact, item, (string)waiting["id"]!);
    }

    /// <summary>Every <c>jason …</c> line this skill prints, by the pack's one reader of them.</summary>
    internal static IReadOnlyList<string> Prints(string skill) =>
        SkillPack.PrintedCommands(SkillPack.Find(skill).File);

    /// <summary>
    /// The line is printed with this body in its here-document, verbatim: what is run is what the page prints, the body
    /// as much as the line, so the page cannot change either without this failing.
    /// </summary>
    private static void AssertPrintedWithBody(string skill, string line, string body)
    {
        var command = Assert.Single(SkillPack.Printed(SkillPack.Find(skill).File), printed => printed.Line == line);
        Assert.Equal(body, command.Body);
    }

    /// <summary>
    /// The printed line's words with this run's own identifiers in place of the skill's placeholders, and its own paths in
    /// place of the names the skill prints. They go into the words, never through the splitter, so a path reaches the
    /// program as it is: a Windows one keeps its backslashes, which a shell, and so the splitter, reads as escapes.
    /// </summary>
    internal static IReadOnlyList<string> Substituted(
        string line,
        IReadOnlyDictionary<string, string> ids,
        params (string Printed, string Real)[] names)
    {
        var words = ShellWords.Split(line, [.. ids.Select(id => (id.Key + Placeholder, id.Value)), .. names]);
        Assert.DoesNotContain(words, word => word.Contains(Placeholder, StringComparison.Ordinal));
        return words;
    }
}
