# Claude Code's plugin jason

The plugin that brings Jason's cards into a Claude Code conversation. The cards themselves are pages that Jason's
MCP server (`jason mcp-server`) serves; this folder's hooks module draws only the small native strips under them where
the act is the person's own: the decide strip (Approve, Reject, a question's options), the connect strip, the
agents strip (New agent, Refresh), the plugin strip (Install) and the card strip (a card's own buttons that send a
sentence: Refresh, Needs you, Review, Go, More for a status, All plugins). It also sends the sentence of a row's Open from the message box: the
composer bridge.

Jason places and registers the plugin itself; nothing here is installed by hand.

## Layout

- `.claude-plugin/plugin.json`: the manifest. Its `version` follows Jason's.
- `hooks/register.ts`: the one hooks module; each strip keeps its hooks in a file of its own. It makes the one watch
  of the transcript's rows that the agents, plugin and card strips and the composer bridge share.
- `hooks/decide.tsx`: the decide strip, its tool and its drawing. `hooks/decide-core.ts`: the press rules, a plain
  core with no engine in it. `hooks/decide-mark.ts`: the mark. `hooks/installation.ts`: which Jason the strip runs.
- `hooks/connect.tsx`: the connect strip, its tool and its drawing. `hooks/connect-core.ts`: how it reads the
  provider's program and carries out a press, a plain core with no engine in it. `hooks/connect-launch.ts`: how the
  program is found and started, and how a link reaches the system's opener.
- `hooks/agents.tsx`: the agents strip, its tool and its drawing, and the one hook on the transcript's user rows
  (`watchRows`). `hooks/agents-core.ts`: its two sentences, its press rules, which transcript row is the message the
  plugin sent, after a press of the strip or a send of the composer bridge (`rowWatch`), and how a move of the view to
  it ends (`followSent`), a plain core with no engine in it.
- `hooks/plugin.tsx`: the plugin strip, its tool, its drawing and its read of the Plugin card's answer.
  `hooks/plugin-core.ts`: its sentence, its words and the one rule of where it draws Install (`installOf`), a plain core
  with no engine in it and no import; when a press may send is the agents strip's rule, shared.
- `hooks/card.tsx`: the card strip, its tool, its drawing and its read of each card's call. `hooks/card-core.ts`: which
  buttons stand under which card, the sentence each sends and the line over them, a plain core with no engine in it;
  when a press may send is the agents strip's rule, shared.
- `hooks/card-order.ts`: the number each card's call takes before its answer, for the plugin strip and the card strip.
- `hooks/bridge.ts`: the composer bridge, its hooks and its timer. `hooks/bridge-core.ts`: when a read of the message
  box sends or takes a whisper out, and what the person's next prompt is told, a plain core with no engine in it.
  `hooks/sentences.ts`: the cards' closed sentences and the whispers, one table, which imports nothing, so the UI's
  tests hold every press and every move of a card's page to it.
- `types/index.d.ts`: the plugin's values in `$.state`.
- `installation.json`: written at placement by the installation that placed the plugin (below); not in the repository.

Tests: `claude plugin test embedded/claude-code` (every child process stands in; nothing reaches a real Jason, a real
Reply or a real Claude Code), and `claude plugin validate embedded/claude-code`. CI runs the tests in the UI's job on
every run of the Linux set and of every check, under the Claude Code version `.github/workflows/ci.yml` pins, its
linux-x64 binary downloaded from the vendor's release host and checked against that version's manifest, with no install
script run, and a failing test fails the run; it does not run the validation.

## The decide strip

The model calls `mcp__jason__decide` right after the Needs you card, with the items the card showed and the mark the
card gave each one: `{"items": [{"id": "apr_…", "mark": "…"}, {"id": "dec_…", "mark": "…"}]}`. The tool reads each
item once (`jason approval get`, `jason decision get`), fixes one block per item, and answers the model one sentence
saying where the person's buttons are, or that none are drawn. It decides nothing.

Under the call's row each block has one line naming the item: what it is, to whom (the preview's contact, frozen when
the work was parked, as the card names them, never the contact's name as it reads now) and the subject; or a
question's sentence. Then its buttons, drawn only where all of these hold:

- the surface is Claude Code's desktop app (`desktop`), the one surface that draws the card's page. The terminal draws
  none, so a button there would stand under a letter nobody was shown; there, as on every other surface, the strip
  says to decide in words, and the text road of the skills stays whole;
- the item is a letter (an approval of `message.send` or `conversation.reply`) or a question. The card shows nothing
  else whole, so every other approval (a search, a sequence's start, an invitation) says "This one is decided in Jason
  Desktop or in words.", whatever mark the model passed;
- the item waits and its text still has the mark the card gave it;
- what the model passed has the shape of an approval's or a question's id (the prefix and a ULID of 26 uppercase
  Crockford characters). Anything else is named by a fixed sentence, never by the words passed.

A press runs in the button's handler, as the person, with no model in between:

- Approve and an option are one press. Reject is two, as in Jason Desktop, since a rejection ends the work and nothing
  in the runtime takes it back: the first press runs nothing and turns the block to Desktop's own question ("Reject
  this? It ends the work, and a rejection cannot be taken back."). At the question the row is Approve, Cancel, Reject,
  none with a focus of its own: Approve is the first row's button, and there only takes the question away, as Cancel
  does; Cancel stands where the first Reject stood; only the Reject at its end confirms,
  and it stands further from Cancel than the row's gap, by a margin of three gaps, so a Cancel drawn a little narrower
  than the first Reject never brings the confirmation under that Reject's place. In one block a place never changes its
  meaning to a different decision. Neither of an approval's two rows wraps: a wrapped row would change its block's
  height at a press, and move every row beneath it. A question's options, and the connect and agents strips' rows, wrap
  rather than be cut;
- for a second after any press of the strip, by the engine's clock, whichever block or call it came from, and for a
  second after a block of it settles (decided, gone, changed or held: its command's end, as the connect strip waits
  after an act ended), no button of it acts, the first Reject, Cancel and Approve at the question included: a press
  then does nothing and moves nothing, so a double click is one click wherever the row stands, as on the connect
  strip. A press by a clock read as earlier than that moment, a clock set back, does nothing either, and its own moment
  becomes the strip's, so a press a second later acts, whichever the button;
- it reads the item again (and, for a letter, its work item, as Jason Desktop does before it approves);
- it decides only when the item still waits, still has the card's mark and still holds what the block was read from;
  otherwise it decides nothing and says the item changed;
- one command, one item: `jason approval approve|reject <id> --actor human:<account>` or
  `jason decision answer <id> --answer=<label> --option=<label> --actor human:<account>`;
- one command in flight per item, and a recorded decision is never overwritten; after a refusal the item is read
  again and the block shows who decided it, from the runtime's own fields, or that it still waits. A person is named
  by their account name alone ("Approved by ada"; the command still runs as `human:ada`), and anything else, an id
  that could not stand as a person, or an account named like an actor type or "someone", by the runtime's form
  (`role:manager`, `human:system`). An approval and an answer are drawn in the
  success colour, a rejection in the plain one. A refusal is shown as the runtime said it, with its code and, where it
  names a field, its first detail;
- `<account>` is the system account's name (`USERNAME` on Windows, `USER` elsewhere) under Jason Desktop's rule for a
  usable name; with no usable name there are no buttons. It is a label read from the environment, which other code in
  the session can set;
- a press tells the model nothing.

No deciding button has a hotkey, `autoFocus` or an `action`. When `JASON_CHAT_TURN`, `JASON_ATTEMPT_ID` or
`JASON_CONFINED` is in the environment the module registers no tool, denies a call that reaches any strip, and draws
nothing.

## The connect strip

The model calls `mcp__jason__connect` (no input) right after the Start card. The Start card draws Jason's own facts:
which plugin the campaign's sends are routed to, and the accounts Jason reads for the campaign. What is the provider
program's own lives here alone: whether the Reply CLI is installed, whether the Reply account Jason uses is signed in,
its connections made and not finished yet, and the buttons of Jason Desktop's Reply card. Above them the row draws Go and
Refresh, the card strip's ("One card, one strip", below). The tool reads and answers
the model one sentence; it signs in and connects nothing.

The strip is about one Reply account. Under a Start card drawn for an agent it is the one that agent's sends go through:
the strip runs the installation's own `jason route resolve` for that campaign's `message.send` on each channel and takes
the profile the route's binding names, email's, or LinkedIn's where Reply sends LinkedIn alone; a route to `reply` that
names none follows the profile the Reply CLI is set to. The campaign is the one the card was drawn for, by its id, held to
an id's shape and kept with the call, so Check again and every act stay with it. The name comes from Jason's answer alone,
never from the model or a card's text, and goes to a run as one argument of at most 64 characters; one that begins with a dash would read as an option, so it goes to
no run and is said as a route that could not be read. Where LinkedIn goes
through another Reply account, a line names that one and Add LinkedIn is not drawn. Where a route could not be read, the
strip says "Which Reply account this agent sends through could not be read." and draws Check again alone.

With no agent, or one whose sends go through no Reply account, it is the one Jason Desktop's Reply card outside its Accounts page shows: the profile
Jason's global default route names; for a global default to `reply` whose binding names no profile, the profile the
Reply CLI is set to (`reply profile list --json`), which that route follows; with no global default to `reply`, the
profile `default`. The strip learns it at each read from the installation's own `jason route list`, run as the decide
strip runs its commands (`installation.json`, below). Every `reply` run but `--version` and `profile list` names that
profile with `--profile`, and no team: the reads, the sign-in and each connect. Where it could not be learned (the
runtime did not answer, `jason` could not be started, the answer had another shape, or the profiles could not be read
for a binding that names none), the strip says "Which Reply account is the default could not be read." and draws Check
again alone: it never reads the Reply CLI's current profile in its place. Where the profile learned has a name the
strip cannot show as it is (blank, or holding a control character or a line break), the strip says so, gives that name
to no run, sends the person to Jason Desktop's Accounts page and draws Check again alone; any other name, one beginning
with a hyphen among them, is taken, since `--profile` takes its value whatever it begins with. A press acts as the
account its row names.

Under the call's row: one line of the account's state ("Reply account “work”: signed in as ...", "Reply account
“work”: not signed in.", that its sign-in could not be read, or why the program or the account cannot be used), each
connection waiting to be finished with Desktop's words (never its link; ten drawn and the rest counted, twenty kept,
each name cut to a hundred characters), a line for a channel the Reply account's plan lacks and one for each list that
could not be read, then the buttons:

- "Sign in with Reply" (`reply --profile <account> auth login`, which opens the browser itself) while signed out; "Add
  Gmail", "Add Outlook" and "Add LinkedIn" while signed in, for each channel the Reply account has (Add LinkedIn asks
  the LinkedIn account's name first, held to Desktop's rule, and passes it as one `--name=` argument); "Check again"
  for both;
