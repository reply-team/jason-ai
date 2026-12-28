# Events

A provider knows things Jason was not there for: somebody replied, an invitation was accepted, a message bounced, a
sequence sent its next step. The events family is how Jason comes to know them — by reading each account a route binds,
a page at a time, from the point the plugin's own cursor names — and how what it read reaches a campaign: as a line in
that campaign's chronicle, which, for anything but a send, wakes its manager like a failed item or an answered question
does ([campaign manager](campaign-manager.md)).

Nothing here reads meaning. An event is identifiers, moments and the provider's own flags; which campaigns it concerns
is decided by the identifiers the campaigns' own operations pinned — the provider campaign first, the person where that
finds no campaign and the event is not a send — and what it calls for is the manager's.

This page is the contract for reading an account, the events store and the lines it writes, a span read again on a
person's request, and the record of the accounts. What a plugin author implements is
[`events.read`](contracts/events/events.read.md).

## 1. The contract

`events.read` is a family of its own beside the canonical operations and the delivery contract
([contracts](contracts/README.md)): a read of an account belongs to no campaign, so no work item names it, no route
carries it and no approval applies to it. A provider plugin declares that it reads its accounts' events in its manifest,
`contracts.events: [1]`, beside `contracts.operations`; a notification plugin that declares it is refused as
`events_not_allowed` ([plugins](plugins.md)). The invocation carries the binding that says which account, and nothing
about a campaign.

A read starts from a cursor the plugin returned, or by date — `since`, with an optional `until` — and answers a page of
at most 100 events, the cursor to read on from, and whether more follow now. A child is given 60 seconds for a page.

| Kind | Identifiers | The provider's flags |
|---|---|---|
| `thread_moved` | `thread`, `contact`, `campaign` | `moved_by`, `channel`, `unread`, `has_meeting_intent` |
| `reply_detected` | `contact`, `campaign`, `thread` | `channel` |
| `invitation_accepted` | `contact`, `campaign`, `account` | — |
| `bounce` | `contact`, `campaign`, `message` | `bounce` |
| `message_sent` | `contact`, `campaign`, `thread`, `message` | `channel` |

`message_sent` is a message the account sent to a person — by Jason, a sequence or a person in the provider's own
screens, which the provider does not tell apart — named by the person, always, and the provider campaign it belongs to,
the thread and the message where the provider names them. `moved_by` is the provider's own word for who moved a thread:
`other_side`, `account` — a message sent as the account, Jason's own replies among them, which the contract asks to be
reported as the `message_sent` it is — `provider`, a change with no message such as a category or the read flag, or
`null` where the provider cannot say. Every kind is a closed object, so a subject, a preview or a name is refused with the
whole page, and so is an identifier with a space in it.

A failure carries one of `events_unreachable` (transient), `events_unauthorized`, `events_unsupported` and
`events_cursor_unknown` (permanent). A read changes nothing at a provider, so reading again is always safe.

**The cursor is the plugin's.** A cursor is 1 to 2048 printable ASCII characters with no space. The runtime stores it as
it came, beside the account it was read from, hands it back unchanged, compares it only to know that nobody moved it
meanwhile, and never parses, logs, answers or journals it.

**A read pins nothing.** An answer that carries identifiers beside its result is refused: a pin is written by an
operation's answer and by nothing else ([routing](routing.md) §11), and the store only finds them.

## 2. The store

Three tables, in the runtime's own database.

- **`event_sources`** — one row for each account a read hangs on: a plugin and the identity of a binding a route names
  for it, the `sha256:` of the binding's canonical form ([routing](routing.md) §10), or `none` for a route that names
  no binding. The row holds the cursor the plugin last returned and when it was stored. The binding's value is the
  route's, read from the active snapshot at each read; a source whose binding leaves every route keeps its row and its
  cursor. Two bindings that name one account are two sources.
