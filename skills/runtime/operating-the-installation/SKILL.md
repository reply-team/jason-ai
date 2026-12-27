---
name: operating-the-installation
description: Use when a person asks about the Jason installation itself rather than about campaign work - whether the runtime is up, starting and stopping it, having it start at logon, which plugins and routes exist, which journal kinds a subscribing plugin is handed and where each stands, which accounts' events it reads and reading a span of one again, which agent hosts are registered, whether notifications reach the person and turning them off, whether a newer version has been released, opening Jason Desktop on what waits or unpairing a page, and installing Jason or taking it off again.
metadata:
  status: draft
---

# Operating the installation

This skill is about the installation, not about the work it performs. A person reaches it when they ask whether
Jason is up, why nothing is happening, what is installed, where work would go, or whether they are on the
current version. Campaign work itself is `managed-campaign-work`.

**Status: draft.** No agent host has read this text in the state it ships in. Its commands parse against this
build, because every skill's do. It covers what this build does and nothing else.

Two things are true throughout and are easy to forget. **Nothing is registered until somebody asks**: Jason
starts because you started it, or because somebody registered it to start at logon. And **no provider ships
configured**: a fresh installation performs no provider work at all until an operator has installed a plugin and
written a route.

When the person's question is about something of Jason's that confused them or let them down, such as a line of
`jason status` they could not read or a version that looked wrong, or your own check shows that it is, load
`feedback-on-jason` at that point, beside this skill, and end your answer as its "The offer" says: how it ends
turns on the person's own setting, which only that skill reads.

## Is it running

```
jason status --human
```

That checks whether this installation can start work, and its `runtime` check says whether a runtime is running:
its version, its process id and the data directory it is using, or that none answers and the command that starts
one. It exits 0 or 1 and never 3, so read `ready` in its body. A runtime that does not answer is one that is not
running, not one that is broken; start it. For what the runtime says about itself, how long it has been up, the
migrations applied and, once it has asked the release feed, whether a newer version exists, ask it with
`jason runtime status --human`, which exits 3 when nothing answers. If it answers but reports a data directory you did not expect,
something is running under a different `JASON_DATA_DIR` than the one you are typing against, and the two will
disagree about everything else you ask.

## Showing the person Jason Desktop

```
jason ui open
jason ui open --approval <id>
jason ui open --no-open
jason ui tokens
jason ui revoke <token-id>
```

`jason ui open` opens Jason Desktop on **Needs you**, what waits, and `--approval <id>` or `--question <id>` on one
item, by the desktop's own `jason-desktop:` link: it asks the runtime nothing, decides nothing and never opens a
browser. From a terminal, run it when the person asks to see what waits; `--no-open` prints the address instead. In
Jason Desktop's chat the person is already in the desktop; where the chat's mode only reads and proposes, it refuses
every `jason ui` verb. Where Jason was
installed by its install script or Jason Desktop's own package, on macOS, Windows or Linux, Jason Desktop is already
there, since it is the installation itself. Where it refuses with `desktop_not_installed`, no Jason Desktop that takes
its links is installed for this account (a command-line install still waiting to move into the desktop): say so, as the
refusal does. Where it refuses with `desktop_links_elsewhere`, on Linux, Jason Desktop is installed and the system would
hand its link to another program or a menu entry that is gone, or could not start its entry: say what the refusal says,
with what it names for the person to do.

When they ask what happened, what is queued or what waits for them, name **Needs you** in Jason Desktop, which
`jason ui open` opens, or `jason approval list` and `jason decision list` in a terminal, and
`jason workitem list --campaign <campaign-id>` for the queue. Where the conversation can draw Jason's cards, the Today
and Needs you cards answer those questions in the conversation itself, as `managed-campaign-work` and
`approvals-and-questions` say.

If no UI build is in place, `jason ui install` places this release's build as `ui/default`, which is also the repair
`jason status` prints; Jason Desktop runs it itself at its start. A build from source has no published UI, and the
command says so: then say that a build is made from `ui/` as its README says and unzipped into `ui/custom`, and do not
build anything yourself.

`jason ui tokens` lists the paired pages, Jason Desktop's window among them; `jason ui revoke <token-id>` unpairs one,
`--all` every one, the window's too, which then says it is not paired until the desktop pairs it again: at its next
start, once the runtime has restarted, or at Reload in its View menu. Revoke when the person says a page should no longer have access. `jason status`'s `ui_module` check says which build is served,
names `jason ui install` where none is or the default one is another release's, and never decides readiness.

`jason session open --approval <id>` (or `--question <id>`) opens a new terminal on the person's desktop running their
own agent host on that one item, so run it only when they ask for a session on it. Which host it starts is the named
preference `agent.interactive_host`, a person's own word like every preference:
`jason preference set agent.interactive_host --value-file host.json --actor human:<their-name>`, with `host.json`
holding `{"host":"codex"}`, and `unset` goes back to `claude_code`.
`--dry-run` prints what would start and starts nothing.
With no item, `jason session open` opens a new terminal at a folder with no first input: `--campaign <id>` for a
campaign's folder, `--project <id or slug>` for a project's, neither for the harness root; `--here` opens it at the
folder the command runs in; `--host <host>` names the host, or `--shell` opens a plain shell there. `--resume <id>`
continues the host's own conversation of that id instead of starting a new one, for `claude_code` and `codex` only; the
id is the one the host named, never one you make up. It too opens a window on the person's desktop, so run it only when they
ask for one.

## Starting and stopping it

```
jason runtime start
jason runtime stop
jason runtime restart
```

`jason runtime start` launches the runtime in the background and prints the instance it ended up talking to —
which may be one that was already running, because starting a second runtime on the same data directory is not
something it will do. `jason runtime stop` asks that instance to shut down and returns only once it is gone, so
when the command comes back the process is really finished rather than on its way out. `jason runtime restart`
is the two in order, so it is a stop as well: the next paragraph holds for it.

**Ask before any stop you run yourself.** Before you run `jason runtime stop` or `jason runtime restart`, whatever
brought you to it, ask the person in words, say what a stop does, and run it only on their yes. That holds when the
restart was their own request, and when the runtime looks idle: work can be claimed between the status you read and
the stop. What a stop does: new work stops being claimed, what is in flight gets up to ten seconds to finish, nothing
is cancelled, and a provider operation already under way may still act, ending at its own lease.