- drawn on the `desktop` surface alone, as the decide strip's; every other surface says to sign in to Reply and connect
  a mailbox or a LinkedIn account on Jason Desktop's Accounts page;
- drawn only for a person at the computer the session runs on, since a press opens that computer's browser: "desktop"
  names the application that draws, not the machine. At the call and again at every press the strip reads the
  session's facts and draws no button where the session is hosted (`isHosted`), where the environment carries an SSH
  session's marks (`SSH_CONNECTION`, `SSH_CLIENT`, `SSH_TTY`), or where the platform is one the strip cannot open a
  browser on (WSL, or one it does not know). Under its buttons the strip says that a link opens in the browser of the
  computer the session runs on;
- none at all where the program is missing, is older than 0.25.0 (the minimum Jason Desktop holds, and a guard holds the
  two equal), or is a batch file npm did not write; there the line alone says so, and the model is told how the program
  is installed. A program that cannot be run, or does not answer in time, says so and keeps Check again;
- Check again alone where which Reply account Jason uses could not be learned or has a name the strip cannot show,
  where its sign-in could not be read (a sign-in would replace one the strip cannot see), and where the Reply CLI
  does not hold its profile: then the line says to sign it in on Jason Desktop's Accounts page, which also adds it to
  the Reply CLI;
- none where `installation.json` is absent, not its shape, or names no data directory: the strip then runs nothing,
  the same rule as the decide strip's;
- keyed `connect:<act>`, with no hotkey, `autoFocus` or `action`; one act at a time, whichever row it came from, and no
  account button is drawn while one runs (Go and Refresh, below, stay). The busy mark is the moment the act began, read as free past the longest act, so a
  press that never reached its end cannot hold the strip. For a second after an act ended, by the engine's clock, a
  press of any button, Check again's and Add LinkedIn's included, starts nothing and leaves the row as it stands: the
  row drawn again may hold another button under the pointer, and a double click's second click must not press it;
- a press reads again where it came from, inert, `installation.json` and the session's facts, and runs nothing where
  any of them no longer holds.

The program is found as Jason Desktop finds it, with two rules of the strip's own: the `PATH` is walked in the module
on every system (with `PATHEXT` on Windows, both read in either spelling Windows writes them in), and an entry of the
`PATH` that is not an absolute folder (`.`, `node_modules\.bin`, an empty one) is skipped, since a Claude Code session
stands in a project folder whose files must never become the program. On Windows an executable image (`.exe`, `.com`)
starts as it is, and npm's `.cmd` shim is read for what it starts: an executable the package ships, started itself, or
the script it hands to Node, which is then started with Node directly: the `node.exe` beside the shim, else the first `node` on the `PATH`, and only where that is an executable
image too. No batch file is ever started: another batch file as the program, or a `node.cmd` as Node, is refused with a
sentence of its own. Every program is started by argv, never through a shell, and in the plugin's own folder, never the
project the session stands in; the decide strip's commands too.

A connect's link is checked as Desktop's `isOpenableLink` checks it (https, a host name, no user, password or port,
printable ASCII), refused past 2,048 characters, and handed to the system's opener by argv as parsed
(`new URL(link).href`), never as printed. Desktop opens a link with Electron's `shell.openExternal`; the strip has no
such road, so it names the opener: `rundll32.exe` with `url.dll,FileProtocolHandler`, both by their full paths in the
system folder, on Windows; `/usr/bin/open` on macOS; on Linux the `xdg-open` the `PATH` finds (none found, the link is
opened nowhere and the strip says so). The link is never drawn, never kept in the strip's state, never put in a line and
never told the model.

A press tells the model one plain sentence where Desktop's card would have moved on: "Signed in to Reply account
“work”." once a read of that account confirms the sign-in, and after Check again the state as it now reads ("Checked
Reply account “work” again: signed in, and no connection is waiting to be finished."), only where it differs from the
last sentence told. The model is told which Reply account and whether it is signed in, never as whom. An add tells
nothing: it is finished in the browser, and Check again says what became of it. A connect's refusal is shown in
Desktop's own sentence for its code; a failed sign-in shows the program's last line, cut to 300 characters, with its
control characters dropped and anything shaped like a link said as "(a link)". A press's line is drawn only where the
buttons are; it tells the model nothing.

## The agents strip

The model calls `mcp__jason__agents` (no input) right after the Agents card, as it calls the connect strip after the
Start card. The tool reads nothing and runs nothing; it records that the call was made, so its row may draw, and answers
the model one sentence saying where the person's buttons are, or that none are drawn.

Under the call's row: one line ("A press sends its words as your message: New agent starts setting one up, Refresh
draws this list again.") and two buttons, New agent and Refresh, and under them More for a status the card lists only part
of, the card strip's ("One card, one strip", below). The card itself has none of them.

