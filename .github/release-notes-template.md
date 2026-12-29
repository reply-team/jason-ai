<!--
The body of every release. release.yml fills in {{version}} and hands the result to `gh release create`; edit
this file rather than the release page, so that the next release says the same things. What one release says
of itself is RELEASE-NOTES.md at the root, which release.yml puts where {{notes}} stands, without its comments
and its first line; a draft made without it carries this file alone.

The button (workflow_dispatch) creates a draft, the button's draft. A draft's tag
does not exist until the draft is published: deleting the draft leaves nothing behind, and publishing it is what
creates the tag. So the button's draft is deleted after inspection, unless it is meant as the release. With
dry_run the button makes no draft at all.
-->

Jason {{version}}: the runtime, the CLI and the plugin host, one self-contained executable per platform, built
at this version and released only after its tests passed.

{{notes}}

## Assets

| File | For |
| --- | --- |
| `jason-win-x64.zip` | Windows on x64 |
| `jason-linux-x64.tar.gz` | Linux on x64 |
| `jason-osx-arm64.tar.gz` | macOS on Apple silicon |
| `manifest.json` | what a running Jason reads to learn that this release exists |
| `checksums.txt` | the SHA-256 of each archive and of each package, in `sha256sum` format |
| `install.sh` | macOS and Linux: the install script this release was published with |
| `install.ps1` | Windows: the install script this release was published with |
| `jason-plugin-reply.zip` | the Reply plugin's package: the files of `plugins/reply` at `v{{version}}`, which `jason plugin install reply` places in `~/.jason/plugins/reply` |
| `jason-plugin-journal-forwarder.zip` | the journal forwarder's package: the files of `plugins/journal-forwarder` at `v{{version}}`, which `jason plugin install journal-forwarder` places in `~/.jason/plugins/journal-forwarder` |
| `jason-plugin-ntfy.zip` | the ntfy plugin's package: the files of `plugins/ntfy` at `v{{version}}`, which `jason plugin install ntfy` places in `~/.jason/plugins/ntfy` |
| `jason-plugin-slack.zip` | the Slack plugin's package: the files of `plugins/slack` at `v{{version}}`, which `jason plugin install slack` places in `~/.jason/plugins/slack` |
| `jason-plugin-telegram.zip` | the Telegram plugin's package: the files of `plugins/telegram` at `v{{version}}`, which `jason plugin install telegram` places in `~/.jason/plugins/telegram` |
| `jason-plugin-discord.zip` | the Discord plugin's package: the files of `plugins/discord` at `v{{version}}`, which `jason plugin install discord` places in `~/.jason/plugins/discord` |
| `jason-plugin-hubspot.zip` | the HubSpot plugin's package: the files of `plugins/hubspot` at `v{{version}}`, which `jason plugin install hubspot` places in `~/.jason/plugins/hubspot` |
| `jason-plugin-pushover.zip` | the Pushover plugin's package: the files of `plugins/pushover` at `v{{version}}`, which `jason plugin install pushover` places in `~/.jason/plugins/pushover` |
| `jason-plugin-teams.zip` | the Microsoft Teams plugin's package: the files of `plugins/teams` at `v{{version}}`, which `jason plugin install teams` places in `~/.jason/plugins/teams` |
| `jason-plugin-resend-email.zip` | the Resend email plugin's package: the files of `plugins/resend-email` at `v{{version}}`, which `jason plugin install resend-email` places in `~/.jason/plugins/resend-email` |
| `jason-plugin-pipedrive.zip` | the Pipedrive plugin's package: the files of `plugins/pipedrive` at `v{{version}}`, which `jason plugin install pipedrive` places in `~/.jason/plugins/pipedrive` |
| `jason-plugin-hunter.zip` | the Hunter plugin's package: the files of `plugins/hunter` at `v{{version}}`, which `jason plugin install hunter` places in `~/.jason/plugins/hunter` |
| `jason-plugin-attio.zip` | the Attio plugin's package: the files of `plugins/attio` at `v{{version}}`, which `jason plugin install attio` places in `~/.jason/plugins/attio` |
| `jason-plugin-notion.zip` | the Notion plugin's package: the files of `plugins/notion` at `v{{version}}`, which `jason plugin install notion` places in `~/.jason/plugins/notion` |
| `jason-plugin-people-data-labs.zip` | the People Data Labs plugin's package: the files of `plugins/people-data-labs` at `v{{version}}`, which `jason plugin install people-data-labs` places in `~/.jason/plugins/people-data-labs` |
| `jason-plugin-matrix.zip` | the Matrix plugin's package: the files of `plugins/matrix` at `v{{version}}`, which `jason plugin install matrix` places in `~/.jason/plugins/matrix` |
| `jason-plugin-salesforce.zip` | the Salesforce plugin's package: the files of `plugins/salesforce` at `v{{version}}`, which `jason plugin install salesforce` places in `~/.jason/plugins/salesforce` |
| `jason-plugin-apollo.zip` | the Apollo plugin's package: the files of `plugins/apollo` at `v{{version}}`, which `jason plugin install apollo` places in `~/.jason/plugins/apollo` |
| `jason-plugin-gmail.zip` | the Gmail plugin's package: the files of `plugins/gmail` at `v{{version}}`, which `jason plugin install gmail` places in `~/.jason/plugins/gmail` |
| `jason-ui.zip` | the UI's package, the build Jason Desktop draws: `ui/` built at `v{{version}}`, which `jason ui install` places as the default UI |
| `jason-skills.zip` | the skills' package: `skills/` at `v{{version}}` and a `source.json` naming the tag and its commit, which `jason skills install` deploys when it is given no `--source` |
| `jason-desktop-windows-x64-setup.exe` | Jason Desktop for Windows on x64: the installer, signed |
| `jason-desktop-windows-x64-setup.exe.blockmap` | what the Windows desktop's updater reads to download only the parts of the installer that changed |
| `latest.yml` | the Windows desktop's update feed: this version, the installer's name and its SHA-512 |
| `jason-desktop-macos-arm64.dmg` | Jason Desktop for macOS on Apple silicon, to drag into Applications: signed, notarized and stapled |
| `jason-desktop-macos-arm64.zip` | the same application for Apple silicon, as the Mac desktop's updater downloads it |
| `jason-desktop-macos-arm64.zip.blockmap` | what the Mac desktop's updater reads to download only the parts of the Apple silicon zip that changed |
| `jason-desktop-macos-x64.dmg` | Jason Desktop for macOS on Intel, to drag into Applications: signed, notarized and stapled |
| `jason-desktop-macos-x64.zip` | the same application for Intel, as the Mac desktop's updater downloads it |
| `jason-desktop-macos-x64.zip.blockmap` | what the Mac desktop's updater reads to download only the parts of the Intel zip that changed |
| `latest-mac.yml` | the Mac desktop's update feed: this version, each zip's name and its SHA-512 |
| `jason-desktop-linux-x64.deb` | Jason Desktop for Linux on x64, as a package for Debian and Ubuntu: `sudo apt install ./jason-desktop-linux-x64.deb` |
| `jason-desktop-linux-x64.AppImage` | the same application for Linux on x64 as one file, to make executable and run from wherever you keep it, on a system that lets it run its sandbox |
| `latest-linux.yml` | the Linux desktop's update feed: this version, the deb's and the AppImage's names and their SHA-512 |
| `Packages` | the apt repository's index of the deb: its control fields, its file name, its size and its hashes |
| `Release` | the apt repository's release file: the origin `Jason` and the hashes of `Packages`, which apt reads signed as `InRelease`, or with `Release.gpg` |
| `InRelease` | `Release`, clearsigned with the apt repository's key |
| `Release.gpg` | `Release`'s detached signature by the same key |