`jason runtime drain` has the runtime claim no new work while it keeps running, and `jason runtime resume` has it claim
again, the way back for a runtime whose dispatcher `jason runtime status` shows `draining` after an update or an install
ended part-way; ask before a drain as before a stop. `jason status` names a drain in its `dispatcher` check, a
required one, so `ready` is false while the runtime drains. Its repair is `jason runtime resume`; while an update stands
unfinished the drain is the update's, and the repair is `jason update apply`, never a resume in the middle of it. Where
an update may be under way and the check names no repair, ask the person rather than resume.

`jason runtime run` keeps the runtime in the **foreground** instead, and it is **not** the normal way to run
it — the normal way is `jason runtime start`. You would type `run` when something else owns the process: your
own service manager (systemd, launchd, a supervisor) that expects to hold a child of its own, or a second
runtime you want to watch in a terminal against a different data directory.

```
jason runtime run --detached --data-dir /srv/jason-data
```

That form — detached, on a named data directory — is what a logon registration runs.

## Having it start at logon

```
jason runtime autostart status
jason runtime autostart enable
jason runtime autostart disable
```

An install registers the start at logon by default: the machine set-up does it, once there is an installation to
start, and starts nothing now: the runtime runs from the next logon, from Jason Desktop, or from `jason runtime start`.
A person who does not want it turns it off for good with `disable`. `enable` registers
**the runtime itself** to start when this account logs on: a logon task on Windows, a
LaunchAgent on macOS, a `systemd --user` unit on Linux. `disable` takes that registration away, and `status`
says what is registered and whether the executable it names is still on disk. On macOS the registration also
carries the `PATH` of the terminal `enable` ran from, which the runtime started at logon then searches, and
`jason runtime autostart status` says it under `path`; an agent an earlier version registered carries none, and
launchd's default `/usr/bin:/bin:/usr/sbin:/sbin` holds no program a package manager installed.

**It is registration, not supervision.** Nothing watches the runtime afterwards: a runtime that stops stays
stopped until somebody starts it. There is no restart policy, and no second process whose job is to keep the
first one alive.

**The registration carries the data directory it was made under.** That is why it is a verb rather than a line
to copy — registering under a `JASON_DATA_DIR` you had exported, without saying so, would give you a runtime on
`~/.jason` at every logon and two runtimes disagreeing about which data is real. A second `enable` under a
different directory replaces the registration rather than adding one.

`enable` also starts the runtime now where none answers, on every system, and says how that went in one sentence on
stderr; `disable` stops nothing now. `disable` is recorded as the person's word, in `autostart/off.json` in the data
directory, so nothing turns the start at logon on again by default; `enable` takes it back, and `autostart status` says
`turned_off`. Tell the person what `disable` says: after a restart of the computer nothing of Jason runs until
`jason runtime start`, or until they open Jason Desktop. Stopping the runtime today is still `jason runtime stop`; where it is registered, the stop holds only
until the next logon.

**`status` is how you check it.** It reads back what the operating system holds for this account. Leave the
registration to `enable`, `disable` and `status`: do not run, change or delete it with the operating system's own
tools (`schtasks` or the Task Scheduler, `launchctl`, `systemctl`), not even to test it. Running it by hand starts a
runtime now, which is not what the person asked for. If they want the runtime running now as well, that is
`jason runtime start`: say so, or ask.

### On Windows: from an ordinary prompt, and what it costs

**Run `enable` and `disable` yourself.** On Windows they work from an ordinary prompt, which is the one you
have, on an administrator's account and on a standard one, so there is nothing to hand the person. `status`
works from there too.

At their next sign-in the runtime starts in their own session, with their own account's rights. It shows no
window on Windows 11 24H2 and later; on an older Windows a console window opens at sign-in and closes by itself.
Tell them the one cost when you set it up: the runtime **ends when they sign out**, like any program left open,
and the next sign-in starts it again. Work that was in flight is left the way a crash leaves it: what had not
started is handed out again by the next runtime, and a provider operation that may already have acted waits for a
person to decide rather than being repeated, as `docs/work-execution.md` says under "Stopping and restarting".

Each account has its own task, named for it, so several people on one machine never meet each other's. What
0.1.0 registered was one task called `Jason` for the whole machine; `enable` and `disable` take it away only where it
is the person's own 0.1.0 task, the one that runs the runtime, and never touch anybody else's, or a task of that name
that runs anything else.

Only when `jason status` says the runtime runs in session 0, or the person tells you 0.1.0 had autostart enabled,
is the runtime that 0.1.0's task started likely to be holding the data directory. If `enable` or `disable` answers
`ERROR: Access is denied.`, follow its message first, as below. After `enable` or `disable` once, `jason runtime stop`
once ends it; ask first, as "Starting and stopping it" says. Then `jason runtime start` starts the runtime this
version runs, or the person signs in again with autostart enabled.

**If `enable` or `disable` answers `ERROR: Access is denied.`**, read the rest of its message to the person. It
names the task and the likely case: that task was registered from an elevated prompt — by an earlier version of
Jason, for a task named `Jason`, or by this version, run from an elevated prompt — and only an elevated prompt can
take such a task away. An elevated prompt is something a person opens, and **you cannot open one**, so do not retry
and do not try to elevate. On an administrator's own account, give them `jason runtime autostart disable` to run
once from an elevated prompt, and ask what it said. On a standard account an elevated prompt runs as somebody else,
the administrator whose password is typed, and a `disable` there removes that administrator's tasks, not theirs:
tell them to ask an administrator to delete the task by the name the message gives, and never run `jason` under
another account. Run `jason runtime autostart enable` yourself afterwards only if it was `enable` that was refused;
after a refused `disable`, the removal was the whole job. If `jason uninstall` stopped there, the same removal comes
first, then `jason uninstall` again. If the message says instead that the machine refused to register a logon task
for this account, their machine does not let their account register one, and `jason runtime start` still starts
the runtime by hand.

## Notifications

