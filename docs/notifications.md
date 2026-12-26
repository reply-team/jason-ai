# Notifications

When Jason starts waiting for a person, the person finds out without asking. This page says what notifies, when, what
a notification says, where it can appear, what happened to each one, and what it leaves behind on the machine. It is
the contract for the `Notifications` section of the settings, the toast, notification plugins and the
`notification_sent` journal line.

## 1. What notifies, and what does not

Eight things, and only these:

- **an approval parked at a claim** — a provider operation that needs a person's yes before it runs
  ([work-execution.md](work-execution.md));
- **a question a role raised** — an AI role that could not answer something itself and asked
  ([campaign-manager.md](campaign-manager.md));
- **a protective action that failed** — work the catalogue runs even in a paused campaign, recording an opt-out,
  pausing a campaign, taking back a send or stopping a search, that ended failed or expired, in a campaign of any status. A paused campaign's manager is not
  summoned ([campaign-manager.md](campaign-manager.md)), so a pointer is how such a failure reaches a person;
- **an account whose events were not read** — a span older than the 30 days a read of an account's events reaches back,
  said once as an `events_gap_observed` line ([events.md](events.md) §5). It concerns no campaign, so no manager is
  woken by it;
- **an open provider block** — the provider refused a call for the account, or for one sending account under it, rather
  than for the work, and the runtime holds the work that block concerns until a trial gets past it
  ([work-execution.md](work-execution.md) §Provider blocks). It is said once, by block, from the first
  `provider_blocked` line it writes; a block cleared before the pointer is sent is not said. A protective action a block
  holds is parked, not failed, so it is said here and never as a protective action that failed. A take-back of a send
  runs through a block rather than waiting on it, so its `blocked` end is a protective action that failed. A block is said while it
  is open, whatever it holds, because it is still the person's to fix and the next item parks on it. The work items it
  holds are the work items parked on it, as `block.get`'s `held_count` counts them, so a pointer's count,
  `jason block get` and `jason workitem list --block` agree. Whether a block is the account's or one sending account's,
  and what lifts it, is read at `jason block list`; the pointer says only how many.
- **an item held at a daily limit of launches** — a role spent what `Launches:MaxPerDay` allows it for the day, in a
  campaign, and the claim set the item aside until the installation's next midnight ([work-execution.md](work-execution.md)). It wakes
  a pointer once, by the `workitem_waiting` line that names `held_by`, and the pointer counts every item that waits
  on such a limit as it is sent, whichever campaign it is in; a hold let go before the pointer is sent is not said.
- **an email that bounced** — a provider event of the kind `bounce` that a read of an account found and the events
  store said in a campaign, as a `provider_event_observed` line ([events.md](events.md) §4). It wakes a pointer by that
  line, and the pointer counts each such event once, however many campaigns it reached. An event the store keeps as
  history, or one that reaches no campaign, says no line and is not counted: what is not said is not notified. Which
  campaign a bounce was in, and whose email it was where the line names a contact, the person's agent reads
  from those lines; the pointer says only how many.
- **a reply a person wrote** — a reply a role judged, inside a run, a person's own: a `reply_classified` verdict with the
  nature `person` that names the run's attempt ([inbound-sync.md](inbound-sync.md)). It wakes a pointer when the run that
  judged it ends — its `workitem_succeeded`, `workitem_failed` or `workitem_expired` line — so the approval the answer
  the responder drafted needs, parked at the campaign's next claim, which in a quiet campaign is the next scan, is said
  in the same pointer; a verdict recorded after its run already ended wakes one by its own line.
  The pointer counts each reply once, by the key every verdict on it carries, however many campaigns judged it, and never again once a pointer that reached anybody said it. A verdict a
  person records outside a run is one they already know of, one recorded under the chat's mark is never a person's, and an automatic
  answer, a bounce, an opt-out and a verdict that does not say are no person's reply: none of them is counted, and an
  opt-out tells nobody. `Notifications:Replies` turns this one off alone (§9). Who replied, and in which campaign, the
  person's agent reads from those lines; the pointer says only how many.

Nothing else notifies: not an answer, not an approval given or refused, not a review, not finished work, not other work
that failed, not a block that cleared, not a reply no role judged a person's own or an invitation accepted, and not a
protective action somebody cancelled — a cancellation is a decision. A person who answers a question is not told that
they answered it.

A notification is a pointer: how many approvals and questions are waiting, how many replies came in, how many
protective actions failed, how many accounts have events Jason did not read, how many provider blocks hold how many work
items, how many items wait on a daily limit of launches, how many emails bounced, and where to look. It decides nothing, and
nothing is approved by reacting to it. An approval is a person's decision, recorded as theirs, made where they read what they are approving — through their
agent, or `jason approval list` and `jason approval approve`.

## 2. When

A burst of things that need a person — thirty parks ten seconds apart while a campaign's enrollments reach their
approval gate — is said **once**, when it has settled. At each dispatcher scan the runtime asks of the lines it has
read since the last notification:

- **(a)** has the newest one been quiet for the quiet window, `Notifications:QuietSeconds`; **or (b)** has the oldest
  one waited the cap, `Notifications:MaxWaitSeconds`, for a burst that never goes quiet;
