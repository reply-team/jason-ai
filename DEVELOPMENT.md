# Developing Jason

For people working on Jason itself: building and running this checkout, the commands, and how a change lands. To use
Jason, install a release instead ([docs/INSTALL.md](docs/INSTALL.md)): nothing here is built, cloned or tested for that.

You need the .NET SDK named in `global.json`, Node 24 for the UI, and git.

## Run a build of this checkout

Copy the block for your system and run it from the root of the checkout. It builds the executable, gives it a data
directory of its own, deploys the role skills from this checkout, builds the UI, and starts the runtime. The first line
names the folder everything goes into; change it there and nowhere else, for example one folder per branch.

**Linux**

```sh
export JASON_DEV=~/jason-dev && export JASON_DATA_DIR="$JASON_DEV/data" && \
dotnet publish dotnet/src/Jason.App -c Release -r linux-x64 --self-contained -p:PublishSingleFile=true -o "$JASON_DEV/bin" && \
"$JASON_DEV/bin/jason" skills install --roles-only --source . && \
(cd ui && npm ci && npm run build) && \
mkdir -p "$JASON_DATA_DIR/ui" && ln -sfn "$PWD/ui/dist" "$JASON_DATA_DIR/ui/custom" && \
"$JASON_DEV/bin/jason" runtime start
```

**macOS** (Apple silicon)

```sh
export JASON_DEV=~/jason-dev && export JASON_DATA_DIR="$JASON_DEV/data" && \
dotnet publish dotnet/src/Jason.App -c Release -r osx-arm64 --self-contained -p:PublishSingleFile=true -o "$JASON_DEV/bin" && \
"$JASON_DEV/bin/jason" skills install --roles-only --source . && \
(cd ui && npm ci && npm run build) && \
mkdir -p "$JASON_DATA_DIR/ui" && ln -sfn "$PWD/ui/dist" "$JASON_DATA_DIR/ui/custom" && \
"$JASON_DEV/bin/jason" runtime start
```

**Windows** (Command Prompt)

```bat
set JASON_DEV=%USERPROFILE%\jason-dev
set JASON_DATA_DIR=%JASON_DEV%\data
dotnet publish dotnet/src/Jason.App -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -o "%JASON_DEV%\bin" && ^
"%JASON_DEV%\bin\jason.exe" skills install --roles-only --source . && ^
npm --prefix ui ci && npm --prefix ui run build && ^
(rmdir "%JASON_DATA_DIR%\ui\custom" 2>nul & mkdir "%JASON_DATA_DIR%\ui" 2>nul & mklink /J "%JASON_DATA_DIR%\ui\custom" "%CD%\ui\dist") && ^
"%JASON_DEV%\bin\jason.exe" runtime start
```

The two `set` lines stay on lines of their own: cmd reads a whole line before it runs any of it, so a variable set
inside a chain is not yet set where the chain uses it. `mklink /J` makes a junction, which needs no administrator
rights; `rmdir` on a junction removes the link, never `ui\dist`.

What it leaves you with:

- **Its own data, never `~/.jason`.** A development build migrates the database it finds; a release may then refuse
  to open it. `JASON_DATA_DIR` lasts only in that terminal: in a new one, set the two variables again (the first
  line, or the two `set` lines on Windows) before running the build as `$JASON_DEV/bin/jason`
  (`%JASON_DEV%\bin\jason.exe` on Windows).
