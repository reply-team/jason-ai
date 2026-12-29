# The Pipedrive plugin

What Jason did and what came back, written down on the Pipedrive person it concerns: for each message Jason sent, once a
read of its status finds it sent ([when that is](#what-it-does)), each reply, Jason's verdict on a reply, each bounce and
each opt-out, one note on the person in [Pipedrive](https://www.pipedrive.com). Facts and classification only, never a
reply's text.

**Proven against a real Pipedrive account for its main path: notes written to real persons.** Its tests run against a
stand-in that answers in the shapes Pipedrive's API reference gives; what that reference leaves open is listed under
[Not yet proven against a real Pipedrive account](#not-yet-proven-against-a-real-pipedrive-account), each with the one
step that settles it.

## What it does

One thing: the subscription contract
[`subscription.handle`](../../docs/contracts/subscriptions/subscription.handle.md), for six journal kinds. For each line of
a kind you grant it, after Jason wrote the line, it finds the Pipedrive person by the person's email address, looks
whether it already wrote this fact on that person, and if not adds one note:

| Journal kind | The note says |
|---|---|
| `message_sent_observed` | Jason sent a message by email (or LinkedIn) in the campaign, and through which plugin. Written once a read of the send finds it sent (below). |
| `provider_send_observed` | A message went in the provider's campaign behind the Jason campaign, read from the account. |
| `message_bounce_observed` | A message Jason sent bounced: hard or soft, with the provider's own word for it; where the bounce stops the address, that Jason stopped writing to it. |
| `inbound_reply_observed` | The person wrote back, on which channel, in which campaign; that the provider marks it as asking for a meeting, where it does ([one limit](#a-line-that-comes-again)). |
| `reply_classified` | The verdict on a reply: its category, what the reply is, how sure the verdict is, and what is to be done. It is called a verdict recorded by a person where a person recorded it, and Jason's verdict otherwise; one recorded under Jason's chat marker is Jason's, and says it is not a person's own verdict. |
| `suppression_added` | The address was put on Jason's do-not-contact list. |

A note, not an activity: an activity in Pipedrive is an appointment or a task on someone's calendar, with an assignee and
a type, and a fact Jason observed is neither. The note's time (`add_time`) is the fact's own, when the message went,
bounced or arrived, in UTC and in the format Pipedrive's notes reference gives for it, "YYYY-MM-DD HH:MM:SS"
([Pipedrive's reference](https://developers.pipedrive.com/docs/api/v1/Notes#addNote), *Add a note*, `add_time`), and its
last line is a marker such as `jason:line:jrn_01K…` that the plugin finds the note by when the same line comes again.

**When a sent message is noted.** A message sent straight away gets no note until somebody asks Jason to check it; one
scheduled for a set time is checked about 15 minutes after that time, and again later while it has not gone yet. The exact
rule: the line `message_sent_observed` is written when a read of the send's status
([`message.status`](../../docs/contracts/operations/message.status.md)) finds it sent. Jason makes that read by itself for a
send the provider took for a named later moment and could still cancel, in an active campaign, first
`Dispatcher:DeferredReadGraceSeconds` after that moment (900 seconds unless set), and of an email a bounce may be about. Any
other send, one timed by the provider's own schedule among them, waits for a role or a person to ask. An answer Jason sends
in a thread (`conversation.reply`) gets no note. To ask, name the send by its work item's id, which
`jason workitem list --campaign <cmp_id of the campaign>` shows:

```sh
jason workitem create <cmp_id of the campaign> --kind provider_op --operation message.status --input '{"send":"<wi_id of the send>"}'
```

Windows PowerShell 5.1 strips the quotes inside the JSON, and the command is refused with nothing made. There, write
`{"context":{"input":{"send":"<wi_id of the send>"}}}` into a file and pass it with `--file <path>` in place of `--input`.

**Which person.** The person is found by Pipedrive's search, exactly, on the email field, and counts as found only where
one of its addresses is the address Jason holds, without regard to case. Pipedrive lets two persons hold one address.
Where several persons hold the address, the note goes to the one with the lowest id, every time, so every fact about one
person lands on the same Pipedrive person, and a line handed again finds its note there; this holds while the persons
holding the address do not change. Where someone later adds the address to an older person, or the token's user comes to
see one it could not, new facts go to that person, and a rewind writes the earlier facts again there.

**What it never does.** It never reads or writes a reply's text: no kind it takes carries one, and the one Runtime API
operation it calls is `contact.get`, for the address of the person a line names, which every kind but `suppression_added`
needs (that line carries the address itself); the operations that read a conversation are never granted to any
plugin. It changes no field a person set and deletes nothing in Pipedrive: every request is a `GET` that searches or
lists, or a `POST` that adds, and a person Pipedrive already holds is used as it stands; the fields Pipedrive computes on
the person itself move as they do for any note. It creates no deal, no organization and no activity. It
writes nothing into Jason. It creates a person only where you turn that on, and only for a message Jason sent, by any
channel, at the person's email address ([below](#creating-persons)).

**What leaves the machine** is requests to `api.pipedrive.com`. The person's email address is sent to Pipedrive in the
query of the search request, as Pipedrive's own API asks: Pipedrive finds a person by address only through a search
whose term is in the URL. The plugin host logs a request's path and never its query, so the address is in no log line,
failure or envelope of Jason's; Pipedrive's own records of the requests it served may keep it. The list of the newest
persons, which a create is guarded by ([below](#creating-persons)), has no parameter for an address and carries none. Besides the address go the
Pipedrive ids of the person and its notes, and the note itself, which carries the campaign's name and, for a reply, the
person's name as Jason holds it. With creating persons on, the address and the person's first and last name go in the body of the request
that creates the person, too.
The token goes in the `x-api-token` header of every request, as Pipedrive's reference asks, and never in a URL.

## What you need

- **A Pipedrive company account** and the API token of one of its users (next section).
- **A Jason release that publishes the package**, from 0.52.5 on, which installs it with `jason plugin install pipedrive`.

## The token

The plugin sends a user's personal API token in the `x-api-token` header. In Pipedrive, open the account menu (top right)
→ *Company settings* → *Personal preferences* → *API*, or go to <https://app.pipedrive.com/settings/api>, and copy the
token ([Pipedrive's page](https://pipedrive.readme.io/docs/how-to-find-the-api-token)). There are no scopes to choose:
"an API token is tied to a specific user and company, giving access to all user's data"
([Pipedrive's page](https://pipedrive.readme.io/docs/core-api-concepts-authentication)). What that means here:

- **Take the token of a user who sees every person**: an admin, or a user whose visibility covers the entire company. A
  person that user cannot see is, for the plugin, a person Pipedrive does not hold; with creating persons on, a second
  person would be made for a message Jason sent.
- **Every note's author is that user.** Pipedrive says that "only an admin can change the author" of a note.
- **One company per installation.** A user has a different token for each company they belong to, and the plugin writes
  into the company whose token it holds.
- **One token at a time.** Pipedrive keeps one active token per user: making a new one ends the old, which then answers
  401 (`pipedrive_unauthorized`) until you give the plugin the new one.

## Installing it

**1. Install the package.** Every release of Jason from 0.52.5 on publishes it as `jason-plugin-pipedrive.zip`, listed
in that release's `checksums.txt`, and the Jason you run installs the one its own release published:

```sh
jason plugin install pipedrive
```

**2. Give it the token.** Save it under the plugin's **Settings** on the Plugins page of Jason Desktop, or run, with
your name:

```sh
jason plugin set-config pipedrive token --actor human:<Your name>
```

Both write the token to the settings file, `settings.json`, through the runtime, which loads the plugins again in the
same act. `set-config` asks for the token without showing it, or reads it from standard input, and never takes it as an
argument, so it stays out of your shell's history. In a terminal whose input is not the console, Git Bash's own window
(mintty) or `ssh` without `-t`, it asks for nothing and seems to hang: there pipe the token in or read it from a file of
your own, `jason plugin set-config pipedrive token --actor human:<Your name> < token.txt`, and delete the file afterwards.
To keep the token out of `settings.json`, give it instead as a variable of the runtime's environment,
`JASON_Plugins__Config__pipedrive__token`, and restart the runtime; or set `PIPEDRIVE_API_TOKEN` in the runtime's environment and grant
the plugin that variable (`--env PIPEDRIVE_API_TOKEN` below). The key `token` under `Plugins:Config:pipedrive` comes first, the variable after
it. Why a secret may be kept out of `settings.json` is in [docs/plugins.md](../../docs/plugins.md), section 6
(`host.config`).

**3. Grant it what it asks for**, each with your name:

```sh
jason plugin grant pipedrive --http api.pipedrive.com --actor human:<Your name>
jason plugin grant pipedrive --api read --actor human:<Your name>
jason plugin grant pipedrive --subscription '*' --actor human:<Your name>
```

`--subscription '*'` admits the six kinds; name one kind at a time instead to take fewer. Add
`jason plugin grant pipedrive --env PIPEDRIVE_API_TOKEN --actor human:<Your name>` only where the token is in
`PIPEDRIVE_API_TOKEN`. While the key `token` holds it, from the settings file or the `JASON_` variable of step 2, the
plugin never reads the variable, and neither `jason plugin list --human` nor `jason status` asks you to grant it.

A run that ends `capability_not_granted` was not granted the host at all, or a host other than `api.pipedrive.com` was
granted (the plugin asks for that one host, so another is dropped when the plugin loads). The read family is what
`contact.get` needs, and five kinds call it to find the address of the person their line names: `message_sent_observed`,
`provider_send_observed`, `message_bounce_observed`, `inbound_reply_observed` and `reply_classified`. Without that family a
line of those five that names a contact ends `plugin_exception`, the host's code, since the run has no `host.call` to
make. A `suppression_added` line carries the address itself and needs no read: it is written with the family or without
it. The optional `plugin_grants` check of `jason status` names a plugin granted nothing of a capability it asks for, by
the capability's key (`Api` for this family), and `jason plugin list --human` gives the grant that mends it.

**4. From then on**, each new line of a granted kind becomes a note. A kind starts after the journal's last line, never at
its beginning. Older facts come only when you ask for them, by `jason subscription rewind`, which is safe: a fact already
written is found and not written again.

## Creating persons

By default a fact about a person Pipedrive does not hold is skipped. To have the plugin create the person for a message
Jason sent, set `create_persons` to `true`. The command comes first, because it changes only its own entry of the settings
file and so cannot damage the rest of it, and it reloads the plugins in the same act:

```sh
echo true | jason plugin set-config pipedrive create_persons --actor human:<Your name>
```

Or write the key by hand, in `~/.jason/config/settings.json`, and run `jason plugin reload`. The line below shows only the
key to **add**: put it inside the `Plugins` object the file already has, and inside its `Config` object where it has one,
beside what is there. Never paste it in place of the file, which may hold `Routes`, `Roles` and grants for other plugins,
and never as a second `Plugins` key beside the first.

```json
{ "Plugins": { "Config": { "pipedrive": { "create_persons": "true" } } } }
```

Write it as the quoted text `"true"`, as above, or with the command. The boolean `true`
without quotes also turns creating on, since a setting comes to a plugin as text and arrives as `True`, which the plugin
reads without regard to case; but it is not one of the two texts the manifest lists, so `jason plugin list` and the
Plugins page say the key is set without saying which. Any other value leaves creating off.

The command takes the two texts the manifest lists for the setting, `true` and `false`, and no other, and `jason plugin list`
says which of the two the key holds; a value written by hand that is neither is listed as set without saying which,
though the plugin reads `True` as on.

Only `message_sent_observed` creates. Its lines are handled one at a time, and before it creates, the plugin searches once
more and then also reads the hundred newest persons of the company from Pipedrive's list of persons, newest first by add
time, which is not the search, and uses a person that holds the address in either. That read is the last before the create;
its URL carries no address, it costs 10 of the company's daily request tokens, and it is made only where a person is about to
be created. If Pipedrive's list shows a person just made, it closes the two ways a duplicate could follow while the search
does not: two sends to one new address handled one after the other (two campaigns, or an email and a LinkedIn step, in one
scan), and one send whose run fails after the person was created, and is tried again (the check of the notes after a 429,
or the note itself after a 500 or an unreadable answer). A duplicate person can still follow where Pipedrive's list does not
show the person just made either, or where more than a hundred persons were added to the company between the first creation
and the retry, a bulk import say; or where a person holding the address has an add time that another client set in the
past, since the list is newest first by add time and such a person may not be among the newest hundred (a person this plugin
makes is stamped by Pipedrive at that moment). Pipedrive's pages say neither that its list shows a new person at once nor that it lags
([not yet proven](#not-yet-proven-against-a-real-pipedrive-account), item 8). A person the token's user cannot see is found
by neither read. The plugin deletes and merges nothing: you merge two persons in Pipedrive. No number of seconds is promised
as safe, because how soon Pipedrive shows a new person is Pipedrive's, and its pages do not say. A create whose answer was lost, came
back as an answer Pipedrive's reference does not describe, or was a 5xx other than 503, is not tried again, since the
retry could make a second person: it ends `pipedrive_create_unconfirmed` ([below](#failures)). The person
is created with the address as its primary email, and with the first and last name Jason holds where both are set, else
the one name set, else the address as the name; with no organization, which in Pipedrive is a record of its own. Every
other kind about a person Pipedrive does not hold is skipped (`person_not_in_pipedrive`), creating on or not, the same rule
as the HubSpot plugin's. That rule has a price: a fact about a person Pipedrive does not hold is skipped, not kept for later.
A send read from the account's events shares its note with the message Jason sent where both lines carry the provider's
message id ([below](#a-line-that-comes-again)). A step the provider's own sequence sends, which Jason reads only as an
event, writes no `message_sent_observed`, so it creates no person: in a campaign whose messages a provider's sequence
sends, creating makes nothing, and a person gets notes only once they exist in Pipedrive. A reply, a verdict or a bounce that comes before any
message of Jason's made the person is skipped; so is one that runs while Pipedrive's search does not yet show a person a
message of Jason's has just made, since these kinds look only through the search
([not yet proven](#not-yet-proven-against-a-real-pipedrive-account), item 8). A skip is no failure and is not tried
again: rewind its kind to that line once the person shows. A bounce makes no person itself, but it is about a message
Jason sent, and that message's own line creates the person: where creating was on when the send was read, an address that
bounced has a person, with the send's note on it.

**A message of any channel creates the person.** A person is made for a message Jason sent by any channel, a LinkedIn
step's as much as an email's, and it is made at the person's email address as Jason holds it, which that message may not
have gone to. A person made this way carries no note of an earlier opt-out: an opt-out about an address Pipedrive held no
person for was skipped, and Jason's do-not-contact register is kept per channel, so a person whose email address is on
it may still be sent a step of another channel, and that step may make the Pipedrive person.

**Bringing in earlier sends.** Sends from before you turned creating on made no person. Only a send whose status was read and found
sent has a line to rewind; ask for the read of the others first ([how](#what-it-does)). To
bring them in, do both steps, in this order:

1. Rewind `message_sent_observed` to the first send you want written, and let it catch up (`jason subscription list`
   shows where the kind stands).
2. Then rewind the other kinds the plugin takes about a person (`message_bounce_observed`, `inbound_reply_observed`,
   `reply_classified` and `suppression_added`) to the same point, so that what happened after each send lands on the
   persons step 1 made. A fact whose note already exists is found and not written again, as for any line that comes again
   ([below](#a-line-that-comes-again)): the check reads every note of the person, eight pages of 100 at most, so this
   duplicates nothing on a person that was there before.

Step 1 alone leaves a person for everybody those lines name since that point, among them people who have opted out or
bounced since, with no note of that, because those lines were skipped while the person did not exist; and the plugin does
not consult Jason's do-not-contact register before it creates. Pipedrive's own automations may take a new person for a new
lead, so do not leave the persons between the two steps longer than you must.

## What becomes of each line

`jason subscription runs --kind <kind>` shows each line's run and the envelope the plugin answered, under the key
`pipedrive`:

- `{"outcome": "written", "person": "<id>", "note": "<id>"}`: the note was added.
- `{"outcome": "already_written", "person": "<id>"}`: the person already has this fact's note; no note was written.
- `{"outcome": "skipped", "reason": "…"}`: no note was written, and this is no failure. The reasons:
  `no_contact_on_line` (the line names no contact), `contact_not_in_jason`, `no_email` (Jason holds no email address for
  the person), `person_not_in_pipedrive` (and the kind is not one that creates, or creating persons is off),
  `channel_not_email` (an opt-out of a phone number or another channel).

## Failures

| Code | Class | Means |
|---|---|---|
| `pipedrive_token_missing` | permanent | No token in the settings or the environment. |
| `pipedrive_unauthorized` | permanent | Pipedrive refused the token (401): paste a current one. A token replaced by a new one ends this way. |
| `pipedrive_forbidden` | permanent | Pipedrive did not allow the token's user the request (a 403 in JSON), or the account reached a limit for an entity. |
| `pipedrive_account_closed` | permanent | The company's account is not open (402): a trial that ended, payment details missing. |
| `pipedrive_gone` | permanent | Pipedrive no longer serves the request (410): the plugin needs an update. |
| `pipedrive_rate_limited` | transient | Pipedrive's limits (429), the burst one or the company's daily budget; or the HTML 403 Pipedrive's edge answers traffic that goes on after a 429. |
| `pipedrive_unavailable` | transient | Pipedrive did not answer, timed out (408) or failed (5xx; at the create, a 503 only). |
| `pipedrive_refused` | permanent | Any other refusal of a request, a refused create among them. Pipedrive's search takes a term of at most 100 characters, so every line about a person whose address is longer ends this way; a permanent failure ends that line only. |
| `pipedrive_answer_unreadable` | transient | An answer that worked by its status and is not the one Pipedrive's reference describes (`success` true and the data the step expects, an id where a note was written), at the search, the list of the newest persons, the check or the note; a page of notes over the plugin host's cap on an answer (4 MiB by default) is cut short and ends this way too. The cap counts bytes: a page of a hundred notes longer than about 40,000 characters of Latin text (fewer in other alphabets, which take two to three bytes a character) is over it, and Pipedrive's reference names no maximum for a note's length. Nothing is taken as found, and no note is written. It is tried again because every attempt searches and reads the notes before it writes; a page over the cap ends the same way each time. |
| `pipedrive_create_unconfirmed` | permanent | A create whose answer was lost (no answer, a timeout), was not the one Pipedrive's reference describes, or was a 5xx other than 503 (500 and the codes its reference does not list for the endpoint; a 503 is its "Scheduled maintenance" and stays transient): the person may have been made, and nothing is tried again, since a retry could make a second person. Look in Pipedrive for the person, then rewind the kind to that line (below): the check then finds the person, or creates it. |
| `pipedrive_search_incomplete` | permanent | The search says more persons hold the address than one answer gives, so the plugin cannot choose the lowest id, and no note was written. |
| `pipedrive_check_incomplete` | permanent | The person has more than 800 notes, more than the check reads (eight pages of 100), so no note was written. |
| `runtime_answer_lost`, `runtime_timeout` | transient | The plugin host's codes: Jason's answer to the read of the person (`contact.get`) was lost or late. The host calls that ambiguous, since a call may have acted; a read changes nothing, so the plugin hands it on as transient and the line is tried again. |

**Memory.** The check reads a person's notes 100 at a time, and the plugin asks the plugin host for 512 MiB, which the host
counts as everything a run reads and parses. That figure is measured against the test stand-in: at the host's default of
64 MiB the check ends on its first page where that page holds a hundred notes of 15,000 characters, and the longest check
the host's cap on an answer allows, eight pages of a hundred notes of about 40,000 characters, about 4 MiB each, fits in
384 MiB and not in 256; the host counts the pages read before a page with it. A page past that cap ends
`pipedrive_answer_unreadable` (above), with no note written. 512 MiB is also the most a default installation allows
(`Plugins:Limits:MaxMemoryMb`). An installation that lowered that ceiling below 512 refuses this package's manifest
(`field_invalid`), a package problem, which holds every plugin back. At a reload the whole reload is refused, every other
plugin's change with it, and the plugins already running keep running. At a start no plugin is loaded at all. A package
`jason plugin install` placed stays in the plugins folder when the runtime refuses its reload, so the next start comes up
with no plugins. The way out, in this order: raise the ceiling to 512 or more, or run `jason plugin remove pipedrive` (the
runtime must answer; one that came up with no plugins does), which moves the package aside, asks the reload, and removes a
package the plugins in force do not hold whatever the reload answers; then run `jason plugin reload` if you raised the
ceiling.

A transient failure is tried again later, by the subscription's wait, by default three times
(`Subscriptions:TransientRetries` and `Subscriptions:RetryBackoffSeconds`); then, like every other failure, it is
final for that line: Jason writes a `subscription_failed` line and the kind moves on to its next line. A message names the step and the
status only, never the token, an address or Pipedrive's own words.

**Beside another subscriber.** Every plugin granted a kind shares that kind's one chain and its one position in the
journal: each line goes to the plugins one after another, in plugin-id order, which is alphabetical by the plugin's id, unless
`Subscriptions:Order:<kind>` says otherwise
([docs/plugins.md](../../docs/plugins.md), section 16). One plugin's failure keeps the line from no other: a line a plugin
before this one failed still comes to it, and one this plugin failed still goes to every plugin after it, though while Jason
tries a transient failure again the plugins after it wait. To bring a line back to the plugin that failed it, rewind the
kind to that line, which hands it to the whole chain again from the first plugin.
`jason subscription runs --kind <kind>` shows how each plugin ended. A line whose note was already written is found and not written twice.

**The daily budget is the company's.** Pipedrive gives each company a daily budget of request tokens, "30,000 base tokens
× subscription plan multiplier × number of seats", shared by every user and every integration of the company and reset
at midnight server time ([Pipedrive's page](https://pipedrive.readme.io/docs/core-api-concepts-rate-limiting)). A line
costs about 50 of them: 20 for the search, 20 for each page of 100 notes and 10 for the note. A line that creates a person
costs about 85: the search twice, 10 for the list of the newest persons, 5 for the person, one page of notes and the note.
A one-seat company on the lowest plan has room for about 600 lines a day if nothing else uses the budget.

**A token that stops working loses the lines until you mend it.** While the token is missing (`pipedrive_token_missing`),
refused (`pipedrive_unauthorized`, after a new token replaced it), not allowed (`pipedrive_forbidden`), while the account
is closed (`pipedrive_account_closed`), and while the daily budget is spent (`pipedrive_rate_limited`, once its
retries are spent), every line of a granted kind ends that way and is not written. Nothing tells you so: none of Jason's
notifications is about a failed subscription, so look for yourself, with `jason journal list --kind subscription_failed`,
whose lines name the kind and the line, or `jason subscription runs --kind <kind>`. To bring those lines back, mend the
cause first (a current token, a user allowed the request, an open account, or the next day), then rewind each kind to the
first line that failed:

```sh
jason subscription rewind --kind <kind> --line <jrn_id of the first failed line> --actor human:<Your name>
```

The kind hands every line from that one on again, and a line whose note was already written is found and not written
twice.

## A line that comes again

A line can be handed to the plugin more than once: after the runtime restarts in the middle of its chain, on a retry,
and after a rewind. The plugin therefore reads the person's notes before it writes, every time, as a list and with no
window of dates, and writes nothing where one carries the fact's marker. A message Jason sent and the same message read
from the account's events share one marker where both lines carry the provider's message id, so they make one note,
however far apart their moments are.

The list is not a search index, and Pipedrive's pages say nothing of it lagging behind a note just added. A second note
remains possible only in these cases:

- **A send whose status read gave no message id.** `message_sent_observed` carries the provider's message id where the
  status read gave one, and null where it gave none; then its marker is the line's own, and the same send read from the
  account's events, which carries the id, has another marker and makes a second note.
- **Two attempts writing the same fact at the same moment:** one send's two kinds, `message_sent_observed` and
  `provider_send_observed`, handled side by side in the same second (two handlers run at once unless
  `Subscriptions:MaxParallel` says otherwise), or a note that landed while its answer was lost and the list had not yet
  shown it when the retry read it.
- **A note deleted while the check reads.** The check reads by offset, 100 notes at a time, so a note deleted between two
  pages can hide the fact's own note from it, for a person with more than 100 notes
  ([not yet proven](#not-yet-proven-against-a-real-pipedrive-account), item 9).

A note written twice says the same true thing twice, on a timeline only your team reads.

One more limit is no second note but a wrong one: with a provider that moves a thread for Jason's own answer and does
not say who moved it, a note may say that the person wrote back; Reply does not move it.

## Not yet proven against a real Pipedrive account

Each of these is what Pipedrive's pages do not state, and the one step on a real account that settles it:

1. **Persons hidden from the token's user.** The search is taken to return only what that user may see; the pages imply
   it and do not say it. Step: with a non-admin user's token, write a fact about a person that user cannot see, and see
   whether it is skipped.
2. **Whether a note's paragraphs survive.** The content is "subject to sanitization on the back-end", with no list of the
   tags kept. The plugin writes one `<p>` per line, with every value escaped. Step: look at a note and see paragraphs,
   not tags.
3. **The HTML 403 after a 429.** The rate limits page says traffic that goes on after a 429 "will also get the 403
   response code"; its body is not published, and the plugin tells it from other 403s by its HTML content type alone.
   Step: none needed in use; it is transient, and a JSON 403 is not.
4. **Two persons with one address.** Taken from what is commonly seen, not stated: the plugin does not rely on Pipedrive
   refusing the second, and takes the lowest id where several are found. Step: add a second person with an address the
   company already holds, write a fact, and see the note on the older person.
5. **Whether the notes list lags.** Not stated either way. Step: write a fact, rewind its kind at once
   (`jason subscription rewind`), and see `already_written` and no second note.
6. **What an empty notes list answers.** `data: null` or an empty list; the plugin reads either as no note, and either way
   the answer must carry `additional_data.pagination` with `more_items_in_collection`, or it is unreadable. Step: write
   the first fact about a person with no note, and see it `written`.
7. **One note for one send seen twice.** Whether a provider's identifier for a message read from a send's status equals
   the one its events give. Step: send one message through a provider whose events Jason reads, ask for the read of its
   status ([how](#what-it-does)), and count the notes.
8. **How soon the search and the list show a person just made.** Pipedrive's persons search is "a wrapper of
   /v1/itemSearch", its search index, and its pages say nothing of how far that lags behind a person just created. They say
   nothing of the list of persons either. The plugin reads the list because it is another path than the search, and takes
   it to show a new person sooner; that is an assumption, not something a page says. Until it is known, with creating
   persons on, a second person can follow where neither shows the first in time: two sends to one new address handled close
   together, or one send whose run fails after the create and is tried again. Step: create a person by hand, then at once
   search for its address and read the newest persons, and see whether each finds it.
9. **A note deleted while the check reads.** The check reads the person's notes by offset, 100 at a time. A note deleted
   between two pages moves every later note up by one, so the one at the boundary is not read, and where that one was
   the fact's own note, a second is written. It matters only for a person with more than 100 notes. Step: none needed in
   use; a second note says the same true thing twice.
10. **A company with no persons.** What Pipedrive's list answers for a company with no persons is not documented; the plugin
    takes null and an empty array as nobody, and reads any other answer that is not the documented one as unreadable
    (`pipedrive_answer_unreadable`, nothing created). Step: in a company that holds no person, with creating persons on, let
    a message Jason sent run, and see the person created.
11. **What the list shows of a person with no address and of a deleted person.** The reference gives each person's `emails`
    as an array of objects of `value`, `primary` and `label`, and an `is_deleted` mark, and says nothing of a person with no
    address or of whether deleted persons are listed. The plugin reads an empty array as no address, passes over a person
    marked deleted, and reads a person with no `emails` array as an answer that is not the documented one, which makes the
    whole list unreadable: while such a person is among the newest hundred of the company, every line that would create a
    person ends `pipedrive_answer_unreadable`, is tried again as a transient failure, and then fails; nobody is created for
    any address until that person is no longer among the newest hundred. Step: in a company that holds a person with a phone
    only among its newest persons, with creating persons on, let a message Jason sent run, and see the person created.