- **and (c)** has the floor since the last notification that reached anybody passed, `Notifications:MinIntervalMinutes`;
- **and (d)** has a quiet window passed since this runtime started — the start grace, so a sign-in does not open with
  a pointer to everything that parked while nobody was there before the runtime has even looked.

The quiet window in force is the setting, but never less than two of the dispatcher's ticks: a window shorter than
the scan could not be seen to have passed. The floor allows at most 48 a day at the defaults that reach somebody; a
notification that reached nobody — failed, silenced or not attempted on every channel — does not start it, so the next
burst is sent once its own quiet window has passed. A person is usually told far fewer.

Everything here is computed at a dispatcher scan from what the journal records, never from a timer inside the runtime,
which ends at every sign-out. A sign-out in the middle of a quiet window loses nothing: the lines are still in the
journal, and the next runtime reads them again from the last notification it wrote.

Only one notification is being sent at a time. What parks while one is being sent waits for the next.

## 3. What it says

```text
Jason
3 approvals and 1 question are waiting in Jason.
Ask your agent what Jason is waiting for, or run jason approval list and jason decision list.
```

And where a protective action failed:

```text
Jason
1 protective action failed in Jason, in cmp_01K….
Ask your agent what failed, or run jason workitem list --status failed --status expired.
```

And where an account's events were not read:

```text
Jason
1 account has events Jason did not read.
Ask your agent what Jason did not read, or run jason events sources.
```

And where a provider block holds work:

```text
Jason
1 provider block holds 4 work items in Jason.
Ask your agent what is blocked, or run jason block list.
```

And where items wait on a daily limit of launches:

```text
Jason
2 items wait on a daily limit. To go on today, tell your agent: ignore the limit, or run jason launches lift --actor human:<your name>.
Ask your agent what is held, or run jason workitem list --status waiting.
```

And where emails bounced:

```text
Jason
2 emails bounced.
Ask your agent what bounced.
```

And where replies came in:

```text
Jason
2 replies came in.
Ask your agent who replied.
```

And where a reply came in and the answer the responder drafted waits for a yes, under the default send mode:

```text
Jason
1 approval is waiting in Jason. 1 reply came in.
Ask your agent, or run jason approval list and jason decision list.
```

The title; how many approvals and questions are waiting **at the moment it is sent** — counted then, so a burst
answered before it was said says nothing at all; how many replies came in, how many protective actions failed, how many
accounts have events Jason did not read, how many provider blocks opened, and how many emails bounced, **since the last
notification that reached anybody** — counted from that one's line, so a notification that reached nobody leaves them
for the next; of
those blocks, only the ones still open when it is sent, with the work items they hold then; how many items wait on a
daily limit, counted when it is sent, as approvals are; and where to look. Said beside anything else, a hold, a
provider block, an account whose events were not read or an email that bounced makes where to look the commands of
each thing alone, in the order they are said — "Ask your agent, or run jason approval list, jason decision list, jason
workitem list --status failed --status expired, jason block list and jason events sources." — and failed protective
work and a hold share one command, jason workitem list --status failed --status expired --status waiting.
A hold also says the way out for today, straight after its count: "To go on today, tell your agent: ignore the limit, or run
jason launches lift --actor human:<your name>." — the person's word that the day's limits do not hold, until the installation's next midnight
([work-execution.md](work-execution.md)). It is fixed words with no count, role or name in them, so the pointer stays
counts and where to look. It is said beside failed protective work and beside the other things too, but only where the
pointer still fits the message the delivery contract takes and still names every command it would have named without
it: a pointer crowded with every thing at once keeps the hold's count and its command and leaves the sentence to the
agent.
A bounce has no command of its own: the journal's list of provider events shows the replies found and the invitations
accepted beside the bounces, so a bounce is left to the agent, alone and beside anything else. The commands are named
in the order the things are said until the next would not fit the message the delivery contract takes, and the things
after it are left to the agent the pointer names first: the things said first keep their commands, and eight things
said at once still fit. A reply has no command of its own either: the journal's list of verdicts shows the automatic
answers, the bounces, the opt-outs and a person's own verdicts beside the replies it counts, so a reply is left to the
agent too. It is said straight after the approvals and questions, since the approval an answer needs is said in the
sentence before it, and its count is always said: where the pointer is full, the hold's way out is left out first, and
then the commands of the things said last. Beside a provider block or a hold, failed protective work names one campaign and counts the
rest, and beside both it names none. Past three campaigns, the rest are counted:
"… in cmp_…, cmp_…, cmp_… and 2 more." A count past 9999 is said as "10k+", so the longest pointer fits
whatever the counts are; the line keeps the counts themselves. That is every field.