Each archive holds the executable, `LICENSE` (the MIT licence, which covers the whole repository, the runtime
included) and `THIRD-PARTY-NOTICES`, nothing else. The Reply plugin's package is installed by
`jason plugin install reply`, which places it in `~/.jason/plugins/reply` once it matches its line in
`checksums.txt` and the manifest's content digest; step 3 of `docs/golden-path.md` runs it. The journal forwarder's
package is installed the same way, by `jason plugin install journal-forwarder`, into
`~/.jason/plugins/journal-forwarder`; its README says how a receiver on another host takes a grant and a configuration
and no edit of the package. The packages of ntfy, Slack, Telegram, Discord, Pushover, Microsoft Teams, Resend email and Matrix are installed the same way, each by
`jason plugin install <id>`, into `~/.jason/plugins/<id>`; each one's README says what it takes to name it as a
notification channel. The HubSpot plugin's package is installed the same way, by `jason plugin install hubspot`, into
`~/.jason/plugins/hubspot`; its README says how its token, grants and subscriptions are given. The Pipedrive plugin's package is installed the same
way, by `jason plugin install pipedrive`, into `~/.jason/plugins/pipedrive`; its README says the same of its own. The Hunter plugin's package is installed the same
way, by `jason plugin install hunter`, into `~/.jason/plugins/hunter`; its README says how its key, its grant and the route that sends searches to it are given. The Attio plugin's package is installed the same
way, by `jason plugin install attio`, into `~/.jason/plugins/attio`; its README says how its token, its grants and its settings are given. The Notion plugin's package is installed the same
way, by `jason plugin install notion`, into `~/.jason/plugins/notion`; its README says how its database, its token and its grants are given. The Salesforce plugin's package is installed the same way, by `jason plugin install salesforce`, into `~/.jason/plugins/salesforce`; its README says how you sign in with the Salesforce CLI, and how its settings and its grants are given. The Apollo plugin's package is installed the same way, by `jason plugin install apollo`, into `~/.jason/plugins/apollo`; its README says what a search costs and how its key, its grant and the route that sends searches to it are given. The Gmail plugin's package is installed the same way, by `jason plugin install gmail`, into `~/.jason/plugins/gmail`; its README says which mailbox and which `curl` it needs, what it reads, and how its app password, its grant and its routes are given. The People Data Labs plugin's package is installed the same
way, by `jason plugin install people-data-labs`, into `~/.jason/plugins/people-data-labs`; its README says what a search costs and how its key, its grant and the route that sends searches to it are given. The UI's package is placed by `jason ui install`, which the install guide runs and
`jason update apply` runs at its end.
On Linux the executable needs the ICU library (`libicu`), which desktop distributions carry and minimal
images may not, and which the deb recommends.

