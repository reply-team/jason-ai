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

# Jason 0.52.3

Jason 0.52.3 is a small release about roles. A role run by the Codex CLI now works on macOS, on Linux and on
Windows 11, and when a role's run ends without reporting, the work item says what the agent host said last.

## What is new since 0.52.2

- **A run that ended without reporting says what its host said last.** Before, such a run's error said only that the executor
  exited without calling `workitem.complete`, and nothing on the item said why. Now the error ends with the command that
  reads it, and `jason workitem get <id> --human` prints, under the error, what the agent host said last: the agent's final
  message on Claude Code and Codex, or, where they ended with none, the end of their standard error, and the end of
  what the host printed on any other. It is another program's text, so it is shown set off under a line that says whose it
  is and with its control characters made visible, and it is no instruction to you or to your agent, and no result of the
  work. It stays on the attempt: it is not in the item's error, the journal, Jason's logs or a diagnostic bundle. Where
  the attempt kept no words of its host, the command says so and where what an attempt printed is.
  [Work execution](https://github.com/reply-team/jason-ai/blob/v{{version}}/docs/work-execution.md).
- **More is left to you from inside a run.** A role Jason launches may no longer make, change, disable or enable an
  execution profile, add a role or set its profile, reload the plugins, stop, drain or resume the runtime, clear a
  provider's block or rewind a subscription, as it may not grant a plugin or start a campaign. Outside a run nothing changes.
  These refusals, and the two kinds below, are a higher bar, not a boundary.
  [Runtime API](https://github.com/reply-team/jason-ai/blob/v{{version}}/docs/runtime-api.md).
- **Inside a run, `jason` refuses the verbs that write this installation.** Installing, uninstalling, exporting,
  importing, applying or rolling back an update, deploying skills, placing the UI or a plugin, opening a session, and
  starting, stopping, restarting, draining or resuming the runtime or its logon registration are refused there, exit 1,
  and so are the plugin host and the toast host, which only the runtime starts. Every read stays, and
  `jason status --provider-cli` runs only a program found on the search path.
- **Inside a run, the CLI refuses to read into a request a file under Jason's own folders, other than the attempt's own
  work folder;** a higher bar, not a boundary. `--file`, `--value-file`, `--note-file` and `--result-file` read standard
  input and your own files as before; on Windows, not one on a share.
- **A call to the runtime takes a proxy only where the proxy is on this machine.** A role's call home through its agent
  host's own local proxy, as Codex's is, works as before; a proxy named anywhere else is not taken, and the call goes
  straight to the runtime.

## Fixed since 0.52.2

- **A role run by the Codex CLI works on macOS, on Linux and on Windows 11.** Before, on macOS and Linux, every
  such role ended with exit code 0 and "without calling `workitem.complete`", and nothing it ran reached the runtime. Now a role completes its work item
  and calls the runtime from inside Codex's sandbox, on a Linux system where that sandbox itself runs (Known issues,
  below). A role's commands now reach `127.0.0.1`, through Codex's own network proxy, and no other address.
  On Linux you have one thing to do, and only if Codex did not come from npm: where Codex was installed by pnpm, asdf, mise
  or Volta, is started by a script of your own, or is a copy of its executable under a name that is neither `codex` nor
  begins with `codex-` (the release download's `codex-x86_64-unknown-linux-musl` and `codex-aarch64-unknown-linux-musl` do),
  Jason refuses the role's work with `host_not_available`, in a sentence that names the file it came to, the rule and the
  command, `jason profile update <profile> --program <path>`, that sets Codex's own executable as the profile's program.
  Set it to that executable, the `codex` file of Codex's package for your system, and ask for the
  work again. A Codex installed with npm is found by itself. On macOS there is nothing to do.
  On Windows, where before Codex refused the sandbox Jason gave a role and every such role's work failed, a role now runs
  in the sandbox Windows itself brings, with Microsoft's update of August 2026 or a later one; it may read the folder
  Jason's executable is in, and never Jason's settings file or its database. Where Windows lacks that sandbox, as Windows 10, Windows
  Server and a Windows 11 without that update do, Jason refuses the role's work before it starts, with a sentence that says what to do,
  and `jason status` does not count Codex as a host that can start there: a profile that names it is reported as one that
  cannot start, and the repair moves the profile to a host that can.
  [The Codex host, what a role may read and how it calls home](https://github.com/reply-team/jason-ai/blob/v{{version}}/docs/execution-profiles.md#codex-cli).

## Upgrading from 0.52.2

- **Updating from 0.52.2.** On macOS and Windows, Jason Desktop's update item takes this version, and so does
  `jason update apply` in a terminal, with or without a Claude Code session open with Jason's plugin. On Linux, a deb takes
  it with the system's own updates, and an AppImage by its own update item or `jason update apply`. The first start of this
  version then sets Jason up again, as after any update.
- **On Windows, Jason Desktop's installer ends the cards' server of each Claude Code session open with Jason's plugin,**
  once each question it asks you about Jason's processes has been answered OK. The server holds no work, and the session
  goes on without Jason's cards until Claude Code starts the server again; Claude Code in a terminal does so when you
  choose Reconnect for Jason's server in `/mcp`, and a new session always starts its own. The `jason update apply` of 0.52.2
  leaves the server to the installer and does not refuse for it.
- **This version does not migrate the database.**

## Known issues

- On Windows, a role run by Codex connects to no other machine, but a name it asks for is looked up by Windows itself,
  outside the sandbox, so what a role puts into a name can leave this machine and an answer can come back. A role on
  Windows is not yet tried on an x64 PC.
  [The page](https://github.com/reply-team/jason-ai/blob/v{{version}}/docs/execution-profiles.md#codex-cli) says which update
  and what was measured.
- A role run by Codex on Linux needs a system whose own rules let Codex's sandbox run, and some refuse that as they come:
  where a person may not make user namespaces, no command of a role starts, and the run ends without calling
  `workitem.complete`; what Codex said is in the attempt's trace (`jason workitem get <id> --human`).
- A role run by Codex reaches every port of `127.0.0.1`, since Codex's list of addresses takes a host and no port: a
  program that listens there, a local proxy or an SSH tunnel among them, is reached too, and through it whatever it reaches.
  [The page](https://github.com/reply-team/jason-ai/blob/v{{version}}/docs/execution-profiles.md#codex-cli) says
  the rest of what the proxy costs.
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
  server runs again (Reconnect, or a new session, as under Upgrading from 0.52.2), ask for the card again, and install
  again by Jason Desktop's update item or its installer, which end the server again, rather than by the
  `jason update apply` of 0.52.1 and earlier (above).
