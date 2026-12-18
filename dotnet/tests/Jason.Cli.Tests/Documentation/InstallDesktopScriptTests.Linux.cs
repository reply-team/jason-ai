using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text;
using Jason.Contracts.Update;
using Jason.Runtime.Tests;

namespace Jason.Cli.Tests.Documentation;

/// <summary>
/// install.sh's Linux routes, run by sh against a feed of the test's own: with apt, the release's deb installed by apt with
/// one password, then set up by the jason the package carries; without apt, the AppImage placed per account, its menu
/// entry, icons and the copy of its jason written, then set up by that copy; and the refusals of each, said before
/// anything is downloaded or changed.
/// </summary>
/// <remarks>
/// Nothing real is installed or asked. The commands that decide the route and do the privileged act are stand-ins, and
/// the PATH holds them and links to the system's own tools the script needs and nothing else, so a row decides which of
/// apt-get, dpkg, pkexec, unshare and fusermount3 the machine has. The stand-in pkexec runs the stand-in apt-get, which
/// "installs" the deb by putting a stand-in carried jason in the place the script's copy names as the deb's; or says what
/// a row gives it on stderr and exits as the real one does. The AppImage is a shell script that answers
/// --appimage-extract as the AppImage runtime does, with the files the real one holds at those paths. The carried jason
/// is the macOS rows' stand-in: it logs each call and prints a row's report. A terminal (/dev/tty) is never there under
/// the test runner, so sudo's half of the apt route is CI's apt-route leg's, which gives it one.
/// </remarks>
public sealed partial class InstallDesktopScriptTests
{
    private const string LinuxVersion = "0.49.1";

    /// <summary>
    /// With apt and no terminal - an agent runs the line in the person's session - the deb is downloaded, checked, and
    /// installed by apt through pkexec, whose dialog asks the password once, with the package lock waited for ten minutes
    /// and the whole run for longer, so apt's own answer comes first; then the jason the package carries sets the machine up,
    /// and the last line is the full path of jason. apt's options are handed as one argument each, a proxy's value with a
    /// space in it included, and the deb by its full path under a relative TMPDIR: apt reads an argument as a file only when
    /// it begins with / or ./, and pkexec runs apt from the root folder. Catches a bound that ends the wait while apt still
    /// waits on the lock, an option split where the person's proxy holds a space, and a package name made of the path.
    /// </summary>
    [Fact]
    [Critical(Family.I1, "install.sh installs the deb on Linux with apt only once its checksum holds, and sets it up")]
    [UnsupportedOSPlatform("windows")]
    public void Linux_with_apt_the_deb_is_installed_by_apt_through_the_desktop_s_dialog_then_set_up()
    {
        var linux = Linux.Start(_tree, apt: true);
        Directory.CreateDirectory(Path.Combine(linux.WorkingDirectory, "relative-tmp"));
        linux.Variables["TMPDIR"] = "relative-tmp";
        linux.Variables["http_proxy"] = "http://proxy.example.test:3128/a b";
        // The machine running the row may have its own; this row's count holds the one proxy it gives.
        linux.Variables["https_proxy"] = string.Empty;

        var run = linux.Run(linux.Feed());

        Assert.True(run.Exit == 0, run.Stdout + run.Stderr);
        var calls = linux.Calls();
        var install = Assert.Single(calls, call => call.StartsWith("pkexec ", StringComparison.Ordinal));
        Assert.StartsWith($"pkexec {Path.Combine(linux.SystemBin, "apt-get")} install -y -o DPkg::Lock::Timeout=600 ", install, StringComparison.Ordinal);
        Assert.Contains("-o Acquire::http::Proxy=http://proxy.example.test:3128/a b ", install, StringComparison.Ordinal);
        Assert.Contains($" {Path.Combine(linux.WorkingDirectory, "relative-tmp")}/", install, StringComparison.Ordinal);
        Assert.Equal("apt-get-arguments 11|", Assert.Single(calls, call => call.StartsWith("apt-get-arguments ", StringComparison.Ordinal)));
        Assert.EndsWith("/jason-desktop-linux-x64.deb|", install, StringComparison.Ordinal);
        var bound = Assert.Single(calls, call => call.StartsWith("timeout ", StringComparison.Ordinal));
        Assert.True(int.Parse(bound["timeout ".Length..^1], System.Globalization.CultureInfo.InvariantCulture) > 600, bound);
        Assert.Equal($"install --roles|{linux.Data}", calls[^1]);
        Assert.True(File.Exists(linux.DebCarried), run.Stdout + run.Stderr);
        Assert.Empty(linux.InApplications());
        Assert.Equal($"A terminal opened from now on finds jason by name; this one, and an agent's session already running, call it by its full path: {Path.Combine(linux.Home, ".local", "bin", "jason")}", Lines(run.Stdout)[^1]);
    }

