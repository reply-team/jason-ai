# The Runtime API

People call two different things around Jason "plugins". One is a package the runtime starts to reach a provider and
perform an operation there; how to write one is [docs/plugins.md](plugins.md). This page is about the other: a program
of your own that calls the runtime — a script, a report, a calculator that runs on its own timer, a page of your own —
reads what Jason holds and writes back what it worked out. On this page a *plugin* is always the first kind and a
*program* always the second.

The Runtime API is what the command line, Jason Desktop and the roles Jason starts all call, and a program calls the
same API with the same rights. This page describes everything about it that is open in this version, and nothing more.
That is not much yet, and asking for more is welcome.

## How a program finds the runtime

The runtime listens on the loopback address only: `127.0.0.1`, port `52766` by default, the next free port above it
when that one is taken, or the port `Runtime:Port` in `settings.json` names. A program does not build the address
itself. Once the runtime is listening it writes an **endpoint descriptor**, and a program reads the address there.

The descriptor is `run/runtime.json` under the data directory: `~/.jason/run/runtime.json`, or the same path under the
directory `JASON_DATA_DIR` names when that variable is set. It is one JSON object:

```json
{"api_version":"v1","runtime_version":"0.34.0","instance_id":"rt_…","pid":4242,"base_url":"http://127.0.0.1:52766","token":"…","started_at":"2026-10-26T09:00:00.000Z","installed_image":"/usr/local/bin/jason"}
```

| Field | What it is |
|---|---|
| `api_version` | the version segment of every route, `v1` |
| `runtime_version` | the version of the runtime that wrote it |
| `instance_id` | this run of the runtime; `system.info` answers the same id |
| `pid` | the runtime's process |
| `base_url` | where the API listens; every request goes here |
| `token` | the capability token, the next section's subject |
| `started_at` | when this run started |
| `installed_image` | the executable file this runtime runs as, when it is an installed single-file executable; `null` when it is not, a build run from source for one, and absent from a descriptor a runtime before 0.34.0 wrote. Absent and `null` both mean unknown |

The runtime writes the descriptor last, so a program that finds one finds an address that is already listening, and it
removes the descriptor when it stops. A descriptor can outlive its runtime, after a crash for one; a program that wants
to be sure asks `system.info` and compares the `instance_id` it answers with the descriptor's. No descriptor means no
runtime is running, and `jason runtime start` starts one.

`installed_image` is for a program that must know whether the runtime it found is the copy it would replace or remove.
It is believed only from a descriptor whose `instance_id` the runtime answering there confirms, and only when it names
the same file as that program's copy once both paths are resolved; anything else, unknown included, means another
copy, which that program leaves running.

Every start writes a new descriptor with a new `instance_id` and a new token. A program reads the descriptor when it
starts and again whenever the runtime answers `unauthorized`: the runtime it knew has stopped, and another may be
running.

Nothing reaches the API from another machine. The runtime listens on `127.0.0.1` alone, and a request that names any
host other than `127.0.0.1` or `localhost` is answered `400` with the code `invalid_request`.

## How a program authorises

Every request presents the **capability token** from the descriptor, in one header:

```
Authorization: Bearer <token>
```

The token is 256 random bits, made fresh at every start. The runtime keeps it in memory and writes it to the
descriptor, a file only the account that owns the installation can read, and to nowhere else a program could look.

The token is the whole authority. Whatever the API does, the token allows: there are no scopes, no key per program and
no read-only token in this version. A program that holds it can do everything the account that owns the installation
can do with `jason`, including deciding work that reaches real people. The one other holder is a page paired with
`jason ui pair`, Jason Desktop's window or a web page of your own, which is given a token of its own with the same rights
([docs/ui.md](ui.md)).

One credential is narrower than the token, and never a person's: a **handler capability**. The runtime mints one for a
plugin's handler for a single invocation and hands it only to the plugin-host running that invocation, which makes
every call itself ([docs/plugins.md](plugins.md), §6 and §10). It opens one operation set, the Runtime API families the
person granted that plugin, and nothing else: any other operation is answered `403` with the code
`operation_not_granted`. Without the `read` family among them, a request that gives `read`, a conversation's read, is
answered `403` with the code `read_not_granted`. It lives for that one invocation and dies when the invocation ends, and
a call through it speaks as the plugin, never as a person, so no operation that needs a named person is ever in its set.

So a program keeps three rules:

- It reads the token from the descriptor, on the machine where the runtime runs, under the account that owns the
  installation.
- It never copies the token anywhere: not into another tool's configuration, a repository, a log, a message, a file of
  its own or a command line. It reads the descriptor when it needs the token, which changes at the next start anyway.
- It sends the token nowhere but the descriptor's `base_url`.

A request without the header, with a header that does not begin `Bearer `, or with a token that is neither the current
capability token nor a paired page's is answered `401`, with `WWW-Authenticate: Bearer` and this body:

```json
{"error":{"code":"unauthorized","message":"A valid capability token is required: Authorization: Bearer <token> from the runtime descriptor.","retryable":false}}
```

A request that carries an `Origin` header naming anything but the runtime's own address is answered `403` with the code
`origin_refused` before its token is read. A program that is not a browser sends no `Origin`, and is not affected.

A `jason` launched inside a run — its environment names the attempt, in `JASON_ATTEMPT_ID` — says so on every request
it sends, reads included, in one more header, whatever actor the request names:

```
Jason-Attempt: att_...
```