- **`events`** — every event a read stored, as the contract's output schema accepted it: its kind, when it happened,
  when it was stored, which read stored it, the contact the provider's identifier of a person names, where it names one
  (section 3), and its key.
- **`event_attributions`** — which campaigns an event concerns, one row each, with the rule that found it. An event may
  concern several.

**Kept whole.** The store is append-only three times over, as the journal is: no operation of the Runtime API changes
or removes an event; the runtime refuses to before the database is reached; and the triggers `events_no_update`,
`events_no_delete`, `event_attributions_no_update` and `event_attributions_no_delete` refuse a raw statement that tries.
An event that reaches no campaign by either rule (section 3) is kept, concerning nobody. Nothing re-attributes an event
later: which campaigns it concerns is decided once, when it is stored, by the pins and the memberships as they stood
then — as a campaign linked late is read by the inbound read only from then ([inbound sync](inbound-sync.md) §5), and a
person who joins a campaign after an event was stored never brings that event to it.

**Each event once.** An event's key is the `sha256:` of the plugin, the kind, the identifiers the kind names and the
moment it happened, and for a moved thread who moved it: the provider setting a category as a reply arrives, at the same
moment, is a move of its own, and the other side's reply is still said. It is the plugin's key, not the account's, so
two sources reading one account store each event once. A page read again — after a crash, or a range read again on a
person's request — stores nothing it already holds: the keys are read first, and the store's unique index refuses the
rest. The provider's own event id is kept with the event and is not part of its key.

**A page lands whole, or not at all.** The events a page adds, their attributions, the lines they say and the cursor the
page returned are written in one transaction, and the cursor moves only from the cursor the source held when the read
began. A page that does not land leaves the cursor where it was, and the next read asks for the same events again.

## 3. Which campaigns an event concerns

Two rules, asked in this order; the first that finds a campaign decides alone.

1. **`campaign_pin`.** An event reaches a campaign by the provider's campaign identifier it names, when exactly one
   campaign that is not archived holds that identifier pinned at the event's own plugin.
2. **`contact_pin`.** Otherwise — the event names no provider campaign, or no campaign that is not archived holds it, or
   more than one does — it reaches every campaign that is not archived and holds, as a local member, the contact the
   event's contact identifier names at that plugin. A local member is any membership but `excluded`, so a paused or
   finished one counts; an archived contact is a member of nothing here, and an event still names them.

An event that finds a campaign by neither concerns nobody: nothing else counts, not a route to the plugin, not a tag,
not a name. A value kept only as a divergence beside a pin is not a pin, and an identifier that names nobody reaches no
campaign by the person either.

**Whom an identifier names.** The one contact pinned with it at the plugin, on any channel. One person may be two
contacts here, imported twice for example, and both linked to one record at the provider. On an email thread, contacts
pinned with one identifier are taken for one person when every one of them, an archived one included, would be written to
at one email address, compared as the do-not-contact list compares addresses. The identifier then names one of them, in
this order:

1. one that is not archived;
2. then, outside a sequence, a member of an active campaign that already holds the thread as its own and is told of the
   message: one from no earlier than its first event and their joining it;
3. then a member of the campaign whose sequence the reply is in;
4. then one to whom exactly one campaign had written, where that campaign is active and they are a member of it;
5. then a member of any campaign that is not archived;
6. then the one made first.

The campaign whose sequence a reply is in is the one the first rule above finds, or the one whose threads the inbound read
lists; a reply outside a sequence has none. What makes a thread a campaign's own, and what counts as having written, is
what `campaign_own` asks below (section 4): written is a message, an invitation or an answer of a campaign that is not
archived, which succeeded through the plugin at or before the event's own moment. A member is a local one, as in the
second rule above. So whichever read finds a move names the same contact, and a letter sent after the move changes
nothing. The next reply may be the other's, once one of the two is archived, joins a campaign or leaves one, or once a
campaign is paused or live again; and, in a thread no campaign holds yet, once one of the two is written to by another.
Where two addresses differ, or one of the contacts has no email, or has as its email a text the runtime would not store as
one today, the identifier names nobody.

