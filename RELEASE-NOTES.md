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

# Jason 0.52.2

Jason 0.52.2 is a small release about your agents in Claude Code's desktop app. Ask which agents you have and the
answer is the Agents card: the list of your agents, with their counts, a filter for each status and a row for each
agent. Open on a row shows that agent's report in the same card, and All agents brings the list back. A strip under the
card holds New agent and Refresh. And the cards' buttons now act on one press: the sentence a press puts in your
message box is sent for you, with a draft of yours in the box too.

## What is new since 0.52.1

**Your agents, in a card**

- **Ask which agents you have, and the answer is a card.** In Claude Code's desktop app, "which agents do I have?" draws
  the Agents card instead of a list in text: how many agents there are, archived ones left out, and how many people wait
  on you; a filter for All and for each status an agent has, Active, Paused or Draft, each with its count; and a table
  of up to 50 agents, the ones with the most people waiting on you first. Each row shows the agent's project and status,
  its people, the people waiting on you, and how many were contacted and replied over the last 30 days. A filter
  switches inside the card and asks for nothing; where a status has more agents than the rows, the card says "50 of 120"
  and More asks for that status.
- **Open an agent, and come back, without leaving the card.** Open on a row shows that agent's report in the same card,
  and All agents above the report shows the list again. Neither sends anything, and neither does anything in Jason. The
  card carries the reports of the agents it lists, so that your agent's context stays small; a report opened from the
  list says that it is as of the list, with the moment, and where Claude Code lets the card ask Jason for it, Open asks
  for a fresh one. Where the card is handed no reports, a row has no Open.
