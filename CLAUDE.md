# Working in this repository

Jason is a local-first, vendor-neutral SDR domain runtime: a .NET runtime process that owns durable
campaign state and exposes a loopback Runtime API, a CLI that is a pure client of that API,
JavaScript plugins that execute provider operations in a separate plugin-host process, and skills
that teach AI agents the job. `docs/architecture.md` is the design authority for anything not
covered here. Jason is used from a release; nothing here is built, cloned or tested to use it: this
repository is for changing Jason.

## Layout

- `dotnet/` — all C#: `Jason.slnx`, `src/Jason.App` (the single executable; picks the mode from
  argv), `src/Jason.Cli`, `src/Jason.Runtime`, `src/Jason.PluginHost`, `src/Jason.Contracts`,
  `tests/` (one xUnit project per source project).
- `plugins/` — plugin marketplace. `skills/runtime/`, `skills/business/` — skill packs. `docs/` —
  maintained documentation only.
- `ui/` — the UI Jason Desktop draws: a React client of the Runtime API, which the runtime serves, built into the release
  asset `jason-ui.zip`; `ui/README.md` says how it is built and tested.
- `desktop/` — Jason Desktop, an Electron window onto the installation the CLI uses. A release publishes from it the
  Windows installer, a disk image and an update archive for each Mac architecture, a deb and an AppImage for Linux on x64,
  the update feeds and the block maps; `desktop/README.md` says how it is built and tested, and `docs/desktop.md` is its
  page for a person.
- `embedded/claude-code/` — Claude Code's plugin that Jason places itself: the registration of the cards' server and the
  hooks module of the four strips, embedded into the executable; its `README.md` says how it is tested.
- `get/` — the Cloudflare Worker that answers the short paths of `get.jasonharness.ai` (`/install`, `/desktop/*`,
  `/stats`); `get/README.md` says how it is tested and deployed.
- `LICENSE` — MIT, for everything in the repository, the runtime included; every archive carries it as `LICENSE`, beside
  the executable and `THIRD-PARTY-NOTICES`.
- `global.json` at the root pins the SDK; run every command from the repository root.

## Commands

Building, testing, migrations, the UI's checks, and running a build of this checkout with its own data, skills and UI:
[`DEVELOPMENT.md`](DEVELOPMENT.md).

## Boundaries that the build enforces

- `Jason.Cli` references only `Jason.Contracts` and the HTTP client. Never `Jason.Runtime`, EF Core
  or SQLite: the CLI never touches the database, it talks to the Runtime API.
- Plugin JavaScript never runs inside the long-lived runtime process; it runs in the plugin-host mode
  of the same executable. `Jason.Runtime` references neither Jint nor `Jason.PluginHost`;
  `Jason.PluginHost` never references `Jason.Runtime`; manifests are read with YamlDotNet in
  `Jason.Runtime` only, so the contracts, the CLI and the host stay YAML-free.
- The dispatcher is deterministic runtime code; it never reads the meaning of a work item's context.
- Every child process is made by `ChildProcess.StartInfo` and started by `ChildProcess.Start`, with no console
  window of its own and no shell, and on Windows with the starting thread's error mode keeping the boxes the start
  itself raises, for a file that is no program image, off the desktop (`StartErrorMode`); a started child's own
  loader errors, a missing DLL say, follow the process error mode it inherits; a system tool is started by its full
  path, and the door refuses a name that is not one; a guard reads the compiled IL of every production assembly and
  refuses a
  `ProcessStartInfo` made anywhere else, a `Process.Start` anywhere else, a write to `CreateNoWindow` or
  `UseShellExecute`, `Process.Start` from a file name, and a read of a process's `StartInfo`. Reflection,
  expression trees and `new T()` are beyond what it reads.
