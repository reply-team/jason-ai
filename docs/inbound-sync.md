# Inbound sync

A campaign's manager is woken by what the runtime records ([campaign manager](campaign-manager.md)), and a reply is
something worth waking it for. Inbound sync is how the runtime comes to record one: on a cadence, the dispatcher reads
each live campaign's conversations at its provider, and for each thread that moved it writes one
`inbound_reply_observed` line to the chronicle. That line wakes the campaign's responder at once, when the thread is the
campaign's own (§1), and it wakes the campaign's manager like a failed item or an answered question does.

It interprets nothing. A line says that a thread moved, when, and who it belongs to — never what anybody wrote. What a
reply means, and what to do about it, is the responder's first and the manager's at its check-in.

## 1. Where it runs

Each scan runs in fourteen short steps: **expire**, **enforce**, **events**, **sync**, **poll**, **respond**,
**bounce**, **deferred**, **reserve**, **summon**, **resume**, **claim**, **notify**, **subscribe** ([work execution](work-execution.md)). Sync comes before the respond step and the
summon, so a reply it says wakes the responder and the manager in the same scan, and before the claim, so a read it
starts can be claimed in the same scan. Events, before it, hands a read of an account's events to a reader that runs off the scan
([events](events.md) §5).

**Respond** reads each active campaign's `inbound_reply_observed` lines above a watermark of its own, whichever writer
said them — this read or the events store, which say a move under one key — at most 100 a campaign a scan, each in one
short transaction with the watermark's guarded move.

First, in that transaction and before anything else the step does with the line, a reply **holds the line**: when the
line's contact column names a person who is an `enrolled` member of the campaign, the membership becomes `paused`, and
one reserved line, `contacts_paused`, says so as `system:dispatcher`, with the person and the reply line by their ids.
It holds whatever follows — `Responder:OnReply` off, and every skip below, included — since a person who wrote is not
written to again before somebody has read what they wrote. While the line is paused the claim takes none of the person's
touches in that campaign, and in the same transaction what the provider already holds for them there for a later moment
is taken back, one `message.cancel` a letter ([work execution](work-execution.md), "A person's line in a campaign"). A
member whose line is already paused, ended or removed, and a line that names no contact, hold nobody; nor does a line
that may be Jason's own letter moving the thread (§4, "What a line does not know"). The hold is set again in the
transaction that passes a line whose write was refused, so a responder that could not be made does not let the person's
touches go on; a refusal of the hold itself there is logged once for the campaign, by its code, and the watermark still
moves past the line, so one line never stops the campaign's respond step. A take-back the runtime refuses is logged once
in the same way, under an event of its own, and costs neither the hold nor the line. The step reads active campaigns
only, so a reply in a paused campaign holds the line, and takes back what the provider holds, when the campaign resumes.
The reply wakes the manager as it always has, and the manager continues the line or ends it.

For a line about a thread that is the campaign's own — every line
this read says, an events line whose `attributed_by` is `campaign_pin`, and one whose `attributed_by` is `contact_pin`
and that says `campaign_own`, because the thread was already the campaign's own or, where no campaign the reply was
found in held it yet and the reply named no provider campaign, the campaign was the only one, of those not archived,
that had written to the person through that plugin before the reply ([events](events.md) §4) — it queues two work
items:

- a read of the thread, a `conversation.get` `provider_op` whose input is the thread's identifier, a page of 20 and
  offset 0, made where the thread was seen: at the plugin the reply was read at, when a route names it, resolved as the
  claim resolves any read of a thread ([routing](routing.md), `thread_route_mismatch`) — the read's own route, then the
  campaign's route for `conversation.list`, then any of the campaign's routes and the global ones — so a campaign that
  routes only the answer to that plugin has the thread read there;
- the **responder**, an `ai_role` item the dispatcher creates as root work, at `Responder:Priority`, with the result
  format the responder's skill answers in and a context of identifiers and moments only:

```json
{"trigger": "inbound_reply_observed",
 "inbound_reply": {"plugin": "…", "thread": "…", "channel": "email", "contact_id": "cnt_…", "read": "wi_…",
                   "last_activity_at": "…", "moves": [{"line": "jrn_…", "at": "…"}], "move_count": 1}}
```

