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

# Jason 0.54.0-rc.1

Jason 0.54.0 holds everything 0.53.2 does, which
[that release's notes](https://github.com/reply-team/jason-ai/blob/v0.53.2/RELEASE-NOTES.md) tell.

## What is new since 0.53.2

- **The journal forwarder's README shows how to start an n8n workflow and fill a Google Sheet.** A Webhook node takes each line Jason writes
  of the kinds you grant; a row in a sheet comes through n8n or through a script in the sheet.
- **A card's buttons stand right under it, and one press is your own message.** In Claude Code's desktop app Refresh,
  Review, More, Go and All plugins moved from inside Jason's cards to a strip under each: a press sends its sentence as
  you, with no question from the app in between, and Go is your yes to the agent the card shows. Open on a row stays in
  the card. [Jason's cards](https://github.com/reply-team/jason-ai/blob/v{{version}}/docs/cards.md).

## Upgrading from 0.53.2

- **The database does not change.**