    /// <summary>
    /// Where the password could not be asked or was not given, the line refuses in the words of the case, read from pkexec's
    /// and apt's own words and never from an exit code alone: the dialog dismissed (and, for an account that is not an
    /// administrator, who can type a password there), no agent to ask in, the system's dialog failing, the package lock held
    /// for ten minutes (apt's own words, also where the line's bound passed while apt waited), the dialog left unanswered
    /// until the line's bound ended it, no pkexec at all, and apt itself failing. Nothing is set up after any of them.
    /// Catches apt's lock read as an unanswered dialog, and an unanswered dialog said as an apt that may yet install.
    /// </summary>
    [Theory]
    [InlineData("Error executing command as another user: Request dismissed", 126, "user sudo", "The install needs an administrator's password once, and none was given, so nothing was installed. Run the line again to be asked again.")]
    [InlineData("Error executing command as another user: Not authorized", 127, "user", "This account is not an administrator: an administrator of this computer can type their password in that dialog, or install the package for you.")]
    [InlineData("Error executing command as another user: No authentication agent found.", 127, "user sudo", "this session has no way to ask for it: run the line in a terminal of your desktop")]
    [InlineData("Error getting authority: Error initializing authority: Could not connect: No such file or directory", 127, "user sudo", "this session has no way to ask for it: run the line in a terminal of your desktop")]
    [InlineData("sudo-rs: Maximum 3 incorrect authentication attempts", 1, "user sudo", "The install needs an administrator's password once, and none was given, so nothing was installed.")]
    [InlineData("GDBus.Error:org.freedesktop.DBus.Error.NoReply: Message recipient disconnected from message bus without replying", 127, "user sudo", "The system's password dialog failed, so nothing was installed. Sign out and back in (or restart), then run the line again.")]
    [InlineData("E: Could not get lock /var/lib/dpkg/lock-frontend. It is held by process 1234 (unattended-upgr)", 100, "user sudo", "Another installation (Ubuntu's own updates, likely) held the package system for ten minutes, so nothing was installed")]
    [InlineData("E: Could not get lock /var/lib/dpkg/lock-frontend. It is held by process 1234 (unattended-upgr)", 124, "user sudo", "Another installation (Ubuntu's own updates, likely) held the package system for ten minutes, so nothing was installed")]
    [InlineData("", 124, "user sudo", "The password dialog was not answered within 20 minutes, so nothing was installed. Run the line again to be asked again.")]
    [InlineData("E: Sub-process /usr/bin/dpkg returned an error code (1)", 100, "user sudo", "Jason Desktop was not installed whole: apt said why above. sudo dpkg --configure -a finishes it, or sudo apt purge jason-desktop takes it off.")]
    [InlineData(null, 0, "user sudo", "this session has no way to ask for it: run the line in a terminal of your desktop")]
    // pkexec's exit for a dialog dismissed, 126, read where its words are none the line knows, as a desktop's own language
    // words them.
    [InlineData("Error executing command as another user: the words of the desktop's own language", 126, "user sudo", "The install needs an administrator's password once, and none was given, so nothing was installed. Run the line again to be asked again.")]
    [UnsupportedOSPlatform("windows")]
    public void Linux_with_apt_a_password_not_asked_or_not_given_is_refused_in_its_own_words(string? said, int exit, string groups, string refusal)
    {
        var linux = Linux.Start(_tree, apt: true, pkexec: said is not null);
        linux.Variables["STUB_GROUPS"] = groups;
        if (said is not null)
        {
            linux.Variables["STUB_PKEXEC_SAYS"] = said;
            linux.Variables["STUB_PKEXEC_EXIT"] = exit.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        var run = linux.Run(linux.Feed());

        Assert.NotEqual(0, run.Exit);
        Assert.Contains(refusal, run.Stderr, StringComparison.Ordinal);
        Assert.DoesNotContain(linux.Calls(), call => call.StartsWith("install", StringComparison.Ordinal));
        Assert.False(File.Exists(linux.DebCarried));
    }

    /// <summary>
    /// The bound on the system's dialog ends the wait, not apt, which runs as root once the password is given: where apt
    /// installed the package all the same, the line says so and sets the machine up rather than report that nothing was
    /// installed. Catches a late answer to the dialog, or apt waiting on the package lock, read as no password given.
    /// </summary>
    [Fact]
    [UnsupportedOSPlatform("windows")]
    public void Linux_with_apt_a_bound_that_ran_out_after_apt_installed_goes_on_to_the_set_up()
    {
        var linux = Linux.Start(_tree, apt: true, pkexec: true);
        linux.Variables["STUB_PKEXEC_AFTER"] = "the bound ran out";

        var run = linux.Run(linux.Feed());

        Assert.True(run.Exit == 0, run.Stdout + run.Stderr);
        Assert.True(File.Exists(linux.DebCarried), run.Stdout + run.Stderr);
        Assert.Equal($"install --roles|{linux.Data}", linux.Calls()[^1]);
    }

    /// <summary>
    /// The programs the apt route runs, and hands to sudo or pkexec to run as root, are named by the paths Debian and Ubuntu
    /// keep them at, /usr/bin, never looked up on the PATH; and those files decide the route: an apt-get and a dpkg found on
    /// the PATH alone, where whatever started the line may have put them, are not the system's, and the line installs the
    /// AppImage. Catches a PATH that hands sudo or pkexec another program under apt's name.
    /// </summary>
    [Fact]
    [UnsupportedOSPlatform("windows")]
    public void Linux_the_apt_route_runs_the_system_s_own_tools_by_their_paths_and_they_decide_it()
    {
        var text = File.ReadAllText(Path.Combine(RepositoryRoot(), "install", "install.sh"));
        foreach (var (variable, tool) in Linux.AptTools)
        {
            Assert.Equal(1, Count(text, $"\n{variable}=\"/usr/bin/{tool}\"\n"));
            Assert.DoesNotContain($"command -v {tool} ", text, StringComparison.Ordinal);
        }

        var linux = Linux.Start(_tree, apt: true, aptOnPath: true);

        var run = linux.Run(linux.Feed());

        Assert.True(run.Exit == 0, run.Stdout + run.Stderr);
        Assert.Equal([Path.Combine(linux.Applications, "jason-desktop-linux-x64.AppImage")], linux.InApplications());
        Assert.DoesNotContain(linux.Calls(), call => call.StartsWith("pkexec", StringComparison.Ordinal) || call.StartsWith("apt-get", StringComparison.Ordinal));
    }

    /// <summary>
    /// Where apt installs the package as root, the feed is taken from --feed alone: one JASON_INSTALL_FEED names, which
    /// whatever started the line may have set, is refused before anything is read from it, and nothing is installed. The
    /// AppImage, the account's own file with no password, still takes it. Catches a deb from a feed nobody typed installed
    /// with the person's password.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    [UnsupportedOSPlatform("windows")]
    public void Linux_on_the_apt_route_a_feed_is_taken_from_the_option_alone(bool apt)
    {
        var linux = Linux.Start(_tree, apt);
        var feed = linux.Feed();

        var run = linux.Run(feed, [], feedFromEnvironment: true);

        if (apt)
        {
            Assert.NotEqual(0, run.Exit);
            Assert.Contains("JASON_INSTALL_FEED names a feed, and where apt installs Jason Desktop's package with your password the feed is taken from --feed alone, so nothing was read from it or installed: give it as --feed, or unset JASON_INSTALL_FEED and run the line again.", run.Stderr, StringComparison.Ordinal);
            Assert.DoesNotContain("Downloading", run.Stdout, StringComparison.Ordinal);
            Assert.Empty(linux.Calls());
        }
        else
        {
            Assert.True(run.Exit == 0, run.Stdout + run.Stderr);
            Assert.Equal([Path.Combine(linux.Applications, "jason-desktop-linux-x64.AppImage")], linux.InApplications());
        }
    }

    /// <summary>
    /// The package already installed at the release's version downloads nothing and asks nothing: the line sets the
    /// machine up again, which changes nothing in place. With Jason Desktop running, nothing is changed either.
    /// </summary>
    [Fact]
    [UnsupportedOSPlatform("windows")]
    public void Linux_the_package_already_at_the_version_asks_nothing_and_is_set_up_again_while_it_runs()
    {
        var linux = Linux.Start(_tree, apt: true);
        linux.PlaceDeb(LinuxVersion);
        linux.Variables["STUB_RUNNING"] = "1";

        var run = linux.Run(linux.Feed());

        Assert.True(run.Exit == 0, run.Stdout + run.Stderr);
        Assert.Contains($"Jason Desktop {LinuxVersion} is already installed; nothing to download.", run.Stdout, StringComparison.Ordinal);
        Assert.DoesNotContain(linux.Calls(), call => call.StartsWith("pkexec", StringComparison.Ordinal));
        Assert.Equal($"install --roles|{linux.Data}", linux.Calls()[^1]);
    }

    /// <summary>
    /// A runtime of an earlier build still running once the package is this release's, installed now over an older one or
    /// earlier by the system: the line leaves it running, since a restart ends a turn it may be running and the person
    /// chooses when, and says what brings it up, as Jason Desktop's next start offers it; its last line is still the full
    /// path. A runtime of a later build, the release a candidate goes before included, is no earlier one and is not named.
    /// Catches the line ending as if the update were whole while the runtime still runs the older build, and a restart named
    /// that would start an older build over a newer one's data.
    /// </summary>
    [Theory]
    [InlineData("0.49.0", LinuxVersion, "0.49.0", true)]
    [InlineData(LinuxVersion, LinuxVersion, "0.49.0", true)]
    [InlineData("0.49.2~rc.1", "0.49.2-rc.2", "0.49.2", false)]
    [InlineData(LinuxVersion, LinuxVersion, LinuxVersion + "+14315ba2", false)]
    [UnsupportedOSPlatform("windows")]
    public void Linux_a_runtime_of_an_earlier_build_is_left_running_and_the_line_says_what_brings_it_up(string? placed, string release, string running, bool said)
    {
        var linux = Linux.Start(_tree, apt: true);
        if (placed is not null)
        {
            linux.PlaceDeb(placed);
        }

        File.WriteAllText(linux.Running, $"{{\"state\":\"running\",\"runtime_version\":\"{running}\"}}\n");

        var run = linux.Run(linux.Feed(release));

        Assert.True(run.Exit == 0, run.Stdout + run.Stderr);
        if (!said)
        {
            Assert.DoesNotContain("The runtime still runs", run.Stdout, StringComparison.Ordinal);
            return;
        }

        Assert.Contains($"The runtime still runs Jason {running} and was left running, since a restart ends a turn it may be running: Restart Jason and Its Runtime to Finish the Update to {release}, which Jason Desktop offers when it opens, or `jason runtime restart`, brings it to {release}.", run.Stdout, StringComparison.Ordinal);
        Assert.DoesNotContain(linux.Calls(), call => call.StartsWith("runtime restart", StringComparison.Ordinal) || call.StartsWith("runtime stop", StringComparison.Ordinal) || call.StartsWith("runtime start", StringComparison.Ordinal));
        Assert.StartsWith("A terminal opened from now on finds jason by name", Lines(run.Stdout)[^1], StringComparison.Ordinal);
    }

    /// <summary>A change to the application while it runs is refused, and the window is never closed from here.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    [UnsupportedOSPlatform("windows")]
    public void Linux_an_install_over_a_running_jason_desktop_is_refused_and_changes_nothing(bool apt)
    {
        var linux = Linux.Start(_tree, apt);
        if (apt)
        {
            linux.PlaceDeb("0.49.0");
        }

        linux.Variables["STUB_RUNNING"] = "1";

        var run = linux.Run(linux.Feed());

        Assert.NotEqual(0, run.Exit);
        Assert.Contains("Jason Desktop is running, in its window or in the tray, so nothing was installed: quit it - Quit in its tray menu - and run this line again.", run.Stderr, StringComparison.Ordinal);
        Assert.DoesNotContain(linux.Calls(), call => call.StartsWith("pkexec", StringComparison.Ordinal) || call.StartsWith("kill", StringComparison.Ordinal));
        Assert.Empty(linux.InApplications());
    }

    /// <summary>
    /// Without apt the AppImage is the installation, per account and with no password: placed at
    /// ~/Applications/jason-desktop-linux-x64.AppImage by one rename, the menu entry written under ~/.local/share with
    /// TryExec naming the file, so it hides once the file is gone, MimeType declaring the desktop's link scheme, and Exec
    /// starting it with -- before the address, the folder's cache written again so GIO finds it, the icons beside it, and the
    /// jason it carries copied under the data directory as the application's own start copies it, whose `jason install` then
    /// runs. The entry is the one the jason it carries writes (AppImageMenuEntry.Form): the path bare in Exec wherever nothing
    /// in it needs quoting, which xdg-open in every mode starts; else spelled as the Desktop Entry Specification reads it,
    /// TryExec with a string's escapes, Exec quoted, a double quote, a backtick, a dollar sign and a backslash taking a
    /// backslash and a per-cent doubled, then every backslash doubled again. Catches a path a launcher reads as another file,
    /// an entry that takes no link, and the line and the jason writing two forms, a path with a space of another script's
    /// among them, whatever the locale the line runs in. A per-cent is spelled as the specification asks, and GLib's
    /// launchers still list no such entry.
    /// </summary>
    [Theory]
    [InlineData("home", "home", "home", true)]
    [InlineData("""Jo "Q" `b` $x 100% \y""", """Jo "Q" `b` $x 100% \\y""", """Jo \\"Q\\" \\`b\\` \\$x 100%% \\\\y""", false)]
    [InlineData("Jo\u2003Doe", "Jo\u2003Doe", "Jo\u2003Doe", true)]
    [Critical(Family.I1, "install.sh places the AppImage, its menu entry and its copy on Linux with no password")]
    [UnsupportedOSPlatform("windows")]
    public void Linux_without_apt_the_appimage_is_placed_with_its_menu_entry_and_its_copy_then_set_up(string home, string tryExecHome, string execHome, bool bare)
    {
        var linux = Linux.Start(_tree, apt: false, home: home);

        var run = linux.Run(linux.Feed());

        Assert.True(run.Exit == 0, run.Stdout + run.Stderr);
        var placed = Path.Combine(linux.Applications, "jason-desktop-linux-x64.AppImage");
        Assert.Equal([placed], linux.InApplications());
        var applications = Path.Combine(linux.Home, ".local", "share", "applications");
        var written = File.ReadAllText(Path.Combine(applications, "jason-desktop.desktop"));
        var entry = written.Split('\n');
        Assert.Equal("[Desktop Entry]", entry[0]);
        var above = Path.GetDirectoryName(linux.Home)!;
        Assert.Equal($"TryExec={Path.Combine(above, tryExecHome, "Applications", "jason-desktop-linux-x64.AppImage")}", entry[1]);
        Assert.Equal("MimeType=x-scheme-handler/jason-desktop;", entry[2]);
        var exec = Path.Combine(above, execHome, "Applications", "jason-desktop-linux-x64.AppImage");
        Assert.Contains(bare ? $"Exec={exec} -- %U" : $"Exec=\"{exec}\" -- %U", entry);
        Assert.Single(entry, line => line.StartsWith("Exec=", StringComparison.Ordinal));
        Assert.Equal(Jason.Cli.Installation.AppImageMenuEntry.Form(Linux.CarriedEntry, placed), written);
        Assert.Contains($"update-desktop-database {applications}|", linux.Calls());
        Assert.True(File.Exists(Path.Combine(linux.Home, ".local", "share", "icons", "hicolor", "256x256", "apps", "jason-desktop-app.png")));
        var copy = Path.Combine(linux.Data, "desktop", "bundle", LinuxVersion);
        Assert.Equal(["jason", "version.json"], Directory.EnumerateFiles(copy).Select(Path.GetFileName).Order(StringComparer.Ordinal));
        Assert.Equal($"install --roles|{linux.Data}", linux.Calls()[^1]);
        Assert.DoesNotContain(linux.Calls(), call => call.StartsWith("pkexec", StringComparison.Ordinal) || call.StartsWith("sudo", StringComparison.Ordinal));
    }

    /// <summary>
    /// Where the AppImage could not run its sandbox or open, or the place holds a file of that name that is not Jason
    /// Desktop, or one older than 0.49.1, whose jason cannot set this machine up, the line refuses before anything is
    /// downloaded or written, saying why and, for the older one, the way on: its own update, as the move says for the same
    /// file. Catches the older one refused by the set-up after it, which names the line again.
    /// </summary>
    [Theory]
    [InlineData("user namespaces refused", "This system does not let an application make the user namespaces Chromium's sandbox needs, and Jason never runs without its sandbox, so nothing was installed.")]
    [InlineData("no setuid fusermount", "Jason Desktop is an AppImage here, which needs FUSE 3 to open: install the fuse3 package (sudo pacman -S fuse3 on Arch), then run the line again. Nothing was installed.")]
    [InlineData("another file in the place", "A file of that name that is not Jason Desktop is in ")]
    [InlineData("an older one in the place", "is older than 0.49.1, so its jason cannot set this machine up, and nothing was changed. Update Jason Desktop from its own menu (Check for Updates), then run the install line again.")]
    [UnsupportedOSPlatform("windows")]
    public void Linux_without_apt_what_the_appimage_cannot_do_is_refused_before_anything_is_written(string why, string refusal)
    {
        var linux = Linux.Start(_tree, apt: false, userNamespaces: why != "user namespaces refused", fuse: why != "no setuid fusermount");
        if (why == "another file in the place")
        {
            Directory.CreateDirectory(linux.Applications);
            File.WriteAllText(Path.Combine(linux.Applications, "jason-desktop-linux-x64.AppImage"), "#!/bin/sh\nexit 1\n");
            File.SetUnixFileMode(Path.Combine(linux.Applications, "jason-desktop-linux-x64.AppImage"), (UnixFileMode)0b111_101_101);
        }

        var said = refusal;
        if (why == "an older one in the place")
        {
            linux.PlaceAppImage("0.49.0");
            said = $"Jason Desktop 0.49.0 at {Path.Combine(linux.Applications, "jason-desktop-linux-x64.AppImage")} {refusal}";
        }

        var before = Directory.EnumerateFileSystemEntries(linux.Home, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal).ToList();

        var run = linux.Run(linux.Feed());

        Assert.NotEqual(0, run.Exit);
        Assert.Contains(said, run.Stderr, StringComparison.Ordinal);
        Assert.DoesNotContain("Downloading", run.Stdout, StringComparison.Ordinal);
        Assert.Equal(before, Directory.EnumerateFileSystemEntries(linux.Home, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal));
        Assert.Empty(linux.Calls());
    }

    /// <summary>
    /// Refused before anything is read, on Linux as on macOS: a run as root, the two options of the command-line install,
    /// and a line inside an agent's own sandbox, which sets NoNewPrivs, so neither sudo, pkexec nor a setuid fusermount could
    /// raise privileges there.
    /// </summary>
    [Theory]
    [InlineData("root", "this script runs as root, and Jason Desktop and everything it sets up are your account's own, so nothing was downloaded or installed: run the install line again as yourself, without sudo.")]
    [InlineData("--install-dir", "--install-dir is not taken on Linux: Jason Desktop is installed as the system installs applications")]
    [InlineData("--no-modify-path", "--no-modify-path is not taken on Linux: every install puts jason in the terminal.")]
    [InlineData("NoNewPrivs", "This command runs inside a sandbox that cannot install software: run the line in your own terminal, or let your agent run it outside its sandbox. Nothing was installed.")]
    [UnsupportedOSPlatform("windows")]
    public void Linux_what_the_line_cannot_do_is_refused_before_anything_is_read(string why, string refusal)
    {
        var linux = Linux.Start(_tree, apt: true);
        string[] arguments = why switch
        {
            "--install-dir" => ["--install-dir", Path.Combine(linux.Home, "bin")],
            "--no-modify-path" => ["--no-modify-path"],
            _ => [],
        };
        if (why == "root")
        {
            linux.Variables["STUB_UID"] = "0";
        }

        var setpriv = new[] { "/usr/bin/setpriv", "/bin/setpriv" }.FirstOrDefault(File.Exists);
        Assert.SkipWhen(why == "NoNewPrivs" && setpriv is null, "setpriv is not on this machine; CI's Ubuntu has it.");

        var run = why == "NoNewPrivs" ? linux.Run(linux.Feed(), ["--no-new-privs", "--"], setpriv) : linux.Run(linux.Feed(), arguments);

        Assert.NotEqual(0, run.Exit);
        Assert.Contains(refusal, run.Stderr, StringComparison.Ordinal);
        Assert.Empty(linux.Calls());
        Assert.Empty(Directory.EnumerateFileSystemEntries(linux.Home));
    }

    /// <summary>
    /// --version is put into an address, so it is held to a release's version - three numbers, and a pre-release part such as
    /// -rc.1 after them - before anything is read: a value that would make another address of it, a path, a query or a
    /// fragment among them, is refused in words, and nothing is asked of the address. Catches a version that names a file
    /// the release does not hold, asked for before the manifest's version could refuse it.
    /// </summary>
    [Theory]
    [InlineData("0.49.1/../../latest/download")]
    [InlineData("0.49.1?x=1")]
    [InlineData("0.49.1#x")]
    [InlineData("v0.49.1")]
    [InlineData("0.49")]
    [InlineData("0.49.1-")]
    [InlineData("0.49.1-rc..1")]
    [InlineData("0.49.1\nx")]
    [UnsupportedOSPlatform("windows")]
    public void Linux_a_version_that_is_not_a_release_s_is_refused_before_anything_is_read(string version)
    {
        var linux = Linux.Start(_tree, apt: false, fetcher: "curl");
        using var releases = new Jason.Runtime.Tests.LoopbackReleases(linux.Feed());

        var run = linux.RunFromReleases(releases.Server + "/store", "--version", version);

        Assert.NotEqual(0, run.Exit);
        Assert.Contains("--version takes a release's version, three numbers and a pre-release part after them where there is one (0.53.0, 0.53.0-rc.1), and '" + version + "' is not one; nothing was read or installed.", run.Stderr, StringComparison.Ordinal);
        Assert.Empty(releases.Asked);
        Assert.Empty(linux.Calls());
        Assert.Empty(linux.InApplications());
    }

    /// <summary>
    /// The line reads a release from that release's own download path once the manifest has named it: the latest release's
    /// manifest from latest/download, then checksums.txt and the package from download/v&lt;the version it named&gt;, so
    /// that a release published while the line runs cannot hand it another release's files. A pinned version is read from
    /// its own path from the start, a pre-release's included. Each with curl and with wget, over http on the loopback
    /// address, the one address that is not https a feed may name. Catches the package and its checksums read from
    /// latest/download after a newer release took that path, and a loopback feed refused with the rest of http.
    /// </summary>
    [Theory]
    [InlineData("curl", null)]
    [InlineData("wget", null)]
    [InlineData("curl", "0.49.2-rc.1")]
    [UnsupportedOSPlatform("windows")]
    public void Linux_a_release_is_read_from_its_own_download_path_once_its_manifest_names_it(string fetcher, string? pinned)
    {
        var linux = Linux.Start(_tree, apt: false, fetcher: fetcher);
        var version = pinned ?? LinuxVersion;
        using var releases = new Jason.Runtime.Tests.LoopbackReleases(linux.Feed(version));
        // Where curl or wget would go through a proxy the machine names, the row's loopback address is asked directly.
        linux.Variables["http_proxy"] = string.Empty;
        linux.Variables["no_proxy"] = "*";

        var run = pinned is null ? linux.RunFromReleases(releases.Server + "/store") : linux.RunFromReleases(releases.Server + "/store", "--version", pinned);

        Assert.True(run.Exit == 0, run.Stdout + run.Stderr);
        var first = pinned is null ? "GET /store/latest/download/manifest.json" : $"GET /store/download/v{pinned}/manifest.json";
        Assert.Equal(
            [first, $"GET /store/download/v{version}/checksums.txt", $"GET /store/download/v{version}/jason-desktop-linux-x64.AppImage"],
            releases.Asked);
        Assert.Contains($"Downloading Jason {version} for Linux (the AppImage) from {releases.Server}/store/download/v{version} ...", run.Stdout, StringComparison.Ordinal);
        Assert.Equal([Path.Combine(linux.Applications, "jason-desktop-linux-x64.AppImage")], linux.InApplications());
    }

    /// <summary>
    /// A feed is read from a folder, from an https address, or over http from this machine's own loopback address, which a
    /// test serves; any other address - http elsewhere, one that only begins like the loopback address, one whose host is
    /// after credentials, another scheme - is refused before anything is read from it, in words. Catches a release read in
    /// the clear, where anyone on the way could hand over another package and its checksums with it.
    /// </summary>
    [Theory]
    [InlineData("http://example.invalid/feed")]
    [InlineData("http://127.0.0.1.example.invalid/feed")]
    [InlineData("http://127.0.0.1:80@example.invalid/feed")]
    [InlineData("http://localhost:8080x/feed")]
    [InlineData("ftp://example.invalid/feed")]
    [UnsupportedOSPlatform("windows")]
    public void Linux_a_feed_that_is_not_https_or_this_machine_s_own_is_refused_before_anything_is_read(string feed)
    {
        var linux = Linux.Start(_tree, apt: false, fetcher: "curl");

        var run = linux.Run(feed, []);

        Assert.NotEqual(0, run.Exit);
        Assert.Contains($"the feed {feed} is read from a folder, from an https address, or over http from this machine's own loopback address (127.0.0.1, localhost or [::1]), and it is none of them, so nothing was read from it or installed.", run.Stderr, StringComparison.Ordinal);
        Assert.DoesNotContain("Downloading", run.Stdout, StringComparison.Ordinal);
        Assert.Empty(linux.Calls());
        Assert.Empty(linux.InApplications());
    }

    /// <summary>
    /// A redirect to http is never followed, from a loopback feed as from an https one: the address that answered with it
    /// is the last one asked, and nothing is installed. With curl and with wget, whose own --https-only holds in its
    /// recursive mode alone. Catches a download handed on in the clear by a redirect after the first address was https.
    /// </summary>
    [Theory]
    [InlineData("curl")]
    [InlineData("wget")]
    [UnsupportedOSPlatform("windows")]
    public void Linux_a_redirect_to_http_is_never_followed(string fetcher)
    {
        var linux = Linux.Start(_tree, apt: false, fetcher: fetcher);
        using var releases = new Jason.Runtime.Tests.LoopbackReleases(linux.Feed());
        linux.Variables["http_proxy"] = string.Empty;
        linux.Variables["no_proxy"] = "*";
        // The stand-in answers every path under /releases/ with a redirect to the same path under /store, over http.
        var feed = releases.Server + "/releases/latest/download";

        var run = linux.Run(feed, []);

        Assert.NotEqual(0, run.Exit);
        Assert.Contains($"could not download {feed}/manifest.json", run.Stderr, StringComparison.Ordinal);
        Assert.Equal(["GET /releases/latest/download/manifest.json"], releases.Asked);
        Assert.Empty(linux.Calls());
        Assert.Empty(linux.InApplications());
    }

    /// <summary>
    /// The copy of the jason an AppImage carries is made in a folder of its own, made new by mktemp beside its place, and
    /// that folder goes with the line's exit whatever ends it: a copy that fails part-way leaves nothing under the data
    /// directory's bundle folder. Catches a half copy left under a name the next run's copy is then made inside.
    /// </summary>
    [Fact]
    [UnsupportedOSPlatform("windows")]
    public void Linux_a_copy_of_the_carried_jason_that_fails_leaves_nothing_beside_its_place()
    {
        var linux = Linux.Start(_tree, apt: false);
        linux.StubFailingCopy();

        var run = linux.Run(linux.Feed());

        Assert.NotEqual(0, run.Exit);
        Assert.Contains($"the jason Jason Desktop carries could not be copied to {Path.Combine(linux.Data, "desktop", "bundle", LinuxVersion)}", run.Stderr, StringComparison.Ordinal);
        Assert.Empty(Directory.EnumerateFileSystemEntries(Path.Combine(linux.Data, "desktop", "bundle")));
    }

    /// <summary>
    /// apt runs in the C locale, whatever the person's terminal speaks, so that the words the refusals are read from are
    /// apt's, sudo's and pkexec's English ones; and it reads the package from a folder its own user _apt can open and a file
    /// it can read, so it reads it as that user, sandboxed, and says nothing of it. Catches a Ukrainian or German apt's
    /// lock refused as an apt that failed part-way, and apt's notice that it read the package as root.
    /// </summary>
    [Fact]
    [UnsupportedOSPlatform("windows")]
    public void Linux_with_apt_apt_runs_in_the_c_locale_and_reads_the_package_where_its_own_user_can()
    {
        var linux = Linux.Start(_tree, apt: true);
        linux.Variables["LC_ALL"] = "uk_UA.UTF-8";
        linux.Variables["LANG"] = "uk_UA.UTF-8";
        linux.Variables["LANGUAGE"] = "uk";

        var run = linux.Run(linux.Feed());

        Assert.True(run.Exit == 0, run.Stdout + run.Stderr);
        Assert.Contains("apt-get-locale C|", linux.Calls());
        Assert.Contains("apt-get-modes 755 644|", linux.Calls());
    }

    /// <summary>
    /// An application kept at an older version than the release is named on the last line with the command that updates
    /// it, the path in that command quoted as one word for a shell, so that it runs as it is copied from a home with a space
    /// or an apostrophe in its name; the line still ends with the full path itself. Catches a copied command that runs
    /// another program, or none, from such a home.
    /// </summary>
    [Fact]
    [UnsupportedOSPlatform("windows")]
    public void Linux_the_command_that_updates_a_kept_application_is_one_word_for_a_shell_in_any_home()
    {
        var linux = Linux.Start(_tree, apt: false, home: "Jo Doe's");
        linux.PlaceAppImage(LinuxVersion);

        var run = linux.Run(linux.Feed("0.49.2"));

        Assert.True(run.Exit == 0, run.Stdout + run.Stderr);
        var jason = Path.Combine(linux.Home, ".local", "bin", "jason");
        var last = Lines(run.Stdout)[^1];
        Assert.StartsWith($"Jason Desktop {LinuxVersion} is kept, older than 0.49.2: `'{jason.Replace("'", "'\\''", StringComparison.Ordinal)}' update apply` updates it.", last, StringComparison.Ordinal);
        Assert.EndsWith("call it by its full path: " + jason, last, StringComparison.Ordinal);
    }

    /// <summary>install.sh's Linux routes, run by sh with the commands that decide them stood in for and a home of the test's own.</summary>
    [UnsupportedOSPlatform("windows")]
    private sealed class Linux
    {
        /// <summary>The system's own tools the script runs, linked into the PATH a row gives it.</summary>
        private static readonly string[] Tools =
            ["sh", "cat", "cp", "mv", "rm", "mkdir", "mktemp", "chmod", "sed", "grep", "awk", "tr", "cut", "head", "tail", "sha256sum", "basename", "dirname", "sort", "base64", "stat"];

        private readonly TempTree _tree;

        private Linux(TempTree tree, bool apt, bool pkexec, bool userNamespaces, bool fuse, string home, bool aptOnPath, string? fetcher)
        {
            _tree = tree;
            Home = tree.NewDirectory(home);
            Applications = Path.Combine(Home, "Applications");
            Data = tree.NewDirectory("data");
            Log = Path.Combine(tree.NewDirectory("log"), "calls.log");
            Running = Path.Combine(tree.NewDirectory("flag"), "running");
            DebPlace = Path.Combine(tree.NewDirectory("opt"), "Jason");
            WorkingDirectory = tree.NewDirectory("cwd");
            Stubs = tree.NewDirectory("stubs");
            SystemBin = tree.NewDirectory("usr-bin");
            var aptPlace = aptOnPath ? Stubs : SystemBin;
            foreach (var tool in Tools)
            {
                var found = new[] { "/usr/bin", "/bin" }.Select(folder => Path.Combine(folder, tool)).FirstOrDefault(File.Exists);
                Assert.SkipWhen(found is null, $"{tool} is not on this machine; CI's Ubuntu has it.");
                File.CreateSymbolicLink(Path.Combine(Stubs, tool), found!);
            }

            // The one program a row reads an address with, curl or wget, where it reads one; neither otherwise.
            if (fetcher is not null)
            {
                var found = new[] { "/usr/bin", "/bin" }.Select(folder => Path.Combine(folder, fetcher)).FirstOrDefault(File.Exists);
                Assert.SkipWhen(found is null, $"{fetcher} is not on this machine; CI's Ubuntu has it.");
                File.CreateSymbolicLink(Path.Combine(Stubs, fetcher), found!);
            }

            Stub("uname", "case \"${1:-}\" in -m) echo x86_64 ;; *) echo Linux ;; esac\n");
            Stub("id", "case \"${1:-}\" in -u) echo \"${STUB_UID:-1000}\" ;; -nG) echo \"${STUB_GROUPS:-user sudo}\" ;; *) exit 1 ;; esac\n");
            Stub("pgrep", "[ -n \"${STUB_RUNNING:-}\" ]\n");
            Stub(aptPlace, "timeout", $"echo \"timeout $1|\" >> '{Log}'\nshift\nexec \"$@\"\n");
            Stub("update-desktop-database", $"echo \"update-desktop-database $*|\" >> '{Log}'\n");
            Stub("unshare", userNamespaces ? "exit 0\n" : "echo 'unshare: write failed /proc/self/uid_map: Operation not permitted' >&2\nexit 1\n");
            if (fuse)
            {
                Stub("fusermount3", "exit 0\n");
                File.SetUnixFileMode(Path.Combine(Stubs, "fusermount3"), (UnixFileMode)0b100_111_101_101);
            }

            if (apt)
            {
                // apt-get installs the file by putting the package's carried jason in its place, and dpkg-query says what is
                // installed by the file the stand-in keeps beside that place. It says the locale it runs in, and the modes of
                // the package's folder and file, which apt's own user _apt reads them by.
                Stub(aptPlace, "apt-get", $"echo \"apt-get $*|\" >> '{Log}'\necho \"apt-get-arguments $#|\" >> '{Log}'\n"
                    + $"for LAST in \"$@\"; do :; done\necho \"apt-get-locale ${{LC_ALL:-}}|\" >> '{Log}'\n"
                    + $"echo \"apt-get-modes $(stat -c %a \"$(dirname \"$LAST\")\") $(stat -c %a \"$LAST\")|\" >> '{Log}'\nmkdir -p '{DebPlace}/resources/bundle'\ncp '{Path.Combine(DebPlace, "..", "jason")}' '{DebCarried}'\nchmod 755 '{DebCarried}'\necho '{LinuxVersion}' > '{DebPlace}.version'\n");
                Stub(aptPlace, "dpkg", "[ \"$1\" = --compare-versions ] || exit 0\n[ \"$(printf '%s\\n%s\\n' \"$2\" \"$4\" | sort -V | tail -n 1)\" = \"$2\" ] && [ \"$2\" != \"$4\" ]\n");
                Stub(aptPlace, "dpkg-query", $"[ -f '{DebPlace}.version' ] || exit 1\nprintf 'ii |%s' \"$(cat '{DebPlace}.version')\"\n");
            }

            if (pkexec)
            {
                // A dialog nobody answers: timeout ends pkexec at the bound, and pkexec says nothing.
                Stub(aptPlace, "pkexec", $"echo \"pkexec $*|\" >> '{Log}'\nif [ \"${{STUB_PKEXEC_EXIT:-}}\" = 124 ] && [ -z \"${{STUB_PKEXEC_SAYS:-}}\" ]; then exit 124; fi\nif [ -n \"${{STUB_PKEXEC_AFTER:-}}\" ]; then \"$@\"; echo \"$STUB_PKEXEC_AFTER\" >&2; exit 124; fi\nif [ -n \"${{STUB_PKEXEC_SAYS:-}}\" ]; then echo \"$STUB_PKEXEC_SAYS\" >&2; exit \"$STUB_PKEXEC_EXIT\"; fi\nexec \"$@\"\n");
            }

            File.WriteAllText(Path.Combine(DebPlace, "..", "jason"), StandInJason);
        }

        public string Home { get; }

        public string Applications { get; }

        public string Data { get; }

        public string Log { get; }

        public string Running { get; }

        /// <summary>
        /// The programs the apt route runs, each named in the script by the path Debian and Ubuntu keep it at, and in a row's
        /// copy of it by the path of its stand-in in <see cref="SystemBin"/>.
        /// </summary>
        public static readonly (string Variable, string Tool)[] AptTools =
            [("APT_GET", "apt-get"), ("DPKG", "dpkg"), ("DPKG_QUERY", "dpkg-query"), ("SUDO", "sudo"), ("PKEXEC", "pkexec"), ("TIMEOUT", "timeout")];

        /// <summary>The row's stand-in for /usr/bin: where the apt route's stand-ins are, off the PATH.</summary>
        public string SystemBin { get; }

        /// <summary>The folder the line runs in, where a relative TMPDIR is read from.</summary>
        public string WorkingDirectory { get; }

        /// <summary>Where this row's copy of the script puts the deb's application.</summary>
        public string DebPlace { get; }

        /// <summary>The jason the deb carries, where the script reads it.</summary>
        public string DebCarried => Path.Combine(DebPlace, "resources", "bundle", "jason");

        private string Stubs { get; }

        public Dictionary<string, string> Variables { get; } = new(StringComparer.Ordinal);

        /// <summary>The stand-in jason: it logs each call and prints a row's report for install --roles.</summary>
        private string StandInJason =>
            "#!/bin/sh\n"
            + $"printf '%s|%s\\n' \"$*\" \"${{JASON_DATA_DIR:-}}\" >> '{Log}'\n"
            + "case \"$1 ${2:-}\" in\n"
            + $"  'runtime status') [ -f '{Running}' ] && cat '{Running}' ;;\n"
            + "  'install --roles') printf '%s\\n' \"${STANDIN_REPORT:-$STANDIN_DEFAULT}\" | sed \"s|{self}|$HOME/.local/bin/jason|g; s|{dir}|$HOME/.local/bin|g\" ;;\n"
            + "esac\n";

        /// <param name="home">The name of the account's home folder, which may hold any character a file name can.</param>
        /// <param name="aptOnPath">The apt route's stand-ins on the PATH alone, not where the script's copy names them.</param>
        /// <param name="fetcher">The program the script reads an address with, curl or wget, linked into the PATH; none by default.</param>
        public static Linux Start(TempTree tree, bool apt, bool pkexec = true, bool userNamespaces = true, bool fuse = true, string home = "home", bool aptOnPath = false, string? fetcher = null)
        {
            Assert.SkipWhen(!OperatingSystem.IsLinux(), "install.sh's Linux routes are run by sh on Linux; CI's Linux leg runs these rows.");
            return new Linux(tree, apt, pkexec, userNamespaces, fuse, home, aptOnPath, fetcher);
        }

        public List<string> Calls() => File.Exists(Log) ? [.. File.ReadAllLines(Log)] : [];

        /// <summary>What ~/Applications holds; nothing where the folder is not there.</summary>
        public List<string> InApplications() => Directory.Exists(Applications) ? [.. Directory.EnumerateFileSystemEntries(Applications)] : [];

        /// <summary>A cp that copies into the data directory's bundle folder as the system's does, then fails, as a full disk fails it.</summary>
        public void StubFailingCopy()
        {
            var cp = Path.Combine(Stubs, "cp");
            var real = File.ResolveLinkTarget(cp, returnFinalTarget: true)!.FullName;
            File.Delete(cp);
            Stub("cp", $"case \"$*\" in *'/desktop/bundle/'*) '{real}' \"$@\"; exit 1 ;; esac\nexec '{real}' \"$@\"\n");
        }

        /// <summary>The package installed already, at a version.</summary>
        public void PlaceDeb(string version)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(DebCarried)!);
            File.Copy(Path.Combine(DebPlace, "..", "jason"), DebCarried, overwrite: true);
            File.SetUnixFileMode(DebCarried, (UnixFileMode)0b111_101_101);
            File.WriteAllText(DebPlace + ".version", version);
        }