The header says where a request comes from; it is not a credential, it opens nothing, and it fences nothing: an
operation an executor fences keeps its `attempt_id` in the body. What a run is answered is written in the form given at
the end of this section. Beyond that every operation reads past the header, unless this page says otherwise of it, but
the ones that are a person's own word ([below](#what-a-program-can-write-so-its-result-comes-back-as-a-fact)) and the
ones that change Jason itself: the five that change what a plugin may use, what it is configured with and which plugins
are in force,
`plugin.grant`, `plugin.revoke`, `plugin.set_config`, `plugin.unset_config` and `plugin.reload`; the four that make,
change, take out of service or put back an execution profile, which says what program agent work is started with, `profile.create`, `profile.update`, `profile.disable` and
`profile.enable`; the two that name the profile agent work runs on by default, `profile.set_default` and
`profile.unset_default`; the two that add a role or point one at a profile, `role.add` and `role.set_profile`; the three
that stop the runtime, or stop and start again its claiming of work, `system.shutdown`, `system.drain` and
`system.resume`; and the three that switch one notification channel or name one, `notification.enable`,
`notification.disable` and `notification.name`; which answer it `403` with the code `decided_inside_a_run` before the body is read, and record nothing; each says, in a
sentence of its own or the one the plugins share, that nothing inside a run changes Jason itself. `jason` refuses more
there by itself, before any request, as a higher bar of the same kind: the verbs that write this installation or move
it, and a file read into a request from under the data directory's own entries but the attempt's own work directory,
or on Windows from a share, by a device path or from a named stream ([handbook](handbook.md#using-it)). `route.set` and `route.unset` refuse the same way, with a sentence of their own,
the global scope alone, which the body names, since nothing inside a run changes Jason itself; they change a
campaign's own route from inside a run as before. Nor does `reply.record` read past it: it records a verdict that names
a `human` actor from there as that run's, so that it lifts no opt-out's lock. Nor does `campaign.reopen_contacts`: a
reopen is the person's decision, which a run carries only as the question the person answered, so one sent from there
that names no `decision_id` is answered `403` `decided_inside_a_run` by the operation itself, whatever person it names,
and changes nothing. A program that is not running inside an
attempt sends no `Jason-Attempt`, and is not affected. A value that is not all visible ASCII is not sent: `jason` says
so in one line on stderr, naming the variable and never its value.

A request that carries the header is answered a message's identifier and status code, an address and a display name in a
plain form in the four places below, whichever operation answers them and on the journal's stream too, and nowhere else.
An address, an identifier or a status code is written plainly in ASCII letters, digits and `. _ - + @` alone, beginning
with neither `@` nor `-`.

- **A conversation read**, the result of a work item that reads [a thread](contracts/operations/conversation.get.md) or
  [a page of threads](contracts/operations/conversation.list.md) at the provider. A message's `external_id` is `at-` and
  its `sent_at`, and null where it has none. `from` is as it is where it is written plainly, and null otherwise; `to`,
  `cc` and `bcc` keep the entries that are. A thread's `contact` has its `external_id` where that is written plainly, and
  its `name`, composed (Unicode's NFC), where it is letters of any script, spaces, hyphens and dots alone, begins with no
  hyphen, and holds no mark of U+0300 to U+036F that is not composed with its letter; each is null otherwise. The modifier
  letters, the click letters and a few more that are drawn as signs are no letters here. The `status_code` of
  a message's `vendor` is there where it is written plainly, and null otherwise. The thread's own `external_id`, which
  names it in every request, subjects and texts are as they are. An attempt at such a read says its error's `code` and `message`, and leaves out the `trace`, the `rejected_result`, and
  the `external_ids_returned` with their `external_id_origins`.
- **The message a reply answers**, the `reply_to_message` of [a reply in a
  thread](contracts/operations/conversation.reply.md): its `external_id` is as it is where it is written plainly, and the
  word `not_shown` otherwise. So it is in the work item's `context` and its attempts' snapshots, in an approval's
  `subject` and `preview`, and in the line `workitem_context_updated` of an edit of the reply's `input`. An
  attempt at such a reply leaves out what an attempt at a read does. The `review_hash` and the `subject_hash` are the
  stored ones.
- **An entry of the do-not-contact register**: its `value` is as it is where it is written plainly, a LinkedIn
  profile's with its `:` and `/` besides, and the word `not_shown` otherwise. Its `id` names the entry either way.
- **A line of the journal**: `suppression_added` and `suppression_removed` show the value as the register does.
  `reply_classified` keeps the `message_id` its verdict was recorded with where that is `at-` and a moment, or written
  plainly, and says `at-` and the line's `message_at` otherwise.

Everything else is answered inside a run as it is stored. So are a contact's own record, wherever it stands; a thread's
identifier; the identifier of a message the account sent, in the result of the work that sent it; what `contact.threads`
and `contact.thread` read at the provider while the request waits; a provider's words in an error's `message`; and the
record of a subscription's chain in `subscription.runs`.

What is stored stays whole, and any other request is answered with it as it is. A launched run's envelope carries a
conversation read in the same form ([docs/work-execution.md](work-execution.md#the-launch-envelope)).

## The request form

- **Every operation is `POST /v1/{noun}.{verb}`**, reads included, with a JSON body; an operation that needs nothing
  takes `{}`. A name the runtime does not know is answered `404` with the code `not_found`. One route beside the
  operations is a `GET`: the journal's stream, `GET /v1/journal.stream`, because a WebSocket opens with a `GET` by its
  protocol ([below](#following-the-journal-as-it-is-written)).
- **JSON is snake_case**, in both directions: members, enum values and the keys of a map. A property written twice in
  one body is refused.
- **A member is matched by its exact spelling**, compared ordinally, at every depth of a request: `Name` is not `name`.
  At the top of a body, a name that differs from a member only in case is skipped like any member the operation does
  not take; inside a free-form object, such as a context or a patch's `set`, it is a key of its own beside the one it
  resembles; and among the arguments a work item carries for its operation, it is a name the operation's schema does
  not declare.
- **Timestamps are ISO-8601 in UTC**, as `2026-10-26T09:00:00.000Z`. A request may write one shorter: a date,
  `2026-10-26`, or a date and a time to the minute, the second or a fraction of it, with a `T` or a space between
  them, and `Z`, an offset such as `+02:00`, `+0200` or `+02`, or neither. One with neither is read as UTC, but in two
  places, which refuse it: `subscription.rewind`, since what is handed again is decided by it, and an operation's own
  arguments, a send's `send_after` say, which are held to their contract's `date-time` and so also want the `T`, the
  seconds and an offset's colon. Nothing else is taken, and nothing is guessed: `01/02/2027`, `10:00` and `2 Jan` are
  refused, and the refusal shows a moment written as it should be.
- **Ids are prefixed ULIDs**, and the prefix says what an id names. Among them: `cmp_` a campaign, `cnt_` a contact,
  `wi_` a work item, `att_` an attempt, `apr_` an approval, `dec_` a question, `blk_` a block, `jrn_` a journal entry,
  `rpt_` a report, `prj_` a project, `aud_` a campaign's audience, `rol_` a role, `prf_` an execution profile, `sup_` a do-not-contact entry, `uit_` a
  UI token, `evs_` an event source, `evb_` a backfill, `sbr_` a subscription chain's record, `rt_` a run of the runtime,
  and `rts_` and `snp_` the routing and plugin snapshots a route and an approval name.
- **Success is `200`** with the answer as it is, in no envelope.
- **An error is any other status**, with one shape:

  ```json
  {"error":{"code":"validation_failed","message":"…","retryable":false,"details":[{"field":"limit","code":"invalid","message":"…"}]}}
  ```

  `code` is snake_case and is what a program branches on; `message` is for a person; `retryable` says whether sending
  the same request again can succeed; `details` is there only when the error is about fields or names a record, one
  entry per problem, at most 50.
- **A list takes `limit` and `cursor`.** `limit` is 1 to 1000 and 100 when absent; the answer is
  `{"items":[…],"next_cursor":"…"}`, and `next_cursor` goes back verbatim as `cursor` for the next page, until it is
  `null`. Three lists answer whole and take neither: `route.list`, `plugin.list` and `ui.tokens`; so do
  `campaign.summary` and `campaign.activity`, for every campaign asked. `contact.threads` and
  `contact.thread` read a person's conversations from the provider while the request waits, and page as the provider
  does, by `limit` and `offset`, with `has_more`.
- **A request that changes something may carry `actor` and `reason`.** `actor` is
  `{"type":"human","id":"…"}`, with the type `human`, `role` or `attempt`; absent, it is a person who gave no name, and
  `system` is refused because it is the runtime's own. The type `plugin` is refused the same way to every caller but a
  handler capability, which must name its own plugin as the id. Some operations ask for more: `approval.approve`,
  `approval.reject`, `approval.set_standing`, `approval.unset_standing`, `decision.answer`, `block.clear`,
  `launches.lift`, `preference.set`, `preference.unset` and `campaign.set_send_mode` need an actor of type `human` that
  names the person, and `report.submit` needs a named reporter of any type but `system`.
  `campaign.reopen_contacts` needs a named actor, of type `human` unless it names the question the person answered. The runtime
  records the actor as the caller claims it and cannot verify it, `plugin` aside: a token knows no caller. The CLI
  claims one where its caller does not: without `--actor`, a launched executor's command is its attempt, and any other
  write is `human:<this account's name>`, the name Jason Desktop writes as — or, where the operating system gives
  no name, absent as before. The operations above that need a person, `workitem.resume`, `workitem.review` and
  `report.submit` take no such default: given no actor, the CLI refuses all thirteen itself, and `subscription.rewind` the same way, before any request, in one sentence that names the
  form — `--actor human:<Name>`, whoever ends the wait for a resume, and a person or a role for a report. Nor do
  `suppression.remove`, `route.set`, `route.unset`, `role.set_profile`, `plugin.set_config` and `plugin.unset_config`:
  the runtime takes them from any caller, but the CLI will not put this account's name on them by itself and refuses
  them the same way, naming who does it.
  `campaign.review` needs an actor of type `human` that names the person too, and there the CLI's default is one:
  `jason campaign review` with no `--actor` names this account's person, as a start does.
  `reason` is free text recorded beside the change, at most 2000 characters; `contact.create`, `contact.update`,
  `contact.archive`, `campaign.add_contacts`, `campaign.remove_contacts`, `campaign.finish_contacts`,
  `campaign.continue_contacts`, `campaign.reopen_contacts`, `suppression.add` and `suppression.remove` set it no limit of
  their own. One operation is a declared exception and refuses a `reason` at that field:
  `workitem.review`, because a reason is journaled and the line it writes must not carry the doubt's sentence, which
  goes as its `note` instead.
- **A partial update tells absent from `null`**: a field left out stays as it is, and a field sent as `null` is
  cleared where the field can be empty. A context is the exception: in `campaign.update_context` and
  `workitem.update`, its `set` stores `null` as a value, and its `unset` removes a key.
- **`campaign.create` and `workitem.create` take an `idempotency_key`** of the caller's choosing. The same request sent
  again under the same key answers with what the first one made instead of making another; a different request under
  a key already used is refused `409` with the code `idempotency_key_reused`. A campaign's key is unique in the
  installation and a work item's within its campaign; nothing makes a key up for you. `report.submit` takes an
  `idempotency_key` of its own, unique for the reporter.

## What `/v1/` holds

These are all the operations in this version, by noun, one line each. A line says what the operation does where the
runtime's own descriptions say it; an operation with only its name here does what its noun and verb say.

They are the runtime's own operations, on Jason's own records. The operations a plugin performs at a provider are
another vocabulary, one document each under `docs/contracts/` ([docs/contracts/](contracts/README.md)), and run as
`provider_op` work items. Four names are in both — `campaign.create`, `campaign.get`, `campaign.pause` and
`contact.update` — and here each of them means Jason's own record. Four more are in both and mean the same work in each:
`audience.preview`, `audience.filter_values`, `audience.availability` and `sender.list` are the provider's reads, asked
here for a campaign when a person or an agent asks, outside any work item.
`docs/api/fixtures/` holds requests and answers the runtime's own tests recorded for many of them, one folder per
operation ([docs/api/fixtures/](api/fixtures/)).

Most of them are also a command: `campaign.list` is `jason campaign list`, an underscore in a verb is a hyphen in the
command (`campaign.list_contacts` is `jason campaign list-contacts`), and `--help` on a command says what it takes. The
`system` operations have no noun of their own on the command line, as their lines say.

### `system`

- `system.info`: what `jason runtime status` shows. Its `routes` section counts the global overrides and the campaign
  routes, the routes that name a channel among them, and says in `channel_route_count` how many name one. A runtime older
  than channel routes has no such member, which is how `jason route set` and `jason route unset` know that `--channel`
  would be ignored there and decline to send it. Its `setup` section says where this Jason's parts are:
  `role_skills_directory` (the same folder as `role_skills_directory` in the `skills` section), `plugins_directory`,
  `custom_ui_directory`, `settings_file`, and `settings_file_holds_secrets`, true while plugin secrets are kept in the
  settings file, whether or not any is set, and `layout`, the layout the data directory is in: 1 today, and always a
  number here, since a runtime never starts on a layout it does not run. A runtime older than the section has no such
  member, and one older than the layout has no `layout`. Its `send_modes` section is the installation's send mode in
  force for a cold contact and for a warm one, each `{mode, source}`, the source `preference` or `default`: never who
  set one, which `preference.list` answers, and never a campaign's own, which `campaign.get` answers. `jason status`
  says it in its `send_modes` check.
- `system.shutdown`: `jason runtime stop` sends it.
- `system.drain`: stop claiming; what is running goes on to its end. `jason runtime drain` sends it, and so do
  `jason update apply` and `jason install` before they stop a runtime.
- `system.resume`: claim again. `jason runtime resume` sends it, which is how a runtime an update or an install left
  draining, because it ended part-way, is given back its work; `jason install` sends it to a runtime it drained and
  could not stop. None of the three is taken from inside a run: whether the runtime runs and claims work is part of
  Jason itself, so one sent with `Jason-Attempt` is `403` `decided_inside_a_run` before the body is read.

### `campaign`

- `campaign.create`: Jason's campaign; the provider's campaign is a `provider_op` work item. Takes a caller's
  `idempotency_key`. A name is printed to people, so one holding a control character, or a format character that hides
  or turns around the text beside it (a zero-width space, a right-to-left override), is refused, `validation_failed`
  with the detail `invalid` on `name`, here and by `campaign.update`; the two zero-width joiners stay, since some
  scripts and emoji are written with them. A name of nothing but characters that do not show is no name: `required`.
- `campaign.get`: Jason's campaign, read without calling a provider. Every answer that carries a campaign whole says, in
  `deep_review_due_at`, the next moment of its deep review's grid: written when it goes live and moved by each deep
  review the summon makes, null until it next goes live where it has none, and taken by no request; only an active campaign is reviewed
  at that moment ([the campaign manager](campaign-manager.md) §4).
- `campaign.list`: takes `project_id` and keeps that project's campaigns.
- `campaign.update`: takes `project_id`, which moves the campaign.
- `campaign.start`: starts Jason's own campaign, so its work can run; nothing at the provider is started. From inside a
  run it is refused `403` `decided_inside_a_run`, whatever actor it names: only a person, or their own session on their
  word, starts or resumes one. At the first start, from `draft`, a campaign that holds no `audience_threshold` and whose
  people come from a search is given `Manager:AudienceThreshold`, twenty by default, on a `campaign_updated` line by
  `system:runtime`, and the answer carries it; a resume never sets it ([the campaign manager](campaign-manager.md) §9).
- `campaign.review`: a person's word that the campaign's manager reviews it now. The request is `campaign_id`, an
  optional `depth`, `quick` or `deep`, absent a quick look, `actor` and an optional `reason`. It makes the check-in the
  dispatcher would make, as the dispatcher, with the manager's `quick_look` or `deep_review` entry and
  `review_intent: "requested"` in its brief, and answers with that work item as `workitem.create` answers one it made. It moves
  the quick look's clock as every review does and leaves the deep review's grid alone, so the daily deep review still
  comes at its moment, and it writes one `review_requested` line, under the person and their reason, which summons
  nothing. Refused, in this order: from inside a run, `403` `decided_inside_a_run`, whatever actor it names; no named
  person, `actor_required`, and an actor that is no person, `review_not_human`; then `campaign_not_found`; a campaign
  that is not active, a draft, a paused or an archived one, `409` `campaign_not_active`; a check-in open, one held at the
  manager's daily limit included, `409` `review_already_open`, which names it; and the manager's launches of the day
  spent, as the claim counts them, `409` `launches_spent`, whose message says the runs that started beside the limit,
  names `jason launches list`, and names the way out: "To go on today, tell your
  agent: ignore the limit, or run jason launches lift --actor human:<your name>." [The campaign manager](campaign-manager.md)
  §4 is the contract.
- `campaign.pause`: Jason's own pause; the provider's pause is a `provider_op` work item. A run may pause its campaign.
- `campaign.archive`
- `campaign.update_context`
- `campaign.set_send_mode`: the campaign's own send mode for its cold contacts, its warm ones or both, `automatic` or
  `every_message`; null gives a mode back to the installation's `send_mode.cold` or `send_mode.warm`, and an absent
  one is left alone. A person's word: only a named `human` sets it (`send_mode_not_human`, `actor_required`), and a
  request from inside a run is refused. Naming neither mode is a validation error at `cold`, and an archived campaign is
  refused (`campaign_archived`). Each mode that moves is one `campaign_updated` line, and so is a mode set again by
  another person, which becomes theirs: its old and its new are the same word, under the new setter; the same person
  asking again writes nothing. Every answer that carries a campaign whole says the campaign's own in `send_modes`, each
  null where it sets none, and the mode a send to a cold or a warm contact goes under now in `send_modes_in_force`,
  each `{mode, source}`, the source `campaign`, `preference` or `default`; `campaign.update` takes no mode.
- `campaign.add_contacts`: the people Jason's campaign is about; enrolling them at the provider is a `provider_op`
  work item.
- `campaign.remove_contacts`: the person's open work in the campaign is cancelled, but for the read and the responder the
  runtime made for a reply of theirs, and what the provider still holds for them there for a later moment is taken back,
  one cancel a letter, made by the dispatcher.
- `campaign.finish_contacts`: ends the line with each person named, at most 1000: an `enrolled` or `paused` member
  becomes `finished`, and their open touches in the campaign, the provider operations whose document says
  `touch: true`, are cancelled in the same save, and what the provider holds for them there is taken back, as at a
  removal; their conversation, a reply in it and a take-back go on. Any named
  actor may, a role from its run among them. `reason` is required: a missing or blank one is `validation_failed` with
  the detail `required` on `reason`. The answer is `remove_contacts`'s shape, each item `finished`, `already_finished`,
  `not_member`, `excluded` or `rejected`, under a `summary` that counts each, and the request writes one
  `contacts_finished` line ([docs/work-execution.md](work-execution.md), "A person's line in a campaign").
- `campaign.continue_contacts`: a `paused` member is enrolled again; each item `continued`, `not_paused`,
  `not_member`, `excluded` or `rejected`, and one `contacts_continued` line. Any named actor may. No verb pauses a
  member: a reply does, in the dispatcher's respond step, which writes one reserved `contacts_paused` line
  (`{contact_ids, line}`, the person and the reply line by their ids, as `system:dispatcher`), and while a member is
  paused the claim takes none of their touches in the campaign ([docs/inbound-sync.md](inbound-sync.md) §1).
- `campaign.reopen_contacts`: a `finished` member is enrolled again, on the person's decision, carried one of two ways:
  their own word, a named `human` from outside any run, or a run that names in `decision_id` the campaign's question
  that a named person answered and that references, as a `journal_entry`, the campaign's `contacts_finished` line that
  ended those lines. The runtime does not read the answer's words: the manager reopens only on an answer that says yes.
  Refused, in this order: no named actor, `actor_required`; with no `decision_id`, a request from inside a run, `403`
  `decided_inside_a_run`, and an actor that is no person, `reopen_not_human`; then the question: not one of the
  campaign's, `decision_not_found`; not answered, `decision_not_answered`; not answered by a named person,
  `decision_not_human`; referencing no `contacts_finished` line of the campaign, `decision_not_about_finish`. Each item
  is `reopened`, `not_finished`, `not_member`, `excluded`, `not_in_decision` — a person the line the question is about
  does not name, or whose line a later `contacts_finished` line ended again, since one answer reopens the end it is
  about and never a later one, while a person it reopened and nobody ended since is `enrolled` and answers
  `not_finished` — or `rejected`, and the request writes one `contacts_reopened` line, with the reason
  and, from a run, the question's id. Touches counted before the line ended stay counted.
- `campaign.list_contacts`: the people of the campaigns named, or of every campaign not archived, each person once;
  a member a search brought in carries its `source`: the audience, as `{id, number}` like every answer that names one,
  the search and when they landed; every row carries `touches`, the touches the person has had in the row's campaign as
  the ceiling of touches counts them, and `last_touch_at`, the moment of the last, null with none
  ([docs/work-execution.md](work-execution.md), "A campaign's people, counted"); `exclude_archived_contacts` leaves out
  the people whose own record is archived.
- `campaign.summary`: for each campaign named, or every campaign not archived, where its people stand now, whole, with
  `paused` and `finished` counting the members whose line is in that state; `exclude_archived_contacts` leaves out the
  people whose own record is archived.
- `campaign.activity`: for the same campaigns, what happened to their people between `since`, included, and `until`,
  not included, whole; `exclude_archived_contacts` leaves out the people whose own record is archived.
- `campaign.activity_by_period`: one count across the campaigns asked, a bucket at a time; `exclude_archived_contacts`
  leaves out the people whose own record is archived.

  The four take `audience`, the number of one of the campaign's audiences, and then read only the people a search landed
  under it, each count by its own definition, in the one campaign they name; an audience nobody landed under answers
  zeros, and a number the campaign holds none under is `audience_unknown`.
- `campaign.audience`: where one campaign's audience stands, read from Jason's own records: how many members nobody has
  started on against the reserve's threshold, the allowance and how much of it is used, and a page of the campaign's
  audiences, the newest first, each with its definition, how many people its searches landed, how many searches the
  provider took under it, and the latest of them (`search_limit`, 10 when absent), with what each asked for, found and
  landed and how it ended.

### `project`

- `project.create`: makes a project; the same create sent again is refused as `project_exists`, naming the project the
  first one made. The name is held to what a campaign's is, here and by `project.update`.
- `project.get`: the project, by exactly one of `project_id` and `slug`.
- `project.list`: every project, in the order they were made.
- `project.update`: renames a project; the slug and the folder stay as they are.
- `project.link`: records where the project's folder is, and its campaigns'.

### `preference`

- `preference.set`: sets a key's value whole.
- `preference.unset`: takes a key's value back.
- `preference.list`: every key the catalog knows, in key order, set or not.

### `contact`

- `contact.create`: a `first_name` or `last_name` holding a control character is refused as a campaign's name is, here,
  by `contact.update` and in a row of `campaign.add_contacts`. A name, a company or a title of nothing but characters
  that do not show is left out, as a blank one is. An `email` value is kept in lower case and without the invisible
  characters pasted along with it, a zero-width space or a variation selector say, so it is the same address to a match
  and to the do-not-contact list as one typed by hand. One kind is kept: a zero-width joiner or non-joiner between two
  characters outside ASCII, since some scripts spell words with it, so an address with it there and one without it are
  two addresses. An address a version up to 0.53.0 stored with such characters is brought to this form when the runtime
  starts, on the do-not-contact list and at the contacts together, before anything is answered or claimed. Nothing is
  merged or deleted: a contact stored with them and one stored without them hold one address from then on, and
  `contact.list` with `channel` and `value` answers both. Where each is linked to a provider's record of its own (its
  `external_ids`), leave both: a reply to either is matched. Otherwise archive one, and keep the linked one where only
  one is. Once both are linked to one record, an email reply from that person is given to one of them alone, by the order
  [docs/events.md](events.md) §3 states ("Whom an identifier names"), never to an archived one before one that is not, and
  only that one's line pauses; a reply on LinkedIn is given to neither. An import matched by email refuses a row for such
  an address as `ambiguous_match` while neither is archived. A contact that held an address in both forms keeps both, the
  one without them the primary where either was, and its channels sent back as read are refused as `duplicate` until one is
  taken off; so is a new contact or an imported row that gives one address in both forms. A text that is no address once
  they are gone stands as it stood.
- `contact.get`: the person with each campaign they are a member of and the newest journal line about them. Each
  membership carries `standing`: the counts of `campaign.summary` that count the person in that campaign now, read from
  the same definitions ([docs/work-execution.md](work-execution.md), "A campaign's people, counted"); `contact.list` and
  `campaign.list_contacts` carry the same.
- `contact.list`: `query` finds any part of a name, a company, a title, any channel value or the value of any custom
  field — a text at any depth, folded as the rest are, or a number as it is written, never a field's name — and
  `campaign.list_contacts` finds by the same. The provider's record an audience search keeps beside the fields, as
  `provider_record` in `custom`, is not searched. `summary` keeps the people one count of `campaign.summary` counts in at
  least one campaign not archived, or in the one `campaign_id` names, and composes with `query`, `order`,
  `include_archived` and the paging; with `channel` or `value` it is refused as `validation_failed`.
  **`read` finds the people who hold the address a reply came from.** It is the `wi_` id of the work item that read the
  conversation, a [conversation.get](contracts/operations/conversation.get.md) that succeeded, of any campaign and
  whoever asked for it. The runtime takes the reply `reply.record` (below) would take from that read, and from it the
  channel, which is the thread's, and the value, which is the reply's writer as the channel's own rule keeps an address;
  the answer is the one that `channel` and that `value` give: nobody, one person, or everyone who holds the address.
  `campaign_id` keeps its own members of them, whichever campaign the read is of, and `order`, `include_archived` and
  the paging go with it as with any list. `read` beside `channel`, `value` or `query` is a 400 at `read` (`conflict`),
  and `summary` is refused beside it as beside a channel. A blank `read`, or an explicit null, is a 400 at `read` too
  (`invalid`): only where the member is left out does the list hold everybody. A read that names no reply is refused
  with the code `reply.record` refuses it with, and so is one whose reply has a moment that makes no name, at `read`
  (`too_long`, `invalid`). One whose reply came from no address of its channel is a 400 `read_names_no_address`: the
  provider gives the writer by no address the channel's rule takes, but by a name, by another text or not at all, or the
  thread is on a channel Jason has no rule for. `suppression.add` may still take such a read by email (below), so where
  somebody asked to stop, its own answer says whether the address can be stopped, and this one does not. No refusal
  repeats anything of the letter. `jason contact list --read` sends it once the running runtime has shown that it knows
  the member: one that was updated and not restarted yet, or is older, would skip it and answer with everybody, so there
  the command is refused as `runtime_too_old`, exit 1.
- `contact.update`: Jason's own record of the person; the provider's contact is a `provider_op` work item.
- `contact.archive`: nothing reaches out to the person any more. Their open work in every campaign is cancelled, but for
  the read and the responder the runtime made for a reply of theirs, which reach nobody
  ([docs/inbound-sync.md](inbound-sync.md) §1).
- `contact.threads`: a person's threads, read from the provider when a person asks, outside any work item.
- `contact.thread`: one thread, read the same way.

### `audience`

A campaign's reads at the provider, answered by the plugin the campaign's route for each operation names, when a person
or an agent asks, outside any work item: nothing is recorded, journaled or pinned
([docs/routing.md](routing.md), "A read on request").

- `audience.preview`: how many people an audience holds, and a sample of them without contact details. It takes the
  audience's `definition`, held first to the schema the routed plugin declares, or an audience the campaign holds by its
  number, previewed by the definition it was made from, and answers `count`, `companies` and `sample`. It makes no
  audience.
- `audience.filter_values`: the values one of the provider's filters takes, starting with `query`, in the provider's
  order.
- `audience.availability`: whether the campaign's account may search now, why not, and its credits and headroom where
  the provider says.

### `sender`

The provider's accounts a send can go from, read for a campaign when a person or an agent asks, outside any work item,
and answered by the plugin the campaign's route for `sender.list` names on the channel asked for: nothing is recorded,
journaled or pinned ([docs/routing.md](routing.md), "A read on request").

- `sender.list`: one page of the accounts, each with the identifier a send names it by, the address it sends from,
  whether it can send now and whose it is. It takes `campaign_id`, `owners` (`own` or `team`, required),
  `sender_channel` (`email` or `linkedin`; every channel when absent), `limit` (1 to 100, 20 when absent) and `offset`,
  and answers `plugin_id`, `items`, `has_more`, `channels` and `vendor` as the provider gave them. The same operation
  is still work too, a `provider_op` item of the campaign.

### `workitem`

- `workitem.create`: takes a caller's `idempotency_key`, and `wait_on`, the items of the same campaign the new item
  waits on from its creation: it is written `waiting` and is not claimed until every one of them has ended, in any
  final state. A send to a person may carry the creator's own doubt as the reserved context key
  `ask_person`, `{"code": …}`, with its one sentence in `ask_person_note`, which no line and no read of the item carries
  ([`docs/work-execution.md`](work-execution.md), "Doubts about a send"). Inside a run such a send is created under the
  run's own name: one that names a person, another attempt or nobody is refused `created_as_another_inside_a_run`
  (403), so a review can tell its author apart. The context key `send_review` is the runtime's, the brief of the
  critic it creates for a send under an automatic send mode: a create or a patch that names it is refused `not_allowed`
  at that field, on every item, whoever sends it. [A reply in a thread](contracts/operations/conversation.reply.md) names
  the message it answers, where it names one, by the provider's identifier: a create or a patch whose `reply_to_message`
  is `at-` and a moment, Jason's own name for a message, or the word `not_shown` is refused `invalid` there, since the
  provider knows neither.
- `workitem.get` and `workitem.list`: each item says its `entry`, the named way into its role's job it was created with,
  and null for every item that has none. Only the runtime writes one, from a fixed vocabulary per role in which only the
  manager has names today; `workitem.create` and `workitem.update` take no such member, and one sent is ignored as any
  member a request does not have is, so it never reaches the item. There is no filter by entry. An attempt's `launch`
  names the entry it was launched with beside `role_skill`, as `{name, bytes}`, `bytes` being the size of the
  file the launch read (0 where the role's folder had no file for it), and leaves the member out where the item has no
  entry ([`docs/work-execution.md`](work-execution.md), "The launch envelope").
- `workitem.get` from inside a run answers a conversation read with its messages named by their moments, and with an
  address or a name where it is written plainly, and a reply with the message it answers by the same rule
  ([above](#how-a-program-authorises)); the stored result is whole.
- `workitem.count`
- `workitem.update`: a partial patch of what a caller owns: the window, the priority, the per-item limits, the execution
  profile, the result format and the context. A patch that changes the context's `input` of work awaiting approval
  withdraws the question, and the work goes back to the queue, where the claim asks again about what it now says.
  Inside a run a patch that names the `input` of a send to a person is made under the run's own name:
  one that names a person, another attempt or nobody is refused `updated_as_another_inside_a_run` (403).
- `workitem.cancel`: stops the work for good.
- `workitem.heartbeat`: the attempt's "I am still here".
- `workitem.set_result`: progress worth keeping before the work is done; the whole result is replaced.
- `workitem.complete`: the attempt says how it ended.
- `workitem.wait`: the attempt ends by waiting, and its item waits until what it names has happened.
- `workitem.resume`: ends a wait before what it waited for has happened, on somebody's word.
- `workitem.review`: a review of a send before it goes, written as the journal line `workitem_reviewed` and answered
  with that line. It names the send by `work_item_id` and the text it read by `review_hash`, the hash `workitem.get`
  answers on a send to a person; a send whose input moved since is refused `review_stale`, and only a
  send still `created` or `waiting` is reviewed (`not_reviewable`); a review is also refused `not_reviewable` where an
  approval stands for the send as it would now go, since the claim would run it under that approval without reading a
  review. Where the runtime cannot yet tell whether the claim would read the review, because an approval is live and the
  pre-flight stops the send at a check before the approval's (its plugin unavailable, say), so no subject can be
  composed to hold the approval to, the review is refused too, and may be made again once the pre-flight lets the send
  reach the approval. An accepted doubt leaves the send with no approval to run under, whatever changes after; a
  pass leaves a person's approval as it stood, and the claim may run the send under that approval without reading the
  pass. `result` is `passed` or `doubts`; a doubt carries its `code`, from the closed list the kind's document
  publishes, and may carry one `note`, a line of at most 280 characters that the line never carries and the person reads
  on the approval. The `actor` is a running attempt of the same campaign's role work or a person by name, and never the
  send's creator: no attempt of the work that made it, and not the person who made it, whose own send is theirs to
  approve (`review_by_creator`, 403); and never one who wrote its `input` since, a person by name or any attempt of a
  work that did (`review_by_editor`, 403). Once its `input` was written by an actor the runtime cannot hold to anybody,
  under no name or as a role outside a run, only a person by name reviews it, and a run is refused `review_by_editor`
  too. Inside a run the actor is the attempt the request comes from. It takes no `reason`.
  [`docs/work-execution.md`](work-execution.md), "Doubts about a send".

`workitem.heartbeat`, `workitem.set_result`, `workitem.complete`, `workitem.wait` and `decision.raise` belong to the
attempt the runtime started for a work item: each takes that attempt's id and is refused for any other, so a program
that is not that attempt does not call them.

### `approval`

- `approval.list`: what is waiting; pending by default.
- `approval.get`
- Every approval answer, the four verbs' alike, carries `send_modes_unset`: the send-mode preferences nobody has set
  yet, `send_mode.cold` and `send_mode.warm`, an empty list once both are.
  [`docs/work-execution.md`](work-execution.md), "Approvals".
- `approval.approve`: the work is let back into the queue, where the claim checks that it is still what was approved. An
  approval of a search may carry `allow`, which sets the campaign's allowance for the search's audience in the same act;
  approving a search under another audience than the allowance names takes the allowance back in the same act. A yes on
  work whose input, the arguments the item holds, no longer satisfies its operation's document, for example a reply
  drafted with a tag in its text, before the document began to refuse tags, is refused with `validation_failed` and the
  document's reason in `details`, by the check `workitem.create` and `workitem.update` make, or with
  `validation_timed_out` (retryable) where a pattern of it did not finish matching; nothing changes, and once the input
  is edited the runtime asks again. [`docs/work-execution.md`](work-execution.md), "Approvals".
- `approval.reject`: the work ends, carrying the decision and the person who made it, whatever its input holds.
- An approval whose work had its input edited while it was pending is `superseded`, by whoever edited it, and
  either verb naming it answers `approval_not_pending`. [`docs/work-execution.md`](work-execution.md), "Approvals".
- `approval.set_standing`: a person's word in advance for one campaign and one category of verdict: a drafted reply
  that answers such a verdict goes without being asked, under the operations, expiry and ceiling it names. With the
  search operation alone as its `operations`, the campaign's allowance: the searches under one of its audiences go
  without being asked until the people they ask for reach `max_people`.
- `approval.unset_standing`: the person takes it back, a category's by its `category` and the allowance by its
  `operation`; what it already let go stays approved.
- `approval.list_standing`: a campaign's standing approvals, one per category, and its allowance, with how much each let
  go — for the allowance, the searches and the people they asked for — and whether it is still in force.
  [`docs/work-execution.md`](work-execution.md), "Standing approvals", is the contract.

### `block`

- `block.list`: what is blocked, newest first; open blocks by default.
- `block.get`: the block, or `block_not_found`.
- `block.clear`: a person's clear; the open block is cleared now, under their name.

### `launches`

- `launches.list`: a read of the daily limits of launches as they stand now. The request is empty, or `campaign_id`.
  The answer is `{"day", "lift", "roles", "held"}`: `day` is `{"start", "end", "time_zone"}`, the installation's day the
  limits count in, from its midnight to the next as UTC moments, taken by the same function the claim and a lift take
  it by; `lift` is null, or `{"until", "actor", "lifted_at"}` where a person lifted today; `roles` has one entry for
  each role in the registry, in `role.list`'s order, `{"role", "max_per_day", "source"}`, the limit as the claim reads it
  now, so a live edit of `settings.json` shows at the next read, null for a role the limits do not name, which has none,
  and `source` `default` where the number is the one Jason ships (or none, for a role Jason does not ship) and `settings`
  where the settings set another; `held` is how many work items wait on a daily limit now. With `campaign_id`, each role
  also carries `started_today`, the runs of the role that started in that campaign since the installation's midnight,
  counted as the claim counts them, and `held` is that campaign's; a campaign nobody holds is `campaign_not_found`.
  Setting a limit is the settings file's (`Launches:MaxPerDay:<role>`); no operation writes one.
- `launches.lift`: a person's word that today's daily limits of launches (`Launches:MaxPerDay`) do not hold, in every
  campaign and for every role, until the installation's next midnight in `Runtime:TimeZone`, or the system's own zone.
  The request is `actor` and an optional `reason`; nothing names a campaign or a role. In one transaction it lets go
  every item held at a daily limit, each as the person's `workitem.resume` would, and writes one `launch_limit_lifted`
  line. The answer is `{"until", "time_zone", "released", "already_lifted"}`: the next local midnight as a UTC moment,
  the zone, how many held items it let go, and whether the day was lifted already — a second lift the same day writes
  nothing and still lets go a hold that appeared since. What it let go is past the limits only until `until`: an item
  claimed after that midnight is counted like any other of the new day. A role or an attempt is refused with `lift_not_human`, no named
  person with `actor_required`, and a request from inside a run `403` `decided_inside_a_run`.
  [`docs/work-execution.md`](work-execution.md), "The claim rule", is the contract.

### `decision`

- `decision.raise`: a running attempt's question; refused for any other caller.
- `decision.answer`: a person's answer.
- `decision.get`
- `decision.list`: what is waiting, oldest question first; pending by default.

The raise, the answer, `decision.get` and each row of `decision.list` carry `thread`, what the question is about:
`{"plugin_id", "thread_id"}` where the runtime's own responder raised it, the conversation the runtime woke it for and
vouches for ([inbound sync](inbound-sync.md)), written once at the raise and never recomputed; null for every other
question, and for one whose `inbound_reply` anybody but the runtime changed before the raise. Never absent.

### `reply`

- `reply.record`: a role's verdict on one reply of a campaign, written as the journal line `reply_classified` and
  answered with that line. The reply is named by `read`, the read Jason made of its conversation, or by `plugin_id`,
  `thread_id`, `message_id` and `message_at`, each way as below, and the person by an optional `contact_id`. The
  verdict is a `category`, which the runtime holds only to being one line of up to 100 characters, a `confidence` from
  0 to 1, a `reaction` of `act`, `draft`, `escalate` or `none`, and an optional `goal_id`, which must name one of the
  campaign's goals ([the `goals` key](contracts/context/goals.md)) and whose kind the line copies.
  An optional `nature` says what the reply is in the runtime's own closed words: `person` (a person's
  answer), `automatic` (an automatic reply), `bounce` (a failed delivery) or `opt_out` (a person asking not to be
  written to). It is the one word of a verdict the runtime itself reads, never checked against the category or the
  reaction; the line carries it as `nature`, null where it is left out, and `opt_out` without a `contact_id` is a 400 at
  `contact_id` (`required`), since an opt-out stops a person. The line carries no word of the reply. An archived
  campaign still takes one; an `actor` of type `attempt` must be an attempt of the same campaign's work, and the line
  then names its work item and attempt. The line names the reply as `plugin`, `thread`, `message_id` and `message_at`,
  the chronicle's names, the moment to the millisecond. A `reason` is the actor's reason for the verdict, never the
  reply's words. Each call writes a line of its own, under a key that hashes the plugin, thread and message rather than
  the bare `message_id`; readers find a verdict by its payload, and the latest for a reply stands. Where the
  category is a person's answer to a question about the reply, an optional `decision_id` names that question, the `dec_`
  decision, and the runtime checks it at the call: a decision of the same campaign (`decision_not_found`, as for an id
  that names none), answered (`decision_not_answered`), by a person who gave their name (`decision_not_human`), whose
  chosen option is the `category` recorded (`decision_option_differs`), and raised by an attempt that has recorded a
  verdict on this reply — a `reply_classified` line of the campaign under this reply's key whose attempt is the
  decision's, any such line, not only the latest (`decision_not_about_reply`); a role raises a question and then ends
  its attempt, so a question raised before its asker recorded a verdict on the reply, or one about another reply, backs
  no verdict. Each refusal is a 400 and writes nothing. One decision may back repeated records on the same reply, which
  supersede each other as any verdicts do. The line then names the decision as `decision_id` and the person as
  `answered_by`, their actor; both are null where no decision is named.
  **A reply is named by its read, or by hand.** `read` is the `wi_` id of the work item that read the conversation, a
  [conversation.get](contracts/operations/conversation.get.md) of the same campaign that succeeded, whoever asked for
  it. The runtime takes the reply from the result it holds: the last message of the page, in the page's own order, whose
  `direction` is `inbound`. The line's plugin is the one the read ran at, its thread the one the read asked for, its
  `message_id` is `at-` and the message's `sent_at` exactly as the read holds it, and its `message_at` is that moment,
  so every run that read the reply records the same one. Where there is no `read`, all four of the others are required,
  and `message_id` is `at-` and the moment the reply came, as Jason's own roles write it, or the provider's identifier.
  A reply named by its read, and one named by hand as `at-` and the same `sent_at`, are one reply, so a later verdict of
  either way replaces an earlier one of the other. One named by the provider's identifier is another reply: a later
  verdict on it names it again as its line does. Two messages of one thread with the same moment are one reply. `read`
  beside `plugin_id`, `thread_id` or `message_id` is a 400 at `read` (`conflict`). `message_at` beside `read` is needed
  only where the message carries no moment that can be read (a 400 at `message_at`, `required`): the name is then `at-`
  and that moment as the runtime writes one, in UTC to the millisecond. Where the message carries one, the same instant
  is accepted and another is a 400 at `message_at` (`conflict`). The name is held to the same length and form as a
  `message_id` of a moment given by hand: at most 256 characters, `at-` and a moment written without spaces, or a 400 at
  `read` (`too_long`, `invalid`). A read that names no reply is a 400 with a code of its own, writes nothing and repeats
  nothing of the letter: `read_not_a_conversation`, no such work item of this campaign; `read_not_succeeded`, one still
  open or ended without a result; `read_not_whole`, a page whose `has_more` is not false, so that the latest reply may
  be on a later one: read on, and name the read that reaches the end; and `read_names_no_reply`, a page with no inbound
  message, or with a message after the last inbound one whose `direction` is `unknown`: where the reply is on an earlier
  page, name a read that starts earlier and still ends the thread.
  The same id names the address the reply came from to `contact.list` (above) and to `suppression.add` (below). A runtime
  older than the `read` of this verb or of `suppression.add`, or than the `entry_id` of `suppression.remove`, skips it and
  asks for what it stands in place of; the command line then ends as `runtime_too_old`, exit 1, as `contact list --read`
  does there, and says to restart or update Jason.
  **An `opt_out` stops the person, in the same act.** The one save that records the verdict also puts every channel
  value the contact has on the do-not-contact register (`suppression` below), each entry written by the runtime's
  reserved actor `system:opt_out` with the reason `Asked not to be written to: opt-out verdict jrn_... in campaign
  cmp_...`; a value already on the register gets no second entry, and nobody is asked. A verdict below any confidence
  says `opt_out` as surely as a sure one does: the runtime reads the nature, never the confidence. The line's contact
  column is the contact its body names, never the person of the run that records it. From then on the claim refuses
  work about that contact in every campaign, over the operations the register covers: what the register holds as
  `suppressed`, and a value it never held — one the contact gains later, or any value of a contact who had none — as
  `opted_out` ([routing](routing.md) §7). Sends already parked for a person's approval stay parked and are refused
  when they are claimed. The runtime never takes an entry off the register, and the provider's own sequence is not
  stopped here. **Only a person's own later verdict on the same reply in that verdict's campaign lifts the
  lock**: one recorded under a `human` actor that names the person (`human:<Name>`), outside any run, that states a
  `nature` other than `opt_out`, and not under the chat's mark: a verdict recorded under the `Jason-Confined` header the
  CLI sends with `JASON_CONFINED` set, as a chat's verdict was before 0.49.2, and as any caller that sets the variable
  records one, a chat turn that can only read and propose among them, says `confined` on its line and is the chat's, not
  the person's own, so it lifts nothing. A verdict the desktop's chat records on a turn that can act (Ask first, Auto-edit
  or Full access on Claude Code, Full access on Codex) carries no mark: under a `human` actor that names the person, it
  lifts the lock as the person's own. A standing approval takes a marked verdict for no person's verdict unless it carries a person's answered decision, which is read
  as the decision records it. A role's or an attempt's own verdict never lifts it, nor does a
  `human` actor with no name, a verdict that states no nature, or one that carries a `decision_id` by that alone — a
  run may carry an answer
  given the other way, before the opt-out, or about another reply. `suppression.remove` takes an entry off the register
  and leaves the lock. A request from inside a
  run — one that carries `Jason-Attempt`, as `jason` sends from there — that names a `human` actor is recorded as that
  run's verdict: the line names the run's work item and attempt, the run is checked to be of work in the same campaign
  (a 400 at `actor` where it is not), and it lifts no lock.
  `jason reply record` sends it, `--read` names the reply by its read, `--decision` names the question and `--nature`
  states the nature.
- `reply.count`: how many replies roles have judged, by the category word each verdict names, for each campaign asked
  and in total. It counts verdicts, not replies as they arrive: a reply nobody has judged yet is not in it, and the
  category is the skills' word, which the runtime counts as written and never interprets. So its `replies` is not
  `campaign.activity`'s `replied`, which counts people by their first reply, and the two are not to be compared.
  The request names `campaign_ids`, or none for every campaign not archived, as `campaign.activity` does; an archived
  campaign named is counted. `since`, included, and `until`, not included, are both required and are held to each
  reply's own `message_at`, to the millisecond, never to the moment the verdict was recorded: two windows that meet count
  every reply once between them, and a reply judged days later counts in the window it arrived in. One reply is one
  message of one thread of one plugin in one campaign, counted once, under the latest verdict recorded on it there; a
  reply whose person has since been removed from the campaign is counted all the same. A row carries the campaign's
  `replies`, its `threads` — the conversations, a plugin and a thread together, that hold at least one reply counted —
  and `categories`, one entry per word with its own `replies` and `threads`. Every reply counted is under exactly one
  word, so the categories' `replies` add up to the row's. Their `threads` need not: one conversation holding replies of
  two categories is a thread of each, and one thread of the campaign. The entries are listed by `replies`, most first,
  then by the word in ordinal order. `total` adds the campaigns' rows up, a conversation counted in
  each campaign whose verdicts name it. A window that ends before it starts is `validation_failed`, and a campaign
  that does not exist `campaign_not_found`. `jason reply count` sends it.

### `report`

- `report.submit`: admits one report, or answers with the one it repeats.
- `report.get`: one admitted report, as it was submitted.
- `report.list`: what has been reported, oldest first.

### `role`

- `role.list`: the seeded roster first, and every later role in the order it was added.
- `role.add`
- `role.set_profile`: points a role at an execution profile, or takes the policy away. Neither it nor `role.add` is
  taken from inside a run: `403` `decided_inside_a_run` before the body is read, and nothing is written.

### `rolenote`

- `rolenote.get`: one role's memory at one level.
- `rolenote.set`: replaces a role's note whole.
- `rolenote.list`: one level's memory, without any of it being read: which roles have written, how much and when.

### `profile`

- `profile.create`: a profile and the first revision of it, written together.
- `profile.update`: an edit, which is a new revision. Neither is taken from inside a run: a profile says what program
  agent work is started with, so either one sent with `Jason-Attempt` is `403` `decided_inside_a_run` before the body is
  read, and writes nothing.
- `profile.get`: one profile, at the revision in force or at the one asked for.
- `profile.list`: the profiles in the order they were added; a disabled one only when it is asked for. Beside `items` and
  `next_cursor`, every page carries `default_execution_profile`: the configured default in force, by name, or `null`
  where none is named, said even where the name answers no profile.
- `profile.disable`: out of service; the revisions stay, and new work no longer resolves to them.
- `profile.enable`: back in service. Neither is taken from inside a run, as a profile's create and update are not.
- `profile.set_default`: names the profile agent work runs on when nothing more specific names one, the setting
  `Roles:DefaultExecutionProfile`, written to `settings.json` and in force at once.
- `profile.unset_default`: takes it away, the same way.

  `profile.set_default` takes the profile's `name`, which must answer a profile: `404` `profile_not_found` where none
  does, `validation_failed` on `name` where it is missing or not a profile's name. A disabled profile is still one, and
  may be named; work meets it at its claim. Either writes the setting into `settings.json`, keeping every byte of the file
  it does not own, and taking the `Roles` object away where the unset leaves it empty; the value is the one the claim
  reads when the request answers, with no restart and no reload, and the answer is that value,
  `{"execution_profile":"claude-code"}`, or `{"execution_profile":null}` where none is named. Naming the default already
  in force, and taking away one nobody named, write nothing and answer success. Nothing is written, and the answer is
  `409`, for the settings file's own refusals, as for `route.set` with scope `global`, `setting_shadowed` among them where
  a `JASON_` variable sets the default. Where another setting of the `Roles` section does not validate, so the runtime
  keeps working from the last `Roles` settings that did, the value written could not be in force: the answer is `409`
  `setting_not_in_force`, with the file put back and one more detail under the field `settings.json`,
  `settings_file_put_back` or `settings_file_not_put_back`. Each change of the default in force is journaled as
  `default_profile_updated` ([docs/execution-profiles.md](execution-profiles.md), §3).

### `notification`

- `notification.enable`: turns one notification channel on.
- `notification.disable`: turns one notification channel off.
- `notification.name`: names one notification plugin as a channel, with the binding that says where it delivers.
- `notification.test`: sends one notification channel a test now, and answers what it did.

  Each takes the `channel`, `toast` or a notification plugin's id (`validation_failed` on `channel` where it is missing
  or neither), and writes that channel's one setting into `settings.json` — `Notifications:Toast`, or
  `Notifications:Plugins:<id>:Enabled` — keeping every byte of the file it does not own: off writes `false`, on takes
  that `false` away. The setting is the one the notifier reads when the request answers, with no restart and no reload,
  and the answer is the `notifications` section of `system.info` as it then stands. A channel already as asked writes
  nothing and answers success. There is no operation for every channel at once: `Notifications:Enabled` is a line of the
  settings file, and while it is `false` an enable is `409` `notifications_off`, which names it. `404`
  `notification_channel_not_found` is a name that is neither the toast nor a plugin installed in the data directory;
  `409` `notification_channel_not_configured` is an installed plugin nothing names under `Notifications:Plugins` —
  `not_named` for a notification plugin, `not_declared` for a plugin that does not declare the delivery contract, which
  naming would not make a channel, `unavailable` for one that is not loaded — or an enable of a named one a notification would not be tried on,
  `unavailable`, `not_declared` or `binding_invalid`, the reason under the field `channel` and what would change it in
  the message. The settings file's own
  refusals and `setting_not_in_force` are answered as for `profile.set_default`. Each change of the channel in force is
  journaled as `notification_channel_updated`, and from inside a run either is `403` `decided_inside_a_run`
  ([docs/notifications.md](notifications.md), §9).

  `notification.name` takes the `channel`, a notification plugin's id (`validation_failed` on `channel` where it is
  missing, is not a plugin's id, or is `toast`, which takes no binding), and an optional `binding`, a JSON object: absent
  is the empty binding of a plugin that needs none, and anything but an object is `400` `invalid_request`. The binding is
  checked as the settings file will hand it to the plugin, a value spelled like a number becoming the number, and keys
  that differ only in case, which the file would read as one key written twice, are `validation_failed` on `binding`
  (`not_representable`). Before anything is written it is checked as a notification checks it: a property named like a
  credential, a binding larger than a notification takes, one the plugin's own schema refuses, or one whose destination
  resolves to no setting the plugin declares, or to another of its settings (a key its `destination_key` template makes of it holds `__` or `:`, or is
  another setting's) is `409` `notification_channel_not_configured` with `binding_invalid` under the field `channel`, the place and the reason in
  the message; `404` `notification_channel_not_found`, and `409` `notification_channel_not_configured` with
  `unavailable` or `not_declared`, are answered as for an enable. It then writes `Notifications:Plugins:<id>:Binding`
  whole into `settings.json`, keeping every byte it does not own and leaving the channel's `Enabled` as it stands, and
  answers the `notifications` section of `system.info` once the binding is in force; the settings file's own refusals
  and `setting_not_in_force` are answered as for `profile.set_default`. It is written while `Notifications:Enabled` is
  `false`. Each change of the binding in force is journaled as `notification_channel_named`, by the names of the
  binding's properties its plugin's schema declares and a count of the others, never their values, and `system.info` never carries a binding. From inside a run it is
  `403` `decided_inside_a_run`.

  `notification.test` takes the `channel`, `toast` or a named plugin's id, and answers `200` whatever the channel did:
  `notification_id`, `on`, whether the channel is turned on, and `channel`, its outcome as a `notification_sent` line
  records a channel, `outcome` being `delivered`, `silenced`, `failed` or `not_attempted`, with `code`, `class`,
  `reason`, `detail`, `receipt` and `attempts` as that outcome carries them. A channel turned off is tried all the same.
  It is tried once, inside the request, with a fixed message whose counts are all 0, with no quiet time, no floor and no
  second try, and journaled as `notification_tested`, never as `notification_sent`, so it moves nothing the notifier
  keeps and nothing `system.info` says. It is `409` `notifications_off` while `Notifications:Enabled` is `false`;
  `404` `notification_channel_not_found`, and `409` `notification_channel_not_configured` with `not_named`,
  `unavailable`, `not_declared` or `binding_invalid`, as for an enable, the message saying the channel cannot be tested;
  and from inside a run `403` `decided_inside_a_run`. `jason notification test` waits the delivery contract's
  `timeout_ms` and a margin for the answer.

### `journal`

- `journal.append`
- `journal.list`: the lines of the journal, newest first ([below](#what-a-program-can-read)). From inside a run a line
  about the do-not-contact register shows its value where it is written plainly, and a verdict's names its reply as it
  was recorded where that name is plain and by its moment otherwise, and one of an edit of a reply's `input` shows the message the reply
  answers where its identifier is written plainly ([above](#how-a-program-authorises)); the stored line is whole.
- `journal.kinds`: every kind the runtime reserves for its own lines, in kind order, each as its document says it.

Beside them, and no operation, the journal's stream, `GET /v1/journal.stream`: the lines as they are written
([below](#following-the-journal-as-it-is-written)); `jason journal watch` on the command line.

### `plugin`

- `plugin.list`: each plugin's status, granted over requested, and digest.
- `plugin.reload`: reads the plugins again.
- `plugin.grant`: grants a plugin one thing its manifest requests, written to `settings.json` and in force at once.
- `plugin.revoke`: takes one grant back, the same way.

  Either takes `plugin_id`, `capability` (`exec`, `http`, `env`, `api`, `files` or `subscriptions`, the list of that
  name under `Plugins:Grants:<id>`) and one `entry`: a program's name, a host, a variable's name, an API family, an
  absolute directory or a journal kind, or `*` for everything the manifest requests of a capability that names things.
  The runtime writes the list into `settings.json`, keeping every byte of the file it does not own, and runs the plugin
  reload in the same act, so the answer is what `plugin.reload` answers; a reload that refuses is answered as
  `plugin.reload` answers it, with the file put back and one more detail under the field `settings.json`,
  `settings_file_put_back` or `settings_file_not_put_back`. A grant already held or covered by a `*`, and a revoke of
  what is not granted, write nothing, activate nothing and answer success: the body is what `plugin.list` answers, with
  `activated` false and the snapshot unchanged. `plugin.grant` is refused `409` `grant_unrequested` for an entry the manifest does
  not request, though a host the manifest does not name is granted where it says `any_granted_host`, and `404`
  `plugin_not_found` for a plugin the active snapshot does not hold; a directory the load would refuse is refused
  `validation_failed` on `entry` as `grant_path_refused`. `plugin.revoke` is refused `409` `grant_held_by_star` for an
  entry a `*` in the same list grants: the star is never rewritten into the names it stands for. Nothing is written,
  and the answer is `409`, for the settings file's own refusals, as for `route.set` with scope `global`. Each line that
  changed what a plugin may use is journaled as `plugin_grants_updated` ([docs/plugins.md](plugins.md), §9).
- `plugin.set_config`: gives one setting a plugin's manifest declares its value, written to `settings.json` and in force
  at once.
- `plugin.unset_config`: takes one setting out, the same way, with the sections it leaves empty.

  Either takes `plugin_id` and `key`, and `plugin.set_config` takes `value` too: text of 1 to 4000 characters, with no
  control character, no half of a surrogate pair and no white space at either end, and, where the setting lists
  `values`, one of them exactly. The key is the setting's own, matched without regard to case, or the key the setting's
  `destination_key` template makes for a destination the plugin's binding admits; the file keeps the spelling it already
  holds. The runtime writes the one key under `Plugins:Config:<id>` into `settings.json`, keeping every byte of the file
  it does not own, and runs the plugin reload in the same act, so the answer is what `plugin.reload` answers, and a reload
  that refuses is answered as for `plugin.grant`, with the file put back. A value the settings already hold, and an unset
  of a key that holds none, write nothing and answer success with `activated` false; one written by hand and not yet
  loaded is put in force. A key the manifest does not declare is refused `409` `config_key_undeclared`, naming the keys it
  declares, a plugin the active snapshot does not hold `404` `plugin_not_found`, a value that breaks a rule
  `validation_failed` on `value` with the rule's own code (`not_allowed` for a text the setting does not list), never the
  text, and a destination whose check against the binding's pattern did not finish in time `503` `validation_timed_out`,
  which may be sent again. A key a `JASON_` variable sets is refused `409` `setting_shadowed`, and the settings file's other
  refusals are answered as for `plugin.grant`. Nothing answers or records the value: the answer names the keys that hold
  one, and each change of what the plugin reads is journaled as `plugin_config_updated`, which names the setting the
  manifest declares, whether a destination shaped the key written and whether a value was held before and after, never
  the value, its size or its hash, and never the key a destination shaped ([docs/plugins.md](plugins.md), §4).
- `plugin.validate`: holds one package, in a folder of this machine, to the checks a reload makes, and hashes it, for an
  author before the package is placed or submitted. It loads nothing: the snapshot, the last reload's report and the
  journal stay as they were, nothing is written and no program is started — the version command a reload runs for a
  granted program is not run, so `version` stays null in what it answers. Takes `path`, an absolute path to the
  package's folder, named exactly as the plugin's id, as a package in the plugins directory is; the name is compared as
  it is on disk, as a reload reads it, so on a file system that ignores case the path may spell it in any case. A
  package that passes is answered `200` as `plugin.list` shows a plugin — its `root` the folder named, its `digest`,
  `status` `valid` or `unavailable`, and its `problems` — and one that does not is refused `409` `plugin_invalid`, each
  detail located as a reload locates it (`<folder>/plugin.yaml#<place>`) and either a problem a reload gives the package,
  in the reload's own words, or one of the validation's own refusals below, which are stricter than a reload's because a
  validation reads a folder anyone who may ask named: a reload of the same package refuses none of them. A folder with no
  `plugin.yaml` is refused so with `manifest_missing`. The path is refused `validation_failed` on `path`: `not_absolute`
  where it is not absolute; `not_found` where no folder is there; and `not_allowed` for a folder on a share, on Windows,
  spelt as one, on a drive mapped to one, or reached through a link that leads to one, which is read part by part from
  the top for where it leads and never followed before it is judged (elsewhere no path names a share, and a share is
  read as the folder it is mounted at), the home directory, a folder holding it, the top of a drive, the data directory,
  a folder holding it, or a folder inside the data directory that is not below its plugins directory (the plugins
  directory itself is refused), each compared where the path leads; the sentence never says the path back. `not_found`
  is answered before the places are compared, as `project.link` answers it, so it says whether a folder is there to any
  caller of the API; a share, on Windows, is refused `not_allowed` before even that. The validation's own
  refusals: inside the folder, a link, a junction or another reparse point is refused `package_unreadable` where the
  walk meets it, `plugin.yaml` among them, and never followed; a name that starts with a dot is neither entered nor
  counted; the walk stops at the first folder past 1024 (`package_too_large`), as at the first file past 1024 and the
  first byte past 16 MiB, where a reload stops too; a `plugin.yaml` over 1 MiB is refused by its size before it is read;
  and an entry module with a segment that starts with a dot is refused `field_invalid` where the manifest names it, since the
  digest leaves such a name out and the code that ran would not be the code that was hashed — the entry module is looked
  for among the files the walk found, never on disk. A file with no bytes is never opened, and every other is read only
  up to the length the walk saw. A hard link is a file to every system and is read as one, so the problems may name the
  keys of a file one leads to, never more of it than the manifest's checks name. A request from inside a run is answered
  as any other.
  `jason plugin validate <dir>` sends it, and `jason plugin submit <dir>` asks it before it opens the submission form.

### `ui`

- `ui.open`: mints a single-use ticket good for 60 seconds, which a page trades for a UI token.
- `ui.tokens`: each pairing, with who paired and when, and when it was last used.
- `ui.revoke`: revokes a UI token, which the runtime accepts as a bearer until then.

### `route`

- `route.resolve`: what would perform this operation for this campaign, and, when the route cannot be run, why not.
  Takes the `channel` a call of the operation names for its route, and answers it back: the plugin that call reaches,
  which may be a channel route (`scope` `campaign_channel` or `global_channel`). A channel the operation's document does
  not let a route name, or a blank one, is refused `validation_failed` on `channel`.
- `route.list`: every route, or the global set plus one campaign's. The global set and each campaign answer `channels`
  beside `operations`: operation, then channel, then the route.
- `route.set`: sends one campaign's work, or one of its operations, or one channel of an operation, to a plugin.
- `route.unset`: takes one campaign route away: the default, an operation's own route, or with `channel` that channel's.

  Either is refused `409` with the code `route_orphans_search`, and changes nothing, when it would take the last of the
  search's campaign's routes and the global ones naming the plugin and account a search still followed ran under away
  from it: its reads and its stop would have nowhere to go. Each detail names one such search and says what to do: stop the search, or let it end, then change the route
  ([docs/routing.md](routing.md), §6).

  Either is refused `409` with the code `route_orphans_send`, the same way, when it would take the last of the send's
  campaign's routes and the global ones naming the plugin and account a send ran under away from it while the provider
  still holds it for a moment to come and its result says it can be cancelled, until a cancel or a status read of it
  says the provider holds it no longer: its cancel and its status read would have nowhere to go. The message counts the
  sends; each detail covers one campaign's sends at one account and says how many there are, their work items, the
  latest moment among them and what to do: cancel them, or change the route after that moment
  ([docs/routing.md](routing.md), §6).

  Either takes `scope`, `campaign` when it is left out, or `global`: with `global` and no `campaign_id`, which is then
  refused `validation_failed` as `not_allowed`, the route is every campaign's that has no route of its own; a request
  from inside a run, which carries `Jason-Attempt`, is refused it `403` `decided_inside_a_run`. The runtime
  writes it into `settings.json`, keeping every byte of the file it does not own, and runs the plugin reload in the same
  act, so the answer is the routes the reload froze. A reload that refuses puts the file back and is answered as a
  campaign's route write is where only the route stood in the way — `route_orphans_search` or `route_orphans_send`, as
  above — and otherwise as `plugin_reload_rejected` with the same details as `plugin.reload`'s, its message rewritten to
  say the route was not written ("The plugins were not loaded again: N problem(s), so the route was not written: …",
  ending with what became of the file); either way one more detail under the field `settings.json` says whether the file
  was put back, `settings_file_put_back` or `settings_file_not_put_back`. A binding the file would read back as something else is refused `validation_failed` on
  `binding` as `not_representable_globally`. Nothing is written, and the answer is `409`, where the file does not parse
  (`settings_file_unreadable`, by line and byte), says the setting in a way the writer cannot change alone
  (`settings_file_not_editable`), kept changing while it was written (`settings_file_changed`, retryable), is held open
  by another program (`settings_file_busy`, retryable), cannot be written — it or its folder is read-only, or the disk is
  full — (`settings_file_not_writable`), or where a `JASON_` environment variable sets the setting (`setting_shadowed`)
  ([docs/routing.md](routing.md), §3).

### `operation`

- `operation.describe`: what a canonical operation takes for a campaign — its argument schema and, for one that carries
  an audience's definition, the schema the plugin the campaign's route names declares for it, with that schema's keys.
  The route is resolved now and held to the route's half of the claim; nothing is invoked. Takes the `channel` a call
  names for its route, for the operations a route can name a channel of, and describes the plugin that channel goes to.

### `suppression`

- `suppression.add`: adds to the do-not-contact list, global across campaigns and scoped to one channel; an existing
  pair answers with the entry already there. One entry stops one value of one channel: one email address, one phone
  number, one profile. A whole domain is not something the register holds. A channel that is none of `email`, `phone`,
  `whatsapp` and `linkedin`, and that no contact here has, is refused at `channel` with the code `unknown`, since an
  entry there would stop nobody; a pair the register already holds is still answered. Where the channel is a contact's
  own, the contact comes first. An email address is one entry whatever its case and whatever invisible characters were
  pasted along with it (`contact.create` above). A value the channel's rule refuses is refused here too, but for one a
  contact here still holds as exactly that text, stored before the rule refused it: it is taken as it stands, and
  `suppression.list` answers for it.
  **`read` names the pair in place of `channel` and `value`**: the address a reply came from, by the `wi_` id of the
  read of its conversation, as `contact.list` (above) takes it and refused with the same codes. The read may be of any
  campaign, since the list is the installation's. From there on the add is the same: a pair already there is answered,
  and on `email` a text the rule refuses is taken as it stands where a contact here holds exactly that; on another
  channel that text may be a name, so it is not. `read` beside `channel` or `value` is a 400 at `read` (`conflict`).
  `jason suppression add --read` sends it.
  The runtime adds entries of its own, and none of them is refused so: an `opt_out` verdict
  (`reply.record` above) puts every value of the contact on the list, written by `system:opt_out` with the verdict's id
  in the reason; a read of a send that says the email bounced hard, or with no kind
  ([the read's contract](contracts/operations/message.status.md)), puts the contact's email on it, written by
  `system:bounce` with the bounce line's id in the reason.
- `suppression.remove`: lifts a suppression; the reason is mandatory. The entry is named by its `channel` and its
  `value`, or alone by `entry_id`, the `sup_` id `suppression.list` gives it, which `jason suppression remove --entry`
  sends. `entry_id` beside either of the two is a 400 at `entry_id` (`conflict`). An id no entry has is a 404
  `suppression_not_found`, where a value the list does not hold is answered with `removed` false. Named either way, the
  answer and the journal's line are the same. It lifts that one entry: a contact an opt-out
  verdict stands for is still refused by the claim's `opted_out` lock, which only a person's own later verdict on that
  reply lifts: recorded under their name, outside any run, saying what the reply is other than an opt-out. A list from
  0.53.0 or before may hold one email address twice, one of them stored with invisible characters: the two read the same,
  and the one left still stops the address, so lift both, each by its id.
- `suppression.list`: the do-not-contact list. From inside a run an entry whose value is not written plainly says
  `not_shown` in its place ([above](#how-a-program-authorises)), and its `id` names it; the stored entry is whole.

### `events`

- `events.sources`: every account that has a source, a page at a time, in the order each was first bound.
- `events.backfill`: asks for a span of an account to be read again.
- `events.signal`: asks for an account to be read sooner.

### `subscription`

- `subscription.list`: every journal kind a plugin of the active load subscribes to, a page at a time in kind order:
  its chain in order, the line its cursor stands after, its newest line, how many of its lines are due, the members
  that keep its chain from starting, the chain in flight, and, while the kind rests after a turn that could not finish
  for a reason of the runtime's own, the moment it is offered again, as `rest_until`. That is not `in_flight.retry_at`,
  a handler's own retry within a chain, and a restart forgets a rest, so `rest_until` is null after one.
- `subscription.runs`: the records of one kind's chains, newest first: each handler's outcome, how the chain ended, and
  the envelope the last handler that succeeded returned. A chain in which any handler failed is `failed`, and its `failure`
  is the first one; `handlers` says which others failed or succeeded.
- `subscription.rewind`: a person moves a kind's cursor back, to just before a line of the kind or to just before the
  first line written at or after a moment, so the chain hands those lines to its plugins again; never forward, and each
  rewind is a `subscription_cursor_rewound` line. A line is stamped before it is saved, so a line stamped before the
  moment but saved after one at it is handed again too: a rewind may repeat a line and never skips one. A rewind is a
  person's word, refused from inside a run before its actor is read.

### `feedback`

- `feedback.preview`: composes one item a person wants to send the team that makes Jason, masks it and answers it as it
  would go, sending nothing and recording nothing. The request is `kind` (`problem`, `idea` or `question`), `title`,
  `text`, and where they are stated the person's own `words`, quoted under the text, and the agent `host` the person
  works in, one of `claude_code`, `codex`, `copilot_cli`, `cursor_cli`, `gemini_cli` and `antigravity_cli`; any other is
  refused as `host` `enum`, naming those words and never the value given. The masking replaces this machine's and
  account's directories and names of three characters or more (one that is a word Jason's own output uses, such as
  `jason`, `user` or `data`, only inside one of those directories), also as JSON writes them, each contact's first, last
  and whole name, company and ways to be reached (`Contact-N`, `Company-N`, the same throughout one item), anybody
  else's email and LinkedIn addresses (an email's plus sign, apostrophe, ampersand or backtick also as JSON writes them:
  `\u002B`, `\u0027`), and phone numbers in international or North American form, in any script's digits and with a dash
  between their groups too, or a slash where the number begins with a plus or with an area code in brackets, and secrets
  by their shape, by their name (the value after an English name for one, such as `token:` or `--password`, a slot
  nested in another, as YAML writes it, read for its own, and, where that value is no key (a user's name, an address),
  the word after it on the same line if it looks like one: `auth: jane Winter2024!`), and, where the installation holds
  them for its plugins, under `Plugins:Config` and in the variables granted to them, as they are, each of eight
  characters or more. Jason's own ids, codes, commands and versions stay, but a value the installation holds is masked
  as a secret wherever it stands, inside a longer id or command too, and in a secret's place the word after a first
  value that is no key goes as a secret if it looks like one, whatever it is: `token: expired cmp_…` is sent as `token:
  expired [secret]`, and, where the account's name is `rilo`, `token: rilo v0.53.0` as `token: <user> [secret]`. A
  contact's names and company are found in any case, with or without accents in the list or the text (`Jose Garcia` for
  José García, `Strauss` for Strauß), as JSON writes them, with ', ’, ‘ or ʼ for an apostrophe, and a whole name in
  Chinese, Japanese or Korean joined, in either order; but each word of a company's name of three letters or more is
  found alone too, unless it only says what kind of company it is, but only as the contact list spells it and
  capitalised; so is a name, or a company of one word, that is an everyday word (Grant, Will, Frost), and a name or a
  company of two letters (To, An, HP); a name that is an everyday word once its accents are dropped (Saïd) is found with
  its accents in any case, and without them only as an everyday word is; and a name whose words are all under three
  letters keeps its accents. A company whose name beside its legal form is one word, with a hyphen, an apostrophe or a
  dot in it or none (Google LLC, Stripe, Inc., Coca-Cola Ltd), is found by that word as a company of one word is. A word
  that says what kind of company it is still counts as a word of the name, so `acme` stays beside a contact at Acme
  Labs, and is never that one word, so `the group said` stays beside a contact at Group Inc. A contact's number is found
  in any form it is commonly written, nationally too where eight digits or more are left. Masking is best effort, not a
  guarantee (a nickname or a misspelling is not found, for one): the preview shows the item exactly as it would go, so
  the person reads it before sending. The words Jason, Claude and Reply, however capitalised, are never masked alone: a
  contact Jason Pike is masked as Jason Pike or Pike, and a company called Reply not at all. After masking the runtime
  adds a line of facts: its version, the system, the plugin and its version, and the host. The answer is the item as the
  plugin would be handed it (`kind`, `title`, `description`), how many places of each kind were masked, the facts, the
  account it would go under and every other it could, a `mark`, `expires_at`, a day later, and the item's `files` with
  `files_masked`.
  The title is at most 255 characters once masked and the description 8000, counted in UTF-16 units, so an emoji is
  two; a title of more than 1020 as written, or a text and words of more than 32000 together, is refused before it is
  masked. The masked title, text and words are read once more before a mark is given, and an item that still holds what
  masking takes out is `feedback_unmasked`, with no mark. That reading leaves out the marks masking wrote and reads
  across a contact's or a company's mark, so a few items masking left whole are refused: a name masking keeps word by
  word (two everyday words, a company's words, a name of two letters) with another contact's name masked between its
  words, and a contact's name or company standing first in a secret's place, where the reading takes the word after
  the next one as the secret: `OAuth: Google expired 2026-11-02T14:21:07Z` beside a contact at Google. The facts are
  not read: they are Jason's own, the host one of those fixed words, so nothing of that line is the agent's free text.
  The account is the global default route's where its plugin sends feedback, else the first a route binds at one that
  does; `plugin` and `binding` name another of them, and one no route binds at such a plugin is
  `feedback_account_unknown`. With none, `account` is null and `hand_over` says where the person posts the item
  themselves, and that the place is public; for an item with files, its `notes` say too that the files were never
  masked, that each is read before it is added there, and that a file `jason doctor --include-journal` wrote is never
  added. `hand_over` is
  `{"reason", "title", "description", "place", "link", "public", "asks_for_doctor_file", "notes"}`: why the item is
  handed over, `no_account` at a preview, and at a send also `refused`, `requester_unresolved` or `send_failed`, where
  the provider refused the person, could not take the account as the one who asks, or failed without making a request;
  the item's title and description as they would have gone; the place, `problem_form` for a problem, whose link fills in
  the version and the system, or `discussions` for an idea or a question; the link to open; `public`, always `true`;
  whether the place asks for the file `jason doctor` writes without the journal's entries; and the notes, what the
  person is told about the place, a sentence each.
  `files` names up to ten files that go with the item, each by its absolute path, in the order given: a file of 1 byte
  to 25 MB this account can see. A relative path, one that is not there, a folder, an empty file, one over 25 MB and the
  same file twice are refused as `files[N]` `not_absolute`, `not_found`, `not_a_file`, `empty`, `too_large` and
  `duplicate`, and more than ten as `files` `too_many`, each naming the file's base name and never its folder. The
  runtime reads what the file system says of a file, its kind and its size, following a link to what it names, and never
  opens, copies or masks one. The answer lists each by `name` and `size`, and `files_masked`, `false`, says that they go
  as they are, unmasked; with no file, `files` is empty and `files_masked` null.
- `feedback.send`: a person's word that the item a preview showed goes, named by its `mark`. The request is `mark`,
  `actor` and an optional `reason`. It hands the plugin exactly the previewed title and description, the files the
  preview listed, and a key the provider makes one request by: a digest of the kind, the title and the description, in
  lowercase hex, the same for every preview of the same item. It answers
  `{"mark", "outcome", "request", "account", "hand_over", "files"}`:
  `sent`, with the request the provider made, which its email to the person names, and one `feedback_sent` line that
  holds the words' sizes and digests and never the words; or `handed_over`, where there is no account, or the provider
  refused the person or failed without making a request. `files` says of each file, by `name` and `size`, its
  `outcome`: `attached` to the request, `not_attached`, or `unknown` where no answer says: a request made is `sent`
  whatever became of its files, and a file that did not go never makes the request again; a hand-over lists each
  `not_attached`, for the person to add to the place. The plugin has five minutes, of which the call that makes the request
  takes at most one and the files the rest, so a send with files may take minutes. A send runs to its end when its caller
  gives up, and a repeat of a mark that made a request is answered with it again and makes no second one. Each file is
  read again before the plugin is invoked: one that is gone, is no longer a file or has another size is
  `feedback_file_changed`, `409`, and nothing is sent; the person previews the item again. A mark no preview of this runtime made, one past its day, or one
  that made no request and was pushed out, the oldest of those, by a preview that came while 64 were held, is `feedback_preview_unknown`; a mark whose send made a request, or may
  have made one, is kept for its whole day, however many previews come after it; one whose request may have been made is `feedback_outcome_unknown`: the runtime never sends that mark again, and the
  caller does not preview the same item again to send it, which may make a second request; if the first was made, its
  answer comes by the provider's email. A provider's limit or
  throttle is `429` and retryable. An actor not `human` is refused with `feedback_not_human`, no named person with
  `actor_required`, and a request from inside a run `403` `decided_inside_a_run`. [`docs/plugins.md`](plugins.md),
  "Sending a person's feedback", is the plugin's half.

## What a program can read

- **Campaigns**: `campaign.list` and `campaign.get`; `campaign.summary` for counts, `campaign.activity` and
  `campaign.activity_by_period` for what happened over a span; `campaign.list_contacts` for who is in one; each of the
  four for one audience's people alone with `audience`; `campaign.audience` for where the campaign's audience stands.
- **People**: `contact.list` and `contact.get`, with a contact's channels and custom fields; `contact.threads` and
  `contact.thread` for their conversations, read from the provider when asked and kept nowhere.
- **Work**: `workitem.list`, `workitem.get` and `workitem.count`.
- **Replies judged**: `reply.count`, the verdicts roles recorded on replies, counted by category over a window.
- **What waits for a person**: `approval.list` and `approval.get` for work that reaches a real person and waits for a
  person's approval, `decision.list` and `decision.get` for the questions roles have asked.
- **Blocks**: `block.list` and `block.get`, for what a provider said it refuses until a person clears the cause.
- **Events**: `events.sources`, for every account whose events the runtime reads and how far that reading has got.
- **Subscriptions**: `subscription.list`, for every subscribed journal kind, where its cursor stands, what keeps its
  chain from starting and until when it rests, and `subscription.runs`, for the record of a kind's chains, newest first, each with the envelope
  it ended with: a read the run token opens and no grant does.
- **The journal**: `journal.list`, the record of what happened in each campaign, to its people and to its work, one
  line at a time, each with a `kind`, the actor, the time, and what changed. It is append-only: no operation changes
  or removes a line, so a line read once stays read. `journal.list` answers the newest line first, and its cursor pages
  back toward older ones; it narrows by `campaign_id`, `contact_id`, `work_item_id`, `kind` or `kinds`, and by `since`,
  which keeps the lines at or after a moment. A line carries the moment it was written, which can come before the
  moment it can be read. So a program that runs on its own timer reads with `since` set a minute before its last
  read, pages until `next_cursor` is `null`, and skips the ids it has already handled.
  `journal.kinds` says what each kind the runtime writes itself means: every kind it reserves, in kind order, as its
  document under [`contracts/journal/`](contracts/journal) publishes it — the release that first wrote it, the one
  sentence of what a line records, whether a plugin may subscribe to it, the entities a line names and where, each place
  a list of JSON pointers into the line as `journal.list` answers it, the release each later field arrived in, and the
  schema of the line's `key`, `old` and `new`. A kind a person or an agent appends is not among them.

## Following the journal as it is written

`journal.list` answers what has been written. A program that wants each line as it is written opens the journal's
stream instead, `GET /v1/journal.stream`: the one route under `/v1/` that is not a `POST`, because a WebSocket is
opened by a `GET` that asks to upgrade, and that is the protocol's, not a choice. `jason journal watch` is the stream on
the command line, one to one: it prints each line as it arrives, compact JSON or rendered under `--human`, until it is
interrupted.

- **The upgrade** offers the subprotocol `jason.journal.v1`, which names the form of the frames, and the runtime answers
  with that one and no other. A request that is not an upgrade, or that does not offer `jason.journal.v1`, is answered
  `400` with the code `websocket_required`, in the API's error shape.
- **The token** goes in the `Authorization: Bearer` header, as on every operation. A browser's WebSocket cannot set a
  header, so on this route, and on no other, the token may instead come as one more subprotocol the upgrade offers,
  `jason.bearer.<token>`; the runtime never answers with it, and never writes it to a log. Either the capability token
  or a paired page's UI token opens the stream. Any other upgrade is refused before it becomes a WebSocket: `401`
  with no token, or an unknown or revoked one, and `403` with the code `operation_not_granted` with a plugin handler's
  capability in the header, which opens its own operations alone. A `jason.bearer.` subprotocol sent to any other route
  counts for nothing: without the header, that request is answered `401` too.
- **Where it starts**: without `after`, with the next line committed after the stream opens. With `after=<id>`, the id
  of the last line you have — the `id` every frame and every `journal.list` line carries, `jrn_` and its ULID — it
  sends every line committed after that one, in the order they were committed. A line's id is made before its write
  waits for the database, so a line can be committed after one whose id is newer: a program that resumes from the
  newest id `journal.list` showed it may be sent a line it already has once more, and never misses one, so it drops a
  line whose `id` it already has. An `after` that is not a line's id, or names no line, is answered `400` with the code
  `validation_failed` before the upgrade, naming the field `after`. The stream never takes `journal.list`'s cursor.
- **Each line is one text frame**, the line exactly as `journal.list` answers it, and the lines come oldest first. The
  stream sends nothing else, and reads nothing from the program but its close.
- **How soon**: the runtime looks for new lines every second, up to 200 at a time, and looks again at once when a look
  finds that many. The stream only reads: each look is a read of its own, and nothing stays open between two of them.
- **How it ends**: the program closes it, and the runtime answers `1000`. The runtime closes it with `1008` and the reason
  `revoked` when the UI token that opened it is revoked, at its next look, and with `1001` when the runtime stops,
  before the stop completes; a reader that has stopped taking frames is cut without a close, at the stop or once a
  frame has waited 30 seconds for it, so an open stream never holds a stop. A revoked or unknown token is refused `401`
  at the upgrade and never opens one. The capability token changes at every start, so a program that follows the
  journal across a restart reads the descriptor again and opens the stream with `after` set to the last line it has.

## What a program can write so its result comes back as a fact

- **A contact's custom fields**, through `contact.update` with `custom`. `custom` is replaced whole and the last write
  wins, so a program reads the contact, adds or changes its own fields in the object, and sends the whole object back.
- **A line in a campaign's journal**, through `journal.append`: a `kind` of the program's own — a lowercase letter, then
  lowercase letters, digits or underscores, up to 64 characters — and an optional `key` and `new` value. A kind the
  runtime writes itself is refused, and the runtime's kinds grow with its releases, so a program gives its kinds a
  prefix of its own.
- **An effect performed outside Jason**, through `report.submit`, when something was sent, enrolled or replied by hand
  or through another tool and Jason should know. The report is kept as the claim it is; what it carries is in
  [the reporting skill](../skills/runtime/reporting-outside-effects/SKILL.md).
- **A decision in a person's name**: `approval.approve`, `approval.reject`, `approval.set_standing`,
  `approval.unset_standing`, `decision.answer`, `preference.set`, `preference.unset` and `campaign.set_send_mode`. Each
  needs an `actor` of type `human` that names the person, and each is refused for any other type. The runtime cannot
  tell a person from a program that holds the token, so a program records only what a person decided
  ([the approvals skill](../skills/runtime/approvals-and-questions/SKILL.md)). A request to any of them that
  carries `Jason-Attempt`, as `jason` sends from inside a run, is answered `403` `decided_inside_a_run` whatever person
  it names, and changes nothing: a person's word is given outside any run. A preference is refused there for every key,
  since no person is in a run to state one. That is a higher bar, not a
  boundary: a run that dropped the header and named a person would not be told apart.
  `campaign.start` is refused there the same way, whatever actor it names, though it takes any actor outside a run: a
  role may pause a campaign, and only a person, or their own session on their word, starts or resumes one. So is
  `launches.lift`, which needs a person by name: a run that lifted the daily limits would let every role in every
  campaign past them for the rest of the day on no person's word. So is `campaign.review`, which needs a person by name
  too: a run that asked a campaign's manager for a review would launch a check-in on no person's word, and a check-in
  that asked for its own successor would review for ever. So are `block.clear` and `subscription.rewind`, which need a
  person by name as well: a clear is the person's word that a provider's block's cause is gone, after which the work it
  held runs again, and a rewind hands a plugin again what it was already handed. So is `feedback.send`, which takes a
  person: an item goes to the team that makes Jason under the person's own account, and only once they have read it.
  Outside a run, `jason feedback send` given no `--actor` names the operating system account's user, as the CLI's
  default actor does; inside one it is refused whatever it names. So is `notification.test`, though it
  takes any actor outside a run, as `campaign.start` does: a test is the person's own check of a channel, and a run
  that sent one would page the person.
- **Work**: `workitem.create`, with `kind` `ai_role` for a role's work or `provider_op` for an operation a plugin
  performs, its arguments in the context's `input` and checked against the operation's contract
  ([docs/contracts/](contracts/README.md)). Work that reaches a real person waits for a person's approval, however it
  was created, unless a person's standing approval covers it: a drafted reply that names, under `reply_verdict`, the
  verdict it answers. A search, which spends, waits the same way unless the campaign's allowance covers it.
- **A verdict on a reply**, through `reply.record`: what kind of reply it is, how sure the role is, what it decided to
  do and which goal that steers to, and, in the runtime's own words, whether it is a person's answer, an automatic
  reply, a bounce or an opt-out, kept as the line `reply_classified`, which `journal.append` refuses to anyone else.
- **A nudge**: `events.signal` asks the runtime to read one account's events sooner, for a program that receives a
  provider's webhooks. It names the account by its id from `events.sources` and carries nothing the webhook said;
  what is read is what the account's own read finds.

## Where a program's own pages can live

The runtime serves one build of the UI under `/ui/` at its address: the one in `ui/custom/` under the data directory when
that directory holds a build, else the release's own in `ui/default/`. A build is an `index.html` and, beside it, a
`manifest.json` that holds exactly `version` and `api_version`: the build's version and the API version it was built
for. A manifest with any other member makes the directory not a build, and the release's UI is served instead.

The runtime serves files of these kinds and no other: `.html`, `.js`, `.css`, `.json`, `.map`, `.svg`, `.png`, `.ico`,
`.woff2`, `.woff` and `.txt` — pages, scripts, styles, data, source maps, SVG, PNG and ICO images, WOFF and WOFF2
fonts, and plain text, each by the exact name its directory holds. Every answer to a GET carries
`Content-Security-Policy: default-src 'self'; frame-ancestors 'none'; base-uri 'none'`, but under `/ui/sealed/`,
where a build keeps content the UI does not trust and every answer carries a policy that leaves it unable to act
([docs/ui.md](ui.md), "Files the UI does not trust"); and the runtime reads the directory at every request, so a build
placed there is served at once and deleting it brings the release's back.

A build in `ui/custom/` is served instead of the release's UI, not beside it, to Jason Desktop's window too, which then
draws it in place of the release's. Its pages pair as the release's do. The
link `jason ui pair` prints carries a ticket, good for 60 seconds and for one use. The page trades it at
`POST /ui/session`, with the body `{"ticket":"…"}` and the runtime's own address as its `Origin`, and is answered with
a UI token and the token's id; it presents that token as a bearer from then on
([docs/ui.md](ui.md#a-web-interface-of-your-own)).

## What is stable

`/v1/` is the only version, and it holds the operations listed above. Within a version the runtime changes the API by
adding to it: an operation, a field, a section of an answer. Jason is in alpha, and what it does still changes from one
release to the next ([README](../README.md)); what a release changes is in its notes.

What is not open in this version:

- **No push.** The runtime pushes nothing to a program: no webhooks or streams, and a program asks.
  The plugins it hands journal lines to by subscription are its own children (`docs/plugins.md` §16), not programs it
  pushes to. The only programs it starts are its plugins and the roles it launches for work (`role.add`).
- **No remote access.** The API answers on `127.0.0.1` alone, and nothing reaches it from another machine.
- **No users.** One runtime serves the one account that owns the installation, and every caller acts with that
  account's authority.
- **No scoped token.** There is no token narrower than the capability token: none read-only, none for one campaign,
  none for one program. A paired page's token is no narrower either, and unlike the capability token it is kept
  across restarts until `ui.revoke` revokes it.
