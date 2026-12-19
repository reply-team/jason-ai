using System.Net;
using System.Text;
using Jason.Contracts.Api;
using Jason.Contracts.Discovery;
using Jason.Contracts.Plugins;
using Jason.Runtime.Journal;
using Jason.Runtime.Plugins.Registry;
using Microsoft.Extensions.DependencyInjection;

namespace Jason.Runtime.Tests.Plugins;

/// <summary>
/// <c>plugin.validate</c>: the checks a reload makes of one package, run on a folder of this machine, and its digest. It
/// loads nothing — the snapshot, the last reload's report and the journal stay as they were — and it answers a package a
/// reload would refuse with the problem codes the reload gives it, and adds refusals of its own that a reload does not make
/// (a link, too many folders, a manifest over its size, an entry module under a hidden name). The folder is held to where a
/// package may be read from:
/// an absolute path, a folder that is there, and none of the account's or the runtime's own places but the plugins
/// directory.
/// </summary>
public sealed class PluginValidateTests : IDisposable
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>A folder of the test's own, apart from the data directory and its home, where an author keeps a package.</summary>
    private readonly string _workspace = Path.Combine(Path.GetTempPath(), "jason-validate-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_workspace))
        {
            // The links a test made in a package are taken off first, each by itself, so the delete never goes through one.
            foreach (var top in new DirectoryInfo(_workspace).EnumerateFileSystemInfos("*", new EnumerationOptions { AttributesToSkip = 0 }))
            {
                if (top.LinkTarget is not null || top.Attributes.HasFlag(FileAttributes.ReparsePoint))
                {
                    top.Delete();
                }
            }

            foreach (var package in new DirectoryInfo(_workspace).EnumerateDirectories())
            {
                foreach (var entry in package.EnumerateFileSystemInfos("*", new EnumerationOptions { AttributesToSkip = 0 }))
                {
                    if (entry.LinkTarget is not null || entry.Attributes.HasFlag(FileAttributes.ReparsePoint))
                    {
                        entry.Delete();
                    }
                }
            }

            Directory.Delete(_workspace, recursive: true);
        }
    }

    [Fact]
    public async Task A_package_is_answered_as_a_reload_would_load_it_and_nothing_is_loaded()
    {
        await using var api = await StartAsync();
        var registry = api.Resolve<PluginRegistry>();
        var snapshot = registry.Snapshot.Id;
        var report = registry.LastReload;
        var reloads = (await ReloadedAsync(api)).Items.Count;
        var folder = Package("outside-only", TestPlugins.Manifest("outside-only"));

        var plugin = await api.PostOkAsync<PluginDto>(Operations.PluginValidate, new { path = folder }, Ct);

        Assert.Equal("outside-only", plugin.Id);
        Assert.Equal("1.0.0", plugin.Version);
        Assert.Equal(PluginStatus.Valid, plugin.Status);
        Assert.Empty(plugin.Problems);
        Assert.Equal(folder, plugin.Root);
        Assert.Equal(PackageDigest.Compute(folder).Digest, plugin.Digest);

        // Nothing was loaded: the same snapshot, the same report of the last reload, no reload journaled, and the package
        // is not in the registry's answer.
        Assert.Equal(snapshot, registry.Snapshot.Id);
        Assert.Same(report, registry.LastReload);
        Assert.Equal(reloads, (await ReloadedAsync(api)).Items.Count);
        var listed = await api.PostOkAsync<PluginRegistryDto>(Operations.PluginList, null, Ct);
        Assert.Equal(snapshot, listed.Snapshot.Id);
        Assert.Equal([TestPlugins.FakeProviderId], listed.Plugins.Select(loaded => loaded.Id));
    }

    /// <summary>
    /// A copy of a loaded plugin, edited elsewhere, is read from where it is: the answer is the copy's digest and root, and
    /// the loaded one stays the one in force.
    /// </summary>
    [Fact]
    public async Task A_copy_of_a_loaded_plugin_is_read_from_its_own_folder_and_the_loaded_one_stays()
    {
        await using var api = await StartAsync();
        var folder = Path.Combine(_workspace, TestPlugins.FakeProviderId);
        TestPlugins.Copy(TestPlugins.FakeProviderSource, folder);
        File.AppendAllText(Path.Combine(folder, "main.js"), "\n// edited\n");
        var loaded = api.Resolve<PluginRegistry>().Snapshot.Find(TestPlugins.FakeProviderId)!;

        var plugin = await api.PostOkAsync<PluginDto>(Operations.PluginValidate, new { path = folder }, Ct);

        Assert.Equal(folder, plugin.Root);
        Assert.Equal(PackageDigest.Compute(folder).Digest, plugin.Digest);
        Assert.NotEqual(loaded.Digest, plugin.Digest);
        Assert.Same(loaded, api.Resolve<PluginRegistry>().Snapshot.Find(TestPlugins.FakeProviderId));
    }

    /// <summary>A package a reload would refuse is refused here with the codes that reload gives it, each located in the same words.</summary>
    [Fact]
    public async Task A_broken_manifest_is_refused_with_the_codes_and_places_a_reload_gives_it()
    {
        var manifest = TestPlugins.Manifest("broken-one", extra: "colour: blue\n").Replace("kind: provider", "kind: sorcerer", StringComparison.Ordinal);
        await using var api = await StartAsync(paths => TestPlugins.Write(paths, "broken-one", manifest, "export function invoke() {}"));
        var folder = Package("broken-one", manifest);

        var refused = await api.PostErrorAsync(Operations.PluginValidate, new { path = folder }, HttpStatusCode.Conflict, Ct);
        var reload = await api.PostErrorAsync(Operations.PluginReload, null, HttpStatusCode.Conflict, Ct);

        Assert.Equal("plugin_invalid", refused.Code);
        Assert.False(refused.Retryable);
        Assert.Equal("plugin_reload_rejected", reload.Code);
        Assert.NotEmpty(refused.Details!);
        Assert.Equal(
            reload.Details!.Select(detail => (detail.Field, detail.Code)),
            refused.Details!.Select(detail => (detail.Field, detail.Code)));
        Assert.Contains(refused.Details!, detail => detail.Code == "unknown_field" && detail.Field == "broken-one/plugin.yaml#colour");
        Assert.Contains(refused.Details!, detail => detail.Code == "kind_invalid");
    }

    /// <summary>
    /// The refusal says it is the validation's: some of its problems are a reload's, and some are the validation's own,
    /// stricter checks of a folder anyone may name (a link, a package's folders past the most, a manifest past its size, an
    /// entry module under a hidden name), which a reload of the same package does not make. It never says a reload would
    /// refuse a package a reload loads.
    /// </summary>
    [Fact]
    public async Task The_refusal_is_the_validations_own_and_never_says_a_reload_would_refuse_the_package()
    {
        await using var api = await StartAsync();
        var folder = Package("linked-one", TestPlugins.Manifest("linked-one"));
        MakeLink(Path.Combine(folder, "shared"), _workspace);

        var refused = await api.PostErrorAsync(Operations.PluginValidate, new { path = folder }, HttpStatusCode.Conflict, Ct);

        Assert.Equal("plugin_invalid", refused.Code);
        Assert.Equal("package_unreadable", Assert.Single(refused.Details!).Code);
        Assert.DoesNotContain("reload would refuse", refused.Message, StringComparison.OrdinalIgnoreCase);
        Assert.StartsWith("The validation refuses this package: 1 problem(s)", refused.Message, StringComparison.Ordinal);
        Assert.Contains("the validation's own", refused.Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// An entry module under a hidden name would run and never be hashed, since the digest leaves out every path with a
    /// segment that starts with a dot: a validation refuses it at <c>entry.module</c>, as one of its own refusals, whether
    /// the hidden folder is a plain one or a link, which it never follows to look for the module. A reload is not changed by
    /// it: the same package placed in the plugins directory still loads.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task An_entry_module_under_a_hidden_name_is_refused_by_a_validation_and_a_reload_still_loads_it(bool linked)
    {
        const string code = "export function invoke() { return { result: {} }; }";
        var manifest = TestPlugins.Manifest("hides-code", extra: "entry:\n  module: .dist/main.js\n");
        await using var api = await StartAsync(paths => TestPlugins.Write(paths, "hides-code", manifest, code, new Dictionary<string, string> { [".dist/main.js"] = code }));
        Assert.NotNull(api.Resolve<PluginRegistry>().Snapshot.Find("hides-code"));
        var folder = Package("hides-code", manifest);
        var hidden = Path.Combine(folder, ".dist");
        if (linked)
        {
            var elsewhere = Path.Combine(_workspace, "elsewhere");
            Directory.CreateDirectory(elsewhere);
            File.WriteAllText(Path.Combine(elsewhere, "main.js"), code);
            MakeLink(hidden, elsewhere);
        }
        else
        {
            Directory.CreateDirectory(hidden);
            File.WriteAllText(Path.Combine(hidden, "main.js"), code);
        }

        var refused = await api.PostErrorAsync(Operations.PluginValidate, new { path = folder }, HttpStatusCode.Conflict, Ct);

        Assert.Equal("plugin_invalid", refused.Code);
        var detail = Assert.Single(refused.Details!);
        Assert.Equal(("hides-code/plugin.yaml#entry.module", "field_invalid"), (detail.Field, detail.Code));
        Assert.Contains("dot", detail.Message, StringComparison.Ordinal);
    }

    /// <summary>An entry module named from the package's own folder, <c>./main.js</c>, is no hidden name: it is hashed, and valid.</summary>
    [Fact]
    public async Task An_entry_module_named_from_the_package_folder_is_not_a_hidden_name()
    {
        await using var api = await StartAsync();
        var folder = Package("dot-slash", TestPlugins.Manifest("dot-slash", extra: "entry:\n  module: ./main.js\n"));

        var plugin = await api.PostOkAsync<PluginDto>(Operations.PluginValidate, new { path = folder }, Ct);

        Assert.Equal(PluginStatus.Valid, plugin.Status);
    }

    [Fact]
    public async Task A_folder_named_other_than_its_id_is_refused_as_a_reload_refuses_it()
    {
        await using var api = await StartAsync();
        var folder = Package("my-checkout", TestPlugins.Manifest("my-plugin"));

        var refused = await api.PostErrorAsync(Operations.PluginValidate, new { path = folder }, HttpStatusCode.Conflict, Ct);

        Assert.Equal("plugin_invalid", refused.Code);
        Assert.Contains(refused.Details!, detail => detail.Code == "id_mismatch");
    }

    /// <summary>
    /// The id is compared with the folder's name as it is on disk, as a reload, which reads the name from the directory,
    /// compares it: where the file system ignores case (Windows, and macOS by default), a folder named in another case is
    /// the same folder and passes.
    /// </summary>
    [Fact]
    public async Task The_id_is_compared_with_the_folders_name_as_it_is_on_disk()
    {
        await using var api = await StartAsync();
        Package("acme-crm", TestPlugins.Manifest("acme-crm"));
        var spelt = Path.Combine(_workspace, "ACME-CRM");
        Assert.SkipUnless(Directory.Exists(spelt), "This file system tells names apart by case, so a folder is named only one way.");

        var plugin = await api.PostOkAsync<PluginDto>(Operations.PluginValidate, new { path = spelt }, Ct);

        Assert.Equal("acme-crm", plugin.Id);
        Assert.Equal(PluginStatus.Valid, plugin.Status);
    }

    /// <summary>A folder with no manifest is no package: a reload passes it by, and a validation says why it is none.</summary>
    [Fact]
    public async Task A_folder_with_no_manifest_is_refused_as_no_package()
    {
        await using var api = await StartAsync();
        var folder = Path.Combine(_workspace, "no-manifest");
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "main.js"), "export function invoke() {}");

        var refused = await api.PostErrorAsync(Operations.PluginValidate, new { path = folder }, HttpStatusCode.Conflict, Ct);

        var detail = Assert.Single(refused.Details!);
        Assert.Equal("manifest_missing", detail.Code);
        Assert.Equal("no-manifest/plugin.yaml#plugin.yaml", detail.Field);
    }

    /// <summary>A package over the size a digest is computed for has none: it is refused as a reload refuses it, before any hash.</summary>
    [Fact]
    public async Task A_package_too_large_to_hash_is_refused_and_given_no_digest()
    {
        await using var api = await StartAsync();
        var folder = Package("too-many", TestPlugins.Manifest("too-many"));
        for (var file = 0; file < PackageDigest.MaxFiles; file++)
        {
            File.WriteAllText(Path.Combine(folder, $"f{file}.txt"), "x");
        }

        var (status, body) = await api.PostAsync(Operations.PluginValidate, new { path = folder }, Ct);

        Assert.Equal(HttpStatusCode.Conflict, status);
        Assert.Contains("\"package_too_large\"", body, StringComparison.Ordinal);
        Assert.DoesNotContain("sha256:", body, StringComparison.Ordinal);
    }

    /// <summary>
    /// A link inside the folder is not followed: a junction back to the package itself is refused as a link, at once, so
    /// a walk never descends into it.
    /// </summary>
    [Fact]
    public async Task A_link_inside_the_package_back_to_itself_is_refused_without_being_followed()
    {
        await using var api = await StartAsync();
        var folder = Package("loops", TestPlugins.Manifest("loops"));
        MakeLink(Path.Combine(folder, "a"), folder);

        var refused = await api.PostErrorAsync(Operations.PluginValidate, new { path = folder }, HttpStatusCode.Conflict, Ct);

        var detail = Assert.Single(refused.Details!);
        Assert.Equal("package_unreadable", detail.Code);
        Assert.Contains("'a'", detail.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(_workspace, detail.Message, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Two links back to the package, which a walk that followed them would double at every level, are refused as quickly as one.</summary>
    [Fact]
    public async Task Two_links_back_to_the_package_are_refused_at_once()
    {
        await using var api = await StartAsync();
        var folder = Package("doubles", TestPlugins.Manifest("doubles"));
        MakeLink(Path.Combine(folder, "a"), folder);
        MakeLink(Path.Combine(folder, "b"), folder);

        var refused = await api.PostErrorAsync(Operations.PluginValidate, new { path = folder }, HttpStatusCode.Conflict, Ct)
            .WaitAsync(TimeSpan.FromSeconds(30), Ct);

        Assert.Equal("package_unreadable", Assert.Single(refused.Details!).Code);
    }

    /// <summary>
    /// A link inside the package that leads into the data directory is refused at the link itself, by its name inside the
    /// package, and the refusal names neither where it leads nor anything there.
    /// </summary>
    [Fact]
    public async Task A_link_inside_the_package_into_the_data_directory_is_refused_at_the_link_and_names_nothing_there()
    {
        await using var api = await StartAsync();
        var folder = Package("reaches-in", TestPlugins.Manifest("reaches-in"));
        MakeLink(Path.Combine(folder, "config"), api.Paths.ConfigDirectory);

        var refused = await api.PostErrorAsync(Operations.PluginValidate, new { path = folder }, HttpStatusCode.Conflict, Ct);

        var detail = Assert.Single(refused.Details!);
        Assert.Equal("package_unreadable", detail.Code);
        Assert.Contains("'config' is a link", detail.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(api.Paths.Root, detail.Message, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(Path.GetFileName(api.Paths.UserSettingsFile), detail.Message, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(Path.GetFileName(api.Paths.UserSettingsFile), refused.Message, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// A manifest larger than any a plugin needs is refused by its size, before a byte of it is read: the file is held open
    /// by another handle that lets nobody read it, so a validation that opened it would be refused it as unreadable instead.
    /// </summary>
    [Fact]
    public async Task A_manifest_over_its_size_is_refused_before_it_is_read()
    {
        await using var api = await StartAsync();
        var manifest = TestPlugins.Manifest("vast") + "# " + new string('x', (int)PluginValidation.MaxManifestBytes) + "\n";
        var folder = Package("vast", manifest);
        using var held = new FileStream(Path.Combine(folder, "plugin.yaml"), FileMode.Open, FileAccess.ReadWrite, FileShare.None);

        var refused = await api.PostErrorAsync(Operations.PluginValidate, new { path = folder }, HttpStatusCode.Conflict, Ct);

        var detail = Assert.Single(refused.Details!);
        Assert.Equal("package_too_large", detail.Code);
        Assert.Equal("vast/plugin.yaml#plugin.yaml", detail.Field);
    }

    /// <summary>A manifest that is a link to a file elsewhere is refused as a link, where the platform lets this account make one.</summary>
    [Fact]
    public async Task A_manifest_that_is_a_link_is_refused()
    {
        await using var api = await StartAsync();
        var folder = Package("linked-manifest", TestPlugins.Manifest("linked-manifest"));
        var elsewhere = Path.Combine(_workspace, "elsewhere.yaml");
        File.Move(Path.Combine(folder, "plugin.yaml"), elsewhere);
        try
        {
            File.CreateSymbolicLink(Path.Combine(folder, "plugin.yaml"), elsewhere);
        }
        catch (Exception exception) when (OperatingSystem.IsWindows() && exception is IOException or UnauthorizedAccessException)
        {
            Assert.Skip("This account may not make a symbolic link to a file (Windows without Developer Mode).");
        }

        var refused = await api.PostErrorAsync(Operations.PluginValidate, new { path = folder }, HttpStatusCode.Conflict, Ct);

        var detail = Assert.Single(refused.Details!);
        Assert.Equal("package_unreadable", detail.Code);
        Assert.Contains("'plugin.yaml'", detail.Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// A hidden entry is outside the package, as the digest has it: it is neither counted nor walked into, so a link there
    /// is never followed and refuses nothing.
    /// </summary>
    [Fact]
    public async Task A_hidden_entry_is_not_walked_into_and_a_link_there_refuses_nothing()
    {
        await using var api = await StartAsync();
        var folder = Package("keeps-git", TestPlugins.Manifest("keeps-git"));
        Directory.CreateDirectory(Path.Combine(folder, ".git"));
        File.WriteAllText(Path.Combine(folder, ".git", "HEAD"), "ref: refs/heads/main\n");
        MakeLink(Path.Combine(folder, ".loop"), folder);

        var plugin = await api.PostOkAsync<PluginDto>(Operations.PluginValidate, new { path = folder }, Ct);

        Assert.Equal(PluginStatus.Valid, plugin.Status);
        Assert.Equal(
            PackageDigest.Compute([.. new[] { "main.js", "plugin.yaml" }.Select(name =>
            {
                var full = Path.Combine(folder, name);
                return new PackageFile(name, new FileInfo(full).Length, () => File.OpenRead(full));
            })]).Digest,
            plugin.Digest);
    }

    /// <summary>The walk counts the folders it enters as it goes, and stops past the most a package may hold, with no file in any.</summary>
    [Fact]
    public async Task A_package_of_more_folders_than_a_package_may_hold_is_refused()
    {
        await using var api = await StartAsync();
        var folder = Package("many-folders", TestPlugins.Manifest("many-folders"));
        for (var made = 0; made <= PackageDigest.MaxFiles; made++)
        {
            Directory.CreateDirectory(Path.Combine(folder, "d" + made.ToString(System.Globalization.CultureInfo.InvariantCulture)));
        }

        var refused = await api.PostErrorAsync(Operations.PluginValidate, new { path = folder }, HttpStatusCode.Conflict, Ct);

        Assert.Equal("package_too_large", Assert.Single(refused.Details!).Code);
    }

    [Fact]
    public async Task A_folder_that_is_not_there_is_refused_and_nothing_is_made()
    {
        await using var api = await StartAsync();
        var folder = Path.Combine(_workspace, "nowhere", "ghost");

        var refused = await api.PostErrorAsync(Operations.PluginValidate, new { path = folder }, HttpStatusCode.BadRequest, Ct);

        Assert.Equal("validation_failed", refused.Code);
        Assert.Equal(("path", "not_found"), (Assert.Single(refused.Details!).Field, refused.Details![0].Code));
        Assert.False(Directory.Exists(folder));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("relative/package")]
    [InlineData("~/package")]
    public async Task A_path_that_is_not_absolute_is_refused(string? path)
    {
        await using var api = await StartAsync();

        var refused = await api.PostErrorAsync(Operations.PluginValidate, new { path }, HttpStatusCode.BadRequest, Ct);

        Assert.Equal(("path", "not_absolute"), (Assert.Single(refused.Details!).Field, refused.Details![0].Code));
    }

    /// <summary>
    /// The places no package is read from, as the harness's rule names them: the home, a folder holding it and the top of
    /// a drive, the data directory, a folder holding it and its own entries; the sentence never says the path back. A
    /// package placed in the plugins directory is read, since that is where a reload reads it.
    /// </summary>
    [Fact]
    public async Task The_home_the_data_directory_and_its_own_entries_are_refused_and_the_plugins_directory_is_read()
    {
        await using var api = await StartAsync();
        var home = TempDataDir.HomeOf(api.Paths.Root);
        Directory.CreateDirectory(home);
        var refusedPlaces = new[]
        {
            home,
            Path.GetDirectoryName(home)!,
            Path.GetPathRoot(api.Paths.Root)!,
            api.Paths.Root,
            api.Paths.ConfigDirectory,
            Path.Combine(api.Paths.Root, "logs"),
        };

        foreach (var place in refusedPlaces)
        {
            Assert.True(Directory.Exists(place), $"The place this test holds is not there: {place}");
            var refused = await api.PostErrorAsync(Operations.PluginValidate, new { path = place }, HttpStatusCode.BadRequest, Ct);
            var detail = Assert.Single(refused.Details!);
            Assert.Equal(("path", "not_allowed"), (detail.Field, detail.Code));
            Assert.DoesNotContain(place, detail.Message, StringComparison.OrdinalIgnoreCase);
        }

        var placed = await api.PostOkAsync<PluginDto>(Operations.PluginValidate, new { path = api.Paths.PluginPackageDirectory(TestPlugins.FakeProviderId) }, Ct);
        Assert.Equal(TestPlugins.FakeProviderId, placed.Id);
        Assert.Equal(api.Resolve<PluginRegistry>().Snapshot.Find(TestPlugins.FakeProviderId)!.Digest, placed.Digest);
    }

    /// <summary>
    /// A share is refused on Windows in every spelling, decided from the spelling before anything is reached: the host's
    /// name is one no resolver answers, so nothing is asked of a network either way.
    /// </summary>
    [Theory]
    [InlineData(@"\\host.invalid\share\x")]
    [InlineData("//host.invalid/share/x")]
    [InlineData(@"\\?\UNC\host.invalid\share\x")]
    [InlineData(@"\\.\UNC\host.invalid\share\x")]
    public async Task A_share_is_refused_on_windows_in_every_spelling(string path)
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Only Windows names a share in a path; elsewhere a share is a folder it is mounted at.");
        await using var api = await StartAsync();

        var refused = await api.PostErrorAsync(Operations.PluginValidate, new { path }, HttpStatusCode.BadRequest, Ct)
            .WaitAsync(TimeSpan.FromSeconds(30), Ct);

        var detail = Assert.Single(refused.Details!);
        Assert.Equal(("path", "not_allowed"), (detail.Field, detail.Code));
        Assert.DoesNotContain("host.invalid", detail.Message, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// A folder named through a symbolic link that leads to a share is refused as a share is, before anything is reached:
    /// the link is read where the path names it or a folder above it, never followed, and the share's address is one on
    /// this machine that holds no such share, so nothing would be read from it either way.
    /// </summary>
    [Theory]
    [InlineData("")]
    [InlineData("pkg")]
    public async Task A_symbolic_link_to_a_share_is_refused_on_windows_before_it_is_followed(string below)
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Only Windows names a share in a path; elsewhere a share is a folder it is mounted at.");
        await using var api = await StartAsync();
        Directory.CreateDirectory(_workspace);
        var link = Path.Combine(_workspace, "to-share");
        try
        {
            Directory.CreateSymbolicLink(link, @"\\127.0.0.1\jason-no-such-share\x");
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Assert.Skip("This account may not make a symbolic link (Windows without Developer Mode).");
        }

        var path = below.Length == 0 ? link : Path.Combine(link, below);
        var refused = await api.PostErrorAsync(Operations.PluginValidate, new { path }, HttpStatusCode.BadRequest, Ct)
            .WaitAsync(TimeSpan.FromSeconds(30), Ct);

        var detail = Assert.Single(refused.Details!);
        Assert.Equal(("path", "not_allowed"), (detail.Field, detail.Code));
        Assert.DoesNotContain("127.0.0.1", detail.Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// How a path is judged before anything is reached through it, with the links a machine would hold given by hand: each
    /// part is read for where it leads, nearest the top first, and a link is replaced by its target and judged again, so a
    /// link to a share, a folder below one, a link that leads to another that leads to a share, a relative link and a
    /// device-spelt target are each refused, and a path whose links all stay on this machine is not.
    /// </summary>
    [Theory]
    [InlineData(@"C:\work\to-share", true)]
    [InlineData(@"C:\work\to-share\pkg", true)]
    [InlineData(@"C:\work\to-local\pkg", true)]
    [InlineData(@"C:\work\relative\pkg", true)]
    [InlineData(@"C:\work\device\pkg", true)]
    [InlineData(@"C:\work\round\pkg", true)]
    [InlineData(@"C:\work\stays\pkg", false)]
    [InlineData(@"C:\work\plain\pkg", false)]
    public void A_path_is_judged_by_where_each_link_in_it_leads_before_it_is_followed(string path, bool elsewhere)
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Only Windows names a share in a path; elsewhere a share is a folder it is mounted at.");
        var links = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            [@"C:\work\to-share"] = @"\\host.invalid\share\x",
            [@"C:\work\to-local"] = @"C:\other",
            [@"C:\other\pkg"] = @"\\host.invalid\share\y",
            [@"C:\work\relative"] = @"..\hop",
            [@"C:\hop"] = @"\\host.invalid\share\z",
            [@"C:\work\device"] = @"\??\UNC\host.invalid\share\w",
            [@"C:\work\round"] = @"C:\work\round",
            [@"C:\work\stays"] = @"C:\kept",
        };

        Assert.Equal(elsewhere, PluginValidation.LeadsElsewhere(path, at => links.GetValueOrDefault(at)));
    }

    /// <summary>
    /// A folder named through a link is held to the rules where it leads: one that leads into the data directory, to an
    /// entry other than its plugins directory, is refused as that entry is.
    /// </summary>
    [Fact]
    public async Task A_folder_that_is_a_link_into_the_data_directory_is_refused_where_it_leads()
    {
        await using var api = await StartAsync();
        Directory.CreateDirectory(_workspace);
        var link = Path.Combine(_workspace, "config");
        MakeLink(link, api.Paths.ConfigDirectory);

        var refused = await api.PostErrorAsync(Operations.PluginValidate, new { path = link }, HttpStatusCode.BadRequest, Ct);

        var detail = Assert.Single(refused.Details!);
        Assert.Equal(("path", "not_allowed"), (detail.Field, detail.Code));
        Assert.DoesNotContain(_workspace, detail.Message, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// A validation changes nothing of Jason, so a request from inside a run is answered as any other is, unlike a reload's.
    /// </summary>
    [Fact]
    public async Task A_request_from_inside_a_run_is_answered()
    {
        await using var api = await StartAsync();
        var folder = Package("from-a-run", TestPlugins.Manifest("from-a-run"));

        var (status, _) = await api.PostAsync(
            Operations.PluginValidate,
            new { path = folder },
            new Dictionary<string, string> { [Contracts.Execution.ExecutionEnvironment.AttemptHeader] = "att_01JBZ3X7Q9K2M4N6P8R0S2T4V6" },
            Ct);

        Assert.Equal(HttpStatusCode.OK, status);
    }

    /// <summary>
    /// Every skeleton <c>jason plugin new</c> writes passes the checks a reload makes, written for an id of the author's
    /// own: valid, with no problem, its kind the kind it was written as.
    /// </summary>
    [Theory]
    [MemberData(nameof(SkeletonKinds))]
    public async Task Each_skeleton_plugin_new_writes_passes_the_checks_a_reload_makes(string kind)
    {
        await using var api = await StartAsync();
        var id = "acme-" + kind;
        var folder = Path.Combine(_workspace, id);
        Cli.Plugins.PluginTemplates.Write(folder, kind, id);

        var plugin = await api.PostOkAsync<PluginDto>(Operations.PluginValidate, new { path = folder }, Ct);

        Assert.Equal(id, plugin.Id);
        Assert.Equal(kind, Jason.Runtime.Persistence.SnakeCase.Convert(plugin.Kind.ToString()));
        Assert.Equal(PluginStatus.Valid, plugin.Status);
        Assert.Empty(plugin.Problems);
    }

    /// <summary>A skeleton is carried for every kind a manifest declares, and for nothing else.</summary>
    [Fact]
    public void A_skeleton_is_carried_for_every_kind_of_plugin()
    {
        Assert.Equal(
            Enum.GetNames<PluginKind>().Select(Jason.Runtime.Persistence.SnakeCase.Convert).Order(StringComparer.Ordinal),
            Cli.Plugins.PluginTemplates.Kinds);
    }

    public static TheoryData<string> SkeletonKinds() => [.. Cli.Plugins.PluginTemplates.Kinds];

    private string Package(string folderName, string manifest)
    {
        var folder = Path.Combine(_workspace, folderName);
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "plugin.yaml"), manifest, new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(folder, "main.js"), "export function invoke() { return { result: {} }; }", new UTF8Encoding(false));
        return folder;
    }

    /// <summary>A link to a folder: a junction on Windows, which an account without the link privilege may still make.</summary>
    private static void MakeLink(string link, string target)
    {
        if (OperatingSystem.IsWindows())
        {
            Assert.True(ExecutableResolverTests.TryJunction(link, target), "a junction could not be made.");
            return;
        }

        Directory.CreateSymbolicLink(link, target);
    }

    private static Task<Page<JournalEntryDto>> ReloadedAsync(RuntimeApiFixture api) =>
        api.PostOkAsync<Page<JournalEntryDto>>(Operations.JournalList, new { Kind = JournalKinds.PluginsReloaded }, Ct);

    private static Task<RuntimeApiFixture> StartAsync(Action<JasonPaths>? more = null) =>
        RuntimeApiFixture.StartAsync(
            Ct,
            prepare: paths =>
            {
                File.WriteAllText(paths.UserSettingsFile, RuntimeApiFixture.DispatcherOff);
                TestPlugins.InstallFakeProvider(paths);
                more?.Invoke(paths);
            },
            configureServices: services => services.AddSingleton(TestPlugins.SearchPath));
}