On LinkedIn, or on a channel the provider calls `other`, an identifier several contacts are pinned with names nobody:
their address says nothing of who wrote there, and the one it would name may hold no profile, or another person's. A
bounce says no channel and is an email's; an accepted invitation says none either, and there it names nobody.

The address is all that is compared, so two people who share a mailbox, `info@` say, are taken for one. A reply of either
is given to one of them, and a stop recorded for that one alone refuses them on every channel and leaves the other open
on LinkedIn, whoever of the two asked. The responder's skill has it record the stop for every contact of the address.

What follows is the named contact's alone. Only their line pauses, a bounce is looked for among the letters to them, and
a campaign's numbers count the two as two people. A reply in a sequence is heard by the campaign that runs it whichever of
the two it names, so its own member comes first, and a letter it holds for them waits. Outside a sequence, by the second
rule, a reply is heard where the one named is a member, and only letters to the one named count for `campaign_own`
(section 4), so the order asks for a contact whose own campaign's responder the reply wakes. A thread an active campaign
holds as its own stays with that campaign, whoever has written to either since; where both are members of it, the rest
of the order names one. In a thread no campaign
holds yet, where an active campaign each had written to the two, the reply is heard by the campaign of the one made first,
and the other hears nothing, even of an answer to its own letter; where neither had one active campaign that wrote to them
and holds them, the reply is left to the manager of each campaign that holds the one named. Archive the one named, or take
it out of its campaigns, and the next reply is the other's, if a campaign holds them.

Known limits:

- On LinkedIn a reply of a person who is two contacts linked to one record, a request to stop included, reaches neither.
- Where the address of one of the two is changed or taken off after both were linked to one record, an answer outside a
  sequence is heard by no campaign, and a stop in it is not recorded: archive the duplicate instead.
- Where two campaigns wrote to one of the two and the other, made first, stands only in a draft campaign, an answer
  outside a sequence, in a thread no campaign holds yet, is heard by no campaign.

A stop is wider. Recorded for the one named, it puts their address on the do-not-contact list, so the claim refuses every
later email to the other contact too, one a person already approved included. A letter the provider already holds for the
other, for a moment to come, is not taken back by it, and goes: ending the other's line takes it back
([work execution](work-execution.md), "A person's line in a campaign"). The inbound read names a thread's person by the
same rule ([inbound sync](inbound-sync.md) §4).

**A send by the first rule alone.** A `message_sent` reaches a campaign by `campaign_pin` and never by the person: the
second rule is not asked for it. That rule is there for what no provider campaign places, a direct email's reply, and
for a send that audience is wrong: a direct send of one campaign to a person who is also a member of another would read
as the other's. So a send that names no provider campaign — a direct send, a person's own mail in the provider's
screens — or one no campaign that is not archived holds, or more than one does, is stored and concerns nobody.

**Why in that order.** A sequence's event belongs to the campaign that runs the sequence. The inbound read lists a
campaign's own threads, and the events path must agree with it about a campaign; so the person's rule is the rule for
the event no provider campaign places — a direct email's reply, a LinkedIn message outside a sequence — never a second
audience beside a campaign already found. The inbound read's step aside asks the first rule alone
([inbound sync](inbound-sync.md) §2).

## 4. What a stored event says

For each campaign it concerns, a stored event says at most one line, written in the same transaction:

| The event | The line |
|---|---|
| `thread_moved` by `other_side`, or by `null` | `inbound_reply_observed` |
| `thread_moved` by `account` or `provider` | none |
| `reply_detected`, `invitation_accepted`, `bounce` | `provider_event_observed` |
| `message_sent` | `provider_send_observed` |