**What never travels:** the campaign's name, a contact's name or address, what an approval is about or its preview, a
question's words or its options, the error a failed action ended with, the operation and its arguments, and any id of a
work item or attempt. A campaign's public id travels only in the sentence about failed protective actions, at most three
of them, to say where to look: an opaque `cmp_…` that names nothing by itself. Of an account whose events were not read,
nothing travels but how many such accounts there are. Of a provider block, nothing travels but how many blocks there are
and how many work items they hold: not its link, its reason, a sending account's identifier, the plugin or a campaign.
Of a hold, nothing travels but how many items wait: not the role, the limit, the item or the campaign. Of an email that
bounced, nothing travels but how many bounced: not the address, the person, the message, the provider's word for the
bounce, the plugin or a campaign. Of a reply, nothing travels but how many came in: not the person, the address, what
they wrote, the thread, the verdict's words, the plugin or a campaign. The pointer is made from eight counts, those
ids, and nothing else — and in the toast on Windows and Linux alone, when exactly one approval or one question waits,
that item's opaque `apr_…` or `dec_…` id, which a click opens on: on Windows in the toast's `jason:` link (§7), on Linux
kept by the runtime beside the notification it showed, which reaches only the command its click starts (§4). That id
is never in the words, never in a plugin channel's input, never sent to Linux's notification server, and never in a
toast on macOS. A campaign's name is the plainest example of why: it is often a customer's name or a deal, written by the person
for themselves, and a notification is read by whoever can see the screen, the phone or, on a public ntfy server, the
topic.

## 4. Where it can appear

A toast — the operating system's own notification — comes only from a runtime in the person's own interactive
session: the logon task `jason runtime autostart enable` registers, a `jason runtime start` typed in that session, the
LaunchAgent on macOS. On Linux, a systemd user unit with a session bus and a notification daemon; without lingering,
such a unit exists only while the person is signed in.

- **It ends at sign-out**, with the runtime, and the next sign-in sends what is still waiting and was not said yet —
  once, after the start grace. A pointer already sent is not sent again at the next sign-in: there are no reminders.
- **A runtime with no desktop shows nothing**, and says so: a runtime in session 0 — where a 0.1.0 logon task started
  one — and a Linux runtime with no session bus, or with no notification daemon running and none the bus can start on
  demand, record the toast as `not_attempted`, `no_desktop`. A daemon the bus starts on demand — dunst, mako, MATE's —
  owns its name only after its first notification; listed among the names the bus can start, it is told, and started.
  `jason status` names session 0, what runs there — a service, an SSH session, a runtime 0.1.0's logon task started —
  and, for the last, the acts that end it, in order. A Linux runtime with `notify-send` and a session bus but no
  notification daemon and no `gdbus` cannot ask whether a daemon is there, so its toast is recorded `failed`,
  `toast_failed`; `jason notification disable toast --actor human:<Name>` turns it off. A probe that cannot answer — it fails, or
  outlives its bound — decides nothing, and the notification is sent; so one Linux toast can take three launches, and the
  first of a runtime's run four, notify-send's help among them, each answered within five seconds, twenty in all, none of
  them on the scan.
- **Each account has its own runtime and its own toasts.** One person's approvals are never shown on another's
  desktop.
- **Do not disturb:** Windows' Do not disturb is invisible to Jason: the notification goes to the notification center
  without a banner, and Jason records it delivered.
- **Switched off:** Switched off in Settings → System → Notifications, the notification is not shown, and Jason
  records it silenced — not delivered and not failed. It is the person's own choice, and never reported as a fault.
- **macOS** shows it with `osascript`, which macOS attributes to the program that showed it. That command is composed
  and checked by tests here; it has not been watched on a Mac.
- **A click** on the banner, or on its entry in the notification center, opens Jason on Windows and Linux: on the one
  approval or question when exactly one waits, on the list of what waits otherwise. It opens Jason Desktop, on Needs you, as
  `jason ui open` does. Above that list, Needs you shows the work held at a daily limit of launches and the lift that lets
  it go. On Windows the link's handler reads the desktop's own registration
  (`HKEY_CURRENT_USER\Software\Classes\jason-desktop`) and never writes it, starts nothing by the path it names, and
  hands Windows the desktop's `jason-desktop://attention` address, made from the link's parsed parts, through the
  system's opener ([desktop.md](desktop.md), Links). With no desktop registered, or its program gone, the click opens
  nothing; a hand-on that fails is said on stderr by its code (`opener_not_started`, `opener_failed`,
  `opener_timed_out`), and nothing else opens, never a browser. On macOS a click opens nothing of Jason's; `jason ui open`
  opens Jason Desktop on the same list or item. On Windows the opener is `rundll32`, which
  answers 0 once the address is handed to the shell and does not carry the handler's own result: a desktop that is
  registered and there but does not start leaves the click with no page; `opener_failed` there means the opener itself
  failed. The real click on a real toast is not yet measured on a machine; the link's handling is composed and checked
  by tests here.
