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

# Jason 0.53.4

Jason 0.53.4 is a short release about the feedback you send on Jason. Masking finds more of what should not leave your
machine, such as a contact's name with or without its accents, and in Jason Desktop's chat the file `jason doctor`
writes can now go with an item. It holds everything 0.53.3 does, which
[that release's notes](https://github.com/reply-team/jason-ai/blob/v0.53.3/RELEASE-NOTES.md) tell.

## Fixed since 0.53.3

**What masking finds in feedback**

- **A contact's name is found with or without its accents,** whichever way your contact list and the item write it, in
  a log's JSON too: `José García` beside a contact listed as Jose Garcia, `STRAUSS` beside Strauß, and a Greek name in
  capitals. So is a company's name. It went as written where the item had accents the list did not, or where one wrote
  ß, ł, ø or æ and the other ss, l, o or ae.
- **Your home folder, Jason's own folders and your account's name are found as a log's JSON writes them,** where they
  hold a letter outside plain English, which JSON writes as an escape, `\u00EB` for ë. Such a folder or name went as
  written.
- **A number or an address is found in more of the ways it is written,** in a log's JSON too: a contact's number with
  a slash, another kind of dash or another script's digits; anybody else's number in international or North American
  form with another kind of dash or another script's digits, and right after a line break in a log's JSON; and an
  email address with an apostrophe, an ampersand or a backtick in it, or a plus sign as JSON writes it, masked whole
  where part of it went as written.
- **A contact's name, company, handle or site that holds your account's, machine's or domain's name is masked
  whole.** Only that name was masked, and the rest went as written: with the account `sam`, a contact's handle
  `@sam_doe_acme` went as `@<user>_doe_acme`. 0.53.1 did the same for an email or LinkedIn address.
- **The Runtime API's page says what masking finds, and that it is best effort, not a guarantee:** the preview shows
  the item exactly as it would go, so read it before you send it.
  [The Runtime API](https://github.com/reply-team/jason-ai/blob/v{{version}}/docs/runtime-api.md).

**Feedback from Jason Desktop's chat**

- **The file `jason doctor` writes can go with an item from Jason Desktop's chat.** Plain `jason doctor` writes it in
  Jason's data folder, which the chat's agent cannot read, so the file it proposed for a problem could be neither read
  nor attached there. Where the chat's mode runs commands, your agent now has `jason doctor` write it in the chat's own
  folder, once the dry run has listed that file and you have said yes, and attaches it from there. It still goes as it
  is, unmasked.
  [The skill](https://github.com/reply-team/jason-ai/blob/v{{version}}/skills/runtime/feedback-on-jason/SKILL.md).

**The login's name on Windows**

- **On Windows, your agent sets the feedback level under your login's name,** the one Jason's command line writes your
  other acts under. It read the name with `whoami`, which on Windows prints the machine's or the domain's name before
  it, so a level set on Windows was recorded under a second name.

**The Reply plugin package 0.22.1**

- **Reply's answer that it made no request is taken as such only at 500, the status Reply sends it with.** The Reply
  plugin package took it so at any status, and the item was handed to you to post in public, even where the request may
  have been made. At any other status of 500 or above, the send now says that the request may have been made, and the
  item is not sent again: if it went, Reply's email says so. At 400 it says that Reply refused a field of the item, and
  that nothing was made.
  [The Reply plugin package's changes](https://github.com/reply-team/jason-ai/blob/v{{version}}/plugins/reply/CHANGELOG.md).

**The pages**

- **The install guide names `--feed` (`-Feed` on Windows) beside `--version`,** and says that a feed of your own may be
  a folder, an https address or http on this machine's own loopback address. It said that `--version` was the one flag
  taken, and that any address that is not https is refused.
  [Installing](https://github.com/reply-team/jason-ai/blob/v{{version}}/docs/INSTALL.md).

## Upgrading from 0.53.3

- **The database does not change.**
- **The Reply plugin package moves to 0.22.1,** in place of 0.22.0. Jason Desktop's first start of 0.53.4 places it,
  however that version came, and so does `jason update apply`; where neither has run, `jason plugin update` does. A
  Reply package edited on this machine is left as it is, until `jason plugin install reply --replace` puts 0.22.1 in its
  place and drops your edit.
- **Restart Jason where the update did not:** `jason runtime restart`. Masking is the runtime's, so until the runtime
  runs 0.53.4 an item is masked as 0.53.3 masks it.

## Known issues

- **In Jason Desktop's chat, a diagnostic file your agent collects to find out why work stopped is written in Jason's
  data folder,** which the chat's agent cannot read. It is there for you to open, at the path `jason doctor` prints;
  for an item of feedback, your agent writes one in the chat's own folder.
