# Jason Desktop's screens

[Jason Desktop](desktop.md)'s window draws a UI the runtime itself serves: what needs you (approvals and questions),
what work is running, planned and finished, the people it works with and what happened to each, and whether everything
is running. It is one more client of the Runtime API, with the same rights as the command line, and nothing in the
runtime exists for it alone: everything the page does is a verb you could type. What the desktop does besides, its chat,
its tray and its setup, is on [its own page](desktop.md).

## Opening it

```
jason ui open
```

opens Jason Desktop on what waits, by the desktop's own `jason-desktop:` link; `--approval <id>` and `--question <id>`
open it at one item, and `--no-open` prints the address instead, for an agent to hand to you. It asks the runtime
nothing and never opens a browser: where no Jason Desktop that takes its links is installed for your account (a
command-line install still waiting to move into the desktop), it opens nothing and refuses with `desktop_not_installed`.
On Linux it opens the desktop only where xdg-open would start it for the scheme: where your account's own default for
`jason-desktop:` links names another program, a menu cache names an entry that is gone, or Jason Desktop's entry starts an
AppImage by a quoted path (its folder's path holds a space or a quote), it opens nothing and refuses with
`desktop_links_elsewhere`, saying which and what gives the links back. Outside GNOME
and KDE, xdg-open runs the desktop it starts until that window closes, so a `jason ui open` that starts it says after ten
seconds that it handed the address on (`opener_timed_out`) and ends 0: the desktop opens all the same.

Jason Desktop pairs its own window with the runtime at each start, by `jason ui pair`, which prints a link that pairs one
page, once, within 60 seconds, and opens nothing ([Paired pages](#paired-pages)).

On Windows and Linux a toast's click opens Jason Desktop through a `jason:` link: `jason://attention` for the list of what
waits, `jason://attention/approvals/<id>` and `jason://attention/questions/<id>` for one item, each on the desktop's
Needs you ([desktop.md](desktop.md), Links), as `jason ui open` opens it. Where no Jason Desktop that takes its links is
installed for your account the click opens nothing, and a link Jason does not know opens nothing either
([notifications.md](notifications.md), §7).
`jason://attention/approvals/<id>/prompt` and `jason://attention/questions/<id>/prompt`, the toast's Copy prompt button,
put that item's prompt on the clipboard and open nothing: the text of [Copy prompt](#copy-prompt) below.
`jason://attention/approvals/<id>/session` and `jason://attention/questions/<id>/session` start an agent session on
that item, as `jason session open` does ([Open an AI session](#open-an-ai-session) below). Windows learns these links when
the first toast is shown; before that a browser has no program for them. The `jason:` scheme is the runtime's and its
command line's; Jason Desktop's own links use another, `jason-desktop:`, which opens a page of the desktop's window and
never touches `jason:` ([`desktop/README.md`](../desktop/README.md), Links).

If nothing is installed, `jason ui pair` says so with the code `ui_not_installed`, names `jason ui install` as the fix and the two directories below.

## Where the page comes from

The runtime serves `<data>/ui/custom/` when it holds a build (an `index.html` and a `manifest.json`), else
`<data>/ui/default/` when that holds a build. It serves those files and nothing else, under
`Content-Security-Policy: default-src 'self'; frame-ancestors 'none'; base-uri 'none'`. The page may open connections to its own origin and to no other.
Every file is served by the exact name its directory holds: a request in another case or another spelling of the same
name serves nothing.

The default build is the release's: `jason ui install` downloads the release's `jason-ui.zip`, checks it against the
release's `checksums.txt`, and swaps it in as `ui/default/`. Jason Desktop runs it at a start where the runtime is its
own version and `jason status` finds the UI the runtime serves missing or not in order, the install guide runs it, `jason update apply` runs it at its end,
and `jason status` names it where the default build is missing or another release's. A build from source has no
published UI to fetch.

To try a build that is not the installed one, a CI run's `jason-ui.zip` say, unzip it into `~/.jason/ui/custom/` and
start Jason Desktop, whose window draws whatever the runtime serves; `jason status` and `jason runtime status --human`
say which build is served, with its version and digest. Delete `custom/` to go back to the default.

### Files the UI does not trust

A build of the UI, the release's or a custom one, may hold under `sealed/` content the UI does not trust, and the
runtime serves it unable to act. This is a rule of the server about a directory of the layout, named exactly `sealed`,
in lower case, as `assets/` is one about caching: it applies to every file under `/ui/sealed/` whatever the file is
called, never to a file by its name, and a build with nothing under `sealed/` is served as it was. A directory named
another way, `Sealed/` say, is no such directory: its files are served by that name under the policy above. Only pages
live under `sealed/`, files whose names end in `.html`: a sealed page loads no file, and a script or a style there
could serve only the UI itself, which would run it with its own rights, so `jason ui install` refuses any other file
there and the runtime answers a 404 for one. Every answer to a GET under `/ui/sealed/`, a missing file's included,
carries this policy instead of the one above:

`Content-Security-Policy: default-src 'none'; script-src 'unsafe-inline'; style-src 'unsafe-inline'; font-src data:; img-src data:; connect-src 'none'; media-src 'none'; object-src 'none'; frame-src 'none'; child-src 'none'; worker-src 'none'; manifest-src 'none'; form-action 'none'; base-uri 'none'; frame-ancestors 'self'; sandbox allow-scripts`

with a `Permissions-Policy` that denies each feature it names to every origin, the file's own included:

`Permissions-Policy: accelerometer=(), autoplay=(), bluetooth=(), camera=(), clipboard-read=(), clipboard-write=(), display-capture=(), encrypted-media=(), fullscreen=(), gamepad=(), geolocation=(), gyroscope=(), hid=(), idle-detection=(), keyboard-map=(), local-fonts=(), magnetometer=(), microphone=(), midi=(), otp-credentials=(), payment=(), picture-in-picture=(), publickey-credentials-create=(), publickey-credentials-get=(), screen-wake-lock=(), serial=(), storage-access=(), usb=(), window-management=(), xr-spatial-tracking=()`

and `X-Content-Type-Options: nosniff`, `X-DNS-Prefetch-Control: off`, `Referrer-Policy: no-referrer`,
`Cross-Origin-Resource-Policy: same-origin` and `Cache-Control: no-store`. A request that is not a GET, or that names
another origin, is answered before the files are looked at, with no file in it. The set sends no
`Cross-Origin-Opener-Policy`: that header acts only on a window opened by itself, and how browsers take it together
with a sandbox the policy sets is not established, so it is left out rather than relied on.

What that leaves a file there: its own inline script and style, and fonts and images it carries as `data:` addresses.
It loads nothing from any address, connects to no address, submits no form and opens no frame, worker or plugin. Only
a page of the runtime's own address may show it in a frame. The `sandbox` gives it an origin that belongs to nobody,
in a frame and opened by itself alike, so it reads nothing the browser keeps for the runtime's address, the UI's token
included, and keeps nothing of its own; it opens no window, moves no page above it to another address, downloads
nothing and shows no dialog. A request of its that got past the policy to the Runtime API would name that origin,
`null`, and the runtime refuses a request that names any origin but its own (`origin_refused`) before it reads a token.

What the rule does not stop, in plain words: a browser may look up a host name the file mentions before any policy
applies; the file can freeze its own tab, until the tab is reloaded or closed; and opened by itself rather than in a
frame, it can move its own tab to another address. None of these reaches the installation.

The build's own layout is trusted, and so is whoever can write under `<data>/ui/`, who could replace the UI itself: a
link a build places under the UI's folder is followed, and what it leads to is served under the set of the path that
asks for it.

The build of this release holds nothing under `sealed/`. What keeps a page there unable to act is tried in the browser:
a hostile page put under `sealed/` of a build of one's own, opened by itself, aims every way out it can name (a fetch,
an image, a WebSocket, a form, a pop-up, the tab's address, its own move) at a server on the loopback that answers
anything, and at a file the UI serves, and the server must hear nothing and the file must not be reached (the sealed
probe, `ui/tests/e2e/probe/`). It runs in each pull request's CI, in Chromium, Firefox and WebKit, and nowhere else.

## Paired pages

```
jason ui tokens
jason ui revoke <token-id>
jason ui revoke --all
```

Each pairing is a token the runtime keeps as a hash, with who paired and when, and when it was last used: Jason Desktop's
window holds one, and so does each browser paired with [a web interface of your own](#a-web-interface-of-your-own). A
token never expires on its own; revoke it when a page should no longer have it. A page that `jason ui pair`'s link pairs
again ends the token it held, so the list stays one row per page. The System screen shows the same list, under "Paired
browsers", the ones used most recently first and the window's own marked "this browser"; one not used for a month is
dimmed, since a private window that closed or a browser whose data was cleared never comes back for its token, and
**Revoke all other browsers** revokes every one but the window's own.

The desktop's window keeps its token in memory only and pairs afresh at each start; `jason ui revoke --all` unpairs it
too, and the window then says it is not paired until the desktop pairs it again: at **Reload** (Ctrl+R; on a Mac, Cmd+R
or the View menu), once the runtime has restarted, or at its next start. On the same port the new pairing link differs
from the page already open only after its `#`, so the page is not loaded again: it takes the new pairing where it stands.
Paired again before it has said that it is not paired, the window keeps the page shown and everything typed. Once it has
said so, it comes back to the page it showed, with the search and filters that page's address names, and keeps the words
in Start's box and in each chat's; a form not saved and an open dialog are gone, and a chat that was shown is opened again
from the sidebar. A browser you paired keeps its token in its own profile, which a command of a Codex chat may read;
revoke a browser you no longer use. The first start of a desktop that kept its window's token on disk before revokes every
UI token once, so a browser you paired must be paired again once.

## The port

The runtime listens on `127.0.0.1:52766` by default. When that port is taken it takes the next free one above it and
`jason runtime status --human` says so; `Runtime:Port` in `settings.json` picks another, and `0` lets the OS choose, as
before.

## Attention

What waits for you: approvals and questions, **Pending** or **Decided** (`jason approval list`, `jason decision list`).
Opening one shows what the runtime recorded about it, and an approval's panel says why it is there, who it reaches, from
which account and on which channel, and through which provider. A paid search of the provider's people is named "Find
people", and under its operation's intent shows its definition: each filter by its own name with the values it takes,
what it leaves out on one line, and the search's own arguments in plain words ("People to find: up to 50", "At most 2
per company" and the rest). An approval to send a message shows it under "The message as written", before the raw
request, which stays
folded: an email's sender, recipient, subject and body in that order, with the
body's line breaks; a LinkedIn message's text; a template as written, then the runtime's own example of it for this person,
labelled as an example the provider fills in. It is all drawn as text, so markup in a message appears as the characters it
is made of. One sentence under it says what is not shown: the sender's signature kept at the provider, and the
provider's tracking, which are added when it sends. A reply in a thread shows who it goes to, the channel and the text.
A message written as text (not a template) and a reply can be edited there, a message's subject and body or a reply's
body and nothing else: **Edit message**, then **Save**, which is `jason workitem update` of the message's input with
you as the actor and a reason the page words. Saving approves nothing, and the runtime withdraws the approval it was
asked under, but the row stays where it was in the list, chosen, with the new text, and says the text is saved and that
Jason asks again with it when it next takes this work; where a read of the work item fails it says it could not be read,
and where the work ended another way it says how. No control acts on the withdrawn approval again while the page is
open. When a pending approval of the same work item is listed, matched by the work item alone, the row becomes it in
place, still chosen, and Approve belongs to that one; if its text is not the one saved, because something changed the
work item after the save, its panel says so. If that approval was decided before the list held it, or the work ended
another way, the row goes as a row decided elsewhere does. The list's counts do not fall because of the edit. The
page learns that the runtime asked again from the journal: a line that names the work item has each list holding the row
read where it stands at its next read, and an approval's open panel also watches for the new approval for half a minute
after the save. The kept row is the page's own memory, the same in
Attention, a campaign's Sequence, Needs you and an agent's chat: a reload of the page forgets it, and the row comes back
when the runtime has asked again. If the
text changed while you were editing, Save writes nothing: the page says so, shows the new text and keeps yours in the
box. A card is checked against its work item before it offers **Approve**, and again at the press: the approval's
subject, the arguments the runtime parked, is compared, as whole documents and whatever the order of their keys,
with the arguments the work item holds now, and the person with the item's own. Where they differ, whether the text
was changed by the AI in a chat or in some other way, Approve is not offered and one sentence says the text changed
and Jason will ask again. The AI in a chat may go on editing a parked message when you ask it to, and nothing is sent
without a new approval. The runtime's own sentence is shown for a refused edit, and what you typed stays in the box.
A row above the list narrows it to **All**, **Approvals**
or **Questions**, each option with how many of its kind are listed, the chosen one ticked so that it is told apart by
more than its colour, and "Shown: N" saying how many the list shows. The filter belongs to the screen alone: it is never
stored, never part of the page's address and never sent to the runtime, and it goes back to All when nothing at all is
listed, so whatever arrives next is shown. After a decision, the next item opened is chosen among the items the filter
shows. Approving, rejecting and answering are the person's, here as on the command line, and so are the two buttons that
brief an agent on one item, [Copy prompt](#copy-prompt) and [Open an AI session](#open-an-ai-session).

**The send modes.** A pending approval's card carries the installation's open question, `send_modes_unset` on every
approval answer: for people who have not replied yet and for people who have, whether every message waits for you or
goes automatically. Nothing is chosen for you; **Remember this** sets `send_mode.cold` or `send_mode.warm` as you
(`jason preference set`), and the question is gone once both are set. Approve and Reject never wait on it. Once a kind
is remembered as going automatically, the mode is on, and the card says "Jason now sends messages in your name without
you reading each one first. Saying who writes and how, in Settings under "Your name and tone", helps them sound like
you.", with **Open Settings** beside it and nothing to answer. A send that was doubted shows, above the message under
"Why this message was flagged" (flagged is the screen's word for a doubt a role or a person raised), who doubted it and
why, with the sentence they wrote drawn as text (`preview.doubts`). While a mode in force goes
automatically, the installation's own or that of the card's agent (`send_modes_in_force` of `campaign.get`), and the
name or the tone is unset, a quiet line points to Settings, "Your name and tone"; while every mode waits for you it
never shows, and it goes once both are set. **Hide for 7 days** keeps it away for a week in the page's own storage,
nothing sent to the runtime; the desktop's window keeps that storage in memory only, so the line is back at the
desktop's next start. **How messages go** in Settings sets the two for every agent, each kind on its own press as
you (`jason preference set`), and **Forget my answer** gives one back (`jason preference unset`): a kind nobody has
answered waits for you on every message, and the cards ask again. An agent's **Settings** tab says what each kind goes
under for that agent and from where (`send_modes_in_force`), and sets the agent's own or gives it back to the choice for
every agent (`jason campaign set-send-mode`); System says the installation's (`send_modes` of `system.info`). A send the
mode held says why on its card, under "Why it's here", in one sentence for each of the claim's reasons: written in
Jason's chat, doubted, a reply not judged yet or judged without its kind, an answer that names no judged reply, a reply
that was not a person's, a reply marked for you, a text edited after its review, a text no review passed, and the
campaign's limit of automatic sends for the day. A send the mode let go (`automatic_mode`) says so on its card, **Sent
without asking you**, with the kind's mode and where it comes from, that a review passed its text first, and where to
change it: Settings, or the agent's own Settings tab where the agent sets its own.

## Agents

The page calls a campaign with its chat an agent: **Agents** in the sidebar, **Add to agent**, "Find an agent". It is the
harness's campaign and nothing else. Only the words on the screen change; the commands, the API fields, the addresses
and the ids keep `campaign`, and so does the rest of this page, which describes them.

Every campaign, its people counted two ways: **Summary** is where they stand now (`jason campaign summary`), and
**Activity** what happened to them today, in the last 7 days or in the last 30 days, the days of this computer's time
zone (`jason campaign activity`). A person may be in several columns, and each column's name says on hover what it
counts. A campaign's numbers, in the table and once it is open, its People tab and its Results leave archived people
out (`--exclude-archived-contacts`), as People does while Archived is not ticked; its Inbox and What happened still
show what happened with them. A search finds a campaign by its name, and the archived ones appear on request
(`jason campaign list --query`, `--include-archived`); the view, the period and both filters are part of the page's
address. Every number opens its campaign with exactly the people it counts (`jason campaign list-contacts --summary`,
or `--activity` with the period),
each with why: a person waiting for you opens the approval or the question in place, as on Attention, anybody else
opens the person's panel in place, with the page's address left as the campaign's, and a failure shows the reason the
runtime recorded, with nothing on the page that retries it. Opening a campaign shows its status,
with its kind beside it: **Sequence** where a provider campaign is pinned to it, **Adaptive** where the agent has been started, no provider campaign is pinned and none is being made (every message it sends is Jason's own; the page reads one page of its unfinished provider operations to know none is being made, and says nothing if that read fails), and nothing otherwise, a draft included; a pin whose provider campaign has gone since still reads Sequence;
it shows its people and the provider campaign it is linked to; **Add people** finds people and adds them (`jason campaign
add-contacts`). A campaign opens on its first tab, named **Sequence** where its kind is Sequence and **Paths** otherwise, which puts what is planned, what waits for you and what is running
above the now line, and ends with **What happened**, the campaign's journal (`jason journal list --campaign`),
narrowed by chips to replies, work, decisions or changes; its **People** are listed by the same counts with a search, Removed among them
(`--summary removed`), each row saying where the person stands in this campaign, its Stage word from `standing`; in Activity the tab is **People Activity**, and everything it lists is the period's, All being
everyone something happened to (`--activity people`); its **Inbox** shows its latest fifty reply lines in the order
Jason observed them, the latest first (`jason journal list --campaign --kind inbound_reply_observed`), each reply at the
moment the provider says its thread moved, the line's own moment only when it names none; the ten people Jason saw
reply last, each with their threads asked of the plugin their line names (`jason contact threads`), and a reply tied to nobody as its
channel and moment. It is read when the tab opens and when you refresh it, by its own Refresh, which it has whether
it is loading, empty or failed, or by the toolbar's while the tab is open. Its **Results** are the runtime's counts as figures,
its people now and who was contacted, replied, bounced and opted out in the period (`jason campaign summary`, `jason campaign
activity`), and the conversations a role judged interested in it (`jason reply count`, the Dashboard's own count), with nothing
divided on the page; under them, contacted and replied by the hour, day or week (`jason campaign activity-by-period`) and when Jason
last finished reviewing the agent (`jason workitem list --campaign <id> --role manager --status succeeded --order finished --limit 1`). The tab has the page's one period switch (today, the last 7 or 30 days); the period is in the address (`?period=30d`), so a reload lands on it. While nobody
has been contacted, one line says the results fill in as people get their first messages. A read of the Inbox or the Results that
failed says so over that tab of that campaign alone, never as loading, and is gone once you leave the tab; the Results' reads of
the judged conversations, the charts and the last review fail one at a time, each saying so where it would be drawn. Its **Settings** are its record, its
context as the roles read it and what each provider calls it, and in the console, last, where it is archived (below):
the campaign's moves are in its header,
beside **Add people** (in the console, in the agent's one header, with Add people at the top of its People tab), so they are within reach from every tab, each offered only where its status allows it and each
opening a dialog with an optional reason. **Pause** stops Jason releasing an active
campaign's work while what is running finishes; the provider's own sequence keeps sending until a role pauses it there.
**Resume** releases a paused campaign's work again, and **Start** a draft's for the first time (`jason campaign pause`,
`jason campaign start`, which resumes a paused one, with your reason). The Start and Resume dialogs first read the
campaign again and say what starting lets go: how many people it holds, and how messages go for people who have not
replied yet and for people who have replied, in the words of Settings and with where each mode comes from; Start waits
until that is read, and a mode that cannot be read is said to be unreadable. In the console, the last part of an
agent's Settings is where you archive it (`jason campaign archive`, with your reason): one sentence and **Archive**,
which opens a confirmation that names the agent and says an archive cannot be undone. As it opens, it reads the agent
again and what archiving cancels, every page of each (`jason workitem list` of its unfinished work, `jason approval
list` of the approvals asked and given, `jason decision list` of its pending questions), and says how many open work
items it cancels and how many of them are processing now and are stopped, how many approvals still asked of you, how
many already given whose work then never runs, and how many questions; a search being stopped is not counted among them,
and is said to still finish. Archive waits until that is read. A read that fails says what is open could not be read,
with what the runtime said or that it did not answer, that the archive still cancels it and cannot be undone, and offers
**Read again**. Where a provider's campaign is pinned to the agent, from the agent as read again or, where that read
fails, as the page holds it, it says that campaign is left as it is, keeps sending if it is live there, and cannot be
paused by Jason once the agent is archived, and how to stop it first: inside Jason Desktop, where the agent is live or
paused and its route lets Jason pause the provider's campaign (`jason route resolve --operation campaign.pause`), by
asking in the agent's chat, and always in the provider itself, the same from Settings and from **Archive…** on the
agent's row under **Agents**. One press sends one archive. The page then goes back to the list, read again without the
agent, and says the agent is archived and what was cancelled, only what there was; an archived agent's Settings say it
is archived and offer nothing, and a confirmation opened after another window archived
the agent says so. An address naming a campaign's Details opens its Settings, and one naming
any other tab it no longer has opens its first tab, named Sequence for a provider's campaign and Paths for any other agent (in the console's Live, which draws the tabs Chat, where a chat can be made, People, Inbox, Results and Settings and no Sequence, its Chat, or its People where no chat can be made; an address that names Sequence still opens it). In the console an agent is one place: its tabs
and its Chat under one header ([below](#an-agent-in-the-console)). Its **Chat** opens the campaign's one conversation,
kept by the desktop with what it showed ([desktop.md](desktop.md)); the Agents list's Chat opens the same one. An agent's
conversation is made at your first message or choice in it. The desktop's window opens on **Start**, which asks who you want
to reach and what you sell; what you send there starts a set-up chat, about no campaign yet, and
no chat is made before you send. The sidebar's **Feed** is the desktop's main chat, and the other conversations the
desktop keeps are listed in two sections, the open one marked: under **Agents** each agent that is not archived, by the
agent's name, the one active most recently first, whether or not it has a conversation yet; the first ten under All, then
**All agents**, and under any other filter every agent the filter keeps; and under **Chats** each chat about no campaign,
by its first words, the newest first, ten at a time with **Load more**; a conversation is in one section alone. A conversation is kept, and
listed, from its first turn, so a chat never sent to leaves nothing behind. A conversation leaves **Agents** once its
campaign is read as archived, and the campaign's own **Chat** still opens it; a conversation
whose campaign the runtime does not know stays. What happens in
the agents arrives in the Feed as one line each (a reply, an approval or a question waiting, an agent created,
started or paused, work that stopped, a provider block holding work), with the campaign's name opening that campaign's
conversation, and an approval or a question opening Needs you. A line carries no one's words and never starts a turn; the AI hears the lines that came with your
next message there, as records. One whose turn still runs opens running, with Stop. A set-up chat whose turn made one
campaign, with no other turn beside it, becomes that campaign's conversation, and one that made more, or ran beside
another, offers what its last turn made to pick from. An agent's header holds in **…** the agent's folder in the file
manager, named as Open in names that place, and after it **Open Claude Code in terminal** (or **Open Codex in
terminal**), a new session of that host in a terminal at the agent's folder: the host the agent's chat runs on
where Open in found it, else the first found, Claude Code before Codex, one item even where both are found, none where
neither is, none in the demo, and it leaves the window's Open in where it was. The menu on the agent's row under
**Agents** holds the two right after **Open**. Then its conversation's acts: **Rename
conversation**, which the row's menu holds as **Rename** and which there renames the agent itself, through
`campaign.update`, with the row's name made a field in place (a chat's row renames its conversation in place the same
way: Enter keeps the name, Escape or leaving the field keeps nothing, and once Enter has sent a name both wait for the
answer, thirty seconds at most, a refusal is said under the field), **Start
conversation fresh**, which begins the AI's next turn without its memory of the
conversation and keeps what is shown, and **Remove conversation**, which asks first, says the agent stays as it is and
where its pause and its archive are, then takes the conversation off this computer, and the AI host keeps its own
transcript of it; a set-up chat has them in its own bar as **Rename**, **Start fresh** and **Remove**. What the desktop refuses is said in its own words.
A file dropped on a chat's message box, or on the box of **Start**, puts its path in at the cursor, quoted, one for each
file, as a terminal does. It goes in single quotes, which PowerShell, Git Bash and the macOS and Linux shells read as
written, a UNC path among them. On Windows, a name with a quote (`'` or a typographic one: `‘ ’ ‚ ‛`) goes in double
quotes instead. If that name also holds `$`, a backtick or a typographic double quote (`“ ” „`), or is a UNC path, its
quotes are doubled for PowerShell, and Git Bash reads it wrong. Where a path cannot be read, as for a file dragged from a web page, the box says so.
An agent's chat shows,
under its conversation, that agent's approvals and questions waiting for you as cards, read from the runtime and never
from what the AI wrote. An approval's card says who it reaches, from which mailbox (for a reply in a conversation, from
the account this conversation is in, which it does not name), on which channel, and the subject and text, or a search's
definition and arguments as on [Attention](#attention), with **Approve**, **Edit** (a message written as text),
**Reject**, which asks once, and **Details**, which opens it in Needs you; a question's card has its options as buttons
and a box for your own answer. Under the mailbox an email goes
from, the card says the sending name the provider holds for that mailbox now, that it holds none, that the provider does
not list the mailbox now, or that the name could not be read and why: read when the card is drawn, never from what the AI
wrote, and not part of what you approve, so it changes no button. A card leaves once the item is decided, there or
anywhere else.

## Performance

The whole operation over time, from the same counts as the Agents page's Activity: what happened to people today, in the last
7, 30 or 90 days, across every campaign not archived or the ones chosen, each person counted once however many campaigns
count them (`jason campaign activity` and its `total`), archived people left out of every number, chart and list
(`--exclude-archived-contacts`). Two charts show contacted and replied people by the hour today,
by the day over 7 or 30 days and by the week over 90, in this computer's time zone (`jason campaign activity-by-period`):
a person counted on two days stands in both bars and once in the number above them. A count's tile lists its people
under the tiles, the latest to whom it happened first, grouped by that day, each with the campaigns that count them and
what happened (`jason campaign list-contacts --activity` with the campaigns and the period); a bar lists that hour's,
day's or week's. Opening a person shows them beside the list as People does, with the same tabs. The period, the
campaigns, the count and the bar are part of the page's address.

## Work items

Three tabs over the same filters: **Now** is what is running and what waits for your approval, **Planned** is what
will run, soonest first and grouped by day, and **Done** is what finished, newest first, with a chip that narrows it to
failures. Each tab's number is `jason workitem count` for that tab's statuses and filters. The filters are a campaign
and a person, each a search that opens on the first few and asks the runtime as you type (`jason campaign list
--query`, `jason contact list --query`: any part of a name, company, title, email, phone, profile link or custom
field's value), a kind, a role, and one day on Planned and Done: the day work is due, or the day it finished, stepped a
day at a time. They are part of the page's address, so a reload or a link from another screen keeps them. Opening an
item shows what the runtime recorded about it: its facts, its attempts, its input and its history; a failure is shown as
the error the runtime recorded, with its class and the attempts it used. Open work can take a new priority, start and
due time, or be cancelled with a reason, through `jason workitem update` and `jason workitem cancel`; work waiting for
your approval can be approved or rejected right there, as on Attention.

## People

Everyone Jason knows, as a table of Name, Company, Channels, Stage, Campaign and Last activity, the person something
last happened to first (`jason contact list --order activity`, two hundred at a time, more on request), with a search, a
campaign filter and the archived on request, all part of the page's address. Under the search sit an All chip and a
chip for each live count of a campaign's summary, Removed apart (`jason contact list --summary`): a chip keeps the
people that count counts. A chip shows its number whenever there is no search (`jason campaign summary`, one campaign's
own when the list is narrowed to it); while Archived is not ticked the page asks it to leave archived people out
(`--exclude-archived-contacts`), as the list does, so a number is the people its chip lists. Beside a search a chip shows
its word alone: a count knows no search.
Stage is where the person stands in the campaign the row shows, each count in its one word with the runtime's own
definition on hover (`standing` on each campaign of `jason contact get` and `jason contact list`). A person in several
campaigns shows the one the list is narrowed to, else the one their latest activity is in, else their newest not
excluded, with "+N" naming the others; under a chip, the first of those that holds the count; a person on no campaign
shows dashes. While a new list is on its way the rows stay as they were fetched. Last activity is the newest journal
line about the person, of any kind. Opening a person
shows where they are and their local time, the campaigns they are on, an excluded one outlined, and **Add to agent**
(`jason campaign add-contacts`). The **Timeline** puts their open work above the now line and what happened to them
below it: the journal's lines about them (`jason journal list --contact`), narrowed by chips to replies, work, decisions
or changes, with their additions to and exclusions from campaigns in place. Under All, a person's timeline also holds the
messages the account sent to them, as "Sent from the account", under no chip; a campaign's timeline holds none. **Details** is their record: channels,
facts, custom fields, and what each provider calls them. A person a provider knows has their threads there, read from
the provider only when the section is opened (`jason contact threads`, and `jason contact thread` for one), outside any
work item: the runtime takes only the route's half of the claim, the plugin is loaded and available, it performs the
operation, and the route's binding passes its checks, and skips the rest of it, and with it the attempt, provenance, the
journal, pins, approval and retry; it has no bound of its own, running outside the handler pool `Dispatcher:MaxParallel`
sizes, one child each. The runtime passes a message's body through as the provider holds it; the page parses it where
nothing can run or load, and shows only its structure, emphasis and web or mail links.

## Copy prompt

The panel of an open approval or question on Attention has a **Copy prompt** button. It puts on the clipboard the text
that briefs an agent session on that one item, so a person can paste it into whichever agent host they use: what waits
and its id, the campaign's id and the folder recorded for it (the project's folder when the campaign has none, the
harness root when neither does), the skill `approvals-and-questions` and the line that installs it for the host, what to
read through the command line and what to bring back, and that the session decides nothing — approving, rejecting and
answering stay with the person, and so does a standing approval. The text holds nothing of the item itself, not what it
is about, a preview, the question's words or its options: the session reads the item live. The command line prints the
same words with `jason approval get <approval-id> --prompt` and `jason decision get <decision-id> --prompt`. The text
for an approval is [prompts/approval.txt](prompts/approval.txt) and for a question [prompts/question.txt](prompts/question.txt),
as the command line prints them for the recorded exchanges under `docs/api/fixtures/`; the page's test holds the button to
those two files, and the command line's test holds them to the command line.

## Open an AI session

Beside Copy prompt, the panel shows the command that starts your own agent host on that one item —
`jason session open --approval <approval-id>` or `jason session open --question <decision-id>` — to run in a terminal,
and on Windows an **Open an AI session** link that does the same when clicked. Either opens a new terminal window at the
folder Copy prompt names (your home folder when none is recorded), running the host the named preference
`agent.interactive_host` names (`claude_code` when it is unset), with the Copy prompt text as its first message.
Opening it decides nothing. Jason's brief asks the agent to propose only and not to approve, reject or answer; what it
may run is your host's own permission settings' to decide. An item that no longer waits starts nothing, and a host that
is not on the search path is named, never replaced by another. When a click opens nothing, the command beside it says
why: run it in a terminal and it prints the refusal and how to do the same by hand.

- **Windows** opens Windows Terminal where your account has it: `wt.exe` in your WindowsApps folder
  (`%LOCALAPPDATA%\Microsoft\WindowsApps`, where Windows keeps its alias; never one found on the search path), of
  version 1.18.2681.0 or later, the first that hands a new tab the environment of the start that ran `wt.exe`. The version
  is read from the package folder the alias names, without starting it. It runs as
  `wt -w new new-tab -d <folder> -- <host> <words>`, a new window at the folder, and `wt.exe` is
  started with the same environment the console host is: `JASON_DATA_DIR` and this `jason` first on `PATH`. Windows Terminal joins the words after
  `--` into one command line itself and splits its own arguments at every `;`, so each word is handed over in the form
  that join turns back into the word, and each `;` as `\;`: a folder or a brief with spaces, quotes, `;`, `$` or `^`
  arrives as written. Where there is no Windows Terminal, or it does not start, Jason starts the console host,
  `conhost.exe` from the system folder, with the host after `--`: once, and the command says so on stderr. Which window
  the console host shows, a plain console window or one of your default terminal's, is not yet measured on a machine.
  The console host replaces every `%NAME%` of a variable it is started with across the command line it hands on,
  before the host reads a word of it, and Windows Terminal may expand one too, so the refusal applies to both: a word
  holding such a name starts nothing, and a folder holding a `%` is opened by the console host where there is one. A host's program, a folder the brief
  names or the plugins folder whose name holds such a name is refused, the refusal naming the word, the variable and
  the way to do the same by hand, and `--dry-run` refuses the same way. Nothing is escaped in its place.
  The link works once a Windows toast has been shown, which is when Windows learns `jason:` links
  ([notifications.md](notifications.md), §7); until then the command beside it is the way.
- **macOS** opens Terminal through `open -a Terminal` on a script written to a folder of its own under the temporary
  folder, readable by your account alone, which removes itself and its folder when it runs. Terminal's shell starts
  without the CLI's environment, so the script exports `JASON_DATA_DIR` and puts the folder of this `jason` first on
  Terminal's own `PATH` (see "This installation's own `jason`" below), and names no other variable. This is composed and
  checked by tests here; it has not been watched on a Mac.
- **Linux** starts the terminal the `TERMINAL` variable names, else `x-terminal-emulator`, and gives it the host in the
  form that program documents, decided by its file name: `kitty` and `foot` take the host's words after the program,
  `gnome-terminal` after `--`, `xfce4-terminal` and `mate-terminal` after `-x`, `wezterm` after
  `start --cwd <folder> --`. A name outside that table is given the host after `-e` as separate arguments, the form
  Debian Policy 11.8.3 requires of `x-terminal-emulator`. An emulator whose `-e` takes the command as one string and
  that offers no other form, `tilix` among them, cannot take the host that way: leave `TERMINAL` unset so
  `x-terminal-emulator` is used. A `TERMINAL` that holds whitespace, is a relative path, or names a program that is not
  found falls back to `x-terminal-emulator`, and the answer names the terminal that was used.
- **This installation's own `jason`.** The window runs the `jason` of the installation the command was given, on its
  data: it is given the data directory the command runs on as `JASON_DATA_DIR`, whether
  or not that variable was set where you typed it, and the folder of this `jason`'s executable first on `PATH`, so a
  `jason` of another installation earlier on `PATH` does not answer there as the window starts; a host's own shell that reads
  a profile can put another folder first again. On Windows the two are set in the environment
  the console host is started with, `PATH` being that folder and then the command's own search path. On Linux they travel
  on the terminal's command line through `/usr/bin/env`, which sets them and replaces itself with the host, after the
  terminal's own form and before the host, since an emulator may hand its command to a server already running, which
  would not see the command's environment; a host's program whose path holds `=`, which `/usr/bin/env` would read as a
  variable, is refused with `terminal_start_failed`. On macOS the script exports them, the folder going before
  Terminal's own `PATH`. Nothing is added to the host's own words. A build run through `dotnet` rather than installed as
  one file has no such folder, and leaves `PATH` as it is. A `jason` whose folder's name holds the character that
  separates the entries of `PATH`, `;` on Windows and `:` elsewhere, starts nothing on any system, `--dry-run`
  included: no entry of the window's `PATH` can name that folder, and `jason status` says the installation is not ready.

The page reads which system it runs on from the window itself; the runtime is told nothing. `--dry-run` starts nothing
and prints the whole command, the brief included, on macOS the script, and on Windows `environment`, the two variables
the console host would be started with. Each host's own form for a first message is in
[execution-profiles.md](execution-profiles.md), §12.

### At a folder, with no item

The same verb opens a session with no item: a new terminal window at a folder, running your own agent host or a plain
shell, with no first input. It needs no approval or question and decides nothing.

```sh
jason session open
jason session open --campaign <campaign-id>
jason session open --project <project-id-or-slug> --host codex
jason session open --shell
jason session open --here --host claude_code --resume <conversation-id>
```

- **The folder.** `--campaign` opens at the campaign's recorded folder, else its project's, else the harness root;
  `--project`, named by its id (`prj_…`) or its slug, at the project's folder, else the harness root. With neither, the
  project is taken from the folder the command runs in, as every verb that takes a project and is given none takes it
  ([projects.md](projects.md), §6): the nearest marker above it names a project, or a campaign whose project it is, never
  the campaign itself, and the line on stderr says so; it then opens at that project's folder, else the harness root.
  Outside every harness folder, or where the marker is not in the folder the runtime records, it opens at the harness
  root. Of the runtime it asks only `campaign.get`, `project.get` and `system.info`, and nothing is written there or into
  any folder. The harness root counts only once it is a folder with the harness's marker; there is no fall back to your
  home folder. `--here` opens at the folder the command runs in, as it is: no marker is read there, the runtime is asked
  for no folder, and the folder only has to be there. It does not go with `--campaign` or `--project`.
- **The program.** `--host` names one of the host words; without it the host is the one the named preference
  `agent.interactive_host` names (`claude_code` while it is unset), read with `preference.list`; `--shell` opens the
  system's plain shell instead: Windows PowerShell from the system folder on Windows (never one found on the search
  path), your login shell on macOS, and on Linux the program `SHELL` names by its absolute path, else `/bin/sh`. Nothing
  follows the program on its command line but what `--resume` adds. `--host` and `--shell` do not go together, nor
  `--campaign` and `--project`, nor any of the six with `--approval` or `--question`.
- **Continuing a conversation.** `--resume <id>` has the host continue its own conversation of that id, the one the host
  itself named, instead of starting a new one: Claude Code is started as `claude --resume <id>`, Codex as
  `codex resume <id>`, each in the words its own `--help` gives, and nothing else is added. The id is a letter or digit
  followed by at most 199 letters, digits, dots, underscores, colons or hyphens; anything else is a usage error. It takes
  the host `--host` names, else the preference's, and does not go with `--shell`. Another host is refused with
  `host_cannot_resume` as soon as the host is known, before its program or a terminal is looked for. What the session
  then may do is that host's own permission settings' to decide; Jason copies nothing of the conversation and writes no
  file for it.
- **The terminal** is the one an item's session uses, on each system as above, and it runs this installation's own
  `jason` the same way: the data directory by name and this `jason`'s folder first on `PATH`. So `jason` in that window
  works with the installation the command was given.
  On macOS this form, like an item's, is composed and checked by tests here and has not been watched on a Mac; `--shell`
  there also rests on Terminal giving the script `SHELL`, your login shell, in its environment, with `/bin/sh` where it
  does not.
- **What it prints.** One object: `kind` (`folder`), `folder` (`level`, one of `campaign`, `project`, `harness_root` and
  `here`, and `path`), `host` (the host word, or null for a shell), `shell` (true when the plain shell was started),
  `program` (the path of the program started, as in an item's answer: the host's, or the shell's, `/bin/sh` on macOS),
  with `--resume` also `resume` (the id), then `terminal` and `started`; with `--dry-run` also `argv`, the host's words
  and the id among it, on macOS `script`, where they are quoted as every word of it is, and on Windows `environment`. A refusal of its own is the API's error envelope on
  stdout, said again on stderr, with exit 1: `folder_not_recorded` (nothing in the chain has a folder, and the harness
  root is not a folder with its marker; the line says what stands there), `folder_missing` (the recorded folder, or with
  `--here` the folder the command runs in, is not on this machine), `preference_unreadable`, `host_unknown` (the
  preference names a word this `jason` does not know), `host_cannot_resume` (`--resume` was given for a host Jason knows
  no words to continue a conversation of), `host_not_found` (the host's program is not on the search path),
  `shell_not_found`, `terminal_not_found`,
  `terminal_start_failed` and `runtime_error` (an answer of the runtime's that cannot be read). A request the runtime
  took and did not answer in time is the one envelope, `request_timed_out`, and no second. A campaign or project the runtime does not know is the runtime's own refusal,
  `campaign_not_found` or `project_not_found`, printed as it came; no runtime is exit 3; flags that do not go together,
  an empty value, a host word this `jason` does not know or an id `--resume` does not take are a usage error, exit 2.

### On Jason itself, with `--setup`

With `--setup`, the same verb opens your own agent host on Jason itself: at its role skills folder, with the setup brief
as its first input. It is for changing how this installation works, its roles, its plugins and its settings, rather
than for campaign work, and it decides and changes nothing by being opened.

```sh
jason session open --setup
jason session open --setup --host codex
```

- **The folders.** The session opens at the role skills folder, and the plugins folder is given to the host as a second
  folder where the host takes one: Claude Code and Codex after `--add-dir`, the other hosts not at all, as the hosts
  table of [execution-profiles.md](execution-profiles.md) says. Both are the folders `jason status` names in its `setup`
  section, read where the CLI reads its data directory. A role skills folder that is not there is refused; a plugins
  folder that is not there is not given to the host; neither is made.
- **The program.** `--host` names one of the host words; without it the host is the one the named preference
  `agent.interactive_host` names (`claude_code` while it is unset), read with `preference.list`. That read is all it asks
  the runtime, and with `--host` it asks nothing, so it opens with no runtime running. It starts no runtime and writes no
  file of Jason's; on macOS it writes the one script an item's session writes.
- **The brief** is short: two lines that say what the session is for, where the parts are read (`jason status`), what is
  never touched (the settings file while it holds plugins' secrets, anything of Jason's outside the role skills and
  plugins folders, routes and grants being changed with Jason's own commands, and a secret, which is yours to type),
  and that the skill `customising-jason` teaches the rest. It is one word of the host's command line, as an item's brief
  is, and carries no path, id or secret. The skill itself is read where `jason skills install` deployed it; the answer
  says whether it is deployed for the host it opens, from the record a deployment keeps in that host's skills folder.
  Where that record does not show it deployed, or cannot be read, the brief's last line says so to the agent too, and
  asks it to install the skill with `jason skills install --host <host>` on your yes before it changes anything of
  Jason's.
- **What it prints.** One object: `kind` (`setup`), `folder` (`level` `role_skills`, and `path`), `plugins_folder`
  (`path`, `added`, and where it was not added `reason`: `host_takes_no_folder` or `folder_missing`), `host`, `skill`
  (`name`, `customising-jason`; `deployed`, decided by Jason's receipt, the record `jason skills install` keeps in the
  host's skills folder: true, false, or null where that record could not be read; and `root`, the host's skills folder
  that was read), `program`, `terminal` and `started`; with `--dry-run` also `argv`, the brief among it, on macOS
  `script`, and on Windows `environment`. A skill placed there some other way, without the receipt, counts as not deployed. With `--human`, where the
  skill is not deployed, a second line says "jason skills install has not deployed the skill customising-jason for
  <host>: `jason skills install --host <host>` deploys it."; where the receipt could not be read, it says that whether
  the skill is deployed could not be read, and names the same command. A refusal of its own is the API's error envelope on stdout, said again on
  stderr, with exit 1: `folder_missing` (the role skills folder is not there), `preference_unreadable`, `host_unknown`,
  `host_not_found`, `terminal_not_found` and `terminal_start_failed`. The role skills folder is checked before the host
  is chosen, so with no role skills folder and no runtime the answer is `folder_missing`, exit 1. Otherwise, no runtime
  to ask for the preference is exit 3;
  `--setup` with `--approval`, `--question`, `--campaign`, `--project`, `--here`, `--shell` or `--resume` is a usage
  error, exit 2.

## Settings

**Settings** holds the theme, Light, Dark or the system's, in that order, which the runtime never hears of: Jason Desktop
keeps the choice in its own settings, so its starting page follows it ([desktop.md](desktop.md) says what a new
installation meets). Its **Notifications** section is [described below](#notifications-in-settings). Its **Feedback**
section, after Notifications, holds one switch, **Suggest feedback**, for the named preference
[`feedback.level`](contracts/preferences/feedback.level.md): on while the level is `suggest` or unset, which the person's
agent reads as `suggest`, and off at `off`. A press writes the other level at once (`preference.set`, as
`jason preference set feedback.level` does) in the paired person's name, and never unsets it; while it waits the switch
is inert, and a refusal is said in the section with the switch where the runtime holds it. A level the page does not
know is shown as it is, with no switch, and the Demo says the switch is set in Live and reads nothing. It also has an
**Update** section, the last, which shows the desktop's version and its update item, and a quiet mark while the desktop
knows of a version it has not installed ([desktop.md](desktop.md#updating)); the Demo draws none.

## Accounts

One screen for what you have connected. **Provider** is the Reply section, with **Add Reply account** wherever the Reply
accounts were read, and one card per Reply account, each one profile of the Reply CLI ([desktop.md](desktop.md#connect),
Reply). A card's head reads "Reply account" and its name in quotes, with a small mark beside the name where its profile
is not on Reply's production, whose hint, shown under the pointer and under the keyboard's focus alike, gives the
address; then its marks, at most one a channel: **Used for campaigns** for the default, **Used for email** or **Used for
LinkedIn** for every other global route of that channel's work (LinkedIn invitations among LinkedIn's, and a route of
messages, replies or the list of mailboxes and LinkedIn accounts that names no channel as each channel it serves),
**Used for other work** for those of any other work, each with a hint, shown the same way, that says it in a sentence;
and at the head's right, in the same place on
every card, one status: **Ready**, **Choose a team**, **Your answer needed**, **Not signed in**, **Signing in…** or
**Could not be read**, never "Signed in" alone. Below the head is its sign-in as two short rows, **Login** and **Team**,
the team by its name and never a number (no Team row where Reply gives it no name), then in brackets the organization the
team belongs to where Reply named one; or, where it is not signed in, who it was last signed in as. No name on a card is
set in a code font. The cards are drawn by the same code as the one Reply card of the desktop's Connect panel and act
through the same acts of the desktop. The acts on a Reply account as a whole are a row of their own under its sign-in: a
card offers **Sign in with Reply** and a key only while it is not signed in, and neither where its sign-in could not be
read; **Sign out** once it is signed in; and **Remove** where the Reply CLI holds its profile, it is not `default` and
no route that names no profile follows it as the Reply CLI's current profile, nor might, the routes not read. Adding a
mailbox or a LinkedIn account and reconnecting one go straight to the provider's link, with no box, and the desktop
opens or copies that link, which the page never shows or keeps. Signing out, removing, pausing and resuming, unblocking,
changing a daily limit and deleting each ask in a box of the desktop's own. **Add Reply account**, **Make default**, on
a ready card while Jason has no default, **Choose**, on a card whose sign-in can act in more than one Reply team and is
bound to none of them, **Change team**, on a ready card whose login is in more than one team, and **Keep it** act with
no box. Change team opens the card's dialog with the login's teams by name, the organization after each, or that it
could not be read, the current one marked, and what a pick does; a pick moves the Reply account to that team, and the
card's Team row names it, with no change said, unless the sign-in changed meanwhile, which the card then says. From the
click on Sign in with Reply, **Cancel** takes its place, the one act on: the desktop stops the sign-in, or ends one
still waiting its turn with nothing run, and the card is read again as it stands. While Jason has no default and no
Reply account is signed in,
the first card says that the first Reply account signed in is the one campaigns send through; while one is signed in,
the Reply section asks for one of them to be made the default. **Check again** is one icon at the top of the Reply
section, its hint saying it reads the Reply accounts again; no card has one of its own. A card whose sign-in changed
since the desktop noted it says the change the desktop found and offers **Keep it** and **Sign out** there, its one Sign
out, but where who signed in could not be read, which it says as that, with Sign out alone, and nothing else to do in
the Reply account, no connect and no act on a mailbox or a LinkedIn account, until one of
the two is chosen. One act runs at
a time, and the cards' acts, the sign-ins among them, are off until the desktop has answered the one asked, its dialog
closed or not, its card gone or not; an act is said done once the accounts are read again after it, so no card still
offers what it changed. A done the desktop answers with a warning of its own (`warning`), as it answers a Sign out whose
end Reply did not confirm, has that sentence under its Done, on that card alone, until **Close**, a sign-in on that
card, the next act asked in a dialog on any card, or the card going; a sign-in on another card, which opens no dialog,
leaves it. Every other finished act's panel on a card closes once a read shows that card's account changed under it:
another sign-in or login, another team, or a change to answer. An answer whose dialog was closed before it came is
dropped, but for that warning: it opens on its card once the answer comes, where the card is still drawn for the same
account and no other act is being asked. Add Reply account's refusal, an empty name's among them, is said under its
field, every other act's on its card. The page writes no setting and adds no provider. The notification channels are not
here: they are the **Notifications** section of Settings.

## Plugins

**Plugins** is a place of its own in the console's sidebar, after Accounts, with the number of installed plugins that
wait on you: one whose state word is **Needs setup**, **Cannot deliver** or **Unavailable**, and one the running release
publishes newer, a plugin that is both counted once; where none waits no number shows. Its page says under its title
what Jason is connected to, and that a plugin is set up, updated, installed or removed from there; beside its search,
**Find a plugin in a new chat** begins the chat for picking a plugin, shown only where Jason Desktop takes such a chat
(below). Its list is one list
of every installed plugin, every package the running release publishes and this installation has not installed
(`system.info`), the only packages `jason plugin install` places, and every entry the catalog says is coming soon. A row
shows the plugin's name, by its manifest's name for one installed, which opens its own page, and by the catalog's name
for the others, or the release's id where the catalog was not read; one line of description under it, the manifest's or
the catalog's, cut with an ellipsis where it is longer, its whole text the line's title; its kind in a person's words (**Outreach** for a provider, **Notifications**, **CRM and data** for a
subscriber); its state; and its acts. An installed plugin takes one state word, the first that applies: **Needs setup** (it asks for something not allowed yet; a setting it requires is not set; or it is a notification plugin no channel names),
**Cannot deliver** (its channel is on and its last notification or last test failed, the newer of the two, or its binding is refused; a run of a kind it is
told about failed in it and is tried again; or the last run of such a kind that ended failed in it, until a later run of
that kind wrote, or had already written, as the plugin's own part of the run's envelope says (a run it skipped ends
nothing, and neither does one that failed in another plugin, since a failed run answers no envelope that would tell
whether this one wrote or skipped), said with the failure's code), **Unavailable** (the runtime's own word, with its repair), **Off** (its
channel is switched off, whatever its last delivery did, or Jason's notifications are turned off as a whole) and **Working**. What it asks for and is
not yet allowed makes it wait on you, with four exceptions, each of which it works without: an environment variable,
which is only another place for a value; a folder to write in; a host its manifest names, where the manifest says
`any_granted_host` (as ntfy, Microsoft Teams and journal-forwarder do), for which any one host allowed, the manifest's or
one of your own, is enough, and none allowed is the one thing asked, but of a plugin that has a file to write instead
(it may add to files, a folder is granted to it, a setting that is no secret and no option names the file) and no address
set, which is a setting whose key is `url` or ends in `_url`: that one works with no host, as journal-forwarder does
writing a file alone, and asks for one again once it is given an address; and the journal kinds it asks to be told about,
once any of them is allowed. The list reads each subscribed kind's newest run, as a subscriber's page does; where a run is
tried again, that run says which plugin failed, and only that one is Cannot deliver, also where the plugin that failed was
removed since; the others the kind is told to, and every one while that is not known, say on their row, in place of what
they write, and on their own page that a plugin told the same facts failed, and which where it is known. Where the last
run of a kind that ended was handled by this plugin and then failed for good in another of the chain, its row says so, by
that plugin's name (handled here, then stopped at it), until a later run succeeded; its word stays Working and it counts
nowhere. Otherwise a subscriber's row says how many kinds of facts it writes, counted from the kinds it was allowed and
not from all its manifest asks for, and how many lines wait. One line under
the description says what is left to do or what happened last, cut as the description is, its whole text the line's
title, and a mark with the word, under it in a wide window, says **Update x.y.z** where the running release publishes
a newer package. A package not installed says on that line that it is in this version of Jason, and an entry coming soon
says **Coming soon** where the others have their word.

Above the list, a search field narrows it as you type: the text is cut into words, and a row stays when every word is
found, case ignored, anywhere inside its name, its id, its description, its kind's word or the catalog's keywords for
it; inside a group a row whose name or id holds a word comes before one found by the rest alone, and a search that leaves
no row says so, or, where only entries coming soon that Coming soon leaves out match it, says how many do and offers
**Show them**. On the same line, at its right, **Find a plugin in a new chat**, with "Tell Jason what you need and it
suggests a plugin." under it, opens a new chat about no campaign, begun to find a plugin: Jason Desktop starts it with
the word `plugin`, its turns tell the agent to offer one as the skill `offering-a-plugin` says and to install one only
on your yes, and while it is empty the page draws its opening line, with nothing sent as yours. The line at its top
says "Chat · finding a plugin", where a plain chat's says "Chat · no agent". The button is drawn only where
the desktop's seam names that word (`chat.begins`), so an earlier desktop draws none; where it is drawn,
a search that leaves no row names it. Under it, six filters, each with its count over the whole list: **Needs setup**, **Cannot deliver**
(Cannot deliver and Unavailable), **Update available** (an installed plugin the release publishes newer, whatever its
state), **Working** (Working and Off, a row whose own word still says Off), **Not installed** and **Coming soon**. A row
is shown when one ticked filter matches it and the search holds it. Coming to Plugins starts with every filter
ticked but Coming soon and the search empty; what you tick and type is kept in the page's memory for as long as you stay
inside Plugins, through any plugin's page and back to the list by the crumb, the sidebar's Plugins or the browser's Back,
and goes when you go to another screen of the console and come back, at a reload and at a new start; the scroll position
is not kept, and nothing is stored or asked of the runtime as you type. While Coming soon is not ticked and entries are coming, a
quiet line under the list says how many (those the search finds, once words are typed) and **Show them** ticks it. Where
nothing is installed, the release publishes nothing here and the catalog was not read, the list says that no plugin is
installed. The list is in fixed groups, each under a thin
caption and none drawn empty: **Needs you** (Cannot deliver and Unavailable, then Needs setup), **Update available**
(the installed plugins with an update not in the first), **Installed**, **Not installed** and **Coming soon**; inside a
group the installed plugins are in the order of their state words, then by name, and the others in the release's or the
catalog's order. Each row has one main act: **Fix** (Cannot deliver, Unavailable) and **Set up** (Needs setup) open the
plugin's own page, **Update** (an update and nothing to set up or fix) brings it to the release's version, **Open** (the
rest of the installed) opens its page, and **Install** places a package not installed; an entry coming soon has none. A
row of Needs you with an update has **Update** beside its act as a quiet one, and every installed row ends with
**Remove**, quiet and always shown, behind the same confirmation and the same words as on the plugin's own page. The
name, the description and the line take the room the row's other columns leave: its kind, its state word, and its acts.
The main act stands in one column at one width in every row, and the quiet Update and Remove each in a column after it, left
empty where a row has none, and with no room kept for the quiet Update where no row of the whole list, shown or not, has one; in a narrow window, where the text would have too little room, the acts go under it, still at their widths. While an
act runs, its row says so on its one line and the other acts that change anything wait. The filters' line ends with **Update all (n)**
and **Reload**, which asks `plugin.reload` as `jason plugin reload` does, and a line says how many plugins are loaded
since when and whether the last reload was accepted. A refused reload, grant or take-back is said in the runtime's own
sentence, and the page reads the plugins again, so that line is an alert with each reason the runtime gave, and it says
whether the plugins loaded before it are still in force or, as after a start that was refused, nothing is loaded.

A plugin's own page, at `#/plugins/<id>`, shows its description, its version and a link to its guide, opened outside the
window: for a package the running release publishes, the README it carries in the repository's `plugins/` folder, in
the tree of that release's own tag (`v<version>`, a candidate's included), and in `main` only for a build that is no
release, such as one from a checkout; with the manifest's homepage beside it as **Website** where that is another place
(Reply's is reply.io); for any other
package, the `https` address its manifest gives. Then its sections, numbered as steps while it needs setup, in the order its
kind draws them: a provider's are Settings, Options and Access; a notification plugin's are Settings, Options, Access,
Notifications to and Check; a subscriber's are What it writes, Options, Settings and Access. **Settings** lists what the manifest declares under `config` ([plugins.md](plugins.md) §3), each with its
label and help, whether it is required, and whether it is set: **Save** or **Replace** gives it the text typed in its
field and **Clear** takes it out, as `jason plugin set-config` and `unset-config` do (`plugin.set_config`,
`plugin.unset_config`), in the paired person's name. A secret's field hides what is typed, and no value is shown back,
a secret's or any other's, since the runtime says which settings are set and never what they hold; a setting a granted
variable gives says so and has no Clear. What you type in a field and have not saved, a secret's included, and a choice you pick
and have not saved, stay there while the page is drawn again, held in the page's memory alone and never stored, put in
the address or logged; each goes when its field is saved, and every one when the page shown changes or the screen is
taken off, as when the console asks to be paired again, and **Save** with nothing typed says to type a value first. A declared setting that takes only the texts it lists is an option instead, under
**Options**: a switch where the texts are `true` and `false`, a choice among them otherwise, which shows no value until one is in force or picked, never the first for you, and whose **Save** before a pick says to choose a value first. A plugin that declares no
settings says so, with a link to the same guide, and one written by an author who left the section out says its guide names the keys to write in the
settings file, which is still the way for a key no manifest declares. **Access** is
everything its manifest asks for, one sentence an entry, Allowed or Not allowed, with **Allow** and **Take back**, which
ask `plugin.grant` and `plugin.revoke` as `jason plugin grant` and `revoke` do, in the paired person's name. The journal
kinds it asks to be told about are one row, **Allow all** and **Take back all**, which grant and take back `*` (and take
back each kind allowed by itself). Where you granted `*` for another capability, that grant is a row of its own with
Take back, and each entry it covers says **Allowed by Allow all** with none of its own, since `jason plugin revoke` takes
one entry and never one a star grants. A host of your own allowed beyond the ones the manifest names is a row of its own
too. Where the manifest says `any_granted_host`, Access ends with **Allow a host of your own**, a field and Allow, which
asks `plugin.grant` for the host as typed, as `jason plugin grant <id> --http <host>` does; for a plugin that can write a
file and has no address set, it says it is needed only where the plugin posts to an address; the page holds no rule of its
own about what a host is, and a host the verb refuses is said in its words. The page never reads back a value it saved,
so the field is empty when the page is shown, and its help says to type the host of the address you saved, or, for a
plugin that takes no settings (ntfy, whose server its channel names), the host of your own server; after you save an
address on that page, the field holds that address's host, and what you type in it stays there while the page is drawn
again, until the page shown changes: another plugin's page, the list or another screen, or the screen is taken off, as
when the console asks to be paired again. A notification plugin has **Notifications to** its name: while nothing names it a channel, the fields of its binding
schema that take a text, a target typed as a number or a text included, each labelled by the schema's `title` for it, else by its key in
words ("Channel"), with the schema's own `description` of it under the field where it has one, and sent under the key itself, what is typed in them kept as a setting's is, and
**Name it as a channel** (`notification.name`, as `jason notification name` does), and afterwards the
channel's switch (`notification.enable` and `disable`) and, where its binding has such a field, **Change**: the same
fields, empty, since the runtime never answers what a binding holds, under the sentence that what is typed replaces what
the channel is set to now whole, so a field left empty is not kept, nor is a key of the binding written by hand. **Save**
names it again, as `jason notification name` does, with the switch left as it stands, and the page says to send a test,
since what **Check** says is of the channel as it was; **Send a test** waits while the fields are open; a refusal leaves the fields open
with what was typed, and **Cancel** changes nothing. Its **Check** says what its last notification did, and **Send a
test** sends one test now through the channel, on or off (`notification.test`, as `jason notification test` does), with
its outcome beside the last delivery: the newer of the two is the one said, and a test is said as a test. A subscriber has **What it writes**: each journal kind it is
told about, in a person's words, the first six and then **See all**, with its state (up to date, how many lines wait,
held back, tried again, or held by the plugin whose failure the run waits on, by its name, where that is another), when its last run was and how it ended (written, already written or skipped, with its reason,
as the plugin's own part of the run's envelope says, or failed with the code of its handler's failure; a run another
plugin of the chain failed is never said as failed here, but as stopped at that plugin, by its name, with the code, and
whether this one had handled the line before; Not yet while it has none) and **History**, its runs (`subscription.runs`). The kinds and the channels' tests are read each time the
list or a plugin's page is shown and each time the console reads the plugins again, whichever screen is shown, so the
count beside Plugins in the sidebar holds the same facts: as it starts, after a grant, a take back, a reload, a reload
the journal says was made elsewhere, or the stream opening again after a first read that went unanswered, so a fact
allowed after the page was drawn, or a window opened afresh, shows without leaving it. Of each kind's runs only the
newest is read (`subscription.runs` with `limit` 1), and the one before it while what was read decides nothing (a run
still running, one the plugin skipped, one another plugin failed), up to five. Each time the list or a plugin's page is
shown, those runs are read again for every kind, and `system.info` with them, never taken from what the page held before.
While it stays shown they are kept fresh by the console's own half-minute tick: `system.info`, the channels' tests and
the kinds are read again, three requests whatever the number of plugins, and runs only for a kind that moved since they
were last read or whose facts the journal's stream says were sent again (`subscription_cursor_rewound`), by the command
line or an agent say, since such a kind reads as it did before once its lines are taken; while the stream is not open,
which would say so, the runs of every kind are read. Nothing is read on the tick while the window is hidden, after the page is
left, while an act or another read is under way, while the reads that follow facts sent again (below) come sooner, or
while the focus is in a choice or a date on the page, which a new drawing would lose. Such a read draws nothing again where nothing changed, says nothing where it is refused, and leaves
what is open, typed and focused as it is; a History left open is read again where its kind's runs changed. A read of the
runs that fails keeps what was known of them until the next. History alone reads a kind's runs whole, for the kind it
opens. What the last act said, or refused, belongs to the page it was made on: it is gone when the page shown changes,
and an act that answers after the person went to another page, or Back to the list, says nothing there; the list says
what an act made on it said, and what a removal said, which takes you there;
**Send earlier facts…** asks which one kind and
since which day, choosing no kind for you, and only then sends those lines again (`subscription.rewind`, as `jason
subscription rewind --since` does), saying which other plugins the chosen kind's chain holds, which get them too. After it the page reads the kinds again,
a second later and then at longer waits, for about two minutes, and just after each moment a run is to be tried again at,
from which the waits begin afresh, until the lines of every kind sent again are taken, no run of theirs is under way and
their runs were read, thirty reads at most;
so the state word, the result and a History left open follow without the page being loaded again. A read of these that is
refused is made again and says nothing, and nothing is read once the page shown changes. The page
ends with the package's digest and how it stands against the release.

Every act on the page is a verb a person or an agent can type, and the page changes nothing the verb would not: the
page draws what the runtime says and never keeps a setting, a grant or a channel of its own. Installing, updating and removing a package,
and the catalog, are Jason Desktop's: it runs `jason plugin install`, `update`, `remove`, `search` and `info` for the
page. A refusal is said in the command's own words, a package placed while Jason was not running is said to load at its
next start, a package the update could not bring is said as a failure, and a removal that took the package off says so beside
the runtime's refusal of the reload, where it refused. Removing a package this release does not publish, one of your
own say, is asked and said as one that cannot be put back from the page; its settings and grants stay either way; a
removal made from the list stays on the list. The catalog is read once each time the page is shown, and again after an
install or an update; the description of each package not installed is asked of it one at a time (`jason plugin info`),
and that of each entry coming soon once Coming soon is ticked, and a description read is kept while the console runs; one
the desktop refused or answered empty is not asked again until the visit ends. The row of a plugin
removed while the console runs keeps the description its manifest gave until the catalog's is read, at the next visit, or
for as long as the catalog cannot be read or does not list it; any other package has no line of description until
the catalog's is read.
Where the catalog cannot be read, the installed plugins and the release's packages are still drawn, nothing is coming
soon, and one quiet line under the list says the catalog could not be read. In a desktop of an earlier
version, each package the release publishes is shown with the command that installs it, `jason plugin install <id>`,
and no row has Remove or Update.

## Notifications in Settings

**Notifications** is a section of Settings, listed after Your name and tone and How messages go. It shows what
`system.info` says of the channels, from the answer the page already holds, so it reads nothing of its own; in Jason
Desktop the page reads `system.info` again each time the window takes the focus back, beside the reload the Connect panel
has, keeps the answer it has when that read fails, and drops a read a switch's answer overtook. It says whether
notifications are on, and for each channel whether it is on and what it did with the last notification (delivered, failed
with its code and class, not shown with what Windows answered, not attempted with its reason, or nothing sent yet), with
when that was. The text a failure carried is not drawn.
Each channel has a switch, its on or off pill, which turns that one channel on or off as `jason notification enable` and
`disable` do (`notification.enable`, `notification.disable`), in the paired person's name, as the command names who
switches a channel; the section then shows the channels as the answer says them, and a refusal in the runtime's own
sentence, with the switch where it was. There is no switch for every notification at once: while `Notifications:Enabled`
is `false` in the settings file every switch is off and inert, and the section says that line is the one to change. A
plugin channel that could not deliver (the runtime's `readiness`) says what is missing: that it cannot be turned on while
it is off, with an inert switch, and that it cannot deliver while it is on, when it can still be turned off. What the
operating system itself holds off stays words: a toast Windows did not show keeps its own switch, with the words beside
it, which say what Windows answered at that notification, never the switch as it is now, since the runtime asks Windows
only when it sends a toast and asks again at the next one. In the Demo every switch is inert. The section says what the channels are for, that Jason tells the person this way
when an approval or a question is waiting, and how one channel is switched, there or with the command, in the person's
name; a notification plugin's channel is named and tested on its page under [Plugins](#plugins), which never changes the desktop toast.

## Inside Jason Desktop

[Jason Desktop](desktop.md) mounts the build as the console, which starts as the page loads over the object the desktop
puts on the page, `window.jasonDesktop`. In it a sidebar chooses what one area beside it shows: Start,
a chat, **Needs you** (this page's Attention), **Agents** and **Activity**, which follow the journal as it is written, and
**Connect**, where the agent hosts found on the machine, the model keys and the Reply connection are set up, with a
pointer to the Plugins page, where the notification channels are set up. An empty Needs you card says you are caught up and offers **Open your agents**. The other
screens, People, Performance, Work items, System, Accounts, Plugins and Settings, open in the same area, and every
screen's facts are the Runtime API's, so anything the console shows is a verb you could type. The console reaches the
desktop only through the object the desktop puts on the page and the runtime only through the API and the journal stream
(`jason journal watch` is the same stream); what the desktop does besides, its chat, its tray, its update, is on
[its own page](desktop.md).

### An agent in the console

An agent is one place: its Chat and its page's tabs, **Chat**, **People** with how many people it holds, **Inbox** and
**Settings**, under one header that stays while you move between them. The header holds the agent's name, its state and
kind as pills, its one move (Start, Pause or Resume, with its dialog) and **…** with its conversation's acts; it says no
name or state it has not read from the runtime, follows the journal's lines without a reload, and for an archived agent
shows its archived pill, no move, and its tabs to read. The People tab begins with the line the page's header used to
carry, how many people the agent holds and the provider campaign it is linked to, and **Add people**. Each tab has an
address of its own, `#/campaigns/<id>/chat`, `/people`, `/inbox` and `/settings`, so a reload, a deep link, Back and
Forward land where the address says, and an address naming the agent alone opens its first tab: Chat where a chat can be
made. Drawing the Chat
tab makes nothing: the conversation is made at your first message or choice in it, a send, a chip, or opening one of the
composer's menus, which show what the new conversation will take.

What has no address of its own, Start, a set-up chat, the Feed and the sidebar's panels, stands at the chat's address,
`#/chat`. Leaving an agent for one of them adds one entry to the page's history, so Back comes back to the agent's
tab, and Forward shows that place again. Its Chat comes back as you left it, the words typed and not sent included; a
page tab is drawn again from its address, so what was typed there, a search say, is not kept. A second place without an
address straight after the first adds no entry, so Back from it goes to the agent too.

An address naming an agent the runtime does not know, an old link say, is closed as the page closes it, saying the agent
no longer exists. When the desktop cannot open an agent's conversation, its Chat tab says why under the agent's own
header, with **Try again**. An agent with no conversation shows its unmade Chat only until one exists: once its
conversation is opened, or made in another window or tab, that conversation takes its place, carrying the words typed.
An archived agent with no conversation has none made for it: its Chat tab says that the agent is archived, and nothing
more; one with a conversation shows it.

## A web interface of your own

Jason's own screens are drawn in Jason Desktop's window alone. A web interface of your own, in a browser, works through
what stays open beside them: the runtime serves a build of yours, pairs it by the exchange that pairs the desktop's
window, and answers it on the Runtime API the command line uses.

**With none.** The runtime serves a build under `/ui/` at its address, `http://127.0.0.1:52766/ui/` by default
([The port](#the-port)). Over the release's build, a browser tab there draws one sentence and nothing else, whatever the
address names: "This is the place for a web interface of your own. To build one, ask your agent how." It has no link,
no Demo and no console, reads no pairing and asks the runtime nothing.

**The build.** A build is an `index.html` and, beside it, a `manifest.json` that holds exactly `version` and
`api_version`, in `<data>/ui/custom/` (`~/.jason/ui/custom/` by default). The runtime serves it instead of the release's
build, not beside it, under the rules of [Where the page comes from](#where-the-page-comes-from), and reads the directory
at every request, so a build placed there is served at once and deleting `custom/` brings the release's back. Jason
Desktop's window is served it too, and draws it in place of the console. `jason status` says which build is served, and
that a build's `api_version` is not the runtime's; `jason ui install` and `jason update apply` never touch `custom/`. A
build of `ui/` itself is made as [ui/README.md](../ui/README.md) says.

**Pairing.** `jason ui pair` asks the runtime for a link (`ui.open`) and prints it, opening nothing:
`http://127.0.0.1:<port>/ui/#/attention?t=<ticket>`, its ticket good for 60 seconds and for one use; with
`--approval <id>` or `--question <id>` the link names `#/attention/approvals/<id>` or `#/attention/questions/<id>` in
place of `#/attention`. The page trades the ticket at `POST /ui/session`, the one door outside the operation
catalog and the only POST without a bearer, with the body `{"ticket":"…"}` and the runtime's own address as its
`Origin`, and is answered `token`, `token_id`, `actor_id`, `api_version` and `instance_id`. The ticket is spent by that
one trade whatever happens next; a spent or expired one is answered `401` with `ticket_invalid`.

**Opening it.** `jason ui open --web` asks for such a link and hands it to your default browser, `--web --no-open`
prints it instead, and `--approval` and `--question` go with either as with `jason ui pair`. Where `<data>/ui/custom/`
holds no build the runtime would serve first, it asks the runtime nothing, opens nothing and refuses with
`custom_ui_not_installed`, exit 1.

**Talking to the runtime.** A page calls the [Runtime API](runtime-api.md) as any program does, `POST /v1/{noun}.{verb}`
with its token as `Authorization: Bearer`, and follows the journal at `GET /v1/journal.stream`, where a browser's
WebSocket, which cannot set that header, offers the token as the subprotocol `jason.bearer.<token>` beside
`jason.journal.v1`. The page's policy lets it connect to its own origin and no other, and a request whose `Origin` names
any address but the runtime's own, `http://127.0.0.1:<port>` or `http://localhost:<port>`, is refused with
`origin_refused` before its token is read. Nothing in the runtime is made for a page: what a page shows comes from the
operations the command line sends.

**What a token can do.** Everything the run token can: every operation, reads and writes, deciding work that reaches
real people included; there is one level of trust, the machine's user. A write names its actor as the caller claims it,
and the release's build writes as `human:` and the `actor_id` the trade answered, this account's name. Unlike the run
token, a UI token outlives a runtime's restart and never expires on its own: it lasts until `jason ui revoke`
([Paired pages](#paired-pages)). Where a page keeps it is the page's own choice; one kept in a browser's storage for the
runtime's origin is in that browser's profile, which a command of a Codex chat may read, and lets the page open again
from a bookmark without a new pairing while the port stays the same.
