using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Jason.Contracts.Json;
using Jason.Contracts.Operations;
using Jason.Contracts.Tests.OperationContracts;

namespace Jason.Contracts.Tests;

/// <summary>
/// What the dialect takes as a moment. A date that can be read two ways is not guessed at: <c>01/02/2027</c> is January
/// to one person and February to another, and work that starts on the wrong one starts without anybody noticing. So
/// ISO-8601 is taken and nothing else is, and everything the runtime writes, the pages show and the contracts let
/// through is of a form that is taken.
/// </summary>
public partial class MomentReadingTests
{
    private sealed record Envelope(DateTimeOffset At);

    [Theory]
    [InlineData("2027-01-02", "2027-01-02T00:00:00.0000000Z")]
    [InlineData("2027-01-02T10:00", "2027-01-02T10:00:00.0000000Z")]
    [InlineData("2027-01-02T10:00:05", "2027-01-02T10:00:05.0000000Z")]
    [InlineData("2027-01-02T10:00:05.25", "2027-01-02T10:00:05.2500000Z")]
    [InlineData("2027-01-02T10:00:05.123456789Z", "2027-01-02T10:00:05.1234568Z")]
    [InlineData("2027-01-02 10:00", "2027-01-02T10:00:00.0000000Z")]
    [InlineData("2027-01-02 10:00:05.250Z", "2027-01-02T10:00:05.2500000Z")]
    [InlineData("2027-01-02T10:00Z", "2027-01-02T10:00:00.0000000Z")]
    [InlineData("2027-01-02t10:00:05z", "2027-01-02T10:00:05.0000000Z")]
    [InlineData("2027-01-02T10:00+02:00", "2027-01-02T08:00:00.0000000Z")]
    [InlineData("2027-01-02 10:00:05-05:30", "2027-01-02T15:30:05.0000000Z")]
    [InlineData("2027-01-02T10:00:05.000-0530", "2027-01-02T15:30:05.0000000Z")]
    [InlineData("2027-01-02T10:00:05+0000", "2027-01-02T10:00:05.0000000Z")]
    [InlineData("2027-01-02T10:00+02", "2027-01-02T08:00:00.0000000Z")]
    public void An_iso_moment_is_read_and_one_with_no_offset_is_utc(string text, string utc) =>
        Assert.Equal(utc, Read(text).UtcDateTime.ToString("O", CultureInfo.InvariantCulture));

    [Theory]
    [InlineData("01/02/2027 10:00")]
    [InlineData("1/2/2027")]
    [InlineData("13/02/2027")]
    [InlineData("24.12.2026")]
    [InlineData("10:00")]
    [InlineData("T10:00")]
    [InlineData("2 Jan")]
    [InlineData("Feb 1 2027")]
    [InlineData("1.2")]
    [InlineData("2027")]
    [InlineData("2027-01")]
    [InlineData("2027/01/02")]
    [InlineData("2027-1-2")]
    [InlineData("2027-01-02T10")]
    [InlineData("2027-01-02T9:00")]
    [InlineData("2027-01-02T10:00 PM")]
    [InlineData("2027-01-02T10:00:05,25Z")]
    [InlineData("2027-01-02T10:00:05.Z")]
    [InlineData("2027-01-02T10:00+2")]
    [InlineData("2027-01-02T10:00+020")]
    [InlineData("2027-01-02T10:00+02:")]
    [InlineData("2027-01-02T10:00 +02:00")]
    [InlineData("2027-01-02T10:00+15:00")]
    [InlineData("2027-01-02T10:00+1500")]
    [InlineData("2027-01-02+0200")]
    [InlineData("2027-01-02Z")]
    [InlineData("2027-01-02  10:00")]
    [InlineData(" 2027-01-02")]
    [InlineData("2027-01-02\n")]
    [InlineData("2027-02-30")]
    [InlineData("2027-01-02T24:00")]
    [InlineData("0000-01-01")]
    [InlineData("0001-01-01T00:00+02:00")]
    [InlineData("\u0662\u0660\u0662\u0667-01-02")]
    [InlineData("now")]
    [InlineData("")]
    public void Anything_else_is_refused_with_an_example_of_what_is_taken(string text)
    {
        var refused = Assert.Throws<JsonException>(() => Read(text));

        // One sentence for every one of them, so it quotes none.
        Assert.Equal("The value is not an ISO-8601 timestamp, such as 2027-01-02T10:00:00Z.", refused.Message);
        Assert.Equal(new DateTimeOffset(2027, 1, 2, 10, 0, 0, TimeSpan.Zero), Read(IsoMoment.Example));
    }

    /// <summary>
    /// Where a moment has to say its own offset, as a rewind's does, one with none names no moment. The rest of the
    /// reading is the same.
    /// </summary>
    [Theory]
    [InlineData("2027-01-02T10:00Z", true)]
    [InlineData("2027-01-02 10:00:05.5+02:00", true)]
    [InlineData("2027-01-02T10:00:05+0200", true)]
    [InlineData("2027-01-02T10:00:05-02", true)]
    [InlineData("2027-01-02T10:00", false)]
    [InlineData("2027-01-02", false)]
    [InlineData("2027-01-02-0200", false)]
    [InlineData("01/02/2027 10:00Z", false)]
    [InlineData("2027-02-30T10:00Z", false)]
    public void A_moment_that_has_to_say_its_offset_is_read_only_with_one(string text, bool taken)
    {
        Assert.Equal(taken, IsoMoment.TryReadWithOffset(text, out var moment));
        Assert.Equal(taken, moment != default);
    }