A press sends one fixed sentence as the person's own message, with `$.prompt.submit({ text, asUser: true, consent })`:
read bare, as if the person had typed it, and, since the press is theirs and made in the button's own handler, a turn
that counts as theirs. It does nothing else: no program is started, no file is read or written, and nothing is
written in Jason. So a card is still not an act: the turn the press starts is the agent's, under the skills' rules.

- New agent sends "I want a new agent: a new campaign set up with me. Tell me where to begin.": the words the
  descriptions of `quick-start` ("where to begin", where there is no campaign yet) and `managed-campaign-work` ("a
  campaign set up", otherwise) are chosen by, so the turn takes the set-up that ends at the Start card. A skill test
  holds the sentence to those descriptions.
- Refresh sends "Show the Agents card again.", which the Agents card's own server words answer.

Neither sentence carries an id or a name: the same words for every person, whatever the card or the model passed.
The rules of the other strips hold:

- drawn on the `desktop` surface alone; every other surface says to ask the agent in words for a new agent or for the
  Agents card again. There is no "this computer only" rule: a press opens nothing, it only sends words into the
  session the row stands in;
- keyed `agents:new` and `agents:refresh`, with no hotkey, `autoFocus`, `action` or `role`;
- one press at a time, whichever row it came from, and for a second after any press, by the engine's clock, no button
  of the strip acts: a double click sends one sentence. A press by a clock read as earlier than the strip's moment sends
  nothing, and its moment becomes the strip's, so a press a second later acts. A press under way is read as free past a
  minute, so a send that never returned cannot hold the strip;
- a press reads again where it came from and inert, and sends nothing where either no longer holds;
- a plugin's prompt waits for the session to be idle and then starts a turn of its own, so a press while the session is
  busy (a turn or a background agent runs) or waiting on the person sends nothing and says "The agent is still
  working: press again once its turn has ended."; where the session has said nothing of its state, the prompt still
  only waits for idle, and is sent;
- a send the engine dropped (a Stop stands, a host's limit) says "It was not sent: ask the agent in words.".

The view follows a press, where the host lets it: an attempt, behind one switch, `REVEAL_SENT` in
`hooks/agents-core.ts`. The host owns the transcript's scroll, and a plugin may move a transcript row only while it
answers the person's own input, which the Button's handler is. So once a press has ended (its send, its second and its
words as above), and only where its sentence entered, the same handler waits up to two seconds for the row of the
message it sent and asks `$.ui.scroll({ to: { requestId }, block: 'start' })`. The row is learned from one watch of the
transcript's rows, `rowWatch` in the core, which the composer bridge's sends share (below): `hooks/register.ts` makes
it once and feeds it by the one `ui.render` hook on `UserMessage` (`watchRows` in `hooks/agents.tsx`), which notes
only the id of a row whose origin is this plugin and which says exactly one of the cards' closed sentences, and passes
every row on untouched. A send's row is one that says its sentence and was not drawn before the send began, and a
later send, the strip's or the bridge's, takes the wait over. Nothing of it is waited on before the press has ended;
every way it can fail moves nothing further and writes one fixed line to the debug log, led `jason agents:`: a row
not drawn within two seconds, an engine with no such call, the engine's refusal (`not person-initiated`,
`the window moved meanwhile`, `transcript not scrollable here`, `no surface` or `another reason`, never the engine's
own words), or a throw; a move made says so too. The test kit answers no move of a transcript row, so how one move
ends is `followSent` in the core, with the move passed in. Seen on Windows in Claude Code's desktop app in December
2026's first week: after the strip's Refresh the new card stood at the top of the view, while the engine answered
the move after the header's Refresh with `transcript not scrollable here` (the composer bridge, below), so what put the
card there is not known. On Claude for Windows 19.39161.1 (Claude Code 2.1.352), the card the strip's Refresh brings
stands at the bottom of the view, above the message box, and the plugin cannot move a conversation row there: the app
refuses it.

## The plugin strip

The model calls `mcp__jason__plugin` (no input) right after the card of one plugin (`show_plugin`), where that card's
summary says to: on a ready plugin of Jason's own known not to be placed here, in a host that draws the card's page.
The card itself has no Install button: in Claude Code's desktop app a press inside a card reaches the conversation as
an app's message, behind the app's own consent, and the agent rightly reads an app's words as the app's and not as the
person's yes. A strip's press is the person's own message, in one press.

The tool reads nothing the model passes. The module hears each `show_plugin` call by its full name
(`mcp__plugin_jason_jason__show_plugin`), passes it through untouched, and where it answered keeps whether its answer
offers Install (`installOf` in `hooks/plugin-core.ts`) and the id of the plugin a press may name (`installIdOf`). What a `tool.call` hook is given of an MCP tool's answer is the
engine's record of the call, the transcript's `toolUseResult`, never the MCP result whole: Claude Code keeps its
`structuredContent` aside, out of a hook's reach. In the desktop app, which draws the card's page, that record is the
content blocks, the summary alone. The server writes the summary of a card that offers Install, which tells the model to
call the strip, by the card page's rule, and it carries no word of the catalog but the id. So Install is offered there
only where the record is one text block and that text is, whole and to the character, the summary the server writes where
the card offers Install (`OFFERED_SUMMARY`, held equal to the server's own by a test of the CLI), for the id read at its
start and held to an id's shape; never by a search in the text, so a summary cut short, reordered or with anything beside
it offers none. That id is the only place the id a press sends comes from: facts, a result handed whole or anything
else name no plugin, so a strip in the desktop app draws no Install for them. In a host that draws no page the record is the card's facts as JSON text, read by their fields by that
rule itself (held equal to `offersInstall` in `ui/src/cards/plugins-view.ts` by a test of the UI): a ready plugin of
Jason's own, with its install line, known not to be placed here. Outside the desktop app the strip's answer to the model names what the last card offered, and where the strip holds
the plugin's id the sentence a press would send there, though no button is drawn. It also keeps the call's number, taken as the call
begins and before its answer (`callNumber` in `hooks/card-order.ts`, shared with the card strip), so of cards asked for
at once the last is the one asked for last, whichever answered last. A call that errored counts as well: one that ended
in an error or a refusal drew no card, so it offers no Install, and a strip called after it draws none. The strip's call
fixes what the last Plugin card offered, its plugin's id and its number, and answers the model one sentence saying where the button is, or
why none is drawn.

Under the call's row: one line ("A press sends its words as your message: Install asks the agent to install the plugin
this card shows.") and one button, Install, keyed `plugin:install`, drawn only where the last Plugin card drawn before
the call offered Install and named its plugin; where it offered none, or none was drawn, a line says so and no Install is
drawn. All plugins, the card strip's, stands under either ("One card, one strip", below). A press of Install sends one sentence, "Install the plugin <id>.", with the id fixed at the strip's call and held again to an
id's shape (`installSentenceOf`), with `$.prompt.submit({ text, asUser: true, consent })`, the consent saying only that
the person pressed the strip's Install, and does nothing else: it installs nothing, starts no program, reads and writes no
file, and writes nothing in Jason. The sentence carries the id and no other word of the catalog: no name, description or
publisher. The agent installs that plugin on that turn, under the skills' rules. A press reads the last card's number again before
anything else, and where it is not the one fixed at the strip's call, because a later Plugin card was called, it
sends nothing and the strip's line says "This is no longer the last Plugin card. Ask the agent to show this plugin's card
again, or tell it in words which plugin to install." An older strip is silent, and the way back to its plugin is its card
shown again or the person's words. Where the sentence is sent, the agent takes it as the yes to the plugin it names, with
no question, whatever other Plugin cards showed; it asks which plugin, and installs nothing before the answer, only where
the person's own words name none while Plugin cards showed Install for more than one. The card's summary and the skill
`offering-a-plugin` tell it so.

Every press rule of the agents strip holds, by its own code (`pressAt`, `pressEnded`, `maySendIn` in
`hooks/agents-core.ts`), on a press record of the strip's own: the `desktop` surface alone, elsewhere a line saying to
tell the agent in words; no hotkey, `autoFocus`, `action` or `role`; one press at a time, and for a second after any
press the button does not act, whichever row it stands in; a press reads again where it came from and inert; while the
session is busy or waiting on the person a press sends nothing and says "The agent is still working: press again once
its turn has ended."; a send the engine dropped says "It was not sent: ask the agent in words.". After a press whose
sentence entered, the strip asks for the view to follow it as the agents strip asks: the same `revealSent`, the same
one watch of the transcript's rows, which notes the strip's sentence as it notes the cards' (`isPluginSentence` in
`hooks/sentences.ts`). It is only an ask: where the host refuses the move of a conversation row, as Claude Code's
desktop app does, the view stays where it is and the debug log says so.

The sentence is in the one table of `hooks/sentences.ts` as a strip's own (`kind: 'strip'`): no card's page makes it, a
test of the UI holds that no press does, and the composer bridge never sends it from the box.

## The card strip

**One card, one strip.** Claude Code's desktop app folds a run of two or more tool calls into one line, "Used jason 2
times", and a folded strip hides its buttons. So a card's summary names one strip tool, never two (a guard of the CLI's
tests holds it), and says to call it alone, never in one batch with another tool call, as the turn's last
call. Every card's description says to do the ask's other work first, so that the card, its strip and the
words come last in the turn and no tool call follows the strip; the strips' descriptions say the same, and so does a strip's
answer where its buttons stand, but for another card the person asked for, which comes next with its own strip (`closing` in
`hooks/card-core.ts`); where none stand, or the card is to be shown again, the answer never says that they do. Where another strip
belongs to the card, that strip draws this one's buttons in its own row: connect under Start, decide under a Needs you card
with an item to decide, agents under Agents, plugin under a card that offers Install. Under every other card, a Needs you
card with nothing to decide and a plugin's card with no Install among them, the model calls `mcp__jason__card` (no input).