The three lines are written by `system:dispatcher` and name the campaign and no work item or attempt.
`inbound_reply_observed` and `provider_event_observed` are trigger kinds a manager is woken by under the default
`Manager:Triggers`; `provider_send_observed` is not, since a send is the course the campaign planned, and an
installation may add it ([campaign manager](campaign-manager.md)). An `inbound_reply_observed` line whose
`attributed_by` is `campaign_pin`, or `contact_pin` with `campaign_own`, also wakes the campaign's responder, and a
`provider_event_observed` line of a `bounce` asks for reads of the campaign's own sends it could be of
([inbound sync](inbound-sync.md) §1). A send's line is a kind apart, so neither the responder nor the bounce step, nor
anything else that reads replies or provider events, reads it.

- **`inbound_reply_observed`** is the line the inbound read writes, with the fields
  [its document](contracts/journal/inbound_reply_observed.json) requires, and two more, `event_id`, the stored event,
  and `attributed_by`, the rule that found the campaign (section 3); and, on a line found by the contact's pin about a
  thread that is the campaign's own, `campaign_own`, `true`, decided by the first of two clauses that holds when the
  line is written. A thread that a campaign the reply was found in already holds as its own through the plugin — by a
  line of its own read, one found by its own pin, or one marked so — stays that campaign's, whoever has written to the
  person since, whatever the event names. Only on a thread none of the campaigns the reply was found in holds yet, and
  only for a reply that names no provider campaign — one that names a campaign no live campaign holds, or more than one
  does, is a sequence's thread, never a direct send's — does the mark go to the one campaign, of those not archived,
  that had written to the person through the plugin before the reply, where the reply was found in that campaign: a
  provider operation whose `reach` is `act` without a condition (a message, an invitation, an answer in a thread) about
  the person, that succeeded there, its attempt finished at or before the moment the event gives. By this clause, a
  campaign that first wrote after that moment neither gets the mark nor counts against another, however late the reply
  is read, a span read again included. The two moments come from two clocks, the provider's and this machine's, compared
  with no tolerance: a send that finished within their difference of the reply may be counted on the wrong side of it. A
  send the provider took for later counts from the moment it was taken, when its attempt finished, even where it is
  taken back later; one that ended `ambiguous` does not. The mark is decided once: a campaign that writes to the person
  later, or one archived later, changes no line already said, and a line written before 0.43.0 has none. The inbound
  read's own line carries none of the three, since the thread it names is the campaign's own by the read that listed it.
  It is keyed as the inbound read keys it, by the plugin, the thread and the moment, so a move both reads found is said
  once. A move the provider cannot say who made reads as a reply, so a follow-up sent into a thread that already has a
  reply is said again, as the inbound read says it. Such a line holds the person's line as the inbound read's does, and
  may be skipped as Jason's own move by its moment; a line from an event that names the other side always holds, whatever
  the moments ([inbound sync](inbound-sync.md) §4, "What a line does not know").
- **`provider_event_observed`** carries the event, the person it is about, `attributed_by`, and the kind's own
  identifiers and flags, field by field in [its document](contracts/journal/provider_event_observed.json). It is keyed
  by the event's own key. A bounce's line is counted by each notification until one reaches anybody, once by that
  key however many campaigns the bounce reached ([notifications](notifications.md)).
- **`provider_send_observed`** carries the send, the person it went to where the provider's identifier names one
  (section 3), `attributed_by`, always `campaign_pin`, and the thread and the message by the provider's identifiers,
  field by field in [its document](contracts/journal/provider_send_observed.json). It names no kind, since the line's
  own kind says it, and it is keyed by the event's own key. Two sends the provider reports as one — two messages on one
  thread between two reads, where it reports only the latest — are one event and one line.