The responder is created already waiting on the read, through the same record a `workitem.wait` writes: it is not
claimed until the read has ended or the wait's deadline, `Dispatcher:AiRole:MaxWaitSeconds`, has come — under a
provider block or not — and spends no launch waiting. While a provider block holds the read the campaign has nothing
scheduled, so the manager's check-in the same line wakes may be claimed before the responder. At the deadline it is released with `read` naming an item that
has not ended, and finds the thread itself. The wait was written before any run, so no attempt waited and the first run
is told of no resumption: its envelope's `resumption` is null, and it reads the item `inbound_reply.read` names with
`jason workitem get`, which says whether the read succeeded and what it read. With no read (no route names the plugin the reply was read at,
that plugin performs no read, an identifier the campaign saw at more than one plugin whose read's own route names another,
or an identifier its input refuses), `read` is null and the responder is created ready, to find the
thread itself. `contact_id` is the person the
line names; the items' own contact column is set only when that person is a member of the campaign who is not excluded
and not archived.

One thread has at most one open responder: while a responder the runtime created for the same plugin and thread has not
ended, a further move is recorded on it — the move appended to `inbound_reply.moves` (the newest 20 kept),
`move_count` one higher, `last_activity_at` the new moment — through the same patch any update makes, never a second
item. A move after it
ended makes a new pair. A responder is never given an `idempotency_key`. A question such a responder raises names the thread on its
row, `thread` (`plugin_id` and `thread_id`), taken from `inbound_reply` once, when it is raised, by the same rule that finds
the thread's open responder, and only while nobody but the runtime has patched that key: a person's, a role's or an
attempt's `workitem.update` of it leaves the question's `thread` null, as a responder a person or a role created does.

The two go on to their end though the contact they are about is put away meanwhile. `contact.archive` and
`campaign.remove_contacts` cancel everything else open about the person, a read of the thread or a responder that a
person or a role made included, and leave the two the runtime made: neither reaches anybody, and the reply may ask to
stop. The responder's verdict is recorded as any is, so a stop is on the do-not-contact list all the same. Nothing it
makes about the contact is taken: `workitem.create` answers `contact_archived`, or `contact_not_member`. Its result is
kept on the item for the manager's next review; its end wakes no manager, as no responder's does unless it fails, and
moves nobody's line: the person stays removed, or archived with the line as the reply left it. Archiving the campaign
cancels the two with the rest of its open work.

The step creates nothing, and still moves past the line, when `Responder:OnReply` is false; for a line older than
`Responder:MaxAgeSeconds` (`reply_too_old`); for an events line found through the person rather than the campaign's own
pin, and not marked `campaign_own`: the person may be another campaign's too, so the manager reads across campaigns
before anyone answers (`thread_not_campaign_own`); and when no responder could be launched — no execution profile
anywhere and no entry command for the role or by default, the case the claim would end `role_not_launchable`
(`responder_not_configured`). Each code is logged once per campaign, by id and code. A line whose write the database
refuses by a constraint, or a domain rule refuses, is rolled back, logged once by its code, and passed over alone; any
other failure — a write that failed for another reason included — stops that campaign for this scan, and the next scan
tries again. A paused campaign is not read, so its lines wait for it; a campaign with no new line has its watermark
moved to its own last line, and a line said in another campaign or by the installation writes nothing for it.

**Bounce**, right after it, reads each active campaign's `provider_event_observed` lines above a watermark of its own,
at most 100 a campaign a scan, each in one short transaction with the watermark's guarded move, and acts on those whose
kind is `bounce`. For each such line it queues a read of each of the campaign's own sends the bounce could be of: the
campaign's emails to the contact the line names, sent through the plugin the bounce was read at, that succeeded with a
reference, finished no earlier than 45 days before the bounce and of which no bounce that stops has been said, newest first, at most 3
of them; one finished after the bounce's moment is not left out, since that moment is another clock's and a read of a
send that did not bounce decides nothing. A read is a `message.status` `provider_op` whose input names the send and
nothing else, created by the dispatcher as root work at one below `Responder:Priority`, so a person's reply is read
before a mail server's notice and both before the sends while `Responder:Priority` sits above the sends' own, and
never a second one for a send that already has an open
read the runtime made. Each read decides alone, when it ends: a read that finds the send bounced says
`message_bounce_observed`, and for a hard bounce, or one the provider named no kind for, puts the contact's email on the
do-not-contact register as `system:bounce` ([`message.status`](contracts/operations/message.status.md)). The step
itself writes no line and no register entry, and neither holds nor ends the person's line, which a reply alone holds and
the manager alone ends; and a bounce of a send Jason did not make — a sequence's own email at the
provider, a mail written by hand, a send older than the window — stops nothing: where the campaign has no send it could
be of, it asks for no read, and a read of a send that did not bounce decides nothing; a campaign with no send the bounce
could be of is no skip. The step queues no read for a line, or for one send, for these reasons, each logged once per
campaign by id and code; a line the step passes is not read again, and a later bounce of the same person asks again:

