using System.Net;
using System.Net.Security;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Jason.Cli.Human;
using Jason.Cli.Update;
using Jason.Contracts.Plugins;
using Jason.Contracts.Update;

namespace Jason.Cli.Plugins;

/// <summary>Where an entry of the catalog stands: a package to install, one the Reply team plans, or one that cannot be installed.</summary>
public enum PluginCatalogState
{
    /// <summary>The catalog says <c>installable</c>: it has a package.</summary>
    Ready,

    /// <summary>The catalog says <c>coming-soon</c>: planned, with no package, so it cannot be installed.</summary>
    ComingSoon,

    /// <summary>The catalog says something this Jason does not know, so it is not offered as installable.</summary>
    NotInstallable,
}

/// <summary>A refusal to read the catalog, with the code and sentence the CLI prints in its error envelope.</summary>
public sealed class PluginCatalogException(string code, string message, bool retryable = false) : Exception(message)
{
    /// <summary>The catalog could not be fetched: offline, or the address answered an error.</summary>
    public const string Unreachable = "plugin_catalog_unreachable";

    /// <summary>The catalog is written in a newer version of its format than this Jason reads.</summary>
    public const string Newer = "plugin_catalog_newer";

    /// <summary>What the address answered is not a catalog this Jason reads.</summary>
    public const string Invalid = "plugin_catalog_invalid";

    /// <summary>The address is not https, or http on this machine.</summary>
    public const string Insecure = "plugin_catalog_insecure";

    /// <summary>A chat's call named another address than the one compiled in.</summary>
    public const string OptionRefused = "plugin_catalog_option_refused";

    /// <summary>The catalog lists no entry of that id.</summary>
    public const string NotInCatalog = "plugin_not_in_catalog";

    public string Code { get; } = code;

    public bool Retryable { get; } = retryable;
}

/// <summary>One entry of the catalog, as the store wrote it; what a package would give is null on a Coming soon entry.</summary>
public sealed record PluginCatalogEntry(
    string Id,
    string Name,
    string Description,
    string Kind,
    string Availability,
    IReadOnlyList<string> Tags,
    string? Author,
    string? Version,
    string? SourceType,
    string? Category,
    string? Repo,
    string? Path,
    string? Digest,
    string? License,
    int? Stars,
    string? Url,
    IReadOnlyList<string> Operations,
    PluginCatalogCapabilities? Capabilities)
{
    /// <summary>Ready only where the catalog says <c>installable</c>; any other word means it cannot be installed.</summary>
    public PluginCatalogState State => Availability switch
    {
        "installable" => PluginCatalogState.Ready,
        "coming-soon" => PluginCatalogState.ComingSoon,
        _ => PluginCatalogState.NotInstallable,
    };

    /// <summary>
    /// The line that installs it on this release: a ready entry of Jason's own, which <c>plugin install</c> places from the
    /// release. An outside author's package is placed by no command of this release.
    /// </summary>
    public string? InstallCommand => State == PluginCatalogState.Ready && SourceType == "official" ? $"jason plugin install {Id}" : null;

    /// <summary>
    /// The line that brings the package placed here up, where the entry is one <see cref="InstallCommand"/> installs and the
    /// catalog lists a version newer than <paramref name="placedVersion"/>; null where either is no version, or the
    /// catalog's is not newer. <c>plugin update</c> brings it to what the running release publishes, which the catalog may
    /// run ahead of.
    /// </summary>
    public string? UpdateCommand(string? placedVersion) =>
        InstallCommand is not null
        && SemanticVersion.TryParse(Version, out var listed)
        && SemanticVersion.TryParse(placedVersion, out var placed)
        && listed > placed
            ? $"jason plugin update {Id}"
            : null;
}

/// <summary>What an entry's package asks for, by its manifest, as the store read it.</summary>
public sealed record PluginCatalogCapabilities(
    IReadOnlyList<string> Http,
    bool HttpAnyGrantedHost,
    IReadOnlyList<string> Exec,
    IReadOnlyList<string> Env,
    IReadOnlyList<string> Api,
    bool Files,
    IReadOnlyList<string> Subscriptions);

/// <summary>
/// The catalog: where it was read from, when the store built it, its entries, and how many entries of the file were no
/// entry this Jason reads and were left out.
/// </summary>
public sealed record PluginCatalogDocument(Uri Address, string? GeneratedAt, IReadOnlyList<PluginCatalogEntry> Plugins, int Skipped)
{
    /// <summary>
    /// The form the store publishes for listing a plugin it does not list yet (<c>links.submit</c>), or null where the
    /// catalog names none that is a repository's new-issue form on github.com (see <see cref="PluginCatalog"/>).
    /// </summary>
    public Uri? SubmitForm { get; init; }