**Said once.** A campaign says each line once under its key, and the database refuses a second; one key may be said in
two campaigns, and the rule that found a campaign is no part of the key. **History is not said.** An event that
happened before the campaign first went live is stored and found to concern it, and says no line: `events_from` is set
when a campaign first goes live, a pause and a resume leave it, and an installation upgrading into the events store
gives every active and paused campaign the moment of the upgrade. An event found by the person is history, too, when it
happened before the person was added to the campaign: it is said only when it happened on or after both. A person
taken out and added back keeps the moment they were first added, so an event of the interval they were out, stored
after they were added back, is said.

**Never a person's words.** No line, no log line and no answer of the runtime carries a subject, a preview, a name or a
cursor: the contract admits none into an event, and the runtime writes none of its own.

## 5. Reading an account

**Which accounts.** Every account a route binds at a plugin that is loaded, usable here and declares the events
contract: a distinct plugin and binding identity named by the global routes or by any campaign's, read whether or not a
campaign is linked there yet, so an account's events are held before a campaign needs them. Each is given its source
the first time it is bound. An account no route binds any more keeps its source and its cursor and is not read; it is
read from that cursor again once a route binds it.

**Where it runs.** The dispatcher's scan has a step for it, **events**, after the lease enforcer and before the inbound
read ([work execution](work-execution.md)). The step reads nothing itself: it hands the reader one read, the most
overdue, and only when the reader is idle, so at most one child of the plugin host reads events at a time, beside the
handler pool's and the notifier's. A read is never a work item and never takes a handler slot. A draining or stopped
dispatcher hands out no new read; a read under way goes on until the stop ends its child, and the page in flight is not
kept.

**A read.** At most 20 pages, each one child given the contract's 60 seconds, lowered by the plugin's own ceiling; the
next page is asked for from the cursor the last one returned, while the provider says more follow. Each page is held to
the contract and stored in a transaction of its own (section 2), so what earlier pages stored stays when a later one
fails. A read that stops at 20 pages with more to read is due again from when it ended: at once, but behind an account
that has been due for longer, so one account's backlog takes turns with the others.

**When.** A source this runtime has not read since it started is read at once — a start catches every account up from
its cursor — and so is one never read. After that, `Dispatcher:EventsCadenceSeconds` after the last read started,
doubled for each read in a row that failed, at most a day. A read that is due starts when the reader is free: one under
way — another account's, or a span's asked for again — ends first.

**Sooner, on a signal.** `events.signal`, and `jason events signal` at the command line, is a nudge from whatever program
receives a provider's webhooks: it names the account's source and nothing else — no actor, no reason, nothing a webhook
carried. The account's next read is then due at the next scan, never sooner than 60 seconds after its last read
started, whatever it was waiting for; that read answers every signal before it, so a burst of webhooks is one read. A
signal writes no line of its own: its moment is kept on the source, answered as `signaled_at` in the record (section 7)
and in the signal's own receipt with when the next read is due, and the account's next read says `signaled` in its
line, where it writes one: a signal had come since the last read started. The runtime gives an account the same signal
itself in two cases, below, and `signaled_at` and `signaled` do not tell the three apart.

**Sooner, once its plugin changed.** A reload that is activated signals the accounts of every plugin it changed: one whose
settings under `Plugins:Config`, grants, package or status are not what they were. Whatever asked for the reload does it:
`plugin.set_config`, `plugin.unset_config`, `plugin.grant`, `plugin.revoke`, `route.set` or `route.unset` for the global
routes, or `plugin.reload` itself. So an account refused on a password is read about a minute after the read that was
refused, or at the next scan where that minute has passed, once the person has set the right one. A read under way during the
change ran on what was in force before, and the account is read once more after it. A reload that finds every plugin as it was
signals nothing, and neither do the accounts of the plugins it did not change; an account no route binds is not signalled. The
signal is written after the new plugins are in force and never undoes them: one that cannot be written is a warning in the
runtime's log, with the plugin's id and a code, and the account is read when its wait ends.