When Jason starts waiting for a person — an approval parked at a claim, or a question a role raised — when a protective
action fails, when it finds a span of an account's events it will not read, when a provider block is open, when an
item is held at a daily limit of launches, when an email bounces, or when a role has judged a reply a person's own, it
tells them once, with a pointer: how many, and where to look. A pointer that says an account has
events Jason did not read sends you to `jason events sources`, as "The accounts whose events it reads" says. One that
says provider blocks hold work items sends you to `jason block list`, which shows each block, what it holds and where
the person clears it. One that says items wait on a daily limit gives the person's way out itself, "tell your agent:
ignore the limit"; read what is held (`jason launches list` for how many and the limits, then the waiting items whose
`last_error` is `launches_spent` for which) and lift it only on their word, as `managed-campaign-work`'s "Ignore the limit"
says. `jason launches list` says what the daily limits of launches are: each role's limit a day as the runtime reads it
now, from the default or the settings, the installation's day they count in, a lift that stands, and how many items
are held; `troubleshooting-jason` says how to read it. One that says emails bounced names no command and leaves them
to you: a bounce is a `provider_event_observed` line in the journal whose `new.kind` is `bounce`, one in each campaign
it reached, naming its campaign, and its contact where one is pinned; `jason journal list --kind provider_event_observed` lists those lines
beside the replies the provider detected and the invitations accepted, so keep the bounces and say in which campaigns
they were and, where a line names a contact, whose email it was. You may also read the period's `bounced` count with
`jason campaign activity`, and the people it counts with `jason campaign list-contacts --activity bounced`. One that says
replies came in names no command and leaves them to you as well: it counts each reply once, by the `reply_classified`
verdicts a run recorded — the line names an attempt — whose `new.nature` is `person` and which carry no `confined` mark,
however many campaigns judged it; a verdict a person recorded outside a run, an automatic answer, a bounce and an opt-out
are never counted. `jason journal list --kind reply_classified` lists every verdict, of every nature and by whoever
recorded it, so keep those and say who replied, where a line names a contact, and in which campaign. The toast,
the operating system's own notification, is on by default and needs nothing set up; `jason runtime status --human` says
on its `Notify:` line what each channel did last. `Notifications:Enabled` set to `false` in
`~/.jason/config/settings.json` turns all of it off, and `jason notification disable <channel> --actor human:<Name>`
turns off one channel alone, `toast` or a notification plugin's id, as `jason notification enable` turns it on again,
naming the person who asked: say a refusal as Jason says it, which names what is missing. `Notifications:Replies` set
to `false` in the same file turns replies alone off, with no verb, and leaves every channel as it is.
`docs/notifications.md` says when a burst is said, and what a pointer never carries.

Naming a notification plugin in `settings.json` sends a pointer to a third party's server. Do it only when the person
asks, with the topic they choose. On the public ntfy server a topic is readable by anyone who knows its name, so tell
them that before they pick one; the plugin's own README is the procedure.
`jason notification name <id> --binding '<json>' --actor human:<Name>` names it, with the binding the README gives and
nothing else of the file touched: it checks the binding first as a notification would and refuses one that would not
be tried, saying what is wrong, so say that refusal as Jason says it. In Windows PowerShell 5.1, which takes the
double quotes out of the JSON, the binding is given from a file instead, `--binding-file <path>`, or `-` for standard
input. A binding never holds a credential.

`jason notification test <channel> --actor human:<Name>` sends one channel, `toast` or a named plugin, a test now and
says what it did. It exits 0 whatever happened, so read `channel.outcome`: `delivered`, or `failed` with the code and
the detail, which is the thing to mend; `on` says whether the channel is turned on, and one that is off is tried all the
same. It counts toward nothing, and it is the person's own check: run it when they ask whether a channel reaches them,
never on your own, and never from inside a run, where it is refused.