- Publication: this repository is public. Every file in it, every commit message and every pull request's title and
  body is read publicly, so none of them carries a tracker key outside a branch name, an attribution trailer, a
  pointer to an internal note, plan or system, a link to a private repository, a real person's name or account in the
  text (git's author fields and CODEOWNERS aside), or a secret. `RepositoryHygieneTests` holds every file of the tree
  to the patterns a machine can check, and every link to a path of this repository to a file the tree holds; the
  `hygiene.yml` workflow holds each pull request's added lines, title and body to the same patterns. The rest is the
  author's to keep.
- Package versions live in `dotnet/Directory.Packages.props` only. `THIRD-PARTY-NOTICES` covers every package of
  `Jason.App`'s closure and the runtime packs the executable carries; after a package or SDK change
  `ThirdPartyNoticesTests` is red until `pwsh .github/scripts/Write-ThirdPartyNotices.ps1` writes it again.
- Warnings are errors. Every test runs offline and uses an isolated temporary data directory.
- The UI is one more consumer of the Runtime API, and Jason stays command-line first and agent first. Three tests for
  anything the UI needs from the runtime: it gets a CLI verb that makes sense typed by a person or an agent (the one door
  outside the catalog is the pairing exchange `POST /ui/session`); it returns facts, never views; the runtime never
  knows a screen exists — no route named after a page, no state, preference or cache kept for it, and with `<data>/ui/`
  absent the runtime is unchanged (`UiGuardTests`). A UI token has the run token's rights: one level of trust, the
  machine's user. The UI is tested in three layers (`ui/README.md`, "Testing"): unit tests of dense logic in Node, screen tests against the exchanges the runtime's own tests recorded under
  `docs/api/fixtures/` (`ApiFixtures`, held one-to-one with the files and rewritten only under
  `JASON_UPDATE_FIXTURES=1`), and a browser smoke of the seams alone. Nine guards hold the layers: the unit project
  runs without a DOM and may not import React; no `.json` under `ui/` but the configuration; a dependency allowlist; the
  fixture catalog; the console's templates (markup only from its tag, into the page only through its painter, no
  inline handler or style); the desktop seam, its members named once more; the committed cards page, what the build
  makes; only the smoke's harness starts processes; one CI job runs all of it.

## Conventions

- Terminology: **plugin** (not adapter), **WorkItem** (not Task), **channels** (not handles).
  Skills, memory files, named preferences, campaign context, role notes and learned practice are six distinct
  knowledge concepts; do not blur them. Membership in a Jason campaign is local; `campaign.enroll` — a later,
  provider-side, approval-gated act — is a different thing.
- Runtime API: RPC style, `POST /v1/{noun}.{verb}` for everything, reads included, with one declared exception:
  `GET /v1/journal.stream`, the journal's lines as they are written over a WebSocket, is a `GET` because a WebSocket
  upgrade is one by its protocol, and `jason journal watch` maps to it one to one. Success is 200
  with a bare DTO; errors are `{"error":{"code","message","retryable"}}` with snake_case codes.
  JSON is snake_case, enums are snake_case strings, timestamps are ISO-8601 UTC, public ids are
  prefixed ULIDs (`cmp_…`, `wi_…`, `att_…`, `rol_…`). Partial patches distinguish absent from null
  (`Optional<T>`); lists paginate with `limit`/`cursor`; every mutating request may carry `actor`
  and `reason`, with one declared exception: `workitem.review` refuses a `reason`, because a reason is journaled and a
  doubt's sentence never is. `campaign.create` and `workitem.create` also take a caller's `idempotency_key`, kept on
  the entity it created and never derived by the runtime or the CLI (`docs/work-execution.md`).
- Work execution: work items move through one transition table (`WorkItemTransitions`) and end
  through one routine (`AttemptOutcomes`); never write a status elsewhere. The attempt id is the
  fencing token: executor operations change state through a single guarded UPDATE, never
  read-then-write. The dispatcher claims inside `BEGIN IMMEDIATE`, at most as many items as it has
  free handler slots, one per campaign per scan. The launch envelope goes to the child on stdin;
  nothing goes on argv, and the capability token never reaches a child's environment, a
  work-directory file or an attempt row (redacted). `docs/work-execution.md` is the contract.
- Canonical operations: a contract is data, not code. One JSON document per operation lives under
  `docs/contracts/operations/` and is embedded into `Jason.Contracts` as a resource, so the file a
  plugin author reads is the file the runtime enforces — never write a second copy of a rule that
  document already states. Schemas are the restricted JSON Schema dialect `SchemaValidator`
  publishes; a keyword outside that vocabulary is refused rather than ignored. `context.input` is the
  reserved work-item context key carrying an operation's arguments: it is validated at
  `workitem.create`, and again at `workitem.update` whenever a patch names the key. The fixtures
  under `docs/contracts/fixtures/` are executed by tests, so a document and the code cannot drift
  apart. `docs/contracts/README.md` is the contract. The delivery contract, `notification.send`, is a family of its
  own under `docs/contracts/notifications/`, embedded the same way and never in the operation catalog.
