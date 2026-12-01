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

# Jason 0.52.1

Jason 0.52.1 is about which Reply account Jason works as. Jason Desktop's Accounts page now shows one card for each
Reply account the Reply CLI holds, each bound to one login and one Reply team and marked with what Jason uses it for,
and it says what it could not read instead of guessing a state. Claude Code's connect strip acts on the Reply account
Jason's work uses, the Start card names the account each channel sends through, and a chat's accounts card shows the
accounts the conversation is about. This version needs reply-cli 0.25.0.

## What is new since 0.52.0

**Reply accounts in Jason Desktop**

- **One card per Reply account.** A Reply account is a profile of the Reply CLI. The Accounts page shows a card for
  each profile `reply profile list` gives and for each profile a route to the Reply plugin names, read at every look:
  Jason keeps no list of accounts of its own. Everything on a card, every read, act and sign-in, runs with
  `--profile <name>`.
  [What the Accounts page shows and does](https://github.com/reply-team/jason-ai/blob/v{{version}}/docs/desktop.md).
- **What a card says.** Its head reads "Reply account" and the profile's name, its marks, and one status at its right:
  Ready, Choose a team, Your answer needed, Not signed in, Signing in… or Could not be read. A signed-in card shows its
  Login and its Team, the team by its name with its organization. The marks, at most one a channel and each with a hint
  that says it in a sentence: Used for campaigns (the account the global default route names), Used for email, Used for
  LinkedIn and Used for other work. A profile that is not on Reply's production shows a small mark with its address.
- **One login and one team per account.** A signed-in card offers no second sign-in: another login is another Reply
  account. Every signed-in account is bound to one Reply team, pinned on its profile: a sign-in with one team is bound
  to it, one with several asks on its card. A ready card whose login is in more than one team offers Change team. A
  change of team, made there or in a terminal, moves the campaigns that send through the account, but not one whose
  route names a team of its own: that one keeps sending in its route's team. Where a sign-in changes whom an account
  sends as, another login or a team it can no longer work in, the card says what the account was and what it is now, and
  offers Keep it and Sign out. After Keep it on another login in several teams, the card asks which one; until you
  choose, campaigns whose route names no team of its own still send in the team its profile is pinned to where that
  login is in it, and the card names it.
- **The default.** Where Jason has no global default, the first account signed in on a card becomes it. Make default is
  offered for an account signed in elsewhere before a default was made, while nothing is the default. Jason Desktop sets
  a default once and never moves it: moving it stays `jason route set --global`'s.
- **Adding, signing in, signing out, removing.** Add Reply account makes a profile under a name. A browser's sign-in can
  be cancelled. Sign out and Remove ask first and act in the Reply CLI itself, so a terminal's `reply` loses the
  sign-in or the profile too. Sign out ends a browser's sign-in at Reply as well; where Reply does not confirm it, the
  card says the sign-in may still be valid there.
- **Check again** is one ⟳ icon at the top of the Reply section. The acts on Reply accounts run one at a time.
- **Outside the Accounts page,** the Reply card of the Connect panel and of a draft campaign's chat shows the default
  account, or the profile `default` where there is none. While Jason's routes cannot be read, as while the runtime
  starts, it shows no account and no act on one: it says that which Reply account is the default could not be read,
  and offers Check again alone.

**The connect strip and the Start card in Claude Code**

- **The connect strip acts on the Reply account Jason uses:** the profile the global default route names; for a default
  that names no profile, the one the Reply CLI is set to; with no default to Reply, `default`. Every read, the sign-in
  and each connect name that profile, one whose name begins with a hyphen included, and the strip's line names the
  account. Where it cannot learn which account that is, it says so and offers Check again alone. A name it cannot show
  (blank, or holding a control character or a line break) is said as that too: nothing runs for it, and the line points
  to Jason Desktop's Accounts page. Its minimum Reply CLI is Jason Desktop's.
- **The Start card names the account each channel sends through** ("This agent’s email goes through Reply account
  “work”."), taken from the route that sends the channel and shown under the plugin's own name. Where the route names no
  profile and the plugin's binding takes one, the messages go through "whichever Reply account is current"; a plugin
  whose binding takes no profile gets no account line.
  [The connect strip](https://github.com/reply-team/jason-ai/blob/v{{version}}/embedded/claude-code/README.md) and
  [the cards](https://github.com/reply-team/jason-ai/blob/v{{version}}/docs/cards.md).

**The chat**

- **A chat's accounts card shows the Reply accounts the conversation is about:** in a campaign's chat, the accounts its
  sends go through, channel by channel; in a chat about no campaign, the default; or exactly the accounts the AI names.
  It draws each in the Accounts page's words, says which channels no route sends, and names the runtime's plugin only
  where something is wrong with it.
- **The chat's AI is told the accounts** at each turn: each by type and name, which is the default, and for a signed-in
  one its login, its team and its organization, never a mailbox, a key or an address. Its facts about an account come
  from Jason (`jason route resolve`, `jason sender list`), never from `reply`.
- **The chat runs no `reply` command without your Full access.** `reply auth status` and `reply account list` no longer
  run on their own: outside Full access a `reply` command the chat recognizes is refused, with no card to allow it, in a
  sentence that says where the answer is, and any other spelling of one is asked on a card.

**The Reply CLI**

- **Jason needs reply-cli 0.25.0.** It keeps your Reply sign-in when a token refresh fails for a passing reason, and on
  Windows while another program holds the credentials file for a few seconds; a sign-out ends a browser's sign-in at
  Reply's sign-in server; and every browser sign-in shows Reply's sign-in form, so a second Reply account is never
  signed in as the first, and clears a team pin the new sign-in cannot use.

## Fixed since 0.52.0

- **The Accounts page no longer shows, acts on and calls used an account Jason's work may not use.** Its one Reply card
  asked the Reply CLI as a terminal would, with no profile and in the desktop's own environment, and said "Jason uses
  this sign-in" wherever the default route named the Reply plugin, whichever account campaigns sent from.
- **The connect strip no longer acts on whichever profile the Reply CLI is set to.** Its sign-in, and Add Gmail, Add
  Outlook and Add LinkedIn, could act on an account Jason's work does not send from.
- **The Start card no longer says that no provider is connected where a route names one that cannot be used now.** It
  says "Reply cannot be used now" where something on this machine holds the plugin back, and "The route to Reply cannot
  send now" where the route is the cause; with no agent yet and a plugin that does not send messages, "Reply (reply)
  does not send messages.".
- **Your Reply sign-in is no longer lost when a token refresh fails for a passing reason** (a 429, a 5xx, a timeout, a
  network error, or two `reply` commands refreshing it at once), since Jason needs a Reply CLI that keeps it.
- **The Reply cards say what they could not read, never a state in its place.** A sign-in that could not be read is no
  longer "Not signed in", a version that could not be read no longer asks for an update, routes that could not be read
  no longer say Jason does not use the sign-in, a failed read of the links still waiting is said, and with no Reply CLI
  found no sign-in is stated. An empty list is still said by nothing.
- **The Reply plugin's line no longer flashes at the top of the window while Jason Desktop updates the Reply CLI at its
  start.** It waits for that update, at most 30 seconds, and shows where the update did not mend the plugin.
- **A refusal from Reply names the step Reply refused:** the Reply plugin's trace keeps the Reply CLI's own sentence,
  such as "Reply did not import the contact.", beside its code.
- **On Linux, the running Jason Desktop is docked under its own icon,** for the deb, and for an AppImage after its next
  update.
- **A start deploys Reply's skills where any Reply account is signed in,** not only the Reply CLI's current profile.
- **What Jason Desktop answers is shown without the window's own wrapper** ("Error invoking remote method…") around it.

## Upgrading from 0.52.0

- **Update the Reply CLI to 0.25.0 or later.** Below it the Reply plugin is unavailable, and nothing is sent through
  Reply. A start of Jason Desktop in Live updates it once for this minimum, where npm is on the computer and the update
  is not turned off, and the Reply card says when it is needed. If you do not start Jason Desktop, or it could not
  update it, nothing is sent through Reply until you run `npm install -g reply-cli`.
- **Updating from 0.52.0.** On macOS and Windows, Jason Desktop's update item takes this version, and so does
  `jason update apply` in a terminal. On Linux, a deb takes it with the system's own updates, and an AppImage by its own
  update item or `jason update apply`. The first start of this version then sets Jason up again, as after any update.
- **Your Reply accounts after the update.** The Accounts page shows a card for each profile the Reply CLI holds and each
  one a route names. A signed-in account whose login is in more than one Reply team, and whose profile pins none, asks
  on its card which team it works in. Your global default is left as it is.
- **Jason Desktop no longer hands `REPLY_PROFILE`, `REPLY_API_KEY`, `REPLY_TEAM_ID` or `REPLY_CONFIG_DIR` to the Reply
  CLI it starts:** each card names its profile. A route that names no profile still follows the Reply CLI's current
  profile.
- **Jason Desktop keeps a note of each Reply account** as it last saw it, `desktop/reply-account-notes.json` in the data
  directory.
- **The Reply plugin package is 0.20.1.**
- **This version does not migrate the database.**

## Known issues

- A campaign with no route of its own follows the global default at every step, so moving the default with
  `jason route set --global` moves running campaigns with it. Jason Desktop never moves a default once it is set.
- Jason Desktop takes the computer to have one Reply CLI configuration: a runtime started with another `XDG_CONFIG_HOME`
  than the desktop's reads Reply accounts the Accounts page cannot see.
- The connect strip reads one Reply account, the default: a campaign whose own route names another profile is not
  followed by it. The Start card names that campaign's account for each channel.
- With no global default to Reply, the connect strip acts on the profile `default`, even where a route for a channel or
  an operation names another Reply account. The Start card above it names that route's account.
- `REPLY_API_KEY`, `REPLY_TEAM_ID`, `REPLY_CONFIG_DIR` or `XDG_CONFIG_HOME` in Claude Code's environment still reach the
  Reply CLI the connect strip runs.
- At the first start after an update that leaves the earlier version's runtime running, such as a deb's update on Linux,
  the Reply plugin's line can still show for about two seconds while Jason Desktop updates the Reply CLI.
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
