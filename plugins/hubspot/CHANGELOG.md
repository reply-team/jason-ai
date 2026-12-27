# Changelog

This package versions independently of the Jason runtime, under SemVer.

## 1.1.7

Words only. The README's "Beside another subscriber" says that a line one plugin of a shared chain failed still goes to the plugins after it, as Jason does from 0.54.0, and that a rewind brings it back to the one that failed. What the plugin does is unchanged.

## 1.1.6

Words only. The README's "Beside another subscriber" says the order of a shared chain as plugin-id order, alphabetical by the plugin's id, and no longer lists Jason's own packages, so a package added later leaves it true. What the plugin does is unchanged.

## 1.1.5

Words only. The README says when a message Jason sent gets its note: once a read of the send's status finds it sent. A message sent straight away gets none until a role or a person asks for that read, with the command that does it and its form for Windows PowerShell 5.1, or until Jason makes one after a bounce; one scheduled for a set time is checked about 15 minutes after that time. It said "for each message Jason sent" with no condition. An answer Jason sends in a thread gets no note, and the README lists one more limit: with a provider that moves a thread for Jason's own answer and does not say who moved it, a note may say that the contact wrote back; Reply does not move it. Bringing in earlier sends says that only a send found sent by such a read has a line to rewind. What the plugin does is unchanged.

## 1.1.4

Words only. The help of `create_contacts` and the README say that a contact is made for a message Jason sent by any channel, at the person's email address, and that a contact made this way carries no note of an earlier opt-out. The README's step 2 gives the token on the Plugins page or with `jason plugin set-config hubspot token` first, says that both write it to the settings file and what to do where standard input is no terminal, and keeps the variable of the runtime's environment as the way that keeps the token out of that file. What the plugin does is unchanged.

## 1.1.3

Words only. The README's opening says what is proven against a real HubSpot account: its main path, notes written to real contacts. What HubSpot's reference leaves open is still listed, unchanged, under the section that lists it.

## 1.1.2

Words only. The README's section on creating contacts gives the command first, as the way that changes only its own entry of the settings file, and says that the line it shows is a key to add inside the file's one `Plugins` object, never pasted in place of the file nor as a second `Plugins` key.

## 1.1.1

Words only. The README says that five of the six kinds read the person's address with `contact.get`, and that without
the read family a line of those five ends `plugin_exception`, while a `suppression_added` line carries the address and
is written without it. It says that `--env HUBSPOT_TOKEN` is needed only where the token is in that variable, and that
from Jason 0.52.5 neither `jason plugin list --human` nor `jason status` asks for it while the key `token` holds the
token. A new paragraph, "Beside another subscriber", says that every plugin granted a kind shares one chain and one
position, in plugin-id order unless `Subscriptions:Order:<kind>` says otherwise, and that a failure withholds that line
from every plugin after the one that failed until the kind is rewound: in the default order a line this plugin failed is
withheld from the Pipedrive plugin, and not the other way round.

## 1.1.0

The manifest declares the settings the plugin reads, under `config`: `token`, a secret it cannot work without, for which
`HUBSPOT_TOKEN` stands in, and `create_contacts`, which takes `true` or `false`. `jason plugin list` says which are set
and which are missing, and which of the two texts `create_contacts` holds, and `jason plugin set-config hubspot <key>`
writes one; the README names that verb for `create_contacts`. Nothing the plugin does changes: it still reads `True`, in
any case, as on.

Jason 0.52.5 or newer: an earlier runtime rejects the reload, as every package problem does, over the manifest's new
section (`unknown_field`).

## 1.0.3

With `create_contacts` on, a contact is created only for a message Jason sent (`message_sent_observed`), the rule the
Pipedrive plugin has. A send read from the account's events, a bounce, a reply and a verdict about an address HubSpot does
not hold are skipped as `contact_not_in_hubspot`, creating on or not, where 1.0.2 created a contact for each of them. A
bounce creates nothing itself, but the send it follows writes `message_sent_observed`, which creates the contact when
creating is on, so an address that bounced has a contact once its send was read; a bounce read in the same moment as its
send can run first and be skipped, until `message_bounce_observed` is rewound to it. Creating on later brings earlier sends
in by a rewind of `message_sent_observed`, then of the other kinds about a person, so that what came after each send lands
on the contacts the first rewind made; the README says what the first rewind alone leaves, and that the plugin does not
consult Jason's do-not-contact register before it creates.

The check reads a contact's notes 100 to a page, where 1.0.2 read 200; five pages, so a check now covers 500 notes within a
day of the fact's moment, not 1,000. The manifest asks the plugin host for 512 MiB of memory (`memory_mb: 512`), where
1.0.2 had the host's default of 64 MiB, which ended the check on a first page of a hundred long notes (25,000 characters
each) as `plugin_memory_exceeded`; measured against the test stand-in, the longest check the host's 4 MiB cap on an answer
allows, five pages, fits in 320 MiB and not in 256. An installation that lowered `Plugins:Limits:MaxMemoryMb` below 512
refuses the package's manifest: a reload is refused whole and the plugins running keep running, and a start loads no
plugin, until the ceiling is raised to 512 or more or the package is taken off with `jason plugin remove hubspot`.

A read of the person from Jason whose answer was lost or late (the plugin host's `runtime_answer_lost` or
`runtime_timeout`, of the class ambiguous) is handed on as transient under the same code and tried again, since
`contact.get` is a read, where 1.0.2 ended the line. The README says when two lines about one send make two notes, a note
deleted while the check pages among them, that a step a provider's own sequence sends creates no contact, what the
package's memory is, what a page past the answer cap ends with and what a lowered ceiling does to it, that the contact's
own computed activity fields move with any note, and that the notes search path is not yet proven against a real account.

## 1.0.2

Words only; no change to the code. The README no longer promises a retry after a fixed number of seconds: a transient
failure is tried again later, by the subscription's wait.

## 1.0.1

A note is counted as written only when HubSpot answers its creation with a JSON object that has an `id`. Any other success
answer (a proxy's page, an empty body, an object with no `id`) ends `hubspot_answer_unreadable`, transient, where 1.0.0
recorded the line as written with no note; the retry reads the contact's notes first, so it writes the note once, unless HubSpot's search has not yet shown a note that did land.

## 1.0.0

First release. A subscriber of six journal kinds - `message_sent_observed`, `provider_send_observed`,
`message_bounce_observed`, `inbound_reply_observed`, `reply_classified` and `suppression_added` - that adds one note per
fact to the HubSpot contact it concerns, found by the person's email address in a batch read's body, after looking for
the fact's marker on the contact's notes, so a line handed again writes nothing. It reads Jason by `contact.get` alone,
never a reply's text, never changes or deletes a HubSpot record, and creates a contact only where `create_contacts` is
`true`. The token comes from `Plugins:Config:hubspot:token` or `HUBSPOT_TOKEN`. Proven against HubSpot's published
documentation only; what that leaves open is in [README.md](README.md).