- **New agent and Refresh, under the card.** A strip of two buttons follows the Agents card. New agent starts a turn
  as if you had typed "I want a new agent: a new campaign set up with me. Tell me where to begin.", and Refresh draws the
  card again. A press writes nothing in Jason and runs no program; where Claude Code's desktop app does not draw buttons,
  a line says to ask your agent in words.
  [The cards](https://github.com/reply-team/jason-ai/blob/v{{version}}/docs/cards.md) and
  [the strips](https://github.com/reply-team/jason-ai/blob/v{{version}}/embedded/claude-code/README.md).
- **New agent and Refresh in the Agents card's header too.** The card's own header has the strip's two buttons, with
  the same words, sent for you as below.
- **The card tells your agent what you are looking at.** After Open or All agents, your next message tells your agent
  which agent's report or the list the card shows, by the agent's id, with no message and no turn of its own, while the
  card is fresh: within ten minutes of your agent drawing it. To get there the card puts the view's words into your
  message box, and the jason plugin takes them out at once, unsent; a draft of yours they replaced or were put into is
  put back as it was.
- **The Start card's summary names the account plainly.** What your agent is given with the Start card names the
  account each channel sends through, as `(account "work")`, where it said "the account the card names".

**The cards' buttons act on one press**

- **The sentence a press puts in your message box is sent for you.** In Claude Code's desktop app, Review, More,
  Refresh, Go, and Open on a row of Today or Needs you used to put a sentence of fixed words into your message box and
  wait for your Enter. Now the jason plugin sends that sentence for you, as your own message, so one press does it;
  while your agent is working, the sentence waits in your message box and is sent once the agent is idle.
- **Within bounds.** It sends one sentence for each card your agent draws: a second press before the next card leaves
  its sentence in the box for your Enter. Go is sent only after a Start card, and only the Go of the Start card drawn
  last, so a Go sent this way creates or starts that agent with no Enter of yours. Your Stop ends it at once: a
  sentence waiting in the box stays there for you. A sentence you recall from your earlier messages, paste or type is
  not sent, and nor is anything else in the box. More than ten minutes after the last card, a press leaves its sentence
  in the box for you.
- **A press with a draft in the box sends the sentence and gives your draft back.** Wherever Claude Code's desktop app
  puts a press's sentence, after your draft, inside it or in its place, the jason plugin sends the sentence, on the same
  terms as above, and gives your draft back into the box after the send, as it was. Your draft goes back only into an
  empty box, so a key you type in the moment between the send and its return costs the draft. A sentence without a
  stamp is not sent, and neither is a draft with two stamped sentences in it, nor one you changed after the press: those
  stay in the box for you. Where the send does not go, the box is given back as the press left it, without the stamp:
  your draft with the sentence where it stood, or the sentence alone where it took your draft's place.
- **A press carries a stamp.** The card puts its sentence into your message box with a short mark after it, a space, a
  tilde and eight letters and digits, as in "Show the Today card again. ~mxa8rb40": the moment of your press. You may
  see it for a moment before the sentence is sent. The plugin sends only a sentence whose stamp it has never seen
  before, made within a minute of the computer's clock, and sends it without the stamp, so the messages it sends never
  hold one. It keeps the stamps it has seen for the session and, where Claude Code's store for the plugin answers, for
  later sessions too. A sentence without a stamp is never sent, so one it sent and you recall from your earlier
  messages with the up arrow stays in the box for you. Where the plugin leaves a press in the box, its stamp stays there
  with it. The plugin takes the stamp off a message that is exactly one of the cards' sentences and its stamp, nothing
  before or after them, as it enters; any other message enters as it stands, stamp included: your own Enter on a draft
  of yours with a press in it, and, as seen in Claude Code's desktop app on Windows, on a press alone in the box too,
  where the app adds a note of its own after your words (Known issues, below).
  [The sentence sent for you](https://github.com/reply-team/jason-ai/blob/v{{version}}/docs/cards.md#the-sentence-sent-for-you).
- **The view follows a press, where Claude Code lets it.** After a card's own button whose sentence the jason plugin
  sends for you, as after New agent or Refresh on the strip under the Agents card, the plugin waits for your message to
  be drawn and asks Claude Code to bring it to the top of the conversation. Seen on Windows in Claude Code's desktop
  app: the new card then stands at the top of the view, after Refresh in the Agents card's header, with a draft in the
  box and without, after the Today card's Refresh and after the strip's Refresh, and the card stands at the top after
  Open and All agents inside the Agents card as well. A card drawn for a fresh answer, such as the one Refresh, More,
  Review or Open on a row brings, also tries to scroll itself into view once.

## Upgrading from 0.52.1

- **Updating from 0.52.1.** On macOS and Windows, Jason Desktop's update item takes this version, and so does
  `jason update apply` in a terminal, on Windows only while no Claude Code session is open with Jason's plugin (Known
  issues, below). On Linux, a deb takes it with the system's own updates, and an AppImage by its own update item or
  `jason update apply`. The first start of this version then sets Jason up again, as after any update.
- **An open Claude Code session no longer stops Jason Desktop's installer on Windows.** The installer ends the cards'
  server of each Claude Code session open with Jason's plugin, once each question it asks you about Jason's processes
  has been answered OK. The server holds no work, and the session goes on without Jason's cards until Claude Code
  starts the server again; Claude Code in a terminal does so when you choose Reconnect for Jason's server in `/mcp`,
  and a new session always starts its own. Seen on Windows: Claude Code's desktop app started the server again by
  itself at the next card asked for in the same session. The installer ends no other process of the `jason` Jason
  Desktop carries, and stops a runtime as before. The `jason update apply` of this version no longer refuses for such a
  server either, and leaves it to the installer; the one of 0.52.1 and earlier still does (Known issues, below).
- **This version does not migrate the database.**

## Known issues

- The Agents card tells your agent which view is on screen through your message box: where the jason plugin is not
  running in Claude Code, the view's words, such as "The card shows the list of agents.", stay in the box for you to
  delete or send. More than ten minutes after your agent drew the card, your messages say nothing of the view: name the
  agent you mean. With two Agents cards in the conversation, a view you moved to on the older one may still be told
  until ten minutes after the newer card was drawn.
- While the jason plugin reads your message box, anything that can put text into it, another plugin or a page among
  them, and write a fresh stamp after one of Jason's own sentences, alone in the box or into your draft, can make the
  plugin send that sentence as your message: only those sentences, one for each card your agent drew, and a Go only as
  the Start card drawn last shows it. A sentence with no stamp, or a stamp seen before, is never sent.
- A space, a line break or a short mark between the end of your draft and a press's sentence is taken as Claude Code's
  and is not in the draft put back: such characters you type after your draft in the moment of the press, before the
  plugin reads your message box again, are lost from it.
- Where the clock of the computer your session runs on and the desktop app's differ by more than a minute, as for a
  session on another computer, no press is sent for you: the sentence stays in the box, with its stamp, for your Enter.
  Where the jason plugin is not running, a stamp you send stays in your message. Seen on Windows in Claude Code's
  desktop app: your own Enter on a press left alone in the box sent it with its stamp. The app had added a note of its
  own about the conversation's cards after your words, and a message with anything after the stamp enters as it stands.
  The stamp means nothing to your agent.
- The view following a press is an attempt: Claude Code owns the conversation's scroll, and where the view does not
  follow, the new message and what it brings may stay below the window until you scroll down.
- A press of the agents strip counts as your own request only in a Claude Code whose plugin interface knows such a
  press, from about 2.1.336. Where the desktop app carries an older engine, the turn it starts is the plugin's message,
  sent in your words.
- While your agent is working, or waiting on you, a press of the agents strip sends nothing and says so: press again
  once its turn has ended.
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
- On Windows, the `jason update apply` of 0.52.1 and earlier refuses to begin while a Claude Code session open with
  Jason's plugin runs the cards' server from the `jason` Jason Desktop carries: it says that other processes run that
  `jason`, and stops before any installer runs. So it does not take this version while such a session is open, and an
  agent asked to update Jason from such a session is refused. Update with Jason Desktop's own update item, whose
  installer ends the cards' server, or close those sessions first and run `jason update apply` again.
- On Windows, a card your agent asks for while Jason Desktop's installer runs may not be drawn, or may start the cards'
  server again from the version being replaced, and then the install may stop: once the installer has ended and the
  server runs again (Reconnect, or a new session, as under Upgrading from 0.52.1), ask for the card again, and install
  again by Jason Desktop's update item or its installer, which end the server again, rather than by the
  `jason update apply` of 0.52.1 and earlier (above).