**Sooner, once a call of the account succeeded.** An attempt of any provider operation that succeeds signals the account
it ran on, the same plugin and binding identity, where that account's last read failed `events_unauthorized`: the
provider most likely takes the credential again, whatever mended it, though a success does not prove it: an operation
may succeed without the credential having been accepted. No other end of an attempt says so, and no other failure of a
read is answered by one. A key that may send and not read is refused again however often it sends, so this asks for one
read a cadence at most: the read is wanted from a cadence after the last one started, or from now where that has passed,
and `signaled_at` is then that moment, which may still be ahead. Each such read, while it is refused, writes its
`events_read` line. A success inside the cadence is kept until then, since it may be the only one. A signal that asks
for an earlier read stands. The signal is saved with the attempt's own end; one that cannot be written is a warning in
the runtime's log, and the success stands.

**From where.**

| The source | The read starts | |
|---|---|---|
| no cursor yet | 30 days back | a first start owes nothing before that |
| a cursor stored within 30 days | from the cursor | the cadence, and the catch-up at a start |
| a cursor stored longer ago | 30 days back | the gap: one `events_gap_observed` line |
| a cursor the plugin forgot | a day before it was stored, or 30 days back when that is later | the gap rule, when older |

**The gap.** What lies between a cursor older than 30 days and the 30 days a read reaches back is not read. It is said
once, with the first page of the read that skips it, as an `events_gap_observed` line naming no campaign — the source,
the plugin and the span — keyed by the source and where the span starts, so a read tried again says it once. The next
notification that reaches anybody counts it ([notifications](notifications.md)).

A source whose reads keep failing is not a gap: a gap is a span a read skipped, and a failing read skips nothing. It shows
in `jason events sources`, as how many reads in a row failed and how the last one did, and in the runtime's log, read with
`jason logs`, as a warning naming the source, the code and the class; while the reads fail it is never said as an
`events_gap_observed` line or counted by a notification. A failure that outlasts the 30 days leaves a gap, which the first
read that succeeds says, and which is counted like any other.

A gap is a span older than 30 days that a read reaches back to, so a source that is not being read leaves no gap,
however long it stays that way. A source never read starts 30 days back and owes nothing before that. A source whose
plugin is unrouted or unavailable is not read (see Which accounts, above): it keeps its row and its cursor, no gap is
said while it stays so, and the first read that succeeds after a route binds it again says the gap, when its cursor is
by then older than 30 days. A campaign never linked leaves none either: a gap belongs to an account and names no
campaign, and the account is read whether or not a campaign is linked there. The inbound read skips a campaign that is
not linked and has no gap to say; its start moves with every skip, so a campaign linked late is read from then
([inbound sync](inbound-sync.md) §5).

**When a read fails.**

| How it ended | The next read |
|---|---|
| `transient`, or `ambiguous` — a timeout, a crash, an answer outside the contract | at the doubled cadence, with the same input |
| `permanent` or `validation` | a day after the failed read started |
| `events_cursor_unknown` | at once, by date: the cursor is cleared and when it was stored is kept |

A signal brings the first two forward, whoever or whatever gave it (above).

An answer outside the contract is `result_invalid`: a page the output schema refuses, or one it accepts that the
runtime cannot read, identifiers beside a result, or a failure whose code the contract does not declare with the class
it came with. Such a page stores nothing, and the cursor stays where it was.

**What is recorded.** The source keeps when its last read started and ended, when the last read that succeeded started,
and how many reads in a row failed, with the last one's code and class. Each read that stored something, failed, or read
by date writes one `events_read` line naming no campaign, with the fields
[its document](contracts/journal/events_read.json) lists — what it read, stored and said, how it ended, and `signaled`,
whether a signal had come since the last read started — never a cursor, a binding or an event. A read from a cursor
that found nothing writes none, so a signal answered by such a read leaves
only its moment on the source. The log carries the source's id, codes, classes and counts.