## Desktop

Jason Desktop is a window onto this same Jason, in five packages: Windows on x64, macOS on Apple silicon, macOS on
Intel, and Linux on x64 as a deb and as an AppImage. Each carries this release's executable, signed as the archive's
is, with `LICENSE` and `THIRD-PARTY-NOTICES` beside it, and talks to it as the CLI does. On Windows, run
`jason-desktop-windows-x64-setup.exe`; the installer, its uninstaller, `Jason.exe` and the `jason.exe` it carries are
each signed with Reply's certificate and timestamped. On macOS, open the dmg for your Mac and drag Jason into
Applications; the application, the `jason` it carries and the dmg are signed with Reply's Developer ID and notarized,
and the application and the dmg are stapled. The Intel application's `jason` is built and signed as the Apple silicon one is, and started once under
Rosetta where the release's runner has it; the test suite does not run on an Intel Mac. On macOS and Windows, the
application's first start of each version puts `jason` in the terminal and Jason's skills where Claude Code and Codex
read them, each where it is found, through the `jason` it carries; the Windows installer does the same at every install
and update. On Linux the first start does the same, from the `jason` the deb carries or from an AppImage's copy.

On Linux the install line installs the deb where there is apt and the AppImage elsewhere. By hand, install the deb with
`sudo apt install ./jason-desktop-linux-x64.deb`; it puts Jason in `/opt/Jason`, in the applications menu and in every
terminal as `/usr/bin/jason`, and adds Jason's apt repository, so its updates come with the system's. Or make the AppImage executable, `chmod +x jason-desktop-linux-x64.AppImage`, and run it
from wherever you keep it; it is built on the AppImage runtime that needs no libfuse2. Jason never runs without
Chromium's sandbox, so the AppImage needs a system that lets it run its sandbox. It is built so that on Ubuntu 24.04
and later, as shipped, the AppImage says so, does not start, and names the deb, whose install brings an AppArmor profile
for its sandbox there. This release's build machine started both packages sandboxed, and on Ubuntu 24.04 and 26.04 as
shipped the deb has been seen to start sandboxed and the AppImage to refuse. Neither is signed, and neither is the `jason` they carry, as the Linux archive's is not. Checked beside the deb,
`sha256sum --check --ignore-missing checksums.txt` proves it is the file this release published, not who built it;
checked beside the AppImage, it proves the same of the AppImage and no more. The `jason` they carry needs the ICU
library (`libicu`), as the archive's does.

