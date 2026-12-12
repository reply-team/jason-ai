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

# Jason 0.53.0-rc.1

Jason 0.53.0 is about telling the team that makes Jason what you think of it, from where you work. Say in your own
words that something went wrong, that you wish Jason did something, or that you have a question about it: your agent
writes one item with you, Jason masks it and shows it to you whole, and it goes only when you say so, as a request made
under your own Reply account and answered by email. Where Jason cannot send it, you get the masked item and the public
place to post it yourself; in this candidate Reply does not take feedback yet, so an item is handed to you to post (see
Known issues). This is the first candidate, 0.53.0-rc.1: it is published as a pre-release for a look before 0.53.0.

## What is new since 0.52.1

**Saying it, and seeing it before it goes**

- **Say it in your own words, in any agent host you installed Jason's skills in, and in Jason Desktop's chat.** "Send
  this to the team", "tell them it's broken", "I have an idea for Jason": your agent writes one item with you, a
  problem, an idea or a question, with a title, what happened or what you want, what you expected and what was tried,
  and your own words quoted exactly as you said them. It leaves out or generalises what the masking cannot recognise,
  such as what a reply said, the details of a deal, or people who are not your contacts in Jason, and keeps Jason's ids,
  error codes, commands and versions as they were printed. The new runtime skill `feedback-on-jason` teaches it.
  [The skill](https://github.com/reply-team/jason-ai/blob/v0.53.0-rc.1/skills/runtime/feedback-on-jason/SKILL.md).
- **Your agent may offer it, once a matter is over.** After any confusion you had about Jason, not only a defect, and
  only once your task is done, your agent may end its message with one line offering to write it up for you to read
  first. It offers once for a matter, and writes nothing and runs no `jason feedback` command until you say yes. Say
  "stop suggesting feedback" and it sets the preference `feedback.level` to `off`, which holds in every later session
  and every agent host on this machine; say it may offer again and it sets `suggest`, the default. A request of your
  own is answered at either level.
  [The preference](https://github.com/reply-team/jason-ai/blob/v0.53.0-rc.1/docs/contracts/preferences/feedback.level.md).
- **The preview shows the item whole, as it would go.** Jason masks it first: your user name, this computer's name and,
  on Windows, its domain; the paths of your home folder, Jason's data and install folders and the harness root, each
  replaced whole (the folders below them stay); each contact's names, company and ways to be reached, as Contact-N and
  Company-N, the same throughout the item; anybody else's email addresses, phone numbers and LinkedIn addresses; and
  keys, tokens and passwords. Jason's own ids, codes, commands and versions stay, and the words Jason, Claude and Reply,
  however capitalised, are never masked alone: a contact Jason Pike is masked as Jason Pike or Pike, and a company
  called Reply not at all. Jason then adds one line of facts: its version, the system, the plugin and its version, and
  the agent host. Your agent shows you the title and the description whole, says what was masked ("two contacts and one
  email address were replaced"), and names the Reply account the item would go under. A preview sends nothing and
  records nothing, and an item that masking cannot make clean is worded again. Each preview that passes gets a mark,
  which the send names; it lasts a day, and a restart of Jason's runtime forgets it.

**Sending it**

- **Only on your word, under your own Reply account, answered by email.** Your agent asks whether to send the item you
  read, and sends it only when you say so; a no sends nothing, and a change ("call it a question") is a new preview,
  shown again. It goes to the team that makes Jason as one request Reply makes under your own Reply account: the
  account of your global default route where that route goes to Reply, else the first Reply account a route binds.
  Where you have more than one, the preview names the others, and you may name one: the item is previewed again under
  it. The answer comes by Reply's email to that account's address, and nothing inside Jason shows the item again.
- **Sending the same preview again makes no second request.** Once a send of a mark made a request, sending the mark
  again is answered with that request. A send that ended without knowing whether its request was made
  (`feedback_outcome_unknown`) is never sent again by its mark, and your agent does not preview the same item again to
  send it: if it went, Reply's email says so. A send runs to its end even when its command stops waiting for it;
  sending the mark again reads what it made.
- **A limit, or Reply busy.** Where you have sent as many items as Reply takes in a day, a send answers
  `feedback_limit_reached`, and where Reply is busy, `feedback_busy`. Nothing was made; the answer says when the next
  may go, where Reply says, and the same mark may be sent again then, on your word.
- **Up to ten files go with an item**, each from 1 byte to 25 MB, named by its path: a screenshot, a log. A file goes
  exactly as it is: nothing in it is masked, and Jason reads only its name and its size. The preview lists each by name
  and size and says that it goes unmasked, and your agent names each one to you before you say to send. Your agent may
  propose a file that bears on the matter, by its name; it goes only on your yes.
- **The file `jason doctor` writes may go**, for a problem with Jason itself: your agent may run plain `jason doctor`,
  read the file and propose it. Your agent never adds a file made with `jason doctor --include-journal`: such a file
  goes only to the support address the README gives under Getting help.
- **What became of each file.** The request is made first, then each file is added to it, one after another, so a send
  with files may take minutes. A file that was not attached leaves the request standing without it, and the item is not
  sent again for it; a file whose end is unknown may or may not be on the request, and is not tried again. A file that
  is gone, or changed size, since the preview stops the send before anything goes (`feedback_file_changed`): preview the
  item again.
- **Where Jason cannot send it, it is handed to you.** Where no Reply account here sends feedback, or Reply refused you
  or failed without making a request, the answer is `handed_over`: you get the masked title and description, whole,
  and a link. A problem goes to the repository's problem form, with the version and the platform filled in, which asks
  for the file `jason doctor` writes, made without `--include-journal`; an idea or a question goes to the repository's
  discussions. That place is public: anyone can read what is posted there, so read the item once more before posting.
  The item's files did not go: add them there yourself, and a file posted there is public too. Posting it is yours;
  your agent posts nothing.
- **In Jason Desktop's chat**, Plan only on either host, and a Codex chat outside Full access, only read and propose:
  there the chat sends nothing and sets no level, and your agent says what it would write, and that the item is
  previewed and sent on your word on Claude Code in Ask first, Auto-edit or Full access, and on Codex in Full access.
  You choose the mode in the menu beside the message box.

**For scripts and plugins**

- **`jason feedback preview` and `jason feedback send`.** `preview` takes the item as a JSON object on standard
  input, `--file -`, with its `kind`, `title`, `text`, `words` and `host`. Each has an option of the same name too, but
  any text a person wrote goes only on standard input, never on a command line, which other programs on the machine can
  read. Files go by `--attach`, repeated, or the object's `files`, made absolute from the folder the command runs in,
  and `--plugin` and `--binding` name another account the preview listed. It answers the masked `title` and
  `description`, how much of each kind was masked, the facts, the `account` and the others it could go under, the
  `files` with `files_masked`, and the `mark`.
  `jason feedback send <mark> --actor human:<name>` sends it: it needs a person by name, and is refused from inside a
  run. It answers `sent`, with the request and each file's `attached`, `not_attached` or `unknown`, or `handed_over`,
  with `hand_over`. Behind them are the Runtime API's `feedback.preview` and `feedback.send`.
  [The Runtime API](https://github.com/reply-team/jason-ai/blob/v0.53.0-rc.1/docs/runtime-api.md).
- **The contract family `feedback.send`**, published beside the operations and never among them: a provider plugin that
  declares `contracts.feedback: [1]` is invoked for it by the runtime for each send, with the binding of the account it
  goes under; no work item names it and no route carries it. It is handed the kind, the masked title and description, a
  key that is the same for every send of the same item, and the files by path, name and size; it makes the request
  first and then adds each file, within five minutes, and answers the request's id, status and moment, with each file's
  outcome. Of its ten failure codes, only `feedback_outcome_unknown` says a request may have been made. The Reply plugin
  package performs it through the Reply CLI's raw call, `reply api`.
  [The contract](https://github.com/reply-team/jason-ai/blob/v0.53.0-rc.1/docs/contracts/feedback/feedback.send.md) and
  [the Reply plugin package](https://github.com/reply-team/jason-ai/blob/v0.53.0-rc.1/plugins/reply/README.md#a-persons-feedback-on-jason).
- **The journal line `feedback_sent`**, one for each send that made a request: its kind, the request's id and status,
  the plugin and its version, the account's binding as a digest, the title and the description by their size and
  SHA-256, and how many files the item had and how many were attached. It never holds the words, nor a file's name,
  path or contents, and no program may subscribe to it.
  [The line](https://github.com/reply-team/jason-ai/blob/v0.53.0-rc.1/docs/contracts/journal/feedback_sent.json).

**The documents**

- **Responsible use** now says that ReplyApp Inc. receives your content only as feedback you choose to send it, what an
  item holds, and that it is processed under ReplyApp Inc.'s privacy policy.
  [Responsible use](https://github.com/reply-team/jason-ai/blob/v0.53.0-rc.1/docs/responsible-use.md).
- **Feedback comes first where a problem is reported.** `jason doctor` now says first that a problem goes to the team
  that makes Jason as feedback, sent on your word, and then gives the public problem form. The README's Getting help,
  the install guide, the handbook and the contribution guide put feedback first too, before the public places.

## Upgrading from 0.52.1

- **Updating from 0.52.1.** Once 0.53.0 is published, Jason Desktop's update item takes it on macOS and Windows, and so
  does `jason update apply` in a terminal; on Linux, a deb takes it with the system's own updates, and an AppImage by
  its own update item or `jason update apply`. The first start of the new version then sets Jason up again, as after
  any update. Jason Desktop's update and `jason update apply` move to the latest release, which a candidate never is:
  this candidate is installed by naming it, under Installing below.
- **The Reply plugin package is 0.21.0.** The first start of Jason Desktop's new version places it, however that
  version came, a deb's update and a package manager's upgrade included, and so does `jason update apply`. Where neither
  runs, `jason plugin install reply --replace` places it. Until it is placed, no Reply account sends feedback, and every
  item is handed to you to post. The oldest Reply CLI it takes is still 0.25.0.
- **This version does not migrate the database.**

## Known issues

- **Reply does not take feedback yet.** Until it does, a send answers `handed_over`, and no request is made: your agent
  gives you the masked title and description and the public place to post them yourself, as "Where Jason cannot send
  it" above says.
- **No published Reply CLI sends a file, or the item's key, yet.** Reply CLI 0.25.0, the latest when this candidate was
  cut, does neither. An item with files is refused before anything goes (`feedback_files_unsupported`), with a message
  that says to update the Reply CLI; until a release that sends a file is out, that update does not help: preview the
  item again without its files, and where it is then handed to you, add the files at the public place yourself, where a
  file is public too. Without the key, by which Reply answers the same item sent again with its first request, an item
  previewed again and sent again makes a second request. An item without files goes as it always would.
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