| Code | Why |
|---|---|
| `bounce_names_no_contact` | The line names no contact the installation holds, so no send of the campaign can be found for it. |
| `bounce_read_not_routed` | No route active now takes a read of the send where it ran, its plugin and its account, so the claim would refuse one. |

A line the database or a domain rule refuses is passed over alone, and any other failure stops that campaign for the
scan, as in the respond step. While a campaign's bounce reads wait, its sends and its manager's check-in wait behind
them. A paused campaign's bounces wait, and so do the reads they ask for: the step does not
read a paused campaign, and its watermark holds until the campaign is live again. The bounce step runs whatever
`Inbound:Enabled` says, since its lines come from the events' read, not from sync.

**Deferred**, right after it, reads the deferred sends whose moment has passed, to learn what became of each. A deferred
send is one the provider holds by the one definition a route change and a take-back hold it by ([routing](routing.md)
§6): a send of a campaign that is not archived, succeeded with the provider's reference, whose result says the provider
can cancel it, for the moment its result names as `accepted_for` or, where it names none, the `send_after` its arguments
named. The step reads those whose moment passed at least `Dispatcher:DeferredReadGraceSeconds` ago (900, a quarter of an
hour, by default) and no more than 30 days ago, and of which nothing yet says what became of them: no cancel of it that
succeeded, no answer of a cancel or a read that the provider holds no such send (`send_not_found`), and no read, whoever made it, that found it `sent`, `failed`, `cancelled` or
`unknown`. A cancel answered `send_not_pending`, and a read that says the send can no longer be cancelled, say only that
it can no longer be taken back, so such a send is still read. For each it queues a read where the send ran: a
`message.status` `provider_op` whose input names the send and nothing else, created by the dispatcher as root work at
priority 0, its reason "a deferred send to read". The first read is due once the grace has passed; the second
`Dispatcher:DeferredReadFirstWaitSeconds` (an hour) after the first ended; each later one
`Dispatcher:DeferredReadWaitSeconds` (a day) after the one before it ended, whatever it answered, since a provider may
carry a send it could not make to its next day. The reads end once something says what became of the send, as above, or
once it is said to be `overdue`, which the first read that ends `Dispatcher:DeferredReadOverdueSeconds` (a week) or more
after the moment and still finds it `queued` says, so an overdue span changed while a send's reads are under way is met
by a later read, but for the two limits below; and at 9 at most that succeeded and 9 at most that failed of the step's
own, 18 in all, under settings that stand, counting the reads the runtime made of the send that ended at or after its moment, whichever step made them, and a
read cancelled before it answered as one that failed. Until the overdue span after the moment has passed, the step makes
a read only while fewer than 8 of them have succeeded, so its last read waits for the span; once the span has passed, a
read is due after its wait until 9 have succeeded with one of them ended past the span, or 9 have failed. A read the
bounce step made of the send after its moment is one of those counted, and any of its reads spaces the next: it can
leave the step fewer reads before the span, never take its last one past it away. An overdue span beyond the grace, the first wait and
seven waits is refused: a bound chosen on how far past its moment a send is read. The step makes no read in a campaign
while 5 reads the runtime made are open there, whichever step made them: the cap is the step's own, and the bounce step's reads are not
held to it. It takes the oldest sends first, and never makes a second read of a send that already has an open one; a
read a person or a role made is theirs, and the runtime makes its own beside it. The step reads its candidates at most
once a minute, and only an active campaign's: a paused campaign's reads would wait, so none is made there until it is
live again. A read of the candidates that fails, on a stored value it cannot parse or on anything else, skips that run,
logged by the step's name and how many runs in a row it skipped, and never the rest of the scan.

