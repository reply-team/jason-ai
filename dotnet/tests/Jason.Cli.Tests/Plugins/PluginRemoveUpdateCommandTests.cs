using System.IO.Compression;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Jason.Cli.Commands;
using Jason.Cli.Doctor;
using Jason.Cli.Http;
using Jason.Cli.Plugins;
using Jason.Cli.Tests.Update;
using Jason.Contracts.Api;
using Jason.Contracts.Discovery;
using Jason.Contracts.Files;
using Jason.Contracts.Plugins;
using Jason.Contracts.Update;
using Jason.Runtime.Tests;

namespace Jason.Cli.Tests.Plugins;

/// <summary>
/// <c>jason plugin remove</c> and <c>jason plugin update</c>, against a fixture release feed and a stand-in runtime. Remove
/// moves the package aside, asks the reload <c>plugin install</c> asks, and deletes it only once the runtime has loaded its
/// plugins without it; a reload refused, or one nobody answered, puts it back. Update brings the packages placed here that
/// the running release publishes to that release's, through the installer <c>plugin install</c> uses, and asks the reload
/// once. Every environment names its version, because one CI leg builds these tests with a release's.
/// </summary>
public sealed class PluginRemoveUpdateCommandTests : IDisposable
{
    private const string Version = "0.21.0";

    private static readonly RuntimeDescriptor Live = new("v1", Version, "rt_LIVE", 77, "http://127.0.0.1:5000", "the-token", DateTimeOffset.UnixEpoch);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly TempPaths _paths = new();
    private readonly StringWriter _out = new();
    private readonly StringWriter _error = new();
    private readonly List<string> _posted = [];
    private readonly List<string> _bodies = [];

    /// <summary>Whether <c>plugins/example</c> was there each time the runtime was asked to reload.</summary>
    private readonly List<bool> _placedAtReload = [];

    private string? _account;

    /// <summary>What the runtime answers the reload with, when a test says; otherwise the registry of an activated reload.</summary>
    private Func<HttpResponseMessage>? _reload;

    /// <summary>What the runtime answers <c>plugin.list</c> with: the plugins in force, <c>example</c> among them unless a test says.</summary>
    private string _list = """{"plugins":[{"id":"example"},{"id":"other"}]}""";

    /// <summary>The status the runtime answers <c>plugin.list</c> with.</summary>
    private HttpStatusCode _listStatus = HttpStatusCode.OK;

    /// <summary>The envelope the runtime answers a reload with when another package, <c>broken</c>, has a package problem.</summary>
    private const string AnotherPackageIsBroken = """{"error":{"code":"plugin_reload_rejected","message":"The plugin reload was rejected: 1 problem(s) in the candidate set; the previous snapshot stays active.","retryable":false,"details":[{"field":"broken/plugin.yaml#kind","code":"manifest_field_invalid","message":"kind must be provider, notification or subscriber."}]}}""";

    /// <summary>The envelope the runtime answers a reload with when a route still names a plugin no package is placed for.</summary>
    private const string RouteStillNamesIt = """{"error":{"code":"plugin_reload_rejected","message":"The plugin reload was rejected: 1 problem(s) in the candidate set; the previous snapshot stays active.","retryable":false,"details":[{"field":"Routes:Default","code":"route_plugin_unknown","message":"no plugin with id 'example' is in the candidate set, so nothing would perform this work."}]}}""";

    private const string Settings = """
        {
          // a person's own comment, kept as it is
          "Plugins": {
            "Grants": { "example": { "Http": ["api.example.com"] }, "other": { "Exec": ["*"] } },
            "Config": { "example": { "Token": "a-secret-value" } }
          },
          "Routes": { "Default": { "Plugin": "example" } }
        }
        """;

    // ----- plugin remove -----

    [Fact]
    public async Task Remove_takes_the_package_off_once_the_runtime_has_reloaded_without_it()
    {
        Place("example", "1.2.0");
        Place("other", "1.0.0");
        WriteSettings();
        _paths.WriteDescriptor(Live);

        var exit = await RunAsync(null, "plugin", "remove", "example");

        Assert.True(exit == ExitCodes.Success, _out.ToString() + _error.ToString());
        Assert.Equal([Operations.PluginReload], _posted);
        Assert.Equal([false], _placedAtReload);
        Assert.Equal(["other"], Directory.EnumerateFileSystemEntries(_paths.Paths.PluginsDirectory).Select(Path.GetFileName));
        Assert.Equal(Settings, File.ReadAllText(_paths.Paths.UserSettingsFile));

        using var answer = JsonDocument.Parse(_out.ToString());
        Assert.Equal("example", answer.RootElement.GetProperty("id").GetString());
        Assert.Equal(_paths.Paths.PluginPackageDirectory("example"), answer.RootElement.GetProperty("directory").GetString());
        Assert.True(answer.RootElement.GetProperty("removed").GetBoolean());
        Assert.Equal("activated", answer.RootElement.GetProperty("load").GetString());
        Assert.Equal(
            ["Plugins:Grants:example", "Plugins:Config:example"],
            answer.RootElement.GetProperty("settings_kept").EnumerateArray().Select(key => key.GetString()));
        Assert.Equal(_paths.Paths.UserSettingsFile, answer.RootElement.GetProperty("settings_file").GetString());
        Assert.DoesNotContain("a-secret-value", _out.ToString() + _error.ToString(), StringComparison.Ordinal);
    }

