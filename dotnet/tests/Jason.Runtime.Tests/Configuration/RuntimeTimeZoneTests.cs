using System.Text;
using System.Text.Json.Nodes;
using Jason.Contracts.Configuration;
using Jason.Runtime.Configuration;
using Jason.Runtime.Tests.Contacts;
using Jason.Runtime.Tests.Documentation;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Jason.Runtime.Tests.Configuration;

/// <summary>
/// The installation's time zone, <c>Runtime:TimeZone</c>: an IANA id the day of the daily limits is counted in, absent by
/// default, and absent means the system's own zone. An id this system does not know is refused at start, before the host
/// exists and through the options on start, and refused on a live edit, which keeps the last good settings. The text is
/// described, never said back.
/// </summary>
public class RuntimeTimeZoneTests
{
    /// <summary>Nine digits, a run of three repeated, as the other settings' tests plant: no field of a log line carries it by chance.</summary>
    private const string Planted = "Zone/731731731";

    private const string Refusal = "Runtime:TimeZone must be an IANA time zone id spelled as the zone spells it, such as Asia/Tokyo, or left out for the system's own zone; "
        + "the value written is 14 characters long and is not one this system knows by that spelling.";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public void The_zone_is_absent_by_default_and_the_default_validates()
    {
        var options = new RuntimeOptions();

        Assert.Null(options.TimeZone);
        Assert.True(new RuntimeOptionsValidator().Validate(null, options).Succeeded);
    }

    /// <summary>
    /// An IANA id the system resolves is taken, UTC under both of its names among them, and so is nothing written there,
    /// which is the system's own zone.
    /// </summary>
    [Theory]
    [InlineData("Asia/Tokyo")]
    [InlineData("Europe/Berlin")]
    [InlineData("UTC")]
    [InlineData("Etc/UTC")]
    [InlineData("")]
    [InlineData("   ")]
    public void A_known_iana_id_or_nothing_is_taken(string zone)
    {
        Assert.True(new RuntimeOptionsValidator().Validate(null, new RuntimeOptions { TimeZone = zone }).Succeeded);
    }

    /// <summary>
    /// An id no system knows is refused, and so is a Windows id, a vocabulary of one system's own, an IANA id in another
    /// case than the zone's own: Windows and macOS find <c>asia/tokyo</c> where Linux does not, so it is refused on all three,
    /// and an id with white space around it, since the zone's resolved id must equal the text exactly.
    /// </summary>
    [Theory]
    [InlineData(Planted, Refusal)]
    [InlineData("asia/tokyo", "Runtime:TimeZone must be an IANA time zone id spelled as the zone spells it, such as Asia/Tokyo, or left out for the system's own zone; "
        + "the value written is 10 characters long and is not one this system knows by that spelling.")]
    [InlineData("ASIA/TOKYO", "Runtime:TimeZone must be an IANA time zone id spelled as the zone spells it, such as Asia/Tokyo, or left out for the system's own zone; "
        + "the value written is 10 characters long and is not one this system knows by that spelling.")]
    [InlineData("utc", "Runtime:TimeZone must be an IANA time zone id spelled as the zone spells it, such as Asia/Tokyo, or left out for the system's own zone; "
        + "the value written is 3 characters long and is not one this system knows by that spelling.")]
    [InlineData("Tokyo Standard Time", "Runtime:TimeZone must be an IANA time zone id spelled as the zone spells it, such as Asia/Tokyo, or left out for the system's own zone; "
        + "the value written is 19 characters long and is not one this system knows by that spelling.")]
    [InlineData(" Asia/Tokyo ", "Runtime:TimeZone must be an IANA time zone id spelled as the zone spells it, such as Asia/Tokyo, or left out for the system's own zone; "
        + "the value written is 12 characters long and is not one this system knows by that spelling.")]
    [InlineData(" UTC ", "Runtime:TimeZone must be an IANA time zone id spelled as the zone spells it, such as Asia/Tokyo, or left out for the system's own zone; "
        + "the value written is 5 characters long and is not one this system knows by that spelling.")]
    public void An_unknown_or_a_windows_id_is_refused_by_its_length(string zone, string expected)
    {
        var result = new RuntimeOptionsValidator().Validate(null, new RuntimeOptions { TimeZone = zone });

        Assert.Equal([expected], result.Failures);
    }

    /// <summary>At start, through the options the host validates on start: the setting's path, and never what is written there.</summary>
    [Fact]
    public void An_unknown_id_stops_the_options_on_start()
    {
        var services = new ServiceCollection();
        services.AddJasonOptions(
            new ConfigurationBuilder().AddJsonStream(new MemoryStream(Encoding.UTF8.GetBytes(Settings(Planted)))).Build(),
            TestOptions.NothingInstalled());
        using var provider = services.BuildServiceProvider();

        var refused = Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<IOptionsMonitor<RuntimeOptions>>().CurrentValue);

