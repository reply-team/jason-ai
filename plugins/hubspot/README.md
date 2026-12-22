# The HubSpot plugin

What Jason did and what came back, written down on the HubSpot contact it concerns: for each message Jason sent, once a
read of its status finds it sent ([when that is](#what-it-does)), each reply, Jason's verdict on a reply, each bounce and
each opt-out, one note on the contact's timeline in [HubSpot](https://www.hubspot.com). Facts and classification only,
never a reply's text.

**Proven against a real HubSpot account for its main path: notes written to real contacts.** Its tests run against a
stand-in that answers in the shapes HubSpot's API reference gives; what that reference leaves open is listed under
[Not yet proven against a real HubSpot account](#not-yet-proven-against-a-real-hubspot-account), each with the one step
that settles it.

## What it does

One thing: the subscription contract
[`subscription.handle`](../../docs/contracts/subscriptions/subscription.handle.md), for six journal kinds. For each line of
a kind you grant it, after Jason wrote the line, it finds the HubSpot contact by the person's email address, looks whether
it already wrote this fact on that contact, and if not adds one note:

| Journal kind | The note says |
|---|---|
| `message_sent_observed` | Jason sent a message by email (or LinkedIn) in the campaign, and through which plugin. Written once a read of the send finds it sent (below). |
| `provider_send_observed` | A message went in the provider's campaign behind the Jason campaign, read from the account. |
| `message_bounce_observed` | A message Jason sent bounced: hard or soft, with the provider's own word for it; where the bounce stops the address, that Jason stopped writing to it. |
| `inbound_reply_observed` | The contact wrote back, on which channel, in which campaign; that the provider marks it as asking for a meeting, where it does ([one limit](#a-line-that-comes-again)). |
| `reply_classified` | The verdict on a reply: its category, what the reply is, how sure the verdict is, and what is to be done. It is called a verdict recorded by a person where a person recorded it, and Jason's verdict otherwise; one recorded under Jason's chat marker is Jason's, and says it is not a person's own verdict. |
| `suppression_added` | The address was put on Jason's do-not-contact list. |

The note's moment on the timeline is the fact's own (when the message went, bounced or arrived), and its last line is a
marker such as `jason:line:jrn_01K…` that the plugin finds the note by when the same line comes again.

**When a sent message is noted.** A message sent straight away gets no note until somebody asks Jason to check it; one
scheduled for a set time is checked about 15 minutes after that time, and again later while it has not gone yet. The exact
rule: the line `message_sent_observed` is written when a read of the send's status
([`message.status`](../../docs/contracts/operations/message.status.md)) finds it sent. Jason makes that read by itself for a
send the provider took for a named later moment and could still cancel, in an active campaign, first
`Dispatcher:DeferredReadGraceSeconds` after that moment (900 seconds unless set), and of an email a bounce may be about. Any
other send, one timed by the provider's own schedule among them, waits for a role or a person to ask. An answer in a thread
(`conversation.reply`) has no such read, so it is never noted as a message Jason sent. To ask, name the send by its work
item's id, which `jason workitem list --campaign <cmp_id of the campaign>` shows:

```sh
jason workitem create <cmp_id of the campaign> --kind provider_op --operation message.status --input '{"send":"<wi_id of the send>"}'
```

Windows PowerShell 5.1 strips the quotes inside the JSON, and the command is refused with nothing made. There, write
`{"context":{"input":{"send":"<wi_id of the send>"}}}` into a file and pass it with `--file <path>` in place of `--input`.

**What it never does.** It never reads or writes a reply's text: no kind it takes carries one, and the one Runtime API
operation it calls is `contact.get`, for the address of the person a line names, which every kind but `suppression_added`
needs (that line carries the address itself); the operations that read a conversation are never granted to any
plugin. It changes no field a person set and deletes nothing in HubSpot: every request is a `POST` that searches, reads or
creates, and a contact HubSpot already holds is used as it stands; the activity fields HubSpot computes on the contact
itself move as they do for any note. It writes nothing into Jason. It creates a contact only where you turn that on, and
only for a message Jason sent, by any channel, at the person's email address ([below](#creating-contacts)).

**What leaves the machine** is requests to `api.hubapi.com`: the person's email address in the body of a contact lookup,
the HubSpot ids of the contact and its notes, and the note itself, which carries the campaign's name and, for a reply, the
contact's name as Jason holds it. With creating contacts on, the address and a contact's first and last name, company and
title go in the body of the request that creates it, too. An address never appears in a request's path, a log line, a
failure or the envelope.

## What you need

- **A HubSpot account** and a token that may read and write its contacts (next section).
- **A Jason release that publishes the package**, from 0.52.5 on, which installs it with `jason plugin install hubspot`.

## The token

The plugin sends one static token as `Authorization: Bearer …`. HubSpot no longer lets anyone create a *legacy private
app* since October 2026 ([HubSpot's page](https://developers.hubspot.com/docs/apps/legacy-apps/private-apps/overview)),
so a new account takes one of these, and any of them works:

- **A service key** (the shortest way): in HubSpot, *Development* → *Keys* → *Service keys* → *Create service key*, give
  it a name and the scopes `crm.objects.contacts.read` and `crm.objects.contacts.write`, and copy the key
  ([HubSpot's page](https://developers.hubspot.com/docs/apps/developer-platform/build-apps/authentication/account-service-keys)).
  HubSpot calls service keys a beta.
- **An app of your own with static authentication**, built and uploaded with HubSpot's CLI as a project with
  `auth.type: static` and `distribution: private`, and installed in your account; its token is on the app's
  *Distribution* tab ([HubSpot's page](https://developers.hubspot.com/docs/apps/developer-platform/build-apps/authentication/overview)).
  Generally available, and a heavier setup.
- **The token of a legacy private app you already have**: *Development* → *Legacy apps* → the app → *Auth* → *Show token*.

Whichever it is, it needs `crm.objects.contacts.read` and `crm.objects.contacts.write`. If HubSpot answers 403 (the code
`hubspot_forbidden`), the token lacks a scope it needs: add those two, and see
[Not yet proven](#not-yet-proven-against-a-real-hubspot-account) about notes.

## Installing it

**1. Install the package.** Every release of Jason from 0.52.5 on publishes it as `jason-plugin-hubspot.zip`, listed in
that release's `checksums.txt`, and the Jason you run installs the one its own release published:

```sh
jason plugin install hubspot
```

**2. Give it the token.** Save it under the plugin's **Settings** on the Plugins page of Jason Desktop, or run, with
your name:

```sh
jason plugin set-config hubspot token --actor human:<Your name>
```

Both write the token to the settings file, `settings.json`, through the runtime, which loads the plugins again in the
same act. `set-config` asks for the token without showing it, or reads it from standard input, and never takes it as an
argument, so it stays out of your shell's history. In a terminal whose input is not the console, Git Bash's own window
(mintty) or `ssh` without `-t`, it asks for nothing and seems to hang: there pipe the token in or read it from a file of
your own, `jason plugin set-config hubspot token --actor human:<Your name> < token.txt`, and delete the file afterwards.
To keep the token out of `settings.json`, give it instead as a variable of the runtime's environment,
`JASON_Plugins__Config__hubspot__token`, and restart the runtime; or set `HUBSPOT_TOKEN` in the runtime's environment and grant
the plugin that variable (`--env HUBSPOT_TOKEN` below). The key `token` under `Plugins:Config:hubspot` comes first, the variable after
it. Why a secret may be kept out of `settings.json` is in [docs/plugins.md](../../docs/plugins.md), section 6
(`host.config`).

**3. Grant it what it asks for**, each with your name:

```sh
jason plugin grant hubspot --http api.hubapi.com --actor human:<Your name>
jason plugin grant hubspot --api read --actor human:<Your name>
jason plugin grant hubspot --subscription '*' --actor human:<Your name>
```

`--subscription '*'` admits the six kinds; name one kind at a time instead to take fewer. Add
`jason plugin grant hubspot --env HUBSPOT_TOKEN --actor human:<Your name>` only where the token is in `HUBSPOT_TOKEN`.
While the key `token` holds it, from the settings file or the `JASON_` variable of step 2, the plugin never reads the
variable, and neither `jason plugin list --human` nor `jason status` asks you to grant it.

The read family is what `contact.get` needs, and five kinds call it to find the address of the person their line names:
`message_sent_observed`, `provider_send_observed`, `message_bounce_observed`, `inbound_reply_observed` and
`reply_classified`. Without that family a line of those five that names a contact ends `plugin_exception`, the host's
code, since the run has no `host.call` to make. A `suppression_added` line carries the address itself and needs no read:
it is written with the family or without it. The optional `plugin_grants` check of `jason status` names a plugin granted
nothing of a capability it asks for, by the capability's key (`Api` for this family), and `jason plugin list --human`
gives the grant that mends it.

**4. From then on**, each new line of a granted kind becomes a note. A kind starts after the journal's last line, never at
its beginning. Older facts come only when you ask for them, by `jason subscription rewind`, which is safe: a fact already
written is found and not written again.

## Creating contacts

By default a fact about a person HubSpot holds no contact for is skipped. To have the plugin create the contact for a
message Jason sent, set `create_contacts` to `true`. The command comes first, because it changes only its own entry of the
settings file and so cannot damage the rest of it, and it reloads the plugins in the same act:

```sh
echo true | jason plugin set-config hubspot create_contacts --actor human:<Your name>
```

Or write the key by hand, in `~/.jason/config/settings.json`, and run `jason plugin reload`. The line below shows only the
key to **add**: put it inside the `Plugins` object the file already has, and inside its `Config` object where it has one,
beside what is there. Never paste it in place of the file, which may hold `Routes`, `Roles` and grants for other plugins,
and never as a second `Plugins` key beside the first.

```json
{ "Plugins": { "Config": { "hubspot": { "create_contacts": "true" } } } }
```

Write it as the quoted text `"true"`, as above, or with the command. The boolean `true`
without quotes also turns creating on, since a setting comes to a plugin as text and arrives as `True`, which the plugin
reads without regard to case; but it is not one of the two texts the manifest lists, so `jason plugin list` and the
Plugins page say the key is set without saying which. Any other value leaves creating off.

The command takes the two texts the manifest lists for the setting, `true` and `false`, and no other, and `jason plugin list`
says which of the two the key holds; a value written by hand that is neither is listed as set without saying which,
though the plugin reads `True` as on.

Only `message_sent_observed` creates, the same rule as the Pipedrive plugin's. The contact is created with the address and
the first name, last name, company and title Jason holds, the ones that are set. Where HubSpot refuses the creation because
someone made the contact meanwhile, the plugin reads the address again and uses the contact it finds, unchanged. Every
other kind about an address HubSpot holds no contact for is skipped (`contact_not_in_hubspot`), creating on or not: a send
read from the account's events, a bounce, a reply, a verdict and an opt-out make no contact themselves. A bounce is about
a message Jason sent, though, and that message's own line creates the contact: where creating was on when the send was
read, an address that bounced has a contact, with the send's note on it, whether or not it could be delivered to.

**A message of any channel creates the contact.** A contact is made for a message Jason sent by any channel, a LinkedIn
step's as much as an email's, and it is made at the person's email address as Jason holds it, which that message may not
have gone to. A contact made this way carries no note of an earlier opt-out: an opt-out about an address HubSpot held no
contact for was skipped, and Jason's do-not-contact register is kept per channel, so a person whose email address is on
it may still be sent a step of another channel, and that step may make the contact.

That rule has a price. A fact about a person HubSpot does not hold is skipped, not kept for later: a reply, a verdict or a
bounce that comes before any message of Jason's made the contact is not written; rewind its kind to that line once the
contact exists. The same happens to a bounce read in the same moment as its send, when the two lines are handled side by
side and the bounce's runs before the send's has made the contact: the contact then shows "Jason sent a message" and no
bounce, until `message_bounce_observed` is rewound to that line. A send read from the account's events and skipped so
shares its note with the message Jason sent where both lines carry the provider's message id
([below](#a-line-that-comes-again)). A step the provider's own sequence sends, which Jason reads only as an event, writes no
`message_sent_observed`, so it creates no contact: in a campaign whose messages a provider's sequence sends, creating makes
nothing, and a person gets notes only once their contact exists in HubSpot.

**Bringing in earlier sends.** Sends from before you turned creating on made no contact. Only a send whose status was read and found
sent has a line to rewind; ask for the read of the others first ([how](#what-it-does)). To
bring them in, do both steps, in this order:

1. Rewind `message_sent_observed` to the first send you want written, and let it catch up (`jason subscription list`
   shows where the kind stands).
2. Then rewind the other kinds the plugin takes about a person (`message_bounce_observed`, `inbound_reply_observed`,
   `reply_classified` and `suppression_added`) to the same point, so that what happened after each send lands on the
   contacts step 1 made. A fact whose note already exists is found and not written again, as for any line that comes
   again ([below](#a-line-that-comes-again)), so this duplicates nothing on a contact that was there before.

Step 1 alone leaves a contact for every person those lines name since that point, among them people who have opted out or
bounced since, with no note of that, because those lines were skipped while the contact did not exist; and the plugin does
not consult Jason's do-not-contact register before it creates. HubSpot's own workflows may take a new contact for a new
lead, so do not leave the contacts between the two steps longer than you must.

## What becomes of each line

`jason subscription runs --kind <kind>` shows each line's run and the envelope the plugin answered, under the key `hubspot`:

- `{"outcome": "written", "contact": "<id>", "note": "<id>"}`: the note was added.
- `{"outcome": "already_written", "contact": "<id>"}`: the contact already has this fact's note; no note was written.
- `{"outcome": "skipped", "reason": "…"}`: no note was written, and this is no failure. The reasons:
  `no_contact_on_line` (the line names no contact), `contact_not_in_jason`, `no_email` (Jason holds no email address for
  the person), `contact_not_in_hubspot` (and creating contacts is off, or the kind is not one that creates),
  `channel_not_email` (an opt-out of a phone number or another channel).

## Failures

| Code | Class | Means |
|---|---|---|
| `hubspot_token_missing` | permanent | No token in the settings or the environment. |
| `hubspot_unauthorized` | permanent | HubSpot refused the token (401): paste a current one. A rotated service key ends this way. |
| `hubspot_forbidden` | permanent | HubSpot refused the token's scopes (403). |
| `hubspot_rate_limited` | transient | HubSpot asked for fewer requests for now (429). |
| `hubspot_daily_limit` | transient | The account's daily limit of requests is reached (429, policy `DAILY`); it resets at midnight in the account's time zone. |
| `hubspot_unavailable` | transient | HubSpot did not answer, timed out (408) or failed (5xx). |
| `hubspot_refused` | permanent | Any other refusal of a request. |
| `hubspot_answer_unreadable` | permanent, but transient at a note's creation | An answer that is not what HubSpot's reference describes, a lookup that neither finds the contact nor says, in the two shapes read as "none", that it holds none among them, or a success answer to a note's creation that is not a JSON object with an `id` (a proxy's page, an empty body). A page of notes over the plugin host's cap on an answer (4 MiB by default) is cut short and ends this way too, permanent, with no note written: the cap counts bytes, and HubSpot takes a note of up to 65,536 characters, so a page of a hundred notes longer than about 41,000 characters of Latin text (fewer in other alphabets, which take two to three bytes a character) is over it, while the package's memory is enough for every page under it (Memory, below). |
| `hubspot_check_incomplete` | permanent | The contact has more than five hundred notes within a day of the fact's moment, more than the check reads (five pages of 100), so no note was written. |
| `runtime_answer_lost`, `runtime_timeout` | transient | The plugin host's codes: Jason's answer to the read of the person (`contact.get`) was lost or late. The host calls that ambiguous, since a call may have acted; a read changes nothing, so the plugin hands it on as transient and the line is tried again. |

**Memory.** The check reads a contact's notes 100 at a time, and the plugin asks the plugin host for 512 MiB, which the
host counts as everything a run reads and parses. That figure is measured against the test stand-in: at the host's
default of 64 MiB the check ends on its first page where that page holds a hundred notes of 25,000 characters, and the
longest check the host's cap on an answer allows, five pages of a hundred notes of about 41,000 characters, about 4 MiB
each, fits in 320 MiB and not in 256; the host counts the pages read before a page with it. A page past that cap ends
`hubspot_answer_unreadable` (above), with no note written. 512 MiB is also the most a default installation allows
(`Plugins:Limits:MaxMemoryMb`). An installation that lowered that ceiling below 512 refuses this package's manifest
(`field_invalid`), a package problem, which holds every plugin back. At a reload the whole reload is refused, every other
plugin's change with it, and the plugins already running keep running. At a start no plugin is loaded at all. A package
`jason plugin install` placed stays in the plugins folder when the runtime refuses its reload, so the next start comes up
with no plugins. The way out, in this order: raise the ceiling to 512 or more, or run `jason plugin remove hubspot` (the
runtime must answer; one that came up with no plugins does), which moves the package aside, asks the reload, and removes a
package the plugins in force do not hold whatever the reload answers; then run `jason plugin reload` if you raised the
ceiling.

A transient failure is tried again later, by the subscription's wait, by default three times
(`Subscriptions:TransientRetries` and `Subscriptions:RetryBackoffSeconds`); then, like every other failure, the line's
chain ends with a `subscription_failed` line and the kind moves on to its next line. A message names the status and the
step only, never the token, an address or HubSpot's own words.

**Beside another subscriber.** Every plugin granted a kind shares that kind's one chain and its one position in the
journal: each line goes to the plugins one after another, in plugin-id order (of Jason's own, `hubspot`, then
`journal-forwarder`, then `pipedrive`) unless `Subscriptions:Order:<kind>` says otherwise
([docs/plugins.md](../../docs/plugins.md), section 16). A failure ends the chain for that line at the plugin that
failed: a line this plugin failed is withheld from every plugin after it, the Pipedrive plugin among them, and a line a
plugin before it failed, under an order that puts one first, is withheld from this one, until the kind is rewound to
that line, which hands it to the whole chain again from the first plugin.
`jason subscription runs --kind <kind>` shows only the plugins that ran, so a line withheld from this plugin shows no `hubspot`
envelope; a line whose note was already written is found and not written twice.

**A token that stops working loses the lines until you mend it.** While the token is missing (`hubspot_token_missing`),
refused (`hubspot_unauthorized`, after it expired or was rotated) or short of a scope (`hubspot_forbidden`), and while
the account's daily limit lasts (`hubspot_daily_limit`, once its retries are spent), every line of a granted kind
ends that way and is not written. Nothing tells you so: none of Jason's notifications is about a failed subscription, so
look for yourself, with `jason journal list --kind subscription_failed`, whose lines name the kind and the line, or
`jason subscription runs --kind <kind>`. To bring those lines back, mend the cause first (a current token, the scopes,
or the next day), then rewind each kind to the first line that failed:

```sh
jason subscription rewind --kind <kind> --line <jrn_id of the first failed line> --actor human:<Your name>
```

The kind hands every line from that one on again, and a line whose note was already written is found and not written
twice.

## A line that comes again

A line can be handed to the plugin more than once: after the runtime restarts in the middle of its chain, on a retry,
and after a rewind. The plugin therefore reads the contact's notes within a day of the fact's moment before it writes,
every time, and writes nothing where one carries the fact's marker. A message Jason sent and the same message read
from the account's events share one marker where both lines carry the provider's message id, so they make one note.

A second note is possible only in these cases. Three come from the marker, the window and the paging:

- **A send whose status read gave no message id.** `message_sent_observed` carries the provider's message id where the
  status read gave one, and null where it gave none; then its marker is the line's own, and the same send read from the
  account's events, which carries the id, has another marker and makes a second note.
- **Two moments more than a day apart.** The check reads only notes within a day of the fact's moment, so where a send's
  two kinds give moments more than a day apart, each writes its note
  ([not yet proven](#not-yet-proven-against-a-real-hubspot-account), item 9).
- **A note deleted while the check reads.** The check pages by HubSpot's `after`, 100 notes at a time; where that value is
  an offset, which HubSpot's pages do not state, a note deleted between two pages hides the one at the boundary, and where
  that one was the fact's own note, a second is written, for a contact with more than 100 notes within a day of the fact.

The others come from search. HubSpot says that "it may take a few moments for newly created or updated CRM objects to
appear in search results", so a note looked for within moments of the one it would find being written may not be found:
a restart that runs the chain again at once after the note landed and before its outcome was recorded; one send's two
kinds, `message_sent_observed` and `provider_send_observed`, handled side by side (two handlers run at once unless
`Subscriptions:MaxParallel` says otherwise) before either note shows in search; a retry after a note's creation was
answered with something that is not HubSpot's documented answer (a proxy's page, an empty body), when the note may have
landed and does not yet show in search; and a retry, if `Subscriptions:RetryBackoffSeconds` is set below that lag. A retry
waits by the subscription's wait, and a rewind is your later act. A note written twice says the same true thing twice, on
a timeline only your team reads.

One more limit is no second note but a wrong one: with a provider whose feed does not say who moved a thread, a note may say
the contact wrote back when the thread moved by Jason's own answer.

## Not yet proven against a real HubSpot account

Each of these is what HubSpot's pages do not state, and the one step on a real account that settles it:

1. **What a contact lookup answers for an address with no contact.** The batch read's reference documents a 200 and a
   207 with an `errors` list, and neither for a missing input, nor which `category` such an error carries. The plugin
   reads "no contact" in exactly two shapes: a 200 with no result, or a 207 with no result one of whose `errors` has the
   category `OBJECT_NOT_FOUND` and names this address, by its `id` or in its `context.ids`. Any other answer, an error
   that names the address with another category or none among them, ends `hubspot_answer_unreadable` and nothing is
   created. Step: with creating contacts
   off, let a line about an address the account does not hold run, and see it skipped as `contact_not_in_hubspot`.
2. **What creating a contact that already exists answers.** Not stated; HubSpot is commonly seen to answer 409. The plugin
   does not rely on the code: any refusal of the creation other than the token, the rate or HubSpot's own failure is
   followed by one more lookup. Step: with `create_contacts` on, create a contact HubSpot already holds, and see the note
   land on the existing one.
3. **Searching notes by their contact.** The search page shows the pseudo-property `associations.contact` on tickets, and
   says it works for "records that are associated with other specific records"; it is not shown for notes. Step: write a
   fact, hand its line again (`jason subscription rewind`), and see `already_written` and no second note.
4. **Whether a note's body is shown as HTML.** HubSpot calls it "the note's text content". The plugin writes one `<p>` per
   line, with every value escaped. Step: look at a note on the timeline and see paragraphs, not tags.
5. **Which scope a note needs.** HubSpot's scope list names no scope for notes; this page asks for
   `crm.objects.contacts.read` and `crm.objects.contacts.write`. Step: write a note with a token that has only those two.
6. **The ten-second rate limit's answer.** The usage guidelines show the daily one's body, `DAILY`, and name the other
   `TEN_SECONDLY_ROLLING` in prose only; any 429 that is not `DAILY` is read as the ten-second window. They state no
   `Retry-After`, and the plugin reads none: the runtime's own retries wait as the subscription's wait says. Step: none needed in
   use; both are transient.
7. **A service key's token, as a bearer token.** Service keys are a beta; HubSpot's blog shows the key sent as a bearer
   token. Step: write a note with a service key.
8. **Accounts hosted in the EU.** HubSpot's pages name `api.hubapi.com` alone. Step: write a note from an EU-hosted account.
9. **One note for one send seen twice.** Whether a provider's identifier for a message read from a send's status equals
   the one its events give. The check also reads only notes within a day of the fact's own moment: where a send's status
   gives no time, `message_sent_observed` takes the moment the status was read, and if that is more than a day from the
   moment the events give, the two kinds make two notes, each true. Step: send one message through a provider whose
   events Jason reads, ask for the read of its status ([how](#what-it-does)), and count the notes.
10. **The path of the notes search.** The plugin searches a contact's notes at `/crm/v3/objects/notes/search`. HubSpot's
    current search page shows a dated path, `/crm/objects/2026-09/notes/search`, and not the v3 one, while the v3 paths
    the plugin's other requests use (the batch read, creating a contact, creating a note) are on their v3 reference pages.
    If HubSpot no longer serves the v3 search, the check is refused (`hubspot_refused`) and no note is written. Step: write
    a fact, hand its line again (`jason subscription rewind`), and see `already_written` and no second note.