**Beside the inbound read.** While a plugin's account is read here, the inbound read leaves the campaigns routed to it —
but only a campaign an event would reach by section 3's rule, only while that account's last read that succeeded started
within the shorter of two cadences and `Inbound:LookbackSeconds`, and never before that first success
([inbound sync](inbound-sync.md) §2). A move both find is said once (section 4).

**The setting.**

| Setting | Default | Range | What it does |
|---|---|---|---|
| `Dispatcher:EventsCadenceSeconds` | `600` | 60..86400 | how long after one read of an account starts the next is due |

It applies at the next scan, without a restart. **What it costs:** one read per bound account per cadence, 144 a day at
the default, most of them one child that stores nothing and journals nothing. A plugin that reads a stretch again, as
an overlap that finds a late arrival does, hands back events the store already holds; those are counted as held, and a
read that finds only those writes one line to the runtime's log saying how many, and nothing to the journal.

## 6. Reading a span again

What a gap leaves unread, or any other span of an account, is read again only when a person asks:
`events.backfill` with the account's source, `from` and `to` — every event at or after `from` and before `to`, to the
millisecond — and `jason events backfill` at the command line. Each bound is refused by its own name: `from` must come
before `to` (`not_after_from`), `to` no later than now (`in_the_future`), and `from` at most 366 days back (`too_old`).
The same span asked for again while it waits is the one already waiting. At most 8 spans of one account wait at once,
and a ninth is refused as `event_backfill_limit` until one ends; an account no source has is `event_source_not_found`,
and one no route binds now is refused as `event_source_unbound`. The request is said once, as an
`events_backfill_requested` line naming no campaign, with who asked and their reason.

**When it is read.** In a scan where no account's own read is due, the reader is handed the waiting span asked for
longest ago of an account a route binds — keeping every account current comes first. A span waits while any account's
own read is due, a read that stopped with more among them, so an account with a backlog holds every span until it has
caught up. A span is read from its start to its end, then on from its own cursor, whose chain the plugin keeps before
`to`; up to 20 pages a read, and a span with more waits on from where its last page landed.

**What it never touches.** A span's pages move the span's own cursor and never the account's: not the cursor, not when it
was stored, and none of what says when the account is read next or whether it is healthy. It says no gap. What it finds
lands on the store's keys, so an event the account's own reading stored is stored once, and a line a campaign was told
already is not told again; an event that happened before a campaign went live is kept and says nothing (section 4).

**How it ends.** Read to its end, a span is `done`. An answer repeating cannot change ends it `failed`, with its code and
class, so that a span that could never succeed does not hold its place: a `permanent` or a `validation` failure, or an
answer outside the contract. A cursor of its own the plugin forgot sends it back to its start, at once — while that
finds something new: forgotten again with nothing new stored since the last start, it is a failure that may pass, so a
plugin that forgets every cursor costs a doubling wait rather than a read at every scan. Any other failure counts on the
span and waits as an account's does, the cadence doubled for each failure in a row, at most a day. Each read of a span
writes its `events_read` line, with `mode` `backfill`, the span's id and where it stands after the read.

**What it costs:** one child a page, a hundred events a page, read in scans when nothing else is due.

## 7. The record of the accounts

`events.sources`, and `jason events sources` at the command line, lists every account that has a source, a page at a
time in the order each was first bound: its plugin, its binding identity and the binding as the active route snapshot
holds it, whether a route binds it now, whether it holds a cursor and when that was stored — never the cursor — when its
last read started and ended and when the last one that succeeded started, how many reads in a row failed and how the last
one did, whether it is healthy by the inbound read's own question (section 5), when its own reading is next due and the
moment its last signal asks for a read from (`signaled_at`), the latest span its own reading skipped — it stays there
once a span asked for again has read it — and its ten newest spans asked for again with where each stands.

## 8. Not here yet

- **Reading the store.** No operation of the Runtime API lists stored events; a manager reads the lines they say.
- **Calling a span off.** A span asked for again ends by being read or by failing; nothing withdraws it.
