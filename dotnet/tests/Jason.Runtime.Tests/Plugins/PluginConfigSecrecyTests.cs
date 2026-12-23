using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using Jason.Cli;
using Jason.Contracts.Api;
using Jason.Contracts.Discovery;
using Jason.Contracts.Json;
using Jason.Contracts.Plugins;
using Jason.Runtime.Configuration;
using Jason.Runtime.Tests.Integration;
using Microsoft.Extensions.Options;

namespace Jason.Runtime.Tests.Plugins;

/// <summary>
/// Where a value given by <c>plugin.set_config</c> never reaches, and where a key a destination shaped never reaches:
/// one installation, every act and every refusal of both verbs made with a value no other text holds, then every place a
/// person, an agent or a bundle reads searched for it. The value is in no answer, no refusal, no journal line, no log, no
/// <c>system.info</c> and no <c>jason doctor</c> bundle, with the journal or without it. A destination's name is a
/// person's text, and the key a template made from it is named only where a person reads their own settings: the
/// <c>set</c> list of <c>plugin.list</c>, local to the machine, which the doctor's plugin line never carries.
/// </summary>
public sealed class PluginConfigSecrecyTests
{
    /// <summary>The value every act sends.</summary>
    private const string Value = "SENTINEL-CONFIG-VALUE-3c8e1f";