- **The role skills as this checkout has them**, uncommitted edits included. `jason skills update` reads the same
  checkout again. Without `--roles-only` the interactive and business packs go into your agent's own configuration
  (each detected host's skills root), which an installed release shares, and where Claude Code is found the deployment
  also registers Claude Code's plugin `jason` for your account, naming this build and its data directory: every Claude
  Code session of the account loads it from its next start. Before you delete the folder, take it off with Claude
  Code's own two lines, `claude plugin uninstall jason@jason-cards -s user` then `claude plugin marketplace remove
  jason-cards`, where `claude plugin list --json` shows it reading from this folder. With `--roles-only` nothing is
  registered, and an update of this build, whose data directory is not `~/.jason`, never registers it for the first time.
- **The UI served from `ui/dist`**, linked as the data directory's `ui/custom/`, which the runtime serves before
  anything else. `npm run build` writes the `manifest.json` the runtime asks for, so every later build is served by the
  next request; while you work on the UI, `npm run dev` in `ui/` rebuilds on every change. Jason Desktop draws it, started
  on the same data directory as [desktop/README.md](desktop/README.md) says; a browser tab draws one sentence of it.
- **The runtime on port 52766**, or the next free one if an installed runtime already has it. `jason status` lists the
  rest; its `path` check fails, because this build is not on your PATH, on purpose.

After pulling changes, stop the runtime (`jason runtime stop`, run as above) and run the block again: the executable
cannot be replaced while it runs on Windows, and the data directory moves forward with the new build. To go back to an
older build, start from a new folder.

To stop and remove it all: `jason runtime stop`, run as above, take Claude Code's plugin off as above where a deployment
without `--roles-only` registered it, then delete the folder.

## Commands

- Build: `dotnet build dotnet/Jason.slnx`
- Test everything: `dotnet test --solution dotnet/Jason.slnx`
- Test one project: `dotnet test --project dotnet/tests/Jason.Runtime.Tests`
- Test one method or class: append `-- --filter-method "*MethodName"` or `-- --filter-class "Namespace.ClassName"`
- `Jason.Runtime.Tests`, `Jason.Cli.Tests` and `Jason.App.Tests` take every folder that holds a `claude` program off the
  tests' PATH before any test runs, so a program that shares such a folder, npm's global folder for example, leaves the
  tests' PATH too, and a test that relies on it fails locally.
- Prompt tests (`dotnet/tests/Jason.Prompt.Tests`) read a skill's agreed behaviour from the `jason` commands an agent runs
  against a stand-in `jason`, from the last line of each answer, where an offer stands, and from the whole answer, where
  an item is shown, scenario by scenario (`Scenarios/<family>/*.json`). Their ordinary tests drive the harness
  with a fake agent and start nothing; a real run starts an agent host and is paid, so it runs only when asked, with the
  category filter and the host both named, and skips saying what is missing otherwise:
  `JASON_PROMPT_HOST=claude_code dotnet test --project dotnet/tests/Jason.Prompt.Tests -- --filter-trait "Category=prompt"`.
  It needs Claude Code on the PATH, or its full path in `JASON_PROMPT_PROGRAM`, and a credential in `ANTHROPIC_API_KEY`
  or `CLAUDE_CODE_OAUTH_TOKEN`: each run has a home of its own, so the account's own sign-in is not carried. Each run's
  folder is made under the system's temporary folder, and Claude Code reads the `CLAUDE.md`, `CLAUDE.local.md` and
  `AGENTS.md` of every folder above the one it starts in and the settings at the top of a git work tree, so a real run
  needs a temporary folder (`TMPDIR`, `TMP` on Windows) outside any checkout and any folder that holds such a file: it
  refuses to start under one and names it. Each scenario runs `JASON_PROMPT_RUNS` times (5 when unset) and passes when
  at least `JASON_PROMPT_PASS` of them do, or where that is unset the share its own `pass` names, or 0.8. A feedback
  scenario names 1.0 where no run may do otherwise: where no run may offer feedback, because Jason did not cause the
  matter, the level is off or the quick start runs, and where the person asks to tell the team about a role's work, which
  every run previews. One where Jason caused the matter and an offer is due names 0.5, since an offer in half the runs is
  what the offer is held to. Claude Code is started once per line the person says, 105 lines over the feedback
  scenarios, so 525 starts at the default. `JASON_PROMPT_MODEL` names the model. Each scenario's report — every run's commands, why a run failed,
  what the agent answered and what the runs cost — is written to `JASON_PROMPT_RESULTS`, or to `jason-prompt-results`
  under the system's temporary folder.
- Start a long pass (the whole suite, the install-script classes) from a terminal you keep open, or as a background task
  of that terminal, never through a hidden window or a detached launcher: started that way, whole passes have failed the
  install-script tests whose PowerShell 7 children hang for their full two-minute bound and print nothing, and the same
  tests pass attached. A one-test run under a hidden launcher passes, so the cause is not pinned down; the product starts
  its own children with no window and no shell, and a child so made ran under hidden and detached drivers without a hang.
- Run without publishing (with `JASON_DATA_DIR` set as above): `dotnet run --project dotnet/src/Jason.App -- --version`
  · `-- runtime run` · `-- runtime status` · `-- runtime start` (background; nothing is registered until you ask)
  · `-- runtime stop` · `-- runtime autostart enable | disable | status` · `-- campaign list` · `-- workitem list`
  · `-- role list` · `-- plugin list` · `-- plugin reload` · `-- ui pair`
- Add a migration: `dotnet tool restore` once, then
  `dotnet ef migrations add <Name> --project dotnet/src/Jason.Runtime --startup-project dotnet/src/Jason.Runtime --output-dir Persistence/Migrations`
- Publish: `dotnet publish dotnet/src/Jason.App -c Release -r <rid> --self-contained -p:PublishSingleFile=true`
- UI: from `ui/`, `npm ci`, `npm run check`, `npm test`, `npm run build`, `npm run package`, `npm run e2e` (the last
  needs a Release build of `Jason.App`). After a change under `ui/src/cards/` or to what it draws from, `npm run cards`
  writes the cards page the executable embeds (`dotnet/src/Jason.Cli/Cards/cards.html`); commit it, since `npm test` fails
  while the committed page is not what the build makes.
- Desktop: from `desktop/`, `npm ci`, `npm run check`, `npm test`; `desktop/README.md` says how its bundle is prepared
  and the window started.
- Claude Code's plugin: `claude plugin test embedded/claude-code`, with Claude Code on the PATH and no sign-in needed. CI
  runs it in the UI's job, under the Claude Code version `.github/workflows/ci.yml` pins, its linux-x64 binary downloaded
  from the vendor's release host and checked against that version's manifest, with no install script run, and a failing
  test fails the run.

## How a change lands

The conventions the code follows — the layout, the boundaries the build enforces, the terminology, the rules of the
API, of persistence and of the logs — are in `CLAUDE.md`, which every AI session reads and which holds for people just
the same. This section is how a change travels from a branch to a release.

**Three kinds of branch.** `main` is what has been released: a release is tagged on its pull request's head and
published from that tag, and the pull request merges into `main` only once the publication is checked, so `main`,
whose README and pages GitHub shows, never describes a release that is not out; a hotfix is tagged on its merge
instead ("A hotfix", below). A release branch, `release/<name>`, carries one release's scope, and several can run at once. A
change is made on a feature branch cut from its release branch, and its pull request targets that release branch.
When no release branch is open, a change starts as an issue or a discussion; `CONTRIBUTING.md` says where. The third
kind is a hotfix's branch, `hotfix/<name>`, cut from `main` for a small fix that cannot wait for the next release; "A
hotfix" below says what it is and what CI runs for it.

**One pull request per increment.** A branch carries one change: a feature, a fix, a document, a skill's text. Two
independent things are two pull requests, so that a problem found in one half does not hold up the other, and the
commit the change leaves says one thing.

**Squash merges.** A pull request into a release branch is squash-merged: the release branch takes one commit per pull
request, and that commit's message is the pull request's title and body, written for a reader who was not there —
what changed, why, how it was verified. The release's own pull request into `main` is squash-merged too, so `main` takes
one commit per release, and after it the one that moves `main` to the next version; a hotfix's pull request is
squash-merged into `main` the same way, and is its release's one commit.

**What CI runs, by stage.** Before a push, the critical tier is run locally: the tests that carry the `Critical` trait,
run with `--filter-trait "Category=Critical"`, about three minutes on a workstation. The tier holds the test of each
family that goes red first and two kinds a change can turn red without touching them: the tests that run a migration's
`Up` or `Down` or hold the migrations' history, and the tests of the commands the pages print. Of the other tests that
read a page, the claim-order, block-clear and canonical-reads guards that also read code other than the operation
catalog, or a file outside `docs/`, are in the tier too, so a change to that side alone, which names nothing under
`docs/`, is red on its own run; other page guards that read code are read first at the release's pull request. A pull
request into a release branch runs the Linux set — the version check, the linux-x64 build with the critical tier, the
install script on
Ubuntu, an update on linux-x64, the UI's checks with Claude Code's plugin tests, and the desktop's — and merges on
green. A change is cleared by the tests it touched, the tests that check a list or a table it edits (for a page, the
tests that read every page), a review by whoever leads the release and one by a reviewer who reads only the change, and
that Linux set; the whole suite runs once per release, at the release's pull request into `main`. That pull request runs
every check, the whole suite included, on Linux, Windows and macOS, and its head is tagged only when that run is green.
At the tag, the release workflow runs the critical tier again and packages and smoke-tests the executable for each
platform; it does not run the whole suite again, since the tag is the tree that run tested. The pull request merges into
`main` once the release published from that tag is checked. A pull request whose test is the critical tier — a draft's
push, a pull request into a release branch, the version pull request and a hotfix's — and that changes a path under
`docs/` runs the tests that carry the `Pages` trait beside the tier, in the tier's own part on linux-x64, each test once
(`--filter-trait "Category=Critical" --filter-trait "Category=Pages"`), so a page guard its change breaks is red on its
own run; a pull request that changes nothing under `docs/` runs the tier alone. A pull request into `main` that is
neither the release's nor a hotfix's and changes pages alone runs the pages set once it is ready. A page is Markdown
that no release packs and no check the pages set skips reads: outside `dotnet/`, `.github/` and `plugins/`, and outside
`ui/`, whose Markdown the UI's format check reads; not under `skills/`, `embedded/`, `desktop/shell/` or
`desktop/resources/`; not the chat's instructions (`desktop/chat-instructions.md`) and not the wiring check's page
(`docs/golden-path.md`); a plain file before and after. A path that names one of these places in other capitals is no
page either. The pages set is the version check, linux-x64 testing the tests that carry the `Pages` trait, every test
whose outcome can depend on a page (`--filter-trait "Category=Pages"`), with no package, and the desktop's job running
its page tests and the download address's tests; every other check reports as skipped. A page is documentation, so the
push its squash makes to `main` gets the version check alone, and the tests run once. `.github/workflows/ci.yml` says
which run each event gets, `CiRunsTests` holds the workflow to that rule, and `docs/release-and-update.md` is the
release's contract.

**The proof of the Codex host.** `pwsh .github/scripts/Test-CodexHost.ps1` runs a role with the real Codex CLI, with no
sign-in and no model, and holds it to reaching this machine's runtime and to reading, writing and reaching nothing else;
its own help says what it does, and what it changes on Windows. The version of Codex it fetches and its checksums are
pinned in it. `.github/workflows/codex-sandbox.yml` runs it on macOS, Windows and Linux: by hand, on a pull request into
any branch that changes the Codex host, the proof or the workflow, and on every pull request into `main` from a release
branch. No ruleset requires any check of `.github/workflows/codex-sandbox.yml`: a red one stops no merge, and is read by
whoever leads the release.

**A hotfix.** A hotfix is a small, local fix of what was released that cannot wait for the next release: no database
migration, no contract document, no CLI verb or Runtime API change, nothing of the installers or of the update path.
Anything wider is an ordinary patch, made through a release branch. A hotfix is made on a branch `hotfix/<name>` of this
repository, cut from `main`, and lands through one pull request into `main` that carries all of it: the failing test,
then the fix, and the release notes of the version `main` builds. No release branch is opened for it. A hotfix cannot
move the version, since the version prefix's file is on the list below, so the version pull request that moves `main` to
the next version after a release comes before the next hotfix, as it does after every release. One reviewer reads the
change while CI runs. A draft's push runs the Linux set; once the pull request is ready, CI runs the hotfix set: every
platform's package and, on Linux, Windows and macOS, the critical tier under the platform's own check, with the install
script on Ubuntu, an update on linux-x64, the UI's checks with Claude Code's plugin tests, and the desktop's. On Linux
that is less than any other pull request into `main` that changes more than pages runs, which tests the whole suite
there: a hotfix trades the whole suite before its merge for the tier on every platform. Of the other checks the ruleset
on `main` requires, an update on win-x64 reports as skipped by rule, and the suite under a release's version, the
executable on a Windows older than 24H2 and the install script on Windows skip by their own condition, which reports
success as well; all four run on `main` after the merge. Each test job's summary says how many minutes its tests took.
After the squash, `main` passes over the hotfix's record of the tree it tested, so the push the squash makes is decided
as one no run recorded and runs every check there, the whole suite on every platform included, with one exception: a
hotfix that changes documentation alone gets the version check alone there, as any such push to `main` does, and whoever
leads the release starts every check by hand. That run blocks nothing: whoever leads the release watches it, and a check
red there is the next hotfix. Then the merge is tagged and the release runs. No dry run comes before the tag, since a
hotfix touches nothing of building or packaging, and a release run that fails costs a version number — the version pull
request moves `main` to the next one, and the fix is released under it — and never moves a tag.

The version check refuses a hotfix's pull request, draft or ready, that changes, adds or removes a path of the list
below — a path renamed into or out of the list, and a file whose mode alone changed, among them — in one sentence naming
the first such path, and nothing else of its run starts: such a change goes through a release branch. A name git prints
quoted, one with a character outside ASCII, a tab, a quote or a backslash in it, cannot be judged against the list, and
is refused the same way. The list is the one the workflow reads, kind by kind; a path is matched whole, `**/` standing
for any number of folders, none included, `/**` at the end for everything under a folder, and `*` for any run of
characters within one name.

- the database's shape: `dotnet/src/Jason.Runtime/Persistence/Migrations/**`
- the contract documents and the operation catalog: `docs/contracts/**`, `dotnet/src/Jason.Contracts/Api/Operations.cs`
- CI and the release's machinery: `.github/**`
- installing, updating and uninstalling: `install/**`, `desktop/installer/**`, `dotnet/src/Jason.Cli/Update/**`,
  `dotnet/src/Jason.Cli/Installation/**`, `dotnet/src/Jason.Cli/Uninstall/**`, `dotnet/src/Jason.Cli/Ui/**`,
  `dotnet/src/Jason.Cli/Skills/**`, `dotnet/src/Jason.Cli/Autostart/**`, `dotnet/src/Jason.Cli/Plugins/**`,
  `dotnet/src/Jason.Contracts/Update/**`, `dotnet/src/Jason.Runtime/Update/**`, `desktop/src/update*.ts`,
  `desktop/src/uninstall*.ts`, `desktop/src/rollback*.ts`, `desktop/src/installation*.ts`,
  `desktop/src/machine-setup*.ts`, `desktop/src/carried-*.ts`, `desktop/src/own-runtime*.ts`, `desktop/src/path-*.ts`,
  `desktop/src/remove-placed*.ts`, `desktop/src/bundle-copy*.ts`, `desktop/src/linux-package*.ts`,
  `desktop/src/login-item*.ts`
- the build and what it depends on: `**/*.csproj`, `**/*.props`, `**/*.targets`, `**/*.slnx`, `**/*.manifest`,
  `**/*.entitlements`, `global.json`, `**/dotnet-tools.json`, `**/package.json`, `**/package-lock.json`,
  `**/tsconfig.json`, `desktop/electron-builder.config.mjs`, `desktop/electron-builder.config.d.mts`,
  `desktop/scripts/**`, `ui/scripts/**`, `ui/vite.config.ts`, `**/THIRD-PARTY-NOTICES`

`RELEASE-NOTES.md` and the recorded exchanges under `docs/api/fixtures/` are a hotfix's to change; whether a change adds
or alters a CLI verb or the Runtime API is the reviewer's to read, not a path's. The check is a rail for the lane's honest
use, not a wall: a pull request into `main` from any other branch still runs the Linux set, or the pages set when it
changes pages alone, with no such check, as before, and what stands behind every pull request into `main` is that whoever leads the release reads it and merges it. A branch
of that name from a fork is any other pull request into `main`, and its paths are not judged.

**Nothing internal in what reaches this repository.** Every branch here is public. Commit messages and pull request
bodies carry no tracker key, no link to a private system, no pointer to a plan or a note outside the repository, and no
tooling attribution trailer: an AI assistant adds `Co-Authored-By` and other attribution trailers by default, and they
are stripped before the push. The reasoning a key would have pointed at is written into the body instead. A branch may
be named after the tracker story it implements; that name is the one place a key appears, and it never reaches a commit
of a release branch or of `main`. `RepositoryHygieneTests` reads every file of the tree and its name for these, and
the `hygiene.yml` workflow reads every pull request's added lines, the names it gives files, its title and its body.

**Tests and fixtures use made-up data.** Never a real person's name, a real login, a real profile link, a real mailbox
or a live provider identifier: not in a test, a fixture, a document, a pull request body or a commit message. A key or
a token of any kind reaches no file of this repository, and no log, state or setting Jason writes.

**A red run is read before it is re-run.** A job that fails on a tree a green run already covered is a candidate
defect — a timing assumption, a file still held, an order a test relied on — until its log says otherwise. It is
diagnosed from the log first and re-run after, never re-run to see whether it goes away.

**Plans, designs and scratch files stay out of the repository.** A note written while working is kept beside the
checkout, not in it. What has lasting value is written where a reader will look for it: `docs/` for a contract, the
README of the area for how it is used.

**The pipeline and the rulesets change together.** A job renamed, added or removed in `.github/workflows/ci.yml` is a
check a ruleset still waits for, or never asked for; the ruleset on `main` and the one on `release/*` are changed in
the same breath, or every merge blocks.

**The numbers in old commit subjects.** Until 0.24.0, Jason was developed in a private repository, and its whole
history came here with it. A commit made before 0.24.0 whose subject ends in "(#N)" names a pull request of that
repository. GitHub links "(#N)" in a subject to the issue or pull request of this repository that has the number, so in
those commits the link leads to something unrelated. From 0.24.0 on, the numbers are this repository's own.

**The tags before 0.24.0.** The tags `v0.1.0` to `v0.23.0` point at snapshots of the open part published here at
those versions; the releases, from `v0.7.0`, and their assets are unchanged.
