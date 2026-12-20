# The HubSpot plugin

What Jason did and what came back, written down on the HubSpot contact it concerns: for each message Jason sent, each
reply, Jason's verdict on a reply, each bounce and each opt-out, one note on the contact's timeline in
[HubSpot](https://www.hubspot.com). Facts and classification only, never a reply's text.

**Proven against HubSpot's published documentation only, not yet against a real HubSpot account.** Its tests run against
a stand-in that answers in the shapes HubSpot's API reference gives; what that reference leaves open is listed under
[Not yet proven against a real HubSpot account](#not-yet-proven-against-a-real-hubspot-account), each with the one step
that settles it.

## What it does

One thing: the subscription contract
[`subscription.handle`](../../docs/contracts/subscriptions/subscription.handle.md), for six journal kinds. For each line of
a kind you grant it, after Jason wrote the line, it finds the HubSpot contact by the person's email address, looks whether
it already wrote this fact on that contact, and if not adds one note:

| Journal kind | The note says |
|---|---|
| `message_sent_observed` | Jason sent a message by email (or LinkedIn) in the campaign, and through which plugin. |
| `provider_send_observed` | A message went in the provider's campaign behind the Jason campaign, read from the account. |
| `message_bounce_observed` | A message Jason sent bounced: hard or soft, with the provider's own word for it; where the bounce stops the address, that Jason stopped writing to it. |
| `inbound_reply_observed` | The contact wrote back, on which channel, in which campaign; that the provider marks it as asking for a meeting, where it does. |
| `reply_classified` | The verdict on a reply: its category, what the reply is, how sure the verdict is, and what is to be done. It is called a verdict recorded by a person where a person recorded it, and Jason's verdict otherwise; one recorded under Jason's chat marker is Jason's, and says it is not a person's own verdict. |
| `suppression_added` | The address was put on Jason's do-not-contact list. |

The note's moment on the timeline is the fact's own (when the message went, bounced or arrived), and its last line is a
marker such as `jason:line:jrn_01K…` that the plugin finds the note by when the same line comes again.

**What it never does.** It never reads or writes a reply's text: no kind it takes carries one, and the one Runtime API
operation it calls is `contact.get`, for the address; the operations that read a conversation are never granted to any
plugin. It never changes or deletes a HubSpot record: every request is a `POST` that searches, reads or creates, and a
contact HubSpot already holds is used as it stands. It writes nothing into Jason. It creates a contact only where you turn
that on ([below](#creating-contacts)).

**What leaves the machine** is requests to `api.hubapi.com`: the person's email address in the body of a contact lookup,
the HubSpot ids of the contact and its notes, and the note itself, which carries the campaign's name and, for a reply, the
contact's name as Jason holds it. With creating contacts on, a contact's first and last name, company and title go too.
An address never appears in a request's path, a log line, a failure or the envelope.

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

**2. Give it the token.** Keep it out of `settings.json`: give it as a variable of the runtime's environment,
`JASON_Plugins__Config__hubspot__token`, and restart the runtime. Or set `HUBSPOT_TOKEN` in the runtime's environment and
grant the plugin that variable (`--env HUBSPOT_TOKEN` below). The key `token` under `Plugins:Config:hubspot` comes first,
the variable after it. Why a secret stays out of `settings.json` is in [docs/plugins.md](../../docs/plugins.md), section 6
(`host.config`).

**3. Grant it what it asks for**, each with your name:

```sh
jason plugin grant hubspot --http api.hubapi.com --actor human:<Your name>
jason plugin grant hubspot --api read --actor human:<Your name>
jason plugin grant hubspot --subscription '*' --actor human:<Your name>
```

`--subscription '*'` admits the six kinds; name one kind at a time instead to take fewer. Add
`jason plugin grant hubspot --env HUBSPOT_TOKEN --actor human:<Your name>` where the token is in `HUBSPOT_TOKEN`.

**4. From then on**, each new line of a granted kind becomes a note. A kind starts after the journal's last line, never at
its beginning. Older facts come only when you ask for them, by `jason subscription rewind`, which is safe: a fact already
written is found and not written again.

## Creating contacts

By default a fact about a person HubSpot holds no contact for is skipped. To have the plugin create the contact instead,
set `create_contacts` to `true`:

```json
{ "Plugins": { "Config": { "hubspot": { "create_contacts": "true" } } } }
```

and run `jason plugin reload`. The boolean `true`, without quotes, works the same: a setting comes to a plugin as text,
so it arrives as `True`, and the plugin reads the word without regard to case. Any other value leaves creating off. A contact is then created with the address and the first name, last name, company and title
Jason holds, the ones that are set; it is never created for an opt-out. Where HubSpot refuses the creation because someone
made the contact meanwhile, the plugin reads the address again and uses the contact it finds, unchanged.

## What becomes of each line

`jason subscription runs --kind <kind>` shows each line's run and the envelope the plugin answered, under the key `hubspot`:

- `{"outcome": "written", "contact": "<id>", "note": "<id>"}`: the note was added.
- `{"outcome": "already_written", "contact": "<id>"}`: the contact already has this fact's note; nothing was written.
- `{"outcome": "skipped", "reason": "…"}`: nothing was written, and this is no failure. The reasons:
  `no_contact_on_line` (the line names no contact), `contact_not_in_jason`, `no_email` (Jason holds no email address for
  the person), `contact_not_in_hubspot` (and creating contacts is off, or the line is an opt-out),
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
| `hubspot_answer_unreadable` | permanent, but transient at a note's creation | An answer that is not what HubSpot's reference describes, a lookup that neither finds the contact nor says, in the two shapes read as "none", that it holds none among them, or a success answer to a note's creation that is not a JSON object with an `id` (a proxy's page, an empty body). |
| `hubspot_check_incomplete` | permanent | The contact has more than a thousand notes within a day of the fact's moment, more than the check reads, so nothing was written. |

A transient failure is tried again three times, later, by the subscription's wait; then, like every other failure, the line's
chain ends with a `subscription_failed` line and the kind moves on to its next line. A message names the status and the
step only, never the token, an address or HubSpot's own words.

**A token that stops working loses the lines until you mend it.** While the token is missing (`hubspot_token_missing`),
refused (`hubspot_unauthorized`, after it expired or was rotated) or short of a scope (`hubspot_forbidden`), and while
the account's daily limit lasts (`hubspot_daily_limit`, once the three retries are spent), every line of a granted kind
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
from the account's events share one marker, so they make one note.

HubSpot says that "it may take a few moments for newly created or updated CRM objects to appear in search results". A
second note is therefore possible only where a note is looked for within moments of the one it would find being written:
a restart that runs the chain again at once after the note landed and before its outcome was recorded; one send's two
kinds, `message_sent_observed` and `provider_send_observed`, handled side by side (two handlers run at once unless
`Subscriptions:MaxParallel` says otherwise) before either note shows in search; a retry after a note's creation was
answered with something that is not HubSpot's documented answer (a proxy's page, an empty body), when the note may have
landed and does not yet show in search; and a retry, if
`Subscriptions:RetryBackoffSeconds` is set below that lag. A retry waits by the subscription's wait, and a
rewind is your later act. A note written twice says the same true thing twice, on a timeline only your team reads.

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
   events Jason reads, and count the notes.
