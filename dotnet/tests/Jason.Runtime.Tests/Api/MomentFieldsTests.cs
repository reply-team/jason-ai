using System.Net;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using Jason.Contracts.Api;
using Jason.Contracts.Json;

namespace Jason.Runtime.Tests.Api;

/// <summary>
/// Every field of a request that takes a moment, at the door it comes in by. A date somebody wrote day first was once
/// read month first, silently, and the work started a month early: each of them now refuses what is not ISO-8601, and
/// says what to write instead.
/// </summary>
public class MomentFieldsTests
{
    private const string DayFirst = "01/02/2027 10:00";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>The operation, where the field is in its request, and whether the operation reads the body member by member itself.</summary>
    private static readonly (string Operation, string Field, bool ByField)[] Fields =
    [
        (Operations.WorkItemCreate, "not_before", false),
        (Operations.WorkItemCreate, "due_at", false),
        (Operations.WorkItemUpdate, "not_before", false),
        (Operations.WorkItemUpdate, "due_at", false),
        (Operations.WorkItemWait, "until", false),
        (Operations.WorkItemList, "since", false),
        (Operations.WorkItemList, "until", false),
        (Operations.WorkItemCount, "since", false),
        (Operations.WorkItemCount, "until", false),
        (Operations.ApprovalSetStanding, "expires_at", false),
        (Operations.ApprovalApprove, "allow.expires_at", false),
        (Operations.CampaignListContacts, "since", false),
        (Operations.CampaignListContacts, "until", false),
        (Operations.CampaignActivity, "since", false),
        (Operations.CampaignActivity, "until", false),
        (Operations.CampaignActivityByPeriod, "since", false),
        (Operations.CampaignActivityByPeriod, "until", false),
        (Operations.ReplyRecord, "message_at", false),
        (Operations.ReplyCount, "since", false),
        (Operations.ReplyCount, "until", false),
        (Operations.EventsBackfill, "from", false),
        (Operations.EventsBackfill, "to", false),
        (Operations.JournalList, "since", false),
        (Operations.ReportList, "since", false),
        (Operations.ReportSubmit, "occurred_at", true),
        (Operations.ReportSubmit, "observed_at", true),
        (Operations.SubscriptionRewind, "since", true),
    ];

    [Fact]
    public async Task A_moment_that_is_not_iso_is_refused_at_every_field_with_an_example()
    {
        await using var api = await RuntimeApiFixture.StartAsync(Ct);

        foreach (var (operation, field, byField) in Fields)
        {
            var request = Body(field, DayFirst);
            if (byField)
            {
                // The two of them ask who speaks before they read the rest.
                request["actor"] = new JsonObject { ["type"] = "human", ["id"] = "ada" };
            }

            var (status, body) = await api.PostAsync(operation, request, Ct);

            Assert.True(status == HttpStatusCode.BadRequest, $"{operation} took {field}: {(int)status} {body}");
            var error = JsonSerializer.Deserialize<ErrorResponse>(body, JasonJson.Options)!.Error;
            Assert.DoesNotContain(DayFirst, body, StringComparison.Ordinal);
            if (byField)
            {
                Assert.Equal("validation_failed", error.Code);
                var said = Assert.Single(error.Details!, detail => detail.Field == field);
                Assert.Equal("invalid", said.Code);
                Assert.Matches("ISO-8601 .*such as [0-9]{4}-[0-9]{2}-[0-9]{2}T[0-9:]+Z", said.Message);
            }
            else
            {
                Assert.Equal(
                    ("invalid_request", "The request body is not valid JSON for this operation. The value is not an ISO-8601 timestamp, such as 2027-01-02T10:00:00Z."),
                    (error.Code, error.Message));
            }
        }
    }

    /// <summary>
    /// The list above is the whole of it: the members of the requests that are moments, nested ones by the request that
    /// holds them. The two operations that read their bodies member by member declare none, and are named by hand.
    /// </summary>
    [Fact]
    public void The_list_names_every_member_of_a_request_that_is_a_moment()
    {
        var members = typeof(WorkItemCreateRequest).Assembly.GetTypes()
            .Where(type => type.Namespace == typeof(WorkItemCreateRequest).Namespace && type.Name.EndsWith("Request", StringComparison.Ordinal))
            .SelectMany(type => type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
            .Count(property => property.PropertyType.ToString().Contains(typeof(DateTimeOffset).FullName!, StringComparison.Ordinal));

        Assert.Equal(members, Fields.Count(field => !field.ByField));
    }

    private static JsonObject Body(string field, string text)
    {
        var parts = field.Split('.');
        JsonNode value = JsonValue.Create(text);
        foreach (var part in parts.Reverse())
        {
            value = new JsonObject { [part] = value };
        }

        return value.AsObject();
    }
}