- Routing: which plugin performs an operation for a campaign is a route, resolved by a pure function
  over an immutable snapshot — campaign operation and channel, campaign operation override, campaign
  default, global operation and channel, global operation override, global default, with exact
  masking and no fallback to another plugin. Routes are frozen
  by the same reload that freezes plugins: the `Routes` section of `settings.json` is read only
  there and at startup, a campaign's `route.set`/`route.unset` copy the global half from the active snapshot, with
  scope `global` they write the section through the runtime's one writer of the settings file, which keeps every byte
  it does not own, and run that reload in the same act, putting the file back when it refuses, and a bad route rejects
  the whole reload. The claim is fail-closed: thirty-five checks in one published
  order, one code per reason, decided before a child exists, with the attempt kept; an audience's definition is the
  provider's own shape, held at the claim to the schema the routed plugin declares, never at create. A binding names
  an account and never a credential. A person's reads on request are routed by the person's pin; a campaign's reads
  (an audience's preview, a filter's values, whether the account may search) by the campaign's route for
  `audience.search`, the search they serve, held to the route's half of the claim, and `sender.list`, a read on request, by its own route on `sender_channel`; a read or a stop of a search goes
  where the search ran. A provider identifier is pinned once and never overwritten — a
  different value is recorded beside it as a divergence and the attempt still succeeds. Provenance
  is written at the claim and completed at the end; nothing rewrites it. `docs/routing.md` is the
  contract.
- Plugins: a package is `~/.jason/plugins/<id>/` with `plugin.yaml`, `main.js` and optional modules; the
  directory name is the id. The manifest is validated against one fixed vocabulary of problem codes —
  package problems reject the whole reload and keep the previous snapshot, and so does a settings file the
  reload cannot read (`settings_file_unreadable`; one that is not there rejects nothing); the four `executable_*`
  ones and, at a start only, `probe_timed_out` are environmental and only make that plugin `unavailable`.
  A provider that performs `audience.search` or `audience.preview` declares the schema of an audience's definition
  under `audience_definition`, held to the published dialect at load as a binding schema is, and one that searches
  performs `audience.search_status` and `audience.search_cancel` too.
  Every package has a `sha256:` content digest that the child recomputes before it runs anything. The
  invocation goes to the child on stdin, exactly one outcome comes back on stdout, diagnostics are JSON
  Lines on stderr, and the exit code says only whether the protocol completed (0 outcome, 2 usage, 3
  rejected, 4 host failure). Declaration is not permission: capabilities are requested by the manifest
  and granted under `Plugins:Grants:<id>`, resolved and frozen at each load; `plugin.grant` and `plugin.revoke` write one
  list there through the runtime's one writer of the settings file and run that load in the same act, and refuse an entry
  the manifest does not request, where one written by hand is only a warning; a manifest's `any_granted_host` lets a person
  grant a host it does not declare, and `*` still means the declared hosts alone. Configuration is `Plugins:Config:<id>`:
  text only, frozen at each load, handed on stdin and read with `host.config`, a secret of the invocation, never in a
  package; a manifest may declare the settings its code reads, and the runtime answers their keys, and a value only as
  one of the texts the manifest lists, never a text a person typed; `plugin.set_config` and `plugin.unset_config` write
  one declared setting through the same writer and run that load in the same act, refuse a key the manifest does not
  declare, and journal `plugin_config_updated`, which names the declared setting and never a value or a key a destination
  shaped, and the CLI sends them only for a named actor, the value on stdin and never on argv. A failure carries one of
  five classes — `transient` is retried, `permanent`, `validation` and `blocked` are final, and `ambiguous` says the
  provider may already have acted, so it is repeated only where the operation's own contract declares
  that repeating it is safe or that a recovery read makes it safe. An activated load journals
  `plugins_reloaded`; there is no `plugin.invoke` operation. `plugin.validate` holds one package, in a folder of this
  machine, to the checks a reload makes and hashes it, for an author: it loads nothing, writes nothing, starts no program
  — not a granted program's version command — and is refused a folder on a share (on Windows, where a path names one or
  a link in it leads to one), the home directory, the top of a drive, the data directory or a folder holding any of them,
  and a folder inside the data directory that is not below its plugins directory (the plugins directory itself is
  refused); inside the folder it follows no link, enters no hidden name, stops at a package's size and refuses an entry
  module under a hidden name, its own refusals, which a reload does not make.
  `docs/plugins.md` is the contract.