The desktop updates itself from the latest release's `latest.yml`, `latest-mac.yml` or `latest-linux.yml`, on your
word, and to stable releases only. A candidate's feed files stay on the candidate's own page, which never becomes the
latest release, so an installed desktop, a candidate included, never moves to a candidate. On macOS and Windows, `jason update apply` typed into
the `jason` the application carries is such a word too: it hands the update to the same updater with no window, and the
new version's `jason` finishes it, the plugin packages, the runtime's start, the skills, the terminal command and the
UI; on Linux an AppImage's does the same. A command-line install of an earlier version on macOS, Windows or Linux moves into Jason Desktop through its own
`jason update apply`: it installs the application and moves the command line into it, and the update never fails because
of the move; `jason status` says where the move stands.

Installing an update restarts the runtime: the runtime the application carries is stopped first, with
`jason runtime stop`, as the menu's Restart Jason and Its Runtime to Install says, and the new version starts it again
when it opens. A runtime that does not stop leaves the update uninstalled, saying why, and a runtime started from
another `jason` is never stopped. On a Mac, a new Jason dragged over the old one leaves the runtime running in the
background, window or no window, so Jason asks to restart it when it opens and sets nothing up before you say so. Before the update installs, the application as it was is copied under
`~/.jason/desktop/rollback/<version>/`, and the Jason menu names that copy until the next update replaces it. Nothing
puts it back by itself: to go back, quit Jason and put that folder back in the place of the installed application by
hand. That puts back the previous application and the `jason` it carried; the data directory stays as the newer
version left it.

On Linux the deb's updates come with the system's, from Jason's apt repository: Software Updater offers them and
installs them when you say so, as `sudo apt update && sudo apt upgrade` does; Ubuntu's automatic updates leave them
alone, and `sudo apt-mark hold jason-desktop` stops them. Where the system updated the package under a running window, its update item says to restart Jason to finish the
update, and so does the next start where the system updated it while no window was open and the runtime still runs the
earlier version; it restarts nothing by itself, and `jason runtime restart` brings the runtime up too. apt keeps no previous version; to go back, install the previous release's `jason-desktop-linux-x64.deb` with
`sudo apt install --allow-downgrades` and hold it. Going back to a release before 0.49.1, whose package carries no key
for Jason's apt source, starts with `jason uninstall`, or with `sudo rm /etc/apt/sources.list.d/jason-desktop.sources`,
or every `apt update` reports the source. An AppImage update replaces the file where it is, so you need to be able to
write to its folder, and keeps the file as it was under `~/.jason/desktop/rollback/<version>/`.

On macOS, Windows and Linux, Jason is one installation: the Jason Desktop application, which carries `jason`, the command
line your terminal and your agents use. It is removed once, by `jason uninstall` in a terminal, by Installed apps on
Windows, or by Uninstall Jason… in the Jason menu on macOS and Linux. The uninstall stops the runtime first, and removes nothing
when that runtime does not stop. On Linux it then takes the deb's package off, with an administrator's password asked
once, and removes nothing of yours when that is refused. It then takes off what Jason placed - the `jason` command, the skills it recorded in agent
hosts' folders, Open Jason at Login, the runtime's start at logon, an older command-line install, the updater's cache and,
on macOS, the job its updater leaves loaded in launchd - and last the application, and leaves the data directory
(`~/.jason`) unless you say otherwise and the harness root (`~/Jason`) always, saying so.

## Installing

One line, on macOS and Linux:

```sh
curl -fsSL https://get.jasonharness.ai/releases/latest/download/install.sh | sh
```

and on Windows, in PowerShell:

```powershell
irm https://get.jasonharness.ai/releases/latest/download/install.ps1 | iex
```

Jason is released under the MIT licence: <https://github.com/reply-team/jason-ai/blob/v{{version}}/LICENSE>.

On macOS, Windows and Linux, Jason is one installation: the Jason Desktop application, which carries `jason`, the command
line your terminal and your agents use. It is installed once, updated once and removed once. Each line installs it:
it checks the application's download against `checksums.txt`, and on macOS and Windows its signature, puts it in its
place, opens nothing, and has the `jason` it carries put `jason` in the terminal and Jason's skills for Claude Code and
Codex, where each is found; another agent host gets them with `jason skills install --host <host>`. On Linux it is the
deb where there is apt, installed by apt with an administrator's password asked once, and the AppImage, for your account
alone, elsewhere. Running the line again over an installed Jason of the same version downloads nothing and says so. To
install this release rather than the latest, name it:

