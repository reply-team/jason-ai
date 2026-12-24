using System.Reflection;
using Jason.App.Tests.Processes;
using Jason.Contracts.Json;

namespace Jason.App.Tests;

/// <summary>
/// What a person, an agent or a plugin gives Jason as a moment is read by <see cref="IsoMoment"/> and by nothing else,
/// the compiled product read. The framework's own parser guesses, and it guessed in two places at once before there was
/// one reader: a date written day first became another date, and nobody was told.
/// </summary>
/// <remarks>
/// The other places named here each read back what Jason itself wrote, or a name or a feed held to one exact form. They
/// are listed one by one, with what each reads, so a new one is a decision and not an accident: a value that somebody
/// types does not belong on this list. Reflection and a parse reached through a generic interface are beyond what this
/// reads.
/// </remarks>
public class OneReaderOfMomentsTests
{
    private static readonly Assembly[] Product =
    [
        typeof(ModeRouter).Assembly,
        typeof(Jason.Cli.CliApp).Assembly,
        typeof(Jason.Runtime.Hosting.RuntimeHost).Assembly,
        typeof(Jason.PluginHost.PluginHostMode).Assembly,
        typeof(IsoMoment).Assembly,
    ];

    /// <summary>The types that parse a moment, and what each of them reads.</summary>
    private static readonly Dictionary<string, string> Readers = new(StringComparer.Ordinal)
    {
        [nameof(IsoMoment)] = "whatever is handed to Jason as a moment",

        // What the runtime answered or wrote, read back by the command line.
        ["AgentsCard"] = "a campaign's updated_at, from the runtime's answer",
        ["DoctorComposer"] = "a handler run's started_at, from its record",
        ["LogFilter"] = "a log line's own stamp",
        ["LogFiles"] = "the day in a log file's name, by one exact form",
        ["StartOwed"] = "the moment in the note that a start is owed",
        ["UpdateLedger"] = "the update's own ledger",
        ["UpdateManifest"] = "the release feed, by exact forms",
        ["UpdateRollback"] = "the moment in a backup's name, by one exact form",
        ["WorkItemRenderers"] = "a provider block's clears_at, from the runtime's answer",

        // What the runtime wrote to its own store, or a contract has already held to its date-time.
        ["AutomaticRelease"] = "a verdict's message_at, from its journal line",
        ["BlockService"] = "the runtime's own cursor",
        ["BounceStep"] = "a provider event's occurred_at, from its journal line",
        ["DatabaseMigrator"] = "the moment in a migration's own marker",
        ["EventsService"] = "a gap's two ends, from its journal line",
        ["FeedbackSender"] = "a feedback request's created_at, once its contract has held it",
        ["HeldSends"] = "a moment the database wrote, by one exact form",
        ["InboundSync"] = "the since of a read the runtime queued itself",
        ["NotificationLine"] = "the last delivery, from its journal line",
        ["ProviderBlocks"] = "a provider block's clears_at, once its contract has held it",
        ["ReadEvent"] = "a provider event's occurred_at, by the contract's exact forms",
        ["Responder"] = "a reply's last_activity_at, from its journal line",
        ["SendReads"] = "a moment the database wrote, by one exact form",
        ["StandingApprovals"] = "a standing approval's expires_at, from its journal line",
        ["WorkItemListing"] = "the runtime's own cursor",
    };

    [Fact]
    public void A_moment_handed_to_jason_is_read_in_one_place()
    {
        var found = Product
            .SelectMany(IlReferences.Methods)
            .Where(method => IlReferences.Called(method).Any(ReadsAMoment))
            .Select(method => Outermost(method.DeclaringType!).Name)
            .ToHashSet(StringComparer.Ordinal);

        Assert.True(
            found.IsSubsetOf(Readers.Keys),
            "a moment is parsed outside its one reader, IsoMoment.TryRead: " + string.Join(", ", found.Except(Readers.Keys)));
        Assert.True(
            found.IsSupersetOf(Readers.Keys),
            "these are listed and parse no moment, so the list says more than is true: " + string.Join(", ", Readers.Keys.Except(found)));
    }

    /// <summary>The scan sees each spelling, a lambda's among them: a guard that read nothing would pass the row above only while its list was empty.</summary>
    [Theory]
    [InlineData(nameof(Spellings.Parses))]
    [InlineData(nameof(Spellings.Tries))]
    [InlineData(nameof(Spellings.TriesExactly))]
    [InlineData(nameof(Spellings.TriesADate))]
    [InlineData(nameof(Spellings.Converts))]
    [InlineData(nameof(Spellings.AsksJson))]
    public void The_scan_sees_each_way_to_parse_a_moment(string spelling)
    {
        var method = typeof(Spellings).GetMethod(spelling, BindingFlags.Public | BindingFlags.Static)!;

        Assert.Contains(IlReferences.Called(method), ReadsAMoment);
    }

    private static bool ReadsAMoment(MethodBase called) =>
        (called.DeclaringType == typeof(DateTimeOffset)
            || called.DeclaringType == typeof(DateTime)
            || called.DeclaringType == typeof(DateOnly)
            || called.DeclaringType == typeof(TimeOnly))
            && called.Name is "Parse" or "TryParse" or "ParseExact" or "TryParseExact"
        || (called.Name is "GetDateTime" or "GetDateTimeOffset" or "TryGetDateTime" or "TryGetDateTimeOffset"
            && called.DeclaringType?.Namespace == "System.Text.Json")
        || (called.Name == nameof(Convert.ToDateTime) && called.DeclaringType == typeof(Convert));

    private static Type Outermost(Type type) => type.DeclaringType is { } outer ? Outermost(outer) : type;

    private static class Spellings
    {
        public static object Parses(string text) => DateTimeOffset.Parse(text, null);

        public static object Tries(string text) => DateTime.TryParse(text, out var moment) ? moment : text;

        public static object TriesExactly(string text) => DateTimeOffset.TryParseExact(text, "O", null, default, out var moment) ? moment : text;

        public static object TriesADate(string text) => DateOnly.TryParse(text, out var day) ? day : text;

        public static object Converts(string text) => Convert.ToDateTime(text, null);

        public static object AsksJson(System.Text.Json.JsonElement element) => element.GetDateTimeOffset();
    }
}