- Inbound sync: a scan step between the lease enforcer and the summon reads each active campaign routed to a plugin
  that reads conversations, and linked there, once per cadence — one `conversation.list` work item per page — and
  writes one reserved `inbound_reply_observed` line per thread that moved — identifiers, moments and the provider's
  flags, never a subject, a preview or a name — said once per campaign by a key. It interprets nothing; the line is a
  default manager trigger. A respond step between it and the summon reads those lines above a per-campaign watermark,
  whichever writer said them, and for a thread the campaign holds by its own pin queues a `conversation.get` and a
  `responder` created waiting on it — one open responder per thread, a further move patched onto its `inbound_reply` — with
  identifiers and moments only, and never an idempotency key; its `conversation.list` items sit ten above
  `Responder:Priority`, so the sends wait and detection does not. `docs/inbound-sync.md` is the contract.
- Events: a third contract family, `events.read` under `docs/contracts/events/`, embedded like the delivery contract
  and never in the operation catalog. A provider that declares `contracts.events` reads an account by its own cursor,
  which the runtime stores per plugin and binding identity and never parses; a read pins nothing. What is read lands
  in an append-only store — `event_sources`, `events`, `event_attributions`, under the journal's three guards — each
  event once by a key per plugin, and an event no pin matches is kept. An event reaches a campaign only by the campaign
  identifier its operations pinned, decided once when it is stored, as a reserved line: a thread the other side moved as
  `inbound_reply_observed` under inbound sync's key, a message the account sent as `provider_send_observed`, never by
  the person and no default manager trigger, every other kind as `provider_event_observed`. A scan step
  between the lease enforcer and inbound sync hands one read at a time to a reader off the scan — never a work item or a
  handler slot — for every account a route binds, on `Dispatcher:EventsCadenceSeconds`, thirty days deep, a span older
  than that said once as `events_gap_observed`; inbound sync skips a campaign routed to such a plugin only where an
  event would reach it by the campaign-pin rule — one function, which the store attributes by — and only while that
  account's last read that succeeded started within the shorter of two cadences and the look-back. A person may ask for a
  span of an account to be read again (`events.backfill`: at most 366 days back, eight waiting an account), read only in
  a scan where every account is current, by a cursor of its own that never moves the account's; `events.signal` names an
  account and nothing else and brings its next read forward, never within a minute of the last; `events.sources` is the
  accounts' record and never answers a cursor. `docs/events.md` is the contract.
- Notifications: a parked approval, a raised question, failed protective work, an account whose events were not
  read, an open provider block, an item held at a daily limit of launches, an email that bounced and a person's reply a
  role judged their own are notified as a
  pointer — counts and where to look — by a scan step after the dispatch, delivered off the scan and recorded in a
  reserved `notification_sent` line. One channel, the toast or a named plugin, is turned on or off by
  `notification.enable` and `notification.disable`, written through the runtime's one writer of the settings file and
  journaled as `notification_channel_updated`; a plugin is named as one, with the binding that says where it delivers,
  by `notification.name` through the same writer, journaled as `notification_channel_named` by the property names its
  schema declares, the rest counted, and never its values; and one channel is sent a test by `notification.test`, tried once inside the request,
  journaled as its own `notification_tested` line and counted toward nothing; notifications as a whole stay a line of
  that file. `docs/notifications.md` is the contract.
- Projects and preferences: every campaign is in exactly one project — the default one, which every installation has,
  unless it names another — and a project's slug is unique and never changes. The client is the installation and has
  no entity; what a person states about it is a named preference, a fourth contract family under
  `docs/contracts/preferences/` embedded like the others and never in the operation catalog: one value per key for the
  installation, checked against the key's schema, set and unset by a named person only, and journaled by its size and
  hash, never its value. The client, each project and each campaign have a folder under the harness root, made at the
  first create that needs it, with a marker naming its level and id and the person's memory file, `AGENTS.md`, beside a
  one-line import file for every host that reads a file of another name (`CLAUDE.md` for Claude Code); the runtime
  writes structure only — never a word of a memory file, never a delete, never
  `git` — and moves a campaign's folder by one rename when the campaign changes project, or refuses the move. A path
  is recorded on the entity; a folder is known by its marker, never its name, and a folder the person moves is
  recorded again only by `project.link`, which reads the project's folder and each folder directly in its
  `campaigns/` and never takes a campaign's project from a folder. A verb that takes a project and is given none takes
  it from the nearest marker above the folder the CLI runs in, when that folder is the one recorded, and says so on
  stderr; never a campaign. `docs/projects.md` is the contract.