        /// <summary>The menu entry the AppImage carries, as the release's does in its parts the line reads.</summary>
        public const string CarriedEntry = "[Desktop Entry]\nName=Jason\nExec=AppRun %U\nTerminal=false\nType=Application\nIcon=jason-desktop-app\nStartupWMClass=jason-desktop-app\n";

        /// <summary>
        /// A feed of the release's deb and AppImage, its manifest and checksums. The AppImage answers --appimage-extract as
        /// the runtime does, with the files the script reads at their paths: the bundle (the stand-in jason and its
        /// version.json), the menu entry at the root, and an icon.
        /// </summary>
        public string Feed(string version = LinuxVersion)
        {
            var feed = _tree.NewDirectory("feed");
            File.WriteAllText(Path.Combine(feed, "jason-desktop-linux-x64.deb"), "a deb\n");
            File.WriteAllText(Path.Combine(feed, "jason-desktop-linux-x64.AppImage"), AppImage(version));
            File.WriteAllText(Path.Combine(feed, ReleaseAssets.Manifest), "{\n  \"schema\": 1,\n  \"version\": \"" + version + "\"\n}\n");
            File.WriteAllText(
                Path.Combine(feed, ReleaseAssets.Checksums),
                string.Concat(new[] { "jason-desktop-linux-x64.deb", "jason-desktop-linux-x64.AppImage" }.Select(name => Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(Path.Combine(feed, name)))) + "  " + name + "\n")));
            return feed;
        }

        /// <summary>An AppImage of a version already at the install line's place, ~/Applications/jason-desktop-linux-x64.AppImage.</summary>
        public void PlaceAppImage(string version)
        {
            var file = Path.Combine(Applications, "jason-desktop-linux-x64.AppImage");
            Directory.CreateDirectory(Applications);
            File.WriteAllText(file, AppImage(version));
            File.SetUnixFileMode(file, (UnixFileMode)0b111_101_101);
        }

        private string AppImage(string version)
        {
            var jason = Convert.ToBase64String(Encoding.UTF8.GetBytes(StandInJason));
            return
                "#!/bin/sh\n"
                + "[ \"${1:-}\" = --appimage-extract ] || exit 1\n"
                + "r=squashfs-root\n"
                + "mkdir -p \"$r/resources/bundle\" \"$r/usr/share/icons/hicolor/256x256/apps\"\n"
                + $"echo '{jason}' | base64 -d > \"$r/resources/bundle/jason\"\n"
                + "chmod 755 \"$r/resources/bundle/jason\"\n"
                + $"printf '{{\\n  \"version\": \"{version}\"\\n}}\\n' > \"$r/resources/bundle/version.json\"\n"
                + "printf '" + CarriedEntry.Replace("%", "%%", StringComparison.Ordinal).Replace("\n", "\\n", StringComparison.Ordinal) + "' > \"$r/jason-desktop-app.desktop\"\n"
                + "printf 'png' > \"$r/usr/share/icons/hicolor/256x256/apps/jason-desktop-app.png\"\n";
        }

        /// <summary>
        /// The line with no feed, as a person runs it, against <paramref name="releases"/> in place of the product's address
        /// in the script's copy.
        /// </summary>
        public (int Exit, string Stdout, string Stderr) RunFromReleases(string releases, params string[] arguments) =>
            Run(null, arguments, releases: releases);

        /// <param name="feedFromEnvironment">The feed named by JASON_INSTALL_FEED rather than by --feed.</param>
        /// <param name="releases">An address the script's copy names in place of the product's own.</param>
        public (int Exit, string Stdout, string Stderr) Run(string? feed, string[] arguments, string? wrapper = null, bool feedFromEnvironment = false, string? releases = null)
        {
            var text = File.ReadAllText(Path.Combine(RepositoryRoot(), "install", "install.sh"));
            Assert.Equal(1, Count(text, "\nDEB_PLACE=\"/opt/Jason\"\n"));
            var script = Path.Combine(_tree.NewDirectory("test-build"), "install.sh");
            text = text.Replace("\nDEB_PLACE=\"/opt/Jason\"\n", $"\nDEB_PLACE=\"{DebPlace}\"\n", StringComparison.Ordinal);
            if (releases is not null)
            {
                Assert.Equal(1, Count(text, $"\nRELEASES_URL=\"{ProductAddress.Releases}\"\n"));
                text = text.Replace($"\nRELEASES_URL=\"{ProductAddress.Releases}\"\n", $"\nRELEASES_URL=\"{releases}\"\n", StringComparison.Ordinal);
            }

            foreach (var (variable, tool) in AptTools)
            {
                text = text.Replace($"\n{variable}=\"/usr/bin/{tool}\"\n", $"\n{variable}=\"{Path.Combine(SystemBin, tool)}\"\n", StringComparison.Ordinal);
            }

            File.WriteAllText(script, text);

            var environment = new Dictionary<string, string>(Variables)
            {
                ["HOME"] = Home,
                ["JASON_DATA_DIR"] = Data,
                // The account's own folders, never the machine's: a test runner's XDG_DATA_HOME is a real home's.
                ["XDG_DATA_HOME"] = Path.Combine(Home, ".local", "share"),
                ["XDG_CONFIG_HOME"] = Path.Combine(Home, ".config"),
                ["PATH"] = Stubs,
                // A person's terminal speaks UTF-8, where gawk's character classes reach past ASCII.
                ["LC_ALL"] = "C.UTF-8",
                ["STANDIN_DEFAULT"] = Report(placed: true, runtime: "not_running", completed: true),
            };
            // A row's own locale, where it gives one, in place of the terminal's.
            if (Variables.TryGetValue("LC_ALL", out var locale))
            {
                environment["LC_ALL"] = locale;
            }

            string[] feedOption = feed is null ? [] : ["--feed", feed];
            if (feedFromEnvironment && feed is not null)
            {
                environment["JASON_INSTALL_FEED"] = feed;
                feedOption = [];
            }

            return wrapper is null
                ? RunToEnd(Path.Combine(Stubs, "sh"), environment, [script, .. feedOption, .. arguments], WorkingDirectory)
                : RunToEnd(wrapper, environment, [.. arguments, Path.Combine(Stubs, "sh"), script, .. feedOption], WorkingDirectory);
        }

        public (int Exit, string Stdout, string Stderr) Run(string feed) => Run(feed, []);

        private void Stub(string name, string body) => Stub(Stubs, name, body);

        private static void Stub(string folder, string name, string body)
        {
            var path = Path.Combine(folder, name);
            File.WriteAllText(path, "#!/bin/sh\n" + body);
            File.SetUnixFileMode(path, (UnixFileMode)0b111_101_101);
        }
    }
}
