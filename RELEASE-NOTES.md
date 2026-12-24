<!--
What one release says of itself. The release workflow puts everything below its title into the release's body,
after the template's opening paragraph, with {{version}} filled in as the template's is; this comment is dropped,
so it is the only comment the file holds.

The shape: the title is `# Jason <version>`, then only these sections, each at most once:
`## What is new since <version>`, `## Fixed since <version>`, `## Upgrading from <version>` and `## Known issues`.
What is below this comment is the body of a public release, read on the release page and in the mail that announces
it: a link in it is an address into the public repository or the product's own, never a relative one.

After a release this file still names it: the version pull request leaves it as it is, and the next release rewrites
it. That is safe because a tag is checked before anything is built: a tag whose file is missing, untitled or names
another version stops the release there, so notes written for one release can never ship with another. The
button's run carries the template alone in that case, and says so. A candidate's tag needs the file to name the
candidate: v1.0.0-rc.1 reads `# Jason 1.0.0-rc.1`.

While a release's notes are not yet written, the file names its version with `-unwritten`, as
`# Jason <version>-unwritten`, which no tag carries, so a placeholder can never ship; whoever writes the notes
replaces the title and the body together.
-->

# Jason 0.53.1-rc.2

Jason 0.53.1 is a short release that mends two things: an email address with a character nobody sees in it no longer
slips past your do-not-contact list, and one of Jason's roles that is cut short and run again no longer writes the same
letter twice. This is its second candidate, 0.53.1-rc.2, published as a pre-release for a look before 0.53.1. It holds
everything 0.53.0 does, which
[that release's notes](https://github.com/reply-team/jason-ai/blob/v0.53.0/RELEASE-NOTES.md) tell.

## Fixed since 0.53.0

**The do-not-contact list and invisible characters**

- **An address is the address it reads as.** An address copied from a page or a file may carry a character nobody sees,
  such as a zero-width space. Jason kept it, so a do-not-contact entry for one spelling did not stop the other. Such
  characters are now left out wherever an address is given: by hand, in an import, by a search, on the list, and in what a
  plugin is handed. One kind stays, a joiner between two letters outside the Latin alphabet's plain ones, since some
  scripts spell with it.
  [The Runtime API](https://github.com/reply-team/jason-ai/blob/v{{version}}/docs/runtime-api.md).
- **Addresses stored before are put right at the first start,** on the list and at your contacts together, before anything
  is sent and after a copy of the database. Nothing is merged or deleted, and every stop you had holds. An address an
  earlier version stored that is no longer accepted stays as it is, and can still be put on the list by the text its
  contact shows.
- **One person held as two contacts, one stored with such a character and one without, is now one address.** A stop on
  either refuses every later email to both. Until then both may be written to, as any two contacts with one address are, so
  that person can get both contacts' letters. `jason contact list --channel email --value <address>` shows the two.
- **An email reply from such a person is heard.** Where a provider links both contacts to one record, a reply to a letter
  sent outside a sequence reached neither, a written "stop" included. It now reaches one of them, once: the one whose
  campaign holds the conversation, where one does. A stop recorded from it refuses every later email to both; the other
  contact's line and other channels end only where it is recorded for them too. Where messages go on their own to people
  who answered, one to either contact waits until that reply is judged. What such a person wrote before the update stays
  unheard: look in the mailbox.
  [Events](https://github.com/reply-team/jason-ai/blob/v{{version}}/docs/events.md).
- **Archiving a contact, or taking them out of a campaign, no longer stops the reading of their reply.** Everything else open
  about them is cancelled as before.

**A role's own commands**

- **The responder records a "stop" first,** before it writes anything else about the reply, so that the stop stands whatever
  happens to the rest of its run. On a small model a run could end with a command its agent host had refused, and nothing
  recorded.
- **Every role is told how to type a command its agent host will take,** and to type a refused one again. A role now names
  a reply by the moment it came.

**The same letter, written twice**

- **A role that is cut short and run again is told what its earlier runs made.** It finishes what is missing and does not
  make again what is there, a letter you rejected included. Each letter also has one key, made of identifiers alone, so the
  same letter has the same key in every run.
  [Work execution](https://github.com/reply-team/jason-ai/blob/v{{version}}/docs/work-execution.md).
- **A reused key's refusal says how the item it made stands,** and no longer invites a new key for the same work.

## Upgrading from 0.53.0

- **This candidate is installed by hand.** Jason Desktop's update and `jason update apply` move to the latest release,
  which a candidate never is. The install line that names it, under Installing below, installs it over 0.53.0 or
  0.52.5 on Windows and on a Linux with apt. On a Mac and with an AppImage, replace Jason.app or the AppImage with this
  release's own.
  [Updating](https://github.com/reply-team/jason-ai/blob/v{{version}}/docs/release-and-update.md).
- **A letter to a contact whose address held such a character is asked again,** where it was waiting for your yes or
  approved and not yet sent when you updated.
- **`out` in `jason campaign summary` may rise at the update, with no work done:** it counts the people your do-not-contact
  list stops, and the list now stops people it did not recognise before.
- **Going back to 0.53.0 works.** It starts on the same data, and every stop holds for the address as it reads. To that
  version an address typed again with such a character is another address, as it always was, and where the list held one
  address twice, lifting one entry there lets the person be written to. Nor does it hold an automatic letter to the other
  of two such contacts for a reply nobody has judged. Going back to 0.52.5 leaves no plugin loaded, as it does from 0.53.0,
  until `jason plugin install reply --replace`.
- **If you edited a role's skill, the update keeps your file, and it lacks what this release changes.** The simplest way is
  to start from this release's file and put your own words back. Without the new text a later run of that role may not read
  your skill, may write a letter twice, or may leave a written stop unrecorded. What changed: in every role the
  `description` and the part under "How this runtime launched you"; in the manager, the planner and the responder the key
  of a send; in the responder and the manager how a reply is named and a stop is recorded.

## Known issues`.
What is below this comment is the body of a public release, read on the release page and in the mail that announces
it: a link in it is an address into the public repository or the product's own, never a relative one.

After a release this file still names it: the version pull request leaves it as it is, and the next release rewrites
it. That is safe because a tag is checked before anything is built: a tag whose file is missing, untitled or names
another version stops the release there, so notes written for one release can never ship with another. The
button's run carries the template alone in that case, and says so. A candidate's tag needs the file to name the
candidate: v1.0.0-rc.1 reads `# Jason 1.0.0-rc.1`.

While a release's notes are not yet written, the file names its version with `-unwritten`, as
`# Jason <version>-unwritten`, which no tag carries, so a placeholder can never ship; whoever writes the notes
replaces the title and the body together.
-->

# Jason 0.53.1-rc.2

Jason 0.53.1 is a short release that mends two things: an email address with a character nobody sees in it no longer
slips past your do-not-contact list, and one of Jason's roles that is cut short and run again no longer writes the same
letter twice. This is its second candidate, 0.53.1-rc.2, published as a pre-release for a look before 0.53.1. It holds
everything 0.53.0 does, which
[that release's notes](https://github.com/reply-team/jason-ai/blob/v0.53.0/RELEASE-NOTES.md) tell.

## Fixed since 0.53.0

**The do-not-contact list and invisible characters**

- **An address is the address it reads as.** An address copied from a page or a file may carry a character nobody sees,
  such as a zero-width space. Jason kept it, so a do-not-contact entry for one spelling did not stop the other. Such
  characters are now left out wherever an address is given: by hand, in an import, by a search, on the list, and in what a
  plugin is handed. One kind stays, a joiner between two letters outside the Latin alphabet's plain ones, since some
  scripts spell with it.
  [The Runtime API](https://github.com/reply-team/jason-ai/blob/v{{version}}/docs/runtime-api.md).
- **Addresses stored before are put right at the first start,** on the list and at your contacts together, before anything
  is sent and after a copy of the database. Nothing is merged or deleted, and every stop you had holds. An address an
  earlier version stored that is no longer accepted stays as it is, and can still be put on the list by the text its
  contact shows.
- **One person held as two contacts, one stored with such a character and one without, is now one address.** A stop on
  either refuses every later email to both. Until then both may be written to, as any two contacts with one address are, so
  that person can get both contacts' letters. `jason contact list --channel email --value <address>` shows the two.
- **An email reply from such a person is heard.** Where a provider links both contacts to one record, a reply to a letter
  sent outside a sequence reached neither, a written "stop" included. It now reaches one of them, once: the one whose
  campaign holds the conversation, where one does. A stop recorded from it refuses every later email to both; the other
  contact's line and other channels end only where it is recorded for them too. Where messages go on their own to people
  who answered, one to either contact waits until that reply is judged. What such a person wrote before the update stays
  unheard: look in the mailbox.
  [Events](https://github.com/reply-team/jason-ai/blob/v{{version}}/docs/events.md).
- **Archiving a contact, or taking them out of a campaign, no longer stops the reading of their reply.** Everything else open
  about them is cancelled as before.

**A role's own commands**

- **The responder records a "stop" first,** before it writes anything else about the reply, so that the stop stands whatever
  happens to the rest of its run. On a small model a run could end with a command its agent host had refused, and nothing
  recorded.
- **Every role is told how to type a command its agent host will take,** and to type a refused one again. A role now names
  a reply by the moment it came.

**The same letter, written twice**

- **A role that is cut short and run again is told what its earlier runs made.** It finishes what is missing and does not
  make again what is there, a letter you rejected included. Each letter also has one key, made of identifiers alone, so the
  same letter has the same key in every run.
  [Work execution](https://github.com/reply-team/jason-ai/blob/v{{version}}/docs/work-execution.md).
- **A reused key's refusal says how the item it made stands,** and no longer invites a new key for the same work.

## Upgrading from 0.53.0

- **This candidate is installed by hand.** Jason Desktop's update and `jason update apply` move to the latest release,
  which a candidate never is. The install line that names it, under Installing below, installs it over 0.53.0 or
  0.52.5 on Windows and on a Linux with apt. On a Mac and with an AppImage, replace Jason.app or the AppImage with this
  release's own.
  [Updating](https://github.com/reply-team/jason-ai/blob/v{{version}}/docs/release-and-update.md).
- **A letter to a contact whose address held such a character is asked again,** where it was waiting for your yes or
  approved and not yet sent when you updated.
- **Going back works.** The earlier version starts on the same data, and every stop holds for the address as it reads. To
  that version an address typed again with such a character is another address, as it always was, and where the list held
  one address twice, lifting one entry there lets the person be written to. Nor does it hold an automatic letter to the
  other of two such contacts for a reply nobody has judged.
- **If you edited a role's skill, the update keeps your file.** Take its new first line, the `description`, and the
  section "When this run is not the item's first" from this release, or a later run of that role may not read your skill.

## Known issues

- **A person held as two contacts is still not heard on LinkedIn.** Where a provider links both to one record, a LinkedIn
  reply reaches neither, a written "stop" included. Archiving one of the two does not bring it back, so read such a
  person's LinkedIn replies in the provider's inbox.
- **Tidy a duplicate by archiving it, not by taking its address off.** Where the address of one of two such contacts is
  changed or taken off after a provider linked both to one record, the person's answer outside a sequence reaches no
  campaign, a "stop" in it is not recorded, and the next letter goes. The same answer is also heard by nobody where two
  campaigns wrote to one of the two and the other stands only in a draft campaign.
- **`opted_out` in `jason campaign activity`** does not count, for the days before the update, an opt-out of an address
  stored with such a character. The stop itself holds.
- **A person your provider holds only under such an address, and whom Jason never linked,** is not found by the address
  without it. The Reply plugin then makes that person at Reply again, and an opt-out made only at Reply is not seen; the
  HubSpot and Pipedrive plugins make a second record where creating is on. A stop on Jason's list holds.
- **A small model may still give up after a refused command,** and its run then fails. The manager is woken by a failed
  responder and looks at the reply.
- **A "stop" from an address with unusual signs in it, which none of your contacts holds,** is put to you as a question: add
  the address to the do-not-contact list yourself.
- **A manager's review or a responder that is cut short is not run again by default:** the next one is new work and is not
  told what the earlier one made, so look at what waits for you before you approve two letters to one person.