- CLI: prints the exact API response as compact JSON on stdout by default, `--human` renders for
  people, stderr is diagnostics only. Exit codes: 0 success, 1 understood and refused (an API
  business error, a local act the CLI refused to perform, or a request the runtime took and did not answer within its
  operation's own `timeout_ms` and a margin, `request_timed_out`, which is not retryable), 2 usage error, 3 runtime
  unreachable or unauthorized — which `runtime status` and `journal watch` also say of a runtime that never answers. The verb map is one-to-one with API operations, held both ways — every operation is sent by a verb, as a guard reads off what the verbs post, or declared with its reason as sent by none — with **nineteen declared exceptions**, verbs no operation stands behind:
  `jason status` answers "can this installation start work?", half of which is not the runtime's to
  know, so no operation can stand behind it; `jason uninstall` takes this installation off the
  machine — a logon registration, an executable, a PATH entry, the files a deployment recorded — which
  the runtime neither performs nor is asked about; `jason install`, its other half, run by the jason the desktop
  application carries, sets this machine up for it — the terminal command, the skills of Claude Code and Codex where each is found, Claude Code's
  plugin for Jason's cards, an older command-line install retired — and of the runtime asks only to drain and stop one running from the executable it
  retires, and starts none; the `skills` and `update` nouns and the
  `jason ui install` and `jason plugin install` verbs change this installation's files — deploying skills,
  replacing the executable and redeploying the recorded skills, registering Claude Code's plugin for Jason's cards
  through Claude Code's own program, the one write Jason makes into a host's configuration and never by editing its
  files, placing the release's UI as the default build, placing a plugin package the release publishes — rather than ask the runtime anything (`ui install`
  and `plugin install` are verbs under nouns whose other verbs are operations, `plugin install` asks only the reload
  `plugin reload` asks and never starts a runtime, and the verb-map tests hold the `ui` group to its three
  operations, `install` and `open`, by what each verb sends, and the `plugin` group to its seven operations, `install`,
  `search`, `info`, `new`, `submit`, `update` and `remove` by name, and `validate` and `new` by what they send); `jason plugin search` and `jason plugin info` read the plugin
  store's catalog, one file on the web, from the address the CLI was built with unless `--catalog` names another
  (refused in a chat of Jason Desktop and inside a run), as `plugin install` reads the release feed — they read no settings,
  ask the runtime nothing but `plugin.list` under `info --human`, which says a plugin placed here is placed rather than
  offering its install, and `search` filters on this machine, so the words it is given are never sent; `jason plugin new` writes a new plugin's skeleton, one of those the
  executable carries for each kind, each of which passes `plugin.validate`, as a new folder in the plugins directory and
  never over one, and asks the runtime nothing; `jason plugin submit` asks only what `jason plugin validate` asks, reads
  the catalog as `plugin search` does, and opens the form the catalog publishes for an update where it lists the
  package's id from the package's own repository, or for a submission otherwise, none where it lists the id and no
  repository is known, or prints its address — a repository's
  new-issue form on github.com alone, over https and with no user in its address — and sends nothing;
  `jason plugin update` brings the packages placed here that the running release publishes to that release's, through the
  installer `plugin install` uses, leaving a package the release's record does not know as it is, and `jason plugin remove`
  takes a placed package off only once the runtime has reloaded without it, putting it back when the reload is refused
  or nobody answers, unless the plugins in force do not hold it — of the runtime both ask the reload `plugin reload`
  asks, and `remove`, when it is refused, `plugin.list`; neither reads the catalog or writes a setting, `remove` reads
  the settings file only to name, by key and never by value, the grants, configuration and notification channel it
  leaves for the id, and neither touches a grant, a configuration, a notification channel or a route;
  `jason ui open` opens Jason Desktop at what waits or at one item by the desktop's own `jason-desktop:` link, a window
  the runtime never knows exists, so it asks the runtime nothing, and only under `--web`, where a build of one's own is
  installed, what `jason ui pair` asks; `jason logs` reads the
  installation's log files, which the runtime writes and is never asked about; `jason session open` starts the
  person's own agent host — the one the named preference `agent.interactive_host` names — in a new terminal window at
  the campaign's folder with the item's brief as its first input, a terminal being no runtime's to start or know about,
  so the runtime is asked only what `approval get --prompt` and `decision get --prompt` ask and `preference.list`, and
  Jason's brief asks the agent to propose only and not to approve, reject or answer; what it may run is the host's own
  permission settings' to decide; with no item it opens the same terminal at a campaign's folder, a project's or the
  harness root, running the host `--host` names, else the preference's, or with `--shell` the system's plain shell,
  with no first input, and asks the runtime only `campaign.get`, `project.get`, `system.info` and `preference.list`;
  `--here` opens it at the folder the command runs in, reading no marker there, and `--resume <id>` has the host continue
  its own conversation of that id by the host's own words, kept beside its other words in `AgentHosts`, a host with none
  refused before a terminal is looked for; and with `--setup` it opens the same terminal at the installation's role
  skills folder, its plugins folder beside it where the host takes one, with the setup brief as its first input, asking
  the runtime only `preference.list` and only when no `--host` is given (the verb-map tests hold the `session` noun to
  `open` alone, and `open` to its options); `jason export`
  writes this installation's files — the database, the settings, the plugins, the role skills, the custom UI, the logs and
  the harness root's tree — into one archive, which is a true copy only while the runtime is stopped and so no operation of the
  runtime's can stand behind it: of the runtime it asks only to stop and to start, and only under `--stop`;
  `jason import` places such an archive on this machine cold, the database among them, which no runtime can take
  while it runs on them: of the runtime it asks to stop, only under `--stop`, to start, and `project.link` once for each
  project folder it placed; and `jason doctor` collects one installation into one file, half of which is not the
  runtime's to know — of the runtime it asks only what the runtime says about itself, its roles,
  profiles, routes and subscriptions, and the journal and work-item pages it counts, keeping their metadata and
  dropping their values. `status`, `logs` and
  `doctor` exit 0 or 1 and **never 3** — `logs` never asks the runtime, and for the other two "I could
  not ask the runtime" is an answer rather than a reason there is none — and the body of `status`
  carries `ready` so an agent branches on the body, never on the code. `uninstall` removes skills only
  by receipt and the rest of the installation by rule, Claude Code's plugin only where its registration names this
  installation, and keeps the data directory unless
  `--purge-data` says otherwise. `doctor` lists what it would write before it writes — `--dry-run`
  lists it and writes nothing — reaches no network and uploads nothing; only `--include-journal` adds
  what the journal entries say: campaign names and fields as they changed, project names as they changed, the folders a project link
  recorded, campaign and work-item
  contexts as they changed, result formats, the addresses and numbers put on or taken off the
  do-not-contact register, the accounts a campaign's routes and the global routes bind, the grants people gave plugins: hosts, programs, variable names, API families, directories and journal kinds, the options decisions were answered
  with, the errors attempts ended with, provider identifiers, the verdicts roles recorded on replies and the decisions
  whose answers they carry, and the standing approvals
  people set: their categories, reactions, goals and limits, the effect, tool and operation a report
  names, the failure text and receipts notification channels reported, entries people and agents wrote
  themselves, the names actors gave, and the reasons they typed — and it prints a warning; a plugin's configuration:
  `Plugins:Config` of the settings file, and a `JASON_` variable that sets it, travel under no flag, keys and values; the
  journal names the declared setting a person set or unset, never its value and never a key a destination shaped; a
  channel's failure text travels under `--include-journal`, as the list already says; the runtime's
  own report (`system_info`) travels projected, withholding channel detail, presence detail outside the
  runtime's own words, skill problem text and the release-notes URL, and the bundle says so; and before
  anything is written the home directory becomes `~`, a data directory other than `~/.jason` `<data>`
  wherever it stands, a different one the runtime keeps its data in a mark of its own, the harness root
  `<harness_root>` wherever it stands, the executable's folder outside home `<install_dir>` unless a package
  manager's prefix holds it, the account's user, machine and domain names and SIDs marks of their own, every
  plugin id, role name and skill pack name Jason did not ship an alias per distinct name (`<plugin-N>`,
  `<role-N>`, `<skill-pack-N>`), and a skill source other than the public repository, with its ref unless
  that is a release tag, `<skill-source>`.
  `CliApp` states all nineteen where the rule is written, each verb's `--help`
  publishes its own contract — which checks are required, what is removed, what is never touched and
  what a bundle never carries — and guards hold the list to these nineteen. `export` refuses while the runtime runs unless `--stop`
  is given, never writes over a file, carries the settings file with every secret in it and says so, and refuses a
  link inside a carried place, following one at its top and judging it where it leads, or a name another system cannot
  hold before anything is written. `import` refuses, before anything is written, an
  archive that cannot be read, a name that escapes, a digest that is not the listed one, an archive a newer Jason wrote
  and, without `--replace`, an installation already here; it deletes nothing, moving what is here aside, and rewrites
  in the settings file only the paths under the other machine's home, data directory and harness root.
