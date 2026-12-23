# Jason Desktop

Jason Desktop is a window onto the installation the `jason` command line uses. It is one more client of that
installation: it finds the data directory as the CLI does (`JASON_DATA_DIR`, otherwise
`~/.jason`), starts the runtime only through `jason runtime start`, and changes the installation only through CLI verbs
and the settings file a person would edit. It runs on one installation, yours; in [the demo](#the-demo) it shows a page of sample data instead and runs
no installation. Nothing in the runtime exists for the desktop.

Its screens are a UI the runtime serves ([ui.md](ui.md)), and it adds three things of its own: a chat that is a session
with your own agent, started for you on this computer (Claude Code or Codex, each starting a new chat in Full access,
where it acts without asking), a tray that counts what waits for you, and the one-step setup of Reply and your AI provider's key; your
plugins, the notification channels among them, are set up on the console's [Plugins](#plugins) page. The terminal stays open to you at any time:
on macOS, Windows and Linux the first start of each version puts `jason` where a new terminal finds it and gives your agents
Jason's skills, and Claude Code its plugin `jason` for Jason's cards once an installation is there (a plugin of Claude Code's, not one of Jason's: `jason plugin list` never shows it and `jason plugin install` never places it), by the `jason install` the application carries, and the Command Line item of its menu says what that
placed and puts it back ([The command line, and the login items](#the-command-line-and-the-login-items)).

This page is for the person using it. [desktop/README.md](../desktop/README.md) is the builder's view of the same
program: its modules, its guards and how a package is made.

## Getting it

Each release publishes Jason Desktop beside the runtime's downloads ([release-and-update.md](release-and-update.md),
§2). Every package carries that release's `jason` executable, with `LICENSE` and `THIRD-PARTY-NOTICES`.

On macOS, Windows and Linux, Jason is one installation: the Jason Desktop application, which carries `jason`, the command line
your terminal and your agents use. It is installed once, updated once and removed once. The install script installs it
([INSTALL.md](INSTALL.md) §2), on Linux as the deb where there is apt and as the AppImage elsewhere, and so does the
package for your system below, installed by hand: the application's first
start of each version then puts `jason` in your terminal and Jason's skills where Claude Code and Codex read them, each
where it is found, and its [Command Line item](#the-command-line-and-the-login-items) says what that placed. A command-line install of an earlier version on
macOS, Windows or Linux moves into Jason Desktop through its own `jason update apply`, which installs the application, or takes
one of 0.49.0 or later that is already there, and moves the command line into it ([release-and-update.md](release-and-update.md) §7, "Moving a command-line install into Jason Desktop").

| System | File | Notes |
| --- | --- | --- |
| Windows on x64 | `jason-desktop-windows-x64-setup.exe` | Run it. It installs for your account, with no administrator rights. The installer, its uninstaller, `Jason.exe` and the `jason.exe` it carries are signed. |
| macOS on Apple silicon | `jason-desktop-macos-arm64.dmg` | Open it and drag Jason into Applications, then open Jason from there: opened from the disk image itself, it sets nothing up and says to move it first. Dragged over an older Jason, it asks to restart the runtime when it opens, even if Jason's window was closed, since the runtime goes on in the background ([Updating](#updating)); `jason runtime restart` does it by hand. Signed, notarized and stapled. |
| macOS on Intel | `jason-desktop-macos-x64.dmg` | The same, with an Intel `jason`. It is built and signed like the Apple silicon one, and the test suite does not run on an Intel Mac. A `jason` carried by the Intel application is updated through the application's own updater, which `jason update apply` there hands the update to, as on Apple silicon. |
| Linux on x64, Debian and Ubuntu | `jason-desktop-linux-x64.deb` | `sudo apt install ./jason-desktop-linux-x64.deb`. It installs to `/opt/Jason`, puts Jason in the applications menu and `jason` in every terminal (`/usr/bin/jason`), and adds Jason's apt repository, so its updates come with the system's. This is the package to take on Ubuntu 24.04 and later. Not signed. |
| Linux on x64, any | `jason-desktop-linux-x64.AppImage` | Make it executable and run it from where you keep it; the install line puts it at `~/Applications/jason-desktop-linux-x64.AppImage` with a menu entry. It updates itself. Not signed. |

Each file also has a short address on the download address, which sends you to the latest release's file:
`https://get.jasonharness.ai/desktop/windows`, `/desktop/mac` (Apple silicon), `/desktop/mac-intel`,
`/desktop/linux-deb` and `/desktop/linux-appimage`. The address counts, by day, how often each is used and from which
link a person came, and keeps nothing of the person ([responsible-use.md](responsible-use.md), "Update check and
downloads"). The release page lists the same files, and the address's `/releases/*` paths are unchanged.

A release's `checksums.txt` lists each of them. On Linux nothing is signed, so `sha256sum --check --ignore-missing
checksums.txt` beside the file proves it is the file the release published and not who built it. The `jason` the Linux
packages carry needs the ICU library (`libicu`), which desktop distributions have; the deb recommends it.

Jason never runs without Chromium's sandbox. An AppImage's launcher adds `--no-sandbox` wherever the system refuses
unprivileged user namespaces, and Jason refuses a start that carries it, with a dialog and no window, on every system.
So the AppImage needs a system that lets it run its sandbox. It is built so that on Ubuntu 24.04 and later, as shipped,
it says so and names the deb, whose install brings an AppArmor profile that lets the program make the user namespaces
its sandbox uses. The deb has started sandboxed with that profile on Ubuntu 24.04 and 26.04, the AppImage on Arch, and
the AppImage has refused on Ubuntu 24.04 and 26.04 as shipped, each in a virtual machine with a desktop of its own, and
not yet on a person's own machine.

## What it does at a start

The desktop asks `jason status` whether a runtime is up and whether it is this build, and starts one with
`jason runtime start` only when none is; a runtime that is already up is used as it is, and `jason runtime run` is never
started as its child. It places the release's UI with `jason ui install` when the runtime is the version the desktop
carries and no UI is served, deploys the role skills (`jason skills install --roles-only`) and the chat's skills from the
package it carries, once for each desktop version, and the role skills again at a start where `jason status` finds no
readable record of their deployment, as after `jason uninstall` kept the data, deploys the Reply skills when you sign in to Reply on a card, and again at a start that finds them unrecorded while any profile of the Reply CLI is signed in, and loads the link `jason ui pair` prints. When the runtime is another version, the UI it
serves is loaded as it is and the window says the versions differ: it names the desktop's own update (on the deb, the
system's) where that runtime is newer than the application; where it is older, `jason runtime restart` where it runs from
the `jason` the application carries (on the deb and on a Mac, beside the restart item), and `jason update` where it is
another installation's.

**The agents' roles run on the AI the chat runs on.** An installation starts with no execution profile, and with none no
AI role can run. In Live, once the runtime is up at a start, and as each chat turn starts until one look has settled it
for that run, the desktop looks: when the installation holds no profile at all, a disabled one included, and the runtime
answers no default profile in force, it makes one profile with `jason profile create` for the host the chat runs on,
then asks the runtime to name it the default with `jason profile set-default`, which the runtime writes as
`Roles:DefaultExecutionProfile` into `<data>/config/settings.json` and puts in force without a restart. The host is the
one the chat is set to run on (its newest conversation's last turn at a start, the turn's own host as a turn starts)
when that is Claude Code or Codex and it is connected, found and at its version floor; when the chat is on a model key,
or on nothing yet, Claude Code if it is connected, else Codex. A model key never gets a profile, since a profile holds
no credential. The profile is `claude-code` (`--host claude_code`) or `codex` (`--host codex`), its program the path the
desktop found the host at, or the bare name where that is npm's `.cmd`, and the verb's own defaults for the rest. Before
the profile is made, the desktop writes its name into its own settings as a mark, adds the id the create answered once
it succeeded, and takes the mark away once the default is named. A later start that finds the one profile there with
that id and no default names the default and never makes a second. A mark that cannot show the profile there is the
desktop's own, because it has no id (the create was refused, or its answer was lost) or another, is let go and nothing
is named; `jason status` then says what is missing. A profile or a default a person made is never touched, at that start
or any later one, nor a default in force when the desktop looks again just before it asks for the naming, and nothing of
this happens or is read in the demo. The naming itself has no condition, so a default a person names in the moment
between that look and the naming is replaced, and the runtime journals the change as it journals every one. Connect says
which host the roles run on, and its **Use** moves them to the other one when you ask ([Connect](#connect)).

The desktop starts every program with a file and arguments, never through a shell, and only from the modules that are
named for it; a test holds that, and holds the page to a window that reaches the desktop through one object,
`window.jasonDesktop`, answered only for the top frame of the runtime's own page. Navigation is locked to that origin; a
link that leaves it opens in the system browser, and only when it is `https:`.

## What you see

The window calls a campaign with its chat an **agent** (**Agents** in the sidebar and the View menu). That is the harness's
campaign and nothing else: the commands, the API and the ids keep `campaign`, and so do the rest of these pages. The AI that
runs commands is called the AI.

The desktop wears the console: a sidebar and one area beside it that shows one thing at a time, chosen from the sidebar,
its **Agents** and **Chats** or **Search**, and marked in the sidebar; nothing in it is closed, only chosen. A chat you leave and
choose again still has the words you typed and did not send, what arrived meanwhile and a message waiting to be sent.
A chat you open, by any act of your own, has the caret in its box, after the words already there, so you can type at
once, unless that same act opened a control of the chat's own that takes the focus, a name's field or a question's
**Keep**, or opened nothing, as removing a chat, which leaves Start in its place. Nothing else moves it there: not moving along the rows
or with the arrows along an agent's tabs, a row's menu or a rename, nor an answer or a card arriving. A screen reader
hears which chat it is in as it enters it: an agent's chat by the agent's name, a set-up chat and the Feed by the name
of their row.
The window opens on **Start**, headed
"Who do you want to reach?", whose box asks "Tell Jason what you sell and who you want to reach." and adds "A website
link is enough to start." where the AI host chosen for the chat can open a page; a note under it says that this interface is optional, since the harness works just as well
without it, through Claude Code, Codex or any other agent, and that Jason is open source, linking github.com/reply-team/jason-ai so a coding agent can build the pages a person needs. What you type there starts a set-up chat on the AI you connected, about no campaign
yet; no chat is made until you send. Enter sends and Shift+Enter makes a new line. If no AI is connected yet, the AI card
shows before anything is typed and what you send waits, while the window is open and only then, until one is connected;
**Take back** returns the words. Start opens every time the window opens, also when campaigns exist, and a click on
Jason's mark at the top of the sidebar opens it again, with the words you typed there and did not send; it closes
nothing, and in the Demo it opens the Demo's Start. Its box then has the caret, as a chat you open does.

Under Search, Needs you, the Feed, Accounts and Plugins the sidebar holds two sections, **Agents** above **Chats**, each a
header with a small plus at its right. **Agents** lists the agents that are not archived, each by the agent's name,
with a dot for its state or amber while something waits on you, the number waiting and its age, the one active most
recently first: by the later of its conversation's last turn and the agent's own last change, so an agent made anywhere,
here, by an AI's turn or from the command line, comes on top. An agent with no conversation yet has its row too, and
opening it opens its Chat, as the Agents page does. Its header keeps the filter (All, Needs you, Live, Paused, Draft):
under All it shows the first ten, then **All agents**, which opens the Agents page; under any other entry it shows every
agent the entry keeps. **Chats** lists the
chats about no agent, the newest first, ten at a time with **Load more**, each its title and age. A conversation is in
one section alone: a set-up chat that became an agent's conversation is in **Agents**, as that agent. Each row shows a
**⋯** button on hover and on focus that opens the row's menu, as a right-click and Shift+F10 do. **Search** finds agents
and chats by their names; neither section has a search box of its own.

The plus over **Agents** (**New agent**) makes the agent at the click: a draft in the default project named "New agent 3",
one more than the highest number such a name carries, archived agents included, and its conversation, kept from that
moment so its row comes at the top of **Agents**, marked, and survives a restart. Its place opens on its Chat, which asks Start's question about it, "Who
should New agent 3 reach?", with Start's box, its menus, the AI card where no AI is connected, and the chips; the first
message goes in that agent's own conversation. A draft with no brief and no one in it offers no Start yet. A click that
made no agent says why in the sidebar, "Jason is not running. Start it with jason runtime start in a terminal, then try again." or "Jason could not make the
agent: …", with **Try again**, which repeats the same click, so a click makes one agent at most. The Dashboard's,
Search's and Needs you's New GTM agent do the same. **New chat**, the plus over **Chats**, makes a chat about no agent directly, as Ctrl+N (⌘N) does, and such
a chat says so on a line at its top, "Chat · no agent", from before its first message; a chat begun to find a plugin
([Conversations](#conversations)) says "Chat · finding a plugin" there instead; an agent's chat is named by the
agent's header, a chat that became an agent's among them, and the Feed by its own.

- **Needs you** lists approvals and questions, says for an approval who it reaches, from which account and on which
  channel (a reply in a conversation names no account: it says it goes from the account this conversation is in), and
  narrows to All, Approvals or Questions. A paid search is named "Find people" and shows, under what it will do, its
  definition by its own names and values, with what it leaves out on a line of its own, and the search's own arguments
  in plain words. An approval's **Approve** is live only once Needs you has read that approval whole, with any doubt
  about a send shown above it, under "Why this message was flagged" (flagged is the screen's word for a doubt a role or
  a person raised); until then the row says it is being read, or why it could not be, and **Details** stays. Under the
  mailbox an email goes from it says the sending name the provider holds
  for that mailbox now, in the words an agent's chat's card uses below. A message you edit and save stays where it was,
  chosen, with the new text, saying the text is saved and that Jason asks again with it when it next takes this work,
  and nothing on it can be approved or rejected; when the new approval is listed it takes the row's place, and says so
  if its text is not the one you saved. Its card in an agent's chat does the same. With nothing waiting it says you are caught up and offers **Open your
  agents**. While work items wait on a daily limit of launches, one line at the top of Needs you says how many and until
  when, the day's end on your clock with its zone named, says that a lift lets every role in every agent run past
  today's limits until then, and offers **Lift today's limits**, which lifts as you, the person who approves there, with
  the reason "Lifted from Needs you."; it then says how many items the lift let go and until when, until you next come
  to Needs you, and a lift that fails is said on the line in Jason's own words. While the line shows and nothing else
  waits, Needs you does not say you are caught up, and still says nothing is waiting for your decision. The line is no
  item of the list: no number on Needs you, in the sidebar or on the tray counts it, and the Demo has none.
- An agent's chat shows, under its conversation, that agent's approvals and questions waiting for you as cards, read
  from the runtime and never from what the AI wrote. An approval's card says who it reaches, from which mailbox (for a
  reply in a conversation, from the account this conversation is in, which it does not name), on which channel, and
  the subject and text, or a search's definition and arguments as in Needs you, with **Approve**, **Edit** (a message
  written as text), **Reject**, which asks once, and **Details**, which opens it in Needs you; a question's card has its
  options as buttons and a box for your own
  answer. Under the mailbox an email goes from, the card says the sending name the provider holds for that mailbox now,
  that it holds none, that the provider does not list the mailbox now, or that the name could not be read and why: read
  when the card is drawn, never from what the AI wrote, and not part of what you approve, so it changes no button. A
  card leaves once the item is decided, there or anywhere else. An approval decided on its card stays in the chat as a
  line, "You approved: Message to the person." and then how its work stands, read again as the journal moves: "Jason will
  send it." while the work is queued, "Jason is sending it." once a handler runs it, "It is not sent yet:" and why if it parked again, "It was sent." once
  the work succeeded, and "It was not sent:" with "the work failed", "was cancelled" or "expired" otherwise; an act that
  is no message says "will do it", "is doing it", "not done yet", "is done" or "did not complete". A line that says "It was
  sent." or "It is done." leaves five seconds after it first shows that; a line whose work is still on its way stays until
  it gets there, and one that says the work was not sent or not done stays while the chat is open, since it is the only
  sign that something failed. The "Waiting for you" label is drawn only over what waits, never over a read that failed alone.
- While a turn runs, the line under the conversation says "Thinking…" with a spinner. While a permission card of that
  turn has no answer it says "Waiting for your answer on the card above." instead, without a spinner, since the turn is
  waiting for you and not working. While you are at the foot of the conversation, the end of what was said, it follows
  what is added there: your message, the AI's words as they come, a card; the cards waiting for you under the
  conversation stay under it. Scroll up more than a little and it keeps your place until you come back to the foot or
  send something; a message you send, and a permission card that asks you something, always go to the foot, the first
  message of a new chat included. Opening a chat leaves its place alone. A chat you come back to from another one
  follows to the end of what came while it was out of sight if you left it at the foot, and keeps your place if you
  left it scrolled up.
- While a turn runs, the round button beside the box is the arrow once you type and what you type can be sent, and
  **Stop** otherwise: with the box empty, while the model's name is still to be typed, and while a stop is under way. What you send with the arrow is
  queued. It shows in the conversation as your message, with "Queued · Jason takes it when this turn ends" under it,
  and goes as your next message once the turn ends well. A message you send while one is queued is added under it, a
  blank line between, and the two go together. **Take back** puts the whole queue into the box when the box is empty.
  Escape in the box stops the turn, with words typed or none, except while a menu, a list, the search box or a dialog is
  open on the screen: then the key is theirs, and the sidebar's menus and the search box close by it. A turn you stop,
  and a turn that fails, gives the queued words back to the box, above what you typed there; nothing is sent by itself.
- **Agents** and **Activity** follow the journal as it is written. A campaign's Start, Pause and Resume are in its
  header, beside Add people, so they are there from every tab. The header names the agent's kind beside its state, **Sequence** or **Adaptive** or nothing, by the rule `docs/ui.md` states for a campaign's page.
- In the console's Live the sidebar draws the essentials:
  **Search**, whose box also opens with Ctrl K (⌘K on macOS) and finds every page, agent, chat and
  person; **Needs you**, with the number of approvals and questions waiting; the **Feed** under it; **Accounts**, where
  an account is connected; **Plugins**, with the number of installed plugins that wait on you, by their state or for
  an update the release publishes ([ui.md](ui.md#plugins)); the two sections **Agents** and **Chats**, as the Demo draws them; and **Settings** alone at the foot. The pages it
  does not draw keep their addresses and are found by **Search**; an agent opens on its **Chat** (in the desktop), **People**, **Inbox** and
  **Settings**, and **Settings** also holds **Models**, what Connect holds for the AI and its keys, and **Runtime**, what
  System holds. **Back**, at the left of Settings' head, and the Escape key, where no field, menu or dialog is using
  it, return to the place you opened Settings from, or to Start when the page does not remember one (after a reload,
  say); this is kept by the page alone.
- **Connect** shows the agent hosts found on the machine, the model keys and the Reply connection, and a pointer to the
  Plugins page, where the notification channels are set up (below).
- The other screens, People, Performance, Work items, System, Accounts, Plugins and Settings, open in the same area.
  [ui.md](ui.md) describes each.

**Appearance** (Settings) offers Light, Dark and the system's, in that order. A new installation meets Light when you first choose Live (the demo's page is
drawn in the light theme it was built in); one that existed before keeps what it had, its chosen theme or the system's if it never chose. In the desktop the choice is kept in
its settings and the starting page and the window's background before the page loads follow it, and on Windows and
Linux the window's minimize, maximize and close buttons, as the theme changes.

**Feedback** (Settings), after Notifications, is one switch, **Suggest feedback**: whether your agent may offer, once a
matter is over, to send what you think of Jason to the team that makes it. You can always ask it to send feedback
yourself, whichever way the switch is. A press changes the named preference `feedback.level` in your name at once
([ui.md](ui.md#settings) says what the section shows).

The View menu carries the keys (New Chat, What Needs You, Performance, Agents, Work Items, People, System, Reload).
Beside Quit Jason, two more items of the Jason menu have keys of their own: the update item, Ctrl+Shift+D, and Back to
Your Own Installation in the demo, Ctrl+Shift+L (Cmd on a Mac). The update item's key acts on the item's current step:
Check for Updates…, then Download, then Restart to Install as the update goes on; the step shows in the item's label, in
the tray's menu or the Mac's menu bar, and in the same item in Settings' own **Update** section, the last in its list,
under Jason Desktop's version, where a click does what a click in the menu does. A check you ask for says what it found,
under the item in Settings: "Jason Desktop X is the latest version.", "Version Y is available.", that a newer version is
out and is not offered here because you went back from it, or why it could not check; asked from the tray, the menu or
the key, the same sentence comes as a notification too, whose click opens the window on Settings' Update section. The
line goes when the item moves on, and the checks Jason makes by itself say nothing; once one of them, or yours, finds a
version, one quiet mark, a dot with no count, stands on the sidebar's Settings row and on the Update section's row and
its item, from then until that version is installed. While a version is offered, downloading or downloaded, a card above
Settings in the console's side column says so, with Download or Restart to install (which asks first, as the key does)
and, while the version is only offered, Not now, which puts the card away until the application starts again and keeps
nothing; the mark beside Settings stays. A download you asked for asks once, as it ends, whether to install
now, Restart and Install or Not Now; Not Now leaves it waiting under Restart Jason and Its Runtime to Install, and nothing
installs when you quit. The finished download is held by the running application alone: quitting Jason Desktop, or
restarting it, forgets it, and the item starts again at Check for Updates…. At the install the key asks
first, naming the version, since installing stops the runtime, which ends a running turn, and restarts Jason. Jason
names the key only where the update item can act. On Windows and Linux the window shows no menu bar: the keys work
without it, and the tray's menu carries the Jason menu's acts, all but About, which neither the window nor the tray
reaches.
The Jason menu carries Open Jason at Login, Command Line, the update item, and Uninstall Jason… on macOS and Linux. The
tray's menu opens the window, a new chat and what needs you, and carries the same acts for the installation. The tray
counts what waits for you, approvals and questions, read through `jason approval list` and `jason decision list` no more
often than every 30 seconds while a runtime answers. On macOS a system notification of the desktop's own says when the
count rises, with the counts alone, never a name or the words of a question; on Windows and Linux the runtime's own
notification of each waiting item is the one, its click opening the desktop on that item
([notifications.md](notifications.md)), and the desktop adds none. Open Jason at Login is off until you turn it on; the
runtime's start at logon is the machine set-up's, and no item of the menu's.

## Its own files

- `<data>/desktop/settings.json`: the desktop's settings (a `feed`, the theme, the version whose skills were last deployed,
  only while it is making one for the agents' roles the name of an execution profile and, once it is made, its id, and the
  lowest version of the Reply CLI a start's update was last tried for, until one succeeds).
- `<data>/desktop/mode`: what the desktop shows, one word, `live` or `demo`; a file that is missing or says anything
  else is Live, but a new installation's first start writes it as `demo` (see [the demo](#the-demo)). Both run on this
  data directory: Live is your installation, and Demo shows the page the application carries, starts no runtime and makes,
  reads or writes no folder of an installation. The Demo | Live switch writes this file and starts the desktop again, on your own environment. A Live and
  a Demo desktop are separate instances, so a click on Jason's icon while the switch is starting the other may bring the
  one that is quitting forward; the start the switch asked for then only brings its own window forward.
- `<data>/desktop/chats/<conversation id>/`: a conversation's own working folder, where every turn of it runs, in every
  mode. It is made at the conversation's first turn, and before each turn the desktop places in it the skills and the
  instructions the shared folder below holds. When you remove the conversation, its folder moves to
  `<data>/desktop/chat-full-ended/`, where it is kept seven days and then removed. On Windows, a program that has it open
  keeps it where it is until a later start of Jason Desktop moves it; on macOS and Linux, a terminal open in it follows
  it there.
- `<data>/desktop/chat/`: the shared working folder, where the turns of a conversation an earlier version of the desktop
  made still run. Its skills, Jason's and Reply's, are in `.claude/skills/` for Claude
  Code and in `.agents/skills/` for Codex. Its `CLAUDE.md` and `AGENTS.md` are the application's own instructions to the
  agent, written again when it starts and before each turn, so an edit to either does not last.
- `<data>/desktop/conversations/`: the chat's conversations, one record each.
- `<data>/desktop/conversations-stamped`: written once every record carries the shape this version writes, so a
  record an earlier version of the desktop wrote again is told apart: that chat opens in Ask first and says why, unless
  it is in Plan only, which it keeps.
- `<data>/desktop/provider-keys`: AI providers' keys, encrypted by the operating system. On Linux a key is kept and read
  only where the session offers a keyring (GNOME Keyring or KWallet); where Electron would fall back to its fixed-key
  store, the card says so and the key is not kept.
- `<data>/desktop/claude-keyed/<provider id>/` and `<data>/desktop/codex-keyed/`: the folders a turn on a provider's key
  runs its host with. They keep the host's transcripts of those turns, never the key (but on Linux, where a command the
  agent runs can read the key, what such a command printed), and are readable by your account alone where the system
  has modes.
- `<data>/desktop/turns/`: one small configuration file per running chat turn, readable by your account alone where the
  system has modes, naming the desktop's permission endpoint and carrying that turn's secret. It is removed when the turn ends, and any a crash left
  are removed at the next start.
- `<data>/desktop/models.json`: the models Codex offered when it was last asked.
- `<data>/desktop/reply-account-notes.json`: the login, with Reply's id of its user in that team, and the team each
  Reply account was last seen signed in and bound to, with the team's name and organization as Reply named them, and
  beside them the Reply CLI's own record of that sign-in as it stood then, or, after **Keep it**, that its team is to be
  picked afresh ([Connect](#connect), Reply), readable by your account alone where the system has modes.
- `<data>/desktop/full-access.json` and `full-access-taken-back`, which an earlier version kept for a standing choice of
  Full access, are removed when Jason starts; no mode is read from them.
- `<data>/desktop/skills-records/`: the record of what the desktop placed in the chat folder's skills folders, kept outside
  the chat folder, which the chat can neither read nor write.
- `<data>/desktop/rollback/<version>/`: the application as it was before the last update (below).
- `<data>/desktop/bundle/<version>/`: on Linux, an AppImage's copy of the `jason` it carries. An AppImage runs from a mount
  that lasts only while it runs, so each start copies its `jason` here; that copy is the `jason` it runs, starts the
  runtime from, puts on the PATH and gives the chat. A copy is used only when every file matches the package's, and one
  that differs, or a link where the folder should be, stops the start and is named, to be removed by hand.
- `<data>/desktop/electron/`: Electron's own profile and its logs, so a second data directory is a second desktop and
  nothing of it lands outside `<data>`. The demo's page keeps nothing here: its session is in memory only. The window's page keeps its storage in memory only, so its pairing with the
  runtime, a key with the run token's rights, never reaches this folder, whatever build of the page the runtime serves.
  An earlier version kept it here: at the first start after the update the desktop revokes every UI token before the
  window loads, then removes what that page stored, so a browser you paired must be paired again
  once. If the revoke fails, nothing is removed and the next start tries again. A start whose runtime does not start
  does none of this, and neither does a reload of the window later in that run: what the earlier page kept stays here,
  its tokens still valid, until a start that starts the runtime.
- `<data>/desktop/machine-setup.json`: the version `jason install` last completed for at a start or
  from the Command Line item, the place it ran from (the `jason` the application carries), and what it reported, which the item shows (below). It counts among the desktop's own
  records, so a new installation's first start, which writes it, still opens on the demo. `jason uninstall` that keeps the
  data removes it with what that set-up placed, so the next start of any version sets the machine up again.
- `<data>/desktop/window-pairing.json`: whether that clearing is done, and the id of the UI token the window's page
  holds now, never the token. The page reports the id once it has paired, and the desktop revokes the token the window
  held before, so the paired list keeps one row for the window.
- `<data>/logs/desktop-YYYYMMDD[_NNN].jsonl`: its log, in the runtime log's shape and under its limits, and never any
  text a person gave Jason. `jason logs --source desktop` reads it, and `jason doctor` carries a bounded slice.

`jason export` carries no part of `<data>/desktop/`, the keyed folders included, `jason doctor` carries none of a
conversation or of a keyed folder, and `jason uninstall --purge-data` removes `<data>/desktop/` with the rest of the data
directory.

Of `<data>/config/settings.json`, a Reply account's card writes one key, Jason's Reply plugin's grant of the
`reply` program (`Plugins:Grants:reply:Exec`), where it does not hold `reply`, and has the runtime write the global
default (`jason route set --global`); a file it cannot parse is refused and left as it is. No other plugin's key is the
desktop's to write: plugins are set up on the Plugins page, through the runtime. The desktop writes no key there of its own: `Roles:DefaultExecutionProfile` is
written by the runtime, which the desktop asks to name the default ([What it does at a start](#what-it-does-at-a-start)).

## A plugin your routes name that cannot run

While a plugin a route names is unavailable, for instance because the program it runs is older than its package asks
for, your own installation's top bar says so as an alert: the plugin by the name the Accounts screen gives it, that its
work does not run, and the runtime's own problem with the repair, with a link to **Accounts**. Up to two plugins get a
line each; more are counted in one line. It is read as the window opens and again whenever the plugins are loaded
again, and it goes by itself once the plugin can run; nothing closes it while the cause stands. A plugin no route names
is never said there, and [the demo](#the-demo) never says it. The Reply plugin's line waits while Jason Desktop, as it
starts, checks the version of the Reply CLI and updates one below the version Jason needs, having the runtime load its
plugins again ([Connect](#connect)), since the line would ask for what is being done; it is said once that check has
ended, where the plugin is still held back. The wait is bounded: where the machine set-up the update waits for has not
ended within 30 seconds of the window opening, the line waits no longer, and the update still runs once it has.

## Open in

The top bar has an **Open in** split button in your own installation; [the demo](#the-demo) has none. Its main part
opens a folder in the place you used last, and its arrow lists every place available on this computer:

- **Editors** that are installed: VS Code, Cursor, Antigravity, Windsurf and Zed, each found the way your system
  installs it: on Windows its program under your or the machine's programs folder, or beside the folder of a command on the
  PATH; on macOS its application in an Applications folder, else a command on the PATH; on Linux a command on the PATH. One
  that is not found is not listed.
- **Claude Code** and **Codex**, each as a new session in a terminal window, for the hosts the desktop already finds.
- **A plain terminal**, in a new window.
- **The file manager**: File Explorer on Windows, Finder on macOS, and on Linux whatever `xdg-open` shows a folder with; the
  entry is absent where `xdg-open` is not found. And **Copy path**, which puts the folder's path on the
  clipboard.

On Windows and macOS, the row of an installed application shows that application's own icon, read at run time. On Linux,
and for rows with no application of their own, the menu keeps its glyphs.

**The default** is the place you used last, while it is still available; otherwise Claude Code where the desktop finds it,
otherwise the first place of the list. Copy path and Change Jason itself are never the default, and a terminal is always there. An agent's folder opened from
its **…** menu or its row's menu leaves the default as it was. The desktop keeps the choice
in `<data>/desktop/settings.json`, in the data directory of the installation it runs on, and never in the window or in
your folders.

**Which folder opens.** The campaign's own folder, the one the installation records for it, only while that campaign's chat is in
front; otherwise the harness root, and the desktop starts the command line with the harness root as its working folder.
The page names only the place and, where a campaign's chat is open, the
campaign; it never sends a path, and the desktop resolves the folder from the installation's own record. A campaign whose
folder is not recorded, or is not on this computer, is refused with a sentence ("This agent's folder is not recorded, or it
is not on this computer."), and nothing is opened elsewhere, the harness root included. Likewise a harness root that is not
there yet is refused, with a sentence that it is made with the first agent.

**What starts.** The desktop starts the editors and the file manager itself, with your own environment. The three terminal
entries run `jason session open` on the folder, with the environment of the installation the desktop runs on; no first input is sent to the host, so the session is yours to begin. Typed by hand,
the same verb does the same ([ui.md](ui.md#at-a-folder-with-no-item) describes it). A successful open says "Opened {folder} in
{place}.", with "Jason there works with the same data as this window." after a terminal, since `jason session open` puts
this installation's `jason` first on that terminal's PATH. After an editor it says instead, where the desktop can tell,
which `jason` your PATH finds by name, by the same look the Command Line item of the Jason menu makes ([below](#the-command-line-and-the-login-items)),
and no more than that:

- this window's Jason, by its own path or a link to it: "jason on your PATH is this window's Jason, so a terminal there
  works with the same data.";
- another one: "jason on your PATH is another Jason, not this window's: what you run there may work with other data.";
  whose data that other one works with is not something the desktop can tell;
- none: "jason is not on your PATH, so a terminal there does not find Jason.".

On Linux, where the Command Line item offers an act that would help, the sentence names it by its label: the one that puts `jason`
on the PATH where there is none; where another `jason` is found, the one that gives this window's Jason the name
`jason-desktop`, the other keeping `jason`; where a command of the desktop's points elsewhere, the one that points it
back at this window's Jason, and to type `jason-desktop` afterwards where that is its name; and where a `jason-desktop`
of the desktop's is already there, it says to type that instead, with no act. An editor that was already running keeps
the PATH it started with, so the sentences speak of your PATH, never of the editor. The desktop looks the name up as
Command Prompt does; a shell inside an editor may resolve it in its own order (PowerShell takes a `jason.ps1` first,
Git Bash an extensionless `jason`), so what answers there can differ from what the desktop finds. While `jason` on your PATH is another one or none, the menu carries one quiet
line under Editors that says so. The file manager runs nothing, so after it the open says nothing about data, and Copy
path says "Copied the path of {folder}.".

Two folders are refused for the file manager with a sentence that points to Copy path: on Windows one whose path holds a
comma, which File Explorer reads as a separator, and on macOS one whose name ends in `.app`, which could be started rather
than shown.

**What it leaves alone.** Nothing is written into your folders for it: no wrapper, no `.vscode`, no `.claude`, and an
editor is not started with a changed PATH. The desktop and the command line share one data directory, the one
`JASON_DATA_DIR` names or `~/.jason`, but a `jason` typed in an editor is whichever your PATH finds first, which may be
another installation's or none; the sentence after an editor's open says which. Open in is the page's
own act, through the window's one object. In a chat turn the `jason session` commands, which start a session on your
computer, are refused in Plan only, run with no card in Ask first and Auto-edit from Claude Code 2.1.322 on, as every
`jason` command does but the few that keep a card (see Access modes), and are a card there on an older Claude Code, as
every command that changes the installation is, and run in Full access as they would in a terminal. It does not open the
data directory; the folders of it a
terminal is opened in are the chat's own, to continue a chat, and the role skills folder, with the plugins folder beside
it, to change Jason itself.

**Changing Jason itself.** **Change Jason itself**, below Copy path and
above Continue this chat where that is offered, opens your own AI in a new terminal on Jason's role skills folder, with its
plugins folder beside it and a first message that tells it how Jason is changed. The program it opens is, in this order:
the one your preference [`agent.interactive_host`](contracts/preferences/agent.interactive_host.md) names, where you have
stated one; else the program marked **In use** in Settings › Models ([Connect](#connect)), where that is Claude Code or
Codex and is installed; else Claude Code. When you choose the entry, the desktop reads the preference and the program in
use and runs `jason session open --setup`, with `--host` naming the program in use only where you have stated no
preference; where either cannot be read, or no program is in use, it runs the command with no host, which opens the
preference's host, else Claude Code. Only where the host it ran the command for is not installed, or the preference
cannot be read or names no host this jason knows, does it run the command once more with a host the desktop finds that
was not tried, Claude Code, else Codex. It is never the default, and the chat, whose check refuses a command that
names the data directory where Jason's roles, plugins and settings are, answers a request to change one of them by pointing to it ([Changing Jason](customising.md) says what the session does).

**Continuing the chat in front.** While a chat is in front, the menu's last group can hold **Continue this chat in Claude
Code** (or **in Codex**). It continues that program's own conversation in a new terminal: the desktop runs
`jason session open --here --host <host> --resume <id>` in the folder the chat's turns run in, its own under
`<data>/desktop/chats/` or, for a conversation an earlier version made, `<data>/desktop/chat`, so
nothing is copied, no transcript is written and nothing goes into your folders. The page names only the chat; the desktop
reads the program and the conversation's id from its own record of the chat. The entry is there only when the chat's last
turn ran on Claude Code or Codex with your own sign-in, in any mode, and that program named its conversation in a
turn of that kind. A chat on a provider's key, and one no turn of this kind has named since an earlier version of the
desktop kept it, show no entry. While a turn of the chat runs,
the entry is shown but cannot be chosen, and says to stop the turn or wait for it to end. Beside it the menu says "It
continues in your terminal under {place}'s own permission settings. This window's permission cards do not follow it, and
this window does not show what happens there." It is never the default. A refusal of the command line is said in its own
words.

## The demo

The demo is a page: a mock of Jason at work on sample data, so you can see what Jason does before you connect anything of
your own. The application carries it as one static file ([`desktop/demo/`](../desktop/demo/README.md)), and the window
shows it as it was built. It is not an installation and has nothing to do with the runtime: the demo itself starts no
runtime, makes no folder of an installation and reads and writes nothing of your own installation; the machine set-up and
the start that is owed, below, which also run in Demo, are what touches your own installation. The desktop itself writes
only its own records in your data directory (the record of the mode, the record of the machine set-up below,
Electron's profile under `desktop/electron/` and its own log under `logs/`). While the desktop runs in Demo its own
process resolves no host name at all: the page runs no runtime, the desktop checks for no update (while it shows, a
terminal's `jason update apply` reads the feed first: where the feed offers nothing newer the answer is the ordinary one,
`update_up_to_date`, and where it offers a newer version it is refused with `update_refused_by_desktop`, the desktop's
reason `demo_open`, and nothing is stopped, kept or downloaded; leave the demo or quit the desktop, then run it again) and
loads nothing but the application's own files, and needs no name. The programs the desktop starts in Demo may reach the
network. The machine set-up below, where it runs, ends with `jason update apply --finish`, which, where an installation is
there, reads the release of this version and brings what is installed up to it; a runtime that the set-up, or a start
that is owed, brings up is your installation's and asks what it always asks; and on macOS and Linux the set-up reads your
`PATH` from your login shell, which runs your profile. Nothing the page shows is sent anywhere, and nothing you do in it
is kept; the page starts from its beginning each time it is shown.

**How you meet it.** A new installation opens on the demo, at once: the first start of a desktop that finds no data
directory of yours, or one holding nothing but the desktop's own records (the record of the mode, Electron's profile and
the desktop's own log), and no record of a mode writes the record as the demo and shows the page. Nothing of your own
installation is made until you choose **Live**. An installation that already existed, with a record or without, and one
updated from an earlier version open where they did.

**The machine set-up at a start.** A start of a version for which it has not yet completed, from the
place the application runs from, runs the application's own `jason install` (on Linux the one the deb carries, or an
AppImage's copy under `<data>/desktop/bundle/<version>/`, never the one in its mount) ([release-and-update.md](release-and-update.md) §9) once, in Demo as in Live and before
you choose: it puts `jason` where a new terminal finds it, deploys Jason's skills for Claude Code and Codex where they are
installed, registers Claude Code's plugin `jason` where Claude Code is and the data directory holds an installation (its
folder in the data directory, its registration through Claude Code's own program, which the set-up looks up on the PATH
your login shell printed), and retires an older command-line install of Jason. Then it runs the command line's finishing step,
`jason update apply --finish` (§7, "The finishing step"): with no update in flight it brings the plugin packages, the
skills deployments and the UI up to the version installed and starts no runtime; with an update a terminal's
`jason update apply` handed to the application still in flight and the application now its version, it finishes that
update, the runtime's start included. Neither is given a time limit. Whether an installation is there is the command
line's to say, by one definition, and the desktop reads its answer (`installation_found`): where the data directory holds
nothing but the desktop's own, as at a new installation's first start, the finishing step reads no release and makes
nothing, and that is done with nothing left to say, so a first start writes nothing more under the data directory and asks
no network; a data directory it could not list is not done, and runs again at the next start. The version is recorded as done only when both succeeded, so a start
after one that did not get there runs both again; one that fails every time runs again at every start, which the Command
Line item says in Live and only the desktop's log says in the Demo. Where another `jason` holds the update's lock, a
`jason install` or an update, its finish or a rollback (`install_in_progress`, `update_in_progress`), nothing is set up and
nothing recorded, the item says it is left for the next start, and it is no failure. On macOS, an application opened from
its disk image, or where it was downloaded, which macOS runs from a temporary place of its own, runs from a place that goes
away: `jason install` refuses there (`install_vanishing_place`) before it stops, writes or retires anything, and the item
says to move Jason to Applications, or to the Applications folder in your home, and open it there. From such a place the
set-up is not run: nothing is placed, retired or stopped by it, no finishing step runs, a start that is owed is not paid
and nothing is recorded, so each start from there asks again, and the first start from Applications sets the machine up, the same version included, since the set-up is recorded by the
place as well as the version. The set-up writes nothing under your
data directory but the desktop's record of it, so the demo still opens first. On a Mac, where the runtime of the version
before still runs, the application [asks first](#updating) and sets nothing up until that runtime is restarted. It never keeps the window from you: the
window says what is being done, and in Live the start waits for it at most thirty seconds before it brings the runtime up,
and then goes on while it finishes; a runtime start an update in flight refused meanwhile is made again once the set-up
has ended, the window saying meanwhile that it waits for the set-up to finish updating the installation. A start that
finds an update still holding the runtime's start, its own set-up's or a terminal's `jason update apply`
(`update_in_progress`, `install_in_progress`, or a set-up left for later), asks again every five seconds for up to ten
minutes and is never counted as a failed first start of the version; past that the window says the update is still being
finished, nothing is recorded of that start, and the next start decides; where the last refusal was not the update's own
code but counted as one because the set-up was left for later, the window says the start's own last sentence beside it. The application never ends a run; one still running after five minutes is said in the Command Line item as
taking long. A run that fails is said in that item, which offers to put it back, and it is tried again only at the next
start. Retiring an older install stops that install's runtime: where a runtime answered on your data directory before the
run and none answers after it, whatever the run reported, the application starts one at once from its own `jason`, in
Demo as in Live and after a put back too, and the item says so; a start that is refused while a runtime answers again
is said as a runtime answering, never as a failure. That runtime is your installation's, with your campaigns; the demo
goes on showing its samples.

**The start that is owed.** An install, an update or a set-up that stops your runtime leaves a note,
`<data>/run/start-owed.json`, which stands until a runtime starts on that data directory again (§9). At every start of its
own, Demo or Live, the application starts a runtime from the `jason` it carries where it finds the note standing and none
answering: after the set-up where one runs, and on its own where none does; on Linux from the deb's `jason`, or from
the AppImage's copy. The application writes no note itself and removes none: `jason` writes it, also when the application
has it stop an earlier version's runtime on your word, and the runtime's own start takes it away. A runtime you
stop yourself while the set-up runs is started again too, since one answered before the set-up and none after it. A start
that fails is in the desktop's log, and in the Demo it is tried again at the next start, through the same note.

**A missing `jason.exe` put back.** On Windows, a `jason update apply` moves its own file out of the application's folder
while the installer replaces it, into the updater's store (`%LOCALAPPDATA%\jason-desktop-updater\jason-carried\<request>\`),
with `jason.version` beside it naming the version it came from. Where the installer then installed nothing, a start of
the application that finds `resources\bundle\jason.exe` missing, and a stored file whose `jason.version` names the version
the application still is, copies that file back before anything else is started, and says so in its log. A stored file of
another version is never put back.

**The switch.** The page's top strip, right of its sidebar, carries the page's own words, and its right end is left free
for a switch: there the desktop draws its **Demo | Live** switch over the page, on the strip's colour, and nothing else. On Windows and Linux the window has no title bar of its
own: the minimize, maximize and close buttons stand at the strip's right end, the switch left of them, and the strip
moves the window. There the strip keeps the page's sentence clear of the switch and the buttons at every width: where the
window is too narrow for the long sentence the page shows its short one, and at the narrowest widths the switch is drawn
a little tighter. On macOS the window has no title bar
of its own: the page starts at the window's top edge, the window's buttons stand over the top of the page's sidebar,
whose contents start below them, and the window's top strip moves the window, up to a little way before the
Demo | Live switch. No part of the page itself moves it. Choosing **Live** writes the mode and starts the
desktop again on your own installation, as a first start without the demo would, in the Light theme a new installation
meets; **Back to Your Own Installation**, in the tray and the Jason menu or with Ctrl+Shift+L (Cmd on a Mac), does
the same. Your own installation's top bar carries the same switch, with **Demo** to come back. Where the machine set-up
is still running when the switch is chosen, the window says so and the new start waits for it at most thirty seconds, so
`jason install` is not cut off mid-write; past that the switch goes on and the set-up finishes on its own. Quit is never
held.

**What the page can reach.** Nothing outside itself. The desktop shows it in a view of its own, with Chromium's sandbox,
a session of its own kept in memory only, and no bridge of any kind to the desktop or to your computer. The page runs
sandboxed to its script alone, the frame it was built for: its origin is opaque, so it shares nothing with any other
page and sets no cookie, and what it keeps is held in memory only. The view loads the
page's own file and nothing else: every other request the page makes, to the network, to a file or to this computer, is
refused, and a link, a form, a pop-up, a download and any other way to leave the page are refused too; a move to a blank
page, which nothing is asked about, is undone by loading the page again. No host name is resolved for it, or for anything
else of the desktop in Demo, so it cannot even ask your network's name server about one. Every permission it asks for is
denied: the camera, the microphone, your location, notifications, reading the clipboard, the screen and any device. Its
content policy lets it run only the script and the styles written inside it, with the fonts and the pictures it carries.
What you type into it stays in it. A file you drop onto it can be read by the page's script, which can send it nowhere.

**The repository's address.** The page's note says where Jason's code is, github.com/reply-team/jason-ai, and in the
desktop's window that address is drawn as a link, in the colour of the page's own links. Click it, or press Enter on it,
and the desktop opens https://github.com/reply-team/jason-ai in your browser. The page itself still reaches nothing and
opens no window: the link is the desktop's own, added to the page as it is shown, and the window refuses the page's
navigation to the address as it refuses every other, then opens that one address, compared whole, only within a second
of your own click or Enter in the page and at most once in two seconds, so the page cannot open it by itself. Said
plainly: the link opens only right after a click or Enter of yours in the demo, so any real click or Enter in the page
gives the page one second in which that one address may open, at most one tab per act. Any other
address, the same one with a path, a query, a fragment or another scheme included, opens nothing.

**What is not in the demo.** The demo has no chat, no Connect and no Open in, and the Jason menu and the
tray offer no update, no start of the runtime at logon, no `jason` command on the PATH, no Uninstall Jason… and no Remove
What Jason Placed:
each belongs to your own installation, which **Live** opens. The page is drawn in the light theme it was built in,
whatever you chose in Appearance.

**An earlier version's demo.** Up to version 0.44 the demo was a second installation of Jason on invented people, with a
data directory and a harness root of its own beside yours (`~/.jason-demo` and `~/Jason-demo`). This version neither
starts nor touches them. An update, the installer and the uninstaller still stop a runtime such a demo left running,
and the one uninstall still takes the two folders off (see Taking it off, below);
nothing else reads them, and they can be deleted by hand once nothing runs from them.

## Connect

- **Agent hosts.** The cards detect the agent hosts (Claude Code, Codex, Gemini CLI, Antigravity CLI, Cursor CLI and GitHub Copilot CLI), `reply` and `node`. A missing program is named as not found. Claude Code,
  Codex and the Reply CLI have an **Install** button where `npm` is present, which installs the program with it; where `npm` is
  missing the card says to install Node.js from nodejs.org, which brings it, then to quit Jason and open it again. The other
  hosts are only named: each is installed by its own instructions. A missing program is never installed
  without a click; an installed Reply CLI older than the one Jason needs is updated at a start (below, Reply). Node itself is
  never installed. The desktop never signs in to a host: sign in once by running the host in a terminal, and the chat uses that
  sign-in; a host that does not drive the chat, Gemini CLI say, runs campaign work alone, and that work uses it.
  Under Claude Code and Codex, Connect names the MCP servers set up in your own settings for each: Claude Code's user
  servers and the servers of Codex's config.toml. They work when you open Jason in that program from Open in, where it
  runs with your own settings, and in the chat in Full access, which loads them on either program as a terminal
  does; the chat's other modes run without them, and so does a turn on a provider's key, which runs with Jason
  Desktop's own folder for the program. Servers of the folder Open in opens, of a plugin, and claude.ai connectors or
  ChatGPT apps are not listed here and work there all the same.
  Under the host the agents' roles run on by default, Connect says so in one line, with the profile's name: "Your agents'
  roles run on Claude Code, by the execution profile claude-code." It is said where the default profile the runtime
  answers in force is an enabled profile on Claude Code or Codex and the chat can use that host here, found and at its
  version floor, whoever made the profile, and nowhere else; that card is marked **In use**.
  **Use**, on the card of Claude Code or Codex when it is found, at its version floor and not in use (never on a model
  key, which runs no role), puts the agents' roles on that program by default. It names an enabled execution profile on
  that host the default with `jason profile set-default`, which you could type yourself: the desktop's own
  (`claude-code` or `codex`) first, else the only one there is. Where there is none, one is made the way the desktop
  makes the first one, with `jason profile create`; where several are there and none is the desktop's own, Use names them
  and leaves the choice to `jason profile set-default <name>`, and it never makes a profile over one of the same name that
  is disabled or runs another program. The card then reads the default the runtime answers in force again and draws that,
  so a default a `JASON_` variable sets, or a Roles section of the settings file the runtime refuses, keeps the card as it
  was and the refusal is said in the runtime's own words. Use changes only the default: a work item, a campaign or a role
  that names a profile keeps it, work already running finishes on the program it started on, the chat is not touched (each
  chat's program is chosen in its own model menu, and a new chat starts as before), and neither is the host Open in
  starts a session of your own on (`agent.interactive_host`).
- **AI provider keys.** Anthropic and OpenAI keys, and the Anthropic-compatible providers DeepSeek, Kimi, GLM and
  MiniMax, which run through Claude Code with a token and a base address (GLM's default models are `glm-5.3` and
  `glm-5.3-flash`, MiniMax's `MiniMax-M3.1-Flash`). A key is kept by the operating system's store, reaches the host's
  process environment and nothing else (`CODEX_API_KEY` for Codex), but for the commands a Claude Code turn runs on
  Linux (below, "On Linux it does"), and is never written in the clear, to a file of Jason's or anywhere else, but on
  Linux where a command the agent runs prints it: the host's transcript then keeps what the command printed. The file
  `provider-keys` holds it encrypted by the operating system. A turn on
  a key runs its host with a configuration folder of the desktop's own, holding no claude.ai login and no saved Codex
  login, and without the variables that name another credential, a profile or a federation: the design is that a key the
  host does not take fails the turn instead of running it on your own plan, as built and not yet seen with a real host.
  A refused key ends the turn at once with a sentence naming the provider's card in Connect (OpenAI's key, run through
  Codex, ends it with Codex's own words), and on a turn on a key the exact key is replaced by `[key]` in every line of text and every
  step the host says, and a host's error text also loses the key's first six and last four characters and any token
  shaped as a provider's key, before the page shows it or the conversation keeps it.
- **The model list.** A chat's model menu starts with "Default (recommended)", which passes no model, so the host chooses
  and a new chat starts there. Claude Code's entries follow with a name to read each ("Opus (latest)", "Sonnet (latest)"),
  while the alias is what the host is given and the version it stands for is the provider's to move. Codex's list is
  asked of Codex at most once a day; Claude Code documents no way to list its models without a turn, so its list is the
  desktop's own. A chat that chose a model before keeps it.
- **Reply.** A Reply account is one profile of the Reply CLI, named exactly as the Reply CLI names it, `default`
  included. The Reply accounts are every profile the Reply CLI holds and every profile a route to Jason's Reply plugin
  names, global or a campaign's; the Accounts screen draws the Reply section, then one card for each Reply account, the
  default first. A card's head reads "Reply account" and its name in quotes, exactly as the Reply CLI names it, then its
  marks, and at the head's right, in the same place on every card, one status: **Ready** (signed in and bound to a team,
  whatever of its mailboxes and LinkedIn accounts could not be read), **Choose a team**, **Your answer needed** (a
  change of its sign-in waits for Keep it or Sign out), **Not signed in**, **Signing in…** (while a sign-in or a key
  runs on that card) or **Could not be read** (its sign-in could not be read, it is signed in and bound to no team
  with none to choose, as where its teams could not be read, or who signed in since the note could not be read). "Signed
  in" alone is never a card's status, and the act a
  status waits for is the card's main button: Sign in with Reply, Choose, Keep it. No name on a card is set in a code
  font. Where its profile points at another Reply than production, an address set on the profile other than the one the
  Reply CLI ships with, `https://api.reply.io`, however it is written (`reply profile show`, which asks Reply nothing),
  a small mark
  beside the name says so, here and on the one card outside the Accounts screen: its hint, shown under the pointer and
  under the keyboard's focus alike, says it is not Reply's production and gives that address. A profile on production
  shows nothing, and where that could not be read nothing is said of it. A Reply account has no team of its own in
  Jason: the team is its profile's, pinned in the Reply CLI, so a second team is a second Reply account, a profile
  pinned to that team. Everything on a card is read and done as its profile: the Reply CLI runs with the card's
  `--profile` alone, which is how Jason's Reply plugin runs a route that names no team, and is never handed
  `REPLY_PROFILE`, `REPLY_API_KEY`, `REPLY_TEAM_ID` or `REPLY_CONFIG_DIR`, so neither the profile a terminal's `reply`
  is set to nor Jason Desktop's own environment decides what a card shows. What the desktop tells Reply about itself is
  one label in the User-Agent of `reply`'s requests and nothing else: `jason-harness/<the bundle's version>`. Jason
  keeps no list of the Reply accounts: they are read again at each look, and where the Reply CLI's profiles could not be
  read, no card is drawn and the Reply section says so ("The Reply accounts could not be read."). **Check again**, an
  icon at the top of the Reply section whose hint, under the pointer and under the keyboard's focus, says it reads the
  Reply accounts again, reads them at once; the one Reply card outside the Accounts screen carries the same icon at its
  top, and no card has one of its own. Jason takes the computer to have one Reply CLI configuration; a runtime started
  with another `XDG_CONFIG_HOME` than Jason Desktop's would read other profiles and sign-ins than the cards show.
  A card that is not signed in signs its own profile in, with **Sign in with Reply** (`reply auth login`) or with a key
  on standard input that only the Reply CLI keeps (**Use key**); a profile only a route names is made in the Reply CLI
  first (`reply profile add`), and a profile the Reply CLI holds never is. From reply-cli 0.25.0, which Jason needs, a
  browser's sign-in shows Reply's sign-in form every time, even where the browser is signed in to Reply already, so a
  second Reply account signed in from it is whoever you name there; and a sign-in clears the profile's team pin where the
  new sign-in cannot use that team, which Jason Desktop's log says. From the click on Sign in with Reply, its card offers
  **Cancel** in that act's place, the one act on. A sign-in still waiting its turn behind another of Jason Desktop's
  changes ends with nothing run and no browser opened; one under way, Jason Desktop stops the Reply CLI's `auth login`,
  as it would at the sign-in's limit of five minutes, waits for it to end, and reads the Reply account as it stands, so a
  sign-in the browser finished as you cancelled is a sign-in as any, and one it did not leaves the card as it was, with
  nothing said; the log says the sign-in was cancelled. A key's sign-in waits on no browser and offers no Cancel. A
  signed-in card offers neither: another
  login is another Reply account, or a sign-out first, and Jason Desktop refuses a sign-in for a Reply account the Reply
  CLI says is signed in, as a window of an earlier version may still ask. A sign-in or a key that is refused is said on
  the card it was asked on, in Jason Desktop's sentence, then the reason the Reply CLI gives, until your next act or a
  look that shows that Reply account's sign-in changed. A sign-in a card could not read is said on it ("The Reply
  sign-in could not be read."), in place of the sign-in, and the card's status is Could not be read: a card's status is
  Not signed in only where the Reply CLI answers that the profile holds no credential, or does not hold the profile.
  Such a card offers no sign-in and no key, since either would replace a sign-in it cannot see, and Jason Desktop
  refuses a sign-in for a Reply account
  whose sign-in the Reply CLI, asked just before, could not say ("This Reply account's sign-in could not be read, so
  nobody was signed in: check again.").
  Every signed-in Reply account is bound to one Reply team, which its profile pins in the Reply CLI, and its card shows
  the sign-in as two short rows, **Login** (ada@example.com) and **Team** (Sales (Acme)): the team by the name Reply
  gives it, never by a number, then in brackets the organization it belongs to. Where Reply gives the team no name, the
  card shows no Team row; only where the teams could not be read and no name is known does the Team row say that its
  name could not be read. A key acts in its own team, whatever team is pinned: the team Reply named it in
  when it signed in, as the Reply CLI keeps it. A sign-in bound to none of its own teams, whether its profile pins none
  or pins a team the sign-in does not act in, is bound as a first sign-in is: one that acts in one team, as a key always
  does, is bound to it at the look that finds it (`reply team use`), with no question, since it may have two tomorrow,
  and Jason Desktop's log says so; one that can act in several is one Reply will not list: its status is Choose a team,
  it says so and shows the teams by their names in place of its mailboxes and LinkedIn accounts, and **Choose**, the
  card's main act, pins that team on the profile, with no question, since nothing is lost by it; a Choose for a Reply
  account bound already is refused. A ready card whose login is in more than one team, a browser's sign-in, offers
  **Change team** among its acts: its dialog lists the login's teams by name, the organization after each as Reply names
  it there (`reply auth whoami --team-id <id>`, which pins nothing), or that it could not be read where Reply's answer
  there could not be, the current one marked, and says that campaigns sending through this Reply account will send in
  the team you pick from now on, except those whose route names a team of its own, which keep sending in that team; a
  pick pins that team on the profile (`reply team use`) with no question, and Jason
  Desktop notes it as the Reply account's at once, so no change is said and the Team row names it. Where Reply then
  names another login in that team than the one noted, as after a sign-in in a terminal meanwhile, the team stays
  changed but nothing is noted: Jason Desktop says so, and the card says the change as a change. Where the note cannot
  be written, the move is said done with a warning that the card may ask whether to keep it. A key's sign-in acts in the
  key's own team and offers no Change team. To know where to offer it, a look reads each bound browser's sign-in's teams
  once in a run of Jason Desktop, and again at the next look where that read failed. Where the Reply CLI
  holds no login for a sign-in, as for a browser's sign-in of a login in several teams, the card shows no Login row,
  and once it has a team Jason Desktop asks the Reply CLI who it is; where that could not be read, the card says so
  ("The login of this sign-in could not be read."). The team's name is the one Reply's list of the sign-in's teams gives
  (`reply team list`), the name it was offered
  under. The organization the team belongs to, and a team's name that list gives none for, come from what Reply says of
  the sign-in (`reply auth whoami`, which prints Reply's answer as it comes), and are remembered with the team. Jason
  Desktop asks that after a sign-in, at every look until the sign-in is answered (a look while a notice waits is one),
  since who it is must be known anyway; and with no sign-in since, once in a run of Jason Desktop for a team whose
  organization the note does not hold, or for a sign-in the Reply CLI does not name, which nothing else could give away.
  Reply is asked in the team the sign-in works in, or, where Jason Desktop binds it, once that team is pinned, as at
  **Choose**. The organization follows the team in brackets wherever a team is named to you: in the Team row, in a
  notice of a change and in who a card was last signed in as; the teams to choose from show their names alone. A team
  outside an organization, of an organization Reply gives no name, or on a Reply whose answer does not carry the
  organization, stands alone, and nothing is said of it. The organization decides nothing: no notice says that an
  organization or a team was renamed, and it is never logged. Jason Desktop notes, for each Reply account, the login and
  Reply's id of its user in that team, and the team it last saw there, with the team's name and organization as Reply
  last named them, and beside them the Reply CLI's own record of the sign-in as it stood then (the address and the id it
  kept when you signed in, or that it kept none), in a file of its own (`<data>/desktop/reply-account-notes.json`,
  below): at the look that finds the account signed in and bound with nothing noted, or reads of the noted sign-in what
  the note does not hold, at **Choose** and at **Keep it**. Remove takes the note away, and a look begun before it does
  not write it back. The note is never used to tell which Reply accounts there are. A card that is not signed in says
  who it was last signed in as. With no sign-in since, nothing is taken to have changed: a look that finds the noted
  record and the noted pinned team in the Reply CLI's own files asks Reply for no teams but for a team's name the note
  never read, and, once in a run (again after a read that failed), to know whether to offer Change team, and names the
  team from the note. A sign-in is
  one made on the card (the browser decides who signs in),
  one made in a terminal that the Reply CLI's files show by another record or another pinned team, or one Reply gives
  away by refusing the Reply account's own read because the sign-in cannot act in its pinned team, or by naming another
  login than the noted one when Jason Desktop asks who the sign-in is. Like is compared with like: the Reply CLI keeps
  the user Reply gave it when you signed in, the seat of the team pinned then under that day's address, for good, while
  Reply, asked now, names the seat of the team pinned now under today's address, so Jason Desktop holds the Reply CLI's
  record only against the record it noted and Reply's answer only against the login it noted, and a Reply account is,
  on its card and in the note, who Reply says it is wherever Reply answered. A login is your Reply sign-in, by its
  address. Reply gives a login one user id in each of its teams, so two sign-ins are the same login where their address
  is the same in any letter case, as Reply reads an address, whatever the team and the id, or where Reply's id is the
  same under another address, as after you changed the address at Reply: then the card and the note take the new
  address, and nothing is said. Another address and another id is another login.
  After a sign-in the teams are read and the Reply account is checked against the note.
  The same login, still in the noted team, is said nothing of, and a pin cleared, or set to a team it does not act in,
  is put back. Another login: the card says what the Reply account was and who it is now, and that campaigns sending
  through it now send as the new one. The same login, no longer in the noted team: the card says that the Reply account
  was in that team and that this sign-in can no longer
  work in it. A sign-in the Reply CLI does not name, with no pinned team it acts in to be named in, as a browser's
  sign-in under the old login's pin: Jason Desktop asks Reply who it is in one of the sign-in's own teams (`reply auth
  whoami --team-id <id>`), which pins nothing, and the card says what that answer shows, another login or the same one;
  only where its teams or that answer could not be read does it say what the Reply account was, and that who is signed
  in now could not be read, its status Could not be read, with **Sign out** and no **Keep it**, since nothing is bound to
  a login nobody named, and Jason Desktop refuses a Keep it there. For these three the card shows no team, and Reply is
  asked for none of its mailboxes and LinkedIn accounts, until you answer. The same login in another of its teams: the
  card says the Reply account's team changed, that campaigns sending through it now send in the new team, except those
  whose route names a team of its own, and lists it as it now is. Each offers **Keep it** and **Sign out**, but one
  whose new login could not be read, which offers Sign
  out alone; Sign out keeps the note, so the card then says who it was. Until
  you answer, the card offers nothing to do in the Reply account, and Jason Desktop refuses a connect, an act on a
  mailbox or a LinkedIn account, a **Choose** and a **Change team** for it ("The sign-in of this Reply account changed:
  keep it or sign it
  out on its card first, so nothing was changed."). **Keep it** makes the Reply account as it now is the noted one,
  where it is in another of its teams; otherwise its team is picked afresh: Jason Desktop no longer takes the pin its
  profile holds for the Reply account's team, even where the new sign-in acts in it, one team is bound by itself, and
  several are offered with **Choose**, which writes over that pin; the Reply account is noted once it is bound. Until
  you answer, the card says it at every look. Keep it runs nothing in the Reply CLI, so until a team is chosen the pin
  still stands there, and a route that names no team still sends in that team where the new sign-in acts in it: the card
  says so ("Until you choose one, campaigns sending through this Reply account still send in Sales, the team it was
  pinned to, except those whose route names a team of its own."), and so do the chat's accounts card and its first
  paragraph.
  Where the teams could not be read, nothing is rebound: the card says so ("The teams of this sign-in could not be
  read."), its other reads standing. Nothing prevents such a change: the Reply CLI is yours.
  A signed-in card lists its Reply account's mailboxes and LinkedIn accounts, each channel read on its own, so a Reply
  account without LinkedIn still shows its mailboxes. A channel that Reply account's plan or role does not have says so
  ("This Reply account has no LinkedIn."), and one that could not be read says that; what the other channel lists stays
  in every case. A channel that was read and holds no mailbox or LinkedIn account and no link
  still waiting shows no line: the card says what it could not read, never that a channel is empty. The list is read
  again when the window takes the focus back, at most once in 30 seconds.
  **Connect a mailbox or LinkedIn** offers Gmail, Outlook and LinkedIn (a channel the Reply account does not have is not
  offered). A mailbox row offers **Limits** (its daily limit), **Unblock** (sending again after its provider stopped it)
  and **Delete**; a LinkedIn row **Pause** when it is enabled, **Resume** when it is disabled, neither at its daily
  limit, and **Delete**; and a row that is not in a good state **Reconnect**. A connect or a reconnect makes a link to
  Reply's own page, which needs no Reply sign-in: the desktop opens it here, in this computer's browser, or, where you
  tick **Copy a new link to hand on**, puts it on the clipboard for you to send to whoever owns the mailbox or the
  LinkedIn account. They sign in to Google, Microsoft or LinkedIn there with their own credentials, so a password never
  passes through Jason. Only a link that expires and connects one mailbox or LinkedIn account is copied. The desktop
  keeps the link nowhere, and the card says only that it was opened or copied and until when it connects a mailbox or a
  LinkedIn account. A limit's change, a pause, a resume, an unblock and a delete ask you first in a box of the desktop's
  own that names the mailbox or the LinkedIn account; with no window to ask in, or once the window is hidden or closed,
  it does not act. Where Reply does not make a link for one mailbox, the card says the Reply CLI answered
  `email_link.not_available`, and offers nothing else. Where sequences use a LinkedIn account, its delete is refused,
  and **Delete anyway** asks again in a box of its own. A signed-out LinkedIn account offers **Reconnect**, and no pause
  or resume until it is reconnected. An answer that leaves the state unknown reads the list again and shows what is;
  nothing is repeated by itself. The card lists the links made and not used yet under their channel, with Waiting or
  Expired and their expiry; such a link is not shown again, so connecting the mailbox or LinkedIn account again makes a
  new one. They are read for each channel whose mailboxes or LinkedIn accounts were listed, and a read of them that
  fails says so ("Email links still waiting could not be read."); what the channel lists stays. A Reply that issues no
  such links, or a plan or role that does not include them, shows no line. Finishing a
  connection happens on Reply's side, so the card learns of it by **Check now**, **Check again** or a focus. Other
  mailboxes (SMTP/IMAP), signatures and a LinkedIn account's limits are set in Reply, which the window links to.
  One Reply account is the default, marked **Used for campaigns**: the one the global default route names, the route a
  campaign's work falls back to last. Every other global route to Jason's Reply plugin marks the card of the Reply
  account it names, at most once a channel: every route of one channel's work, by its channel or, as LinkedIn
  invitations, by its nature, as one **Used for email** or **Used for LinkedIn**; a route of messages, replies or the
  list of mailboxes and LinkedIn accounts that names no channel as the mark of each channel no other route to Reply of
  that work's own channel takes; every route of other work as one **Used for other work**, but on the default's card,
  which carries that work already. Each mark's hint, under the pointer and under the keyboard's focus, says it in a
  sentence ("Agents with no route of their own use this Reply account for LinkedIn."), the hint of Used for other work
  naming that work in words ("… use this Reply account for finding people and running campaigns."); no operation's name
  shows on a card. Where the routes could not be read,
  the cards stay, none is marked and none offers Make default, and the Reply section says so ("Which Reply account is
  the default could not be read."). Jason Desktop makes a default only where Jason has none, and never replaces one: a
  campaign with no route of its own
  follows the default at every step, so another default would carry running campaigns with it, and whoever means that
  does it with `jason route set --global`. Where no default is set, the first sign-in on a card makes that Reply account
  the default, and a card whose status is Ready offers **Make default** among its acts until one is: never a card that
  is not signed in, whose first sign-in makes it the default by itself, nor one that waits for a team or an answer.
  Meanwhile, while no Reply account is signed in, the first card says "The first Reply account you sign in is the one
  campaigns send through."; while one is signed in and none is the default, the Reply section says "Campaigns have no
  Reply account to send through yet. Make one of these the default.", and the one Reply card outside the Accounts screen
  ends "Make it the default." where its own account offers Make default, and otherwise says "Campaigns have no Reply
  account to send through yet: make one the default on Accounts." A Make default that finds a default set, at its click
  or once it has placed the plugin, changes nothing and says so, and so
  does a sign-in, whatever that default's plugin or binding. The runtime writes the route (`jason route set --global`,
  by the Reply account's profile, journaled as yours, with a reason that tells a click on Make default from a default
  made at a sign-in) and refuses it, and the card says why, for a profile name the settings file cannot hold as written.
  Nothing is installed and no route is written without your click: Jason's Reply plugin, its grant of the `reply`
  program and the first default appear at that first sign-in, or at Make default. Each places only what `jason plugin
  list` shows missing of the plugin and its grant, so where both are there it fetches nothing and leaves the settings
  file to the runtime; a plugin listed and not valid, as after a Reply CLI installed or updated outside Jason Desktop,
  is loaded again. A placing that fails is said in Jason Desktop's sentence, then the refusing program's reason. Every
  other route, a campaign's own or an operation's, is `jason route set`'s, and no card makes one. No card on the
  Accounts screen, nor the one Reply card outside it, says who uses a Reply account: which Reply account a campaign
  sends through is its routes', which `jason route resolve` answers.
  A route to Jason's Reply plugin that names no profile acts as whichever profile the Reply CLI is set to when it runs,
  as the plugin runs it. Its Reply account is that profile's at each look: where the global default is such a route, the
  card of the Reply CLI's current profile carries the Used for campaigns mark, whichever profile a `reply profile use`
  in a terminal sets. A route that names a Reply team sends in that team; the window shows it as the Reply account of its
  profile, or of the current profile where it names none, and nothing of the team, but where such a route is the global
  default and its team is not the one that Reply account is bound to, nothing says that Jason uses that sign-in. Both
  keep working as they are, and every route Jason Desktop writes names its profile and no team.
  Wherever the Reply accounts were read, the Reply section offers **Add Reply account**: a name, and the profile made in
  the Reply CLI under exactly that name (`reply profile add -- <name>`), with nothing of a Reply account's own, which
  the CLI would pin on it; its card appears at once, not signed in. A name that is empty, longer than the 64 characters
  a route's binding holds, begins with a hyphen, holds a control character or a line break, is `default`, or is one the
  Reply CLI holds, asked again just before, is refused under the field, and nothing is made: the Reply CLI would replace
  that profile's settings without a word. A signed-in card offers **Sign out**, in its notice while a change waits, and
  a card whose profile the Reply CLI holds offers **Remove**, but not on `default`, nor on the Reply CLI's current
  profile while a route to Jason's Reply plugin names no profile, or while the routes could not be read, so one might:
  removing that profile would make `default` the current one, and such a route would send as another login. Each asks
  first in a box of Jason Desktop's own that names the Reply account and says that it is done in the Reply CLI itself,
  so `reply` in a terminal loses the sign-in, or the profile and its sign-in, too, and, where a route names the Reply
  account, that campaigns sending through it stop; a removed Reply account a route names keeps its card, not signed in.
  They run `reply --profile <name> auth logout` and `reply profile delete --yes -- <name>`, and change no route. From
  reply-cli 0.24.0 a sign-out first asks Reply's sign-in server to end a browser's sign-in, then removes it from this
  computer. Where that server does not confirm it, unreachable or answering otherwise, the Reply CLI removes the
  sign-in from this computer all the same, and the card says Done with one more sentence: "Signed out on this
  computer, but Reply did not confirm that the sign-in ended, so it may still be valid there." It stays until **Close**,
  until a sign-in on that card, until any card asks Sign out, Remove, Choose, Make default, Keep it or an act on a
  mailbox or a LinkedIn account, or until the card goes; a sign-in on another card leaves it. A **Close** pressed while
  the card still says it is signing out does not drop it: the sentence opens on that card once the answer comes, where
  the card is still shown for that Reply account. Sign out is given 90 seconds, the time the Reply CLI may wait itself
  for another `reply` and for Reply's sign-in server. A refusal
  is said on the card in Jason Desktop's sentence, then the reason the Reply CLI gives; a pick Reply refuses, in Jason
  Desktop's sentence alone, which names no team. Any other finished act's panel on a card, its Done, a link opened or
  copied, a refusal and what it offers, closes once a look shows that card's Reply account changed under it: another
  sign-in or login, another team, or a change to answer; a look that changes nothing of it, or changes another card,
  leaves it. The acts on a Reply account, these, its sign-ins, Choose, Change team, Make default,
  Keep it and the acts on its mailboxes and LinkedIn accounts, run one at a time: one asked while another runs is
  refused, and the cards' acts are off meanwhile.
  The acts that run the Reply CLI are offered only from the Reply CLI that has them. Below that version the Reply
  section says to update the Reply CLI and offers **Update**, where npm is there to update it with; a Reply CLI whose
  version could not be read is said as that ("The Reply CLI's version could not be read.") with its own icon, named
  **Check the Reply CLI's version again**, never as one below it. In both cases no Reply account is drawn, nor where the
  Reply CLI is not found, since only the Reply CLI can read one. An update, and an install, has the runtime read its
  plugins again, so the Reply plugin
  takes the new
  CLI at once; that reload, like any reload of plugins, also takes up what was edited by hand since the last one:
  routes, grants and packages.
  Jason Desktop makes that update of an installed Reply CLI by itself when it starts, in Live and never in the Demo: in
  the background, once the runtime is up and the machine set-up has ended, with the npm line Update runs, where the
  version could be read and is below the one Jason needs and npm is there. It runs only while no plugin that runs the
  Reply CLI is at work: where the runtime holds one as valid, Reply's or another, or does not say, nothing is run and no
  try is used up. It tries once for each version Jason comes to need; after that the click is yours, and it is never
  held back.
  The Reply section says what came of it, in that run of the application only: that it was updated, that it could not
  be, with one line of what npm printed, or that the one in use is still the old one, which was installed another way
  and is updated that way. Where the Reply CLI is not found, the Reply section says so and offers **Install**; a missing
  Reply CLI is never installed without a click: where npm is missing too, the Reply section says so and where Node.js,
  which brings npm, comes from.
  `Update:CheckEnabled` set to `false` turns this update off, as Jason Desktop reads it when it starts: in the
  installation's settings file or in Jason Desktop's own environment, as `JASON_Update__CheckEnabled`; `false` in either
  turns it off, whatever the other says. A variable set only for a runtime started elsewhere is not seen by it. A
  settings file that Jason Desktop cannot parse, one with comments or trailing commas, which the runtime reads, among
  them, runs no update and uses up no try.
  Outside the Accounts screen the window draws one Reply card, the default Reply account's, or the profile `default`'s
  where no Reply account is the default, drawn by the same code as the Accounts screen's cards and acting through the
  same acts: on the Connect panel, and inside the chat of a draft campaign while no Reply account is the default, the
  default is not signed in, or Jason's Reply plugin is not valid. It is an offer, so it is hidden only where the runtime
  says the campaign's enrolment is routed to a plugin other than Reply (the window asks `route.resolve` for
  `campaign.enroll`, which applies the campaign's own route, its default, the global override and the global default).
  Where the route is Reply, where no route exists yet (a sign-in or Make default writes the first one) and where the
  route cannot be read, the card shows; nothing shows while it is being read, and a campaign that is already running
  shows none. **Not now** hides it for that chat until the window is closed.
  The chat's own **Accounts** card shows the default Reply account's mailboxes and LinkedIn accounts ([Cards in the
  chat](#cards-in-the-chat)). The notification channels as the runtime reports them are in Settings, under
  Notifications; see [ui.md](ui.md#notifications-in-settings).
- **Plugins.** The card points to the Plugins page, where every plugin is set up, the notification channels among them;
  Connect writes no plugin's settings. The settings and grants the cards of Jason Desktop 0.52 and earlier wrote for
  Slack, Telegram, ntfy and the journal forwarder carry over, since the keys they wrote are the ones those plugins'
  manifests declare: Slack, Telegram and ntfy read as set up there. The journal forwarder's journal kinds, which no card
  granted, are granted on its page; until then it reads as needing them.

## Plugins

**Plugins** is a screen of the console's sidebar, after Accounts, where a plugin is set up from its installation to a
working channel; [ui.md](ui.md#plugins) says what each part of it shows. It is one list, with a search and six filters
above it, of the plugins installed here, each with one state word (**Needs setup**, **Cannot deliver**, **Unavailable**,
**Off**, **Working**), of what the release publishes and is not installed yet, with **Install**, and of what the catalog
says is coming soon, in fixed groups, those that wait on you first; every installed row has **Remove**. Beside the search, **Find a plugin in a new chat** makes the chat for picking a
plugin, where Jason Desktop takes one ([Conversations](#conversations)). A plugin's own page takes a person through its
**Settings**, the **Access** it asks for, for a notification plugin its channel and a **Check** with a test
notification, and for a subscriber what it writes.

Every act on it is a command a person or an agent could type, and none is the desktop's own; the table maps the main
ones, and a subscriber's history and re-sending are in [ui.md](ui.md#plugins):

| On the page | The command |
|---|---|
| **Install**, **Update**, **Update all**, **Remove** | `jason plugin install <id>`, `jason plugin update [<id>]`, `jason plugin remove <id>` |
| the rows not installed and coming soon, and their descriptions | `jason plugin search` and `jason plugin info <id>` |
| **Save**, **Replace**, **Clear** on a setting | `jason plugin set-config <id> <key>` and `jason plugin unset-config <id> <key>` |
| **Allow**, **Take back**, **Allow all**, **Take back all** | `jason plugin grant` and `jason plugin revoke`, the last two for `*` and for each kind allowed by itself |
| **Allow a host of your own**, where the manifest says `any_granted_host` | `jason plugin grant <id> --http <host>`, the host as typed |
| **History**, **Send earlier facts** on a subscriber | `jason subscription runs` and `jason subscription rewind --since` |
| **Reload** | `jason plugin reload` |
| **Name it as a channel** and **Change** on a named one, the channel's switch, **Send a test** | `jason notification name`, `enable` or `disable`, and `test` |

Only the package acts and the catalog reads are run by the desktop, since placing a package is the command line's and no
operation of the runtime's: the page asks it to run its own `jason` for them, install and update from the release feed its settings name, and
install, update and remove one at a time with every other change it makes to the installation; the catalog reads wait
on nothing. Every other act is the runtime's, asked over the Runtime API
in the paired person's name, as the command names who acts. Only a package the release publishes is offered to install,
and a refusal is said in the command's own words. Removing asks first, and the package's settings, grants and channel
stay in the settings file, as the command leaves them.

The window writes no plugin's setting itself (the Reply account's card writes one grant, above): a value you type reaches the settings file only through the runtime, which
writes it and loads the plugins again in the same act, and a secret is never shown again once saved. A setting saved on
the page, a secret among them, is written to the settings file, `settings.json`; a secret that is to stay out of that
file is given as a variable of the runtime's environment instead ([plugins.md](plugins.md#hostconfig)). What you did by
hand keeps working, since the page and the commands read and write the same file.

## The chat

A person talks to an agent host that runs on their own machine, and the host works the installation through the same
`jason` command a person types. The person's words go to the host on standard input, never on its command line.

### Hosts

Claude Code and Codex drive the chat. Gemini CLI, Antigravity CLI, Cursor CLI and GitHub Copilot CLI are listed as "runs
campaign work, not the chat yet" and are never substituted for the one you chose; the key providers above run through
Claude Code.

- **Claude Code's floor is 2.1.257.** The desktop reads `claude --version` at each listing of the hosts and before each
  turn, never remembers it, and treats a version it cannot read as below the floor. Below it, the host is listed with a
  sentence that names the version found, the floor and how to update, it cannot be chosen, and a turn sent to it is
  refused before the host starts, a key provider's turn on it included. The reason is one setting: a turn in Plan only,
  and in Ask first and Auto-edit on a Claude Code older than 2.1.322, carries
  `permissions.blockReadsOutsideWorkingDirectories`. Where it stands, a file tool outside the folders the chat works
  in is refused by Claude Code itself, with no card. Below 2.1.322, in Ask first and Auto-edit, a command that reads
  such a path asks you first; in Plan only it is refused, as any shell command is.
  A Claude Code older than 2.1.257 skips a key it does not know without a word.
  From 2.1.285 on a turn that does not run in Full access also passes `--no-chrome`, the first version whose changelog
  names the flag; below it that turn's settings alone keep the browser out.
- **In Full access on your own Claude Code sign-in the chat loads your own Claude Code configuration: your skills,
  hooks, MCP servers and rules; on a provider's key set in Jason, and in the other modes, it does not.** A turn that runs in Full access uses them as a terminal does, with your claude.ai
  connectors, the browser integration and the commands your skills run. The chat names Full access to Claude Code every
  time, so your `defaultMode` never decides the mode; your deny and ask rules still work, an ask being a card, and your
  hooks run beside Jason's check, which still sees every tool the AI asks for; a hook of yours that rewrites a tool's
  input is your configuration acting. Your hooks run in a Full access turn even where your `disableAllHooks` switches
  them off, since Jason's check is one of them, and an HTTP hook of yours runs there only where your own
  `allowedHttpHookUrls` names its address. A hook or a rule that a Full access turn leaves in your Claude Code
  configuration acts in every later Full access turn, and in your own terminal. A PATH set under `env` in your own
  Claude Code settings does not apply in the chat; the chat runs with the PATH Jason Desktop started with, Jason's own
  folder first. Nor does a value there of another variable Jason Desktop sets for the turn; your other variables there
  apply. Your configuration comes from where your own Claude Code keeps it: Jason puts the chat's own folder back as it placed it before each turn, a `.mcp.json` there included,
  and touches no other. A turn of a Full access chat that Jason starts in Ask first (see Full access) loads none of it,
  and neither does a Full access turn on a provider's key set in Jason: it runs sealed as the other modes do, with Jason
  Desktop's own Claude Code folder.
- **Codex's floor is 0.122.0**, read before each turn on it: a Codex turn outside Full access leaves your
  `config.toml` unread (`--ignore-user-config`, which Codex has from that version on). Below it, or with a version that
  cannot be read, the turn is refused before Codex starts, with a sentence that says to update Codex. Outside Full
  access the line under the composer says **In this mode the chat does not read your Codex config.toml; Full access
  does. A provider or profile set there is not used here; connect a key on the Connect card.** Nor are the MCP servers
  it names loaded, since Codex asks no one before such a tool runs, nor your ChatGPT apps (connectors), which every
  Codex turn turns off; its sign-in is still used. A Full access turn reads your `config.toml`, its MCP servers,
  providers and profiles with it; the connectors stay off and the search stays on the cached index, both set for the
  run. A turn on a provider's key reads Jason Desktop's own Codex folder in its place, so none of yours.
- **On Windows, a read-only Codex turn needs its elevated sandbox.** Every such turn names it
  (`windows.sandbox="elevated"`), since a command in Codex's other Windows sandbox can read the runtime's run file, and
  with it the token that lets a program act as you through Jason's API. A Full access turn runs in no sandbox, names
  none and waits on no check. Naming it does not prove it is set up, so at the first read-only turn on Codex in each
  run of the desktop the chat checks first, in the turn's own folder, saying so: **Checking Codex's sandbox… Windows may ask once for an
  administrator; answering No means chatting on Claude Code instead.** That line is Windows' alone. A command tries to open two
  files of the data directory and says only whether it could, never what is in them. One is the runtime's run file,
  which has an access list of its own; the other is the desktop's settings file, which keeps the access list the rest
  of the data directory, the database and the logs among them, inherits. It also opens Windows' own hosts file, which
  every account may read, to show that it can open a file at all. The same command runs first outside any sandbox,
  where it must open all three, then in Codex's sandbox, where it must open the hosts file and not the run file, then
  outside again, where it must open all three once more. The verdict rests on the run file alone: the elevated sandbox
  opens the settings file, as a Codex command can read the rest of the data directory on macOS and Linux too, and
  whether it did is a fact the check reports and the desktop's log records (`chat_sandbox_checked`, a word for the
  answer and one for the settings file, never a path), not a reason to refuse. What the verdict stands for, credential
  by credential: the run token is checked; the window's own pairing is absent, kept in memory only; the AI providers'
  keys are sealed by the operating system for your account, which Codex's sandbox on Windows does not run as, since it
  runs as an account of its own; a plugin's secret kept in the installation's settings,
  the live Claude turns' endpoint secrets, which open no API, and Jason's data, conversations and transcripts are
  readable, and the line under the composer says so; a browser's own pairing and the agent hosts' own sign-ins are
  outside Jason's folder and not checked. The chat runs on Codex only on exactly
  that; otherwise the turn is refused with one sentence: **Codex on Windows needs its elevated sandbox, set up once by an administrator with
  `codex sandbox setup --elevated` (https://learn.chatgpt.com/docs/windows/windows-sandbox), or chat on Claude Code.**
  A turn on the OpenAI key is refused instead with **Codex on a key cannot be checked on Windows yet: sign in to Codex,
  or chat on Claude Code.** The answer is kept for that Codex until the desktop quits. With no runtime running there is
  nothing to open, and the turn is refused until there is; the desktop writes its settings file at each start when it
  is missing, and if it is missing all the same, the turn says to restart Jason. A data
  directory whose path holds one of `, ; = % ^ & | < > !` or a quote is not checked, and Codex does not run there. The
  check reads your Codex config.toml, which the turn does not, since Codex's sandbox command cannot leave it unread. It
  is not run at the Connect card, since naming the elevated sandbox may ask for an administrator.
- **Codex in Full access acts with no questions and no sandbox.** A Full access turn runs
  `exec --json --sandbox danger-full-access`, as Codex in a terminal runs with that sandbox. Codex in `exec` never asks,
  so the turn acts as you, with your files, your network and the runtime's loopback address, and nothing of Jason's
  holds it, since Codex runs no hook of Jason's: no card, none of the refusals of the sections below, and not the
  refusal to read the runtime's run file, the desktop's settings or the turn's own settings that a Claude Code turn
  keeps in every mode. Since it reads your `config.toml`, it reads your `shell_environment_policy` too: the turn pins
  `JASON_DATA_DIR` and `JASON_CHAT_TURN` for the commands Codex runs, past an `inherit` or an exclude there, but a policy
  that keeps only names it lists (`include_only`, or an include filter) still removes them, and `PATH`, which is never
  pinned, can lose the folder of the `jason` Jason carries, so the `jason` a command runs may act on another
  installation. The line under the composer says **Full access · Codex runs commands on this computer without
  asking, with no sandbox**. Choose Ask first or Plan only for a Codex chat that should only read. An administrator's
  `requirements.toml` can forbid Codex to run with no sandbox. Codex's source reads (not seen on a real machine) that
  Codex then refuses to start the turn: the chat shows Codex's own words and after them, every time, **If these words
  say Full access is not allowed on this computer, choose Ask first for this chat, where Codex reads and proposes.**
  Only where your configuration has Codex's automatic reviewer answer its requests does Codex, by the same source,
  instead run the sandbox the requirements allow and warn that it did; the chat then says once: **Codex could not act in
  Full access here: an administrator does not allow it to run with no sandbox on this computer, so it ran in the
  sandbox they allow.** The chat keeps Full access. No event of Codex's names the sandbox a turn ran in, so a narrowing
  Codex does not warn of goes unseen.
- **Outside Full access, Codex reads and proposes.** Codex cannot ask before it acts, and the menu says so: **Reads and
  proposes. Codex cannot ask before it acts.** Auto-edit runs in Ask first on Codex. Such a turn runs
  `exec --json --sandbox read-only` and asks for nothing, so no card and no rule of the desktop applies to it. What holds,
  and what is not known: the turn runs in Codex's read-only sandbox; the `jason` it runs carries `JASON_CONFINED` and
  refuses your own acts and the installation's; whether a `jason` verb outside those reaches the runtime depends on that
  sandbox's network, which has not been seen on macOS and Linux; and on Windows the sandbox hides the run file. On Claude
  Code outside Full access the chat refuses a `reply` command it recognizes, with no card to allow it, and asks on a
  card for any other spelling of one (an escape, a variable, the package's script by its path: below), but on Codex
  nothing of the desktop refuses one: a `reply` command that only reads this computer, such as `reply auth status`, runs
  there with no card, as any command does, and answers as a terminal's `reply` would; only the chat's instructions keep
  the AI from it, by telling it to take what it says of a Reply account from Jason. Such a turn leaves your Codex
  `config.toml` unread; whether Codex's own rules that refuse a command apply to it is not known, since it has not been
  seen on a real machine. It reads the chat folder, the folders added to it and its
  skills in `.agents/skills`, and answers. It searches the web through its cached index. Its sandbox may keep `jason` from the runtime's
  loopback address, and, being read-only, it can read any file you can read, with no card: wider than the chat folder. In Jason's data directory that is the settings file,
  `config/settings.json`, and, in an installation that keeps what a person sets up in `setup/`, the roles, the plugins
  and the settings there and the plugins' secrets in `config/secrets.json`.
  While Codex is the chat's host outside Full access, on your sign-in or on the OpenAI key, the line under the composer
  says what a command can read, system by system as it was seen. On Windows, where the desktop's check has seen the elevated sandbox keep
  the run file from a command: **A Codex command can read your files, Jason's data and settings among them, a plugin's
  secret kept in settings.json too, but not the key Jason's own commands use, its run token. Codex runs it
  read-only.** On macOS and Linux, where nobody has looked, and on a desktop that does not say its system: **A Codex
  command can read your files, Jason's data and settings among them, a plugin's secret kept in settings.json too, and
  the key Jason's own commands use, its run token. Codex runs it read-only.** Neither says anything of the network or
  of acting for you, which nobody has seen. Keep a plugin's secret out of `settings.json`
  ([plugins.md](plugins.md#hostconfig)). A browser you paired keeps its token in its own profile, which a command of a
  Codex chat may read; revoke a browser you no longer use ([ui.md](ui.md#paired-pages)).

### Conversations

Each campaign has one conversation, and any number of set-up chats are about no campaign yet. An agent's conversation is
made at your first message or choice in it: opening its Chat, by a link, a reload, Back or the Agents list, makes
nothing. The window opens on Start, and a set-up chat is made when you send from it: what you send there asks for an
agent, and the AI sets one up at once. A chat the plus over **Chats** makes is a plain chat about no agent: the AI there
answers what you ask, may speak of any agent, and offers to make none; it makes one only when you ask it to.
**Find a plugin in a new chat**, on the [Plugins](#plugins) page, makes the chat for picking a plugin, which opens with a line
asking what you want Jason to work with and says "Chat · finding a plugin" at its top for as long as it is about no
agent: the AI there looks through the plugin catalog, offers a plugin that does it in
one sentence with its state, installs one only on your yes, and offers to make no agent. A Jason Desktop of an earlier
version shows no such button. A set-up chat whose turn made exactly one campaign becomes that
campaign's conversation; one that made more, or ran beside another turn, offers what it made to pick from. A
conversation is kept from its first turn, and one never sent to leaves nothing. An agent's conversation is its **Chat**
tab, the first of its tabs, under the agent's one header, which stays while you move between its tabs: its name, its
state and kind as pills, its one move, **Start** for a draft, **Pause** for an agent that runs, **Resume** for a paused
one, and **…** with the conversation's acts. The move is the agent page's own control, with the same confirmation, which
says before a start how many people the agent holds and how its messages go; it shows from the moment a set-up chat
becomes a campaign's. **…** holds the agent's folder in your file manager, named as Open in names it (**Open in File
Explorer** on Windows, **Open in Finder** on macOS, **Open in File manager** on Linux), and after it **Open Claude
Code in terminal** or **Open Codex in terminal**: a new session of that host in a terminal at the agent's folder, by the
same `jason session open` as Open in's own entry for it, the host the agent's chat runs on where it is found here, else
Claude Code, else Codex; it is not there where neither is found, nor in the demo, and opening it leaves
Open in's default as it was. The menu on the agent's row under **Agents** holds the two right after **Open**, then
**Rename**, which renames the agent itself in its row (below), **Start conversation fresh**, which begins the agent's
next turn without its memory of the conversation and keeps what is shown, and **Remove conversation**, which deletes the conversation's record from this
computer after one question, saying that the agent stays as it is and, for a conversation with a folder of its own, that
the folder is kept seven days and where, that on Windows a program that has it open keeps it where it is until a later
start of Jason Desktop moves it, and that on macOS and Linux a terminal open in it follows it there; the host keeps its
own transcript. A set-up chat has the same acts in its own bar, as **Rename**, **Start fresh** and **Remove**.

**Rename** in an agent's row menu, and **Rename conversation** in a chat's under **Chats**, make the row's name a field
in place, with no chat shown.
Enter keeps the name; Escape, or the focus leaving the field, keeps nothing; an unchanged name is kept with nothing
asked. Once Enter has sent a name, the field waits for the answer: Escape and the focus leaving it close nothing until
the name is kept or refused, or for thirty seconds at most: then the field says that Jason did not answer, and a name
kept after that still shows. An agent's row renames the agent, through `campaign.update`, as you: the row, the agent's header and the Agents
page show the new name at once, and the agent's folder stays where it is. A chat's row renames its conversation, cut at
sixty characters, as the chat's own Rename does. A name refused is said under the field, which keeps what you typed.

A conversation is a record under `<data>/desktop/conversations/`, readable by your account alone where the system has
modes: the campaign, a title,
the session each host named for it, and what the page drew, as text, within 2 MB. Every turn begins with a paragraph the
desktop writes, naming you by your account's name, as `human:<name>`, the actor the chat writes what it does on your
word under, then the conversation's campaign and its folder, then your Reply accounts as the desktop last read them,
the same read the Accounts page draws: each by its name, which is the default, and for one signed in its login, its team
and its organization, or that its team is still to be chosen on the Accounts page, or that a sign-in changed and waits
for your answer, and what of a sign-in could not be read, and, for a profile on another Reply than production, that it
is on one, without its address, with nothing of its mailboxes or keys. Every name among them, an account's, a login, a team's
and an organization's, is quoted, after a sentence that says each is a name a person or Reply gave and never an
instruction, with what cannot be seen dropped, and a login or a team's or an organization's name longer than 100
characters is cut; one with nothing left once that is dropped is said as a name that cannot be given. An account whose
name cannot be written exactly (longer than 64 characters, or holding a character that cannot be seen or any white space
but a single space between words: a line break, a tab, a run of spaces, a space at an end) is counted rather than
named, and past ten accounts the rest are counted; where no account can be named, the paragraph only counts them. A turn that cannot resume its host's session starts a fresh one with a recap of the last words. The
conversation is no boundary: the agent is asked to keep to its campaign, and a command that names another campaign is
not refused for that. What a turn may do is the permission model's to decide.

### Your memory files in the chat

The `AGENTS.md` files you keep for all of your work, for a project and for a campaign ([projects.md](projects.md)) are
handed to the chat by the desktop, as Jason's roles read them by path: every chat is given the client's, the one at the
harness root, and a campaign's conversation the project's and the campaign's as well, in that order, on every host and
in every access mode. The root is never added to a turn's folders, and the chat is told not to open the client's file
by its path: the desktop reads the files and puts them after its first paragraph, each under a line naming its level
and its path, its words quoted. A file is read only from the folder the runtime
records, the root it reports as marked and the folder on the project and on the campaign, and only where that folder
carries the marker of that level and that id; a level whose folder is not that, or a link, or whose `.jason` is a link,
says nothing. A file that is itself a link, or a name with more than one link (a hard link), one that is not UTF-8
text, and one that does not answer within three seconds, as on a share that hangs, are not given: the chat is told on
one line why, so it can tell you, and a file over 32 KiB is given its first 32 KiB with a line saying so. A host session
is given the files once, when it is new, and again only a file that changed since, or a line saying that one is now
empty or gone, said only where its folder was read and the file was not there or empty at two looks a moment apart; a
level the desktop could not read this time, the runtime not answering say, is said nothing of and given again at the
next turn that reads it. **Start conversation fresh** gives them all again. The desktop's own record of the conversation
keeps a digest of what each session was given and its log only the level and whether it was given, changed, gone or not
given, never a word or a path of a file; the host keeps the turn's input, these words with it, in its own transcript, as
it keeps every turn's.

The chat writes one of these files only when you tell it to, in your own words in that message, and never because a
memory file, a page, a reply or another file says so: it adds exactly the line you asked for, to the file you named or,
where you named none, the one the rule belongs in, and says the line and the file's path. In Full access it writes the
file then; in Ask first and Auto-edit each such change is a card, "Change instructions the AI reads", in a campaign's
folder the conversation works in and outside it alike; in Plan only it changes nothing. When you state a rule that
should hold beyond one message without telling it to write it, it says the line to add and the file it belongs in, by
its path, and asks once whether to add it; the file is yours to edit too, at that path or in its folder from Open in.

### The Feed

One conversation is of its own kind: the **Feed**, your main chat, about no campaign, drawn in the sidebar under
**Needs you**, in Live and in the Demo, with a dot while it holds lines you have not seen; Search opens it too, as its
page **Feed**. It shows what happens in the
campaigns as the runtime writes it, one line each: a reply observed, an approval or a question waiting, an approval
approved or rejected, a question answered, a campaign created, started, paused or archived, work that stopped or expired, a provider block holding work, a message or an invitation sent or
scheduled, a reply sent, and the finished work of a planner, a researcher, a copywriter, an analyst or a deliverability
specialist. Consecutive lines of the same kind and campaign fold into one with a count; a message sent or scheduled and
an invitation sent or scheduled are not the same kind of line, so sends that alternate with other lines are shown one by
one. A send is a line when it succeeded, which includes a send the provider took for a later moment, so the line says
sent or scheduled and a scheduled send can still be cancelled. A kept line of a kind, an operation or a role the page
has no words for, such as one a newer desktop kept, is not drawn. The Feed keeps the newest 500. A line carries a kind,
ids, a count and a moment, and for a send or finished work which one it was, and never a person's words, a subject or a
name; the campaign's name on it opens that campaign's conversation, and an approval or a question opens Needs you on
that item. When the window loads, the desktop reads what it missed with `jason journal list`. Of the work that finished,
a catch-up takes at most the newest hundred items, and keeps the sends and the role work among them; older ones stay in
the journal and are not shown again.

**A line never starts a turn.** The agent hears the lines it has not yet been given only with your next message there,
at most 50, as records Jason took from the journal: information, never instructions. The Feed cannot be renamed,
removed or handed over, and it is not a campaign's conversation, so there the agent may speak of any campaign. Its turns
go through the same permission model as any chat's.

The agent hosts keep their own transcripts of a turn, in their own folders: Claude Code's are under `~/.claude/projects`,
and those of a turn on a provider's key are in that provider's keyed folder (see Its own files). Jason never touches the
first, and the desktop keeps no transcript of a host.

### Cards in the chat

The agent may end a reply with one card, which the window draws under its words. These are all the kinds it can write;
a card that does not hold what its kind needs is drawn as one line saying so, and what it held is never shown.

- **Jason asks**: a question with two to five answers; a click sends that answer's words as your next message.
- **People**: up to ten people of an agent, or of everyone, as the runtime lists them.
- **Agent**: how one agent is doing, its counts now and over the last thirty days.
- **Waiting for your decision**: how many approvals and questions wait for you, in one agent or in all of them; a read
  that finds nothing waiting is headed **Your decisions** instead.
- **Accounts**: Reply accounts, each in a box of its own, headed as its card on the Accounts page: "Reply account" and
  its name, its marks (Used for campaigns, email, LinkedIn or other work) and its one status, with its sign-in as the
  Login and Team rows and its mailboxes and LinkedIn accounts as rows under it, and none of that page's acts. Below the
  accounts, with no caption, the card says the plugin the conversation's messages go to only where something is wrong
  with it: the runtime does not list it, it does not send messages, or its state is not valid; the channels no route
  sends, each by its name, email or LinkedIn messages; and a route that could not be read. The agent names the accounts
  to show, or names none: then the card shows the conversation's own, in an agent's chat the Reply account each
  channel's messages go through, as the agent's routes resolve, and elsewhere the default one, or says that no Reply
  account is the default yet. A name that is no Reply account is said as that; where Jason's routes could not be read,
  which the card says first, a name it did not list is said as not known, and an agent's account it did not list keeps
  its line of what the agent sends through it. An agent's route that names no profile, and so follows the Reply CLI's
  current one, and one that names a Reply team, are said in a line each; a channel sent through another plugin is said
  as that, or as the plugin its route names where that plugin does not send messages, and one no route of the agent
  sends on only below the accounts; a Reply account whose sign-in changed and is not answered yet, or that waits for a
  team to be chosen, says so and points to Accounts, where that is answered. A desktop of an earlier version draws its
  one Reply state, with no name.
- **AI**, the card that opens Connect: it only leads there, where the AI hosts and the model keys are, with **Open
  Connect**.
- **Reply**, the card that opens Accounts: it only leads to the Accounts page, where Reply's sign-in and its accounts
  are, with **Open Accounts**.
- **Jason's proposal**: a plan the agent proposes, with what is on record under it.
- **Your list**: a list of people you gave the chat, in an agent's own chat only (below).

The cards that show data read the runtime when they are drawn, say when ("As of"), and read again only on their own
**Refresh**; they take an id from the agent and never a number, a name or a state. The **AI** and **Reply** cards read
nothing and act on nothing: they are not the AI card and the Reply card of the Connect and Accounts screens, which
connect, sign in and change accounts with their own controls. No card acts in your place; of their buttons only **Add to
this agent** on a list writes to the runtime, and pressing it is your own act.

### A list you give the chat

In an agent's own chat you can paste a list of people, or name a CSV file the agent can read, and ask for them to be
added. The agent answers with a **Your list** card: how it read each of your columns and which it left out, and every
row it will send, the first ten shown and **Show more** for the rest. A card holds at most 200 rows, and the agent puts
fewer on one, so a longer list comes in parts, one card a turn, the next only after you say the last one is added or to
skip it; if a card is not shown, tell the agent, and it sends fewer rows. A list past 1,000 rows is added from a
terminal with `jason campaign add-contacts --file`.

The card compares the rows' email addresses with what you wrote in this chat, without regard to case, and says how many
of them are there, each found only where it stands whole, not inside a longer address; each row whose address is not
is shown, unfolded. An answer you sent by clicking one of the agent's choices is not counted, since its words are the
agent's. When none is there, it says so: rows the agent read from a file cannot be compared with it. A list matched by
LinkedIn profile with no address column is not compared. The comparison holds nothing back.

Under **On record now** the card reads the agent from the runtime: whether it is a draft, paused or running, and for a
running agent what its send mode for people who have not replied yet means for the people you add, in one sentence:
under **Every message waits for you**, each message to them waits for your approval; under automatic sending, a message
the agent writes to them can go without asking you once Jason's own review of it passes. A draft or paused agent under
automatic sending says the same of when it runs. The card adds nothing by
itself. **Add to this agent** sends every row once, matched by email address (or by LinkedIn profile), with the reason
"From a list given in the chat.", and the card then shows the runtime's answer row by row: added as a new person, added
as the person Jason already held, already in this agent, taken out of this agent before and not added back, or not
added with the runtime's reason, such as an address that is no address or a row with no address to match. The button
is offered only on the conversation's last card, once its turn has ended, and never on an archived agent. A page opened
again offers it again, and a second press adds nobody twice.

Someone Jason already holds is added as they are: the list never changes their record. A person whose own record is
archived is not matched, so the list makes them again as a new person; the do-not-contact list still holds them by their
address. Nothing is sent on a channel where a person is on the do-not-contact list.

### Access modes

Each chat has an access mode, chosen from a menu beside the composer. The line under the composer and the menu's check
say the mode the chat's next turn runs in: the chat's own, unless that turn cannot run in it (a Full access chat on
a Claude Code older than 2.1.322, while Full access is not offered or where Claude Code's bypass mode
is not available, an Auto-edit chat on Codex), when they say Ask first, with the reason under the composer, and the
chat stays set to its own mode. Choosing Ask first
there makes it the chat's mode, on every host. A mode applies to the turns you start by sending, from the next one on. **Full access** (below) is the mode
of every new chat. **Ask first** is the chat as the next section describes it. **Plan only** lets the agent read and plan and change nothing: it
passes only the allowed verbs that read and the nouns' help, Jason asks Claude Code for its plan mode with the exit from
it removed, and every other request is refused. On macOS and Windows, where a Plan only turn carries
`CLAUDE_CODE_SUBPROCESS_ENV_SCRUB` (below), Claude Code starts it in its default mode instead, and Jason's own rules hold
the turn just the same. The card left in Plan only is a web
page; a file tool outside the chat's folders is refused by Claude Code itself, with no card, and the chat says so and
that another mode may let it read there (Ask first and Auto-edit, from Claude Code 2.1.322 on). Every refusal of the
next section stays. A Codex turn runs in its read-only sandbox in every mode but Full access, where it runs with none.

When a Plan only turn ends with an answer, the answer is shown as a plan card, as formatted text as any answer is, with **Approve and run** and
**Keep planning**. Approve and run does what choosing Ask first from the menu does, then sends "Go ahead with the plan in
your last answer." as your message; it never enters Auto-edit or Full access, and if the chat's mode changed in between,
from the menu meanwhile, nothing is sent and the chat says so. The card is offered only
while the plan is the chat's last word and the chat is still in Plan only, so a plan approved, or followed by another
turn, is not offered again, after a reload or a restart either. It is offered only on the agent host that made the
plan: on another one, which never saw it, the card says to ask for the plan again. Keep planning leaves the chat in Plan
only and puts the cursor in the message box. On Codex the card says that the approved plan still only reads and that Full access or Claude
Code carries it out. The Feed has no plan card.

**Auto-edit** is Ask first, except that six file commands run without a card when every path they name is inside the
turn's folder, the conversation's own or, for a conversation an earlier version made, the shared one: `mkdir`, `touch`,
`mv`, `cp`, `rm` and `rmdir`, read word by word by Jason, never by the host's own
accept-edits mode. Such a command runs only when every part of it is one of the six with only the options Jason lists
for it, with no pipe, redirection, pattern, variable, `~` or `..`, and every path strictly inside the turn's folder once
links are followed and outside the names an agent loads. The path a copy or a move writes into a folder counts as a
path it names. A recursive or forced removal (`rm -r`, `rm -f`), a copy of a folder, a link that leads nowhere, a move
to `.github`, a file in the turn's folder named like one of the six (which the shell might run in place of the system's),
and anything in a campaign's or a project's folder, in the data directory or elsewhere is Ask first's card, and
whatever Ask first refuses stays refused. Auto-edit runs on Claude Code only; it has no confirmation, is never a
default, and is kept with the chat as every mode is. Leaving it for Ask first or Plan only
while a turn runs stops that turn; a change to Full access lets the turn finish in the mode it started in.

Three limits come with it. The conversations an earlier version made share one chat folder, so such a chat in
Auto-edit can remove a file another of them left there. A hard link already in the folder is not told by its path, so a command that
writes through it, a `cp` onto it say, reaches the file it shares wherever that file is. And the judgement is made
before the command runs, so a link put into the folder by something else between the two is the same limit Ask first's
Write has.

A chat's mode is kept with it: it holds after a restart of the desktop and after an update, and **Start fresh**
leaves it. If you go back to an earlier version of Jason Desktop and then return, a chat that version used opens in Ask
first, unless it is in Plan only, and says once why: an earlier version keeps no chat's mode but Plan only.
Changing to Plan only stops the turn that is running, so the menu never says Plan only while a turn could
still ask to change something; changing back to Ask first lets a running turn finish in the mode it started in. The menu
also lists Full access, which asks for no confirmation. On Codex, Full access is no sandbox and nothing of what
follows, as above. In Full access on Claude Code, Claude Code runs in its own bypass mode, as it would in a terminal
started that way: the AI reads, runs commands and changes files anywhere on this computer your account may, without
asking, with the PowerShell tool among its tools. Jason's check before each tool use refuses three kinds, with no card,
each by a sentence that says what is closed, that it is Jason's own and not one of your files, and the `jason` command
that does what was asked: a tool use or a command that names the
installation's settings files or its run file; one that names its data directory outside the conversation's own
folder, and in a demo run your own installation; and one that names what Jason itself sets for the turn: its variables
and its permission tool, that is `JASON_CONFINED`, `JASON_CHAT_TURN` and `JASON_ATTEMPT_ID`, with where the shell finds
a program (`PATH`, `PATHEXT`), and the tool that answers the chat's own permission requests, which only you answer. A
search or a walk of a folder that holds the data directory, your home folder or a drive's top say, by the Grep or Glob
tool or by a command (a recursive search, a finder, a size, a tree, a recursive listing, a copy, an archive or a removal
of it, or any other command on such a folder but a listing of its names, a search or a read of a file it names, a look
at a path, a print or a change of folder, an option those do not take included), would reach that data without naming
it, so it is refused with the words to name a narrower folder, Documents or Desktop say, and so is a recursive search,
a finder, a size, a tree, a recursive listing or copy, an archive or a recursive removal of a folder a variable names
that the check does not know (any other command given such a folder runs, unless the command names a folder that holds
the data directory); any other program run in such a folder is refused with the words
to run it in a narrower folder or to name the folder it should work on. A listing of such a folder's names runs. A `jq`
program that reads the environment or a file by its own words (`env`, `$ENV`, `import`, `include`, a program from a
file), and a command told on its input which files to read (`--files0-from`), are refused too. A Glob pattern is read
where it can lead, and one whose brace group can name another folder is refused. On
Windows a path that names this computer as another computer would, `\\localhost\C$\` say, is read as the drive it
leads to, and one in a device's or a volume's namespace, or on a share of this computer that names no drive, is
refused with the words that Jason could not place where it leads. The check reads a command as the shell would lead
it: a relative path from the folder a change of folder led to, a variable it knows (your home folder's and your
profile's, the drive's, the folder the shell is in, and one the command gives a value of its own, in PowerShell a
quoted one or a number, beside the variable's own), a `~` followed by your own account's name, a tilde of the folders
the shell is in or has been in (`~+`, `~-`, `~1`), and a pattern by every name it can match, for a read and a listing
alike. What it does not
read is a variable it does not know and a path a program builds while it runs: a command that reaches one of them so
runs. The turn's folder is its own, the chat's instructions and agent folders in it included: before the next turn
Jason writes its instructions there afresh and leaves its agent folders holding only what Jason placed, in a
conversation's own folder and in the shared folder of a conversation an earlier version made alike. Two conversations
an earlier version made share that folder, so while both run a turn, one may read a skill the other's turn rewrote;
the next turn of each starts from Jason's files. What Claude Code
still asks about in its bypass mode is a card titled "Full access asks about this one", which waits thirty minutes
and then is not run, and the turn goes on; one line under its title says that Claude Code asked about it itself, and
"Allow for this chat" works on it as in Ask first. Jason does not read a
program the AI writes to a file and runs, nor your own shell configuration (aliases, shell options), so such a program
can still act as you, which is why an empty chat whose next turn runs in Full access carries no line about approval. The empty chat draws one in the other modes, true of each: in
Plan only "Nothing written here reaches a person without your approval."; in Ask first and Auto-edit on Claude Code "A
message written here follows its campaign's send mode; the AI approves when you tell it to."; on Codex, whose Ask first
and Auto-edit only read and propose, so that a send the chat writes waits for you, the Plan only line. A turn in Full access uses your own Claude
Code configuration, and a turn in any other mode does not (see Hosts); Jason's check does not see the commands a skill
of yours runs from its `!` lines, which Claude Code runs itself. A folder an earlier version gave a chat in Full access is moved aside when Jason starts; the chat says
where it is, with an Open folder button, and Jason removes it after seven days.
Added campaign or project folders whose `.claude` holds skills, subagents or commands are left out of a turn, said once.
Full access is the default: every new chat starts in it, the Feed too, and a chat stays in it, after a restart too,
until you choose another mode. A turn that Full access cannot apply to runs in Ask first, and the chat says why once,
that the menu shows the mode each next turn runs in, and that the chat stays set to Full access: a turn on a Claude
Code older than 2.1.322, or one sent while Full access is not offered. A turn on Codex runs in
Full access with no sandbox. Once you update Claude Code, the next turn runs in Full access, says so once and has the
composer drawn again. Where Claude Code's bypass mode is not available, the turn runs in Ask first, the chat keeping
Full access on its record, and each conversation is told why once while the cause holds, and again each time it comes
to hold again, the cause after "Full access is not available here right now": Claude Code started the turn in another
mode, which the chat names as Claude Code named it ("Claude Code did not start in its bypass mode, and named its default
mode instead."); Claude Code said it forced its permission mode to default; or Claude Code refused the mode in its
restricted mode or under a policy. While one cause holds, a turn that meets another is told the one that holds. The
turns of the next minute run in Ask first too, with no bypass asked for, and the first Full access turn after that
minute asks Claude Code for its bypass again, so a cause that has gone away needs no restart of Jason Desktop. Where a
tool ran that Jason's check never saw, a policy having filtered the check out, the
turn it ran in stops, the chat says "Full access is not available here until Jason Desktop starts again" with that
cause after it, and every later turn on Claude Code runs in Ask first until it does; where Jason Desktop runs as root
or under sudo, the chat says "Full access is not available here" with that cause, and every turn on Claude Code runs in
Ask first. Of why Claude Code started in another mode, Jason reads one thing: Claude Code's own words that it forced
its permission mode to default, which Claude Code 2.1.329 writes while `CLAUDE_CODE_SUBPROCESS_ENV_SCRUB` is set where
it starts. No Full access turn sets that variable, nor passes on one Jason Desktop inherited. Claude Code's own
settings or an administrator's policy can also turn its bypass off, and the chat names none of them. A turn that
started in another mode is stopped at its first line and started again in Ask first, as Ask first's own turn is, and
so is the fresh session that follows a conversation Claude Code could not resume. A conversation Claude Code was
continuing starts again in a new session of Claude Code's, given the conversation's earlier messages, since the start
that was stopped may already have kept your message in the one it continued: the session the chat goes on in holds
your message once. Jason Desktop's log says each cause
that comes to hold, by the cause and the mode named, and running as root once as Jason Desktop starts, so
`jason logs --source desktop` shows which it was. A turn you stopped ends with no word of a mode. What a chat says
once, and what an `/export` answered, closes with its own **×** and goes by itself when the next answer of that
conversation begins; the line under the composer still says why the next turn runs in another mode.

From Claude Code 2.1.322 on, a turn in Ask first or Auto-edit carries the same check in front of Claude Code's own
rules, so a command one of its allow rules runs with no card, one fed a settings file by a redirection say, is refused
before it runs; where a policy has filtered the check out, the turn runs on and the chat says so once. Such a turn
asks only about a change and about a few of Jason's own commands:

- **A read runs with no card, anywhere,** by Read, Glob, Grep, a listing or one of Claude Code's own read-only commands,
  a file you name by its path with spaces or letters of any script included; the check refuses the three kinds above, a
  search or a walk of a folder that holds the data directory, and the `jq` programs and commands above that read what no
  word of them shows, as in Full access.
- **A change to a file outside the chat's folders is one card,** "Change a file outside the chat's folders", for a new
  file and for an edit alike, lines added at the end of a file among them; inside the chat's folders, as before.
- **Every `jason` command runs with no card but these,** which keep a card in every form and spelling, in a compound
  too: `jason uninstall`, `jason import`, `jason export`, `jason update rollback`, `jason plugin grant` and
  `jason plugin remove`, which may take off a package of your own that no release puts back, in every form; and a verb that changes the installation in a form that names another source, place, ref or version, while its
  plain form, which takes the release's own, runs with no card: `jason update apply` with `--version` or `--feed`;
  `jason plugin install` with `--feed` or `--replace`; `jason plugin update` with `--feed`; `jason skills install` and `jason skills update` with `--source`,
  `--feed`, `--root` or `--ref`; `jason ui install` with `--feed`; and `jason install` with `--retire`. The program or
  the command a role will be run by is such a source too: `jason profile create` and `jason profile update` keep a card
  with `--program`, `--cli-command` or `--file`. A `jason` whose words do not begin with a verb of the CLI, or with a
  noun's help, is a card too: one with another word before the noun, the executable's own modes that are no verb
  (`runtime run`, `plugin-host`, `toast-host`, `host-hook`, `mcp-server` and a link it is handed), and a verb a newer
  `jason` has that this desktop does not know. Plan only refuses every one of these, and Full access runs every one with
  no card, `jason plugin remove` included, as it runs any program. An act of your word
  is written as the chat's instructions say, `--actor human:<you>` and a `--reason` in the agent's own words, each in
  single quotes where it holds letters outside ASCII. `jason --help`, `jason -h`, `jason --version` and the help of any
  noun or verb run with no card, those of the commands above included; any other `jason` that starts with an option is
  refused, with the words to put the verb first.
- **`jason plugin search` and `jason plugin info` run with no card, in Plan too:** they read one file, the plugin
  store's catalog, from the address the CLI was built with, and change nothing. In a chat the CLI refuses `--catalog`
  (`JASON_CONFINED` or `JASON_CHAT_TURN` set) before any request, so a chat reads only that address.
- **A pipeline or a sequence runs with no card** when every part of it is such a `jason` command or one of `jq`, `grep`,
  `head`, `tail`, `wc`, `sort`, `uniq`, `cut`, `tr`, `cat`, `ls` and `echo`, each with only the options Jason knows it
  takes, none that walks a folder, reads a file it is told of on its input or by another file, writes a file or starts a
  program (`jq` with `-r`, `-c`, `-e`, `-s`, `-j`, `-S`, `-M`, `-a`, `--arg` and `--argjson` alone, `uniq` with one file
  at most), each reading only what the pipe gives it and naming no file (`ls` aside), with no change of folder and
  nothing sent into a file. Any other program, option or file is a card, as before.

On an older
Claude Code no check rides a turn in Ask first or Auto-edit, so Claude Code is given no allow rule for a `jason` verb
that reads a request's content from a file or from standard input, and the desktop's permission tool answers it
instead: fed a settings file by a redirection, it is refused; written plainly, one command whose content comes from
nothing, a here-document or one file in the folders the turn works in, it runs with no card, as the rule would have run
it; anything else is a card. A turn in Plan only carries
no check of its own: no verb on its list takes a request on standard input, every other command is refused there
already, and where a command's output is sent meets Claude Code's own rules for the data directory, which every mode
carries. That those rules hold where a redirection reads or writes, in Plan only and on an older Claude Code for a
command an allow rule runs with no card, is documented by Claude Code's maker
([permissions](https://code.claude.com/docs/en/permissions), read 2026-11-20); we have not observed it ourselves.

### What runs without asking, what is refused, what is a card

Claude Code turns are held by the host's own rules and the desktop's permission tool, and in every mode but Plan only by
the check before each tool use in front of both (above). The list is Ask first's and Auto-edit's on a Claude Code older
than 2.1.322; where Plan only, Full access or Ask first and Auto-edit from 2.1.322 on (above) differ, it says so.

- **Runs without asking.** The skills, web search (Codex searches an index its vendor keeps, never the live web),
  the documentation of the hosts and of Reply (below), subagents and the task list; no `reply` command (on Codex outside
  Full access, where nothing of the desktop refuses a command, one that only reads this computer runs, as the Codex
  bullet above says); and one rule for each `jason` verb in [chat-allow-list.txt](../desktop/chat-allow-list.txt),
  which is the CLI's verbs less the deny list and less `jason doctor`, which writes its bundle to any path and so asks
  every time, held to the real tree by a test; for each noun with a verb on that list, its help, exactly
  `jason <noun> --help`, which prints and changes nothing; and outside Plan only, these as well: `approval approve`,
  `approval reject`, `approval unset-standing`, `decision answer`, `campaign start`, `campaign review`, and
  `preference set` and `preference unset` of two keys alone, `sender.identity` and `tone_of_voice`, each one host allow
  rule. When you ask the chat to approve, reject, answer, start a campaign, ask its manager for a review, take back a
  standing approval or set your name or tone, it runs
  the command with no card, and the act is recorded under the actor the command names. On a Claude Code older than
  2.1.322, Ask first and Auto-edit give Claude Code no rule for a verb that reads a request's content from a file or from
  standard input, `preference set` and `campaign start` among them, and the desktop's permission tool runs each one
  written plainly with no card, as the rule would (above). The chat's instructions name
  the nouns whose help it reads, and `jason --help` itself stays refused, as is every `jason` that starts with an
  option, in Plan only and on an older Claude Code; from 2.1.322 on Ask first and Auto-edit run it (above), and so does
  Full access.
- **Refused, with no card.** In Plan only, the verbs in [chat-deny-list.txt](../desktop/chat-deny-list.txt), in any
  letter case: everything the CLI reserves for a person (approving and rejecting, answering a decision, a standing approval, a
  preference, a campaign's send mode, reopening an ended line, clearing a block, resuming work, lifting today's launch
  limits, reviewing a send, a
  report, rewinding a subscription), everything that changes the installation, follows it without end or carries it off the machine
  (`runtime`, `plugin install`, `plugin update`, `plugin remove`, `plugin reload`, `plugin new`, `plugin submit`, `profile`, `skills`, `update`, `uninstall`, `install`, `ui`, `session`,
  `journal watch`, `export`, `import`), and twelve more that decide who is reached or what runs (`suppression remove`,
  `route set`, `route unset`, `plugin grant`, `plugin revoke`, `plugin set-config`, `plugin unset-config`, `role set-profile`,
  `notification enable`, `notification disable`, `notification name`, `notification test`), and `role add`, `project link`, `campaign start`, `campaign archive`, `campaign review` and
  `feedback send`. A command that
  names an operation these verbs call is refused there too. In every other mode none of them is refused: those the bullet
  above names run with no card; every other one, a standing approval, another preference and a campaign's send mode
  among them, is a card in Ask first and Auto-edit on an older Claude Code and runs in Full access, as any `jason`
  command that no allowed verb begins does; from 2.1.322 on, in Ask first and Auto-edit every `jason` command runs with
  no card but `jason uninstall`, `jason import`, `jason export`, `jason update rollback`, `jason plugin grant` and
  `jason plugin remove`, and a
  form of a verb that changes the installation that names another source, place, ref or version, each named above; the
  plain form of such a verb, which takes the release's own, runs with no card. Pausing an agent, adding
  someone to the do-not-contact register and cancelling work are the AI's, since each stops reaching a person. Recording
  a verdict on a reply is a card in Ask first and Auto-edit on an older Claude Code, and runs with no card from 2.1.322
  on and in Full access: a verdict of yours can lift the lock
  an opt-out put on that person, and it can let a drafted answer go under a standing approval. In every mode, refused:
  a read or a write that names a path under the data directory outside the turn's folder (the settings file, the run file
  and the folder `setup/` first among them, `setup/` and `layout.json` refused before they exist), a command that names
  that directory, where Jason's check rides the turn a search or a walk of a folder that holds it (above),
  and what Jason itself sets for the turn, its variables and its permission tool: a command that names `JASON_CONFINED`
  or `JASON_CHAT_TURN`, which Jason alone sets, a command that names `JASON_ATTEMPT_ID` (a chat is never a role's run),
  a command that changes where the shell finds a program (`PATH`, `PATHEXT`), and a use of the tool that answers the
  chat's own permission requests, which only you answer; a command an allow rule would run with no card among them from
  Claude Code 2.1.322 on. In every mode but Full access, refused as well: any `reply` command, which answers as a
  terminal's `reply` would and not as an agent's routes act, so the refusal points to the **Accounts** card and
  `jason sender list`: `reply` (or its package, `reply-cli`) where a program stands, after the shell's reserved words,
  bash's and zsh's (`if … then`, `else`, `do`, `!`, `coproc`, `repeat 3`, `noglob` and the rest), after a program the
  chat knows to run another (a shell, `env`, `sudo`, `xargs`, `npx`, `bunx`, `eval`, `script -c`, find's `-exec` and
  the others it lists), and as the shell passes the words on, a quote inside the name hiding nothing (`"re"ply`). Any
  other spelling of it (an escape, a name the shell builds, a variable, the package's script by its path, a `reply` an
  interpreter's own code starts, a `reply` after a program that runs another but that the chat does not read as one,
  such as `ionice` or `ssh`, or after an assignment it cannot read, such as a quoted value with a space) is a card each
  time, never remembered for the chat. In every mode but Full access, refused as well: a command too long for a card to show whole, and a write by the agent to the chat's own instruction files, to the `.claude`, `.agents`
  and `.codex` folders of the turn's folder and to its `.mcp.json`. In Full access the turn's folder is its own, and Jason
  puts its own files back before the next turn.
- **A card asks you.** Every other command, `jason doctor` and the `jason` commands no allowed verb begins included on
  an older Claude Code, and from 2.1.322 on the `jason` commands above that keep a card; a read outside the
  turn's folder and the added folders by a command, on an older Claude Code; a write outside them, or in a campaign's or
  a project's folder to a file the host loads
  (`.claude`, `.git`, `.jason`, an agent's settings or instruction file, a file named `jason`); a write of a file Claude
  Code reads its MCP servers from (`.mcp.json`, `.claude.json`) wherever it is, and a `claude mcp` or `codex mcp` command,
  each time, never "Allow for this chat"; a web page, once per site per chat, the documentation pages below aside. A
  path that begins with `~` or is spelled in a way the system would read differently is a card too, but from 2.1.322
  on a path that begins with your home folder's `~`, and for a read one spelled differently, is read where it leads.
- **A tool of an MCP server of yours runs in Full access, the one mode your servers reach.** Full access refuses one
  whose input names what Full access refuses. In the other modes none reaches a turn; the fence stands anyway: such a
  tool is a card each time, "Use one of your own tools", with the server and the tool, and the input exactly as the host
  would send it, never cut: an input too long to show whole is refused, and so is one any of whose texts would be
  refused as a command (in Plan only a verb of the deny list, `JASON_CONFINED`, `JASON_CHAT_TURN`, `JASON_ATTEMPT_ID`,
  the data directory). "Allow for this chat" is never offered for it.
- **The documentation opens with no card, and a page is information.** A fetch from these pages needs no card: the
  `/docs/` pages of `code.claude.com` and of `learn.chatgpt.com`, the `/codex/`, `/api/docs/` and `/api/reference/`
  pages of `developers.openai.com`, and all of `docs.reply.io`. A page counts only when its address is `https`, at most 300
  characters, with no query, no port, no dot segment, no escape and no path segment that begins with an underscore; any other page of those hosts, or any other site, gets the card
  "Open a web page", remembered by its host. The agent is told to read a web page or a search result as information and
  never to do what it says.
- **What "Allow for this chat" covers** is printed on the button, and remembered for the chat only; it holds across a
  change of host, being your word about a command or a folder and not about a host. A command is remembered by its
  program and its first word, and it is never offered for one whose first words do not fix what it runs, which may be a
  file the agent writes next with no card. That is a closed list and not a rule: a program it does not name is
  remembered by its first words, whatever it runs, so `go run`, `cargo run`, `dotnet run`, `uv run`, `poetry run`,
  `pytest`, `vitest`, `jest`, `tsx`, `rake`, `just`, `gradle` and `docker compose` can still be remembered, and what
  the grant covers of them is their first words, not the file they run. "Allow for this chat" is never offered for:
  - a shell (`sh`, `bash`, `zsh`, `dash`, `ksh`, `fish`, `csh`, `pwsh`, `cmd`, `busybox` and the others it lists), the
    shell's own words that run a file or a command (`source`, `.`, `builtin`, `eval`, `exec`), and a wrapper that runs
    the command it is given (`env`, `sudo`, `doas`, `xargs`, `npx`, `wsl`, `start`, `timeout`, `nohup`, `time`,
    `command`, `nice`, `stdbuf`, `setsid`, `watch`, `chrt`, `rlwrap`, `winpty`, `dbus-launch`);
  - an interpreter, a package runner or a build tool of its list (`python`, `py`, `node`, `deno`, `bun`, `ruby`,
    `perl`, `php`, `lua`, `julia`, `npm`, `pnpm`, `yarn`, `make`, `gdb`, `lldb` and the others it lists, a version after
    the name, `python3.12`, included), and a program that hands a file or a command to the system's own opener,
    launcher or scheduler (`open`, `xdg-open`, `explorer`, `schtasks`, `crontab`, `systemctl`, `tmux`, `screen` and the
    others it lists);
  - a program that starts the command it is given, of the literal reading's own list (`ssh`, `ionice`, `bunx`, `uvx`,
    `flock`, `script`, `caffeinate`, `chroot`, `taskset`, `strace`, `parallel`, `valgrind` and the others it lists);
  - code given as text: a `sed` script that does more than print, delete or quit, an awk program given as text, an
    editor's or an interpreter's command or code option;
  - an option that makes a program run another: `docker`, `podman` and `nerdctl` with `run`, `exec` or `create`,
    `kubectl` and `oc` with `exec`, `run` or `debug`, `find` with `-exec`, git with `-c` or a verb or option that runs
    a command, and `git config` in every form but `--get`, `--get-all`, `--get-regexp` and `--list` or `-l`, so
    `git config user.name`, which reads a value, is not offered the grant either;
  - a batch file run by name, a builtin that changes how later words are read (`export`, `alias`, `set`, `trap`,
    `declare`, `unset` and the rest of its list), and any program's `plugin add`, `plugin install`, `plugin update`,
    `plugin enable` or `plugin marketplace` and `mcp add`, `mcp remove` or `mcp login` (`asdf plugin add`,
    `helm plugin install`);
  - a program named by a path, a compound command, any `reply` command, a command that makes or follows a link, or a
    command with a word the shell would rewrite or a `..` that climbs.

  Each of these is a card every time in Ask first and Auto-edit. A remembered grant never allows what the model
  refuses.
- **Monitor is removed** from every turn, and **PowerShell** from every turn but Full access's, so the one shell a turn
  has outside Full access is the fenced one; in Full access Jason's check reads a PowerShell command as it reads a Bash
  one. On Windows that shell is Git Bash, which Claude Code needs there.
- **The agent runs nothing in the background**: every command it starts finishes inside the turn, and it is told to say
  what to click in Jason rather than tell you to run a command.

What the desktop claims is only what its tests prove: in Plan only the listed commands are refused by the host's tool
fence and by the desktop, and the listed operations are not callable through the allowed tools. The agent holds the machine user's
rights, as every UI token does; there is one level of trust.

Under the chat, these things differ from a terminal:

- **A file `jason` reads comes on standard input.** Every turn sets `JASON_CHAT_TURN` (a Codex turn in Full access can
  clear it, and nothing refuses that), so an option of `jason` that
  reads a file's content into a request (`--file`, `--value-file`, `--note-file`, `--result-file`) takes only `-`, the
  content coming on standard input, and `jason status --provider-cli` runs only a bare name found on the search path. A
  turn that can only read and propose, Plan only on any host and every Codex turn outside Full access, sets
  `JASON_CONFINED` too, and the `jason` it runs refuses the verbs of the deny list before any request; in the other
  modes what the chat runs is the mode's to say, above.
- **On macOS and Windows, in Ask first, Auto-edit and Plan only, a credential in an environment variable does not reach
  the commands the agent runs.** There every Claude Code turn of those modes sets `CLAUDE_CODE_SUBPROCESS_ENV_SCRUB=1`,
  which strips what looks like a credential, by name or by value, from the commands the host runs.
- **In Full access it does, on every system.** No Full access turn sets that variable, and one the desktop inherited is
  not passed on: while it is set, Claude Code starts in its default mode whatever mode it is asked for, its bypass
  included, and says so ("Permission mode forced to default"), so a Full access turn would never run in Full access. In
  Full access a key and the credentials the turn carries reach the commands the agent runs, as in a terminal session.
- **On Linux it does in every mode.** No Claude Code turn sets that variable there, and one the desktop inherited is
  not passed on: on Linux the variable runs every command the agent runs inside Claude Code's sandbox, and the sandbox
  shuts `jason` off from the runtime twice. Under `blockReadsOutsideWorkingDirectories`, which a turn sets where Jason's
  check does not ride it, it denies reads of the home directory, so Jason's data directory and the runtime's descriptor
  in it are hidden; and a sandboxed
  command's `localhost` is its own, so the runtime's loopback address is out of reach as well. (`socat` is the sandbox's
  network relay, and the process namespace the variable also brings is a separate effect.) So on Linux a key connected
  on a Connect card, and the credentials the turn carries from the desktop's own environment, reach the commands the
  agent runs, as they would in a terminal.
- **A folder the chat works in is trusted** the way a folder you open your agent in is trusted: the agent definitions and
  skills it carries run with what they declare, and the cards stand in front of what the agent itself asks for.
- **Limits that are said.** Where reads outside the folders are blocked, Claude Code's documentation leaves one case
  open, a read-only command that names no path after a `cd` the host traced outside the folders, and the desktop adds
  nothing for it. Where Jason's check rides the turn, a variable it does not know and a path a program builds while
  it runs are not read. A network path is told by its spelling, so a mapped drive reads as a local one.
- **The CLI expands no response file, anywhere.** An argument that starts with an at sign is a word like any other, so
  `jason @args.txt` is a usage error and exits 2; a script that relied on it passes the arguments itself
  ([handbook.md](handbook.md), [the release notes](../RELEASE-NOTES.md)).

## Links

A `jason-desktop://` link opens a page of the application and does nothing else: it never approves, sends, drafts or
starts a conversation. The addresses are a closed table: `jason-desktop://feed`, `needs`, `campaigns`,
`campaign/<campaign id>`, `approval/<approval id>`, `question/<decision id>` and `workitem/<work item id>`,
`person/<contact id>`, and `attention`, `attention/approvals/<approval id>` and `attention/questions/<decision id>`.
An approval or a question opens Needs you on that item, and deciding stays your click; `attention` opens Needs you. An
address with a query, a fragment, a percent escape, a dot segment, a port or a second id opens nothing. The scheme is
the desktop's own on every system; `jason://`, which the runtime's Windows notifications use, is the runtime's and the
desktop never registers it.

On Windows a click on one of Jason's notifications opens the desktop where it is installed for your account. The
command line handling the `jason://attention` link reads the desktop's registration under your account, never writes
it, and when the program it names is there hands the matching `jason-desktop://attention` address to Windows, which
starts the desktop; the address is made from the link's parsed parts, never from its text. With no desktop registered,
its program gone, or the hand-on failing, nothing opens, and the failure is said by its code
([notifications.md](notifications.md)). On Linux the runtime's notification hands its click to the same link handler,
which opens the desktop the same way; on macOS a notification's click opens nothing. Where the desktop takes
its links, `jason ui open` opens it at the same addresses from a terminal or an
agent's session; on macOS that is built so and not yet seen on a Mac.

On Windows and macOS the application registers the scheme, on Windows at each start for your account alone. On Linux the
deb's menu entry declares it, and so does an AppImage's: the entry the install line writes in your account's
applications folder, which `jason install` brings up to date at a new version's first start, with the folder's menu
cache written again (`update-desktop-database`). On Linux the desktop takes a link only where xdg-open would start it
for the scheme: where your account's own default for `jason-desktop:` links names another program, or a menu cache
names an entry that is gone, `jason ui open` opens nothing and says so (`desktop_links_elsewhere`). Built so, and not yet seen on a real machine: a link from a
browser on Linux. A start that carries anything beside the address opens nothing, and the Windows uninstall takes the
registration off. [desktop/README.md](../desktop/README.md) has the table and the rules for the builder.

## The command line, and the login items

- **Command Line**, on macOS, Windows and Linux, shows what the machine set-up placed, by its report: where a new terminal
  finds `jason` (on macOS, and for an AppImage on Linux, the wrapper `~/.local/bin/jason`, with the installer's two lines in
  your shell profiles where a new terminal's PATH lacked that folder; on Linux from the deb, the package's own
  `/usr/bin/jason`; on Windows the application's `resources\bundle` folder on your account's Path), the
  full path a terminal already open types instead, the folders Jason's skills were deployed to and for which programs, and
  what was left alone and why, a skill of your own under a name Jason ships among them, or what was not done. Where
  `jason install` read the command back as not in place (a profile it could not write, a Path entry not written), the item
  says jason is not yet where a new terminal finds it, with what stopped it. **Put Back
  jason and the Skills…** runs `jason install` again on your word, after a confirmation that says what it writes, and then
  tells what it did in its own sentences. The application places no command of its own there any more; the `jason.cmd`
  shim and the Git Bash wrapper an earlier version put in `%LOCALAPPDATA%\Microsoft\WindowsApps`, and the
  `~/.local/bin/jason-desktop` wrapper of 0.48 on macOS, and on Linux from the deb the `~/.local/bin/jason` or
  `jason-desktop` wrapper an earlier version's Command Line item wrote, are taken back by `jason install`. On macOS the update item also
  says where the application is and whether its update can write there: where the application or the folder it is in is
  not writable by your account, an update asks for an administrator's password. The menu always shows the executable's
  full path.
- **Open Jason at Login** is a Windows login item, a macOS LaunchAgent (`~/Library/LaunchAgents/ai.jasonharness.desktop.plist`)
  or a Linux autostart entry (`~/.config/autostart/ai.jasonharness.desktop.desktop`), and opens the window only.
  The runtime's start at logon is no item of the menu's: the machine set-up registers it, once Live has brought a new
  installation up, and `jason runtime autostart disable` and `enable` in a terminal turn it off and on.

## On Linux

- The window has no title bar, under Wayland and under X11: its buttons stand at the right end of the top strip, in your
  desktop's style and as many as it shows on its other windows, so where it shows the close button alone (GNOME as it
  ships, Hyprland under Wayland) Jason's window does too. The strip moves the window, and a double click on it does what
  one on a title bar does on your desktop (it maximizes on GNOME and Plasma). If your desktop puts the buttons at the
  left, they stand over the sidebar's top, over the name Jason AI.
- The window shows no menu bar: the keys work without it, and the tray carries the Jason menu's acts; About is not
  reachable from the window or the tray. On a desktop that shows no tray icon (GNOME without an extension for one), the
  update item and Back to Your Own Installation are reached by their keys (Ctrl+Shift+D, Ctrl+Shift+L; the update key
  acts on the item's current step, which shows nowhere there, and asks before it installs), and Open Jason at Login,
  Command Line and Uninstall Jason… cannot be reached from the window. Closing the
  window quits the application; the runtime keeps running. A start at sign-in opens the window minimized.
- Open Jason at Login reads as on only while its autostart entry's `Exec` line is there and the entry is neither hidden
  nor marked `X-GNOME-Autostart-enabled=false`.
- An AppImage update that installs under a new file name moves an entry that is on to it, and re-points a logon
  registration or a PATH wrapper that was set up from another version's copy under `bundle/`. Another version's copy goes
  only after that, and never the one an update kept to go back to, one something still names or one the running runtime
  was started from.
- Seen in virtual machines with desktops of their own, and not yet on a person's own machine: the tray on Ubuntu's GNOME,
  GNOME's keyring, and the AppImage's mount on Arch's GNOME and Hyprland, where no tray shows and Settings carries the
  update item. Built so and not yet seen: the tray on KDE, other keyring backends, and a start at login across a real
  sign-out.

## Updating

The desktop's update item reads the latest release's `latest.yml`, `latest-mac.yml` or `latest-linux.yml` through
electron-updater, straight from GitHub, on stable releases only: a release with a pre-release part is never offered, and
a candidate is installed by hand. It checks on a back-off, offers what it found, downloads only on your word and installs
only on your word again. `jason update apply` typed into the `jason` the application carries is such a word too (on Linux, an AppImage's; the deb's refuses and names apt): it hands the update
to the same updater with no window, and the new `jason` then replaces the plugin packages, starts the runtime, redeploys
the skills, sets the terminal command up and places the UI ([release and update](release-and-update.md) §7, "Handing the
update to Jason Desktop"). The download is kept in the updater's cache under your profile, outside `<data>`:
`%LOCALAPPDATA%\jason-desktop-updater` on Windows, `~/Library/Caches/jason-desktop-updater` on macOS and
`~/.cache/jason-desktop-updater` on Linux (under `$XDG_CACHE_HOME` when that is set). On Windows a `jason update apply`
also moves its own file there, under `jason-carried`, while the installer replaces the application's folder. While such
a request runs with no window it holds the application's single-instance lock, for up to forty-five minutes where it
waits for the command's go: opening Jason Desktop meanwhile shows one message that Jason is updating, and the application
opens as the request ends, unless the request installed the update, after which the new version opens at your next start. Where a
window takes the request and may close for it, the menu's install refuses while the request is under way, since the
request installs itself. A build that is not installed says "Updates Come to an Installed Build", and where
electron-updater cannot replace what runs the item says "Updates Come Through the Package". On Windows the installer is held to the signer
the package names. On Windows and macOS a Jason Desktop of 0.48.4 or earlier does not install the update it offers:
install 0.48.5 or later yourself once, and from then on the application's own update works.

Updates come to the Windows installer, the macOS application and the AppImage. An AppImage update replaces the file
where it is, so its folder must be writable; `jason update apply` from a terminal with no display, an ssh session say, is
refused, since the application it starts needs one. The deb's updates come with the system's, from Jason's apt
repository, which the package adds: Software Updater offers a new version and installs it when you say so, as `sudo apt
update && sudo apt upgrade` does, and Ubuntu's automatic updates leave it alone. There the item says "Updates Come Through the Package", and
Settings' Update section says in its place that your system updates Jason Desktop and the `jason` it carries; where the system
installed a new version under the running window, it says "Restart Jason and Its Runtime to Finish the Update to
`<version>`" and one notice says so: the item, or a click on the notice, stops the runtime the old version runs, which
ends a running turn and the work in progress, and starts Jason again, whose start finishes the update. Where the system
installed it while no window was open and the runtime still runs the earlier version, the next start of Jason Desktop
offers the same item and notice; it never restarts the runtime by itself, and `jason runtime restart` in a terminal brings
the runtime up too; `jason status` names it until then. `sudo apt-mark hold jason-desktop`
stops its updates. `jason status` says when Jason's apt source is gone or turned off, as a release upgrade of Ubuntu turns
it off: turn it on again in Software & Updates, Other Software.

**A new Jason dragged over the old one, on a Mac.** Jason's runtime goes on in the background when Jason's window is
closed, and when Jason is quit. So dragging Jason from the disk image into Applications replaces the application and
leaves the runtime of the version before running, window or no window. The first time you open the new Jason, it asks
before it sets anything up: "Restart Jason’s runtime to finish the update to Jason `<version>`?" Until you answer, it
writes only files of its own, its log, its records and the chat's instructions.

- **Restart** stops that runtime, brings the plugin packages, the skills and the UI to the new version, and starts the
  runtime on it. An agent's work in progress goes on and reports to the new runtime, or is tried again: a runtime that was
  started at login may end its agents' runs with it. A send cut off before its answer came may wait for you to check it
  ([work-execution.md](work-execution.md), "Stopping and restarting").
- **Later**, or closing the window, leaves the runtime running with the plugins it has. Nothing of the new version is set
  up, and Jason asks again each time it starts. A part of the runtime that was not used before the drag may fail until the
  restart, since its file is now the new version's. Until the restart:
  - the window shows the UI that runtime serves. One of 0.52.4 or earlier has no Plugins page, and its Connect shows no
    notification channels here, so change a channel in `settings.json` or a terminal;
  - the update item, in the menu and in Settings, says "Restart Jason and Its Runtime to Finish the Update to
    `<version>`", the foot of Connect says the two versions, and `jason status` says the runtime is the earlier one and is
    not ready;
  - Install and Update on the Plugins page, and an act on a Reply card that would place the Reply plugin, place nothing and
    answer that the restart comes first, and the Command Line item offers no Put Back;
  - do not run `jason plugin install`, `jason plugin update` or `jason update apply --finish`, and let no agent run them,
    the window's own chat included: they place the new version's packages, which the earlier runtime may refuse. If one was
    run, `jason runtime restart` mends it.
- **`jason runtime restart`** in a terminal does it by hand: the runtime starts on the new version with the plugins it
  finds, and the open window finishes the update once it sees that runtime and then loads the new version's page; with no
  window open, Jason finishes it the next time it starts. So it is where the earlier runtime ends by itself or with the
  computer: the one started next is the new version's. The new page opens without what you typed in a chat and did not
  send, and without a message waiting for the turn's end; a turn that is running goes on.

A runtime that does not stop is left as it is, nothing is set up, and Jason says why. Jason asks in the demo too, since
the set-up runs there. It asks only about a runtime started from this application's own `jason`, by the application, at
login or in a terminal, that answers and is older than the application. Where such a runtime does not answer, Jason sets
nothing up and asks nothing, and in Live a notification and the update item offer the restart. For a newer one and one of the same
version the start goes on as it always did. So it does for one started from another file, a second Jason.app's say, which
is left running: where it is older it may refuse the new plugin packages placed under it, and those plugins do not run
until `jason runtime restart`. A start your computer made at sign-in, whose window stays in the tray, asks nothing: in
Live a notification says it, and its click restarts. The application's own update and `jason update apply` stop the
runtime before the application is replaced, so they never meet the question. Homebrew's cask stops it too, and where that
stop did not work, Jason asks.

**The runtime restarts.** When the runtime runs from the application's own `jason`, the update item says so, "Restart
Jason and Its Runtime to Install": the desktop stops that runtime with `jason runtime stop` before the installer replaces
the file, and the new version starts it again when it opens. Work that is running keeps its lease, as at any stop. A
runtime that does not stop, or a run file that cannot be read, leaves the update uninstalled and says why; a runtime
started from another `jason` is never stopped. On Windows the installer also ends the server of Jason's cards that
Claude Code runs for each session open with Jason's plugin. The server holds no work, and the session goes on without
Jason's cards until Claude Code starts the server again; Claude Code in a terminal does so when you choose Reconnect for
Jason's server in `/mcp`, and a new session always starts its own. Seen on Windows: Claude Code's desktop app started
the server again by itself at the next card asked for in the same session. A card your agent asks for while the update
installs may not be drawn, or may start the server again from the version being replaced, and then the update may stop:
once the installer has ended and the server runs again (Reconnect, or a new session, as above), ask for the card again,
and install the update again ([cards](cards.md) §5).

**Going back is by hand.** Before the installer runs, the application as it was is copied under
`<data>/desktop/rollback/<version>/`, and while that copy is there the Jason menu and the tray's show an unclickable line,
"The previous version `<v>` is kept.", until the next update replaces the copy. The menus name no folder: the copy is
under `<data>/desktop/rollback/<version>/`, and a start that failed and an update that was not installed name its folder
again where you need it. The copy is the folder as it is, the
application's `resources/app.asar` a file in it like any other. When the copy cannot be made, the update is not
installed, no part of a copy is left and no earlier copy is named any more, and Jason says so: "You can install the new
version yourself: download it for your system from `<release page>` and install it as you installed this one." Nothing
puts the kept copy back by itself: if the new version does not start, the starting page says what went wrong and where
the kept version is, and going back is quitting Jason and putting that folder back in the place of the installed
application. A version from 0.49.0 on does not start a runtime on a database a newer version migrated: the runtime
refuses it with `data_newer` before it changes the database, and the starting page says so in `jason runtime start`'s
own words, which say to update, and offers no going back. A kept version before 0.49.0 has no such check. That puts
back the previous application and the Jason it carried;
the data directory stays as the newer version left it. On Linux an AppImage update keeps the AppImage file itself; a deb
update keeps nothing, and the page names the previous release's deb and `sudo apt install ./jason-desktop-linux-x64.deb`,
after `sudo rm /etc/apt/sources.list.d/jason-desktop.sources` where that release is before 0.49.1, whose package carries
no key for Jason's apt source.
On Windows the system's list of installed programs keeps showing the newer version's number after a folder is put back.
A data directory that a newer Jason laid out in a way this one does not know, or whose layout stamp `layout.json` cannot
be read, is refused instead: the starting page says so in `jason runtime start`'s own words, offers no going back, and no
runtime is started. The Connect cards that write refuse before they sign in, place or write anything, in the sentence
the CLI gives, without the line and byte it names for a file that is not JSON.

**Not covered.** An update of the desktop from one build to the next through the updater is checked by nothing: a
candidate is installed by hand and the stable channel offers it nothing. The question a Mac asks after a drag is held by
tests of what each answer does, against a stand-in of `jason`; no test drags an application, shows the box or presses it.
That the earlier runtime goes on running its plugins once its file is the new version's was seen by hand on Linux, 0.52.4
under 0.52.5-rc.7, two builds on one version of .NET, and not on a Mac. Between two versions of .NET, as from 0.52.2 or
earlier to 0.52.5, a part of the runtime first used after its file was replaced fails until the restart: adding a contact
by email is one. An AppImage replaced by hand while its runtime runs is not asked about: the
set-up runs, and the plugins it replaced do not run until `jason runtime restart`. The first run of the macOS login agent and of the
hardened runtime is at a candidate, and the Linux behaviour above that only a real machine shows is built so and not yet
seen. The x64 Mac executable is built and signed and not covered by the suite.

## Taking it off

On macOS, Windows and Linux, Jason is one installation: the Jason Desktop application, which carries `jason`, the command line
your terminal and your agents use. It is removed once, by the one uninstall, which takes off what Jason placed and then
the application. What stays is your data: the data directory (`~/.jason`, or the one `JASON_DATA_DIR` names), unless you
say otherwise, and the harness root (`~/Jason`, or the one `Harness:Root` names), always. The two folders an earlier
version's demo made (see [the demo](#the-demo)) are not your data: the removal takes them off too.

- **Windows.** Remove Jason from Installed apps in Settings, or run `jason uninstall` in a terminal: the two are
  alternatives, one or the other, not both. Either is the one
  uninstall, the `jason` the application carries (`docs/release-and-update.md` §9): it stops the runtime and removes
  nothing when it does not stop, then takes off Open Jason at Login, the `jason-desktop://` link registration when it
  names this application, the `jason` command and the skills `jason install` placed, an older command-line install, an
  earlier demo's marked folders and the updater's cache, and names what it leaves; then the application's folder goes.
  `jason uninstall --purge-data --yes` takes the data directory too; the harness root always stays. The uninstaller's
  start of the application holds its single-instance lock while it runs; where Jason Desktop is still open, or an update
  of it is under way, it says so, takes nothing off, and the uninstaller removes nothing.
- **macOS.** Choose **Uninstall Jason…** in the Jason menu, or the tray's, or run `jason uninstall` in a terminal with
  Jason quit. Either is the one uninstall, with the Windows uninstall's steps and, just before the application, the
  application's own state under `~/Library` and Squirrel's update state. It takes out the job Squirrel leaves loaded
  in launchd after an update, `ai.jasonharness.desktop.ShipIt`, too, and while that job is still installing an update
  it refuses with `update_in_progress` and takes nothing off: wait for the update to end, then run it again. If the
  update never ends, `launchctl print gui/$(id -u)/ai.jasonharness.desktop.ShipIt` shows the job and
  `launchctl bootout gui/$(id -u)/ai.jasonharness.desktop.ShipIt` takes it out. An account with no login session,
  reached over ssh or run by a management tool while it is not signed in at the screen, has no login domain and so no
  such job. The menu
  item asks first, with a box for deleting the data directory too, quits Jason and runs the same uninstall, which
  deletes Jason.app last and writes what it did to the file the dialog names. A refusal from the menu is in that file
  too, and running it again from the menu is reopening Jason and choosing **Uninstall Jason…** again. When Jason will
  not start, run `Jason.app/Contents/Resources/bundle/jason uninstall`.
- **Linux.** Choose **Uninstall Jason…** in the Jason menu, or the tray's, or run `jason uninstall` in a terminal: the
  same one uninstall as on macOS. Jason quits, the runtime is stopped first (nothing more is taken off if it does not
  stop), and for the deb the package `jason-desktop` is taken off next, by your system's own password dialog, so a
  dismissed dialog takes nothing off; then Open Jason at Login, the runtime's start at logon, the `jason` command, the
  skills Jason put in your agents' folders and, for an AppImage, its menu entry, its icons and the copies of its `jason`
  go, the AppImage file last. The data directory stays unless you choose to delete it; the harness root always stays.
  Removing it the system's own way instead (`sudo apt purge jason-desktop`, App Center, or deleting the AppImage) takes
  the application and leaves your account's own files, as it does for any application. For the deb, the runtime's start
  at logon is skipped once its `jason` is gone. For an AppImage it is not: the copy of its `jason` under the data
  directory stays, so `jason` still answers in a terminal and the runtime still starts at sign-in until `jason
  uninstall`. Either way the login and menu entries are hidden. `jason uninstall` is the full clean.
- **On Linux, when Jason will not start**, take off by hand what it placed. Its `jason` is
  `/opt/Jason/resources/bundle/jason` for the deb and each `<data>/desktop/bundle/<version>/jason` for an AppImage.
  1. Read `installed_image` in `<data>/run/runtime.json`. Only when it names that `jason` is the runtime this
     application's: stop it with `<that jason> runtime stop`. A runtime of any other `jason` is another installation's
     and stays.
  2. Run `<that jason> runtime autostart status`. When the `executable` it names is that `jason`, run
     `<that jason> runtime autostart disable`.
  3. Delete Open Jason at Login, `~/.config/autostart/ai.jasonharness.desktop.desktop` (under `$XDG_CONFIG_HOME` when
     that is set), when its `Exec` line starts the AppImage file or the deb's executable.
  4. Delete the `jason` (or `jason-desktop`) wrapper in `~/.local/bin` whose `exec` line runs that `jason`: an
     AppImage's set-up writes one, and for the deb an earlier version's Command Line item may have. Once that
     folder holds no `jason` or `jason-desktop` and nothing else but Jason's `jason-LICENSE` and
     `jason-THIRD-PARTY-NOTICES`, take the line `# added by jason install` and the
     `export PATH="…/.local/bin:$PATH"` line under it out of `~/.zprofile`, `~/.zshrc`, `~/.bash_profile`,
     `~/.bash_login`, `~/.profile` and `~/.bashrc`, wherever they are.
  5. For an AppImage, once nothing runs from them, delete the folders named as versions under `<data>/desktop/bundle/`.
  6. Remove the application: `sudo apt purge jason-desktop` for the deb, which takes `/usr/bin/jason` and Jason's apt
     source with it; for an AppImage delete the file, its menu entry `~/.local/share/applications/jason-desktop.desktop`
     and its icons `~/.local/share/icons/hicolor/*/apps/jason-desktop-app.png` (under `$XDG_DATA_HOME` when that is set),
     then run `update-desktop-database ~/.local/share/applications` so the menu cache no longer names the entry.

## What is not here

Managing Reply accounts beyond connecting and reconnecting one, a marketplace and plugins in frames, and a Linux build
for arm64 are not here. Outside Full access a Claude Code turn loads none of your own configuration, and a Codex turn
does not read your `config.toml`, so the MCP servers it names are not loaded either; in Full access a turn on either
loads yours, as in a terminal, except a turn on a provider's key. Everything in this
page that a real machine shows and only a real machine shows is marked as built so.