Each read decides alone, when it ends, whoever made it ([`message.status`](contracts/operations/message.status.md)): one
that finds the send `sent` says `message_sent_observed`, as every read of a send does; one that finds it `failed` or
`cancelled` says `message_unsent_observed`, with the state, the provider's own code where it is one word, the moment and
when it was cancelled; and the read that ends the overdue span or more after the moment, with no read of the runtime's
open or still to come and none having found what became of the send, says `message_unsent_observed` with the state
`overdue`. Never earlier, and never of a send a succeeded `message.cancel` of the campaign took back, whose own line is
the record. A read
that finds the send `unknown`, which the provider lost track of and which may have gone, ends the reads and says
nothing. `message_unsent_observed` is a default trigger of the campaign's manager
([campaign manager](campaign-manager.md)). The step itself writes no line. It queues no read of a send for this reason,
logged once per campaign by id and code, and asks again at its next run:

| Code | Why |
|---|---|
| `deferred_read_not_routed` | No route active now takes a read of the send where it ran, its plugin and its account, so the claim would refuse one. |

Six limits hold. A send that named no moment, one the provider makes as soon as it can or one a sending schedule of
the provider's own holds, has no moment to have passed, and is not read. A send the provider took saying it cannot be
cancelled is not held by the definition, and is not read either. A send taken for a moment more than a year after it
was handed over may not be read: the contract names no latest `send_after`, and the step leaves out by their own column
the sends handed over more than 395 days ago, a year before the 30 days it looks back. An overdue span lowered after 9
reads of a send succeeded is not met where one of them already ended past the new span, judged under the old one, so
that send is not said `overdue`. An overdue span raised while the step's read past the old span is still open adds one
read for each such raise, never past the span's own cap. And a send whose 9 failed reads are spent is read no more by the step and may end never said
by a line: each of those failures was a `workitem_failed` the manager was woken by, and a read a person or a role makes
of the send still answers, as every read does, and spends nothing.

A read that fails says nothing, and its failure is the manager's as every failed item is (`workitem_failed`). It counts
toward the 9 that failed and never toward the 9 that succeeded, and the next read follows it after the same wait as
after one that succeeded, never sooner. So, under settings that stand, the step reads one send eighteen times at most,
nine answered reads of its own and nine that failed, however short the waits. The step runs whatever `Inbound:Enabled`
says.

Sync runs whenever the dispatcher scans, draining included — a drain stops claims, not bookkeeping: reads are accounted
for, and a read started during a drain waits until claims resume — and does nothing when `Inbound:Enabled` is false.
A runtime with no dispatch loop reads nothing.

## 2. Which campaigns are read

Every **active** campaign, one read at a time. A draft has never gone live, and a paused or archived campaign is not
read; a paused campaign that goes live again is read from where it left off.

A read still outstanding when its campaign is paused waits, as `conversation.list` does in a paused campaign; one
already running finishes, and what it found is said once the campaign is live again. Archiving a campaign cancels its
read with the rest of its open work, and nothing it was reading is said.

A campaign is read when the operation `conversation.list` is routed for it to a plugin that reads conversations, and
the campaign is linked there — that plugin has pinned the campaign's own identifier at the provider
([routing](routing.md)). Otherwise it is skipped, by the first of four reasons, in this order:

| Code | Why |
|---|---|
| `no_route` | Nothing routes `conversation.list` for this campaign. |
| `plugin_operation_unsupported` | The plugin it is routed to is loaded and does not perform `conversation.list`. |
| `campaign_not_linked` | The campaign has no identifier pinned at that plugin, so a read would have nothing to name it by. Where the plugin reads its accounts' events, those the campaign rule places in no campaign still reach it by its people ([events](events.md) §3). |
| `plugin_reads_events` | That plugin reads its accounts' events, an event naming the campaign's provider campaign would reach it, and the source of the account the route binds is healthy. |