```sh
curl -fsSL https://get.jasonharness.ai/releases/download/v{{version}}/install.sh | sh -s -- --version {{version}}
```

```powershell
& ([scriptblock]::Create((irm https://get.jasonharness.ai/releases/download/v{{version}}/install.ps1))) -Version {{version}}
```

## Upgrading from 0.1.0

If this machine ran 0.1.0 with autostart enabled, run `jason runtime autostart enable` or `disable` once from an
ordinary prompt — if that answers Access is denied, follow its message first — then `jason runtime stop` once, then
`jason runtime start` (or sign in again, with autostart enabled). 0.1.0's logon task started a runtime that outlives a
sign-out and holds the data directory; until it stops, the runtime this version starts at sign-in finds the directory
taken and exits.

## For scripts that call the CLI

Since 0.34.0, `jason suppression remove`, `jason route set`, `jason route unset` and `jason role set-profile` take no
default actor: outside a run, a command that does not name who acts with `--actor human:<Name>` exits 2 before any
request.

## Checking a download by hand

```sh
sha256sum --check --ignore-missing checksums.txt
```

On Windows, compare `Get-FileHash` of the archive with its line in `checksums.txt`.

If you then put the executable in place by hand, keep `LICENSE` and `THIRD-PARTY-NOTICES` beside it, named
`jason-LICENSE` and `jason-THIRD-PARTY-NOTICES`.

## What is signed

The macOS executable is signed with Reply's Developer ID and notarized by Apple. Before anything is published, the
release's macOS job has `spctl` assess the executable's signature and stops unless that signature is accepted from the
source `Notarized Developer ID`; the same job starts a copy carrying the quarantine flag a browser puts on a download,
and its log says whether that copy started and opened its database. The ticket is not stapled to the file, which a
bare executable has no place for; for a file without a stapled ticket, Apple's documentation says Gatekeeper finds the
ticket online. The quarantine flag is put there by the browser that downloaded the file, not by `curl`, so the
one-liner's download has none and `install.sh` clears nothing; an archive fetched with a browser and unpacked by hand
keeps the flag.

Who signed it is yours to read: `codesign -dv --verbose=2` on the unpacked executable prints an
`Authority=Developer ID Application:` line naming Reply and its team id in parentheses, the same id the
`TeamIdentifier=` line gives. `spctl` accepts the signature of any notarized Developer ID from the source
`Notarized Developer ID`, so it is that name and that team id, not the acceptance, that say the executable is Reply's.

The one native library the executable carries, `libe_sqlite3.dylib`, is signed with the same Developer ID and
timestamped before it is bundled; the executable unpacks it under `~/.net/jason/` the first time it runs, and
`codesign -dv --verbose=2` on it prints the same `Authority=` and `TeamIdentifier=` lines. So the executable keeps the
hardened runtime's library validation, which loads only a library signed by Apple or by the executable's own team, and
it ignores `DYLD_` environment variables: the only entitlements it carries, `com.apple.security.cs.allow-jit` and
`com.apple.security.cs.allow-unsigned-executable-memory`, let the .NET runtime compile code as it runs.

The Windows executable is signed with Reply's certificate through Azure Artifact Signing, and timestamped under
RFC 3161, so the signature stays valid after the certificate expires. Who signed it is yours to read, in Windows
PowerShell or PowerShell alike: `Get-AuthenticodeSignature` on the unpacked executable says `Valid`, and, run where it
was unpacked, `(Get-AuthenticodeSignature .\jason.exe).SignerCertificate.Subject` prints the subject the certificate
is issued to, which begins `CN=ReplyApp Inc.`; `signtool verify /pa /v`, where the Windows SDK is installed, accepts it
and prints the timestamp. An archive a browser downloaded carries the mark of the web, and
SmartScreen looks at the executable unpacked from it the first time it runs. SmartScreen's reputation for a new
publisher builds over downloads, so in the first weeks of signed releases a download may still show its dialog;
`install.ps1` clears that mark from the installer it downloads, after checking its signer.

The Linux executable is not signed, and nothing else a release carries is either, apart from the desktop's installer
and Mac packages, as "Desktop" above says.

Both scripts check the archive against `checksums.txt` before unpacking. On Linux that check is the only provenance
there is; on macOS and Windows the signature says who built the executable as well.
