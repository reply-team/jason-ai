# Changelog

This package versions independently of the Jason runtime, under SemVer.

## 1.1.7

Words only. The README's "Beside another subscriber" says that a line one plugin of a shared chain failed still goes to the plugins after it, as Jason does from 0.54.0, and that a rewind brings it back to the one that failed. What the plugin does is unchanged.

## 1.1.6

Words only. The README's "Beside another subscriber" says the order of a shared chain as plugin-id order, alphabetical by the plugin's id, and no longer lists Jason's own packages, so a package added later leaves it true. What the plugin does is unchanged.

## 1.1.5

Words only. The README says when a message Jason sent gets its note: once a read of the send's status finds it sent. A message sent straight away gets none until a role or a person asks for that read, with the command that does it and its form for Windows PowerShell 5.1, or until Jason makes one after a bounce; one scheduled for a set time is checked about 15 minutes after that time. It said "for each message Jason sent" with no condition. An answer Jason sends in a thread gets no note, and the README lists one more limit: with a provider that moves a thread for Jason's own answer and does not say who moved it, a note may say that the person wrote back; Reply does not move it. Bringing in earlier sends says that only a send found sent by such a read has a line to rewind. What the plugin does is unchanged.

## 1.1.4

Words only. The help of `create_persons` and the README say that a person is made for a message Jason sent by any channel, at the person's email address, and that a person made this way carries no note of an earlier opt-out. The README's step 2 gives the token on the Plugins page or with `jason plugin set-config pipedrive token` first, says that both write it to the settings file and what to do where standard input is no terminal, and keeps the variable of the runtime's environment as the way that keeps the token out of that file. What the plugin does is unchanged.

## 1.1.3

Words only. The README's opening says what is proven against a real Pipedrive account: its main path, notes written to real persons. Two items leave the list of what Pipedrive's reference leaves open, since a real account settled them: a search for an address with no person is read as no person, and `api.pipedrive.com` serves calls made with a token. The items after them are numbered again, and the README's references to them with them.

## 1.1.2

Words only. The README's section on creating persons gives the command first, as the way that changes only its own entry of the settings file, and says that the line it shows is a key to add inside the file's one `Plugins` object, never pasted in place of the file nor as a second `Plugins` key.

## 1.1.1

Words only. The README says that five of the six kinds read the person's address with `contact.get`, and that without
the read family a line of those five ends `plugin_exception`, while a `suppression_added` line carries the address and
is written without it, where it said that every run without the family ends that way. It says that
`--env PIPEDRIVE_API_TOKEN` is needed only where the token is in that variable, and that from Jason 0.52.5 neither
`jason plugin list --human` nor `jason status` asks for it while the key `token` holds the token; it said that
`jason status` names the missing grant, which read as the variable. A new paragraph, "Beside another subscriber", says
that every plugin granted a kind shares one chain and one position, in plugin-id order unless
`Subscriptions:Order:<kind>` says otherwise, and that a failure of an earlier plugin withholds that line from the later
ones until the kind is rewound.

## 1.1.0

The manifest declares the settings the plugin reads, under `config`: `token`, a secret it cannot work without, for which
`PIPEDRIVE_API_TOKEN` stands in, and `create_persons`, which takes `true` or `false`. `jason plugin list` says which are
set and which are missing, and which of the two texts `create_persons` holds, and `jason plugin set-config pipedrive
<key>` writes one; the README names that verb for `create_persons`. Nothing the plugin does changes: it still reads
`True`, in any case, as on.

Jason 0.52.5 or newer: an earlier runtime rejects the reload, as every package problem does, over the manifest's new
section (`unknown_field`).

## 1.0.3

A read of the person from Jason whose answer was lost or late (the plugin host's `runtime_answer_lost` or `runtime_timeout`,
of the class ambiguous) is handed on as transient under the same code and tried again, since `contact.get` is a read, where
1.0.2 ended the line. `memory_mb: 512` stays, measured: at the host's default of 64 MiB the check ends on a first page of a
hundred notes of 15,000 characters, and eight pages near the host's 4 MiB cap on an answer fit in 384 MiB and not in 256.
The README says when two lines about one send make two notes, that the offset paging of the check is one of those cases,
that a step a provider's own sequence sends creates no person, that a fact can be skipped while the search does not yet
show a person just made, that an address over 100 characters is refused by the search, that a page of notes past the
answer cap ends `pipedrive_answer_unreadable`, what an installation that lowered `Plugins:Limits:MaxMemoryMb` gets (a
reload refused whole while the running plugins keep running, a start with no plugin loaded) and the way out, `jason plugin remove
pipedrive` or a raised ceiling, how earlier sends are brought in when creating is turned on later (a rewind of
`message_sent_observed`, then of the other kinds about a person, and what the first rewind alone leaves, among it that the
plugin does not consult Jason's do-not-contact register before it creates), that
the person's own computed fields move with any note, and it moves the format of a note's `add_time` from the unproven list
to what Pipedrive's reference states.

## 1.0.2

With creating persons on, a person is no longer made before the plugin has also read the hundred newest persons of the
company from Pipedrive's list of persons (`GET /api/v2/persons`, newest first by add time), which is not the search, and
used a person holding the address there. The read comes after the two searches and is the last before the create; it
carries no address in its URL and costs 10 of the company's daily request tokens, only where a person is about to be made.
It closes two ways a second person could follow while the search did not yet show the first, if the list does: a run that
failed after a confirmed create and was tried again, and two sends to one new address handled one after the other. A second
person remains possible where the list does not show the new person either, which Pipedrive's pages do not say, or where
more than a hundred persons were added between the first creation and the retry. What the list answers for a company with
no persons is not documented: `data` null and an empty array are both read as nobody. Any other answer, or a malformed
person in it, ends `pipedrive_answer_unreadable` and nothing is created. No new failure code.

## 1.0.1

Words only; no change to the code. The README names the second way a duplicate person can follow: one send, a run that
fails after a confirmed create, and a search that does not yet show the new person at the retry. It says what a run without
the read family ends with (`plugin_exception`, not `capability_not_granted`), and it promises no fixed time for a retry.

## 1.0.0

First release. A subscriber of six journal kinds - `message_sent_observed`, `provider_send_observed`,
`message_bounce_observed`, `inbound_reply_observed`, `reply_classified` and `suppression_added` - that adds one note per
fact to the Pipedrive person it concerns, found by an exact search for the person's email address (the lowest id where
several persons hold it), after looking for the fact's marker on the person's notes, so a line handed again writes
nothing. It reads Jason by `contact.get` alone, never a reply's text, never changes or deletes a Pipedrive record, and
creates a person only for a message Jason sent and only where `create_persons` is `true`. The token comes from
`Plugins:Config:pipedrive:token` or `PIPEDRIVE_API_TOKEN` and travels in the `x-api-token` header. Proven against
Pipedrive's documentation only; what that leaves open is in [README.md](README.md).