**When the plugin reads its accounts' events.** A plugin that declares the events contract has its accounts read on a
cadence of their own, and says a reply in a campaign from there ([events](events.md)). The inbound read leaves such a
campaign to it only where an event would reach the campaign — it is the one campaign, of those not archived, holding its
provider campaign's identifier pinned at that plugin, the rule an event is attributed by ([events](events.md) §3); two
campaigns linked to one provider campaign are both read here — and only while the source of the account its
`conversation.list` route binds is **healthy**: that source's last read ended in success and started within the shorter
of two `Dispatcher:EventsCadenceSeconds` and `Inbound:LookbackSeconds` — twenty minutes at the defaults. It never
leaves a campaign to a source before that source's first read that succeeded, and a look-back of 0 never leaves one at
all. A source that fails, or that is not read for that long, hands its campaigns back at the next due read, which starts
at the watermark — the moment of the last skip less the look-back, so never later than the start of the source's last
read that succeeded, and nothing is missed in the hand-back — and the inbound read is the fallback for as long as it
lasts. A source whose reads end in `events_unsupported` — an account whose provider has no event feed yet — never turns
healthy, so the inbound read keeps its campaigns for as long as that lasts; `jason events sources` shows it, as how many
reads in a row failed, `events_unsupported` as how the last one did, and not healthy. A move both reads find is said
once: they say it under the same key. The step aside rests on a promise every plugin that reads events makes, to name
under `campaign` the provider campaign a moved thread belongs to. A move that names no campaign reaches, by the person,
every campaign that is not archived and holds the contact as a member ([events](events.md) §3), rather than the one
campaign whose thread it is alone.

A skip is logged once for its campaign and reason in the life of the process, not once a cadence.

A plugin that is routed but not in the loaded set, unavailable on this machine, speaking another contract version or
refusing its binding is **not** a reason to skip. The read is made, and it fails at its claim, where the reason is
recorded on the work item ([routing](routing.md)) — and a failed read wakes the manager like any other failure.

## 3. A read

A read is one work item, made by the dispatcher through the routine every work item is made by, so it is routed,
claimed, retried and recorded like any other:

- kind `provider_op`, operation `conversation.list`, made by `system:dispatcher`, root lineage, about no one;
- the default priority and limits, and the reason "inbound sync";
- its input, under `context.input`: `source` `inbound` (only threads the other side wrote into), `since` (where the
  read starts, to the second), `limit` 100, and `offset` (0 for the first page).

It takes its place in the queue like any other work: one item per campaign per scan, the most important first, never
while the campaign has something scheduled or processing. A campaign with a backlog of work at the same priority reads
its conversations when the read's turn comes.