When someone says nothing ever tells them anything, read `jason status`'s `notifications` check and say what it found
rather than guessing. What a channel did last, which the `Notify:` line says, is history where it is older than the
switches' present reading: a toast refused yesterday by a switch that is on now says nothing of today. Say what `jason
status`'s `notifications` check says now, and the old outcome, if at all, as what happened then. Its states mean:

- **`absent`, notifications off or no channel on** — say how to turn them on, and leave it to them.
- **`absent`, a toast switched off** — Windows answered, when the toast was last sent, that Jason's notifications were
  switched off in Settings → System → Notifications, or reads as off now; the check says which and when. That is the
  person's own switch; tell them where it is. Switched on again since, the check is `ok` and says the next one will tell.
- **`absent`, no desktop** — a machine with no session bus or no notification program shows no toast by design; a
  plugin still reaches them, if they want one.
- **`failed`, session 0** — the runtime has no desktop: a service or an SSH session runs there, and so does the runtime
  0.1.0's logon task started. For that one, the check names the acts that end it, in order; for its
  `jason runtime stop`, ask first, as "Starting and stopping it" says.
- **`failed`, a channel or a plugin** — the fact names the code or the reason; a plugin that was not attempted is a
  settings or grant problem the plugin's README explains.

Do not send a test notification through the operating system's own tools, and do not edit the registry: what Jason
shows, and what it leaves in the account, is the runtime's to write and `jason uninstall`'s to remove. Do not disturb
is invisible to Jason: a toast sent then goes to the notification center without a banner, and is recorded delivered.

## Where the person's files live

What the person tells Jason about their business in their own words is kept in plain files under one folder, the harness
root: `Jason` in the home directory, unless `Harness:Root` in `~/.jason/config/settings.json` names another folder as an
absolute path; `jason runtime status` says which root is in force. Move it only when the person asks: move the folder,
set `Harness:Root` to where it is now, and then link each project whose folder moved with it: `jason project link` run
inside that project's folder, or given the folder's absolute path with `--path`, finds the project by the marker there.
Nothing moves by itself, and a campaign created in a project not linked again is refused until it is. In the chat of
Jason Desktop you run `jason project link` with `--path` when the person asks for it, since the chat works in a folder
of its own; where the chat's mode only reads and proposes, you do not run it: say that this mode does not.

## The plugins it has loaded and where work goes

A plugin is a package of provider operations. A route says which plugin performs which operation for which
campaign. The two are separate: installing a plugin makes an operation *possible*, and only a route makes it
*happen* for a campaign.

```
jason plugin list --human
jason plugin reload --reason 'installed my plugin'
```

`jason plugin list` prints the active snapshot: every plugin with its digest, the capabilities it was granted,
and any problems that make it unavailable. A plugin reported `unavailable` is usually environmental — the
program it needs is not on the `PATH` this runtime started with, which is why a plugin that works from your
terminal can be unavailable to a runtime that started at logon. `jason status` names each unavailable plugin
with its problem codes in its optional `plugin_availability` check, which never makes the installation not
ready: work routed to such a plugin fails at the claim, and a notification plugin delivers nothing. A journal
kind granted to such a plugin waits at the line it reached, and every other plugin granted that kind waits with
it; no line is lost, and the check names who is waited for. The way out is to repair the plugin and reload, or to
take its kinds back with `jason plugin revoke <id> --subscription <kind>`. Beside it, the optional `plugin_grants` check names each plugin, an unavailable one included, that asks
for a capability and is granted nothing of it, by its id and the capability's key under `Plugins:Grants:<id>`, and
not for a variable that stands in for a setting holding a value; it never decides `ready` either, and `jason plugin list --human` says what the plugin asks for, the key and the
settings file.

On macOS a runtime started at logon is a LaunchAgent, and launchd's default search path is
`/usr/bin:/bin:/usr/sbin:/sbin`, which holds no program a package manager installed; the registration records the
`PATH` of the terminal it was made from, and `jason runtime autostart status` says which it carries. The repair is to
register again from a terminal whose `PATH` has the program, with `jason runtime autostart enable`, then
`jason runtime restart`, which is a stop and asked first.

`jason plugin reload` reads every package again and swaps the snapshot, or keeps the old one and says what is
wrong. It is all or nothing: a package problem rejects the whole reload, and the runtime carries on with the
plugins it already had.

A provider on a fresh installation is connected by four acts, in this order, and steps 3 to 5 of
`docs/golden-path.md` say each in full:

1. Install the package: `jason plugin install reply`, the release's own, placed and loaded and granted nothing yet.
2. Grant it what it asks for, under `Plugins:Grants:<id>` in the settings file (`~/.jason/config/settings.json`). On a
   running installation `jason plugin grant <id> --exec <program> --actor human:<Name>` (or `--http`, `--env`, `--api`,
   `--files`, `--subscription`) writes one grant there and puts it in force at once, and refuses one the manifest does
   not ask for.
3. Route its work, under `Routes` in the same file: the plugin, and the account its work goes through. On a running
   installation `jason route set --global --plugin <id> --binding '<account>' --actor human:<Name>` writes the same
   route there and puts it in force at once, as `docs/routing.md` says.
4. Reload: `jason plugin reload`, which reads the grant and the route together.

`jason plugin install --human` and `jason plugin list --human` name each capability a plugin asks for and is granted
nothing of, with the `jason plugin grant` command that grants it: that sentence is what to ask the person to allow. A
variable that stands in for a setting holding a value is not asked for, since the plugin reads the setting first.
`jason plugin list --human` also says which of a plugin's settings are set and which are missing, never a value:
`jason plugin set-config <id> <key> --actor human:<Name>` gives one its value, read from standard input and in force at
once, and a secret is the person's to type, in a terminal of their own, where the verb asks for it without showing it
(`customising-jason`). In a terminal whose input is not the console, Git Bash's own window (mintty) or `ssh` without
`-t`, the verb asks for nothing and seems to hang, so there the value is piped in or read from a file, as the verb's
`--help` says. The
program a package runs comes first, the Reply CLI section of `docs/golden-path.md`. Where `npm install -g` is refused
with `EACCES`, npm's global prefix is a directory this account does not own: install it under a prefix of the
account's own, `npm install -g --prefix ~/.local reply-cli`, and put `~/.local/bin` on the search path the runtime
sees.

`search`, `info`, `install`, `update`, `remove`, `list`, `reload`, `grant`, `revoke`, `set-config` and `unset-config`,
with `validate`, `new` and `submit` for an author, are the whole plugin vocabulary, and **there is no `jason plugin get`**.
One plugin by name is that listing read down to its row — `--human` for a person, or the default JSON for a session
that is going to pick the row out itself. `jason plugin search` and `jason plugin info <id>` read the plugin store's catalog, not this
installation: what the store lists, and whether an entry is ready or coming soon; `info --human` alone also says whether
it is placed here, with the version, and names `jason plugin update <id>` where the catalog lists a newer one. `jason plugin update [<id>]` brings the
packages placed here that this release publishes to the version it publishes, leaves one edited here as it is, and says
what became of each. `jason plugin remove <id>` takes a placed package off only once the runtime has reloaded without it:
a route that still names the plugin makes the runtime refuse, the package is put back and the answer names the route,
which `jason route unset` takes away first; its grants and configuration stay in the settings file. Both change this
installation, so they are the person's to ask for.

```
jason route list --human
jason route resolve --campaign cmp_01JB6K8TQ2W9V4MZ0C3Y7H5NRD --operation campaign.enroll --human
```

`route list` shows the global routes plus a campaign's. `route resolve` answers the only question that matters
before promising work: for *this* campaign and *this* operation, which plugin would perform it, or why nothing
would. A route can also be set per channel, for the operations that send on one (`message.send`, for instance):
`route list` shows those routes beside the operation's own, and `route resolve` answers for a channel when it is
given `--channel`, such as `--channel linkedin`. No provider ships configured, so nothing routed is the normal state of a fresh installation rather than a
fault — **writing a route is an operator's explicit act**. If the answer is that nothing is routed, say so
plainly instead of submitting work that will fail.

## The journal's kinds and the plugins that subscribe to them

The journal is the chronicle of everything the runtime wrote, and every line has a kind. `jason journal kinds` lists
them: each kind the runtime reserves for its own lines, as its document says it, with what it means, what it carries and whether a plugin may subscribe to it. Read it before
promising that a plugin can be handed some kind of line, and when a `jason journal list` line names a kind you do not
know.

```
jason journal kinds --human
jason subscription list --human
```

A plugin of `kind: subscriber` is handed, after the runtime wrote it, each line of the kinds its manifest declares
**and the person granted**. Declaring a kind is not being given it: the grant is `Plugins:Grants:<id>:Subscriptions` in
`~/.jason/config/settings.json` (`*` admits every declared kind and nothing more), and the order of the plugins in
one kind's chain is `Subscriptions:Order:<kind>`. Both are read at a start and at each `jason plugin reload`, so a
change is not in force until the person has reloaded. Writing them is the person's act, as writing a route is;
`docs/plugins.md` §16 and §17 say the rest, and `plugins/journal-forwarder` in the plugin marketplace is the smallest
complete subscriber.

A plugin may also ask to append lines to a file, and what it may write into is the person's to say, as well: the
directories are `Plugins:Grants:<id>:Files` in the same settings file, each an absolute path, read at a start and at
each `jason plugin reload`. A directory is refused when it is the home directory or a folder holding it, the top of a
drive, a share or the file system, the data directory or the harness root, or a folder inside or holding either of
those two; a folder inside the home directory is where a person grants, and it is allowed. A relative path, `~` and
`*` are refused too. Any refusal is `grant_path_refused` and rejects the whole reload, so the previous load stays;
at a start there is no previous load, so the runtime comes up with no plugin loaded until the setting is fixed and
`jason plugin reload` is run. `jason plugin list` says why: its `last_reload` has `activated` false and, in the
plugin's entry of `candidates`, a problem `grant_path_refused` at `grants.files[i]`; `--human` prints it under
"last reload rejected".
Give the plugin a directory of its own, never a folder another program runs from or reads its instructions from;
`docs/plugins.md` §9 says the rest, and `plugins/journal-forwarder` is the plugin that uses it.

`jason subscription list` answers where each subscribed kind stands: its chain, its cursor, its newest line and how many
of its lines are due, the chain in flight if any, and `waiting_on`, which names the members of the chain the current load
cannot run because they are `unavailable`. A kind waiting on a plugin is not failing: it stays at its line until a
reload makes that plugin available or takes it out of the chain, and it writes nothing meanwhile. With nothing
installed that subscribes, the list is empty and nothing is wrong. What went wrong inside a chain, and the rewind that
hands lines again, is `troubleshooting-jason`'s.

## The accounts whose events it reads

```
jason events sources --human
```

A plugin that reads its accounts' events — `jason plugin list` shows `events` beside its operations — has every account a
route binds read on the runtime's own cadence: that account is a **source**. `jason events sources` is their record:
whether a route binds the account now, its last read and how it ended, whether it is healthy — while it is, the inbound
read leaves the campaigns it serves to it — when it is read next, and, under `NOT READ`, the latest span its own reading
skipped. That column stays once a span asked for again has read it: the spans asked for again are listed below the
table with how each ended, so read them before you offer to read a span again. A source never shows its cursor, and you
do not need it.

A span not read is what an account was not read for longer than the thirty days a read reaches back: the runtime was off,
or no route bound the account. Jason says it once, in a notification and in the source's record. It is read only when
the person asks:

```
jason events backfill --source evs_01K7QN0000000000000000000A --from 2026-08-01T00:00:00Z --to 2026-09-01T00:00:00Z --reason 'read the weeks the runtime was off'
```

Ask first, and run it on the person's yes, with a reason in your own words (in the chat, the reason of rule 13). It
reads and sends nothing, and leaves the account's own reading where it stands. What it finds that a campaign was not
told, and that happened after the campaign went live, wakes that campaign's manager; what happened before is kept and
says nothing. A span reaches at most 366 days back and ends no later than now; eight may wait for one account. Each span
asked for is listed under its source in `jason events sources`, with how it ended.

`jason events signal` is for a program the person runs to receive a provider's webhooks: it has the account read at the
next scan, never within a minute of its last read, and carries nothing of what the webhook said. Do not run it yourself
to see sooner what an account holds.

## The agent hosts it can launch

```
jason profile list --human
```

AI role work runs on an agent host the operator installed, described by an **execution profile**: what program
starts it, what it may not do, and the command word it calls home with. `profile list` shows the profiles that
can launch work; disabled ones are left out unless you ask for them. Under the table it says which profile is the
default, the one role work runs on when nothing more specific names one (`default_execution_profile` in the JSON), and
says a default that names no profile as it stands.

This is what to read when role work is failing for reasons no model produced — `profile_not_found`,
`profile_disabled`, `profile_revision_refused` and `host_not_available` are all answered here rather than by asking for the work again.
Registering or editing a profile is an operator's act, and it names a program on this machine: do not invent one.
Naming the default (`jason profile set-default <name>`) or taking it away (`jason profile unset-default`) changes this
installation's settings for every role, and is the operator's act too: propose it, and run it only when they ask.

## Claude Code's plugin jason

Claude Code's plugin jason is a plugin of Claude Code's, not one of Jason's: `jason plugin list` never shows it. It
carries the server that draws Jason's cards in Claude Code's conversation and the buttons under them
(`docs/cards.md`). Its folder is `<data>/claude-code`, Jason's own, brought to this build's files at every deployment,
so an edit there is written over; a folder of that name that is not Jason's is never written into, and the deployment
refuses. It names this installation: the installed `jason` a new terminal runs, by its full path, and the data
directory. Registering it is the one write Jason makes into a host's configuration, through Claude Code's own program,
each line printed in full before it runs; Jason edits no file of Claude Code's. In a chat turn of Jason Desktop's or a
run Jason launched, nothing is registered or taken off, and the line says so.

- **Placed.** `jason skills install` places and registers it, only with the runtime pack into Claude Code's own root:
  never with `--roles-only`, `--root`, `--host` naming another host or `--pack` naming the business pack. Its lines are
  `claude plugin list --json`, "which reads what stands", then `claude plugin marketplace add <data>/claude-code --json`
  and `claude plugin install jason@jason-cards -s user --json`, then the list again, "which must then name this
  installation's folder"; `--dry-run` names them and runs none. "No deployment runs claude plugin uninstall." Typed, it
  is the person's word to register: it turns this installation's registration on again where it was turned off, and
  where it could not finish, the next update or set-up finishes it. `jason install` registers it by the same rules,
  only where the data directory holds an installation or the run is `--roles`, and its `claude_code_plugin` member
  says what became of it: `registered`, `already`, `taken_over`, `off`, `not_found`, `no_installation`, `not_named`,
  `stood_down` or `refused`. Where the `claude` program is not found, nothing is registered, the line says so, and the
  skills are deployed all the same. A `jason` run from no installed file registers nothing either, and the line says
  why. Claude Code holds one registration of it for this account: where another installation's stands, this one takes
  its place with the add and then `claude plugin update jason@jason-cards -s user --json`, taking nothing off first,
  and the line names whose it was.
- **Kept.** `jason skills update` and `jason update apply` keep it at the installed version where this installation's
  own record says a deployment placed it. Where no record of it is here, an update places it only for the account's
  own installation, whose data directory is `~/.jason`, where that update redeploys Jason's runtime skills in Claude
  Code's root together with this installation's role skills; an installation on another data directory gets it from `jason install` or a typed `jason skills
  install`, never from an update. One that Claude Code no longer lists, or lists turned off, since this installation
  registered it stays off at every update and set-up, until Claude Code lists it turned on again or `jason skills
  install` registers it.
- **Taken off.** `jason uninstall` takes it off where its registration names this installation: it asks Claude Code's
  own program what it lists, whatever Jason's record says, takes the registration off only where it reads from this
  installation's folder and the marketplace only where it names that folder, then removes the folder. A registration
  that reads from another folder may be another installation's, and is kept. `jason update rollback` to a version that
  has no cards takes it off first. By hand, the two lines are `claude plugin uninstall jason@jason-cards -s user`, then
  `claude plugin marketplace remove jason-cards`.

`jason status` names its state in the optional check `claude_code_plugin`, read from Jason's own record with no program
started, and it never decides readiness:

- `ok` where it is registered for this installation at this build's version;
- `absent` where no deployment placed it, where Claude Code no longer lists it or lists it turned off, where Claude
  Code's program was not found before any registration, or where Claude Code holds no registration this installation
  made;
- `failed` where Claude Code refused the last registration, or a deployment after one; where the last registration
  is unconfirmed, every line answered and the list not showing it, so whether it stands is not known; where the
  program was not found and an earlier registration was not brought to this build; or where it names another
  executable, another data directory or another version;
- `unknown` where the record cannot be read.

Every state but `ok` and a never placed one names the repair `jason skills install`. Like any deployment, run it on the
person's word.

## Keeping it current

```
jason update check
jason update status --human
jason update apply
jason update rollback
```

`jason update check` asks the release feed whether a newer version exists and prints the answer. It downloads
and installs **nothing**, and it asks the feed rather than the runtime, so it answers on a machine whose runtime
will not start.

`jason update apply` performs the update: it downloads the release for this platform, proves its digest, stops the
runtime, replaces the executable and starts it again. `jason update rollback` puts back the version the update
replaced. `jason update status` says where an in-flight update stands, or what the last completed one recorded; it
needs no runtime either. From 0.20.0, Jason's own installation on 0.18.x or earlier updates through 0.19.0:
`jason update apply --version 0.19.0`, then `jason update apply`. Its own `jason update check` names 0.19.0 as
`install_first` and its apply as `upgrade_command`, and a plain `jason update apply` refuses with
`update_not_directly_applicable`, naming 0.19.0. A package manager's upgrade goes straight to the newest release.

Where `jason` is the one Jason Desktop carries, as it is on macOS, Windows and Linux once the install script ran,
`jason update apply` replaces no file itself. On macOS and Windows it hands the update to the application's own updater, with no window,
waits for it, and the new version's `jason` finishes it: the plugin packages, the runtime's start, the skills, the terminal command and the UI. It still ends with one JSON
document and its exit code. Jason Desktop's first start of each version runs `jason install` and
`jason update apply --finish` itself, so a version installed from the desktop's own menu catches up the same way. A
refusal with `update_in_progress` or `install_in_progress` means later, not a failure: another update, or
`jason install`, holds this installation's update lock; let it end, then run the command again, and
`jason update status` says where an update stands. `update_desktop_not_installed` means Jason Desktop's installer had not
installed the version ten minutes later; where nothing was installed, its message names the likely cause, a Jason
Desktop that is running, one of another data directory included: say that to the person, who quits it, and run the
command again only on their word. On Linux an AppImage's `jason` hands the update over the same way, and is refused with
`update_carried_by_desktop` from a terminal with no display, an ssh session say. The deb's `jason` refuses with
`update_managed_by_package_manager`, since the system updates the package from Jason's apt repository: Software Updater
offers a new version and installs it when the person says so, Ubuntu's automatic updates leave it alone, and
`sudo apt update && sudo apt upgrade`, typed by the person between `jason runtime stop` and `jason runtime start` as the
message prints, installs it; after either, opening Jason Desktop sets the installation up for it, its start running
`jason install` and `jason update apply --finish`, and `jason status`'s `update` check says so until it has. Where the
runtime still runs the earlier version, that start offers Restart Jason and Its Runtime to Finish the Update in its menu
and restarts nothing by itself, since a restart ends a running turn: tell the person, who chooses when, or run
`jason runtime restart` only on their word. It is so on a Mac after a new Jason was dragged over the old one. Until that
restart run none of `jason plugin install`, `jason plugin update` and `jason update apply --finish`: each places packages
the earlier runtime may refuse.

**A command-line install moving into Jason Desktop.** On macOS, Windows and Linux, `jason update apply` typed into a
command-line install of an earlier version updates it and then moves it into Jason Desktop: it installs the application,
or takes one of 0.49.0 or later that is already there, and has that application's `jason install` retire the
command-line install, so the terminal's `jason` becomes the one the application carries. Its answer is the update's
success whatever the move meets, with the move's own state beside it in `move.state`: `done`, `pending`, `failed`, or
`not_applicable` on a system that is none of the three, where there is no move. On Linux the deb's install asks for an
administrator's password once, and the move waits, saying why, where none is given. Every step leaves a working installation: until the move retires it,
the command-line install answers as `jason`, its runtime with it. `jason status` says where the move stands in its
optional `move` check. Where the check names a command, that command carries the move on, and it is the person's to ask
for, like any update; where it names none, the move waits on something no command typed here changes, so say what it
waits for. On Windows the move first verifies this `jason`'s own signature: where that does not verify, nothing is
fetched or changed, and the way on is installing Jason Desktop from the release page, whose first start takes the
command-line install in. Once the install is moved, `jason update rollback` refuses with `update_carried_by_desktop` and
points to "Going back from 0.49" in `docs/release-and-update.md`: tell the person so, and do not look for another way back.

After an update, `jason status` says whether the role skills still belong to this build: role skills a default
install took at another release's tag fail its `role_skills` check, which names both tags, and its repair is the
line it prints. From 0.12.0 on, `jason update apply` redeploys the skills this installation recorded as its last
step, once the update is complete; if that step's line says it could not, the update still stands and the fix is
the line it names. An update applied by a build before 0.12.0 has no such step, so it needs one
`jason skills update` after it. After the skills it places the release's UI, and an update applied by a build older
than that step places none, so `jason ui install` follows it; `jason status` names it until it has.

A skill file the person edited, or a file they put in a skill, is theirs: the skills verbs, `jason skills update`
and the install it repeats, keep it, write everything else around it, name each file they kept and succeed. The
skill holding it is then a blend of two hands, the person's and the release's, which the person reconciles. Only
`--force` overwrites it, and it is the person's to type, never yours to add.
A whole skill folder under a name Jason ships, one no record of Jason's names, is taken for the person's: every
deployment leaves it as it is, writes and records nothing of it, and names it in its answer, and `jason status` names
it — no flag reaches it. Pass that sentence on in its sense: Jason's skill of that name is not installed there, and an
agent asked to use it reads their folder. The release's skill takes its place only when the person moves or removes
their folder, then runs the command the sentence names — `jason skills update` for an agent host's folder,
`jason skills install --roles-only` for the roles home. Never move it yourself.

**Installed by a package manager.** Where Homebrew or winget installed Jason, `jason update check` names the
manager's own upgrade, and `jason update apply` refuses the installation. The manager's upgrade is typed as three
lines, the runtime stopped first and started after, and only when the person asked for it, as for
`jason update apply`:

```sh
jason runtime stop
winget upgrade Reply.Jason
jason runtime start
```

with `brew upgrade jason` in the middle under Homebrew. If you run the stop, ask first, as "Starting and stopping it"
says; if the person types the lines, tell them what it does all the same. What a stop does: new work stops being
claimed, what is in flight gets up to ten seconds to finish, nothing is cancelled, and a provider operation already
under way may still act, ending at its own lease. On Windows winget cannot replace the executable while the
runtime runs: it answers Access is denied and keeps the old version. Under Homebrew the upgrade removes the
previous version's keg by default (unless
`HOMEBREW_NO_INSTALL_CLEANUP` is set), and a running runtime starts every plugin host from its own executable's
path, which is then gone: work after the upgrade fails until the runtime restarts, which `jason status`'s
`runtime_version` names.

**How to behave about a version you noticed.** When `jason runtime status` reports that a newer version exists,
you may mention it conversationally — one sentence, **at most once** per session — and then get on with what was
asked. **Never interrupt** the task the person actually came with in order to talk about a version.

And **never run `jason update apply` unless the person asked for it**. It replaces the executable that is
running and stops the runtime to do it, so work in flight is drained and everything pointing at Jason is briefly
pointing at a file being swapped. Noticing an update is yours; deciding to take it is theirs.

An update that stopped part-way is the exception, because the person already asked for it: `jason status` names the
update and the step it stopped at, and its repair is `jason update apply`, which finishes it and starts the runtime
itself. Before its swap nothing has been replaced, the optional `update` check says so, and `jason runtime start` starts
the installed build; from the swap on the `runtime` check fails, and `jason runtime start` refuses with
`update_in_progress` and starts nothing, as does the start a sign-in makes: only the update's own starts run then, the
apply's and the rollback's. `jason update rollback` is the other way on, and that choice is the person's.

`jason update apply` replaces each plugin package installed as an earlier release's with the new release's, and leaves
every other package under `~/.jason/plugins/` as it is; its `plugins:` lines say which. A package it could not replace,
or one a package manager's upgrade left, since that upgrade runs no apply, makes `jason status`'s optional
`plugin_package` check fail: the package installed is an earlier release's. Its fact names the installed version, the
version this release published, and the command that places it, `jason plugin install <id> --replace`, which swaps the
old package for the release's and asks the runtime to load it; replacing a package is a change to the installation, so
ask first. `jason update check` says it before the update: its `plugin_updates` names each package installed here that
the newer release publishes a later version of, exactly the ones the apply replaces, with both versions, and is `[]`
when nothing installed here that the record holds is behind. It never names a package the list does not know: built or
edited on that machine, or a version before its package's list begins, which for the Reply package is 0.3.2 and
for every other is 1.0.0; whether that one is behind is `jason status`'s to say, by its version.

## Installing it in the first place

Installing Jason is `docs/INSTALL.md` (<https://raw.githubusercontent.com/reply-team/jason-ai/main/docs/INSTALL.md>),
followed in order, its §4 included: that section teaches the installation its role skills, which the install script
has already done as its last step unless it said it could not, and without them every role it launches runs
untaught. On macOS, Windows and Linux, Jason is one installation: the Jason Desktop application, which carries `jason`, the
command line your terminal and your agents use. It is installed once, updated once and removed once, and a person
installs it with the two lines below; on Linux they install the deb where there is apt, asking for an administrator's
password once, and the AppImage elsewhere. If
they ask you to install it, follow that page yourself, by its section for an agent: a package where the page names one
for this platform and its package manager is already there, otherwise the install script, on macOS, Windows and Linux
alike; on Linux, where your harness refuses the script, the deb or the AppImage by hand as that section says. Never pipe a
download into a shell, and
ask them before every act it marks "Ask first". The two lines are the person's: where neither route is open to
you, hand them the lines to type.

```sh
curl -fsSL https://get.jasonharness.ai/releases/latest/download/install.sh | sh
```

```powershell
irm https://get.jasonharness.ai/releases/latest/download/install.ps1 | iex
```

Each script works out the platform and verifies the download's SHA-256 before it places anything. On macOS and
Windows it installs Jason Desktop, its signature checked too, opens nothing, and has the `jason` the application
carries put `jason` in the terminal, give Claude Code and Codex Jason's skills where each is found, register Claude
Code's plugin jason where Claude Code is found, retire an older command-line install and deploy the role skills; it ends non-zero, saying which act failed, when `jason` is not in the terminal,
and its last line is the full path of `jason`, which a shell already open, yours included, calls it by. On Linux it
does the same with the deb, where there is apt, or the AppImage: the deb asks for an administrator's password once, by
`sudo` in a terminal and otherwise by the desktop's own dialog, and the line refuses where you run it confined to its
sandbox, which cannot install software, saying to run it in the person's own terminal or outside its sandbox; nothing else needs
administrator rights. A person who installs Jason Desktop on macOS or Windows by hand, from its
disk image or its installer, gets the same: the application's first start of each version runs the `jason install` it
carries, which puts `jason` in the terminal, gives Claude Code and Codex Jason's skills and, once the data directory
holds an installation, registers Claude Code's plugin jason, and its Command Line item says what that placed; so does the deb or the AppImage on Linux. Any other agent host gets Jason's skills with
`jason skills install --host <host>`, an act the install page marks "Ask first" unless it is the host of the agent the install prompt's
three lines were given to.

Both lines install the latest release. If either answers 404, the release could not be reached: say that, as it
stands, and that there is nothing to build instead. Do not paste a line again in the hope of a different answer.

When `jason status` says `ready` after an install you made, tell the person where Jason keeps their files and what you ran, in the
lines the install guide's section for agents gives, then start the `quick-start` skill at once; do not ask what comes
next. A host that does not see a skill installed a minute ago reads its file at `<root>/quick-start/SKILL.md`, where
`<root>` is the one on the `Target:` line of `jason skills install` that names the `jason-runtime-skills` pack and the
host. The wiring check, `docs/golden-path.md`, is a synthetic walk to meet the system, which connects their provider
and proves it with their own address, and is not the real work; `quick-start` ends by saying it exists, and you take it
only when the person says so. A person who skips it has no provider connected: when the work first needs one, the Reply
CLI section and steps 3 to 5 of `docs/golden-path.md` connect it, without the walk's enrolment. What the person tells
you about their first campaign becomes the campaign's context when the campaign is created (`managed-campaign-work`),
and the work is planned with the `campaign-planning` skill and worked by Jason's roles.

The provider's own web app is no step of any Jason flow. A person opens it by a link for four things only —
connecting a LinkedIn account, connecting a mailbox by single sign-on, signing in, and creating the first API key —
and each is theirs to do: say what it is for, and wait until they say it is done. Never send them there for the work
itself.

## Moving the installation to another machine

Install Jason on the new machine first, the same version or a newer one. Then, on the old machine:

```sh
jason runtime stop
jason export
```

and on the new one, with the archive copied across:

```sh
jason import jason-export-20261109T100005Z.zip
jason skills install
jason runtime autostart enable
jason status
```

`jason export --stop` and `jason import --stop` stop a running runtime themselves; without the flag both refuse
while it runs and name `jason runtime stop`. **Ask first** before you run `jason runtime stop`, `jason export --stop`,
`jason import --stop` or `jason import --replace`: say in words what is stopped, and for `--replace`
that the installation already here is moved aside into `<data>/replaced-<stamp>/` and `<root>.replaced-<stamp>`,
and run it only on the person's yes, as "Starting and stopping it" says. The export starts the runtime again when it
was running; the import ends with it running, because it asks it to record each project folder where it now
stands, unless the runtime does not start: then the import exits 1 with the files in place, and names
`jason runtime start` and then `jason project link` for each project folder. When the runtime started but refused a
project folder, the import also exits 1, with everything placed and the whole answer printed: read `link_refused` for
each project, folder, code and message, run the `jason project link` line from `next` once the cause is removed, and
do not call the import done before then. Of the three
lines the import leaves to the person, `jason runtime autostart enable` is only for when they want it started at
logon and the old machine did not do so; when it did, the import has already registered it, or said that this
machine cannot.

**What travels:** the database, the settings file, the plugins, the role skills with their record, a custom UI,
the logs, and the harness root's tree — the person's memory files and every project's and campaign's folder.
Whether the runtime started at logon travels as a fact, and the import registers it again. **What does not:**
backups, the work directories, staged skills, the shipped UI, the copies an update keeps, anything an earlier
import moved aside, the skills deployed into agent hosts, and anything outside the data directory and the
harness root. The archive carries the settings file with everything in it, a token under `Plugins:Config`
included: tell the person to keep the archive as they keep that file.

The import refuses before it writes anything when the archive is damaged, names a path outside where it
places files, a newer Jason wrote it, or an installation is already here — a database, or a harness root with
a folder marker in it, which a Jason that has already run on the new machine has. `--replace` then moves what is
there aside, into `<data>/replaced-<stamp>/` and `<root>.replaced-<stamp>`, and deletes nothing: those are the
person's to remove once they are content. In the settings file every path under the old machine's home
directory, data directory or harness root is rewritten to the same place on this one, and each rewrite is said;
a path elsewhere that is not on this machine is said and left as written, for the person to correct.

## Taking it off again

```sh
jason uninstall --human --dry-run
jason uninstall
```

Show the dry run first: it prints exactly what would go and changes nothing.

On macOS and Windows this is the one uninstall: it takes Jason Desktop off with everything it placed — the terminal
command, the skills it recorded in agent hosts' folders, Open Jason at Login — and an older command-line install, and deletes the
application last. It is also reached from Installed apps on Windows and from Uninstall Jason… in the Jason menu on
macOS. On Linux it is the one uninstall too, reached from Uninstall Jason… in the Jason menu as well: for the deb it asks
for an administrator's password first, to take the package off, and removes nothing of theirs when that is refused. Run
from a terminal while Jason Desktop is open, it refuses with `desktop_running` before anything is removed:
say so, and ask the person to quit Jason, rather than closing it yourself. On macOS, while Jason Desktop's updater
installs an update, it refuses with `update_in_progress` before anything is removed: say so, and run it again once the
update has ended. The harness root is never touched.

**Skills go only by receipt.** Every root a deployment wrote into carries a record listing each path written
there, and the verb removes those skills and nothing else. **A skill somebody copied into a harness by hand has
no receipt, so it is removed by nobody, including this** — say so while you are there, rather than leaving
them to find it months later. A recorded file whose bytes they have changed since is reported and kept unless
`--force` says otherwise. The rest — the logon registration, the PATH entry where the installer wrote it, the
executable and what it unpacked, and on Windows what every other build of Jason unpacked — goes by rule, and the
dry run names each. On macOS and Linux the other builds' directories stay, counted in one line, for the person to
remove once nothing runs from them.

**The data directory is kept** unless `--purge-data` says so, and the verb names it in one line; with it, what
Jason keeps there goes and anything else in it stays. In the machine shape `--yes` has to be given in advance,
because there is nobody there to be asked. It exits 0 when everything it set out to remove is gone, and 1 when
it did not get there — it refused (a runtime that would not stop, a purge nobody confirmed), something it set
out to remove is still there, or it stopped part-way — and every step that did happen is listed either way.
`docs/INSTALL.md` §7 is the fuller account.

## What this skill does not cover

Campaign work, the roles that perform background AI work, reading the code a failed work item carries, and
anything only a person may decide. Those are `managed-campaign-work`, the role skills, `troubleshooting-jason`
and `approvals-and-questions`. What a person thinks of Jason itself, sent to the team that makes it, is
`feedback-on-jason`'s.
