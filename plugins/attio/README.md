# The Attio plugin

What Jason did and what came back, written down on the Attio person it concerns: for each message Jason sent, once a read
of its status finds it sent, each reply, Jason's verdict on a reply, each bounce and each opt-out, one note on the person
in [Attio](https://attio.com). Facts and classification only, never a reply's text.

**Proven against Attio's documentation only, not yet against the real service.** Its tests run against a stand-in that
answers in the shapes Attio's API reference gives; what that reference leaves open is listed under
[Not yet proven against a real Attio workspace](#not-yet-proven-against-a-real-attio-workspace), each with the one step
that settles it.

## What it does

One thing: the subscription contract
[`subscription.handle`](../../docs/contracts/subscriptions/subscription.handle.md), for six journal kinds. For each line of
a kind you grant it, after Jason wrote the line, it finds the Attio person by the person's email address, looks whether it
already wrote this fact on that person, and if not adds one plain-text note:

| Journal kind | The note says |
|---|---|
| `message_sent_observed` | Jason sent a message by email (or LinkedIn) in the campaign, and through which plugin. |
| `provider_send_observed` | A message went in the provider's campaign behind the Jason campaign, read from the account. |
| `message_bounce_observed` | A message Jason sent bounced: hard or soft, with the provider's own word for it; where the bounce stops the address, that Jason stopped writing to it. |
| `inbound_reply_observed` | The person wrote back, on which channel, in which campaign; that the provider marks it as asking for a meeting, where it does. |
| `reply_classified` | The verdict on a reply: its category, what the reply is, how sure the verdict is, and what is to be done. It is called a verdict recorded by a person where a person recorded it, and Jason's verdict otherwise; one recorded under Jason's chat marker is Jason's, and says so. |
| `suppression_added` | The address was put on Jason's do-not-contact list. |

The note's time is the fact's own, and its last line is a marker such as `jason:line:jrn_01K…` that the plugin finds the
note by when the same line comes again.

**When a sent message is noted.** The line `message_sent_observed` is written when a read of the send's status
([`message.status`](../../docs/contracts/operations/message.status.md)) finds it sent. Jason makes that read by itself for a
send the provider took for a named later moment, and of an email a bounce may be about; any other send waits for a role or a
person to ask. An answer Jason sends in a thread (`conversation.reply`) gets no note.

**What it never does.** It never reads or writes a reply's text: no kind it takes carries one, and the one Runtime API
operation it calls is `contact.get`, for the address of the person a line names. It changes nothing that is in Attio and
deletes nothing: every request reads, or is a `POST` that adds a note, a person or a list entry. It never uses Attio's
*upsert*, which would change a person already there. It writes nothing into Jason.

**What leaves the machine** is requests to `api.attio.com`. The person's email address goes in the body of the request that
looks for the person, never in a URL. The note carries the campaign's name and, for a reply, the person's name as Jason
holds it. With creating persons on, the address and the person's first and last name go in the body of the request that
creates the person. No address, name or token is in any log line, failure or envelope of Jason's.

## The token

An Attio **admin** makes it: from the menu beside the workspace's name, *Workspace settings* → *Developers* → *New access
token* ([Attio's page](https://attio.com/help/apps/other-apps/generating-an-api-key)). Give it exactly these scopes; the
reference page of each endpoint names them:

| Scope | For |
|---|---|
| `object_configuration:read` | every request about a person or a note |
| `record_permission:read` | finding the person. Take `record_permission:read-write` instead only where you turn creating persons on. |
| `note:read-write` | reading the person's notes and adding one |
| `list_entry:read-write` and `list_configuration:read` | only where you name a list |

The token acts for the workspace, and Attio shows it as the author of the notes. It does not expire; delete it in the same
place to end it. One token is one workspace.

## Installing it

**1. Install the package**, with a Jason release that publishes it:

```sh
jason plugin install attio
```

**2. Give it the token.** Save it under the plugin's **Settings** on the Plugins page of Jason Desktop, or run, with your
name:

```sh
jason plugin set-config attio token --actor human:<Your name>
```

The command asks for the token without showing it, or reads it from standard input, and never takes it as an argument. To
keep the token out of `settings.json`, set `ATTIO_ACCESS_TOKEN` in the runtime's environment instead and grant the plugin
that variable (`--env ATTIO_ACCESS_TOKEN` below); the setting comes first, the variable after it.

**3. Grant it what it asks for**, each with your name:

```sh
jason plugin grant attio --http api.attio.com --actor human:<Your name>
jason plugin grant attio --api read --actor human:<Your name>
jason plugin grant attio --subscription '*' --actor human:<Your name>
```

`--subscription '*'` admits the six kinds; name one kind at a time instead to take fewer. The read family is what
`contact.get` needs. Add `jason plugin grant attio --env ATTIO_ACCESS_TOKEN --actor human:<Your name>` only where the token
is in that variable.

**4. From then on**, each new line of a granted kind becomes a note. A kind starts after the journal's last line, never at
its beginning. Older facts come only when you ask for them, by `jason subscription rewind`: a fact already written is found
and not written again.

## Creating persons

By default a fact about a person Attio does not hold is skipped. To have the plugin create the person for a message Jason
sent:

```sh
echo true | jason plugin set-config attio create_persons --actor human:<Your name>
```

Only `message_sent_observed` creates, by a message of any channel, at the person's email address as Jason holds it. Every
other kind about a person Attio does not hold is skipped, creating on or not. The person gets the address and the names
Jason holds; where Jason holds one name only, Attio takes it as the first name.

**A company may come with it.** Attio makes or matches a company from the domain of the person's address when a person is
created ([Attio's page](https://docs.attio.com/docs/standard-objects/standard-objects-people)). The plugin cannot turn that
off.

**No second person.** Attio keeps an email address unique among people, and refuses to create a person at an address
another one holds. The plugin does not lean on that alone: before it creates, it searches once more and then reads the
hundred newest people, and uses a person that holds the address in either. Where Attio refuses all the same, the line is
tried again later and finds the person (`attio_person_conflict`). A create whose answer was lost, or is not the one Attio's
reference describes, is not tried again by itself (`attio_create_unconfirmed`): rewind the kind to that line, and the plugin
finds the person or makes it. Should several people hold one address, the note goes to the one with the lowest id, every
time.

The plugin does not read Jason's do-not-contact register before it creates, and a person created this way carries no note of
an earlier opt-out, which was skipped while Attio did not hold the person.

## Adding people to a list

To have each person Jason sent a message to added to an Attio list of people, name the list by its slug or its ID:

```sh
echo <the list's slug or ID> | jason plugin set-config attio list --actor human:<Your name>
```

`message_sent_observed` alone adds, after its note is written, and only a person Attio holds or that the plugin just
created. The entry has no values of its own: what happened stands in the person's notes. A person already in the list is not
added again; one you took out of the list is added again by the next message Jason sends them.

## What becomes of each line

`jason subscription runs --kind <kind>` shows each line's run and the envelope the plugin answered, under the key `attio`:

- `{"outcome": "written", "person": "<id>", "note": "<id>"}`: the note was added.
- `{"outcome": "already_written", "person": "<id>"}`: the person already has this fact's note; no note was written.
- `{"outcome": "skipped", "reason": "…"}`: no note was written, and this is no failure. The reasons: `no_contact_on_line`
  (the line names no contact), `contact_not_in_jason`, `no_email` (Jason holds no email address for the person),
  `person_not_in_attio`, `channel_not_email` (an opt-out of a phone number or another channel).

With a list named, a message Jason sent also says `"list": "added"` or `"list": "already_there"`.

## Failures

| Code | Class | Means |
|---|---|---|
| `attio_token_missing` | permanent | No token in the settings or the environment. |
| `attio_unauthorized` | permanent | Attio refused the token (401): paste a current one. |
| `attio_forbidden` | permanent | Attio did not allow the token the request (403): check its scopes. |
| `attio_not_found` | permanent | Attio does not know what the request names (404): most likely the list. |
| `attio_list_invalid` | permanent | The setting `list` is not a slug or an ID: letters, digits, `-` and `_` only. Nothing was sent. |
| `attio_rate_limited` | transient | Attio's limits (429). |
| `attio_unavailable` | transient | Attio did not answer, or answered 408 or a 5xx; at the create of a person or an entry, a 503 only. |
| `attio_refused` | permanent | Any other refusal, such as an address Attio finds malformed, or a list that is not a list of people. |
| `attio_person_conflict` | transient | Attio holds a person at the address already, and its search did not show the person yet (409). Nothing was made. |
| `attio_create_unconfirmed` | permanent | A person or a list entry may have been made, and Attio did not confirm it. Look in Attio, then rewind the kind to that line. |
| `attio_answer_unreadable` | transient | An answer that is not the one Attio's reference describes, or one over the plugin host's cap (4 MiB by default). Attio gives each note's text twice, so a page of fifty notes longer than about 40,000 characters each is over it. No note is taken as written. |
| `attio_search_incomplete` | permanent | Ten people or more hold the address, and the plugin does not choose. No note was written. |
| `attio_check_incomplete` | permanent | The person has 400 notes or more, more than the check reads, so no note was written; or is in 1,000 list entries or more, so no entry was added. |
| `runtime_answer_lost`, `runtime_timeout` | transient | Jason's answer to the read of the person was lost or late; the read is safe to repeat. |

A transient failure is tried again later, by default three times; then, like every other failure, the line's chain ends with
a `subscription_failed` line and the kind moves on. Nothing notifies you of it: look with
`jason journal list --kind subscription_failed`. After you mended the cause, bring the lines back:

```sh
jason subscription rewind --kind <kind> --line <jrn_id of the first failed line> --actor human:<Your name>
```

A line whose note was already written is found and not written twice. Every plugin granted a kind shares its chain, in
plugin-id order unless `Subscriptions:Order:<kind>` says otherwise, and a failure withholds that line from the plugins after
it ([docs/plugins.md](../../docs/plugins.md), section 16).

The plugin asks for 512 MiB of memory, since the host counts everything a run reads, a person's notes among it; that is the
most a default installation allows (`Plugins:Limits:MaxMemoryMb`), and an installation with a lower ceiling refuses the
package.

## A line that comes again

A line can come more than once: after a restart, on a retry, and after a rewind. The plugin reads the person's notes before
it writes, every time, and writes nothing where one carries the fact's marker. A message Jason sent and the same message
read from the account's events make one note where both lines carry the provider's message id. A second note remains possible
where a send's status gave no message id, where one send's two kinds are handled in the same second, where a note that landed
is not in Attio's list yet when the retry reads it, or where somebody deletes a note while the check reads. It says the same
true thing twice.

## Not yet proven against a real Attio workspace

Each of these is what Attio's pages do not state, or state and nobody has tried, and the one step that settles it:

1. **The main path.** Step: grant the plugin `reply_classified`, record a verdict about a person Attio holds, and see one
   note on that person, its lines whole and its marker last.
2. **The scopes.** The table above is the union of what each endpoint's page asks for. Step: make a token with exactly those
   scopes and see a note, a created person and a list entry.
3. **An address with capitals.** The plugin asks for it as Jason holds it and in lower case; whether Attio's normalized form
   is lower case is not said. Step: hold a person in Attio with an address typed with capitals, and write a fact.
4. **The 409 for an address another person holds.** Its page says the create "will throw on conflicts of unique attributes,
   like `email_addresses`". Step: with the token, create a person at an address already held, and see the 409.
5. **How soon the search and the newest people show a person just made.** Step: let Jason send two messages to one new
   address, with creating on, and see one person with two notes.
6. **Whether the notes list lags.** Step: write a fact, rewind its kind at once, and see `already_written`.
7. **A person created with one name, or none.** Step: with creating on, send to a person with only a first name, and to one
   with no name, and look at both in Attio.
8. **A person with no address among the newest.** The plugin takes Attio to give such a person an empty `email_addresses`;
   without the key the list is unreadable and nobody is created. Step: add a person with a phone number only, then let a
   message Jason sent create a person.
9. **An entry with no values.** A list may have required attributes. Step: name a list, let Jason send a message, and see the
   person in the list once.
10. **The status for a token that is wrong or was deleted.** Taken as 401; the pages do not show it. Step: delete the token,
    and see `attio_unauthorized`.