    /// <summary>
    /// The safe order: the package is moved aside, the reload is asked of a candidate set without it, and a runtime that
    /// refuses — a route still names the plugin — keeps the plugins it had, so the package is put back as it was. Nothing is
    /// removed, the settings file is not touched, and the body carries the refusal and the route that names the plugin.
    /// </summary>
    [Fact]
    public async Task A_reload_the_runtime_refuses_puts_the_package_back_and_names_the_route()
    {
        var before = Place("example", "1.2.0");
        WriteSettings();
        _paths.WriteDescriptor(Live);
        _reload = () => new HttpResponseMessage(HttpStatusCode.Conflict) { Content = new StringContent(RouteStillNamesIt, Encoding.UTF8, "application/json") };

        var exit = await RunAsync(null, "plugin", "remove", "example");

        Assert.Equal(ExitCodes.ApiError, exit);
        Assert.Equal([false], _placedAtReload);
        Assert.Equal(before, PackageDigest.Compute(_paths.Paths.PluginPackageDirectory("example")).Digest);
        Assert.Equal(["example"], Directory.EnumerateFileSystemEntries(_paths.Paths.PluginsDirectory).Select(Path.GetFileName));
        Assert.Equal(Settings, File.ReadAllText(_paths.Paths.UserSettingsFile));

        using var answer = JsonDocument.Parse(_out.ToString());
        Assert.False(answer.RootElement.GetProperty("removed").GetBoolean());
        Assert.Equal("rejected", answer.RootElement.GetProperty("load").GetString());
        Assert.Equal("plugin_reload_rejected", answer.RootElement.GetProperty("error").GetProperty("code").GetString());
        Assert.Equal(["Routes:Default"], answer.RootElement.GetProperty("routes").EnumerateArray().Select(route => route.GetString()));
        Assert.Contains("put back", _error.ToString(), StringComparison.Ordinal);
    }

