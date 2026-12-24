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

# Jason 0.53.1-rc.1

Jason 0.53.1 is a short release that mends two things: an email address with a character nobody sees in it no longer
slips past your do-not-contact list, and one of Jason's roles that is cut short and run again no longer writes the same
letter twice. This is its first candidate, 0.53.1-rc.1, published as a pre-release for a look before 0.53.1. It holds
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
  either holds both. Both may still be written to, as any two contacts with one address are, so that person can get both
  contacts' letters. `jason contact list --channel email --value <address>` shows the two.
- **An email reply from such a person is heard.** Where a provider links both contacts to one record, a reply to a letter
  sent outside a sequence reached neither, a written "stop" included. It now reaches one of them, once: the one whose
  campaign holds the conversation, where one does. A stop recorded from it holds both. Where messages go on their own to
  people who answered, one to either contact waits until that reply is judged. What such a person wrote before the update
  stays unheard: look in the mailbox.
  [Events](https://github.com/reply-team/jason-ai/blob/v{{version}}/docs/events.md).
- **Archiving a contact, or taking them out of a campaign, no longer stops the reading of their reply.** Everything else open
  about them is cancelled as before.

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
  campaigns wrote to one of the two and the other stands only in a draft campaign. This is open in this candidate.
- **`opted_out` in `jason campaign activity`** does not count, for the days before the update, an opt-out of an address
  stored with such a character. The stop itself holds.
- **A person your provider holds only under such an address, and whom Jason never linked,** is not found by the address
  without it. The Reply plugin then makes that person at Reply again, and an opt-out made only at Reply is not seen; the
  HubSpot and Pipedrive plugins make a second record where creating is on. A stop on Jason's list holds.
- **A manager's review or a responder that is cut short is not run again by default:** the next one is new work and is not
  told what the earlier one made, so look at what waits for you before you approve two letters to one person.
