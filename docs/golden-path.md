# The wiring check

This page checks the wiring — the runtime, the plugin, its grant and its route, one contact and one enrolment —
and reads it back. It is not the real work, which begins with a campaign planned with the business skills,
[`campaign-planning`](../skills/business/campaign-planning/SKILL.md) first, and worked by
[Jason's roles](../skills/runtime/roles). Every `jason` command below is a command the end-to-end tests execute,
and the three guarantees at the end are the three tests that prove them.

It is an explicitly synthetic familiarisation run, and you may skip it: the quick start mentions it in its last
line and it is taken only when you say so. It meets the system and proves its wiring with your own address as the
only contact. What it makes at your provider is real, and small: one draft campaign in your account, which nobody
starts and which holds nobody but you. Skipped or finished, the real work begins the same way: with you telling
your agent about your first campaign in your own words — typed, a link, a file or a voice note, or an example to
start from. Skipping it connects no provider: that waits until the work first needs one, and this page's Reply CLI
section and steps 3 to 5 are how it is connected then.

The provider here is [Reply](https://reply.io) through [`plugins/reply/`](../plugins/reply/README.md), because
that is the plugin this repository ships. Nothing in the runtime knows about it: a different provider is a
different package and a different route, and the steps are the same.

Reply's own web app is no step of this page, or of any Jason flow. You open it by a link for four things only:
connecting a LinkedIn account, connecting a mailbox by single sign-on, signing in, and creating your first API key.
Jason never sends you there for the work itself.

## What you need

- **The `jason` executable**, installed from a release as [`docs/INSTALL.md`](INSTALL.md) §2 describes, and on
  your `PATH`. Everything below then reads as written.
- **The Reply CLI**, installed and signed in, if you are following this against a real account. It owns the
  credential; Jason never sees one. *(The tests run against a stand-in that answers like it, so nothing in CI
  touches a real account.)*

### If an agent runs it

Read this whole page first, word for word, and follow it in order. It assumes no repository and no particular
folder: start in any folder of yours, and nothing in this run writes there — the package step 3 places goes into
Jason's data directory, and the one file step 6 makes goes in the system's temporary directory.

Before anything, ask the person one question in plain words: what you will install and from where — the Reply
plugin from the release of Jason they run, the Reply CLI from npm's registry, and Node if it is missing; what this
run writes — the package into Jason's data directory, the grant and the route into its `settings.json`, and one
draft campaign in their account at the provider; which acts are theirs to do; and which need their yes. Then do the
rest yourself, in order.

An act this page marks **Ask first.** needs the person's word, as on [the install page](INSTALL.md): ask, and do
it only on their yes; with nobody to ask, leave it undone and say so. An act marked **Yours to do.** is the
person's own and never yours: say what it is, and wait until they say it is done. Signing in to the Reply CLI is
theirs because the key must not pass through this conversation — never ask for it, and never read the CLI's
profile store.

- The contact is the person's own address, which they type.
- The provider's campaign is the one step 6 makes on their yes, never one that was there before.
- `campaign.get` must answer `draft` before anything is written to it. Any other status stops the run, and you say
  why.
- `enrollment.list` must answer a `total` of 0 before the enrolment. Any other count, null included, stops the
  run.
- The enrolment refuses a collision (`collision: refuse`), and `total` is 1 after it.
- A provider's campaign nobody started sends nothing, and this run never starts one: never run
  `campaign.activate`.
- A refusal by your harness, by npm or by the provider is reported once, as it stands, and never worked around,
  as [the install page](INSTALL.md) says.
- When you stop, name the next step. At the end, give the person the way back in two lines: the stop, and the
  pause after it.

### The Reply CLI

It is a Node program, installed with npm, and it needs Node 20 or newer:

```
npm install -g reply-cli
```

**Ask first.** Where Node is missing, or older than 20, install it first: it is a system package, so it is the
person's to allow.

Where `npm install -g` is refused with `EACCES`, npm's global prefix is a directory this account does not own: install
it under a prefix of the account's own, `npm install -g --prefix ~/.local reply-cli`, and put `~/.local/bin` on the
search path the runtime sees, which is not always the one your shell sees
([the plugin's prerequisites](../plugins/reply/README.md#what-you-need), "A runtime that can find it").

**Yours to do.** Sign in, in your own terminal, as the person whose account it is. It may open your browser:

```
reply auth login
```

In Windows PowerShell, type `reply.cmd auth login`: its default execution policy refuses the `reply.ps1` that npm
installs beside the command.

## 1. Start the runtime

```
jason runtime start
jason runtime status
```

The runtime is a local background process that owns the database, the schedule and the dispatcher. `status`
answers with the instance it started and the endpoint it published.

## 2. See that it knows no provider

```
jason plugin list
jason route list
```

Both are empty on a fresh installation, and that is deliberate: **a standalone install never implies a provider.**
Until you install a package and write a route, provider work fails with `no_route` rather than going somewhere
you did not choose.

## 3. Install the package

```
jason plugin install reply
```

Every release of Jason from 0.11.0 on publishes the Reply plugin's directory as `jason-plugin-reply.zip`, its files
at the archive's root, lists it in that release's `checksums.txt`, and names it in its `manifest.json` with the
content digest of the tree it unpacks to. The verb takes the package of the release you run — the version
`jason --version` prints — from that release's own directory, holds it to its line in `checksums.txt` and, unpacked,
to that digest, and only then moves it in whole as `~/.jason/plugins/reply`. A package that does not match places
nothing: the verb exits 1, says why, and you stop and say so too. A different package already in
`~/.jason/plugins/reply` — one edited or built on this machine, or another version — is kept, and the verb says so;
`--replace` swaps it for the release's.

The runtime from step 1 is then asked to reload, so the package is loaded at once, granted nothing yet: what it may
run and which work it takes are steps 4 and 5. Without a runtime the package is placed all the same, and the runtime
loads it at its next start; the verb never starts one. A runtime that answers and refuses the reload leaves the package
placed, and the verb exits 1 with `load: rejected` in its body and the runtime's refusal under `error`. After a reload
that answered, the body also says what the runtime made of the package — its `status`, its `problems` with their
messages, its `capabilities` as the reload answered them, requested and granted, and `settings_file`, the file step 4
edits — and under `--human` the verb prints each problem with its message and, while the package is granted nothing it
asks for, the sentence that names the `jason plugin grant` command that grants it, in force at once.

So the package is the one released with your runtime, file for file: it has the content digest of the release's own
tree, and `jason status` says so in its `plugin_package` check, which fails when the package installed is an earlier
release's. `jason update apply` keeps it so: it replaces an earlier release's package with the new release's, and
leaves one edited or built on this machine as it is. Where the release cannot be reached, the tree
`jason skills install` fetched when the installation was taught — this repository at the tag of the release you run,
kept in Jason's data directory — holds the same package, and copying it into a `~/.jason/plugins/reply` that is not
there yet, then `jason plugin reload`, is the same install;
`<version>` is what `jason --version` prints, up to any `+`:

```
cp -r ~/.jason/skills/staged/v<version>/plugins/reply ~/.jason/plugins/reply
```

## 4. Grant it what it asks for, and write the route

The package declares that it needs one program — the vendor's CLI — and a route says which of your accounts its
work goes through. Both live in `~/.jason/config/settings.json`:

```json
{
  "Plugins": {
    "Grants": {
      "reply": { "Exec": ["reply"] }
    }
  },
  "Routes": {
    "Default": {
      "Plugin": "reply",
      "Binding": { "profile": "default" }
    }
  }
}
```

`Grants` is the answer to what the manifest asked for: declaration is not permission. `Binding` names the account
by the CLI profile that holds its credential — never a credential itself.

**A global route is written here by an installer**, because it has to be able to write one before a runtime has
ever run. On a running installation, `jason route set --global` writes the same section and puts it in force at
once ([routing.md](routing.md), §3). A campaign override, when you want one, is written with the CLI:

```
jason route set --campaign cmp_01JB6K8TQ2W9V4MZ0C3Y7H5NRD --plugin reply --binding '{"profile":"default"}' --actor human:ada
```

## 5. Activate both with one explicit act

```
jason plugin reload --reason "installed the reply plugin"
jason plugin list
jason route resolve --campaign cmp_01JB6K8TQ2W9V4MZ0C3Y7H5NRD --operation campaign.enroll
```

The reload reads every package, recomputes each content digest, freezes the routes against them, and swaps both
snapshots together — or refuses the lot and keeps what was working. `plugin list` shows the package as `valid`
with its digest and what it was granted; `route resolve` says which plugin would perform one operation for one
campaign, and why it could not. After a reload, `jason status` also names a plugin that is installed but
unavailable, with its problem codes, in its `plugin_availability` check. Beside it, `plugin_grants` names a plugin
that asks for a capability and is granted nothing of it, by its id and the capability's key; a variable standing in
for a setting that holds a value is not asked for.

## 6. Create the work

The one person in this run is you, by your own address. First the file, on its own: `contacts.json`, in the
system's temporary directory, holds your address and nothing else. An agent writes it with its own file tool, not
from a shell line:

```json
[{"channels":[{"channel":"email","value":"<your address>"}]}]
```

Then the commands, one at a time: Jason's campaign, the person, from the file where you wrote it, and the start of
Jason's campaign:

```
jason campaign create --name "Wiring check" --idempotency-key wiring-check
jason campaign add-contacts cmp_01JB6K8TQ2W9V4MZ0C3Y7H5NRD --file <temporary directory>/contacts.json --match-by email
jason campaign start cmp_01JB6K8TQ2W9V4MZ0C3Y7H5NRD
```

`jason campaign start` starts Jason's own campaign, so the work below can run; nothing at the provider is started.

**Ask first.** The next command makes the provider's campaign, the first thing this installation writes to your
account at the provider. Its contract asks no question, because a draft that holds nobody reaches nobody; this page
asks, because it is the first write.

```
jason workitem create cmp_01JB6K8TQ2W9V4MZ0C3Y7H5NRD --kind provider_op --operation campaign.create --input '{"name":"Jason wiring check"}' --idempotency-key wiring-check-campaign
jason workitem get wi_01JB6K8TQ2W9V4MZ0C3Y7H5NRD
jason campaign get cmp_01JB6K8TQ2W9V4MZ0C3Y7H5NRD
```

This `campaign.create` is the provider operation: it makes the provider's campaign for Jason's campaign Wiring
check — at Reply, a sequence — and links the two. It is not `jason campaign create` above, which made Jason's own
campaign: an operation and a verb can share their words ([two namespaces](contracts/README.md)). Read the item
until its `status` is `succeeded`. Its `result` holds one item, which says what was made: `state` is `draft`,
`enrolled` is 0 and `steps_added` is 1; its `campaign_external_id` is the provider's identifier for it, which
Jason's campaign now carries as its pin — `jason campaign get` lists it under `external_ids`. Every command below
works by that pin and names no provider identifier. A provider's campaign of that name already there, from a wiring
check run before on this account, fails `campaign_name_taken`, and nothing is made: ask the person for another name,
and create it with a key of its own.

Then two reads of the provider's campaign, before anything is written to it:

```
jason workitem create cmp_01JB6K8TQ2W9V4MZ0C3Y7H5NRD --kind provider_op --operation campaign.get --input '{}' --idempotency-key wiring-check-read
jason workitem create cmp_01JB6K8TQ2W9V4MZ0C3Y7H5NRD --kind provider_op --operation enrollment.list --input '{"limit":10,"offset":0}' --idempotency-key wiring-check-people
jason workitem get wi_01JB6K8TQ2W9V4MZ0C3Y7H5NRD
```

Both reads run without a question: reading changes nothing at the provider. The first must say the provider's
campaign is a `draft`; the second must say its `total` is 0. Anything else stops the run here: a provider's
campaign that has started, or that already holds somebody, is not one this run enrols into.

Then the enrolment, which refuses rather than decides if you already take part:

```
jason workitem create cmp_01JB6K8TQ2W9V4MZ0C3Y7H5NRD --kind provider_op --operation campaign.enroll --contact cnt_01JB6K8TQ2W9V4MZ0C3Y7H5NRD --input '{"channel":"email","collision":"refuse","start":{"position":"first_step"},"first_touch":"authored_delay"}' --idempotency-key wiring-check-enrol
```

A provider's campaign nobody started sends nothing, and this run never starts one.

Each create carries a key you chose. If an answer never comes back, send the same command with the same key: it
answers with what the first one made rather than making it twice.

The arguments under `--input` are measured against the operation's own published document
([`docs/contracts/operations/`](contracts/operations)) when the item is created, so a mistake is caught here
rather than at the provider.

They are single-quoted JSON. Windows PowerShell 5.1 strips the quotes inside them, and the CLI then refuses the
line with exit 2 before anything is made. There, write the arguments into a file as `{"context":{"input":…}}`,
with your own file tool if you are an agent, and pass it with `--file` in place of `--input`.

## 7. Answer the question it raises

`campaign.enroll` reaches a real person at a provider, and its contract says somebody must confirm it. The
dispatcher therefore **parks** the work instead of performing it: the item's status becomes `awaiting_approval`,
no attempt is made, and nothing is sent.

**Ask first.** The decision is the person's: show them what `approval get` says, and approve only on their yes, in
their name.

```
jason approval list
jason approval get apr_01JB6K8TQ2W9V4MZ0C3Y7H5NRD
jason approval approve apr_01JB6K8TQ2W9V4MZ0C3Y7H5NRD --actor human:ada --reason "checked the list"
```

`approval get` is what a person reads before deciding: the intent, who would be reached and where, what it would
cost, how reversible it is, and which account it would act through. The decision must name a person — the runtime
refuses one that does not — and it covers exactly what was shown: change the input afterwards and the work parks
again with a fresh question.

## 8. Read what happened

```
jason workitem get wi_01JB6K8TQ2W9V4MZ0C3Y7H5NRD
jason journal list --work-item wi_01JB6K8TQ2W9V4MZ0C3Y7H5NRD
jason workitem create cmp_01JB6K8TQ2W9V4MZ0C3Y7H5NRD --kind provider_op --operation enrollment.list --input '{"limit":10,"offset":0}' --idempotency-key wiring-check-people-after
```

The attempt carries what actually ran: the package and its content digest, the operation and its contract
version, both snapshots the decision was made against, the account by identity, and the approval that released
it. The result is the contract's own neutral word — `enrolled`, `already_enrolled` — not the provider's phrasing.
The read after it says the provider's campaign's `total` is 1: you, and nobody else.

So the provider's campaign this run made was never started, holds nobody but you, and has one task step, added
only so that it can exist.

### The way back

**Ask first.** Take yourself out of the provider's campaign, which asks its own question, as the enrolment did in
step 7:

```
jason workitem create cmp_01JB6K8TQ2W9V4MZ0C3Y7H5NRD --kind provider_op --operation enrollment.stop --contact cnt_01JB6K8TQ2W9V4MZ0C3Y7H5NRD --input '{"channel":"email","reason":{"code":"other","note":"the end of a wiring check"}}' --idempotency-key wiring-check-stop
```

Then leave it: the provider's campaign this run made holds nobody and sends nothing. Archiving or deleting it is
yours to choose, whenever you like, and no step of this page.

Last, once the stop's work item has finished — or at once, if you said no and the stop was never made: you then stay
in the provider's campaign, which was never started and sends nothing — pause Jason's campaign:

```
jason campaign pause cmp_01JB6K8TQ2W9V4MZ0C3Y7H5NRD
```

With Jason's campaign paused, Jason stops reading the provider's campaign, and nothing at the provider changes: the
pause is Jason's own, `jason campaign start` undoes it, and step 8's chronicle is kept. It waits for the stop to
finish because work in a paused campaign waits too, the stop's included; and whatever you later do with the
provider's campaign, no read of Jason's fails over it.

## A direct send

This is a real send, and it cannot be undone: one email that arrives, from one of your mailboxes at the provider, to
your own address — the address you stated for `contacts.json` in step 6, never one taken from the account or guessed.
It is the check for a message sent on its own, not through one of the provider's campaigns (`message.send`), as
steps 6 to 8 are the check for an enrolment. It is run only when you ask for it. An agent proposes it, says what it will
do, and runs nothing until you say yes.

Three things happen that you cannot take back. The message arrives. It counts against the allowance of the mailbox it
goes from. And the provider may create you as a contact of its own, if it holds nobody under your address.

The way back above paused Jason's campaign, and work in a paused campaign waits: start it again first, then read the
two routes this send depends on, which are separate. The send's own is the route for `message.send` on `email`; the
list of mailboxes has its own, for `sender.list` on the same channel ([routing.md](routing.md), "A read on request").
A route that resolves to nothing says so, with the reason, and [routing.md](routing.md), section 7, lists every reason
and what to change.

```
jason campaign start cmp_01JB6K8TQ2W9V4MZ0C3Y7H5NRD
jason route resolve --campaign cmp_01JB6K8TQ2W9V4MZ0C3Y7H5NRD --operation message.send --channel email
jason route resolve --campaign cmp_01JB6K8TQ2W9V4MZ0C3Y7H5NRD --operation sender.list --channel email
jason sender list --campaign cmp_01JB6K8TQ2W9V4MZ0C3Y7H5NRD --owners own --channel email
jason campaign get cmp_01JB6K8TQ2W9V4MZ0C3Y7H5NRD
```

`sender list` lists your own mailboxes. You choose which one the message goes from, and the send names it by the
identifier and the address the list gives, as in `sender` below; a send whose address is not the one
held for that identifier fails `sender_mismatch`, and nothing is sent. Where the list is empty, there is nothing to send
from, and the check ends here.

The `campaign get` above says one more thing, which decides what the next command does: `send_modes_in_force`. Where its
`cold` mode, the one for a person who has not answered in the campaign, is `every_message`, which is what an unset mode
is, the send waits for a person, as below. Where it is `automatic`, set by a named person for the installation or for
this campaign, the item is released when it is claimed and nothing asks anybody, unless something else puts it to a
person first ([work-execution.md](work-execution.md), "The send mode at the claim"). That is why the yes comes
before the item is made, and why the mode is read before it is.

**Ask first.** Show the person the mailbox and the text, and create the item only on their yes:

```
jason workitem create cmp_01JB6K8TQ2W9V4MZ0C3Y7H5NRD --kind provider_op --operation message.send --contact cnt_01JB6K8TQ2W9V4MZ0C3Y7H5NRD --input '{"channel":"email","sender":{"external_id":"12","address":"you@example.com"},"message":{"format":"email","subject":"A wiring check","body":"This message checks that a direct send works."}}' --idempotency-key wiring-check-send
jason approval list
jason approval get apr_01JB6K8TQ2W9V4MZ0C3Y7H5NRD
```

Under `every_message` the item parks as `awaiting_approval`, and nothing is sent: a send is decided one message at a
time, and no dispatcher runs it on its own. `approval get` shows the preview, which carries the exact text, the
address it goes to and the mailbox it goes from. Read it with the person, and approve only on their yes, in their name:

```
jason approval approve apr_01JB6K8TQ2W9V4MZ0C3Y7H5NRD --actor human:ada --reason "checked the message"
jason workitem get wi_01JB6K8TQ2W9V4MZ0C3Y7H5NRD
```

Read the item until its `status` is `succeeded`. Its result holds one item, which says `sent` where the provider sent
the message inside the call and `accepted` where it took it to send later, and the message is in your inbox when it
has gone.

The key makes a repeat safe. The same command again, with the same key, answers with the item the first one made and
sends nothing, even when a month has passed ([work-execution.md](work-execution.md), "Creating work twice"). A request
that differs, a new subject say, under the same key is refused as `idempotency_key_reused`. So a second check that
sends a second message is a new request under a key of its own, such as `wiring-check-send-2`, and it asks the
person again. A send that ended without knowing whether it went out is not made again under a new key before a person
has looked: the first one may have arrived.

This check is the email channel's. No other channel has a recipient of its own to check with, so there is none for
LinkedIn.

## What this guarantees

Three things are proven by tests that start and kill real processes, rather than by this page.

**Your state survives a restart.** Stop the runtime and start it again and the campaign, the work, the attempt
with its provenance and the approval with the name of whoever gave it read exactly as they did before. The
journal gains the lines the restart itself wrote, and nothing else changes.

**A crash invents no answers.** If the runtime dies while a provider call is in flight, the work is not marked
failed and is not silently repeated. The attempt stays as it was until its lease runs out — at the shipped
settings that is the operation's whole timeout, because a provider attempt reports no heartbeat — and it then
ends **ambiguous**, which is the honest word: nobody can say whether the provider acted. What happens next is the
operation's own contract's to decide. `campaign.enroll` declares a recovery read, so the next attempt asks the
provider what happened before it writes anything, and an enrolment interrupted by a crash costs one read rather
than a second enrolment.

**Take the route away and the work stops where you can see it.** With no route, work fails with `no_route` before
any child process starts, the provider is never asked, and nothing falls back to whichever plugin happens to be
installed. An edit whose binding the package's own schema refuses is rejected whole, and the routes that were
working keep working.

The direct send above is not one of the three: no test sends a real message. A test holds its `--input` to the
arguments `message.send`'s own document accepts, so the page cannot drift from the contract, and what the send does
at the provider is the contract's to say ([`message.send`](contracts/operations/message.send.md)).

## Where to go next

- [`campaign-planning`](../skills/business/campaign-planning/SKILL.md) — the real work, after this check or instead of
  it: a campaign planned with the business skills and worked by [Jason's roles](../skills/runtime/roles).
- [`docs/plugins.md`](plugins.md) — writing a package for another provider.
- [`docs/contracts/`](contracts/README.md) — the operations themselves, one document each, and what a plugin has to
  demonstrate.
- [`skills/runtime/`](../skills/runtime) — the same ground, written for an AI agent to drive. Eleven skills,
  one per moment somebody asks for something: `quick-start` takes a person from a fresh install to a first
  campaign; `managed-campaign-work` turns an objective into durable work;
  `approvals-and-questions` presents what is waiting on a person; `operating-the-installation` covers the
  runtime, its plugins, its routes and its updates; `troubleshooting-jason` says why work stopped;
  `reporting-outside-effects` tells Jason about an effect produced somewhere else; `planner-in-session` brings the
  planner's judgement into the conversation where a campaign is planned; `researcher-in-session` brings the
  researcher's into the one where an account or a person is looked into; `customising-jason` changes Jason itself:
  its roles, its plugins and its settings; `feedback-on-jason` sends what a person thinks of Jason to the team that
  makes it, on their word; and `offering-a-plugin` offers a plugin from the plugin store's catalog
  when a person names a tool, channel or service Jason does not work with for them yet.