In another strip's row the buttons are a group (`cardGroupFixed` at that strip's call, `cardGroupDrawn` in its row, both in
`hooks/card.tsx`), drawn by the same code, on the same press record and under the same one Go, and only where the last card
drawn is the one that strip belongs to. The two groups do not hang on each other: the group is kept before the strip reads
anything of its own, so a missing Reply CLI, an installation that cannot be found or a read that fails leaves Go and Refresh
standing, and a group that cannot be read leaves the strip. Where another card was asked for between the strip's card and
its call, the group is not drawn, and the strip's answer says so and to show the card again: no history of cards is kept. A row is drawn once its call ends, so where Go is drawn the
read of the accounts has five seconds in all (`startReadLimitMs` in `hooks/connect-core.ts`): past them the strip says the
accounts were not read, and offers Check again where the account buttons are drawn, which reads them with no such bound, and Go and Refresh stand. At the call
the last four runs, both channels' accounts and connections, are made side by side once the sign-in is read; a press makes
one run at a time. A press in the group does nothing for a second after the other
strip's last press or act, since that may have moved the row, and no button of the other strip acts while a press in the
group is under way or for a second after it (`cardGroupPressed`). While a sign-in or a connect runs, which may take minutes,
Go and Refresh stay live but for that act's first second: they have their own one press at a time. Under Start the group stands above the accounts, so a sign-in,
which redraws what is below it, never moves Go; elsewhere it stands below the strip's own buttons.

A strip is called once for each card, before the next one is asked for, since it draws the last card's buttons: each summary
says so, and every card's description says to show cards one at a time. The buttons the card strip draws are those that stood inside the cards. In Claude Code's desktop
app a press inside a card reaches the conversation as an app's message, behind the app's own consent; a strip's press is
the person's own message, in one press. The cards draw none of them.

The tool reads nothing the model passes. The module hears each of the seven cards' calls by its full name, passes it
through untouched, and where it answered keeps the buttons of that card as the last card's (`actsOf` in
`hooks/card-core.ts`); a call that errored or was refused leaves none. The strip's call fixes them. They are read from
the call's arguments and from the summary, read from the text, from the card's data as JSON or from the result whole
(`summaryOf`). A summary is enough to work from and points at nothing only the data holds: the decide strip's input stands in it whole, the
opened item's id and mark, and what is to be read is named by an id or a command (a guard of the CLI's tests holds it):

- Today: Needs you ("Show the Needs you card.") and Refresh.
- Agent report: Review where its summary counts something waiting, and Refresh, both with the call's `campaign_id`.
- Needs you: Refresh, with a `campaign_id` for that agent. Where its summary counts more than the ten rows a card lists
  beside the item it opened (`leavesSome`), the line adds "More waits than this card lists: ask the agent for the rest in
  words.": the card asked for again would list the same ones. The card's summary tells the
  agent the same, how many wait and which of its rows the person has not seen, by the one number a test of the CLI holds
  equal in the page, the server and this strip. What decides an item is the decide strip's.