    /// <summary>
    /// The form the store publishes for a new version of a plugin it lists (<c>links.update</c>), or null where the catalog
    /// names none that is a repository's new-issue form on github.com (see <see cref="PluginCatalog"/>).
    /// </summary>
    public Uri? UpdateForm { get; init; }
}

/// <summary>
/// The plugin store's catalog: one file, <c>catalog.json</c>, read with one GET from the address this CLI was built with or
/// the one a caller names, and filtered here. It reads no settings and asks the runtime nothing.
/// </summary>
/// <remarks>
/// What is sent is what <see cref="UpdateFeed"/> sends: a GET of the address and a <c>User-Agent</c> of
/// <c>jason/&lt;version&gt;</c>. No query, no body, nothing about the machine, and none of the words a person searched for,
/// which are matched against the entries after the file arrived.
/// </remarks>
public static partial class PluginCatalog
{
    /// <summary>The catalog the store publishes, at the address the store's site has on the product's domain.</summary>
    public static Uri Default { get; } = new("https://plugins.jasonharness.ai/catalog.json");

    /// <summary>The version of the catalog's format this Jason reads.</summary>
    public const int SchemaVersion = 2;

    /// <summary>
    /// A catalog of thirty entries is about thirty-five kilobytes; one past four megabytes is not a catalog, whatever the
    /// address served, and reading stops there.
    /// </summary>
    public const long MaxBytes = 4L * 1024 * 1024;

    /// <summary>A file of some kilobytes: what has not arrived in ten seconds is not arriving, as for the release feed.</summary>
    private static TimeSpan Deadline => UpdateFeed.DefaultTimeout;

