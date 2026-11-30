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

# Jason 0.52.0-rc.3

Jason 0.52.0 brings Jason's cards into Claude Code's desktop app: when you ask your agent what waits for you, how an
agent is doing or how today went, it can answer with a card in the conversation instead of a list in text, and put your
own decisions on buttons right under it. To draw them, this release registers a plugin in Claude Code, Claude Code's
plugin `jason`, wherever Jason's skills go into Claude Code. This is the third candidate, 0.52.0-rc.3: it is
published as a pre-release for a look before 0.52.0.

## What is new since 0.51.1

**Jason's cards**

- **Four cards in the conversation.** Today: what waits for your decision and the last 14 days of outreach across every
  agent, by day. Agent report: one agent's status, where its people stand, its last 30 days and what waits in it. Needs
  you: the approvals and questions waiting for you, with one opened whole, a letter with its sender, recipient, channel,
  thread, subject, body and the reviewers' doubts, or a question with its options; a waiting question's row shows its
  sentence cut to 160 characters, never through a character, and the opened question carries it whole. Start: the agent's proposal for a
  first campaign, which provider each channel sends through, the accounts Jason can send from, and what is on record.
  Each card can move into the pane beside the chat for more room. A letter taller than the conversation shows scrolls
  inside the card and ends with "End of the letter."; Expand shows it whole.
- **Where they are drawn.** In the Code tab of the Claude desktop app. Claude Code in a terminal draws no card: the same
  tools answer there in a sentence, and the agent goes on in text, as Jason's skills teach. No other agent host has
  cards, and Jason Desktop's own chat keeps the cards it has.
- **A card is not an act.** Nothing on a card approves, rejects, answers, starts or connects anything. The buttons that
  steer the conversation, Open, Review, More, Go and Refresh, each put a sentence of fixed words and ids into your
  message box, never a name or any text of a letter, for you to send or not. Refresh asks for the same card again.
- **You decide under the card.** Right under the Needs you card, the decide strip shows Approve and Reject for the
  letter or reply the card opened, or one button per option of a question. A press records your decision at once, under
  your name, with no model in between, through the same commands a terminal runs, and the strip then says who decided:
  "Approved by", "Rejected by" or "Answered by" and your account name. A first Reject runs nothing and asks "Reject this?
  It ends the work, and a rejection cannot be taken back." over Approve, Cancel and Reject, where only the Reject at the
  end confirms. For a second after any press of the strip, and after a block of it settles, no button of it acts, so a
  double click is one click. The strip's buttons are drawn in the desktop app only; anywhere else you decide in Jason Desktop or by telling the agent.
- **Your first steps under the Start card.** The connect strip under it reads the Reply CLI on the computer the session
  runs on: whether Reply is signed in and the state of its accounts, with Sign in with Reply, Add Gmail, Add Outlook,
  Add LinkedIn and Check again; its buttons hold for a second after an act ends, so a double click never opens a second
  link. Since a press opens a browser, its buttons are drawn only in the desktop app and only
  for a person at the computer the session runs on, never in a hosted session or one reached over SSH; elsewhere a
  line says to sign in and add accounts in Jason Desktop.
- **The skills use the cards** where the host draws them, and keep their text road everywhere else.
  [What each card is, and what it never does](https://github.com/reply-team/jason-ai/blob/v{{version}}/docs/cards.md).

**Claude Code's plugin `jason`**

- **This release registers a plugin in Claude Code.** Where Jason's skills go into Claude Code's own folder,
  `jason skills install`, `jason install` and the install scripts also place Claude Code's plugin `jason`: its folder
  in Jason's data directory, `claude-code/`, brought to the build's files at every deployment, and a registration for
  your account through Claude Code's own program, each line printed in full before it runs. Jason edits no file of
  Claude Code's, and no deployment runs `claude plugin uninstall`. It is a plugin of Claude Code's, not one of Jason's,
  so `jason plugin list` never shows it. A Claude Code session started after the registration loads it. `jason skills
  install --dry-run` names the lines and runs none; in a chat turn of Jason Desktop or a run Jason launched, it says
  the plugin would be neither registered nor taken off, and that nothing was written or run.
- **Auto mode.** In Claude Code's auto mode the plugin answers the classifier's question for its own two strip calls,
  since they only read and draw; in a mode that asks you, Claude Code asks about them as about any tool.
- **One registration an account.** Where another installation's stands, a deployment takes its place by adding its own
  folder and then `claude plugin update jason@jason-cards -s user`, taking nothing off first, and says whose it was.
- **Off stays off.** One you took off, or turned off, in Claude Code stays off at every update and set-up. A typed
  `jason skills install` is your word to register: it registers it again, or turns it on again.
- **Where it stands.** `jason status` says so in its `claude_code_plugin` check, read from Jason's own record: among its
  states, a registration Claude Code answered every line of without its list then showing it is said to be
  unconfirmed, whether it stands not known.
- **Taking it off.** `jason uninstall` takes it off where its registration names this installation. By hand:
  `claude plugin uninstall jason@jason-cards -s user`, then `claude plugin marketplace remove jason-cards`.
  [Where it is placed, kept and taken off](https://github.com/reply-team/jason-ai/blob/v{{version}}/skills/runtime/operating-the-installation/SKILL.md).

## Upgrading from 0.51.1

- **Updating from 0.51.1.** On macOS and Windows, Jason Desktop's update item takes this version, and so does
  `jason update apply` in a terminal. On Linux, a deb takes it with the system's own updates, and an AppImage by its own
  update item or `jason update apply`. The first start of this version then sets Jason up again, as after any update.
- **The update registers Claude Code's plugin `jason` too.** The version you update from hands its skills step to the
  new executable, which places the plugin once where that update redeploys Jason's runtime skills into Claude Code's
  own folder together with this installation's role skills.
- **An installation on another data directory** than `~/.jason` gets the plugin only from `jason install` or a typed
  `jason skills install`, never from an update.
- **A command-line install updated from before 0.52** that did not get it that way gets the plugin from Jason
  Desktop's finishing step, or from a typed `jason skills install`.
- **Going back to a version before 0.52** with `jason update rollback` takes the plugin off first.
- **This version does not migrate the database.**

## Known issues

- Another plugin installed in the same Claude Code can hook the jason plugin's presses, its state and the programs it
  runs.
- Whoever can write the plugin's `installation.json`, in its folder in the data directory, chooses the program a press
  starts.
- The name a decision is recorded under is the session's account name, as the environment gives it.
- The decide strip cannot know that Claude Code really drew the card, only that Jason's server served it.
- An agent with a shell can still decide by the command line, as it always could; the skills tell it not to.
- Claude Code holds one registration of the plugin for an account, so with two installations on one account the last
  deployment owns the cards.
- "Desktop app only" is not "this computer only": the connect strip reads what it can of the session (whether it is
  hosted, an SSH session's marks, the platform), and a session reached any other way, a remote desktop or a tunnel the
  environment does not mark, is beyond what it can know.
- An item the Needs you card cannot draw whole, an operation that is not a letter or a format it has no drawing for, is
  shown as what it is and decided in Jason Desktop or in words.