- Start: Refresh, and Go. With no `campaign_id`, Go creates the agent proposed, where the call passed any of the plan's
  words; with one, Go starts that agent, only where the summary begins, to the character, as the server's does for a
  draft of that id that can be started (`STARTABLE_SUMMARY`, held to the server's own by a test of the CLI), never by a
  search in the text. Signing in and adding an account are the connect strip's, which the summary of every Start card
  names where the host draws the page, after the card's facts.
- Agents: More for each of `draft`, `active` and `paused` the summary's last sentence names (`MORE_BY_STATUS`, held to
  the server's the same way). New agent and Refresh are the agents strip's.
- Plugins: Refresh. The card of one plugin: All plugins. Install is the plugin strip's.

No button stands for a row: Today carries the one that shows the Needs you card, where the decide strip carries the
opened item.

A press sends one sentence, made again from the act fixed at the call and held to the one table of `hooks/sentences.ts`
(`sentenceOfAct`): an id not of an agent's id's shape, or a status outside the three, sends nothing. It is sent with
`$.prompt.submit({ text, asUser: true, consent })`, the consent saying only which button was pressed, and nothing else is
done: no program is started, no file is read or written, nothing is written in Jason. The line over the buttons says what
a press of each does; Go's says it is the person's yes, and names the agent it starts by its id. Where a sentence carries
the id of a report's agent, the line says "the agent this card was drawn for", since the card may show another by then.

Every card's call takes a number as it begins, before its answer, and an answer never replaces what a later call left: of
cards asked for at once, the strip and the Go are those of the one asked for last, whichever answered last.

One Go for a Start card: every `show_start` call, answered or not, ends the Go before it and allows one, and a press takes it
in one guarded update before it sends. Pressed again, under that card or on another strip of it, it sends nothing and
says "Go was already sent for this card. Ask the agent to show the Start card again to send another."; under a Start card
that is not the last, "This is no longer the last Start card, so Go was not sent. Ask the agent to show the Start card
again." A Go the engine dropped was not sent, and the card keeps it. Another card drawn between changes nothing. Every
other sentence only asks for a card, so an older strip's still sends.

Every press rule of the agents strip holds, by its own code, on a press record of the strip's own: the `desktop` surface
alone, elsewhere a line; no hotkey, `autoFocus`, `action` or `role`; one press at a time and a second's wait after it,
whichever row it stands in; inert and the surface read again; nothing sent while the session is busy or waits on the
person, which spends no Go; a dropped send said; and the view asked to follow the message sent.

## The composer bridge

A card's page has no way to send a message: Open on a row of what waits, the one button a card keeps that sends a
sentence, puts one of two closed sentences into the message box, unsent (`ui/message`), and Claude Code raises no event a
plugin hears for that fill. The bridge sends it: only a sentence that carries the press's stamp, and without it.

- **Armed** on the `desktop` surface alone, and never in one of Jason's own runs (the same `inert` test as the strips),
  when one of the cards' tools runs in the session, heard by its full name: `mcp__plugin_jason_jason__show_today`,
  `show_agent`, `show_agents`, `show_needs`, `show_start`, `show_plugins` and `show_plugin` under the same prefix (the plugin's name, then the server's
  key in the `.mcp.json` a deployment writes; a guard of the C# tests holds both to the registration). The call itself
  passes untouched; one that ended in an error or a hook's refusal arms nothing. Disarmed ten minutes after the last
  such call; a send does not extend them.
- **The press stamp.** The page (`ui/src/cards/press.ts`) puts each sentence it fills for a send into the box with a
  stamp after it: a space, a tilde, and the press's moment by the page's clock in milliseconds since the epoch (UTC),
  written in base 36 with small letters, eight characters, zeros in front (`Show the approval apr_… in the Needs you card. ~mxa8rb40`). It
  is visible on purpose: a host may strip a character nobody can see. `pressOf` in `hooks/sentences.ts` is its one form,
  and the UI test that drives every press reads each stamped press back through it. The bridge sends only a box that
  reads exactly `<sentence><stamp>`, or the person's draft with exactly one such press put into it (below), whose stamp
  it never saw before and whose moment stood within a minute of the engine's clock, before or after, when a read first
  found it (judged once, so a wait for idle does not age it); and it submits the sentence without the stamp, so the
  conversation and its history hold none, and a recall of anything the bridge sent cannot match. A sentence with no
  stamp is never sent, however it came: typed, pasted or recalled. In the desktop app a message recalled with the up
  arrow reaches the box with no event a plugin hears, exactly as a card's fill does, and the stamp is what tells them
  apart. A stamp is seen, and never sent again, wherever it stands in a read of the box the bridge does not send from,
  in a text an event reported, in the box when a card's call arms the bridge and in every prompt that entered, a
  command's line and a prompt marked `isMeta` included (`stampsIn` in `hooks/sentences.ts` finds every space, tilde and
  eight small letters or digits; `pressStampsIn` those of them that stand right after a closed sentence, the stamps of
  presses). The `prompt.submit` hook takes the stamp off a prompt that is exactly a stamped sentence (the person's own
  Enter on one the bridge left in the box; never a command's line or a prompt marked `isMeta`), whatever the bridge's
  state, armed or not, after a Stop or not, so the model and the conversation read the sentence alone; any other
  prompt enters as typed, a press in a draft among them, stamp included, its stamp spent all the same, so a recall of
  it is not sent, but for the two cases the limits below name. Seen in Claude Code's desktop app on Windows: the
  person's Enter on a press the bridge had left alone in the box entered with its stamp; the session's record shows the
  app's own `<widget_context_hint>` block after their words in that prompt, as in every prompt they typed in that
  conversation, so the prompt was not exactly a stamped sentence; taking the stamp off where only such a block follows
  it is not built. A stamped sentence the bridge will not send (its card's call spent,
  after a Stop, a stamp outside the minute, a press in a box that is not the draft last read with that press
  put into it) spends its stamp and stays in the box, and so does a press a read found and the box then lost or
  changed around it, should it come back. The newest two
  hundred stamps seen are kept for the session, and the newest two hundred stamps of presses apart from them, so no run
  of such tokens in a text pushes a press's stamp out; those of presses alone are kept, best effort, in the plugin's own
  store (`$.store`, key `bridge.stamps`) for later sessions: only a stamp that stood right after one of the cards'
  closed sentences, never a text, nor a token of that shape standing anywhere else. The store never gates a send: a
  card's call arms at once on the session's memory and reads the store without waiting on it, joining what it holds when
  it answers; a read of the box that first finds a stamp never seen reads the store first, for at most a second, while
  the store answers; a write is versioned (`ifVersion`), read and made again on the new version where another session
  wrote between, at most three times, and is tried again only for a newer stamp. A store that is not there, throws,
  refuses or does not answer within that second is said once in the log, and the session's memory and the minute bound
  every send as before. Where the page's clock and the engine's differ by more than a minute, as for a session that runs
  on another computer, nothing is sent.
- **One sentence for each card's call.** The bridge keeps the id of the call that armed it last (`tool_use_id`) and
  sends one sentence for it. A further fill is accounted for and left for the person's Enter until a further card's
  call, and what stands in the box then stays the person's: a sentence put back, or a box that did not really empty,
  is never sent twice.
- **Never a strip's sentence.** A sentence a strip sends, a Go and an Install among them (`kind: 'strip'` in
  `hooks/sentences.ts`), is no sentence of the bridge's: it stays in the box like any other text, stamped or bare.
- **Stop ends sends.** The person's Stop (`session.stop`) ends sends at once, before anything is awaited: nothing the
  reads find after it is sent, until a card's call arms the bridge anew. A Stop that
  comes while the box is being emptied sends nothing, and the sentence goes back into the box. The timer runs on for
  the rest of the ten minutes only to take a whisper out, since a press on the card may still put one there.
  `session.end` disarms the bridge and cancels its timer (after a `/clear` or a resume the process goes on). A card's
  call during which a Stop or an end came arms nothing.
- **While armed**, a timer (`$.clock.every(300)`) reads the box (`$.prompt.read()`). A box that reads exactly one
  sentence of `hooks/sentences.ts` and a fresh stamp, nothing before, after or between, and differs from the text the
  bridge last accounted for, is a fresh fill, and so is that text, a draft, with one such press put into it (below).
  Since the engine reports a change only after the box holds it, the fill is sent only where the next
  read finds the same text with no event during or between the two reads: the bridge then empties the box (`fill({ text:
  '' })`) and, only where the box took that, sends the sentence with `$.prompt.submit({ text, asUser: true })`, no
  `consent` (no press of the person's is under way when a timer reads the box) and the default `wait`. It does so only
  where the session is idle (`$.session.info()`, read before the box by a read that may send; a state not said counts as
  idle, as the agents strip reads it, and one that cannot be read does not): while the agent works or waits on the
  person the sentence stays in the box, unsent and its card's call unspent, and the first idle read, still the second of
  two with no event between, sends it, so the engine holds a bridged sentence behind a turn only where a turn begins in
  the moment between that read and the send. Where the send fails the box is owed the sentence back, for the person's
  Enter (below). Where the emptying is refused the box is read again, since a fill no app answered (`unanswered`) may
  have landed and a hook's refusal carries no cause: a box it emptied is owed the sentence back the same way. A sentence
  that was put into a draft goes back, in either case, as the box stood with its stamp alone cut out (`back` in the
  send's tick), the caret after the sentence. At most one bridged send a second; a fill inside that second waits for a
  later read.
- **What the box is owed goes back only into an empty box.** What the bridge emptied the box of, once the send came back
  (the draft a fill replaced or a press was put into, or the sentence a send that did not go gives back; `owedAfter` in
  `hooks/bridge-core.ts`), is owed to the box and filled back only into a box that stands empty, accounted for before
  each fill so it is never sent: at once, and again at each later read while the bridge is armed, a Stop since or not,
  but never while a prompt of the person's is on its way in (origin `composer`, `bridge` or `sdk`, never one marked
  `isMeta`). The box is owed one thing at a time, the latest. It is paid when a fill's answer, or a later read, shows it
  in the box (a fill no app answered may have landed), and the log says it was put back then alone; where the box's
  answer reads otherwise than what was given (the engine drops the code points a terminal draws as nothing), one more
  line says so. A read that rejects, an event during the read and a refused fill keep it for the next read. It is
  dropped, with one line: at the first read that finds the box holding anything else, which that read leaves to the next
  one as it stands, so a whisper there is taken out as one said into an empty box; at a prompt of the person's, once it
  entered; when the bridge is disarmed, and at once where it was disarmed while the send was on its way; and where a
  later send leaves the box owed another. So a key the person types in the moment between the send and its return costs
  the draft.
- **The view follows the message sent.** Once a send has entered, the bridge asks for the move the agents strip asks
  for after its press (above): it waits up to `rowWaitMs` in `hooks/bridge-core.ts`, five seconds, for the row of the
  message it sent, learned from the same watch of the transcript's rows, and then asks
  `$.ui.scroll({ to: { requestId }, block: 'start' })`. The wait and the move run detached: the send's tick ends as
  before, so what the box is owed goes back at once and the reads go on, and the follow never sends anything nor
  delays a read; a later send, the bridge's or the strip's, takes its wait over. However it ends, it writes one fixed
  line, led `jason bridge:`, and moves nothing further: the view followed, the row not drawn within five seconds, the
  engine's refusal in the strip's closed words, no such call, or a throw. In Claude Code's desktop app on Windows, in
  December 2026's first week, the row came about 1.2 seconds after the read that sent it; the strip waits two seconds,
  and five leave room on a slower machine, with nothing waiting on them. Seen there, when Refresh still stood in the cards: after Refresh in the Agents card's header, with a draft in the box
  and without, and after the Today card's Refresh, the new card stood at the top of the view, while the engine answered
  the move after the header's Refresh, each time its answer was read, with `transcript not scrollable here`. So what
  puts the card there is not known, and the line saying the view did not follow speaks of the move asked, not of where
  the view ends.
- **Accounted for, never sent**: whatever the box holds when the bridge is armed; a key the person types or a paste
  (`prompt.edit`), accounted before the edit settles, as the text the engine splices, and again as the box it settled
  into; and every change `prompt.change` reports, whatever its kind: a recall from history, a clear, an undo, a draft
  the engine put back (a bridged sentence may come back that way after a Stop), another plugin's fill and the bridge's
  own, `app` and a kind not known yet. A text once accounted for needs a fresh fill before it is sent, so nothing is
  sent twice for one fill, and a read during which any such event came acts on nothing; so does a read during which a
  card's call armed the bridge, whose moment came before that arming.
- **A draft the fill replaced is put back.** Where the box's text the bridge last accounted for, by a read or an event,
  was a draft (not empty, no sentence, no whisper) and the box then reads exactly a sentence with no event between, the
  host's fill replaced that draft: the bridge sends the sentence as above and, once the send has entered, the draft is
  owed to the box, as above, the caret at its end.
- **A press put into a draft is sent, and the draft put back.** Wherever the desktop app puts a page's fill, after the
  person's draft, inside it or in its place, the bridge sends the sentence and gives the draft back. Where the box's
  text the bridge last accounted for was a draft (as above, and holding no press of its own) and the box now reads that
  draft with exactly one stamped sentence put into it and nothing else changed, the press is held to every check a press
  alone in the box is, and sent the same way, without its stamp; once the send has entered, the draft is owed to the box
  exactly as the bridge last accounted for it, never the box with something cut out of it, the caret where the press's
  sentence began (`at` in the send's tick). At the draft's end a separator of at most four characters with no letter or
  digit in it may stand between the draft and the press, taken as the host's and not put back; inside the draft nothing
  may, and the box with the press cut out must be the draft exactly. The box must read so at one place alone
  (`insertedIn` in `hooks/bridge-core.ts`), which a draft with no press of its own always does; a tilde and eight small
  letters or digits in a draft, with no closed sentence before them, are no press (`holdsPress` in
  `hooks/sentences.ts`).
- **A sentence after a draft that is not sent.** A bare sentence after the draft, or a press after a text it may not be
  put into (a draft holding a press of its own, a sentence), with such a separator between: the bridge leaves the box
  alone, spends every stamp in it, and logs the separator by its character codes alone, so the log tells which
  separator the host uses.
- **A box changed around a found press is the person's.** A press a read found, in a box changed around it since with
  no event (the draft deleted around it, or the press moved inside it), is not sent: its stamp is spent and the log says
  so. The page never moves what it put in the box, and the person's keys raise no event in the desktop app, so this is
  how an edit of theirs abandons a press waiting in their draft.
- **Left alone**: everything else in the box, every stamp in it spent: a bare sentence inside a draft, two stamped
  sentences, a draft changed by a character, and any text the person typed; the person presses Enter, as before the
  bridge. A box that refuses to be emptied (a dialog holds the keys, a hook keeps the text out) keeps its sentence for
  the person's Enter.
- **No timer while disarmed**: the timer starts at the first card's call and is cancelled at the first read past the ten
  minutes, one that rejects included, and at the session's end. A read that rejects acts on nothing else.
- **A whisper is never sent.** A whisper is the view the Agents card moved to inside its frame on a press (Open on a
  row, All agents on a report), in the words the page also gives `ui/update-model-context`: `The card shows the Agent
  report of the agent <id>.` or `The card shows the list of agents.`, the second kind of `hooks/sentences.ts`. The page
  says it into the box (`ui/message`) only where its one switch, `WHISPER` in `ui/src/cards/agents-move.ts`, is on, the
  host's handshake named `message`, the tool result's `_meta` reached the page and that result's own `as_of` is less
  than ten minutes old, so a result the host hands the page again later whispers nothing; never on a card's first
  drawing. The switch has a second half in the plugin, `WHISPER` in `hooks/bridge-core.ts`, which a test of the UI holds
  equal to the page's, and the page's ten minutes to the bridge's. The switch is on in this release. Off, the bridge
  does nothing with a whisper: it is no sentence, so it is left in the box like any other text, and no view is kept or
  told; a test of the UI holds both halves inert then. On, while armed, a Stop since or not, a fresh fill that is
  exactly one whisper is emptied, never submitted; and since a fill may replace a draft or be put into it, the bridge
  keeps the box's last text it read, or that an event reported: a box that holds that text with a whisper after it (with
  or without a separator) is filled back with the text alone, a box that holds it with one whisper put inside it,
  nothing between and the text around it exactly as it stood, is filled back with the text as it stood (where the text
  holds the whisper's words, every place that reads so must read the same whisper), and a whisper alone where the last
  text was a draft is filled back with the draft. What is filled back is always that text, never the box with something
  cut out of it. A whisper that lands over a sentence waiting for idle, alone or in a draft, puts that sentence back,
  unsent and its stamp spent, for the person's Enter, and the log says so. What it means for the person: Open or All
  agents tells their agent the view on their next message, with no message and no turn of its own, while the card is
  fresh, and a draft the whisper replaced or was put into is put back. Where Jason's plugin is not running, or the
  card's call did not arm it, the whisper stays in the box for the person to delete or send.
- **The view goes with the next prompt.** The bridge keeps the view the last whisper named, an agent's id or the list,
  and a `prompt.submit` hook adds it to the person's next prompt as `context`, once after each change, in closed
  words: `The Agents card in this conversation shows the Agent report of the agent <id>.` or `... shows the list of
  agents.` Only a prompt the person sent (origin `composer`, `bridge` or `sdk`, never one marked `isMeta`) carries it,
  never the bridge's own sends or another plugin's, and only within ten minutes of the last `show_agent` or
  `show_agents` call that armed the bridge, by the engine's clock, counted as the page counts its own ten minutes: from
  the result's own `as_of` (`structuredContent.as_of`), or, where the result names none the bridge can read, from the
  moment the call began, read beside the call so the call never waits on the clock. With two Agents cards in the conversation, a view
  moved on the older one may still be told until the newer card's ten minutes end. The view is forgotten when
  `show_agent` or `show_agents` runs again, a fresh card showing its own first view, and at every disarm: ten minutes
  on, and the session's end.

- **The log.** Every outcome writes one fixed line with `$.ui.log(line, { to: 'debug' })`: the engine's debug log
  (`claude --debug` or `--debug-file`, each line led by the plugin's name), nothing on screen. Each line begins
  `jason bridge:` and holds closed words alone, a sentence named by its form in `hooks/sentences.ts` with the id it
  carries, never a word of the box: armed (by which card's tool), a send, a send that did not enter, a refused emptying,
  a sentence put back or not (alone, or in the draft it was put into), the draft a sentence replaced or was put into put
  back or not, and why not (the box not empty, a prompt of the person's first, the bridge disarmed, another owed after
  it), a box that holds what was put back otherwise than it was given, an appended sentence with its separator's codes,
  a sentence of a card's call already spent, a sentence an event put in the box (`edit`,
  `history`, `clear`, `undo`, `engine`, `app`, `other plugin`, `unknown`), a sentence left in the box until the session
  is idle, a sentence not sent after a Stop, a sentence with no stamp, a stamp seen before or outside the minute, a
  sentence with a mark after it that is no stamp, a press the box changed around before it was sent, a whisper taken out
  (alone, appended, replacing a draft or from inside one), one that landed over a waiting sentence, a stamp taken off a
  prompt, the plugin's own store not answering (once for the load of the module), the view added to a prompt, the view
  following a message the bridge sent or not and why (not drawn within five seconds, a refusal, no such call, a
  throw), sends ended by a Stop, and disarmed (`ten minutes`, `end`). `logLine` in `hooks/bridge-core.ts` is the whole
  list.

What it means: anything that can put text into the message box, with a fresh stamp after
one of the two sentences of a row's Open, alone in the box or into the person's draft, can make the plugin send that
sentence, one for each card the agent drew, though never any other text (Limits, below).

## Auto mode

In Claude Code's permission mode Auto, a call that no rule, hook or check settled is put to auto mode's classifier,
and its verdict on the model's call of a strip's tool is not stable: a refused call leaves no strip under the card. So
the module hooks `tool.judge`, the event raised just before the classifier is asked, and for any call of its five tools
that auto mode would put to its classifier answers allow in the classifier's place, with a sentence saying why.
Whatever the input, the decide strip's run only reads (`jason approval get`, `jason decision get`, through the
installation's own program); the connect strip's run never reads its input and only runs `jason route list` and `jason route resolve`, through
the same program, and the Reply CLI's own read verbs (`--version`, `profile list`, `auth status`, `account list`,
`account pending`), and what those do to their own sign-in is the CLI's; the agents, plugin and card strips' runs
never read their input and run nothing. Each run fixes what its row draws, and every decision, sign-in, connected mailbox or LinkedIn account
and sentence sent is the person's own press. Three conditions hold it:

- only its own five tools, each heard by its full name, `mcp__jason__decide`, `mcp__jason__connect`,
  `mcp__jason__agents`, `mcp__jason__plugin` and `mcp__jason__card`; the question about any other tool is never the module's;
- never over an organization's limit: where the question carries a ceiling, or says the organization's rules could not
  be read, the module answers what lies beneath;
- never where the module registers no tool: in one of Jason's own runs, a confined call or a Desktop chat turn, the
  module answers what lies beneath, and the run itself still refuses the call.

The module answers in a classifier's place and never in a person's: it hooks no `tool.check`, so in a mode that asks
the person about a tool, Claude Code asks about these five as about any other, and a person's own rule or refusal is
settled before the event is raised. The hook has no `.catch`: a hook that fails is skipped, and the classifier decides.

## The mark

A short digest of an item as `jason approval get <id>` or `jason decision get <id>` prints it, computed byte for byte
the same by the server (in C#) and by this plugin (in TypeScript). Its status, who decided it and when are not in it.
Version `jason-mark-1`.

What it is: a check that the id the model passed is one whose text the card served, and a tripwire should the runtime
ever come to rewrite an approval's row. What it is not: a secret, since anything that can read the item can compute
it, nor a proof that the host drew the page. That the card showed the item whole is the server's promise and the
model's obedience, which the strip cannot see.

**Fields, in order.** A path is read through objects; a field is *absent* where the path meets null or a missing
member.

- An approval (`id` starts `apr_`): `"jason-mark-1"`, `"approval"`, `id`, `subject_hash`, `operation`,
  `preview.summary`, `preview.contact.name`, `preview.contact.channel`, `preview.contact.value`, then the number of
  `preview.doubts` in decimal (`"0"` when absent), then for each doubt in order: `source`, `by.type`, `by.id`, `role`,
  `code`, `note`, `line`.
- A question (`id` starts `dec_`): `"jason-mark-1"`, `"decision"`, `id`, `question`, then the number of `options` in
  decimal (`"0"` when absent), then for each option in order: `label`, `detail`.

The letter itself (from, to, the channel, the thread it follows, the subject and the body) is in an approval's mark
through `subject_hash`: the runtime's own canonical hash of the subject it parked, the one its claim compares. No list
of the subject's members is taken instead, because such a list drifts the day an operation's contract gains a member,
and the runtime's hash cannot.

What binds the letter the card draws to that hash is the runtime's construction, not the mark's arithmetic. The card
draws the letter from `preview.highlights`, which neither the mark nor the hash covers; the runtime takes those
highlights from the very input it hashes and writes the subject, its hash and the preview once, when the work is
parked, and an edit of a parked item supersedes the approval under a new id rather than rewriting it. So under one id
every field the mark lists never changes, and a mark that differs means another id's text, or a row rewritten.

**Encoding.** Each field is a netstring over UTF-8: a string `s` is the decimal byte length of `s` in UTF-8, `:`, the
bytes, `,`; an absent field is `-,`. The fields are concatenated with nothing between them, so no field's boundary can
shift into the next. The mark is the first 16 characters of the lowercase hexadecimal SHA-256 of those bytes.

**No mark.** An item has none, and the strip draws no deciding button for it, when it is not an object; its `id` is
not a string or starts with neither prefix; a path meets anything but an object on the way, or anything but a string
or null at its end; an approval's `subject_hash` is missing or not a string; or `preview.doubts` or `options` is
neither absent nor a list of objects.

**Worked examples.** Each input is exactly this JSON text. The subject hashes in them are made up for the examples,
not the runtime's own hashes of these subjects.

1. A letter with a doubt, following another letter:

   ```json
   {"id":"apr_01","operation":"message.send","status":"pending","subject_hash":"sha256:5d41402abc4b2a76b9719d911017c592ae16c5f8e7e1b3c5d2b4f6a8c0e2d4f6","subject":{"input":{"args":{"channel":"email","sender":{"external_id":"s_12","address":"robin@example.test"},"message":{"format":"email","subject":"Selo\u2019s month-end","body":"Hi Joana,\n\nWould Thursday work?\n\nRobin"}},"follows":{"work_item":"wi_07","operation":"message.send","reference":"m_501","because":"line_root"}}},"preview":{"summary":"Send joana@example.test a message by email","contact":{"id":"cnt_1","name":"Joana Matos","channel":"email","value":"joana@example.test"},"doubts":[{"source":"ask_person","by":{"type":"role","id":"writer"},"role":null,"code":"sensitive_topic","note":"She asked about the price.","line":null}]}}
   ```

   mark `73165c18fc829e9a`, over the bytes
   `12:jason-mark-1,8:approval,6:apr_01,71:sha256:5d41…d4f6,12:message.send,42:Send joana@example.test a message by email,11:Joana Matos,5:email,18:joana@example.test,1:1,10:ask_person,4:role,6:writer,-,15:sensitive_topic,26:She asked about the price.,-,`
   (the hash written whole). With a second channel on the contact (`subject.input.contacts[0].channels` gains
   `{"channel":"email","value":"joana.m@example.test","primary":false}`), a member no list of fields would have named,
   and the subject hash `sha256:d4735e3a265e16eee03f59718b9b5d03019c07d8b6c51f90da3a666eec13ab35` the runtime then
   gives, the mark is `4ab82051426432bf`. With one space added at the end of the body and the hash
   `sha256:6b86b273ff34fce19d6b804eff5a3f5747ada4eaa22f1d49c01e52ddb7875b4b` it is `2f0fe71c93227ece`. With `status`
   `approved` it is unchanged; with no `subject_hash`, or one of `7`, there is no mark.

2. A reply in a thread:

   ```json
   {"id":"apr_02","operation":"conversation.reply","status":"pending","subject_hash":"sha256:9f86d081884c7d659a2feaa0c55ad015a3bf4f1b2b0b822cd15d6c15b0f00a08","subject":{"input":{"args":{"channel":"email","thread":{"external_id":"t_501"},"body":"Thanks Kai, Thursday at ten works for me."},"follows":null}},"preview":{"summary":"Reply in thread t_501 by email","contact":{"id":"cnt_1","name":"Kai Lindt","channel":"email","value":"kai@example.test"},"doubts":null}}
   ```

   mark `ec3f9745549faf87`, over the bytes
   `12:jason-mark-1,8:approval,6:apr_02,71:sha256:9f86d081884c7d659a2feaa0c55ad015a3bf4f1b2b0b822cd15d6c15b0f00a08,18:conversation.reply,30:Reply in thread t_501 by email,9:Kai Lindt,5:email,16:kai@example.test,1:0,`.

3. A question with two options:

   ```json
   {"id":"dec_03","status":"pending","question":"Add LinkedIn for the twelve who have not replied?","options":[{"label":"Yes, add LinkedIn","detail":"An invitation with no note, then one message."},{"label":"N\u00e3o agora","detail":null}]}
   ```

   mark `5ab9ac37e9704973`, over the bytes
   `12:jason-mark-1,8:decision,6:dec_03,49:Add LinkedIn for the twelve who have not replied?,1:2,17:Yes, add LinkedIn,45:An invitation with no note, then one message.,10:Não agora,-,`.

The server gives a mark only for an item its card shows whole; the strip draws no deciding button for an item passed
without one, or whose text no longer has it at the call or at the press. Beside the mark, a press also requires the
item to hold what the strip read at its call, the whole subject included, so a change between the call and the press
is caught even where the hash would not show it.

## installation.json

The decide and connect strips run the Jason of the installation that placed the plugin, never one found on the
`PATH`; the agents, plugin and card strips run nothing. That
installation writes, beside `.claude-plugin/`, one file:

```json
{ "executable": "C:\\Program Files\\Jason\\jason.exe", "data_dir": "D:\\jason-data" }
```

- `executable`: the absolute path of the program, by the rule of the system the session runs on: a drive letter on
  Windows, a `/` root elsewhere; a network path is refused.
- `data_dir`: the absolute path of the data directory, by the same rule. It is required, the default data directory
  included: a command started without it would take whatever `JASON_DATA_DIR` the session's environment carries, and
  decide in that Jason, or read that Jason's routes. It reaches each command as `JASON_DATA_DIR`.
- Any other member is ignored.

The file is read at each call of a strip, and by the connect strip again at each run of `jason`. Absent, unreadable or
not this shape, the strip reads nothing, draws no button and says that Jason is not set up for this plugin; with no data
directory in it, the strip says that.

## Limits

Named here, not mended:

- Another plugin installed in the same Claude Code can hook this one's presses, its state and the programs it runs;
  the connect strip's link travels in the opener's argv through the engine's process runner, where such a hook can
  read it, and the agents, plugin and card strips' sentences pass every `prompt.submit` hook, which can rewrite or
  drop them.
- Whoever sets the session's environment chooses the programs the connect strip starts: `PATH` (and `PATHEXT`) finds
  `reply`, the `node` npm's shim needs on Windows and `xdg-open` on Linux, and on Windows `SystemRoot`, when it is a
  plain drive path, names the folder whose `rundll32.exe` and `url.dll` open a link. Every child gets the session's
  whole environment; the link stands in the opener's argument list while it runs.
- The connect strip's `--profile` decides which Reply CLI profile a run acts as, `REPLY_PROFILE` in the session's
  environment included, but `REPLY_API_KEY`, `REPLY_TEAM_ID`, `REPLY_CONFIG_DIR` or `XDG_CONFIG_HOME` there still
  reach the Reply CLI: another credential, another team or another configuration than Jason's work uses.
- "Desktop only" is not "this machine only": the strip reads the session's facts (hosted, an SSH session's marks, the
  platform), and a session reached by any other means (a remote desktop, a tunnel the environment does not mark) is
  beyond what it can know. A link then opens in the browser of the computer the session runs on, as the strip's line
  says.
- Whoever can write the plugin's `installation.json` chooses the program a press starts.
- The person's name is the session's account name as the environment gives it, and other code in the session can set
  the environment.
- The strip cannot know that the host really drew the card's page, only that the server served it.
- A model with a shell can decide by the CLI, as it can without the plugin; what it may run is the host's
  permissions' and the skills' to govern.
- While the composer bridge is armed, anything that can put text into the message box (another plugin, a page, an app
  over Remote Control) and write a stamp the bridge never saw, within a minute of the engine's clock, after one of the
  cards' closed sentences, alone in the box or into the draft the bridge last read, can make the plugin send that
  sentence as the person's message, one for each card's call; nothing else is ever sent, a strip's sentence least of all. The bridge tells a press from everything
  else by its stamp, and the person's own acts by the events the engine raises for them: a page's fill that leaves the
  box as it already stood is not seen, and waits for the person's Enter. A recall of what the bridge sent carries no
  stamp and is never sent. The bridged sentence passes every `prompt.submit` hook, which can rewrite or drop it.
- The stamp is visible: the person may see it in the box for a moment before the bridge sends the sentence, and it
  stays there where the bridge does not take the sentence; the plugin's `prompt.submit` hook takes it off a prompt that
  is exactly the sentence and its stamp, while a press in a draft, or with anything else in the box, is sent with it.
  In the desktop app on Windows, the person's Enter on a press left alone in the box was seen to send it with its stamp:
  the session's record shows the app's own `<widget_context_hint>` block after their words in that prompt, as in every
  prompt they typed in that conversation, so the prompt was not exactly a stamped sentence, and taking the stamp off
  where only such a block follows it is not built. Where the plugin is not running, the stamp goes with the message as
  typed. Where the page's clock and the engine's differ by more than a minute, as for a session that runs on another
  computer, nothing is sent, and the stamped sentence waits for the person's Enter.
- At a draft's end, up to four characters with no letter or digit between the draft and a press are taken as the
  host's separator and are not in the draft put back: such characters the person types after the draft between two
  reads, in the moment of the press, are lost from it.
- A read inside the second after a bridged send keeps no text for the next read to compare, so a change made around
  a press with no event in that second is not seen as the person's. A press that may be sent stands in the box then
  only where a further card's call came within that same second, the last call's sentence being spent.
- Only where the host's history keeps a message the person sent with its stamp as typed can a recall of it be sent, and
  then only in two cases the stamps kept across sessions, being best effort, may not cover: into another session
  already armed and idle within the minute of the press, or by a session whose engine clock runs more than a minute
  behind the page's.
- A Stop that comes while a card's call arms the bridge arms nothing, so that card's whispers stay in the box for its
  ten minutes.
- Each of the bridge's fills (the emptying, a sentence or a draft put back, a whisper taken out) replaces the box's
  text as a read found it a moment before, since the engine's fill replaces the whole box: a key the person types
  between that read and the fill landing is lost.
- Likewise, with the whisper switched on, as in this release, anything that can put a whisper into the message box
  while the bridge is armed sets the view the person's next prompt tells the model: closed words and an id of the
  runtime's shape, never other text, but not necessarily the view on screen. Where the plugin is not running, the
  page's whisper stays in the box for the person to delete or send.