A read lists only what the provider stores. A provider may detect a contact's later replies only under rules of its
own, such as which message a reply answers, so a reply that arrives before any answer may leave no line; a reply is
therefore acted on or parked when it is read, not left for a second one. Which messages a provider keeps is for its
plugin to say, under what it cannot do; for the plugin this repository ships, that is
[its README](../plugins/reply/README.md#what-it-cannot-do).

The read's own work item keeps the page it read as its result, as every read does — subjects and previews included. The
lines written from it carry none of that (section 4).

## 4. What a completed read says

For each thread on the page that moved at or after the read's `since`, one line:

| Field | Value |
|---|---|
| `kind` | `inbound_reply_observed` |
| `actor` | `system:dispatcher` |
| `campaign_id` | the campaign |
| `work_item_id`, `attempt_id` | the read, and the attempt of it that succeeded |
| `key` | `sha256:` over the plugin, the thread and the moment it moved |
| `new` | the fields [the kind's document](contracts/journal/inbound_reply_observed.json) requires |

`unread` and `has_meeting_intent` are the provider's own flags, said as it said them. `contact_id` names the person the
thread belongs to: the contact the provider's identifier names at that plugin, by the rule an event's person is named by
([events](events.md) §3, "Whom an identifier names"), and `null` when it names nobody. A value kept only as a divergence
beside a pin is not a pin.

**Said once.** A campaign says each move of a thread once, however often a read lists it, and the database refuses a
second line under a key the campaign already holds. A thread that moves again is a new moment, and a new line: the
other side may have written twice. The plugin in the key, and the plugin whose pins name the person, is the one the
read ran at, as its attempt recorded it — a route changed since changes where the next read goes, not what this one
found.

**Never a person's words.** The subject, the preview, the name the provider shows, its own campaign identifier and its
vendor block are not read out of the page at all, and appear in no line and no log.

**What a line does not know.** A line says that a thread the other side wrote into moved, not that the other side moved
it last: a follow-up sent into a thread that already has a reply moves it too, and says it again. The manager reads the
thread to know. The hold compares moments of the runtime's own record instead, and reads no meaning: a line whose
`last_activity_at` is not later than the latest moment any succeeded letter of Jason's own went into the thread holds
nobody and takes nothing back. That letter is a touch of the person in the campaign, at its `accepted_for` where its
result names one and otherwise at the end of its succeeded attempt, or an answer the responder sent into the line's
thread, a `conversation.reply` of the campaign into that thread, at the end of its succeeded attempt. A touch records no
thread, so touches count for the person across the campaign and an answer only for its own thread. Only a moment that
has come counts, so a letter the provider still holds for later is no reason to leave a reply alone, and a letter a
cancel took back never went, nor did one a succeeded `message.status` of the campaign says failed or was cancelled,
unless a read of it says it went or may have gone (`sent` or `unknown`); a `queued` read, a read that failed and a
letter the provider still holds as `queued`, however long past its moment, leave it Jason's own letter. A line later than every such moment holds the line as any reply does,
whoever moved the thread.

The rule has limits, and they run both ways:

- It skips the hold and the take-back, and nothing else: the line is still written, and the responder is still woken
  for it as for any line.
- A follow-up the provider sends later than the moment the runtime holds for it — its `accepted_for`, or the end of
  its attempt — moves the thread later than that moment, so the line is read as the other side's move and holds the
  person. This is the safe side: nobody is written to again unread, and the manager reads the thread and continues the
  line.
- A reply that came before Jason's own latest letter went out, and is read only after it, has a moment that letter
  reaches, so it does not hold at once. The role that judges the reply, woken for it as for any line, ends the line or
  continues it.
- Where two contacts are one person ([events](events.md) §3), the touches compared are those to the contact the line
  names. A touch of Jason's own to the other that moves the thread is read as the other side's move and holds the one
  named: the safe side again.

The rule is for a line that does not know who moved the thread, whichever writer said it: a line this read wrote, and a
line the events store wrote from a `thread_moved` event that names no side, `moved_by` null
([events](events.md)). A line the events store wrote from an event that names the other side always holds the line,
whatever the moments: where the provider said who wrote, the moments do not overrule it. A move the account or the
provider made is no reply line at all.

## 5. Where a read starts

A campaign's **watermark** is where its next read starts, on the runtime's own clock.

- A campaign's first going live sets it, and a pause and a resume leave it where it is. What a person's conversations
  held before the campaign went live is history, not a reply to it; a reply that came in during a pause is not.
- An installation upgrading into inbound sync gives every active and paused campaign a watermark of the upgrade's
  moment, so nothing from before the upgrade is read.
- After a complete read it becomes the moment that read started, less `Inbound:LookbackSeconds`, unless it is already
  later. It never moves back, so never before the campaign went live.

**The clocks.** The watermark is the runtime's clock, and the provider compares it with its own stamps. The look-back
absorbs the difference between the two clocks, and the time a provider takes to bring a reply into its inbox after
the moment it stamps on the thread: the next read starts the look-back (four hours by default) behind where the last
one started, not at the newest moment it saw, and lists such a reply then. That is the bound: a reply the provider
takes into its inbox more than `Inbound:LookbackSeconds` after the moment it stamps on the thread is not read by the
step. A provider slower than that needs a longer look-back: raise `Inbound:LookbackSeconds`. The watermark follows
the clock rather than the moments read, so a campaign nobody writes to still moves on. With a look-back of 0 the next
read starts where the last one started, and a reply the provider lists that late is not said: a bound the setting
states.

**Pages.** When the provider holds more, the next page is asked for at once, from where the page ended, with the same
`since`. Every page of one read lists the threads that moved since the same moment, and a thread that moves while the
read is paging is listed again by the next read. A read ends at the furthest offset `conversation.list` takes, a
million threads, and moves the watermark as any complete read does: a thread further down the provider's order than
that, which moved before the read began, is not said.

**Skips.** A skip moves the watermark as a complete read that found nothing would: to the moment of the skip less the
look-back, unless it is already later. So a campaign that gains its route or link later starts from then, less the
look-back, and never before its go-live.

## 6. When a read fails

A read that is failed, cancelled or expired, or that succeeded with something that is not a page, counts a failure,
and so does a read that ended but could not be accounted for — a write that would not land; that one leaves no line
in the chronicle, only a warning in the log, and wakes nobody. A read still running is left to finish. The next read
waits `Inbound:SyncSeconds` doubled for each failure in a row, at most a day, measured from when the failed read
started; a read that completes clears the count, and so does a skip, which is not a read that failed. A read that fails starts again from its first page
with the same since, and the key keeps the re-listed threads from being said twice. Starting again rather than resuming
is what keeps a reply: pages are ordered by last activity, so a thread that moved while the read waited is listed first.

A failed read ends through the ordinary routine, so its `workitem_failed` line wakes the manager like any failure.
Making the next read is the dispatcher's, not the manager's: a failed `conversation.list` made by `system:dispatcher` is
not work to do again by hand.

A read whose result is not a page is logged by the kind of fault and where a reader stopped, never by what it held.

## 7. Settings

| Setting | Default | Range | What it does |
|---|---|---|---|
| `Inbound:Enabled` | `true` | | whether the scan reads conversations at all |
| `Inbound:SyncSeconds` | `900` | 60..86400 | how long after one read of a campaign starts the next is due |
| `Inbound:LookbackSeconds` | `14400` | 0..86400 | how far behind the last read's start the next one starts |

They apply at the next scan, without a restart; an edit the validator refuses leaves the last settings that validated
in force. A campaign skipped while `Inbound:Enabled` is false, or while the runtime is stopped, catches up when it is
read again: its next read starts from its watermark.

## 8. What it costs

One read per linked active campaign per cadence. At the default 900 seconds that is about 96 read work items a day per
linked active campaign, and about 384 lifecycle lines in the chronicle (each read is made, scheduled, processing and
succeeded), besides the lines that say a reply. A read lists every thread that moved within the look-back, 100 to a
page, so a busy campaign may take two or three read work items a cadence rather than one: as many pages as the threads
that moved in the last four hours fill. A thread listed again says nothing: its key holds a move already said. A
manager reading everything in the chronicle since its last review reads those too, about 96 in the six hours between
two quick looks; reading by
kind (`jason journal list --kind inbound_reply_observed`) passes over them, and one person's replies are
`jason journal list --contact cnt_… --kind inbound_reply_observed`.

Each read also keeps the page it read as its result, up to 100 threads with their subjects and previews, as any read
does. And a reply, or a read that failed, can wake the campaign's manager: what a check-in costs is in
[campaign manager](campaign-manager.md).

A reply about the campaign's own thread also costs a pair: one `conversation.get` (one plugin child, seconds) and one
responder launch of up to `Responder:TimeoutSeconds`, with the lifecycle lines of both items in the chronicle; a further
move into a thread whose responder is still open costs one patch and no launch. The claim paces them — one item per
campaign at a time, and no more responder runs started in a campaign in the installation's day than
`Launches:MaxPerDay:responder` (`25` by default) — so a burst of threads in one campaign is answered one after another,
as many as that allows over a few hours and the rest from the installation's next midnight, or sooner where a person
lifts the day's limits, and other campaigns are not held up; a responder over the day's limit
waits, with no attempt and its thread's further moves still recorded on it, as [work execution](work-execution.md) says
under the claim rule. The number is one entry of the table of defaults that every role Jason ships has, in the settings table of
[work execution](work-execution.md).
Meanwhile the campaign's own sends, at priority 0, wait behind its responders. The
sends wait, detection does not: this read's `conversation.list` items sit ten above `Responder:Priority`, so the
campaign's next read is claimed ahead of the responders still queued — those queued before an edit that lowered
`Responder:Priority` by more than ten keep the priority they were created with, and sit above the new reads until they
are claimed.

## 9. Upgrading

`inbound_reply_observed` joins the default `Manager:Triggers`. An installation that narrowed its triggers before the
kind existed keeps its own list, and is not woken by replies until it adds the kind.

The respond step's watermark is set, at the upgrade that adds it, to the chronicle's last line for every campaign, so no
reply said before the upgrade wakes a responder, and the first scan after it writes nothing for a campaign with no new
line; a campaign created later starts at the beginning, and has no older
line.

## 10. Not here yet

- **Reading a reply for meaning.** A line names a thread; the respond step (§1) queues the `conversation.get` that reads
  it and the responder that decides what it calls for. Nothing in the runtime reads what it says.
- **Telling a person of a reply no role judged.** A thread that moved is not notified by its line here; the responder
  and the manager's check-in are what it wakes. A person hears of a reply once a role, inside a run, judges it a
  person's own, when that run ends ([notifications](notifications.md) §1); a reply no responder was made for and no
  role judged is not said.
- **A cadence per campaign,** and a read of any plugin but the one the campaign's route names.
- **Telling a person that a source of events keeps failing.** Nothing notifies it; while it fails, its campaigns are
  read here.
