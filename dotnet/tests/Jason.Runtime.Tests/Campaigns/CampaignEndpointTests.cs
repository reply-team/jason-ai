using System.Net;
using Jason.Contracts.Api;

namespace Jason.Runtime.Tests.Campaigns;

public class CampaignEndpointTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_created_campaign_comes_back_as_a_draft_with_an_inline_empty_context()
    {
        await using var api = await RuntimeApiFixture.StartAsync(Ct);

        var (status, body) = await api.PostAsync(Operations.CampaignCreate, new { Name = "LatAm founders" }, Ct);

        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Contains("\"status\":\"draft\"", body, StringComparison.Ordinal);
        Assert.Contains("\"context\":{}", body, StringComparison.Ordinal);
        Assert.Contains("\"archived_at\":null", body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_unknown_campaign_is_a_not_found_envelope()
    {
        await using var api = await RuntimeApiFixture.StartAsync(Ct);

        var error = await api.PostErrorAsync(Operations.CampaignGet, new { CampaignId = "cmp_01JASONNOTHERE" }, HttpStatusCode.NotFound, Ct);

        Assert.Equal("campaign_not_found", error.Code);
        Assert.False(error.Retryable);
    }

    [Fact]
    public async Task Pausing_a_draft_is_a_conflict()
    {
        await using var api = await RuntimeApiFixture.StartAsync(Ct);
        var created = await api.PostOkAsync<CampaignDto>(Operations.CampaignCreate, new { Name = "LatAm" }, Ct);

        var error = await api.PostErrorAsync(Operations.CampaignPause, new { CampaignId = created.Id }, HttpStatusCode.Conflict, Ct);

        Assert.Equal("invalid_transition", error.Code);
        Assert.False(error.Retryable);
    }

    [Fact]
    public async Task An_empty_name_is_a_validation_failure_that_names_the_field()
    {
        await using var api = await RuntimeApiFixture.StartAsync(Ct);

        var error = await api.PostErrorAsync(Operations.CampaignCreate, new { Name = "" }, HttpStatusCode.BadRequest, Ct);

        Assert.Equal("validation_failed", error.Code);
        var detail = Assert.Single(error.Details!);
        Assert.Equal("name", detail.Field);
        Assert.Equal("required", detail.Code);
    }

    /// <summary>
    /// A name is printed to people wherever the campaign is listed, so a control character inside one (an escape sequence,
    /// a backspace, a line break, a C1 control) is refused at the door, on create and on rename alike, and the refusal does
    /// not echo it.
    /// </summary>
    [Theory]
    [InlineData("Autumn\u001b[31m outreach")]
    [InlineData("Autumn\boutreach")]
    [InlineData("Autumn\noutreach")]
    [InlineData("Autumn\u0085outreach")]
    [InlineData("Autumn\u007foutreach")]
    public async Task A_name_holding_a_control_character_is_refused_on_create_and_on_update(string name)
    {
        await using var api = await RuntimeApiFixture.StartAsync(Ct);
        var created = await api.PostOkAsync<CampaignDto>(Operations.CampaignCreate, new { Name = "LatAm" }, Ct);

        var refusals = new[]
        {
            await api.PostErrorAsync(Operations.CampaignCreate, new { Name = name }, HttpStatusCode.BadRequest, Ct),
            await api.PostErrorAsync(Operations.CampaignUpdate, new { CampaignId = created.Id, Name = name }, HttpStatusCode.BadRequest, Ct),
        };

        foreach (var error in refusals)
        {
            Assert.Equal("validation_failed", error.Code);
            var detail = Assert.Single(error.Details!);
            Assert.Equal("name", detail.Field);
            Assert.Equal("invalid", detail.Code);
            Assert.DoesNotContain(name, detail.Message, StringComparison.Ordinal);
        }

        Assert.Equal("LatAm", (await api.PostOkAsync<CampaignDto>(Operations.CampaignGet, new { CampaignId = created.Id }, Ct)).Name);
    }

    /// <summary>
    /// A name made of characters nobody sees leaves an empty row where the campaign should be, so it is refused as an empty
    /// one is; and one holding a mark that hides or turns around the text beside it is refused as one holding a control
    /// character is.
    /// </summary>
    [Theory]
    [InlineData("\u200B", "required")]
    [InlineData("\u2060\u2060", "required")]
    [InlineData(" \u200D ", "required")]
    [InlineData("\u3164", "required")]
    [InlineData("Autumn\u200Boutreach", "invalid")]
    [InlineData("Autumn \u202Ehcaertuo", "invalid")]
    public async Task A_name_nobody_can_read_is_refused_on_create_and_on_update(string name, string code)
    {
        await using var api = await RuntimeApiFixture.StartAsync(Ct);
        var created = await api.PostOkAsync<CampaignDto>(Operations.CampaignCreate, new { Name = "LatAm" }, Ct);

        var refusals = new[]
        {
            await api.PostErrorAsync(Operations.CampaignCreate, new { Name = name }, HttpStatusCode.BadRequest, Ct),
            await api.PostErrorAsync(Operations.CampaignUpdate, new { CampaignId = created.Id, Name = name }, HttpStatusCode.BadRequest, Ct),
        };

        foreach (var error in refusals)
        {
            var detail = Assert.Single(error.Details!);
            Assert.Equal(("validation_failed", "name", code), (error.Code, detail.Field, detail.Code));
        }

        Assert.Equal("LatAm", (await api.PostOkAsync<CampaignDto>(Operations.CampaignGet, new { CampaignId = created.Id }, Ct)).Name);
    }

    /// <summary>The joiners are how some scripts and emoji write one word, so a name keeps them.</summary>
    [Fact]
    public async Task A_name_keeps_the_joiners_a_script_is_written_with()
    {
        const string name = "\u0646\u0627\u0645\u0647\u200C\u0627\u06CC";
        await using var api = await RuntimeApiFixture.StartAsync(Ct);

        Assert.Equal(name, (await api.PostOkAsync<CampaignDto>(Operations.CampaignCreate, new { Name = name }, Ct)).Name);
    }

    [Fact]
    public async Task A_caller_cannot_claim_to_be_the_runtime_itself()
    {
        await using var api = await RuntimeApiFixture.StartAsync(Ct);

        var error = await api.PostErrorAsync(
            Operations.CampaignCreate,
            new { Name = "LatAm", Actor = new { Type = "system" } },
            HttpStatusCode.BadRequest,
            Ct);

        Assert.Equal("validation_failed", error.Code);
        Assert.Equal("actor.type", Assert.Single(error.Details!).Field);
    }

    [Fact]
    public async Task A_listing_that_fits_one_page_ends_without_a_cursor()
    {
        await using var api = await RuntimeApiFixture.StartAsync(Ct);
        var created = await api.PostOkAsync<CampaignDto>(Operations.CampaignCreate, new { Name = "LatAm" }, Ct);

        var page = await api.PostOkAsync<Page<CampaignSummaryDto>>(Operations.CampaignList, null, Ct);

        Assert.Equal(created.Id, Assert.Single(page.Items).Id);
        Assert.Null(page.NextCursor);
    }

    [Fact]
    [Critical(Family.W9, "campaign lifecycle over HTTP")]
    public async Task The_lifecycle_runs_end_to_end_over_http()
    {
        await using var api = await RuntimeApiFixture.StartAsync(Ct);
        var created = await api.PostOkAsync<CampaignDto>(Operations.CampaignCreate, new { Name = "LatAm" }, Ct);

        var started = await api.PostOkAsync<CampaignDto>(Operations.CampaignStart, new { CampaignId = created.Id }, Ct);
        var paused = await api.PostOkAsync<CampaignDto>(Operations.CampaignPause, new { CampaignId = created.Id, Reason = "budget freeze" }, Ct);
        var renamed = await api.PostOkAsync<CampaignDto>(Operations.CampaignUpdate, new { CampaignId = created.Id, Name = "EMEA" }, Ct);
        var described = await api.PostOkAsync<CampaignDto>(
            Operations.CampaignUpdateContext,
            new { CampaignId = created.Id, Set = new { Icp = "founders" } },
            Ct);
        var archived = await api.PostOkAsync<CampaignDto>(Operations.CampaignArchive, new { CampaignId = created.Id }, Ct);

        Assert.Equal(CampaignStatus.Active, started.Status);
        Assert.Equal(CampaignStatus.Paused, paused.Status);
        Assert.Equal("EMEA", renamed.Name);
        Assert.Equal("founders", (string?)described.Context["icp"]);
        Assert.Equal(CampaignStatus.Archived, archived.Status);
        Assert.NotNull(archived.ArchivedAt);
    }
}