    /// <summary>
    /// A moment a plugin answers with is held to its contract's <c>date-time</c> and then read here, a page of
    /// conversations say. So what the contract lets through is taken, in every spelling it lets through.
    /// </summary>
    [Theory]
    [InlineData("2027-01-02T10:00:05Z")]
    [InlineData("2027-01-02t10:00:05z")]
    [InlineData("2027-01-02T10:00:05.1Z")]
    [InlineData("2027-01-02T10:00:05.12345678901234567890+00:00")]
    [InlineData("2027-01-02T10:00:05-00:00")]
    [InlineData("2027-01-02T10:00:05+14:00")]
    public void What_a_contract_lets_through_as_a_moment_is_read(string text)
    {
        Assert.Empty(SchemaValidator.Validate(JsonValue.Create(text), new JsonObject { ["type"] = "string", ["format"] = "date-time" }));

        Read(text);
    }

    /// <summary>
    /// Whether a text is written as a moment is asked of its shape alone, so the leap second and a day no calendar holds,
    /// which name none here, are written as one, and a text with anything beside a moment is not.
    /// </summary>
    [Theory]
    [InlineData("2027-01-02T10:00:05.123Z", true)]
    [InlineData("2027-01-02 10:00", true)]
    [InlineData("2027-01-02", true)]
    [InlineData("2016-12-31T23:59:60Z", true)]
    [InlineData("2027-02-30", true)]
    [InlineData("2027-01-02T10:00:05Z ", false)]
    [InlineData("2027-01-02T10:00:05Z\n", false)]
    [InlineData("on 2027-01-02", false)]
    [InlineData("now", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void A_text_is_written_as_a_moment_by_its_shape(string? text, bool written) =>
        Assert.Equal(written, IsoMoment.IsWritten(text));

    /// <summary>
    /// Every value written as a date in the exchanges the runtime's own tests recorded and in the contracts' fixtures.
    /// Only what no calendar here holds is refused: the leap second, which RFC 3339 writes, and the year zero. The
    /// fixtures that show one are named, so a form that stops being taken is said by its file.
    /// </summary>
    [Fact]
    public void Every_moment_the_recorded_exchanges_and_the_contract_fixtures_hold_is_read()
    {
        var root = ContractFiles.Root;
        var read = 0;
        var refused = new List<string>();
        foreach (var folder in (string[])[Path.Combine("docs", "api", "fixtures"), Path.Combine("docs", "contracts")])
        {
            var held = 0;
            foreach (var file in Directory.EnumerateFiles(Path.Combine(root, folder), "*.json", SearchOption.AllDirectories))
            {
                foreach (var text in Texts(JsonNode.Parse(File.ReadAllText(file))).Where(text => StartsAsADate().IsMatch(text)))
                {
                    held++;
                    if (!TryRead(text))
                    {
                        refused.Add($"{Path.GetFileName(Path.GetDirectoryName(file))}/{Path.GetFileName(file)}: {text}");
                    }
                }
            }

            Assert.True(held > 0, folder + " holds no moment, so this row read nothing.");
            read += held;
        }

        Assert.True(read > 1000, string.Create(CultureInfo.InvariantCulture, $"only {read} moments were found."));
        Assert.Equal(
            [
                "events.read/outcome-a-leap-second.json: 2026-12-31T23:59:60Z",
                "message.send/input-a-send-after-in-a-leap-second.json: 2026-12-31T23:59:60Z",
                "optout.record/input-said-at-in-the-year-zero.json: 0000-01-01T00:00:00Z",
                "social_invitation.send/input-a-send-after-in-a-leap-second.json: 2026-12-31T23:59:60Z",
            ],
            refused.Order(StringComparer.Ordinal));
    }

    /// <summary>The moments the pages and the skills give to an option on a command line, <c>now</c> aside, which the command line works out itself.</summary>
    [Fact]
    public void Every_moment_a_page_or_a_skill_gives_to_an_option_is_read()
    {
        var root = ContractFiles.Root;
        var given = ((string[])["docs", "skills"])
            .SelectMany(folder => Directory.EnumerateFiles(Path.Combine(root, folder), "*.md", SearchOption.AllDirectories))
            .SelectMany(file => MomentOption().Matches(File.ReadAllText(file)).Select(match => match.Groups["value"].Value.Trim('"', '\'')))
            .Where(value => value != "now")
            .ToList();

        Assert.True(given.Count > 20, string.Create(CultureInfo.InvariantCulture, $"only {given.Count} moments were found."));
        Assert.All(given, value => Assert.True(TryRead(value), value));
    }

    private static DateTimeOffset Read(string text) =>
        JsonSerializer.Deserialize<Envelope>(new JsonObject { ["at"] = text }.ToJsonString(), JasonJson.Options)!.At;

    private static bool TryRead(string text)
    {
        try
        {
            Read(text);
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private static IEnumerable<string> Texts(JsonNode? node) => node switch
    {
        JsonObject held => held.SelectMany(member => Texts(member.Value)),
        JsonArray list => list.SelectMany(Texts),
        JsonValue value when value.TryGetValue<string>(out var text) => [text],
        _ => [],
    };

    [GeneratedRegex(@"^\s*[0-9]{4}-[0-9]{2}-[0-9]{2}([Tt\s]|\z)")]
    private static partial Regex StartsAsADate();

    [GeneratedRegex(@"--(?:not-before|due-at|since|until|expires-at|allow-expires-at|message-at|occurred-at|observed-at|(?<=events backfill [^\n`]*--)(?:from|to))[ =](?<value>""[^""\n]*""|'[^'\n]*'|now\b|[0-9][^\s`]*)")]
    private static partial Regex MomentOption();
}