    private static readonly JsonSerializerOptions Read = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = false,
        NumberHandling = JsonNumberHandling.Strict,
    };

    /// <summary>The address a caller named, or the compiled one; an address that is not absolute is a usage error.</summary>
    public static Uri Address(string? named) => named is null
        ? Default
        : Uri.TryCreate(named, UriKind.Absolute, out var address) ? address : throw new UsageException("--catalog must be an absolute address.");

    /// <exception cref="PluginCatalogException">The catalog could not be fetched, or is not one this Jason reads.</exception>
    public static async Task<PluginCatalogDocument> ReadAsync(CliEnvironment env, Uri address, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(env);
        ArgumentNullException.ThrowIfNull(address);
        if (!UpdateFeed.IsAllowed(address))
        {
            throw new PluginCatalogException(PluginCatalogException.Insecure, $"The plugin catalog must be read from an https address, or http on this machine; '{address}' is not one.");
        }

        var certificate = new CertificateVerdict();
        using var client = certificate.Client(env);
        client.Timeout = Deadline;
        using var request = new HttpRequestMessage(HttpMethod.Get, address);
        UpdateFeed.SayWhoAsks(request);

        // One deadline over the headers and the body, as the release feed's: a server that sends one byte a minute is
        // not answering.
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(Deadline);

        string text;
        try
        {
            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, deadline.Token).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                throw new PluginCatalogException(
                    PluginCatalogException.Unreachable,
                    $"The plugin catalog at {address} answered {(int)response.StatusCode}. Nothing else needs the catalog: every other verb works as before.",
                    retryable: response.StatusCode is >= HttpStatusCode.InternalServerError or HttpStatusCode.RequestTimeout or HttpStatusCode.TooManyRequests);
            }

            text = await BoundedAsync(response, address, deadline.Token).ConfigureAwait(false);
        }
        catch (HttpRequestException) when (certificate.Refused && !cancellationToken.IsCancellationRequested)
        {
            // The handshake's own judgement refused the certificate that came: that is what is said, and where such a
            // certificate comes from, since a network between that intercepts secure connections gives one too.
            throw new PluginCatalogException(
                PluginCatalogException.Unreachable,
                $"The plugin catalog at {address} could not be read: it was answered with a certificate this machine does not trust, so nothing that came was read. Such a certificate comes from the site, or from a network between that intercepts secure connections, such as a public Wi-Fi's sign-in page. Nothing else needs the catalog: every other verb works as before.",
                retryable: true);
        }
        catch (Exception error) when (error is HttpRequestException or IOException or OperationCanceledException
                                      && !cancellationToken.IsCancellationRequested)
        {
            throw new PluginCatalogException(
                PluginCatalogException.Unreachable,
                $"The plugin catalog at {address} could not be reached: this machine may be offline. Nothing else needs the catalog: every other verb works as before.",
                retryable: true);
        }

        return Parse(address, text);
    }

    /// <summary>
    /// Whether the handshake refused a certificate: the platform's own judgement of each certificate the catalog's
    /// connections are answered with, recorded as it is made and never changed. The shape of the exception a failed
    /// handshake gives cannot say it — a closed connection, an answer in plain text and an untrusted certificate all come
    /// as one failure of the secure connection, the last two with the same inner exception — so the verdict is taken
    /// where it is made. A handler a caller gave (a test's) makes no handshake, and nothing it fails with is a certificate.
    /// </summary>
    private sealed class CertificateVerdict
    {
        private volatile bool _refused;

        /// <summary>A certificate was judged and refused on one of the request's connections.</summary>
        public bool Refused => _refused;

        /// <summary>The client the catalog is read with: the caller's handler, or one whose handshakes report here.</summary>
        public HttpClient Client(CliEnvironment env)
        {
            if (env.HttpHandler is not null)
            {
                return UpdateHttp.Client(env);
            }

            var handler = new SocketsHttpHandler();
            handler.SslOptions.RemoteCertificateValidationCallback = (_, _, _, errors) =>
            {
                // The platform's verdict is kept as it is: a certificate it trusts is taken, and no other.
                if (errors != SslPolicyErrors.None)
                {
                    _refused = true;
                }

                return errors == SslPolicyErrors.None;
            };
            return new HttpClient(handler, disposeHandler: true);
        }
    }

    /// <summary>The entries every one of <paramref name="words"/> occurs in, in any case: in the id, name, description, kind, category or a tag.</summary>
    public static IReadOnlyList<PluginCatalogEntry> Matching(IReadOnlyList<PluginCatalogEntry> entries, IReadOnlyList<string> words)
    {
        ArgumentNullException.ThrowIfNull(entries);
        ArgumentNullException.ThrowIfNull(words);
        return [.. entries.Where(entry => words.All(word => Fields(entry).Any(field => field.Contains(word, StringComparison.OrdinalIgnoreCase))))];

        static IEnumerable<string> Fields(PluginCatalogEntry entry) =>
            new[] { entry.Id, entry.Name, entry.Description, entry.Kind, entry.Category }.OfType<string>().Concat(entry.Tags);
    }

    private static async Task<string> BoundedAsync(HttpResponseMessage response, Uri address, CancellationToken cancellationToken)
    {
        using var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        using var buffer = new MemoryStream();
        var chunk = new byte[81920];
        int got;
        while ((got = await stream.ReadAsync(chunk, cancellationToken).ConfigureAwait(false)) > 0)
        {
            buffer.Write(chunk, 0, got);
            if (buffer.Length > MaxBytes)
            {
                throw Invalid(address, $"it is longer than the {MaxBytes} bytes a catalog is read to");
            }
        }

        return Encoding.UTF8.GetString(buffer.GetBuffer(), 0, (int)buffer.Length);
    }

    private static PluginCatalogDocument Parse(Uri address, string text)
    {
        Wire? wire;
        List<JsonElement>? elements;
        try
        {
            using var document = JsonDocument.Parse(text);
            if (document.RootElement.ValueKind != JsonValueKind.Object
                || !document.RootElement.TryGetProperty("schemaVersion", out var schema)
                || schema.ValueKind != JsonValueKind.Number
                || !schema.TryGetInt32(out var version))
            {
                throw Invalid(address, "it names no version of its format");
            }

            if (version > SchemaVersion)
            {
                throw new PluginCatalogException(
                    PluginCatalogException.Newer,
                    $"The plugin catalog at {address} is written in version {version} of its format, and this Jason reads version {SchemaVersion}: a newer Jason reads it, and jason update check says whether one is out.");
            }

            if (version < SchemaVersion)
            {
                throw Invalid(address, $"it is written in version {version} of its format, older than the version {SchemaVersion} this Jason reads");
            }

            // The document's own fields are read whole, and a value of the wrong type there refuses the file; the list of
            // plugins is read element by element below, so one entry cannot.
            wire = document.RootElement.Deserialize<Wire>(Read);
            elements = wire?.Plugins is { ValueKind: JsonValueKind.Array } list ? [.. list.EnumerateArray().Select(element => element.Clone())] : null;
        }
        catch (JsonException error)
        {
            throw Invalid(address, $"it is not JSON this Jason reads ({error.Message})");
        }

        if (elements is null)
        {
            throw Invalid(address, "it lists no plugins");
        }

        // One entry that is no entry (an element that is no object, an id that is no plugin's, a field missing or of the
        // wrong type, a null in one of its lists) is left out and counted, and the rest answers: a bad merge in the store
        // does not break every installation's search. An id listed twice cannot say which of the two is the plugin, so
        // both are left out and counted.
        var read = elements.Select(EntryOf).OfType<PluginCatalogEntry>().ToList();
        var twice = read.GroupBy(entry => entry.Id, StringComparer.Ordinal).Where(group => group.Count() > 1).Select(group => group.Key).ToHashSet(StringComparer.Ordinal);
        var entries = read.Where(entry => !twice.Contains(entry.Id)).ToList();
        return new PluginCatalogDocument(address, wire!.GeneratedAt, entries, elements.Count - entries.Count)
        {
            SubmitForm = Form(wire.Links?.Submit),
            UpdateForm = Form(wire.Links?.Update),
        };
    }

    /// <summary>The entry the file's one is, or null where it is no entry this Jason reads.</summary>
    private static PluginCatalogEntry? EntryOf(JsonElement element)
    {
        if (element.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        try
        {
            return Entry(element.Deserialize<WireEntry>(Read));
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>The entry the file's one is, or null where it is no entry this Jason reads.</summary>
    private static PluginCatalogEntry? Entry(WireEntry? plugin)
    {
        if (plugin?.Id is not { } id || !PluginIds.IsWellFormed(id)
            || string.IsNullOrWhiteSpace(plugin.Name)
            || string.IsNullOrWhiteSpace(plugin.Description)
            || string.IsNullOrWhiteSpace(plugin.Kind)
            || string.IsNullOrWhiteSpace(plugin.Availability)
            || plugin.Tags is not { } tags || tags.Any(string.IsNullOrWhiteSpace)
            || HasNull(plugin.Operations)
            || plugin.Capabilities is { } asked && (HasNull(asked.Http) || HasNull(asked.Exec) || HasNull(asked.Env) || HasNull(asked.Api) || HasNull(asked.Subscriptions)))
        {
            return null;
        }

        return new PluginCatalogEntry(
            id,
            plugin.Name,
            plugin.Description,
            plugin.Kind,
            plugin.Availability,
            tags,
            plugin.Author,
            plugin.Version,
            plugin.SourceType,
            plugin.Category,
            plugin.Repo,
            plugin.Path,
            plugin.Digest,
            plugin.License,
            plugin.Stars,
            plugin.Url,
            plugin.Operations ?? [],
            plugin.Capabilities is { } caps
                ? new PluginCatalogCapabilities(caps.Http ?? [], caps.HttpAnyGrantedHost, caps.Exec ?? [], caps.Env ?? [], caps.Api ?? [], caps.Files, caps.Subscriptions ?? [])
                : null);
    }

    /// <summary>A list of the file's in which an element is null: no list this Jason prints or matches.</summary>
    private static bool HasNull(List<string>? list) => list is not null && list.Any(item => item is null);

    /// <summary>
    /// A form's address as the catalog names it, kept only where it is a repository's new-issue form on github.com,
    /// <c>https://github.com/&lt;owner&gt;/&lt;repository&gt;/issues/new</c> with its query: on github.com's own port, with no user
    /// in it and nothing after the query. The store's forms are GitHub issue forms, and <c>plugin submit</c> hands this
    /// address to the person's browser, where they are signed in, so whatever a catalog says, no other page is opened: not
    /// another page of github.com (an app's consent page, a repository's settings), and not another site.
    /// </summary>
    private static Uri? Form(string? named) =>
        Uri.TryCreate(named, UriKind.Absolute, out var form)
        && form.Scheme == Uri.UriSchemeHttps
        && string.Equals(form.IdnHost, "github.com", StringComparison.OrdinalIgnoreCase)
        && form.IsDefaultPort
        && form.UserInfo.Length == 0
        && form.Fragment.Length == 0
        && IssueForm().IsMatch(form.AbsolutePath)
            ? form
            : null;

    /// <summary>
    /// The path of a repository's new-issue form: an owner as GitHub names one (letters, digits and dashes) and a repository
    /// (letters, digits, dots, dashes and underscores), with nothing escaped and no other segment.
    /// </summary>
    [GeneratedRegex(@"\A/[A-Za-z0-9](?:[A-Za-z0-9-]{0,38})/[A-Za-z0-9._-]{1,100}/issues/new\z", RegexOptions.CultureInvariant)]
    private static partial Regex IssueForm();

    private static PluginCatalogException Invalid(Uri address, string why) =>
        new(PluginCatalogException.Invalid, $"What {address} answered is not a plugin catalog this Jason reads: {RenderText.Escaped(why)}.");

    private sealed record Wire(string? GeneratedAt, JsonElement? Plugins, WireLinks? Links);

    private sealed record WireLinks(string? Submit, string? Update);

    private sealed record WireEntry(
        string? Id,
        string? Name,
        string? Description,
        string? Author,
        string? Version,
        string? Kind,
        string? SourceType,
        string? Availability,
        string? Category,
        List<string>? Tags,
        string? Repo,
        string? Path,
        string? Digest,
        List<string>? Operations,
        WireCapabilities? Capabilities,
        string? License,
        int? Stars,
        string? Url);

    private sealed record WireCapabilities(
        List<string>? Http,
        bool HttpAnyGrantedHost,
        List<string>? Exec,
        List<string>? Env,
        List<string>? Api,
        bool Files,
        List<string>? Subscriptions);
}
