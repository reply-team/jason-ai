using System.Collections;
using System.Diagnostics;
using System.Globalization;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Jason.Contracts.Api;
using Jason.Contracts.Discovery;
using Jason.Contracts.Execution;
using Jason.Contracts.Json;
using Jason.Contracts.Update;

namespace Jason.FakeAgentHost;

/// <summary>
/// How the host reaches the Runtime API. The descriptor is read again before every single call, never cached:
/// the capability token is minted per runtime instance, so a host that outlived a restart has to pick up the
/// new one to finish its attempt. A call that cannot be made is reported on stderr and handed back as status
/// zero — the host has no business dying because the runtime was not there. Every call names the attempt the host was
/// launched for in a header, as <c>jason</c> does and as the contract asks of a child that calls the API itself.
/// </summary>
internal sealed class RuntimeApi(string descriptorFile, string attemptId) : IDisposable
{
    /// <summary>The status used for "no answer at all", which is not a status any HTTP response can carry.</summary>
    public const int NoAnswer = 0;

    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(10) };

    public RuntimeDescriptor? ReadDescriptor()
    {
        if (string.IsNullOrWhiteSpace(descriptorFile))
        {
            return null;
        }

        try
        {
            return JsonSerializer.Deserialize<RuntimeDescriptor>(File.ReadAllText(descriptorFile), JasonJson.Options);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException or JsonException)
        {
            return null;
        }
    }

    public async Task<(int Status, string Body)> CallAsync<TRequest>(string operation, TRequest request)
    {
        var descriptor = ReadDescriptor();
        if (descriptor is null)
        {
            await Diagnostics.WriteAsync($"{operation}: the descriptor '{descriptorFile}' could not be read").ConfigureAwait(false);
            return (NoAnswer, string.Empty);
        }

        try
        {
            using var message = new HttpRequestMessage(HttpMethod.Post, new Uri(new Uri(descriptor.BaseUrl, UriKind.Absolute), Operations.Route(operation)))
            {
                Content = new StringContent(JsonSerializer.Serialize(request, JasonJson.Options), Encoding.UTF8, "application/json"),
            };
            message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", descriptor.Token);
            message.Headers.Add(ExecutionEnvironment.AttemptHeader, attemptId);

            using var response = await _http.SendAsync(message).ConfigureAwait(false);
            var body = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
            return ((int)response.StatusCode, body);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or UriFormatException or InvalidOperationException)
        {
            await Diagnostics.WriteAsync($"{operation}: {ex.Message}").ConfigureAwait(false);
            return (NoAnswer, string.Empty);
        }
    }

    public void Dispose() => _http.Dispose();
}

/// <summary>Everything the host says about itself goes to stderr, prefixed so a log tail shows who spoke.</summary>
internal static class Diagnostics
{
    public const string Prefix = "fake-agent-host: ";

    public static Task WriteAsync(string message) => Console.Error.WriteLineAsync(Prefix + message);

    /// <summary>
    /// The one line every run opens with, before any behaviour acts. It answers, in the child's own voice, the
    /// questions the launcher is judged on: which attempt it was told about, whether the data directory reached
    /// it, where it was started, and — the one that matters — whether the capability token is anywhere in its
    /// environment. It must never be, so the answer is expected to be <c>false</c> whenever it can be checked.
    /// The environment it was handed follows, because what an agent is told without being asked is as much the
    /// launcher's contract as the envelope is.
    /// </summary>
    public static Task WriteStartLineAsync(string behaviour, LaunchEnvelope envelope, string? token) =>
        WriteAsync(string.Create(
            CultureInfo.InvariantCulture,
            $"behaviour={behaviour} pid={Environment.ProcessId} started={StartedAt()} attempt={envelope.AttemptId} number={envelope.AttemptNumber} data-dir={DataDirectory()} cwd={Environment.CurrentDirectory} token-in-env={TokenInEnvironment(token)} attempt-in-env={Variable(ExecutionEnvironment.AttemptIdVariable)} work-item-in-env={Variable(ExecutionEnvironment.WorkItemIdVariable)} path-head={PathHead()} update-mark-in-env={Variable(UpdateLaunch.Variable)} confined-in-env={Variable(Confinement.Variable)} chat-turn-in-env={Variable(Confinement.ChatTurnVariable)} host-constant-in-env={Variable("HOST_CONSTANT_FOR_TESTS")} ordinary-in-env={Variable("ORDINARY_VARIABLE_FOR_TESTS")} configuration-in-env={ConfigurationNames()} granted-in-env={Variable("GRANTED_TOKEN_FOR_TESTS")} home-in-env={Home()}"));

    /// <summary>
    /// When this process began, as the system reports it, in round-trip UTC. A test that must end this child by the
    /// number it wrote down compares the start time of whatever answers to that number with this one, so a process
    /// that took the number after this one exited cannot be taken for it.
    /// </summary>
    private static string StartedAt()
    {
        using var self = Process.GetCurrentProcess();
        return self.StartTime.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture);
    }

    private static string Variable(string name) =>
        Environment.GetEnvironmentVariable(name) is { Length: > 0 } value ? value : "unset";

    /// <summary>Whether the variable that says where this user's home is reached the child: set or unset, never its value.</summary>
    private static string Home() =>
        string.IsNullOrEmpty(Environment.GetEnvironmentVariable(OperatingSystem.IsWindows() ? "USERPROFILE" : "HOME")) ? "unset" : "set";

    /// <summary>
    /// The names, never the values, of every configuration override of the runtime this child was handed: a name that
    /// starts with <c>JASON_</c> and holds the double underscore between a section and a key, in any case. <c>none</c>
    /// when there is none, which is the only answer a launch may give.
    /// </summary>
    private static string ConfigurationNames()
    {
        var names = new List<string>();
        foreach (DictionaryEntry variable in Environment.GetEnvironmentVariables())
        {
            if (variable.Key is string name
                && name.StartsWith("JASON_", StringComparison.OrdinalIgnoreCase)
                && name.Contains("__", StringComparison.Ordinal))
            {
                names.Add(name);
            }
        }

        return names.Count == 0 ? "none" : string.Join(",", names.Order(StringComparer.Ordinal));
    }

    /// <summary>The first directory of the search path, which is where the command that calls home should be.</summary>
    private static string PathHead() =>
        (Environment.GetEnvironmentVariable("PATH") ?? string.Empty).Split(Path.PathSeparator, 2)[0] is { Length: > 0 } head
            ? head
            : "unset";

    private static string DataDirectory() =>
        string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(JasonPaths.DataDirectoryVariable)) ? "unset" : "set";

    /// <summary><c>n/a</c> when the descriptor could not be read: without the token there is nothing to look for.</summary>
    private static string TokenInEnvironment(string? token)
    {
        if (string.IsNullOrEmpty(token))
        {
            return "n/a";
        }

        foreach (DictionaryEntry variable in Environment.GetEnvironmentVariables())
        {
            if (string.Equals(variable.Value as string, token, StringComparison.Ordinal))
            {
                return "true";
            }
        }

        return "false";
    }
}
