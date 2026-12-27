# Jason's cards

In Claude Code's desktop app, the agent can answer some questions about Jason with a card in the conversation instead
of a list in text: what waits for you, how one agent is doing, which agents there are, the day at a glance, the start
of a first campaign, and the plugins of the plugin store's catalog.
Under a card a small strip of buttons follows, one for each card. This page says what each card is,
where it is drawn, what the buttons do and what they never do, and the limits that are known.

## 1. The seven cards

Each card is the answer of a read-only tool of Jason's that the agent calls. The numbers and words on it come from the
same reads a CLI verb makes; a card keeps nothing and changes nothing.

- **Today** (`show_today`): what waits for your decision, approvals and questions, and the last 14 days of outreach
  across every agent, by day: contacted, replied and the reply rate, interested, meetings booked and bounced. Up to ten
  waiting items stand as rows, each with Open.
- **Agent report** (`show_agent`, for one campaign): the agent's status, where its people stand now, the last 30 days
  of activity, how its messages are decided, and what waits in it; above it, All agents goes back to the
  Agents card, inside the card's own frame (see the move below).
- **Agents** (`show_agents`): every agent that is not archived. Its title line says how many agents there are and how
  many people wait on you in all; an archived agent is left out of every count. A filter stands for All and for each
  status some agent has (Active, Paused, Draft), each with its count; a status no agent has gets no filter. Switching
  a filter happens inside the card and makes no call. Up to 50 agents stand as rows, ordered by the people waiting on
  you first, then by the most contacted in the last 30 days, then by the latest change. Each row has the agent's name
  with its project under it, its status, People, Waiting (the people waiting on you), and Contacted and Replied over
  the last 30 days, a window the card names under the table, and Open. The counts are over every agent, not only the
  rows; where a filter counts more agents than the card lists, it says how many it shows of how many ("50 of 120"),
  and More for a status, on the agents strip under the card, asks for the Agents card of that status. Up to 1000 agents
  are read; beyond them the card says "1000+". The card's summary holds each listed agent's id and
  name, its people and how many wait, ten agents at most, and which agent has the most people, or how many share the number and, up to ten of them,
  which. New agent and Refresh stand on the agents strip under it (section 3).
- **Needs you** (`show_needs`): the approvals and questions waiting for you, in every agent or in one. One item is
  opened whole: a letter with its sender, recipient, channel, the thread it follows, its subject, its body and the
  reviewers' doubts, or a question with its options. Every other item is a row; Open on a row asks the agent to open
  that one. A row's title is the question's sentence, cut to 160 characters with three dots where it was cut, and the
  opened question carries it whole. An item the card cannot draw whole, an operation that is not a letter or a format
  it has no drawing for, is shown as what it is and decided in Jason Desktop or in words. Where the host shows less
  height than a long letter needs, the card scrolls, a line above the letter says so where the host names its height,
  the letter ends with "End of the letter.", and Expand shows it whole.
- **Start** (`show_start`): the agent's proposal for a first campaign (who, what is offered, who it is written as, the
  channels), which provider each channel's sends go through, the accounts Jason can send from on each channel, what is
  on record, and that every message waits for your yes; Go stands on the connect strip under it (section 3). For each channel the card names the account its sends
  go out as, the profile the route names, under the plugin's own name ("This agent’s email goes through Reply account
  “work”."); a route to Reply that names no profile follows whichever profile the Reply CLI is set to, which the card
  does not read, and it says "whichever Reply account is current". A route that names a plugin which cannot be used now
  is said as that, never as no provider connected: "Reply cannot be used now" where something on this machine holds the
  plugin back, such as a program it needs that is missing or too old, and "The route to Reply cannot send now" where the
  route is the cause, such as a plugin that does not send messages or a binding it refuses. The agent is told all of
  this too, with where to look for the fix, and the summary it reads holds the profile's name: for each
  channel the plugin's id is followed by the account, as in (account "work"). A profile's name is text anyone who can
  write a route can write, so it stands in the summary as a quoted name, with a quote of its own made a plain one and
  a line or paragraph break of any kind a space.