    /// <summary>
    /// No runtime answers: only the runtime can say whether a route still names the plugin, and a route naming a plugin no
    /// package is placed for keeps the next start from loading any plugin, so nothing is removed and the verb exits 3.
    /// </summary>
    [Theory]
    [InlineData("no runtime", "no_descriptor")]
    [InlineData("a refused token", CliErrors.Unauthorized)]
    public async Task Without_a_runtime_that_answers_nothing_is_removed(string runtime, string code)
    {
        var before = Place("example", "1.2.0");
        if (runtime == "a refused token")
        {
            _paths.WriteDescriptor(Live);
            _reload = () => new HttpResponseMessage(HttpStatusCode.Unauthorized) { Content = new ByteArrayContent([]) };
        }

        var exit = await RunAsync(null, "plugin", "remove", "example");

        Assert.Equal(ExitCodes.RuntimeUnavailable, exit);
        Assert.Equal(before, PackageDigest.Compute(_paths.Paths.PluginPackageDirectory("example")).Digest);
        Assert.Equal(["example"], Directory.EnumerateFileSystemEntries(_paths.Paths.PluginsDirectory).Select(Path.GetFileName));
        using var answer = JsonDocument.Parse(_out.ToString());
        var error = answer.RootElement.GetProperty("error");
        Assert.Equal(code, error.GetProperty("code").GetString());
        Assert.StartsWith("Nothing was removed", error.GetProperty("message").GetString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Remove_of_an_id_that_is_not_placed_is_refused_and_asks_nothing()
    {
        Place("other", "1.0.0");
        _paths.WriteDescriptor(Live);

        var exit = await RunAsync(null, "plugin", "remove", "example");

        Assert.Equal(ExitCodes.ApiError, exit);
        Assert.Empty(_posted);
        using var answer = JsonDocument.Parse(_out.ToString());
        var error = answer.RootElement.GetProperty("error");
        Assert.Equal("plugin_not_placed", error.GetProperty("code").GetString());
        Assert.Contains("other", error.GetProperty("message").GetString(), StringComparison.Ordinal);
        Assert.Equal(["other"], Directory.EnumerateFileSystemEntries(_paths.Paths.PluginsDirectory).Select(Path.GetFileName));
    }

    [Theory]
    [InlineData("remove")]
    [InlineData("update")]
    public async Task An_id_that_is_not_a_plugin_s_id_is_a_usage_error(string verb)
    {
        Place("example", "1.2.0");
        _paths.WriteDescriptor(Live);

        var exit = await RunAsync(Release(), "plugin", verb, "../example");

        Assert.Equal(ExitCodes.Usage, exit);
        Assert.Empty(_posted);
    }

    /// <summary>The reload a remove asks for is made as the account's person, as an install's is.</summary>
    [Fact]
    public async Task The_reload_a_remove_asks_for_is_made_as_the_account_s_person()
    {
        Place("example", "1.2.0");
        _paths.WriteDescriptor(Live);
        _account = "quillon";

        var exit = await RunAsync(null, "plugin", "remove", "example", "--reason", "not used any more");

        Assert.True(exit == ExitCodes.Success, _out.ToString() + _error.ToString());
        using var sent = JsonDocument.Parse(Assert.Single(_bodies));
        Assert.Equal("human", sent.RootElement.GetProperty("actor").GetProperty("type").GetString());
        Assert.Equal("quillon", sent.RootElement.GetProperty("actor").GetProperty("id").GetString());
        Assert.Equal("not used any more", sent.RootElement.GetProperty("reason").GetString());
    }

    /// <summary>A package that cannot be put back after a refused reload is named where it now is, and how to put it back.</summary>
    [Fact]
    public async Task A_package_that_cannot_be_put_back_is_named_where_it_now_is()
    {
        Place("example", "1.2.0");
        _paths.WriteDescriptor(Live);
        var target = _paths.Paths.PluginPackageDirectory("example");
        _reload = () => new HttpResponseMessage(HttpStatusCode.Conflict) { Content = new StringContent(RouteStillNamesIt, Encoding.UTF8, "application/json") };
        PluginInstaller.BeforeMove.Value = (_, to) =>
        {
            if (to == target)
            {
                throw new IOException("The test refuses this rename.");
            }
        };

        try
        {
            var exit = await RunAsync(null, "plugin", "remove", "example");

            Assert.Equal(ExitCodes.ApiError, exit);
            var aside = Assert.Single(Directory.EnumerateDirectories(_paths.Paths.PluginsDirectory));
            Assert.StartsWith(".old-example-", Path.GetFileName(aside), StringComparison.Ordinal);
            Assert.Contains(aside, _error.ToString(), StringComparison.Ordinal);
            Assert.Contains($"move it back to {target}", _error.ToString(), StringComparison.Ordinal);
        }
        finally
        {
            PluginInstaller.BeforeMove.Value = null;
        }
    }

    [Fact]
    public async Task Remove_says_for_people_what_it_kept_and_which_route_still_names_the_plugin()
    {
        Place("example", "1.2.0");
        WriteSettings();
        _paths.WriteDescriptor(Live);

        var removed = await RunAsync(null, "plugin", "remove", "example", "--human");

        Assert.True(removed == ExitCodes.Success, _out.ToString() + _error.ToString());
        var said = Flat(_out.ToString());
        Assert.Contains("Removed example from", said, StringComparison.Ordinal);
        Assert.Contains("Plugins:Grants:example and Plugins:Config:example", said, StringComparison.Ordinal);

        Place("example", "1.2.0");
        _reload = () => new HttpResponseMessage(HttpStatusCode.Conflict) { Content = new StringContent(RouteStillNamesIt, Encoding.UTF8, "application/json") };

        var refused = await RunAsync(null, "plugin", "remove", "example", "--human");

        Assert.Equal(ExitCodes.ApiError, refused);
        said = Flat(_out.ToString());
        Assert.Contains("Nothing was removed", said, StringComparison.Ordinal);
        Assert.Contains("A route still names example: Routes:Default", said, StringComparison.Ordinal);
        Assert.Contains("jason route unset", said, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_help_of_remove_is_its_contract()
    {
        var help = await HelpAsync("remove");

        Assert.Contains("A runtime that refuses that reload keeps the plugins it had, and the package is put back as it was", help, StringComparison.Ordinal);
        Assert.Contains("With no runtime answering nothing is removed and the verb exits 3", help, StringComparison.Ordinal);
        Assert.Contains("Its grants and configuration under Plugins:Grants:<id> and Plugins:Config:<id>, a notification channel under Notifications:Plugins:<id>, its routes and the data are never touched", help, StringComparison.Ordinal);
        Assert.Contains("A runtime that takes the reload and does not answer it in time is request_timed_out: the package is put back and the verb exits 1", help, StringComparison.Ordinal);
        Assert.Contains("plugins/.old-<id>-", help, StringComparison.Ordinal);
        Assert.Contains("Notifications:Plugins:<id>", help, StringComparison.Ordinal);
        Assert.Contains("A package the plugins in force do not hold is removed whatever the reload answers", help, StringComparison.Ordinal);
    }

    /// <summary>
    /// A runtime that took the reload and did not answer within its budget is no unreachable runtime: the request timed out,
    /// exit 1 and not retryable, as every verb says it. The package is put back, since only an answer says the runtime
    /// loaded its plugins without it, and the message names the list that says what it loaded.
    /// </summary>
    [Fact]
    public async Task A_reload_that_times_out_puts_the_package_back_and_says_the_request_timed_out()
    {
        var before = Place("example", "1.2.0");
        _paths.WriteDescriptor(Live);

        var exit = await TimingOutAsync(null, "plugin", "remove", "example");

        Assert.Equal(ExitCodes.ApiError, exit);
        Assert.Equal([false], _placedAtReload);
        Assert.Equal(before, PackageDigest.Compute(_paths.Paths.PluginPackageDirectory("example")).Digest);
        Assert.Equal(["example"], Directory.EnumerateFileSystemEntries(_paths.Paths.PluginsDirectory).Select(Path.GetFileName));
        using var answer = JsonDocument.Parse(_out.ToString());
        var error = answer.RootElement.GetProperty("error");
        Assert.Equal((CliErrors.RequestTimedOut, false), (error.GetProperty("code").GetString(), error.GetProperty("retryable").GetBoolean()));
        var message = error.GetProperty("message").GetString()!;
        Assert.StartsWith("Nothing was removed", message, StringComparison.Ordinal);
        Assert.Contains("put back", message, StringComparison.Ordinal);
        Assert.Contains("jason plugin list", message, StringComparison.Ordinal);
        Assert.DoesNotContain("jason runtime start", message, StringComparison.Ordinal);
    }

    /// <summary>
    /// A notification plugin is reached through <c>Notifications:Plugins:&lt;id&gt;</c> and never a route, so no reload refuses
    /// its removal: the body names that key among what the settings file keeps, and the person is told the channel stops
    /// delivering.
    /// </summary>
    [Fact]
    public async Task Remove_names_the_notification_channel_it_leaves_and_says_that_channel_stops_delivering()
    {
        Place("example", "1.2.0");
        const string WithChannel = """
            {
              "Plugins": { "Grants": { "example": { "Http": ["api.example.com"] } } },
              "notifications": { "plugins": { "example": { "Binding": { "chat": "a-secret-chat" } } } }
            }
            """;
        Directory.CreateDirectory(Path.GetDirectoryName(_paths.Paths.UserSettingsFile)!);
        File.WriteAllText(_paths.Paths.UserSettingsFile, WithChannel);
        _paths.WriteDescriptor(Live);

        var exit = await RunAsync(null, "plugin", "remove", "example");

        Assert.True(exit == ExitCodes.Success, _out.ToString() + _error.ToString());
        using (var answer = JsonDocument.Parse(_out.ToString()))
        {
            Assert.Equal(
                ["Plugins:Grants:example", "Notifications:Plugins:example"],
                answer.RootElement.GetProperty("settings_kept").EnumerateArray().Select(key => key.GetString()));
        }

        Assert.DoesNotContain("a-secret-chat", _out.ToString() + _error.ToString(), StringComparison.Ordinal);
        Assert.Equal(WithChannel, File.ReadAllText(_paths.Paths.UserSettingsFile));

        Place("example", "1.2.0");
        Assert.Equal(ExitCodes.Success, await RunAsync(null, "plugin", "remove", "example", "--human"));
        var said = Flat(_out.ToString());
        Assert.Contains("Plugins:Grants:example and Notifications:Plugins:example stay in", said, StringComparison.Ordinal);
        Assert.Contains("The notification channel Notifications:Plugins:example names stops delivering: no package of that id is placed to deliver it", said, StringComparison.Ordinal);
        Assert.DoesNotContain("a-secret-chat", said, StringComparison.Ordinal);
    }

    /// <summary>
    /// Two broken packages must not lock each other in: a package the plugins in force do not hold is taken off whatever the
    /// reload answers, and the body carries the refusal with the package it names. The verb exits 1, since the runtime still
    /// refuses, and says so.
    /// </summary>
    [Fact]
    public async Task A_package_the_plugins_in_force_do_not_hold_is_removed_whatever_the_reload_answers()
    {
        Place("example", "1.2.0");
        Place("broken", "1.0.0");
        _paths.WriteDescriptor(Live);
        _list = """{"plugins":[]}""";
        _reload = () => new HttpResponseMessage(HttpStatusCode.Conflict) { Content = new StringContent(AnotherPackageIsBroken, Encoding.UTF8, "application/json") };

        var exit = await RunAsync(null, "plugin", "remove", "example");

        Assert.Equal(ExitCodes.ApiError, exit);
        Assert.Equal([Operations.PluginReload, Operations.PluginList], _posted);
        Assert.Equal(["broken"], Directory.EnumerateFileSystemEntries(_paths.Paths.PluginsDirectory).Select(Path.GetFileName));
        using var answer = JsonDocument.Parse(_out.ToString());
        Assert.True(answer.RootElement.GetProperty("removed").GetBoolean());
        Assert.Equal("rejected", answer.RootElement.GetProperty("load").GetString());
        Assert.Equal("plugin_reload_rejected", answer.RootElement.GetProperty("error").GetProperty("code").GetString());
        Assert.Equal(["broken"], answer.RootElement.GetProperty("refused_packages").EnumerateArray().Select(name => name.GetString()));
        Assert.Contains("broken", _error.ToString(), StringComparison.Ordinal);

        Place("example", "1.2.0");
        Assert.Equal(ExitCodes.ApiError, await RunAsync(null, "plugin", "remove", "example", "--human"));
        var said = Flat(_out.ToString());
        Assert.Contains("Removed example from", said, StringComparison.Ordinal);
        Assert.Contains("the plugins in force did not hold it", said, StringComparison.Ordinal);
        Assert.Contains("refused for another package: broken", said, StringComparison.Ordinal);
    }

    /// <summary>
    /// A package the plugins in force hold keeps the safe order and is put back, and a refusal that is about another package
    /// says so by that package's id, so the person is not sent looking at the one they named.
    /// </summary>
    [Fact]
    public async Task A_package_in_force_is_put_back_and_a_refusal_for_another_package_says_which()
    {
        var before = Place("example", "1.2.0");
        Place("broken", "1.0.0");
        _paths.WriteDescriptor(Live);
        _reload = () => new HttpResponseMessage(HttpStatusCode.Conflict) { Content = new StringContent(AnotherPackageIsBroken, Encoding.UTF8, "application/json") };

        var exit = await RunAsync(null, "plugin", "remove", "example");

        Assert.Equal(ExitCodes.ApiError, exit);
        Assert.Equal(before, PackageDigest.Compute(_paths.Paths.PluginPackageDirectory("example")).Digest);
        using (var answer = JsonDocument.Parse(_out.ToString()))
        {
            Assert.False(answer.RootElement.GetProperty("removed").GetBoolean());
            Assert.Equal(["broken"], answer.RootElement.GetProperty("refused_packages").EnumerateArray().Select(name => name.GetString()));
        }

        Assert.Contains("refused for another package: broken", Flat(_error.ToString()), StringComparison.Ordinal);

        Assert.Equal(ExitCodes.ApiError, await RunAsync(null, "plugin", "remove", "example", "--human"));
        var said = Flat(_out.ToString());
        Assert.Contains("Nothing was removed: the runtime refused to reload for another package: broken, not for example", said, StringComparison.Ordinal);
        Assert.Contains("jason plugin validate", said, StringComparison.Ordinal);
    }

    /// <summary>
    /// Whether the plugins in force hold the package is the runtime's <c>plugin.list</c> to say, and an answer that does not
    /// say it plainly — a status that is no success, or a body with no list of plugins — is taken as yes: the safe order
    /// holds, the package is put back as it was, and nothing is removed.
    /// </summary>
    [Theory]
    [InlineData(HttpStatusCode.InternalServerError, """{"error":{"code":"internal_error","message":"Something failed.","retryable":true}}""")]
    [InlineData(HttpStatusCode.OK, """{"snapshot":{}}""")]
    public async Task A_list_of_the_plugins_in_force_that_says_nothing_plain_puts_the_package_back(HttpStatusCode status, string list)
    {
        var before = Place("example", "1.2.0");
        Place("broken", "1.0.0");
        _paths.WriteDescriptor(Live);
        _listStatus = status;
        _list = list;
        _reload = () => new HttpResponseMessage(HttpStatusCode.Conflict) { Content = new StringContent(AnotherPackageIsBroken, Encoding.UTF8, "application/json") };

        var exit = await RunAsync(null, "plugin", "remove", "example");

        Assert.Equal(ExitCodes.ApiError, exit);
        Assert.Equal([Operations.PluginReload, Operations.PluginList], _posted);
        Assert.Equal(before, PackageDigest.Compute(_paths.Paths.PluginPackageDirectory("example")).Digest);
        Assert.Equal(["broken", "example"], Directory.EnumerateFileSystemEntries(_paths.Paths.PluginsDirectory).Select(Path.GetFileName).Order(StringComparer.Ordinal));
        using var answer = JsonDocument.Parse(_out.ToString());
        Assert.False(answer.RootElement.GetProperty("removed").GetBoolean());
        Assert.Equal("rejected", answer.RootElement.GetProperty("load").GetString());
    }

    /// <summary>
    /// A package taken off that could not be deleted (a file held open on Windows, say) is no package removed without a trace:
    /// the body says where it was left, and so does the human form.
    /// </summary>
    [Fact]
    public async Task A_package_that_could_not_be_deleted_is_named_where_it_was_left()
    {
        Place("example", "1.2.0");
        _paths.WriteDescriptor(Live);
        PluginPackageCommands.BeforeDelete.Value = _ => throw new IOException("The test holds a file open.");

        try
        {
            var exit = await RunAsync(null, "plugin", "remove", "example");

            Assert.True(exit == ExitCodes.Success, _out.ToString() + _error.ToString());
            var aside = Assert.Single(Directory.EnumerateDirectories(_paths.Paths.PluginsDirectory));
            Assert.StartsWith(".old-example-", Path.GetFileName(aside), StringComparison.Ordinal);
            using (var answer = JsonDocument.Parse(_out.ToString()))
            {
                Assert.True(answer.RootElement.GetProperty("removed").GetBoolean());
                Assert.Equal(aside, answer.RootElement.GetProperty("left_at").GetString());
            }

            Directory.Delete(aside, recursive: true);
            Place("example", "1.2.0");
            Assert.Equal(ExitCodes.Success, await RunAsync(null, "plugin", "remove", "example", "--human"));
            var said = Flat(_out.ToString());
            Assert.Contains("could not be deleted", said, StringComparison.Ordinal);
            Assert.Contains(Assert.Single(Directory.EnumerateDirectories(_paths.Paths.PluginsDirectory)), said, StringComparison.Ordinal);
        }
        finally
        {
            PluginPackageCommands.BeforeDelete.Value = null;
        }
    }

    /// <summary>A package that could not be put back is said so in the body and the human form, never "put back as it was".</summary>
    [Fact]
    public async Task A_package_that_could_not_be_put_back_is_not_said_to_be_put_back()
    {
        Place("example", "1.2.0");
        _paths.WriteDescriptor(Live);
        var target = _paths.Paths.PluginPackageDirectory("example");
        _reload = () => new HttpResponseMessage(HttpStatusCode.Conflict) { Content = new StringContent(RouteStillNamesIt, Encoding.UTF8, "application/json") };
        PluginInstaller.BeforeMove.Value = (_, to) =>
        {
            if (to == target)
            {
                throw new IOException("The test refuses this rename.");
            }
        };

        try
        {
            Assert.Equal(ExitCodes.ApiError, await RunAsync(null, "plugin", "remove", "example"));
            var aside = Assert.Single(Directory.EnumerateDirectories(_paths.Paths.PluginsDirectory));
            using (var answer = JsonDocument.Parse(_out.ToString()))
            {
                Assert.False(answer.RootElement.GetProperty("removed").GetBoolean());
                Assert.Equal(aside, answer.RootElement.GetProperty("left_at").GetString());
            }

            Directory.Delete(aside, recursive: true);
            Place("example", "1.2.0");
            Assert.Equal(ExitCodes.ApiError, await RunAsync(null, "plugin", "remove", "example", "--human"));
            var said = Flat(_out.ToString());
            Assert.DoesNotContain("put back as it was", said, StringComparison.Ordinal);
            Assert.Contains($"could not be put back: it is in {Assert.Single(Directory.EnumerateDirectories(_paths.Paths.PluginsDirectory))}; move it back to {target}", said, StringComparison.Ordinal);

            Directory.Delete(Assert.Single(Directory.EnumerateDirectories(_paths.Paths.PluginsDirectory)), recursive: true);
            Place("example", "1.2.0");
            Assert.Equal(ExitCodes.ApiError, await TimingOutAsync(null, "plugin", "remove", "example"));
            using var timedOut = JsonDocument.Parse(_out.ToString());
            var message = timedOut.RootElement.GetProperty("error").GetProperty("message").GetString()!;
            Assert.DoesNotContain("was put back", message, StringComparison.Ordinal);
            Assert.Contains("could not be put back", message, StringComparison.Ordinal);
        }
        finally
        {
            PluginInstaller.BeforeMove.Value = null;
        }
    }

    // ----- plugin update -----

    /// <summary>
    /// With no id every package placed here that the release publishes is looked at: one at an earlier version the record
    /// holds is replaced, one at the published digest is left and said so, and a package the release does not publish is
    /// not touched or named. The reload is asked once, after the replacing.
    /// </summary>
    [Fact]
    public async Task Update_with_no_id_brings_each_placed_package_of_the_release_to_it_and_says_what_it_did_per_id()
    {
        var release = Release();
        Place("example", "1.1.0");
        Place("other", "1.0.0");
        var mine = Place("mine", "0.1.0");
        _paths.WriteDescriptor(Live);

        var exit = await RunAsync(release, "plugin", "update");

        Assert.True(exit == ExitCodes.Success, _out.ToString() + _error.ToString());
        Assert.Equal(Digest("example", "1.2.0"), PackageDigest.Compute(_paths.Paths.PluginPackageDirectory("example")).Digest);
        Assert.Equal(mine, PackageDigest.Compute(_paths.Paths.PluginPackageDirectory("mine")).Digest);
        Assert.Equal([Operations.PluginReload], _posted);
        Assert.DoesNotContain(release.Requested, path => path.EndsWith("jason-plugin-other.zip", StringComparison.Ordinal));
        Assert.Equal(["example", "mine", "other"], Directory.EnumerateFileSystemEntries(_paths.Paths.PluginsDirectory).Select(Path.GetFileName).Order(StringComparer.Ordinal));

        using var answer = JsonDocument.Parse(_out.ToString());
        Assert.Equal(Version, answer.RootElement.GetProperty("release").GetString());
        Assert.Equal("activated", answer.RootElement.GetProperty("load").GetString());
        var plugins = answer.RootElement.GetProperty("plugins").EnumerateArray().ToList();
        Assert.Equal(["example", "other"], plugins.Select(plugin => plugin.GetProperty("id").GetString()));
        Assert.Equal("updated", plugins[0].GetProperty("state").GetString());
        Assert.Equal("1.1.0", plugins[0].GetProperty("installed").GetString());
        Assert.Equal("1.2.0", plugins[0].GetProperty("published").GetString());
        Assert.Equal("current", plugins[1].GetProperty("state").GetString());
    }

    [Fact]
    public async Task Update_with_an_id_replaces_that_package_and_no_other()
    {
        var release = Release();
        Place("example", "1.1.0");
        var other = Place("other", "0.9.0");
        _paths.WriteDescriptor(Live);

        var exit = await RunAsync(release, "plugin", "update", "example");

        Assert.True(exit == ExitCodes.Success, _out.ToString() + _error.ToString());
        Assert.Equal(Digest("example", "1.2.0"), PackageDigest.Compute(_paths.Paths.PluginPackageDirectory("example")).Digest);
        Assert.Equal(other, PackageDigest.Compute(_paths.Paths.PluginPackageDirectory("other")).Digest);
        Assert.Equal([Operations.PluginReload], _posted);
        using var answer = JsonDocument.Parse(_out.ToString());
        Assert.Equal("updated", Assert.Single(answer.RootElement.GetProperty("plugins").EnumerateArray()).GetProperty("state").GetString());
    }

    /// <summary>A package of ours already at the published digest is left, nothing is downloaded and no reload is asked.</summary>
    [Theory]
    [InlineData(null)]
    [InlineData("example")]
    public async Task A_package_already_at_the_published_digest_is_left_and_said_so(string? id)
    {
        var release = Release();
        Place("example", "1.2.0");
        _paths.WriteDescriptor(Live);

        var exit = await RunAsync(release, id is null ? ["plugin", "update"] : ["plugin", "update", id]);

        Assert.True(exit == ExitCodes.Success, _out.ToString() + _error.ToString());
        Assert.DoesNotContain(release.Requested, path => path.EndsWith(".zip", StringComparison.Ordinal));
        Assert.Empty(_posted);
        using var answer = JsonDocument.Parse(_out.ToString());
        var plugin = Assert.Single(answer.RootElement.GetProperty("plugins").EnumerateArray());
        Assert.Equal("current", plugin.GetProperty("state").GetString());
        Assert.False(answer.RootElement.TryGetProperty("load", out _));
    }

    [Fact]
    public async Task An_id_the_release_does_not_publish_is_refused_in_words_that_say_why()
    {
        var release = Release();
        Place("mine", "0.1.0");
        _paths.WriteDescriptor(Live);

        var exit = await RunAsync(release, "plugin", "update", "mine");

        Assert.Equal(ExitCodes.ApiError, exit);
        Assert.Empty(_posted);
        Assert.DoesNotContain(release.Requested, path => path.EndsWith(".zip", StringComparison.Ordinal));
        using var answer = JsonDocument.Parse(_out.ToString());
        var error = answer.RootElement.GetProperty("error");
        Assert.Equal("plugin_not_published", error.GetProperty("code").GetString());
        var message = error.GetProperty("message").GetString()!;
        Assert.Contains($"The release {Version} publishes no plugin package 'mine'", message, StringComparison.Ordinal);
        Assert.Contains("example, other", message, StringComparison.Ordinal);
        Assert.Contains("updates only a package the release publishes", message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_id_the_release_publishes_and_is_not_placed_is_refused_naming_install()
    {
        var release = Release();
        _paths.WriteDescriptor(Live);

        var exit = await RunAsync(release, "plugin", "update", "example");

        Assert.Equal(ExitCodes.ApiError, exit);
        Assert.Empty(_posted);
        using var answer = JsonDocument.Parse(_out.ToString());
        var error = answer.RootElement.GetProperty("error");
        Assert.Equal("plugin_not_placed", error.GetProperty("code").GetString());
        Assert.Contains("jason plugin install example", error.GetProperty("message").GetString(), StringComparison.Ordinal);
        Assert.False(Directory.Exists(_paths.Paths.PluginPackageDirectory("example")));
    }

    /// <summary>A package the release's record does not know — edited or built here — is left as it is, and the line says how to swap it.</summary>
    [Fact]
    public async Task A_package_edited_here_is_left_as_it_is()
    {
        var release = Release();
        var target = _paths.Paths.PluginPackageDirectory("example");
        Directory.CreateDirectory(target);
        File.WriteAllText(Path.Combine(target, "plugin.yaml"), "id: example\nversion: 1.2.0\n");
        File.WriteAllText(Path.Combine(target, "main.js"), "// edited here\n");
        var before = PackageDigest.Compute(target).Digest;
        _paths.WriteDescriptor(Live);

        var exit = await RunAsync(release, "plugin", "update", "example");

        Assert.True(exit == ExitCodes.Success, _out.ToString() + _error.ToString());
        Assert.Equal(before, PackageDigest.Compute(target).Digest);
        Assert.Empty(_posted);
        using var answer = JsonDocument.Parse(_out.ToString());
        var plugin = Assert.Single(answer.RootElement.GetProperty("plugins").EnumerateArray());
        Assert.Equal("left", plugin.GetProperty("state").GetString());
        Assert.Contains("jason plugin install example --replace", plugin.GetProperty("reason").GetString(), StringComparison.Ordinal);
    }

    /// <summary>As after an install: a runtime that refuses the reload leaves the packages placed, and the verb exits 1 with the refusal.</summary>
    [Fact]
    public async Task A_reload_the_runtime_refuses_after_an_update_leaves_the_packages_placed_and_carries_the_refusal()
    {
        var release = Release();
        Place("example", "1.1.0");
        _paths.WriteDescriptor(Live);
        _reload = () => new HttpResponseMessage(HttpStatusCode.Conflict) { Content = new StringContent(RouteStillNamesIt, Encoding.UTF8, "application/json") };

        var exit = await RunAsync(release, "plugin", "update");

        Assert.Equal(ExitCodes.ApiError, exit);
        Assert.Equal(Digest("example", "1.2.0"), PackageDigest.Compute(_paths.Paths.PluginPackageDirectory("example")).Digest);
        using var answer = JsonDocument.Parse(_out.ToString());
        Assert.Equal("rejected", answer.RootElement.GetProperty("load").GetString());
        Assert.Equal("plugin_reload_rejected", answer.RootElement.GetProperty("error").GetProperty("code").GetString());
    }

    [Fact]
    public async Task Without_a_runtime_an_update_places_the_packages_and_they_load_at_the_next_start()
    {
        var release = Release();
        Place("example", "1.1.0");

        var exit = await RunAsync(release, "plugin", "update");

        Assert.True(exit == ExitCodes.Success, _out.ToString() + _error.ToString());
        Assert.Equal(Digest("example", "1.2.0"), PackageDigest.Compute(_paths.Paths.PluginPackageDirectory("example")).Digest);
        Assert.Empty(_posted);
        using var answer = JsonDocument.Parse(_out.ToString());
        Assert.Equal("at_next_start", answer.RootElement.GetProperty("load").GetString());
    }

    /// <summary>
    /// A reload the runtime took and did not answer in time is said as that, exit 1, with no load claimed: the packages are
    /// placed, and <c>jason plugin list</c> says what the runtime loaded.
    /// </summary>
    [Fact]
    public async Task A_reload_that_times_out_after_an_update_is_said_as_a_request_that_timed_out()
    {
        var release = Release();
        Place("example", "1.1.0");
        _paths.WriteDescriptor(Live);

        var exit = await TimingOutAsync(release, "plugin", "update");

        Assert.Equal(ExitCodes.ApiError, exit);
        Assert.Equal(Digest("example", "1.2.0"), PackageDigest.Compute(_paths.Paths.PluginPackageDirectory("example")).Digest);
        using var answer = JsonDocument.Parse(_out.ToString());
        Assert.False(answer.RootElement.TryGetProperty("load", out _), _out.ToString());
        Assert.Equal(CliErrors.RequestTimedOut, answer.RootElement.GetProperty("error").GetProperty("code").GetString());
        Assert.Contains("jason plugin list", _error.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("No runtime answered", _out.ToString() + _error.ToString(), StringComparison.Ordinal);
    }

    /// <summary>A package the release's file fails to replace is left as it was, its line says why, and the verb exits 1.</summary>
    [Fact]
    public async Task A_package_that_cannot_be_fetched_is_left_and_the_update_exits_1()
    {
        var release = Release();
        Place("example", "1.1.0");
        var before = PackageDigest.Compute(_paths.Paths.PluginPackageDirectory("example")).Digest;
        _paths.WriteDescriptor(Live);
        release.OnRequest = path =>
        {
            if (path.EndsWith("jason-plugin-example.zip", StringComparison.Ordinal))
            {
                release.FailWith = HttpStatusCode.InternalServerError;
            }
        };

        var exit = await RunAsync(release, "plugin", "update");

        Assert.Equal(ExitCodes.ApiError, exit);
        Assert.Equal(before, PackageDigest.Compute(_paths.Paths.PluginPackageDirectory("example")).Digest);
        Assert.Empty(_posted);
        using var answer = JsonDocument.Parse(_out.ToString());
        var plugin = Assert.Single(answer.RootElement.GetProperty("plugins").EnumerateArray());
        Assert.Equal("failed", plugin.GetProperty("state").GetString());
        Assert.Contains("Nothing was changed.", plugin.GetProperty("reason").GetString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_development_build_asks_nothing_of_the_default_feed()
    {
        var release = Release();
        Place("example", "1.1.0");
        var before = PackageDigest.Compute(_paths.Paths.PluginPackageDirectory("example")).Digest;

        var exit = await RunAsync(release, Version + "-dev+1a2b3c4", ["plugin", "update"]);

        Assert.Equal(ExitCodes.ApiError, exit);
        Assert.Empty(release.Requested);
        Assert.Equal(before, PackageDigest.Compute(_paths.Paths.PluginPackageDirectory("example")).Digest);
        using var answer = JsonDocument.Parse(_out.ToString());
        Assert.Equal("plugin_release_unavailable", answer.RootElement.GetProperty("error").GetProperty("code").GetString());
        Assert.Contains("not a release", answer.RootElement.GetProperty("error").GetProperty("message").GetString(), StringComparison.Ordinal);
    }

    /// <summary>A release whose manifest names another version is not this build's: none of its packages is placed.</summary>
    [Fact]
    public async Task A_release_of_another_version_is_refused()
    {
        var release = Release();
        release.ServedFromADirectory();
        Place("example", "1.1.0");
        var before = PackageDigest.Compute(_paths.Paths.PluginPackageDirectory("example")).Digest;

        var exit = await RunAsync(release, "0.20.0", ["plugin", "update", "--feed", release.Feed.ToString()]);

        Assert.Equal(ExitCodes.ApiError, exit);
        Assert.Equal(before, PackageDigest.Compute(_paths.Paths.PluginPackageDirectory("example")).Digest);
        using var answer = JsonDocument.Parse(_out.ToString());
        var error = answer.RootElement.GetProperty("error");
        Assert.Equal("plugin_release_unavailable", error.GetProperty("code").GetString());
        Assert.Contains("0.20.0", error.GetProperty("message").GetString(), StringComparison.Ordinal);
        Assert.Contains(Version, error.GetProperty("message").GetString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Update_says_for_people_what_became_of_each_package()
    {
        var release = Release();
        Place("example", "1.1.0");
        Place("other", "1.0.0");
        _paths.WriteDescriptor(Live);

        var exit = await RunAsync(release, "plugin", "update", "--human");

        Assert.True(exit == ExitCodes.Success, _out.ToString() + _error.ToString());
        var said = _out.ToString();
        Assert.Contains("example 1.1.0 -> 1.2.0", said, StringComparison.Ordinal);
        Assert.Contains("other 1.0.0 is the version this release publishes", said, StringComparison.Ordinal);
        Assert.Contains("The runtime has loaded them.", said, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_help_of_update_is_its_contract()
    {
        var help = await HelpAsync("update");

        Assert.Contains("A package already at the published digest is left, and said so", help, StringComparison.Ordinal);
        Assert.Contains("an id the release does not publish is refused, saying why", help, StringComparison.Ordinal);
        Assert.Contains("A runtime that answers and refuses the reload leaves the packages placed, and the verb exits 1 with load: rejected in its body", help, StringComparison.Ordinal);
        Assert.Contains("one that takes the reload and does not answer it in time leaves them placed too, and the verb exits 1 with request_timed_out under error", help, StringComparison.Ordinal);
    }

    // ----- helpers -----

    private async Task<string> HelpAsync(string verb)
    {
        var output = new StringWriter();
        await CliApp.RunAsync(["plugin", verb, "--help"], new CliEnvironment(output, new StringWriter(), _paths.Paths), Ct);
        return Flat(output.ToString());
    }

    private static string Flat(string text) => Regex.Replace(text, @"\s+", " ");

    private void WriteSettings()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_paths.Paths.UserSettingsFile)!);
        File.WriteAllText(_paths.Paths.UserSettingsFile, Settings);
    }

    private static (string Name, string Text)[] Files(string id, string version) =>
        [("plugin.yaml", $"id: {id}\nversion: {version}\n"), ("main.js", $"export default {{ version: '{version}' }};\n")];

    private static string Digest(string id, string version) =>
        PackageDigest.Compute(Files(id, version).Select(file => new PackageFile(file.Name, Encoding.UTF8.GetByteCount(file.Text), () => new MemoryStream(Encoding.UTF8.GetBytes(file.Text))))).Digest;

    private static byte[] Zip(string id, string version)
    {
        using var memory = new MemoryStream();
        using (var zip = new ZipArchive(memory, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (name, text) in Files(id, version))
            {
                using var stream = zip.CreateEntry(name).Open();
                stream.Write(Encoding.UTF8.GetBytes(text));
            }
        }

        return memory.ToArray();
    }

    /// <summary>Places the package <paramref name="id"/> at <paramref name="version"/> as an install would have; returns its digest.</summary>
    private string Place(string id, string version)
    {
        var target = _paths.Paths.PluginPackageDirectory(id);
        ZipFile.ExtractToDirectory(new MemoryStream(Zip(id, version)), target);
        return PackageDigest.Compute(target).Digest;
    }

    /// <summary>
    /// A release of <paramref name="version"/> publishing <c>example</c> 1.2.0, whose record holds 1.1.0 before it, and
    /// <c>other</c> 1.0.0, whose record holds 0.9.0 before it.
    /// </summary>
    private static FakeRelease Release(string version = Version)
    {
        var release = new FakeRelease(SemanticVersion.Parse(version));
        release.WithPlugin("example", SemanticVersion.Parse("1.2.0"), Zip("example", "1.2.0"), Digest("example", "1.2.0"), earlier: [(SemanticVersion.Parse("1.1.0"), Digest("example", "1.1.0"))]);
        release.WithPlugin("other", SemanticVersion.Parse("1.0.0"), Zip("other", "1.0.0"), Digest("other", "1.0.0"), earlier: [(SemanticVersion.Parse("0.9.0"), Digest("other", "0.9.0"))]);
        return release;
    }

    private Task<int> RunAsync(FakeRelease? release, params string[] args) => RunAsync(release, Version, args);

    private Task<int> RunAsync(FakeRelease? release, string version, string[] args)
    {
        _out.GetStringBuilder().Clear();
        _error.GetStringBuilder().Clear();
        var handler = new FakeHandler(request =>
        {
            if (request.RequestUri!.Port != 5000)
            {
                return release?.Answer(request) ?? new HttpResponseMessage(HttpStatusCode.NotFound) { Content = new ByteArrayContent([]) };
            }

            var operation = request.RequestUri.AbsolutePath["/v1/".Length..];
            _posted.Add(operation);
            _bodies.Add(request.Content!.ReadAsStringAsync(CancellationToken.None).GetAwaiter().GetResult());
            if (operation == Operations.PluginList)
            {
                return new HttpResponseMessage(_listStatus) { Content = new StringContent(_list, Encoding.UTF8, "application/json") };
            }

            _placedAtReload.Add(Directory.Exists(_paths.Paths.PluginPackageDirectory("example")));
            const string Registry = """{"snapshot":{"id":"snp_A","loaded_at":"2026-10-26T00:00:00Z","source":"reload","plugin_count":1},"routing_snapshot_id":"rsn_A","plugins":[],"last_reload":null,"activated":true}""";
            return _reload?.Invoke() ?? new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(Registry, Encoding.UTF8, "application/json") };
        });

        return CliApp.RunAsync(args, new CliEnvironment(_out, _error, _paths.Paths, HttpHandler: handler, BuildVersion: version, AccountName: _account), Ct);
    }

    /// <summary>
    /// Runs the verb against a runtime that takes the reload and never answers it, the clock moved past the reload's budget
    /// once the request is made.
    /// </summary>
    private async Task<int> TimingOutAsync(FakeRelease? release, params string[] args)
    {
        _out.GetStringBuilder().Clear();
        _error.GetStringBuilder().Clear();
        var clock = new FixedClock(new DateTimeOffset(2026, 12, 18, 12, 0, 0, TimeSpan.Zero));
        var asked = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var handler = new TakingTheReload(release, asked, () => _placedAtReload.Add(Directory.Exists(_paths.Paths.PluginPackageDirectory("example"))));
        var run = CliApp.RunAsync(args, new CliEnvironment(_out, _error, _paths.Paths, HttpHandler: handler, BuildVersion: Version, AccountName: _account, Clock: clock), Ct);
        await asked.Task.WaitAsync(Ct);
        clock.Advance(RuntimeClient.Budget(Operations.PluginReload));
        return await run.WaitAsync(Ct);
    }

    /// <summary>The release's files as the release answers them, and a runtime that takes the reload and never answers it.</summary>
    private sealed class TakingTheReload(FakeRelease? release, TaskCompletionSource asked, Action reloadAsked) : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (request.RequestUri!.Port != 5000)
            {
                return release?.Answer(request) ?? new HttpResponseMessage(HttpStatusCode.NotFound) { Content = new ByteArrayContent([]) };
            }

            reloadAsked();
            asked.TrySetResult();
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            throw new InvalidOperationException("unreachable");
        }
    }

    public void Dispose()
    {
        _paths.Dispose();
        _out.Dispose();
        _error.Dispose();
    }
}
