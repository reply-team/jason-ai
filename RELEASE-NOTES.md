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

# Jason 0.53.2

Jason 0.53.2 is a short release after 0.53.1. A role that judges a reply now names it by the read Jason made of the
conversation, one id, and so finds who holds the sender's address and records a written "stop" without copying anything
out of the letter. It holds everything 0.53.1 does, which
[that release's notes](https://github.com/reply-team/jason-ai/blob/v0.53.1/RELEASE-NOTES.md) tell.

## What is new since 0.53.1

- **A card's buttons stand right under it, and one press is your own message.** In Claude Code's desktop app Refresh,
  Review, More, Go and All plugins moved from inside Jason's cards to a strip under each: a press sends its sentence as
  you, with no question from the app in between, and Go is your yes to the agent the card shows. Open on a row stays in
  the card. [Jason's cards](https://github.com/reply-team/jason-ai/blob/v{{version}}/docs/cards.md).
- **A reply is named by its read.** `jason reply record --read`, `jason contact list --read` and
  `jason suppression add --read` take the id of the work item Jason read the conversation with, and take the reply, its
  sender's address and its moment from there. The verdict, the people and the stop are then all about one letter.
  Everything you typed before works as it did, and a reply a role named by its moment, as in 0.53.1, is the same reply
  by its read.
  [The Runtime API](https://github.com/reply-team/jason-ai/blob/v{{version}}/docs/runtime-api.md).
- **A written "stop" from an address none of your contacts holds goes on the do-not-contact list however the address is
  spelled,** where it is an address its channel takes. Some were put to you as a question until now.
- **A reply that asks to stop is recorded even where a letter of yours followed it.**
- **A role judges a reply by every letter that came since the last one judged,** and reads the conversation once more where
  one came while it waited to run. A "stop" in any of them is recorded, or put to you where somebody else in the
  conversation wrote it.
- **An entry of the do-not-contact list is lifted by its id,** `jason suppression remove --entry`, beside the way by its
  channel and value.
- **A role reads a conversation in one plain form.** Each message is named by its moment, and an address or a name is
  there where it is written plainly; what is stored stays whole, and you see it as before, at the command line and in
  Jason Desktop.
- **A plugin that gives a read needs to be granted reading.** Where a plugin puts an address on the do-not-contact list by
  a read, its grant has to hold the `read` family too.
  [Plugins](https://github.com/reply-team/jason-ai/blob/v{{version}}/docs/plugins.md).

## Upgrading from 0.53.1

- **The database does not change.**
- **Restart Jason where the update did not:** `jason runtime restart`. A role that meets a runtime from before the update
  records nothing by a read there, and asks you for the restart.
- **A role skill you edited is kept, and works as before.** Inside a run it is shown a few values in the new form, as
  Customising Jason says. The parts worth taking from the new text are in the responder, in the manager and in its entry
  for a reply: each place that records a verdict, looks up an address or changes the do-not-contact list. In every role, the part under "How this runtime launched you" changed too.
  [Customising Jason](https://github.com/reply-team/jason-ai/blob/v{{version}}/docs/customising.md).
- **A program of your own that a role's launch starts, and that calls the Runtime API itself,** is asked to name its
  attempt in the `Jason-Attempt` header, as `jason` does.
  [Work execution](https://github.com/reply-team/jason-ai/blob/v{{version}}/docs/work-execution.md).

## Known issues

- **In a conversation of more than twenty messages Jason's own read holds the first twenty,** so the latest reply may not
  be in it. A role then reads on once, and where that does not reach the latest message, asks you.
  It asks you too where your provider does not say whether a later message is yours or theirs.
- **A letter that comes during the minutes a role is at work on the conversation is not in what it read.** It is judged when
  the conversation next moves: until then, read it yourself.
- **The other known issues of 0.53.1 stand,** as its notes tell them, but for the one about a "stop" from an address with
  unusual signs in it. You are still asked where the reply gives no address Jason can take, as on LinkedIn, where a
  provider gives a name.