- **Plugins** (`show_plugins`): every entry of the plugin store's catalog, the same file `jason plugin search` reads, and
  what is placed here, the plugins the runtime has loaded as `jason plugin list` lists them. Its title line counts the
  entries by state and those placed here. Each entry stands as a row of one line, ready ones first, then Coming soon,
  then any in a state this Jason does not know: its name with Official where it is Jason's own and Placed here where it
  is, its state (Ready, Coming soon or Not installable), its kind, which never breaks inside a word, and its tags. So the
  title line and every ready row end above the fade over a folded card (below); the description is the row's tooltip and the entry's own
  card says it. A row carries no version, digest, stars or command, and has no button. Under the rows, a line says that
  Coming soon is planned by the Reply team and not installable yet, and the plugins placed here that the catalog does not
  list.
- **Plugin** (`show_plugin`, for one entry by its id): the card the agent shows when it offers a plugin, in short lines
  so that a usual entry stands whole above the fold (below). The entry's
  name, its description, its state, Official where it is Jason's own, its kind, tags, author and category, whether it is
  placed here, with the version placed, and for a ready entry its version, its digest whole, and its licence, an outside
  author's stars, and, where it is ready and one of Jason's own and not placed here, the one command that installs it, as text:
  `jason plugin install <id>`, which places it where this release publishes it. A plugin placed here is not offered for
  install: the card says it is placed, with the version placed, and names `jason plugin update <id>` only where the
  catalog lists a newer version than the one placed (the answer's `update_command`, null otherwise). A Coming soon entry shows no command, version, digest or stars, whatever the file
  says. On a ready plugin of Jason's own that the card knows is not placed here, the card shows Install by the plugin
  strip right under it, which its summary has your agent call (section 3): the card itself has no Install button, since
  a press inside a card reaches Claude Code's desktop app as an app's message, which your agent rightly does not take as
  your yes. One press of the strip's Install sends the sentence "Install the plugin <id>." as your own message, with
  the id of the card's plugin, `Install the plugin telegram.` say: the id is the one word of the catalog it carries, read
  from the card's summary as Jason's server writes it, and a summary whose id is not of an id's shape draws no Install.
  That message is your yes to that plugin, and your agent installs it with no question, whatever other Plugin cards
  showed. Your agent asks which plugin you mean, and installs nothing before your answer, only where your own words name
  no plugin while Plugin cards showed Install for more than one. A press under the strip of an older Plugin card, after a later one was drawn, sends nothing: the
  strip says "This is no longer the last Plugin card. Ask the agent to show this plugin's card again, or tell it in
  words which plugin to install." All plugins, on the strip under the card, asks for the Plugins card. An id the catalog does not list is said as
  that.

Claude Code's desktop app folds every card of a server that is not its own once the card is taller than 280 pixels: it
shows the first 280 under a Show more button, and remembers a press of Show more for that call, so the card stays open
when you come back to it. Over the bottom of a folded card it lays a fade, about 80 pixels high as seen in the app (no
code of the app that can be read says it), which dims what stands there. The catalog's two cards are laid out for both:
on a chat column the width of a 15-inch laptop's, or one as narrow as 600 pixels, the card of one usual entry stands
whole under the fold, though a long description may still fold it on the narrower column; and the Plugins card shows
its title line and its five ready rows above the fade, ending about 192 pixels from the card's top, the Coming soon
rows below.

The two cards of the catalog read it by the same code as `jason plugin search`, from the one address the CLI was built
with, `https://plugins.jasonharness.ai/catalog.json`, never another: one `GET` with no query and no body, so nothing you
or the agent said is sent. Every word of the catalog is shown as the CLI shows it, a control character, a direction
override or a line separator as U+FFFD, a mark that can be seen, and cut to a bound. Offline, or where the store
answers something that is not a catalog this Jason reads, the card says so plainly in the CLI's own sentence, and the Plugins card still lists what is placed here, saying no more of it than that
it is placed, since which of it the catalog holds was not read. With no runtime running the
catalog is still shown, and only what is placed here is left unknown, which the card says.

Each card has Expand where the host can show it larger, which moves it into the pane beside the chat with more room.
The buttons of a card never act, and few are left inside one. In Claude Code's desktop app a press inside a card reaches
the conversation as an app's message, behind the app's own question, and your agent rightly does not take an app's words
as yours. So every button that asks your agent for something stands on a strip right under the card, where one press
sends its sentence as your own message (section 3): Refresh, Review, Needs you, More for a status, Go, New agent, All plugins and Install. What
stays inside a card is Expand, the Agents card's filters, the moves between its list and one agent, as the next part
says, and Open on a row of the Today or Needs you card or of an Agent report in the pane. That Open puts a sentence of
fixed words and the item's id into your message box, never a name or any text of a letter; shortly after a card was
drawn, Claude Code's plugin sends it as your message ("The sentence sent for you", below), unless the app asks you about
it first, as Claude for Windows 19.39161.1 does.

### The move between the list and one agent

Open on a row of the Agents card shows that agent's report, and All agents above the Agent report shows the list again.
Both happen inside the card's own frame: they send nothing and are not an act. The buttons under the card do not follow
the move: Review and Refresh under an Agent report stay those of the agent the card was drawn for, as their line says.

So that the model's context stays small, the answer of `show_agents` carries each listed agent's report beside the list
in a part the model is not given; the model is given the counts, and it can still ask for any one agent's report with
`show_agent`. The page draws a report from that part. A report opened from the list says that it is as of the list's
read, with the moment. Where the host lets the card ask Jason's server for its tools, Open asks for a fresh report
instead, and that report says nothing of being as of the list. The page tells the host which view is on screen, by the
agent's id and never by a name, and tells it when you go back to the list. Where a host does not hand that part to the
card, a row has no Open, and an Agent report has All agents only where the list came with it or the host lets the card
ask for the server's tools.

Claude Code's desktop app does not hand the model what the page tells it, so in that app Jason's plugin carries the view
instead: after Open or All agents, your next message tells your agent which view the card shows, by the agent's id or as
the list, with no message and no turn of its own, while the card is fresh: within ten minutes of the agent's last call
of the Agents card or an Agent report. Past them your next message tells nothing of the view, and you name the agent you
mean. To get there, the page puts the view's words, such as "The card shows the list of agents.", into your message box,
and the plugin takes them out again at once, unsent; where those words replaced a draft of yours, or were put after it
or inside it, the draft is put back as it was. The plugin does so for ten minutes after the agent last drew a card,
after your Stop too, and the page says the view only within ten minutes of the moment the card it moves in was read, so
a card shown again later, in a conversation you come back to, says nothing into the box. Where Jason's plugin is not
running, or the card's call did not arm it, the view's words stay in the box for you to delete or send.

### The sentence sent for you

A card's page cannot send a message: Open on a row of what waits can only put a sentence into your message box. Claude
Code's plugin jason sends it for you. The page puts the sentence there with a short mark after it, the press's stamp: a space, a
tilde and eight small letters and digits that say the moment of your press, as in "Show the approval apr_… in the Needs
you card. ~mxa8rb40". You may see it in the box for a moment. For ten minutes after the agent last drew a card in the session,
the plugin reads the message box three times a second. Where two reads in a row find exactly one of the cards'
sentences and its stamp, with nothing before or after them, the stamp is one the plugin never saw before and its moment
stood within a minute of the computer's clock when the plugin first read it, and you did not put it there, the plugin
empties the box and sends the sentence, without the stamp, as your own message, as if you had pressed Enter. With a
draft of yours in the box a press is sent the same way, and your draft given back: below.

A sentence without a stamp is never sent, however it came into the box: typed, pasted, or recalled from your earlier
messages with the up arrow, which hold the sentences sent for you without their stamps. Nor is a stamp sent twice: the
plugin keeps the newest two hundred stamps of presses it has seen for the session, and, where Claude Code's store for
the plugin answers, for later sessions too: only a stamp that stood right after one of the cards' sentences, never any
text, nor a mark of that shape standing anywhere else in what you wrote, so a press recalled from history is not sent
again, but for the two cases the known limits name. That store is best effort: where it fails or does not answer, the
plugin goes on with the stamps the session saw and the minute, and one line of Claude Code's debug log says so. Where
the plugin does not take a stamped sentence, the sentence stays in the box with its stamp. The plugin takes the stamp
off a message that is exactly one of the cards' sentences and its stamp, with nothing before or after them, as it
enters, so your message and your agent read the sentence alone; any other message enters as it stands, stamp included,
as a press in a draft of yours does when you press Enter, and the plugin does not send that press again from a recall,
but for the same two cases. Seen on Windows in Claude Code's desktop app: your Enter on a press left alone in the box
sent it with its stamp all the same. The app had added a note of its own about the conversation's cards after your
words (a `<widget_context_hint>` block), and a message with anything after the stamp enters as it stands.

It sends one sentence for each card the agent draws. A second press before the agent draws a card again leaves its
sentence in the box for your Enter, and so does a sentence that comes back into the box after one was sent. The sentences
of the strips, a Go and an Install among them, are never sent from the box: each is sent by a press under its card
(section 3).
Your Stop ends it at once: nothing more is sent until the agent draws
a card again, a sentence waiting in the box stays there for you, and one the plugin had taken out of the box but not yet
sent goes back into it.

A press with a draft of yours in the box sends its sentence and gives your draft back, wherever Claude Code's desktop
app puts the press's sentence: after your draft, inside it, or in its place. Where two reads in a row find your draft
exactly as the plugin read it last with one stamped sentence put into it, and nothing else changed, the press is held to
everything above that holds a press alone in the box; then the plugin sends the sentence, without its stamp, and puts
your draft back into the box after the send, letter for letter as it read it last, with your cursor where the press
stood. Your draft goes back only into an empty box, so a key you type in the moment between the send and its return
costs the draft; where the box cannot take it at once, as while a dialog is open, the plugin puts it back at a later
read while the box stays empty and no message of yours has entered since. Between the end of your draft and the
sentence, a space, a line break or a short mark of up to four characters with no letter or digit may stand, as Claude
Code may put there; it is not put back. Inside your draft nothing may stand between them. Where the sentence took the
place of your draft, the same: the sentence is sent and the draft put back. A sentence without a stamp is not sent,
after a draft or inside one, and neither is a draft with two stamped sentences in it, nor one you changed by so much as
a letter after the plugin read it: those stay in the box as they stand, for you. Anything else in the box is left alone:
a draft of yours, and a sentence you typed, pasted or changed by hand. A sentence you recall from your earlier messages
is not sent either, as above; you press Enter to send it. Where the box cannot be emptied, as while a dialog is open,
the sentence stays there for your Enter; where the send fails, the box is given back as the press left it, without the
stamp, on the same terms as your draft: your draft with the sentence where it stood, or the sentence alone where it took
your draft's place. While the agent is working, or waiting on you, the sentence waits in the box, unsent, with your
draft around it, and the plugin sends it once the agent is idle; until then it is yours to delete or change, and a
change you make to it or to your draft around it, or your Stop, leaves it there. More than ten minutes after the last
card, a press puts its sentence into the box and leaves it there for you to send or not.

## 2. Where they are drawn

The cards are drawn in Claude Code's desktop app, the Code tab of the Claude desktop app, by Claude Code's plugin
jason, which Jason places and registers when it deploys its skills
([operating-the-installation](../skills/runtime/operating-the-installation/SKILL.md) says how it is placed, kept and
taken off). Claude Code in a terminal draws no card: the same tools answer there in a sentence, and the agent goes on in
text. The reports a card moves between, the Agents card's rows and the list an Agent report goes back to, are carried
only to a host that draws the page, one that says so when it starts the server. Another agent host has no cards, and
Jason's skills teach the same work in text there.

They are not offered in Jason Desktop's own chat, which has cards of its own, nor inside a run Jason launched: the
server lists no tool where `JASON_CHAT_TURN`, `JASON_ATTEMPT_ID` or `JASON_CONFINED` is in its environment. With no
runtime running, a tool says so and names `jason runtime start`; it starts nothing. The two cards of the catalog are
the exception: they are drawn from the catalog all the same, and say that what is placed here was not read.

## 3. The five strips

One card has one strip, right under it. Claude Code's desktop app folds tool calls your agent makes in a run into one line,
"Used jason 2 times", say, and a strip folded into it shows no button until you open the line. So where a strip of its own
belongs to a card, under Start, Needs you, Agents and a plugin you can install, that one strip draws all the card's
buttons, those of the **card** strip below among them, and your agent is told to call it alone, never beside another
tool call, to do what else you asked for first, and to end with the card, its strip and a line to you. The two groups
in one strip stand apart: where the accounts cannot be read, or are not read within five seconds where Go is drawn, Go
and Refresh still stand. A press in one group may move the row, so for a second after it no button of the other acts.
While a sign-in runs, which may take minutes, Go stays live: a press of it is your yes then too.

- **decide**, right under the Needs you card, called with the opened item's id and its mark, as the card's summary
  gives them: for the item the card opened whole, a letter, a reply or a question, one
  line that names it and its buttons, Approve and Reject, or one button per option of the question. A press records
  your decision at once, under your name, with no model in between, through the same commands a terminal would run
  (`jason approval approve`, `jason approval reject`, `jason decision answer`). Reject asks a second time first, since a
  rejection ends the work and cannot be taken back. At the question the row is Approve, Cancel, Reject, and only the
  Reject at its end confirms (Approve there, as Cancel, only takes the question away). For a second after any press of
  the strip, and after a block of it settles, no button of it acts. The buttons are drawn in the desktop app only:
  elsewhere the strip says in a line that nothing is decided under the card, and you decide in Jason Desktop or by
  telling the agent.
- **connect**, right under the Start card: Refresh, and Go where the card strip's rule below gives it, and under them one Reply account, by its name, whether it is signed in and its
  connections waiting to be finished ("Reply account “work”: signed in as …"), read from the Reply CLI on the computer
  the session runs on, with Sign in with Reply, Add Gmail, Add Outlook, Add LinkedIn (its name first) and Check again.
  Under the card of an agent it is the account that agent sends through, so signing in and adding an account act on it;
  where its email and LinkedIn go through two accounts, it is email's, and a line names LinkedIn's. With no agent yet, or one
  that sends through no Reply account, it is the account Jason Desktop's Reply card outside Accounts shows: the one Jason's default sends through, or the
  profile `default` where Jason has no global default to `reply`. Every read and press names it, whatever profile the
  Reply CLI is set to; where which account it is could not be read, or its sign-in could not be read, the strip says so
  and offers only Check again. Its buttons are drawn in the desktop app, and only for a person at the computer the session runs on,
  since a press opens that computer's browser: never where the session is hosted or reached over SSH. Elsewhere a line
  says to sign in to Reply and connect a mailbox or a LinkedIn account on Jason Desktop's Accounts page. A link a press
  makes is handed to the system's own opener and never shown or kept.
- **agents**, right under the Agents card: one line and two buttons, New agent and Refresh, and More for a status the card
  lists only part of. A press sends one fixed
  sentence as your own message, as if you had typed it, and starts a turn of the agent; it writes nothing in Jason and
  runs no program. New agent asks for a new agent to be set up with you ("I want a new agent: a new campaign set up with
  me. Tell me where to begin."); Refresh asks for the Agents card again ("Show the Agents card again."). Neither
  sentence carries an id or a name. A press of this strip speaks as you: in a Claude Code that knows such a press (its plugin interface declares it from about
  2.1.336) the turn it starts counts as your own request, as the one a press of the plugin strip's Install starts does, and as no press of the decide and connect strips does. The desktop app
  carried an older engine (2.1.330) when this was written, where the turn is the plugin's message sent in your words. For a second after any press of the strip no button of it acts, and while the agent
  is working, or is waiting on you, a press sends nothing and the strip says "The agent is still working: press again once
  its turn has ended." The buttons are drawn in the desktop app only: elsewhere a line
  says to ask the agent in words for a new agent or for the Agents card again.
- **plugin**, right under the card of one plugin, where that card shows a ready plugin of Jason's own known not to be
  placed here, the one rule the card itself read before Install left it: one line and Install, and under it All plugins. The card's
  summary has your agent call the strip there. A press sends one sentence as your own message, as the agents strip's
  do and on the same rules: "Install the plugin <id>.", with the id of the card's plugin and no other word of the
  catalog. The id is read only from the card's summary, where it is, whole, the one Jason's server writes for a card
  that offers Install, and only where it is of an id's shape (a lowercase letter, then lowercase letters, digits and hyphens, 2 to 64 characters in all); any
  other draws no Install. It installs nothing itself: your agent installs that plugin on that turn, with no question, as
  the Plugin card above says (section 1). The strip sends it only from under the last Plugin card drawn: a press under the strip of an older card, after a later Plugin card was drawn, sends nothing and the strip says "This is no
  longer the last Plugin card. Ask the agent to show this plugin's card again, or tell it in words which plugin to
  install." An older strip is silent, and the way back to its plugin is its card shown again or your words. A Plugin
  card whose call failed or was refused counts as a later card, and offers no Install. Where the last Plugin card drawn offers no Install, or none was
  drawn, the strip says so in a line and draws no Install. The button is drawn in the desktop app only: elsewhere a line says to tell the agent in words
  whether to install the plugin.

- **card**, right under every card no other strip belongs to, and inside the strip of one that has its own: the buttons of that card which ask your agent for something, and one line that says
  what a press of each does. Under Today, Needs you, which shows the Needs you card, and Refresh. Under an Agent report,
  Review where something waits in that agent, and Refresh. Under Needs you, Refresh; where more waits than the card
  lists, the line says to ask your agent for the rest in words. Under Start, Refresh, and Go where the card proposes an agent, or shows a draft that can be started. Under
  Agents, More for each status the card lists only part of. Under Plugins, Refresh; under one plugin, All plugins. A press sends
  one closed sentence as your own message, on the agents strip's rules: fixed words, with the agent's id or one of the
  words draft, active and paused where the sentence takes one, and never a name. There is no button for each row: a
  waiting item is opened by its row's Open, or by asking for it in words.
  **Go is your yes**, and its line names the agent it starts by its id: one press sends "Go: create this agent as proposed." or "Go: start the agent cmp_….", and your
  agent creates or starts that agent on it. It is sent once for each Start card, and only from under the last one drawn:
  pressed again, the strip says "Go was already sent for this card. Ask the agent to show the Start card again to send
  another.", and under an older card "This is no longer the last Start card, so Go was not sent. Ask the agent to show
  the Start card again." The buttons are drawn in the desktop app only: elsewhere a line says to tell the agent in
  words.

## 4. A card is not an act

Nothing on a card approves, rejects, answers, starts, connects or installs anything, and the agent is taught never to
say that one did. The command the Plugin card shows is text: a plugin is installed by the agent running it on your yes,
which you give in words, or by one press of Install on the plugin strip under the card. You decide with the strip's buttons, or in your own words to the agent, which records your word as
[approvals-and-questions](../skills/runtime/approvals-and-questions/SKILL.md) says. The agent never presses for you, and
a decision a press recorded is not recorded a second time. A press of the agents strip or the card strip is not an act
either: it starts a turn as if you had typed its sentence, writes nothing in Jason and runs no program. Nor is a card's
sentence the plugin sends for you. But each is your message: the agent answers it as your words, and Go's sentence is
your go.

## 5. Known limits

- Another plugin installed in the same Claude Code can hook this one's presses, its state and the programs it runs.
- Whoever can write the plugin's `installation.json`, in its folder under the data directory, chooses the program a
  press starts.
- The name a decision is recorded under is the session's account name, as the environment gives it.
- The strip cannot know that the host really drew the card, only that Jason's server served it.
- An Agent report opened from the Agents card counts what waits in that agent from one read of up to 1000 waiting
  items over every agent. Past them it says "or more" for every agent, and never that nothing waits; the agent's own
  report, asked for by name, reads that agent's items alone.
- An agent with a shell can still decide by the CLI, as it always could; the skills tell it not to.
- The catalog is the plugin store's file, read afresh each time a card of it is drawn; what an entry says is the
  store's word, not a check this machine made. The Plugins card lists up to 100 entries and says how many more there
  are; `jason plugin search` lists them all.
- Claude Code holds one registration of the plugin for an account, so with two installations on one account the last
  deployment owns the cards.
- "Desktop app only" is not "this computer only": the strip reads what it can of the session (whether it is hosted, an
  SSH session's marks, the platform), and a session reached any other way, a remote desktop or a tunnel the environment
  does not mark, is beyond what it can know. A link then opens in the browser of the computer the session runs on.
- A session watched from another device through Remote Control shows the tools' rows and the agent's words, and neither
  the cards nor the buttons: both are drawn only by the desktop app on the computer the session itself runs on.
- In Claude Code's auto mode the plugin answers the classifier's question for its own five strip calls, since they only
  read and draw; in a mode that asks you, Claude Code asks about them as about any tool.
- While the plugin reads the message box, anything that can put text into it, another plugin or a page among them, and
  write a fresh stamp after one of Jason's own sentences, alone in the box or into your draft, can make the plugin send
  that sentence as your message: only the two that open a waiting item, never other text, one for each card the agent
  drew, and never a strip's, a Go or an Install among them. A sentence without a stamp, or with a stamp the plugin saw before, is
  never sent: so a recall from history is not. A press that puts the very text the box already holds is not seen, and
  that sentence waits for your Enter.
- The stamp is plain text: you may see it in the box for a moment before the sentence is sent, and it stays there with
  the sentence where the plugin does not take it, until you send or delete it. Where Jason's plugin is not running in
  Claude Code, or you press Enter yourself on a press with a draft of yours or anything else in the box, a stamp you
  send goes with your message as you see it; it means nothing to your agent. Seen on Windows in Claude Code's desktop
  app, it went with a press alone in the box too: the app had added a note of its own after your words.
- A space, a line break or a short mark of up to four characters with no letter or digit, between the end of your
  draft and a press's sentence, is taken as Claude Code's and is not in the draft put back: such characters you type
  after your draft in the moment of the press, before the plugin reads the box again, are lost from it.
- Where the clock of the computer the session runs on and the clock of the desktop app's page differ by more than a
  minute, as for a session on another computer, no press is sent for you: the sentence stays in the box with its stamp
  for your Enter.
- Only where the desktop app's history keeps a message you sent with its stamp as you typed it can a recall of it be
  sent, and then only in two cases the stamps kept for later sessions, being best effort, may not cover: into another
  session already armed and idle within the minute of the press, or by a session whose clock runs more than a minute
  behind the page's.
- The plugin's changes to the message box, emptying it, putting a sentence or a draft back and taking the view's words
  out, each replace what the box held when the plugin read it a moment before: a key you type in that moment is lost.
- The view the Agents card moved to reaches your agent through the message box, and only while the card is fresh,
  within ten minutes of the agent's call. Where Jason's plugin is not running in Claude Code, or the card's call did
  not arm it (a Stop came while the card was drawn, or the session was cleared or resumed since), the view's words stay
  in the box for you to delete or send. While the plugin reads the box, anything that can put those words there sets
  the view your next message tells, in fixed words and an id, though not necessarily the view on screen.
- Claude Code owns the conversation's scroll, so the view following a press is an attempt. After a press whose
  sentence the plugin sent, of a card's own button or of a strip, the plugin waits for your new message to be
  drawn, up to five seconds after a card's button and two after a strip's, and asks Claude Code to bring it to the
  top of the view. Seen on Windows in Claude Code's desktop app in December 2026's first week, when these buttons still
  stood in the cards: the new card then stood
  at the top of the view, after Refresh in the Agents card's header, with a draft in the box and without, after the
  Today card's Refresh and after the strip's Refresh, and the card stood at the top after Open and All agents inside the
  Agents card as well. Claude Code answered the plugin's ask after the header's Refresh, each time its answer was read,
  that it would not move the view, so what brings the card there is not known. On Claude for Windows 19.39161.1
  (Claude Code 2.1.352), the card the strip's Refresh brings stands at the bottom of the view, above the message box,
  and the plugin cannot move a conversation row there: the app refuses it. A card drawn for a fresh answer, one whose
  facts were read less than thirty seconds before, tries to scroll itself into view once: the card a Refresh, Needs you,
  Review or Open on a row brings. A card handed again later, as when a conversation is reopened, and a move inside a
  card never move the view. Where the view does not follow, the new message and what it brings may be below the window
  until you scroll down.

The cards' server has three limits of its own. It reads each request line whole, whatever its length, and each answer
of the runtime whole too, since both writers are on this machine and trusted. It answers one request at a time. So a
ping or a cancel sent during a call waits for that call, and a runtime that does not answer can hold it for as long as
its reads are allowed to take.

On Windows, Jason Desktop's installer ends the cards' server of every Claude Code session open with Jason's plugin, at
an update as at any install. The server holds no work, and the session goes on without Jason's cards until Claude Code
starts the server again; Claude Code in a terminal does so when you choose Reconnect for Jason's server in `/mcp`, and a
new session always starts its own. Seen on Windows: Claude Code's desktop app started the server again by itself at the
next card asked for in the same session. The installer ends the server once each question it asks you about Jason's
processes has been answered OK, and ends no other process of the `jason` Jason Desktop carries: a runtime is stopped as
before. A card your agent asks for while the installer runs may not be drawn, or may start the server again from the
version being replaced, and then the install may stop: once the installer has ended and the server runs again
(Reconnect, or a new session, as above), ask for the card again, and run the install again by Jason Desktop's update
item or its installer, or by the `jason update apply` of 0.52.2 or later, which leaves the server to the installer; the
one of 0.52.1 and earlier refuses while the server runs.