- Persistence: EF Core over SQLite in WAL mode, snake_case tables and columns, integer primary keys
  plus a unique public ULID. The `journal` table is append-only, enforced three times over: no API
  path that changes an entry, an EF interceptor, and database triggers. Schema-less JSON — campaign
  context, contact custom fields, channel data — is stored as JSON text through a converter, and
  channels live in `contact_channels`. Migrations apply automatically on runtime start after a
  pre-migration backup; before them, first of all, a database holding a migration this build does not know is refused
  (`data_newer`) with no file added or removed and the database and its log unchanged; a migration that fails puts that backup back and the start fails saying so,
  and older backups are pruned only after a migration has succeeded. After them, at every start and before anything is
  served or claimed, the email addresses an earlier version stored are given their key (`StoredEmailKeys`) on the
  register and at the contacts in one transaction, under a copy of its own name; it is no migration, so an earlier
  version still starts on the data, and a start that cannot do it runs nothing. Never edit a migration after it
  has been committed; raw SQL such as the journal triggers is added to a new migration when it is
  created. `work_items.result_json` is frozen by a trigger once the item is finished; a filtered
  unique index allows one live attempt per item.
- Configuration: strongly typed options only; user overrides in `~/.jason/config/settings.json`,
  environment variables `JASON_*`; the data directory itself comes from `JASON_DATA_DIR` or
  defaults to `~/.jason`, and the harness root from `Harness:Root` or defaults to `~/Jason` — an absolute path, never
  the home directory, a folder holding it or the top of a drive, nor the data directory, a folder inside it or one
  holding it, read at every create and move; a test runtime is given a home of its own, so no test makes a folder in a
  real one. Settings are bound through `IOptions<T>` with validation on start; the
  dispatcher reads `IOptionsMonitor<T>` each tick, so edits to `settings.json` apply live except
  `Dispatcher:MaxParallel`, which sizes the handler pool when the runtime starts, and
  `Dispatcher:Enabled`, which decides at start whether this runtime has a dispatch loop at all. A live
  edit never stops the runtime: a refused edit keeps the last good settings and is logged by path and
  type, and a start with a malformed or mistyped file still fails, saying where — on stderr under
  `jason runtime run`, and after "It said:" in what `jason runtime start` answers: the line and byte
  of a malformed file, the setting's path and expected type for a mistyped one.
- Logs are JSON Lines under `~/.jason/logs/` and never contain request bodies, prompts, work-item
  contexts or the capability token: no text a person gives Jason — a context, a field, a brief, an
  operation's argument, a package's manifest, a refused setting, a reason — reaches them, held by a
  guard over every message template the runtime writes and by a run of the real executable that reads
  its own log back; the paths the installation runs from do, and a bundle rewrites them. `jason logs`
  reads them without the runtime; `jason doctor` carries a bounded slice of them.
- Everything in the repository is written in English, with one exception: the translations of the UI's words
  under `ui/src/locale/`, each language beside the English file it translates.

## Working style

- Test-driven: write the failing test, make it pass, commit small. Every behaviour arrives with its
  test.
- Feature branches; one squash-merged pull request per increment, described for an outside reader:
  what changed, why, how it was verified.
- Design notes, plans and scratch files do not belong in the repository.
- Commit messages and pull requests carry no ticket references, links to private systems, or
  tooling attribution trailers.