    /// <summary>A destination's name, as a person would type a customer's: the key a template makes holds it.</summary>
    private const string Destination = "sentinel-shaped-dest";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    [Critical(Family.S4, "a plugin setting's value and a destination's key are withheld")]
    public async Task A_value_set_and_a_key_a_destination_shaped_reach_no_answer_line_log_report_or_bundle()
    {
        await using var api = await PluginConfigWriteTests.StartAsync(
            environment: new Dictionary<string, string> { [$"Plugins:Config:{PluginConfigWriteTests.Provider}:region"] = "made-up-from-a-variable" });

        // The acts: a secret of the account, a channel's token for a named destination, a room whose key is the
        // destination's name itself, and the channel's taken out again.
        await SetAsync(api, PluginConfigWriteTests.Provider, "token", Value);
        await SetAsync(api, PluginConfigWriteTests.Channel, $"{Destination}_token", Value);
        await SetAsync(api, PluginConfigWriteTests.Room, Destination, Value);
        await api.PostOkAsync<PluginRegistryDto>(
            Operations.PluginUnsetConfig,
            new { plugin_id = PluginConfigWriteTests.Channel, key = $"{Destination}_token", reason = "taken out for the test" },
            Ct);

        // Every refusal, each sent the value or a text that holds it.
        var refusals = new List<string>
        {
            await RefusedAsync(api, PluginConfigWriteTests.Provider, "token", Value + new string('x', 4000), HttpStatusCode.BadRequest),
            await RefusedAsync(api, PluginConfigWriteTests.Provider, "token", Value + "\nsecond line", HttpStatusCode.BadRequest),
            await RefusedAsync(api, PluginConfigWriteTests.Provider, "token", Value + " ", HttpStatusCode.BadRequest),
            await RefusedAsync(api, PluginConfigWriteTests.Provider, "colour", Value, HttpStatusCode.Conflict),
            await RefusedAsync(api, PluginConfigWriteTests.Provider, "create_contacts", Value, HttpStatusCode.BadRequest),
            await RefusedAsync(api, PluginConfigWriteTests.Provider, "region", Value, HttpStatusCode.Conflict),
            await RefusedAsync(api, "gone", "token", Value, HttpStatusCode.NotFound),
            await RefusedAsync(api, PluginConfigWriteTests.Channel, $"{Destination}_token", Value + "\t", HttpStatusCode.BadRequest),
        };

        // A reload the set makes, refused: the file is put back and the refusal says so.
        var monitor = api.Resolve<IOptionsMonitor<PluginsOptions>>();
        var settings = File.ReadAllText(api.Paths.UserSettingsFile);
        File.WriteAllText(
            api.Paths.UserSettingsFile,
            settings.Replace(
                "\"Dispatcher\": { \"Enabled\": false },",
                "\"Dispatcher\": { \"Enabled\": false },\n    \"Routes\": { \"Operations\": { \"contact.find\": { \"Plugin\": \"no-such-plugin\" } } },",
                StringComparison.Ordinal)
                .Replace("\"region\": \"eu\"", "\"region\": \"eu\", \"legacy\": \"kept\"", StringComparison.Ordinal));
        await UntilAsync(() => monitor.CurrentValue.Config[PluginConfigWriteTests.Provider].ContainsKey("legacy"));
        refusals.Add(await RefusedAsync(api, PluginConfigWriteTests.Provider, "token", Value + "-again", HttpStatusCode.Conflict));

        Assert.All(refusals, body => Assert.DoesNotContain(Value, body, StringComparison.Ordinal));
        Assert.All(refusals, body => Assert.DoesNotContain(Destination, body, StringComparison.OrdinalIgnoreCase));

        // The answers a person or an agent reads.
        var listed = JsonSerializer.Serialize(await api.PostOkAsync<PluginRegistryDto>(Operations.PluginList, new { }, Ct), JasonJson.Options);
        var info = JsonSerializer.Serialize(await api.PostOkAsync<JsonObject>(Operations.SystemInfo, new { }, Ct), JasonJson.Options);
        var lines = await EveryLineAsync(api);

        Assert.DoesNotContain(Value, listed, StringComparison.Ordinal);
        Assert.DoesNotContain(Value, info, StringComparison.Ordinal);
        Assert.DoesNotContain(Destination, info, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(Value, lines, StringComparison.Ordinal);
        Assert.DoesNotContain(Destination, lines, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("plugin_config_updated", lines, StringComparison.Ordinal);

        // The one place the shaped key is said: the room's own settings, as plugin.list lists what holds a value.
        var room = (await api.PostOkAsync<PluginRegistryDto>(Operations.PluginList, new { }, Ct)).Plugins.Single(plugin => plugin.Id == PluginConfigWriteTests.Room);
        Assert.Equal([Destination], room.Config.Set);
        Assert.Equal(1, Occurrences(listed, Destination));

        // The runtime's own log files, and the doctor's bundle, without the journal and with it.
        var withoutJournal = await DoctorAsync(api, includeJournal: false);
        var withJournal = await DoctorAsync(api, includeJournal: true);
        var logs = Logs(api.Paths);

        Assert.Contains("plugin_config_updated", withJournal, StringComparison.Ordinal);
        foreach (var (place, text) in new[] { ("logs", logs), ("bundle", withoutJournal), ("bundle --include-journal", withJournal) })
        {
            Assert.False(text.Contains(Value, StringComparison.Ordinal), $"The value reached the {place}.");
            Assert.False(text.Contains(Destination, StringComparison.OrdinalIgnoreCase), $"The destination's name reached the {place}.");
        }
    }

    private static Task<PluginRegistryDto> SetAsync(RuntimeApiFixture api, string id, string key, string value) =>
        api.PostOkAsync<PluginRegistryDto>(Operations.PluginSetConfig, new { plugin_id = id, key, value, reason = "set for the test" }, Ct);

    private static async Task<string> RefusedAsync(RuntimeApiFixture api, string id, string key, string value, HttpStatusCode expected)
    {
        var (status, body) = await api.PostAsync(Operations.PluginSetConfig, new { plugin_id = id, key, value, reason = "refused for the test" }, Ct);
        Assert.True(status == expected, $"{id}/{key} answered {(int)status} where {(int)expected} was expected: {body}");
        return body;
    }

    /// <summary>Every line of the journal, of every kind, as <c>journal.list</c> pages it.</summary>
    private static async Task<string> EveryLineAsync(RuntimeApiFixture api)
    {
        var lines = new List<JournalEntryDto>();
        string? cursor = null;
        do
        {
            var page = await api.PostOkAsync<Page<JournalEntryDto>>(Operations.JournalList, new { limit = 200, cursor }, Ct);
            lines.AddRange(page.Items);
            cursor = page.NextCursor;
        }
        while (cursor is not null);

        return JsonSerializer.Serialize(lines, JasonJson.Options);
    }

    /// <summary>The bundle <c>jason doctor</c> writes for this installation, as text.</summary>
    private static async Task<string> DoctorAsync(RuntimeApiFixture api, bool includeJournal)
    {
        var folder = Path.Combine(Path.GetTempPath(), "jason-config-secrecy-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            var file = Path.Combine(folder, "jason-doctor.json");
            var output = new StringWriter();
            var error = new StringWriter();
            string[] args = includeJournal ? ["doctor", "--output", file, "--include-journal"] : ["doctor", "--output", file];
            // The process's own variables are no part of this installation: another test may set one while this runs.
            var exit = await CliApp.RunAsync(args, new CliEnvironment(output, error, api.Paths, Variables: new Dictionary<string, string>()), Ct);
            Assert.True(exit == ExitCodes.Success, $"jason doctor exited {exit}: {error}");
            return File.ReadAllText(file) + output + error;
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    private static string Logs(JasonPaths paths) =>
        Directory.Exists(paths.LogsDirectory)
            ? string.Concat(Directory.GetFiles(paths.LogsDirectory, "*", SearchOption.AllDirectories).Select(FakeHostRuntime.ReadShared))
            : string.Empty;

    private static int Occurrences(string text, string part)
    {
        var count = 0;
        for (var at = text.IndexOf(part, StringComparison.OrdinalIgnoreCase); at >= 0; at = text.IndexOf(part, at + part.Length, StringComparison.OrdinalIgnoreCase))
        {
            count++;
        }

        return count;
    }

    private static async Task UntilAsync(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (!Safe(condition) && DateTime.UtcNow < deadline)
        {
            await Task.Delay(25, Ct);
        }

        static bool Safe(Func<bool> condition)
        {
            try
            {
                return condition();
            }
            catch (KeyNotFoundException)
            {
                return false;
            }
        }
    }
}