        Assert.Equal([Refusal], refused.Failures);
    }

    /// <summary>And before the host exists: the pre-host load reads the same section through the same validator.</summary>
    [Fact]
    public void An_unknown_id_stops_the_pre_host_load()
    {
        using var dir = new TempDataDir();
        Directory.CreateDirectory(dir.Paths.ConfigDirectory);
        File.WriteAllText(dir.Paths.UserSettingsFile, Settings(Planted));

        using var configuration = JasonConfiguration.Build(dir.Paths, null);
        var error = Assert.Throws<InvalidSettingsException>(() => JasonConfiguration.Load(configuration));

        Assert.EndsWith(Refusal, error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("731731731", error.Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// The scan reads the zone through its seam, so an edit applies live; an edit to an id the system does not know is
    /// refused, the last good zone stands, and the log says the path and not the id.
    /// </summary>
    [Fact]
    public async Task An_edit_applies_live_and_an_unknown_id_keeps_the_last_good_zone()
    {
        var fixture = await RuntimeApiFixture.StartAsync(
            Ct,
            prepare: paths => File.WriteAllText(paths.UserSettingsFile, """{"Dispatcher":{"Enabled":false},"Runtime":{"TimeZone":"Asia/Tokyo"}}"""));
        await using (fixture)
        {
            var runtime = fixture.Resolve<LiveSettings<RuntimeOptions>>();
            Assert.Equal("Asia/Tokyo", runtime.Current.TimeZone);

            File.WriteAllText(fixture.Paths.UserSettingsFile, """{"Dispatcher":{"Enabled":false},"Runtime":{"TimeZone":"Europe/Berlin"}}""");
            Assert.True(await Dispatch.DispatchHarness.EventuallyAsync(() => runtime.Current.TimeZone == "Europe/Berlin", Ct));

            File.WriteAllText(fixture.Paths.UserSettingsFile, """{"Dispatcher":{"Enabled":false},""" + Settings(Planted)[1..]);
            Assert.True(await TestOptions.RefusedAsync(runtime, Ct));

            Assert.Equal("Europe/Berlin", runtime.Current.TimeZone);
            Assert.Equal("Europe/Berlin", fixture.Resolve<InstallationDay>().Of(DateTime.UtcNow).TimeZone);
            await fixture.Runtime.StopAsync();

            var log = string.Concat(Directory.GetFiles(fixture.Paths.LogsDirectory).Select(File.ReadAllText));
            var refused = log
                .Split('\n', StringSplitOptions.RemoveEmptyEntries)
                .Select(line => JsonNode.Parse(line)!)
                .Where(line => (string?)line["@l"] == "Error" && (string?)line["Section"] == RuntimeOptions.Section)
                .Select(line => (string?)line["Failure"])
                .ToList();
            Assert.Equal([Refusal], refused);
            Assert.DoesNotContain("731731731", log, StringComparison.Ordinal);
        }
    }

    /// <summary>A settings file that names <paramref name="zone"/> and nothing else.</summary>
    private static string Settings(string zone) => """{"Runtime":{"TimeZone":""" + "\"" + zone + "\"}}";

    /// <summary>
    /// An IANA id resolves to that zone, under its own IANA name, on this system. The same test runs on Windows, macOS and
    /// Linux in CI. On Windows an IANA id resolves only through ICU, which .NET loads from the system (icu.dll, Windows 10
    /// 1903 and later); a self-contained single-file publish loads it the same way, since no app-local ICU is carried.
    /// </summary>
    [Theory]
    [InlineData("Asia/Tokyo", 9)]
    [InlineData("Asia/Kolkata", 5.5)]
    [InlineData("America/New_York", -5)]
    [InlineData("Europe/Berlin", 1)]
    public void An_iana_id_resolves_to_its_zone_on_this_system(string id, double januaryHours)
    {
        var zone = InstallationDay.ZoneOf(id);

        Assert.NotNull(zone);
        Assert.Equal(id, InstallationDay.NameOf(zone));
        Assert.Equal(TimeSpan.FromHours(januaryHours), zone.GetUtcOffset(new DateTime(2026, 1, 15, 12, 0, 0, DateTimeKind.Utc)));
    }

    /// <summary>
    /// Nothing switches the executable's globalization away from the system's: invariant mode, or NLS on Windows, would
    /// stop IANA ids resolving there, and every Runtime:TimeZone would then be refused on Windows alone. The projects,
    /// the shared build properties, any runtime configuration template and the release's package action name neither
    /// switch, and the process these tests run in is not invariant.
    /// </summary>
    [Fact]
    public void The_build_keeps_the_system_s_globalization_so_iana_ids_resolve_on_windows()
    {
        var root = RepositoryTree.Root();
        var read = Directory.EnumerateFiles(Path.Combine(root, "dotnet"), "*", SearchOption.AllDirectories)
            .Where(file => !file.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                && !file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .Where(file => file.EndsWith(".csproj", StringComparison.Ordinal) || file.EndsWith(".props", StringComparison.Ordinal)
                || file.EndsWith(".targets", StringComparison.Ordinal) || file.EndsWith("runtimeconfig.template.json", StringComparison.Ordinal))
            .Append(Path.Combine(root, ".github", "actions", "package", "action.yml"))
            .ToList();
        Assert.Contains(read, file => file.EndsWith("Jason.App.csproj", StringComparison.Ordinal));

        foreach (var file in read)
        {
            var text = File.ReadAllText(file);
            foreach (var word in (string[])["InvariantGlobalization", "System.Globalization.Invariant", "UseNls", "System.Globalization.UseNls"])
            {
                Assert.False(text.Contains(word, StringComparison.OrdinalIgnoreCase), $"{Path.GetRelativePath(root, file)} names {word}.");
            }
        }

        Assert.False(
            AppContext.TryGetSwitch("System.Globalization.Invariant", out var invariant) && invariant,
            "The test process runs with invariant globalization.");
    }

    /// <summary>The day is named by the zone's own id, and both spellings of UTC name one day, <c>UTC</c>.</summary>
    [Theory]
    [InlineData("Asia/Tokyo", "Asia/Tokyo")]
    [InlineData("UTC", "UTC")]
    [InlineData("Etc/UTC", "UTC")]
    public void The_day_is_named_by_the_zone_s_own_id(string written, string named)
    {
        var day = new InstallationDay(TimeProvider.System, TestOptions.RuntimeSettings(new TestOptionsMonitor<RuntimeOptions>(new RuntimeOptions { TimeZone = written })))
            .Of(new DateTime(2026, 10, 6, 16, 0, 0, DateTimeKind.Utc));

        Assert.Equal(named, day.TimeZone);
    }

    /// <summary>
    /// On a system that knows a renamed zone by its older id alone the setting's new id names the zone, the day keeps the
    /// name written, and that name, which a lift is recorded under, names the zone again.
    /// </summary>
    [Fact]
    public void A_renamed_zone_counts_the_day_and_names_it_as_written_where_the_system_knows_only_its_older_id()
    {
        var settings = TestOptions.RuntimeSettings(new TestOptionsMonitor<RuntimeOptions>(new RuntimeOptions { TimeZone = "Europe/Kyiv" }));

        var day = new InstallationDay(TimeProvider.System, settings, OlderSystem.Zones).Of(new DateTime(2026, 1, 6, 22, 30, 0, DateTimeKind.Utc));

        Assert.Equal("Europe/Kyiv", day.TimeZone);
        Assert.Equal(new DateOnly(2026, 1, 7), day.Date);
        Assert.Equal("Europe/Kiev", InstallationDay.ZoneOf(day.TimeZone, OlderSystem.Zones)?.Id);
        Assert.Null(InstallationDay.ZoneOf("europe/kyiv", OlderSystem.Zones));
    }

    /// <summary>
    /// A setting written with the older id, on a machine that knew no other, stands on a system that dropped it: the day is
    /// counted in the zone and named as written, and that name names the zone again.
    /// </summary>
    [Fact]
    public void An_older_id_counts_the_day_and_names_it_as_written_where_the_system_knows_only_the_new_one()
    {
        var settings = TestOptions.RuntimeSettings(new TestOptionsMonitor<RuntimeOptions>(new RuntimeOptions { TimeZone = "Europe/Kiev" }));

        var day = new InstallationDay(TimeProvider.System, settings, NewerSystem.Zones).Of(new DateTime(2026, 1, 6, 22, 30, 0, DateTimeKind.Utc));

        Assert.Equal("Europe/Kiev", day.TimeZone);
        Assert.Equal(new DateOnly(2026, 1, 7), day.Date);
        Assert.Equal("Europe/Kyiv", InstallationDay.ZoneOf(day.TimeZone, NewerSystem.Zones)?.Id);
        Assert.Null(InstallationDay.ZoneOf("europe/kiev", NewerSystem.Zones));
    }

    /// <summary>The names a refused setting may print as typed: the section's and the setting's own.</summary>
    [Fact]
    public void The_vocabulary_names_the_setting()
    {
        Assert.Contains("Runtime", SettingsVocabulary.Names);
        Assert.Contains("TimeZone", SettingsVocabulary.Names);
    }
}