- **On Linux** the toast is shown by notify-send, which stays on the session bus with its notification until it is
  clicked or dismissed, since GNOME and KDE hand a click only to a sender still there. A click on the notification's body
  (with dunst, its middle button: its left one closes the notification) starts this executable with the toast's own
  `jason:` link, as Windows does, and that opens Jason Desktop where xdg-open would start it for its scheme
  ([ui.md](ui.md)). With no Jason Desktop that takes its links, or with its links going elsewhere, nothing opens, never a
  browser, and a notification says why, in the words `jason ui open` would print. Where notify-send hands on the
  activation token the click came with (libnotify 0.8.8 and later, asked of its own help), the handler is given it, so
  the window comes to the front; with an earlier one, GNOME may say the desktop "is ready" instead, and a click on that
  brings it. The handler runs in the runtime's environment with the session's laid over it, as the user manager holds it
  at the click (`systemctl --user show-environment`), and without what systemd sets for the processes of the runtime's
  own unit, as a launcher starts an application; so a runtime the logon unit started before the desktop said its display
  still hands the handler one. Where the runtime runs in a systemd user unit, the handler runs in a scope of its own
  (`systemd-run --user --scope`, described in fixed words, so the item's id reaches no journal), and the Jason Desktop it
  starts does not end with the runtime. A stop, or the handler's own bound, ends the handler alone, never a Jason
  Desktop it started. A toast the notification server would not show is ended at once and recorded `failed`,
  `toast_failed`, with what notify-send said last. At most ten toasts wait for their click at once; another that waits
  ends the oldest one's wait first. The runtime ends every wait when it stops, so a notification shown before a stop
  opens nothing. notify-send before 0.7.10, and gdbus where there is no notify-send,
  show a toast no click reaches.
- **Copy prompt.** A toast for one item also has a **Copy prompt** button. It shows no page of Jason's: it puts on the
  clipboard the text `jason approval get <approval-id> --prompt` or `jason decision get <decision-id> --prompt`
  prints, for you to paste into your agent host. The list's toast has no button, and neither has a toast whose link is
  not Jason's (§7).
- **A page you visit can open a `jason:` link too**, after your browser's own confirmation, and it can do nothing a
  click cannot: Jason Desktop opens on the list, or on an item whose id the page could have typed, or Jason's own prompt
  for such an item replaces what was on your clipboard, for an id the runtime answers, or a new terminal opens running
  your own agent host on Jason's brief for such an item that still waits, under your own permissions for that host
  (`jason session open`, in [ui.md](ui.md)). Nothing is decided by
  it, and the link's text is never logged, never repeated in an error and never handed on to another program: what the
  desktop receives is an address made again from the parsed link. A toast has no button for a session: the link is the
  UI's.

A notification plugin reaches wherever its service does — a phone following an ntfy topic, a Slack channel, a Telegram
chat, a Discord channel, a Pushover device, a Microsoft Teams channel, an inbox that Resend sends to, a Matrix room — whatever session the runtime runs in.

## 5. What happened to each one

Each notification is one `notification_sent` line in the journal, with no campaign, work item or attempt, so it never
wakes a manager. Its fields are [the kind's document](contracts/journal/notification_sent.json)'s: the notification's
id, its counts, the line it covered through, what each channel did with it, and when one last reached anybody and the
line it covered through then.

`counts.protective_failures` is how many protective actions failed in the window this notification closed: after the
line `delivered_through` names — the line the last notification that reached anybody covered through — up to
`covered_through`. A notification that reached nobody carries `delivered_through` forward unchanged, as it carries
`last_delivered_at`, so the next one counts those failures again with any new ones. Neither key is sent to a channel:
`delivered_through` is a position in the journal, and the count reaches a channel only as words in the message. A
first start walks no history: a protective failure journaled before the first
start that ever wrote a line is not counted by a pointer — the work-item list is where it shows.

`counts.event_gaps` is how many accounts had events Jason did not read in the same window, counted by account however
many gap lines one has, carried forward by a notification that reached nobody the same way, and sent to a channel only
as words. An account whose reads keep failing is not counted while they fail: a failing read skips nothing, so no span went
unread. It shows in `jason events sources`, as how many reads in a row failed and how the last one did, and in the
runtime's log, read with `jason logs`, as a warning naming the source, the code and the class. A failure that outlasts the
30 days leaves a gap, which the first read that succeeds says, and which is counted like any other.

`counts.blocks` is how many provider blocks were first said in the same window — a block whose first `provider_blocked`
line came before it was counted by an earlier pointer — and were still open when this notification was sent, counted by
block however many campaigns were told about one. It is carried forward by a notification that reached nobody the same
way, and sent to a channel only as words, beside the work items those blocks held then, which the line does not keep.

`counts.held` is how many items waited on a daily limit when this notification was sent, read as it was sent, as
`counts.approvals` is: an open wait of no attempt and no block on a waiting item whose last error is `launches_spent`, or
`responder_launches_spent`, the code a 0.30.0 runtime wrote — the count `launches.list` answers as `held`. It is not
carried forward, and a line written before 0.31.0 has none.

`counts.bounces` is how many emails bounced in the same window, counted by event: by the key every
`provider_event_observed` line of one bounce carries, in each campaign it reached, so one bounce said in three campaigns
is one. It is carried forward by a notification that reached nobody the same way, and sent to a channel only as words;
a line written before 0.43.0 has none. An event the store keeps as history says no line and is not counted; a span read
again that says an older bounce as a line counts it then ([events.md](events.md) §6).

`counts.replies` is how many replies a role judged a person's own in the same window, counted by reply: by the key
every `reply_classified` verdict on one reply carries, in each campaign that judged it, of the verdicts that name an
attempt, say the nature `person` and carry no `confined` mark, less the replies such a verdict had already said at or
before the window's start — so one reply judged in two campaigns is one, and a reply judged again later, as the manager
does when it records a person's answer on it, is not counted again. It is carried forward by a notification that
reached nobody the same way, and sent to a channel only as words; it is 0 while `Notifications:Replies` is `false`, and a
line written before 0.50.0 has none. The verdict's position decides what is counted, the run's end only when it is
said: a run whose reply an earlier pointer already counted ends into a burst that says nothing new.

A notification is a pointer. Each channel's outcome is one of `delivered`; `failed`, with its code and class — a
server still unreachable after its one retry is failed, and so is a delivery whose input the runtime's own half of the
delivery contract refuses before the plugin runs, `input_invalid` (`validation`); or `not_attempted`, with its reason,
for a channel that cannot reach anybody: `off`, `no_desktop`, `not_declared`, `unavailable` or `binding_invalid`. The
toast has a fourth, `silenced`, for a notification Windows did not show because the person switched Jason off. No
outcome is ever a failure of the parked item, the approval or the decision, and a delivery never reads, writes or
re-times any of them.

A binding or an input a pattern could not finish measuring is failed `validation_timed_out`, `transient` — nothing was
sent — and an answer it could not measure is failed `validation_timed_out`, `ambiguous`: never `binding_invalid`,
`input_invalid` or `result_invalid`, because a pattern that timed out says nothing about the value it was measuring.

`silenced` covers `disabled_for_application` (Jason switched off), `disabled_for_user` (every app switched off),
`disabled_by_group_policy` and `disabled_by_manifest`.

A delivery that failed with an answer carries that answer's message as the line's `detail`, cut to at most 500
characters, after the host has masked the values of the variables the plugin was granted and of its configuration, a
value under 8 characters excepted. An answer of class `blocked`, which the delivery family does not declare, is recorded
as `result_invalid` with the runtime's own sentence in place of the plugin's message.

`attempts` is written for every outcome but `not_attempted` — `delivered`, `silenced` and `failed` each say how many
times the channel was tried.

A transient failure is tried once more, thirty seconds later, and nothing else is ever repeated: a pointer that may
have arrived is not sent twice. Three cases write no line — every channel off (nothing is read at all), nothing of the
eight things of §1 to say by the time it is sent, and a runtime that stops while it sends, whose successor reads the
same lines and sends once. One case writes a line though nothing reached anybody: channels exist and none could, which
moves the watermark so the same lines are not said again — except what is counted in a window, failed protective work,
accounts not read, provider blocks, bounces and replies, whose window moves only when somebody was reached.

```sh
jason journal list --kind notification_sent
```

A test of one channel (§9) is no notification and writes no `notification_sent` line. It is one `notification_tested`
line of its own ([the kind's document](contracts/journal/notification_tested.json)): the test's `ntf_` id, who asked
for it, and what that one channel did with it, recorded as a `notification_sent` line records a channel, tried once;
no counts, no position in the journal and no moment anybody was reached. No reader of `notification_sent` sees it, so
a test moves no watermark, counts toward no floor between notifications and changes nothing `jason runtime status`
says of a channel's last notification.

```sh
jason journal list --kind notification_tested
```

## 6. Where you see it

- `jason runtime status --human` says what each channel did last, on its `Notify:` line — including, before anything
  has been sent, a toast with no desktop, and a plugin channel that cannot deliver now (its `readiness` is not `ready`),
  which it says first, with the reason and what is missing, and what that channel did before only after it, unless that
  was a refusal for the very reason and with the very thing missing it now gives, which it does not say twice.
- `jason status` has an optional `notifications` check: off is `absent`; a channel that failed, a named plugin that was
  not attempted, a channel that is on and cannot deliver (its `readiness` is not `ready`), and a runtime in session 0
  are `failed`, each saying why; a person's own setting — notifications
  switched off, a machine with no desktop by design — is never `failed`. Being optional, it never makes an
  installation unready. On Windows it also reads Windows' own switches as they stand when it runs, read only, since the
  runtime reads them only when it sends a toast: a switch off now — the runtime's own entry, every app, or a group
  policy — is said as it is now, whether the last toast was shown or not, and after a toast that failed, which it still
  says first and as `failed`; a switch on now after a toast Windows did not show because a switch was off then counts
  the toast again, and the check is `ok`, saying that the switches read as on now, that none has been shown since they
  came on, when the toast before they came on was not shown, and that the next one will tell. Where the switches
  cannot be read, or on another system, a toast Windows did not show is said as what Windows answered when the toast
  was last sent, and when that was; so is one the program's own manifest silenced, even where the switches read fine,
  since no switch a person reads in Settings changes it. The entry is the runtime's: Jason
  Desktop has an entry of its own under the same name, which changes nothing here.
- The runtime's log (`~/.jason/logs/`, compact JSON, one line per event) has a line for each failed channel. It keeps
  the message template and the values apart, so the line to look for is the one whose `"@mt"` is
  `"Notification channel {Channel} failed ({Code}, {Class})"`; the event's id and the logger's name come after the
  values:

  ```json
  {"@t":"2026-10-01T09:06:00.0000000Z","@mt":"Notification channel {Channel} failed ({Code}, {Class})","@l":"Warning","Channel":"ntfy","Code":"notification_unreachable","Class":"transient","EventId":{"Id":2,"Name":"ChannelFailed"},"SourceContext":"Jason.Runtime.Notifications.NotificationSender"}
  ```

- To hand an item that waits to an agent session, `jason approval get <approval-id> --prompt` and `jason decision get
  <decision-id> --prompt` print the text that briefs it, and the UI's Copy prompt button copies the same words
  (`ui.md`, "Copy prompt"). A notification carries counts and where to look; the text carries the item's identifier and
  none of its content.

## 7. The toast on Windows

- **A per-user key, nothing elevated.** At every toast the toast host ensures the key
  `HKCU\Software\Classes\AppUserModelId\ai.jason.runtime` with `DisplayName` `Jason` — written the first time, only
  read after that — from an ordinary prompt. No shortcut, no icon, no activator: a click reaches Jason through the
  `jason:` link below. It appears as "Jason" in Settings → System → Notifications.
- **The `jason:` link, beside it.** At the same moment the host ensures `HKCU\Software\Classes\jason`, Windows' own form
  for a URI scheme: `URL Protocol`, the value `AppUserModelID` `ai.jason.runtime` that says the key is Jason's, and a
  command that starts the executable with the link and nothing else — no data directory, so a click finds the runtime
  the way a `jason` typed in a terminal does. A `jason` class without that marker, this account's or the machine's, is
  another program's: it is never written over or shadowed, and the toast is shown without a click target, as it is when
  the key cannot be written; delivery never fails for it. The check reads the class key, the merged view Windows
  resolves a class through, and the program this account chose for `jason:` links
  (`HKCU\Software\Microsoft\Windows\Shell\Associations\UrlAssociations\jason\UserChoice`, `ProgId`), which Windows sends
  a link to whatever the class key says: a choice other than Jason's own class is another program's too, even where the
  key is Jason's. A machine-wide `jason` another program installs after Jason's per-user key is shadowed by it, which is
  Windows' own rule for a class both hold. The link follows the executable that last showed a toast: a
  development runtime that shows one re-points it to its own executable until the installed one shows the next, as the
  AppUserModelID's display name already follows whichever showed the last. The executable is a console program. A real
  click on a real toast, with its window or none, is not yet measured on a machine; on Windows 11 24H2 and later a
  click should open no window, and on earlier Windows a console window should show while the link is handled.
- **Shown by a child of the same executable**, `jason toast-host`, which ends once it has shown the toast and read the
  Setting, and is the only place the WinRT interop runs: a fault in it ends that child, recorded as a failed toast,
  never the runtime. What a walk saw of it is in §10.
- **What Windows adds**: at the first toast, Windows writes two entries of its own for that AppUserModelID, under
  `…\Notifications\Settings\` and `…\PushNotifications\Backup\` in the same account.
- **What `jason uninstall` removes**: all three keys, after the runtime has stopped, and the `jason:` link where its
  command names that installation's executable; one whose command is other than that installation's is named and kept,
  since it may be another installation's or a spelling of that one, and another program's is never touched.
  **What stays**: the notifications already in the notification center, which are the person's to dismiss, and Windows'
  own database of them.

## 8. ntfy, Slack, Telegram, Discord, Pushover, Microsoft Teams, Resend email, Matrix and other plugins

A notification plugin is a channel only when it is named, under `Notifications:Plugins:<id>`, with its `Binding`, which
`jason notification name <id> --binding <json>` writes (§9); a plugin that needs none is named with none, the verb
writing an empty binding, and an entry of `"Enabled": true` alone names it as well. It is granted
like any plugin, under `Plugins:Grants:<id>`, and a credential it needs is read from the runtime's environment — which,
for a runtime started at logon, is the account's logon environment rather than a shell's
([release-and-update.md](release-and-update.md) §8).

The binding is read from the settings file as a route's is, through a string store, so a value spelled like a number
reaches the plugin as the number, quoted or not ([routing.md](routing.md), "What a global binding cannot express"), and
a notification binding has no other door. A plugin whose binding may name something by digits alone, as Telegram's chat
id, an ntfy topic and a Slack channel's name may, takes the number as well as the text and sends it as text.

Three are published with every release from 0.32.0 on, each placed by `jason plugin install <id>`:
[ntfy](../plugins/ntfy/README.md), the reference plugin, [Slack](../plugins/slack/README.md) and
[Telegram](../plugins/telegram/README.md). A fourth, a fifth, a sixth and a seventh are published with every release from 0.52.5 on, placed the same
way: [Discord](../plugins/discord/README.md), [Pushover](../plugins/pushover/README.md), [Microsoft Teams](../plugins/teams/README.md) and [Resend email](../plugins/resend-email/README.md). An eighth is published with every release from 0.54.0 on, placed the same way: [Matrix](../plugins/matrix/README.md), for unencrypted rooms. Each README is the whole set-up from the command line, ending in a check with `jason status`; in Jason Desktop every one of the eight is set up on the Plugins page. Writing one is
[plugins.md](plugins.md) §14; what it is invoked for is the delivery contract
[`notification.send`](contracts/notifications/notification.send.md).

**From nothing to a working channel.** Five steps, each a command a person types and each a part of the plugin's page
under Plugins in Jason Desktop ([desktop.md](desktop.md#plugins)); the plugin's own README says which settings and which
binding it takes:

1. **Install it:** `jason plugin install <id>`, or **Install** under **From the catalog**.
2. **Give it its settings**, a token or a webhook say: `jason plugin set-config <id> <key>` reads the value from
   standard input and never from the command line; on the page, **Save** beside the setting. A person types a secret
   themselves, and `jason plugin list` says which settings are set and never what they hold ([plugins.md](plugins.md) §4).
3. **Allow it what it asks for:** `jason plugin grant <id> ...`, or **Allow** under **Access**; `jason plugin install
   --human` prints the grants it still lacks, each as a command.
4. **Name it as a channel:** `jason notification name <id> --binding <json>`, or **Name it as a channel** with the
   binding's fields filled in (§9). A plugin named for the first time is on; naming one again leaves its switch as it stands.
5. **Check it:** `jason notification test <id>`, or **Send a test**. A test is tried now, once, and says what the channel
   did, so a refusal of the service shows here before anything real is sent (§9).

What the commands write is the settings file's own lines (`Plugins:Config:<id>`, `Plugins:Grants:<id>` and
`Notifications:Plugins:<id>`), which are still yours to write by hand: a value written so is read at the next `jason
plugin reload`, and a channel named so is read at the next scan (§9). A key the plugin's manifest does not declare is written
by hand only ([plugins.md](plugins.md) §3).

## 9. The settings

In `~/.jason/config/settings.json`, read at every scan, so an edit applies at the next one. A live edit never
stops the runtime: a refused edit keeps the last good settings and is logged by path and type, and a start
with a malformed or mistyped file still fails, saying where — on stderr under `jason runtime run`, and after
"It said:" in what `jason runtime start` answers: the line and byte of a malformed file,
the setting's path and expected type for a mistyped one.

| Setting | Default | What it decides |
|---|---|---|
| `Notifications:Enabled` | `true` | off means nothing is read, sent or written; no verb writes it |
| `Notifications:Toast` | `true` | the operating system's own notification; `jason notification enable` or `disable` `toast` writes it |
| `Notifications:Replies` | `true` | whether a reply a role judged a person's own is said (§1); off, none wakes a pointer and `counts.replies` is 0; no verb writes it |
| `Notifications:QuietSeconds` | `60` | how long the newest line of a burst must be quiet, 1 to 3600 |
| `Notifications:MaxWaitSeconds` | `600` | how long the oldest line of a burst that never settles may wait, from `QuietSeconds` to 86400 |
| `Notifications:MinIntervalMinutes` | `30` | the least time between two notifications that reached anybody, 0 to 1440; 0 is no floor |
| `Notifications:Plugins:<id>` | none | a notification plugin named as a channel: `Enabled` (`true` unless written `false`, which `jason notification enable` or `disable` `<id>` writes) and its `Binding`, which `jason notification name <id>` writes |

**One channel on or off.** `jason notification disable <channel>` turns one channel off and `jason notification enable
<channel>` turns it on again, the channel being `toast` or a notification plugin's id; Settings → Notifications has a
switch per channel that does the same ([ui.md](ui.md)). Each is the operation of the same name (`notification.enable`,
`notification.disable`), written through the runtime's one writer of the settings file, which keeps every other byte:
off writes `false`, on takes that `false` away. It is in force when it answers, with no reload, and answers the
`notifications` section of `jason runtime status` as it then stands; a change of the channel in force is journaled as
`notification_channel_updated`, with the setting's path and whether the channel was on before and after. Neither verb
takes the CLI's default actor: whoever switches a channel is named, `--actor human:<Name>`, as for a grant, and the page
switches in the paired person's name. Taken by a role from inside a run, either is refused (`decided_inside_a_run`), and
the desktop's chat never runs them.

**Naming a plugin.** `jason notification name <id> --binding <json>` names an installed notification plugin as a channel,
with the binding that says where it delivers; `--binding-file <path>`, or `-` for standard input, reads the binding from
a file, and a plugin that needs none is named with neither. It is the operation `notification.name`: it writes
`Notifications:Plugins:<id>:Binding` whole through the same one writer, leaves the channel's `Enabled` as it stands, so
a plugin named for the first time is on, and is in force when it answers, with no reload, answering the `notifications`
section as a switch does. The binding is checked first as a notification checks it, as the settings file will hand it
to the plugin (§8): a property named like a credential, a binding larger than a notification takes, one the plugin's
own schema refuses, or one whose destination resolves to no setting the plugin declares, or to another of its settings (a key its `destination_key`
template makes of it holds `__` or `:`, or is another setting's) is `notification_channel_not_configured` with
`binding_invalid`, giving the place and the reason, and
nothing is written. A plugin that is not loaded, or does not declare the delivery contract, is refused the same way, as
`unavailable` or `not_declared`, and the toast, which takes no binding, is a validation error. Naming is written while
`Notifications:Enabled` is `false`, since it changes where and not whether. A change of the binding in force is
journaled as `notification_channel_named`, with the setting's path and, before and after, the names of the binding's
properties that the plugin's schema declares and a count of the others, never their values: an ntfy topic on a public
server is as good as a password, a name a schema leaves open can be a person's own text, and the runtime's report never
carries a binding either. No verb takes a name away; that is an edit of the settings file. Whoever names a channel is
named, as for a switch, and from inside a run naming is refused as a switch is.

**A test.** `jason notification test <channel>` sends one channel, the toast or a named plugin, a test now, and answers
what it did: `channel.outcome` is `delivered`, with the plugin's receipt where it gave one, `failed`, with the code, the
class and the detail, `silenced`, or `not_attempted`, with the reason; `on` says whether the channel is turned on, and
one turned off is tried all the same, since a person checks a channel before turning it on. It is the operation
`notification.test`, delivered inside the request and off the scan, and tried once: a transient failure, which a
notification tries once more, is the answer here, and there is no quiet time, no `MinIntervalMinutes` and no queue. The message is
fixed, "A test notification from Jason: this channel works. Nothing is waiting for you.", with every count 0. Whatever
the channel did is the answer, so the command exits 0 and an agent reads `channel.outcome`. A test reaches nobody's
count: it is journaled as `notification_tested` (§5), never as a notification. Once the channel is handed the test, a
request that ends, Ctrl+C say, no longer stops it: the try runs to its end within the channel's own time limit and the
line is written, since the test may already have reached the person. On Linux a test toast has nothing to open, so it
is shown as the toast no click reaches and is never held among the ten that wait for their click (§4): a test never
ends the click-through of a real notification. While `Notifications:Enabled` is `false`
it is refused as `notifications_off`, since off means nothing is sent; a plugin nothing names, or one a notification
would not be tried on, is refused as `notification_channel_not_configured`, saying what is missing, as turning it on is.
A test is the person's own check of a channel: it takes no default actor, and from inside a run it is refused, since a
run that sent one would page the person.

- There is no verb for every notification at once: `Notifications:Enabled` is a line of the settings file. While it is
  `false`, turning a channel on is refused as `notifications_off`, which names that line; turning one off is still
  written. Nor is there one for replies alone: `Notifications:Replies` is a line of the file too, and it changes what
  is said, never a channel.
- A plugin is a channel only where §8 names it, with its binding, which `jason notification name` writes and a switch
  never does: an installed plugin
  nothing names is refused as `notification_channel_not_configured`, and so is turning on a named one a notification
  would not be tried on — the plugin not loaded, not declaring the delivery contract, or its binding refused by its own
  schema — saying what is missing. The runtime's report says the same of each plugin channel before anybody asks, as
  `readiness` and `readiness_detail`. A name that is neither the toast nor an installed plugin is
  `notification_channel_not_found`.
- What the operating system itself holds off — Jason's notifications switched off in Windows' settings, a machine with
  no desktop — is not Jason's to switch. The toast's own switch stays as it is, and §5 says what Windows did with the last
  one.

## 10. Checked by hand so far

> **Checked by hand so far:** Windows, on 2026-10-01, on one machine, and Linux, on the same day, under WSL.
>
> **Windows, on 2026-10-01, on a standard account**, on Windows 11 24H2 (build 26100), with a development build of
> 0.2.0 (`0.2.0-dev`), the change as it stood when walked, installed from its own archive by `install.ps1` over 0.1.0,
> which came from 0.1.0's own release assets: installing 0.1.0 over the network was not measured while the repository
> is private. The runtime the next sign-in started, in the
> account's own session with no console, sent **one toast and one ntfy message per burst**, each carrying the counts
> and nothing else: five approvals parked ten seconds apart made one pointer, "5 approvals are waiting in Jason.", on
> the screen and on the topic. The two children it started for that pointer were each gone within a second of being
> seen, and no window came from Jason's process tree while a watcher that saw its own control window was looking.
> **A raised question was notified**; an approval approved and a question answered by hand were not, and nothing
> more was sent across three quiet windows. **A sign-out inside the quiet window sent nothing**, and the runtime the
> next sign-in started sent one pointer covering both parks once its start grace had passed. A server host the ntfy
> package was not granted was recorded `failed`, `http_host_not_allowed`, `permanent`, and `jason status` named it.
> **Switched off in Settings**, the toast was recorded `silenced` (`disabled_for_application`) and no banner
> appeared; the check stayed ok, with the Settings sentence, because ntfy still reached the person. Switched on
> again, the next pointer was shown. `jason uninstall` left none of the three keys; the notification center still
> listed Jason's notifications, which are the person's to dismiss.
>
> **Linux**, under WSL (Ubuntu 26.04, kernel 6.6), with a session bus and `gdbus` but no notification daemon and no
> `notify-send`: the runtime said at start that it had a desktop; a parked approval's toast was recorded
> `not_attempted`, `no_desktop`, "no notification daemon", and `jason status` said there was no desktop to show a
> notification on.
>
> **Not checked:** macOS, which is composed and asserted only; Windows before 24H2; a runtime in session 0, and the
> remedy for one that 0.1.0's logon task started; a toast actually shown on Linux, where the walk's machine had no
> notification daemon; and Do not disturb.
