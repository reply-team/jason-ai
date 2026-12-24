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

# Jason 0.53.0

Jason 0.53.0 is about telling the team that makes Jason what you think of it, from where you work. Say in your own
words that something went wrong, that you wish Jason did something, or that you have a question about it: your agent
writes one item with you, Jason masks it and shows it to you whole, and it goes only when you say so, as a request made
under your own Reply account and answered by email. It is sent by the Reply plugin package 0.22.0, which Jason 0.52.5
and earlier refuse to load, and a file goes with it only through Reply CLI 0.26.0 or later, whose `reply api` sends
one.

## What is new since 0.52.5

**Saying it, and seeing it before it goes**

- **Say it in your own words, in any agent host you installed Jason's skills in, and in Jason Desktop's chat.** "Send
  this to the team", "tell them it's broken", "I have an idea for Jason": your agent writes one item with you, a
  problem, an idea or a question, with a title, what happened or what you want, what you expected and what was tried,
  and your own words quoted exactly as you said them. Work one of Jason's roles did badly is Jason's too, such as a
  draft or a research result you had to catch; a change you want in a message or a draft is campaign work, not an
  item. Your agent leaves out or generalises what the masking cannot recognise, such as what a reply said, the details
  of a deal, or people who are not your contacts in Jason, and keeps Jason's ids, error codes, commands and versions as
  they were printed. The new runtime skill `feedback-on-jason` teaches it.
  [The skill](https://github.com/reply-team/jason-ai/blob/v{{version}}/skills/runtime/feedback-on-jason/SKILL.md).
- **Your agent may offer it, once a matter is over.** After any confusion you had about Jason, not only a defect, and
  only once your task is done, your agent reads the preference `feedback.level` and may end its message with one line
  offering to write it up for you to read first; it offers none while the quick start runs. It offers once for a
  matter, and writes nothing and runs no `jason feedback` command until you say yes. Say "stop suggesting feedback"
  and it sets the level to `off` under your name, which holds in every later session and every agent host on this
  machine; say it may offer again and it sets `suggest`, the default. A request of your own is answered at either
  level.
  [The preference](https://github.com/reply-team/jason-ai/blob/v{{version}}/docs/contracts/preferences/feedback.level.md).
- **Jason Desktop's Settings has a Feedback section**, after Notifications, with one switch, **Suggest feedback**: on
  while the level is `suggest` or never set, off at `off`. A press writes the other level at once, in your name; while
  it saves, the switch shows what the runtime holds, and a write that fails is said in the section.
  [Jason Desktop](https://github.com/reply-team/jason-ai/blob/v{{version}}/docs/desktop.md).
- **The preview shows the item whole, as it would go.** Jason masks it first: your user name, this computer's name and,
  on Windows, its domain; the paths of your home folder, Jason's data and install folders and the harness root, each
  replaced whole (the folders below them stay); each contact's names, company and ways to be reached, as Contact-N and
  Company-N, the same throughout the item, a name found without its accents too and a number written without its
  country code; anybody else's email addresses, phone numbers and LinkedIn addresses; and keys, tokens and passwords, by
  their shape, by the name before them (`token:`, `--password`), and, wherever they stand, the values the installation
  keeps for its plugins. Jason's own ids, codes, commands and versions stay, but a value the installation keeps secret
  is masked inside them too, and one standing in a secret's place may be masked as a secret. The words Jason, Claude
  and Reply, however capitalised, are never masked alone: a contact Jason Pike is masked as Jason Pike or Pike, and a
  company called Reply not at all. A single word of a contact's company, a name that is an everyday word, and a name of
  two letters are masked only as your contact list spells and capitalises them, so `jason campaign list` stays readable
  beside a contact at Campaign Monitor; a nickname or a misspelling of a name is not found. Jason then adds one line of
  facts: its version, the system, the plugin and its version, and the agent host.
- **Your agent reads the preview back before it shows it to you.** Where a name, a company, a number, an address or a
  key it wrote is still there, it words it otherwise and previews again. Then it shows you the title and the
  description whole, however long, says where it was masked ("contacts were replaced in three places, and an email
  address in one"), and names the Reply account the item would go under. A preview sends nothing and records nothing.
  An item that masking cannot make clean gets no mark, and your agent words it again; where it is refused a second
  time, your agent asks you what to leave out. Each preview that passes gets a mark, which the send names; it lasts a
  day, and a restart of Jason's runtime forgets it.

**Sending it**

- **Only on your word, under your own Reply account, answered by email.** Your agent asks whether to send the item you
  read, and sends it only when you say so; a no sends nothing, and a change ("call it a question") is a new preview,
  shown again. The item goes exactly as its preview showed it, to the team that makes Jason, as a request Reply makes
  under your own Reply account: the account of your global default route where that route goes to Reply, else the
  first Reply account a route binds. Where you have more than one, the preview names the others, and you may name one:
  the item is previewed again under it. The answer comes by Reply's email to that account's address, and nothing
  inside Jason shows the item again.
- **Sending the same preview again makes no second request.** Once a send of a mark made a request, sending the mark
  again is answered with that request, for the mark's whole day. A send that ended without knowing whether its request
  was made (`feedback_outcome_unknown`) is never sent again by its mark, and your agent does not preview the same item
  again to send it, since a new preview is a new mark and may make a second request: if it went, Reply's email says
  so. A send runs to its end even when its command stops waiting for it; sending the mark again reads what it made.
- **A limit, or Reply busy.** Where you have sent as many items as Reply takes in a day, a send answers
  `feedback_limit_reached`, and where Reply is busy, `feedback_busy`. Nothing was made; the answer says once when the
  next may go, where Reply says, as a wait such as "23 hours and 57 minutes", and the same mark may be sent again then,
  on your word, or the item previewed again once the mark's day is over.
- **Up to ten files go with an item**, each from 1 byte to 25 MB, named by its path: a screenshot, a log. A file goes
  exactly as it is: nothing in it is masked, and Jason reads only its name and its size. The preview lists each by name
  and size and says that it goes unmasked, and your agent names each one to you before you say to send. Your agent may
  propose a file that bears on the matter, by its name; it goes only on your yes.
- **The file `jason doctor` writes may go**, for a problem with Jason itself. Your agent runs `jason doctor --dry-run`
  and shows you what it lists, then asks you once whether it may write the file, and only on your yes runs plain
  `jason doctor`, reads the file and proposes it. Your agent never adds a file made with
  `jason doctor --include-journal`: such a file goes only to the support address the README gives under Getting help.
- **What became of each file.** The request is made first, then each file is added to it, one after another, so a send
  with files may take minutes. A file that was not attached leaves the request standing without it, and the item is not
  sent again for it: your agent may offer the file, or anything new, as an item of its own that names the earlier
  request. A file whose end is unknown may or may not be on the request, and is not tried again. A file that is gone,
  or changed size, since the preview stops the send before anything goes (`feedback_file_changed`): preview the item
  again.
- **Where Jason cannot send it, it is handed to you.** Where no Reply account here sends feedback, the preview says so,
  and there is nothing to send; where Reply refused you or failed without making a request, the send answers
  `handed_over`. Either way you get the masked title and description, whole, and a link. A problem goes to the
  repository's problem form, with the version and the platform filled in, which asks for the file `jason doctor`
  writes, made without `--include-journal`; your agent lays the item out in the form's parts for you to paste. An idea
  or a question goes to the repository's discussions. That place is public: anyone can read what is posted there, so
  read the item once more before posting. The item's files did not go, and were never masked: read each before you add
  it there, never add a file made with `jason doctor --include-journal`, and a file posted there is public too. Posting
  it is yours; your agent posts nothing.
- **In Jason Desktop's chat**, Plan only on either host, and a Codex chat outside Full access, only read and propose:
  there your agent runs no `jason feedback` command and sets no level. It says what it would write, and that the item
  is previewed and sent on your word on Claude Code in Ask first, Auto-edit or Full access, and on Codex in Full
  access, which you choose in the menu beside the message box; asked to stop offers, or to offer again, it points you
  to the switch in Settings.

**For scripts and plugins**

- **`jason feedback preview` and `jason feedback send`.** `preview` takes the item as a JSON object on standard
  input, `--file -`, with its `kind`, `title`, `text`, `words` and `host`. Each has an option of the same name too, but
  any text a person wrote goes only on standard input, never on a command line, which other programs on the machine can
  read. Files go by `--attach`, repeated, or the object's `files`, made absolute from the folder the command runs in,
  and `--plugin` and `--binding` name another account the preview listed. It answers the masked `title` and
  `description`, how many places of each kind were masked, the facts, the `account` and the others it could go under,
  the `files` with `files_masked`, the `mark`, and `hand_over` where no account sends feedback; `--human` prints the
  item as a person reads it and, where an account sends it, the send to run on their word.
  `jason feedback send <mark>` sends it in the name of this computer account's user, or of the person
  `--actor human:<name>` names; an actor that is not a person is refused, and so is a send from inside a run. It
  answers `sent`, with the request and each file's `attached`, `not_attached` or `unknown`, or `handed_over`, with
  `hand_over`. Behind them are the Runtime API's `feedback.preview` and `feedback.send`.
  [The Runtime API](https://github.com/reply-team/jason-ai/blob/v{{version}}/docs/runtime-api.md).
- **The contract family `feedback.send`**, published beside the operations and never among them: a provider plugin that
  declares `contracts.feedback: [1]` is invoked for it by the runtime for each send, with the binding of the account it
  goes under; no work item names it and no route carries it. It is handed the kind, the masked title and description, a
  key that is the same for every preview of the same item, and the files by path, name and size; it makes the request
  first and then adds each file, within five minutes, and answers the request's id, status and moment, with each file's
  outcome. Of its ten failure codes, only `feedback_outcome_unknown` says a request may have been made. The Reply plugin
  package performs it through the Reply CLI's raw call, `reply api`, adding each file with its `--form` option and
  sending the key as Reply's `Idempotency-Key` where the CLI sends a header.
  [The contract](https://github.com/reply-team/jason-ai/blob/v{{version}}/docs/contracts/feedback/feedback.send.md) and
  [the Reply plugin package](https://github.com/reply-team/jason-ai/blob/v{{version}}/plugins/reply/README.md#a-persons-feedback-on-jason).
- **The journal line `feedback_sent`**, one for each send that made a request: its kind, the request's id and status,
  the plugin and its version, the account's binding as a digest, the title and the description by their size and
  SHA-256, and how many files the item had and how many were attached. The same request may stand on more than one
  line, where Reply answers a second send of the same item with the request it made first. It never holds the words,
  nor a file's name, path or contents, and no program may subscribe to it. What Jason keeps of each call to the Reply
  plugin package, a `stderr.log` in the call's own folder under `~/.jason/work/plugins/`, holds the path of each file
  the send added or tried to add, since the command that adds a file names it, and nothing of what a file holds or of
  the item's words. Those folders are kept, and nothing cleans them up in this version, so the paths stay until you
  remove them.
  [The line](https://github.com/reply-team/jason-ai/blob/v{{version}}/docs/contracts/journal/feedback_sent.json).

**The documents**

- **Responsible use** now says that ReplyApp Inc. receives your content only as feedback you choose to send it, what an
  item holds, that the files you add go as they are, and that it is processed under ReplyApp Inc.'s privacy policy.
  [Responsible use](https://github.com/reply-team/jason-ai/blob/v{{version}}/docs/responsible-use.md).
- **Feedback comes first where a problem is reported.** `jason doctor` now says first that a problem goes to the team
  that makes Jason as feedback, sent on your word, and then gives the public problem form; after
  `jason doctor --include-journal`, it says that an item of feedback goes without that file. The README's Getting help,
  the install guide, the handbook and the contribution guide put feedback first too, before the public places, and the
  README and the handbook say that where Jason cannot send an item, it gives you the masked item to post in public
  yourself.

## Fixed since 0.52.5

- **The install line on macOS and Linux reads over https alone.** It took an `http://` feed, given with `--feed` or
  `JASON_INSTALL_FEED`, and with curl and with wget it followed a redirect to http, so a release could be read in the
  clear. Every file is now read over https and a redirect is followed to https alone, with curl and with wget; a feed
  given with `--feed` or `JASON_INSTALL_FEED` is a folder, an https address, or http on this machine's loopback address,
  and anything else is refused before anything is read.
  [Installing](https://github.com/reply-team/jason-ai/blob/v{{version}}/docs/INSTALL.md).
- **`--version` takes only a release's version.** What it was given went into the download address as it was. A value
  that is not three numbers, with a pre-release part after them where there is one (`0.53.0`, `0.53.0-rc.2`), is now
  refused before anything is read or installed.
- **The install line reads the release its manifest names.** Installing the latest release, it read every file from the
  latest release's address, so a release published while it ran could hand it one release's manifest and another's
  checksums and package, and the line failed. Once `manifest.json` names the release, `checksums.txt` and the package
  are read from that release's own download path.
- **Four smaller fixes to the install line.** Where Linux has apt and your terminal speaks another language than
  English, a password not given or a package system held by another installation is said as such, and no longer as a
  package not installed whole, since apt now runs in the C locale and its words are read in English (sudo's password
  prompt is in English too); and a password dialog closed with words the line does not know is said as a password not
  given. The checked package is made readable to apt's own user before apt installs it, so that apt need not read it as
  root and say so, unless the temporary folder is inside a home apt cannot enter. On the AppImage's route, the copy of
  `jason` under Jason's data folder is made in a folder of its own, which goes when the line ends, so a copy that failed
  part-way no longer stays behind. And where the line keeps a Jason Desktop older than the release, the command it gives
  to update it runs as copied from a home folder whose name holds a space or an apostrophe.

## Upgrading from 0.52.5

- **Updating from 0.52.5.** On macOS and Windows, Jason Desktop's update item offers 0.53.0, downloads it on your word
  and installs it on your word again, stopping the runtime first; the new version starts it again when it opens. In a
  terminal, `jason update apply` hands the update to the same updater. On Linux, a deb takes it with the system's own
  updates, through Software Updater or `sudo apt update && sudo apt upgrade`; where the runtime still runs 0.52.5 after
  that, the update item reads **Restart Jason and Its Runtime to Finish the Update to 0.53.0**, and the item, or
  `jason runtime restart`, brings the runtime up. An AppImage takes it by its own update item, or by
  `jason update apply` from a terminal with a display, not over ssh, and replaces the file where it is; an AppImage you
  replace by hand while its runtime runs asks nothing about that runtime, and after its first start
  `jason runtime restart` runs the plugins it placed. The first start of the new version then sets Jason up again, as
  after any update. The install line, run over 0.52.5, installs 0.53.0 on Windows and on a Linux with apt once Jason
  Desktop is quit, and while Jason Desktop runs it says so and installs nothing; on a Mac and with an AppImage it keeps
  the Jason you have, for its own update item.
  [Updating](https://github.com/reply-team/jason-ai/blob/v{{version}}/docs/release-and-update.md).
- **On a Mac, after you drag the new Jason over the old one, Jason asks to restart its runtime.** This is so even when
  Jason's window is closed, because its runtime goes on in the background. The question comes when the new Jason first
  opens, before it sets anything up. **Restart** finishes the update. **Later** leaves the old runtime running with the
  plugins it has and sets up nothing of this release, and the question comes again at the next start; a part of the
  runtime not used before the drag may fail until then. `jason runtime restart` in a terminal does it by hand. Until
  the restart, do not run `jason plugin install`, `jason plugin update` or `jason update apply --finish`, and let no
  agent run them, the window's own chat included: they place this release's Reply package, 0.22.0, under the old
  runtime, which refuses it. If one was run, `jason runtime restart` mends it. A runtime of an earlier version that
  shares the data directory but was started from another `jason`, a second Jason.app or a command-line install in a
  folder of its own, is not asked about on any system: it goes on running, may refuse the plugins this release places,
  and those run again after `jason runtime restart`.
  [Updating](https://github.com/reply-team/jason-ai/blob/v{{version}}/docs/desktop.md#updating).
- **The Reply plugin package is 0.22.0, the one that sends feedback.** It replaces the 0.21.1 that 0.52.5 placed: the
  first start of Jason Desktop's new version places it, however that version came, a deb's update and a package
  manager's upgrade included, and so does `jason update apply`; where neither has run, `jason plugin update` does.
  Jason 0.52.5 and earlier refuse it at the reload. A Reply package edited on this machine is left as it is by every
  one of these, and `jason update apply` and `jason plugin update` say so of it: it sends no feedback, so every item is
  handed to you to post, until `jason plugin install reply --replace` puts this release's package in its place and
  drops your edit.
  [The Reply plugin package's changes](https://github.com/reply-team/jason-ai/blob/v{{version}}/plugins/reply/CHANGELOG.md).
- **Going back to 0.52.5.** Jason 0.52.5 refuses the Reply package 0.22.0, and a package refused at the reload keeps
  every plugin from loading, Reply's included, so going back includes putting 0.52.5's own package back. The way back
  depends on how the update came.
  [Going back](https://github.com/reply-team/jason-ai/blob/v{{version}}/docs/release-and-update.md#going-back).
  - **By `jason update apply`:** `jason update rollback` stops the runtime, puts back the packages the update replaced,
    Reply's 0.21.1 among them, and names the one step by hand that puts the application back: quit Jason Desktop, put
    the copy it kept under `~/.jason/desktop/rollback/0.52.5/` back in the place of the application, for an AppImage
    the AppImage file in the place of the file, then `jason runtime start`.
  - **By Jason Desktop's update item:** the same step by hand, with the runtime stopped before the copy goes back:
    quit Jason Desktop, run `jason runtime stop`, put the copy back, then `jason runtime start`, which starts nothing
    over a runtime that still answers.
  - **By apt, on a deb:** `jason update rollback` refuses and prints apt's way instead: between `jason runtime stop` and
    `jason runtime start`, 0.52.5's `jason-desktop-linux-x64.deb` installed again with
    `sudo apt install --allow-downgrades` and held there with `sudo apt-mark hold jason-desktop`, until
    `sudo apt-mark unhold jason-desktop` takes updates again.
  - **Then, after the update item's way or apt's**, and for a Reply package placed after the update,
    `jason plugin install reply --replace`, run on 0.52.5, puts 0.52.5's own package in place of 0.22.0.
  - **Neither the install line naming 0.52.5 nor `jason update apply --version 0.52.5` goes back:** the line keeps a
    later Jason as it is, Jason Desktop updates only to the latest release, and the deb's updates are apt's.
- **A file goes with an item only through Reply CLI 0.26.0 or later.** Its `reply api` sends a file with `--form`,
  and with `--header` the item's key, by which Reply answers the same item sent again with the request it made first.
  With an older CLI, an item with files is refused before anything goes (`feedback_files_unsupported`), saying to
  update it with `npm install -g reply-cli`. An item without files goes with 0.25.0 too, the oldest the package takes,
  but without the key, so the same item previewed again and sent again makes a second request.
- **This version does not migrate the database.**

## Known issues

- **An item with files that is previewed again and sent again puts its files on its first request a second time.**
  Reply answers the same item with the request it made the first time, and the Reply plugin package cannot tell that
  answer from a new request, so it adds each file to it again; with ten files, Reply refuses each, since the request
  holds ten already, and each is said as not attached, though the request has it from the first send. Your agent does
  not send an item again once it went.
- **The Reply package that the first candidate, 0.53.0-rc.1, placed stays as it is.** Updating 0.53.0-rc.1 to
  0.53.0, by its update item or otherwise, takes that package for one edited on this machine and leaves it in place.
  `jason status` then fails its `plugin_package` check, and an item with files is refused with a message to update the
  Reply CLI, which no update mends. `jason plugin install reply --replace` puts 0.22.0 in its place.
- Installing a plugin by an outside author is not in this release. A catalog entry by an author who is not the Reply
  team may be listed, and no command of Jason's places it: `jason plugin install <id>` places only the
  packages a release publishes, and says so, naming `jason plugin info <id>`. A package you copy into your plugins folder
  is loaded as before.
- The `offering-a-plugin` skill ships as a draft: its commands parse against this build, and it has been tried in
  conversations in Claude Code's desktop app only.
- The Plugins card lists the first 100 entries of the catalog and says how many more there are; `jason plugin search`
  lists all of them.
- A `jason plugin remove` stopped between moving the package and the runtime's answer, by a console closed say, can leave
  the package as `plugins/.old-<id>-<n>` in your plugins folder, and a route that still names the plugin then keeps the
  next start from loading any plugin. The page says how to put it back.
  [Plugins](https://github.com/reply-team/jason-ai/blob/v{{version}}/docs/plugins.md).
- In Claude Code's desktop app on Windows (Claude for Windows 19.39161.1), after a press under a card, the plugin strip's
  Install or the agents strip's Refresh, the conversation may not move to the new message: the app refuses the plugin's
  move, so the message and what it brings may be below the window until you scroll down.
  [Cards](https://github.com/reply-team/jason-ai/blob/v{{version}}/docs/cards.md).
