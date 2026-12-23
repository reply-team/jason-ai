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

# Jason 0.52.5-rc.12

Jason 0.52.5 brings the first six of the plugins the Reply team planned for the plugin store: Discord, Microsoft Teams,
Pushover and Resend email carry Jason's notifications to a channel, a phone or an inbox, and HubSpot and Pipedrive write
what Jason did onto the contact or person it concerns. A Plugins page in Jason Desktop takes a plugin
from its installation to a working channel, and `jason plugin set-config`, `jason notification name` and
`jason notification test` do the same from a terminal. It also mends Telegram, whose chat id written in `settings.json`
never reached the chat, and ntfy and Slack, which had the same fault for a topic or a channel of digits only; the command that places a plugin
now names the right host to grant; the runtime's status says when a notification channel cannot deliver; and a
subscribing plugin that is tried again runs when its wait ends. Each new plugin is placed by `jason plugin install <id>`.

## What is new since 0.52.4

- **Jason's notifications reach a Discord channel.** A new plugin of Jason's own, `discord`, posts the pointer Jason
  sends when something waits for you or went wrong to one channel, through an incoming webhook you make in Discord. The release
  publishes its package, and `jason plugin install discord` places it. The webhook's id and its
  token, the part of the webhook's URL that can post, are read only from `Plugins:Config:discord` or variables you
  grant, so the plugin host masks both in every line it writes. The message is sent with no mention parsed from it.
  [The Discord plugin](https://github.com/reply-team/jason-ai/blob/v{{version}}/plugins/discord/README.md).
- **What Jason did lands on the HubSpot contact.** A new plugin of Jason's own, `hubspot`, adds one note to the HubSpot
  contact for each message Jason sent, once a read of its status finds it sent, each reply and Jason's verdict on it, each
  bounce and each opt-out, as soon as Jason writes the fact down. A message sent straight away
  gets no note until a role or a person asks Jason to check it, or Jason checks it after a bounce; one scheduled for a set
  time is checked about 15 minutes after that time. It writes facts and classification, never a reply's text. It changes
  no field a person set
  and deletes nothing in HubSpot. With `create_contacts` on, it creates a contact only for a message Jason sent, by any
  channel, and makes it at the person's email address, with no note of an earlier opt-out; a bounce, a reply, a verdict
  or a send read from the account's events about an address HubSpot does not hold is skipped. In a campaign whose
  messages a provider's own sequence sends, creating makes no contact, since those steps are read only as events. The contact is found by the person's email address, which travels only in the body of HubSpot's requests, the
  lookup and, where creating is on, the creation, never in a request's path or a log line. A fact handed to the plugin
  again, after a restart, a retry or a rewind, finds its note and writes no second, except in the few cases its README
  lists, such as within moments of the first, before HubSpot's search shows it. Notes are read 100 to a page, and the
  package asks for 512 MiB of memory, so a contact with long notes is read and the note written. An installation that
  lowered `Plugins:Limits:MaxMemoryMb` below 512 refuses the package until the ceiling is raised or the package removed,
  as its README says. A read of the person whose answer was lost is tried again. A token that stops working, or
  HubSpot's daily limit, leaves the lines in between unwritten until you rewind them, and the README says how. The
  release publishes its package, and `jason plugin install hubspot` places it; it takes one HubSpot token, saved on the
  Plugins page or given with `jason plugin set-config hubspot token`, both of which write it to `settings.json`, or given
  as a variable of the runtime's environment to keep it out of that file. Its README lists what HubSpot's published documentation leaves
  open.
  [The HubSpot plugin](https://github.com/reply-team/jason-ai/blob/v{{version}}/plugins/hubspot/README.md).
- **Jason's notifications reach your phone through Pushover.** A new plugin of Jason's own, `pushover`, sends the pointer
  Jason sends when something waits for you or went wrong to your Pushover account or a delivery group, as one ordinary message
  to every device on it. The release publishes its package, and `jason plugin install pushover` places it. The application's
  token and your user key are both secrets: they are read only from `Plugins:Config:pushover` or variables you grant, and
  travel in the body of the request, never in its address, so the plugin host masks them in every line it writes.
  [The Pushover plugin](https://github.com/reply-team/jason-ai/blob/v{{version}}/plugins/pushover/README.md).
- **Jason's notifications reach a Microsoft Teams channel or chat.** A new plugin of Jason's own, `teams`, posts the
  pointer Jason sends when something waits for you or went wrong as an Adaptive Card, through a Workflows flow you make
  in Teams with the trigger "When a Teams webhook request is received". The release publishes its package, and
  `jason plugin install teams` places it. The flow's whole URL is its one secret: it is pasted as copied into
  `Plugins:Config:teams:url` or a variable you grant, never into the binding, the plugin host masks it in every line it
  writes, and the plugin repeats no part of it in a failure. A URL that is not https or carries no `sig` parameter is
  refused before any request. Its host is your tenant's, an environment's host under `environment.api.powerplatform.com`
  as a flow's URL gives it today, so you grant it by name. Any 2xx from the flow's host counts as delivered, and means the
  flow accepted the request, not that Teams showed the card.
  [The Microsoft Teams plugin](https://github.com/reply-team/jason-ai/blob/v{{version}}/plugins/teams/README.md).
- **Jason's notifications reach an inbox, by email through Resend.** A new plugin of Jason's own, `resend-email`, sends the
  pointer Jason sends when something waits for you or went wrong as one plain-text email, through your Resend account. The
  release publishes its package, and `jason plugin install resend-email` places it. The API key, the sender and the
  recipient are read only from `Plugins:Config:resend-email` or from variables you grant, never from the binding, and none
  of the three is written to a log line or repeated in a failure. Resend's test sender writes only to your own account's
  address; any other recipient needs a sender on a domain you have verified in Resend.
  [The Resend email plugin](https://github.com/reply-team/jason-ai/blob/v{{version}}/plugins/resend-email/README.md).
- **What Jason did lands on the Pipedrive person.** A new plugin of Jason's own, `pipedrive`, adds one note to the
  Pipedrive person for each message Jason sent, once a read of its status finds it sent, each reply and Jason's verdict on
  it, each bounce and each opt-out, as soon as Jason writes the fact down. Which sends Jason checks by itself, and which
  wait for a role or a person to ask, is as for the HubSpot plugin above. It writes facts and
  classification, never a reply's text. It changes no field a person set, deletes nothing in Pipedrive and creates no deal; it creates a person only for a message Jason sent, by any
  channel, at the person's email address and with no note of an earlier opt-out, and only where you turn `create_persons`
  on, so in a campaign whose messages a provider's own sequence sends, creating
  makes no person, since those steps are read only as events. The person is found by an exact search for the email address, which Pipedrive's API takes in the
  search's query, so the address is sent to Pipedrive there; it is in no log line, failure or envelope of Jason's, and the
  token travels in a header, never in a URL. Where several persons hold the address, the note goes to the one with the
  lowest id, every time while the persons holding the address do not change. A fact handed to the plugin again, after a
  restart, a retry or a rewind, finds its note on the person's list of notes and writes no second, except in the few
  cases its README lists, such as two attempts writing the same fact at the same moment. With creating persons on, the plugin reads the
  hundred newest persons from Pipedrive's list, which is not the search, before it makes one, so two sends to one new
  address, or a run tried again after it failed past the create, find the person already made; a second person can still
  follow where Pipedrive's list does not show a new person in time either, which its pages do not say, or where more than a
  hundred persons were added meanwhile. A create whose answer was lost is not tried again: it ends saying so, for you to
  look in Pipedrive and rewind. A read of the person whose answer was lost is tried again. A token that stops working, or the company's daily budget of requests, leaves the lines in between
  unwritten until you rewind them, and the README says how. The release publishes its package, and
  `jason plugin install pipedrive` places it; it takes one Pipedrive user's API token, saved on the
  Plugins page or given with `jason plugin set-config pipedrive token`, both of which write it to `settings.json`, or
  given as a variable of the runtime's environment to keep it out of that file. Its README lists what Pipedrive's documentation leaves open. Where the HubSpot and the Pipedrive plugins are both granted a kind, they share its one
  chain, HubSpot first unless `Subscriptions:Order` says otherwise, so a line the first one fails is withheld from the
  second until the kind is rewound; both READMEs say so.
  [The Pipedrive plugin](https://github.com/reply-team/jason-ai/blob/v{{version}}/plugins/pipedrive/README.md).
- **A Plugins page takes a plugin from its installation to a working channel.** The console in Jason Desktop gains
  **Plugins**, after Accounts in the sidebar, with the number of installed plugins that wait on you or
  have an update. The page is one list, of every installed plugin, every package this release publishes and you have not
  installed, and what the catalog says is coming soon, each with its description and its kind, with a search that
  narrows it by every word typed and six filters with their counts above it (**Needs setup**, **Cannot deliver**,
  **Update available**, **Working**, **Not installed**, **Coming soon**, all but the last ticked as you arrive), in fixed
  groups, those that need you first. An installed plugin has one state word, **Needs setup**, **Cannot deliver**,
  **Unavailable**, **Off** or **Working**, a line saying what is left to do or what happened last, one act (Fix, Set
  up, Update or Open) and **Remove**. A plugin's own page walks through its **Settings** (**Save**, **Replace** and **Clear**; a
  value is never shown again once saved), the **Access** it asks for (**Allow** and **Take back**, one entry at a time or
  all the kinds of facts at once), for a notification plugin its switch, **Name it as a channel**, **Change** to name it again, and **Send a test**,
  and **Check**, what its last notification did, and for a subscriber what it writes: each kind with its last run and how
  it ended, a run's history, and **Send earlier facts**, which sends one kind you choose since a day, after a
  confirmation that names the other plugins that kind's chain holds. A subscriber whose last run failed reads **Cannot
  deliver** with the failure's code, and a run the plugin skipped never reads `written`. Where a plugin may reach a host of
  your own, as Microsoft Teams, ntfy and the journal forwarder may, **Allow a host of your own** grants it from the page.
  In Jason Desktop, **Install**, **Update** and **Update all** act on the packages this release publishes, from each
  row, and **Remove** on any installed package, one this release does not publish said as one that cannot be put back
  from the page; in a desktop of an earlier version, each package not installed shows the command `jason plugin install <id>`. In Jason
  Desktop, **Find a plugin in a new chat**, beside the search, opens a chat that asks what you want Jason to work with,
  where the AI suggests a plugin from the catalog and installs one only on your yes. Every other act is a command a person or an agent could type, and
  the page runs it through the runtime in your name. The Connect panel's four plugin cards, for Slack, Telegram, ntfy
  and the journal forwarder, are replaced by one card with **Open Plugins**; what they had set up, the settings and the
  access, carries over and shows on the page as set, and only the journal forwarder, whose kinds of facts no card ever
  allowed, still asks for them there.
  [Jason Desktop](https://github.com/reply-team/jason-ai/blob/v{{version}}/docs/desktop.md#plugins),
  [the console](https://github.com/reply-team/jason-ai/blob/v{{version}}/docs/ui.md#plugins).
- **A notification plugin is named, and any channel is tested, from the command line.**
  `jason notification name <id> --binding '<json>' --actor human:<Name>` names an installed notification plugin as a
  channel with the binding that says where it delivers, in force at once with no restart; the binding is checked first
  as a notification would check it, and one that would not be tried is refused with nothing written. In Windows
  PowerShell 5.1, which takes the double quotes out of the JSON, give the binding from a file with `--binding-file <path>`;
  the refusal of a binding that is not JSON says so.
  `jason notification test <channel> --actor human:<Name>` sends one channel, the toast or a named plugin, a test now
  and says what it did: delivered, or failed with the code and the detail. A test counts toward nothing. The journal records
  each act by a kind of its own, `notification_channel_named`, by the names of the binding's properties the plugin
  declares and a count of any others, never their values, and `notification_tested`, and the journal forwarder declares both, so a person can grant them.
  [Notifications](https://github.com/reply-team/jason-ai/blob/v{{version}}/docs/notifications.md).
- **Every plugin of Jason's own says which settings it reads, and `jason plugin list` says which are set and which are
  missing.** All eleven packages this release publishes move to a new version for that: Slack and ntfy to 1.1.1,
  Telegram and Microsoft Teams to 1.1.2, Pushover, Discord and the Resend email plugin to 1.1.3, HubSpot and Pipedrive to 1.1.5, the journal
  forwarder to 1.12.2 and Reply to 0.21.1. Each manifest lists its settings under `config`: the key, what it is called, whether it is a secret,
  whether the plugin cannot work without it, and the variable of the environment that stands in for it; HubSpot's
  `create_contacts` and Pipedrive's `create_persons` take `true` or `false`, and ntfy and Reply say they read none. A
  runtime older than 0.52.5 refuses a manifest with that section, so a package of this release does not go back with an
  older runtime: [Updating](https://github.com/reply-team/jason-ai/blob/v{{version}}/docs/release-and-update.md) says
  how to put the older one back. Discord, Microsoft Teams and the Resend email plugin no longer write the name of a
  destination a channel is named with into a failure, whose line every subscriber of its kind reads: they name the
  setting that is missing and say that `jason plugin list` names it. For the same reason ntfy no longer writes its
  server's address into the failure of a server that did not answer. Nothing else the plugins do changes, and no setting
  is entered again. `jason plugin list --human` and the `plugin_grants` check of `jason status` no longer ask you to
  grant a variable that stands in for a setting holding a value, such as a token kept in the settings file or in a
  `JASON_` variable: the plugin reads the setting first, so the grant would add nothing. The Plugins page never counted
  such a variable as setup left to do. The READMEs of these plugins also say how to set one up without damaging the file
  you already have: where they show a block of `settings.json`, the commands (`jason plugin grant`, `jason plugin
  set-config`, `jason notification name`, `jason route set`) come first, and the block is said to hold keys to add to
  the file's one `Plugins` and `Notifications` objects, never to paste in place of it. Each notification plugin's README
  says when the first notification comes: nothing in the first minute after the runtime starts, a burst only after about
  60 quiet seconds, and after one that reached anybody the next waits `Notifications:MinIntervalMinutes`, 30 by default,
  while `jason notification test` does not wait. The Pushover README says that an account with no active device is
  still accepted by Pushover, so Jason records `delivered` and nothing reaches a phone.
- **A plugin's settings are given from the command line.** `jason plugin set-config <id> <key> --actor human:<Name>`
  gives one setting the plugin's manifest declares its value, and `jason plugin unset-config` takes it out, in force at
  once with no reload to run. The value is read from standard input and never from the command line, and at a terminal
  it is asked for and not shown as you type, so a token stays out of your shell's history and off the screen; in a
  terminal whose input is not the console, such as mintty or `ssh` without `-t`, pipe the value in. A key the
  manifest does not declare is refused with nothing written, and so are a value with a line break or white space at an
  end, a text a switch does not list and a setting a `JASON_` variable gives. `jason plugin list` says which settings are
  set and which are missing, never a value. The journal records each change as `plugin_config_updated`, by the setting
  the manifest declares and never its value, and the journal forwarder 1.12.2 declares it, so a person can grant it.
  [Plugins](https://github.com/reply-team/jason-ai/blob/v{{version}}/docs/plugins.md#4-installing-reloading-and-listing).

## Fixed since 0.52.4

- **Telegram sends to a chat named by its id, ntfy to a topic of digits only, and Slack to a channel of digits only.**
  Since Jason 0.32.0, a Telegram chat id written in `settings.json` never reached the chat. That is the form the Telegram
  plugin's README shows, and what Jason Desktop's Telegram setup has written since 0.34.0 when you type an id, so a
  channel set up that way in the desktop was silent too. The settings file is read through a store that turns a value of
  digits back into a number, quoted or not, and the plugin took text only: every notification ended `not_attempted`
  `binding_invalid` with the detail `/chat type`, nothing was sent, and `jason runtime status` said `binding_invalid` of
  the channel. A chat named by its `@name` was sent. The ntfy plugin had the same fault for a topic of digits only, and
  the Slack plugin for a channel name of digits only (`/channel type`), whether written by hand or by Jason Desktop's
  Slack setup. The Telegram plugin from 1.0.3, the ntfy plugin from 1.0.6 and the Slack plugin from 1.0.1 take the
  number and send it as text, and this release publishes 1.1.2 of the Telegram plugin and 1.1.1 of the other two. A Slack channel whose name the settings file reads as another number, such as `1e5` or `2.0`, reaches the
  channel of that number's digits (`100000`, `2`); the Slack plugin's README says to write such a channel by its id.
  What brings them depends on how you update Jason. Jason Desktop's update item places them when the new version first
  starts, with nothing to type. In a terminal, `jason update apply` replaces them and prints lines such as
  `plugins: telegram 1.0.0 -> 1.1.2`. After a package manager's upgrade (Homebrew, winget or apt), which runs no
  `jason update apply`, run `jason plugin update`, or `jason plugin update telegram`, `jason plugin update ntfy` or
  `jason plugin update slack` for one of the three. A package edited on this machine is left as it is, and
  `jason plugin install <id> --replace` brings this release's, dropping the edit. A package that was never placed here
  is placed by `jason plugin install <id>`: `telegram`, `ntfy` or `slack`. After that, the same setting works, a chat id
  set through Jason Desktop or written as a number in `settings.json` included: no setting is entered again, and your
  settings stay as they are.
  [The Telegram plugin](https://github.com/reply-team/jason-ai/blob/v{{version}}/plugins/telegram/README.md),
  [the ntfy plugin](https://github.com/reply-team/jason-ai/blob/v{{version}}/plugins/ntfy/README.md),
  [the Slack plugin](https://github.com/reply-team/jason-ai/blob/v{{version}}/plugins/slack/README.md).
- **`jason plugin install` no longer offers a plugin's declared host as the one to grant:** for a plugin that may reach a
  host of your own, such as a Teams flow or your own ntfy server, the next step it prints (and `jason plugin list` and
  `jason plugin reload` print the same) asks you to grant the host of the address the plugin sends to, the one you set
  or, where you set none, the plugin's default, with its port where that is not the scheme's default, and names the host
  the plugin declares, such as `ntfy.sh`, only as its default or an example, which may not be that host.
- **`jason runtime status --human` says when a notification channel cannot deliver:** a channel whose plugin is not loaded,
  or whose settings its plugin refuses, now reads `cannot deliver` with the reason, as `jason status` says, where it read
  `on, nothing sent yet`.
- **A subscribing plugin that is tried again after a failure, the HubSpot, Pipedrive or journal-forwarder plugin say, now
  runs again when its wait ends.** Before, it sometimes waited until a line of another subscribed kind was written, or,
  with no such kind or with `Subscriptions:MaxParallel` at 1, until Jason started again.
- **`jason update apply` says what to do when Jason Desktop's updater refuses a candidate.** Jason Desktop's updater
  takes stable releases only, so a pre-release asked for was refused as not offered, with the advice to run
  `jason update apply` again, which would plan from the latest stable release and not from the candidate. The refusal now
  says that a candidate is installed by its own installer: on Windows `jason-desktop-windows-x64-setup.exe`, on macOS by
  replacing Jason.app with the one on its disk image. A refusal of a stable version keeps its advice.
- **`jason suppression add` now refuses a channel that is none of email, phone, whatsapp and linkedin and that no contact
  here has**, such as `domain`, since such an entry stopped nobody; a channel a contact here has is still taken, so a
  script that puts its own channel on the register before the contacts must bring the contacts first. An earlier `domain`
  entry stays listed and stops nobody: lift it with `jason suppression remove`.
- **A runtime that Jason Desktop's set-up starts finds your programs again.** On a Mac and on Linux, a runtime the set-up
  started, once Homebrew's upgrade, an installer or its own taking over of a command-line Jason had stopped the one before,
  was given the short search path of an application opened from the Finder or the menu. A plugin whose program is
  elsewhere, Reply's `reply` in a folder your shell's profile names say, was unavailable (`executable_missing`) until
  `jason runtime restart` in a terminal. It now has the search path of your login shell.
- **On Windows, Jason Desktop's chat runs on a Claude Code installed with npm, as its own Install button does.** Claude
  Code's npm package now starts its program directly, and Jason Desktop knew only the older form: Connect said that the
  version could not be read, and Start that there was no AI host. Roles already set up to run on it went on running. With
  npm 12, which skips a package's install script, install it with
  `npm install -g @anthropic-ai/claude-code --allow-scripts=@anthropic-ai/claude-code`, or with Claude Code's own installer.
- **Jason no longer guesses at a date.** `01/02/2027 10:00` was read as January 2, a bare `10:00` as today and `2 Jan` as a
  day of 2002, with no warning. Every date and time you or an agent gives, on the command line and through the Runtime
  API, is now read as ISO-8601 alone, and anything else is refused with an example of what to write.
- **After a refused plugin reload, `jason status` and the Plugins page say how many plugins are still in force;** after a
  start that loaded none, both say that nothing is loaded.
- **While Jason is stopped, Jason Desktop says that it is not running and how to start it,** and Settings no longer shows it
  as running.
- **After `jason ui revoke --all`, Reload, or a restart of the runtime, pairs Jason Desktop's window again** and comes back
  to the page it showed.
- **On a machine with no npm, Connect and Start say how to get it,** so that Claude Code or Codex can be installed from there.
- **`Europe/Kyiv`, `America/Nuuk` and `Pacific/Kanton`, and their older names, are taken as time zones** wherever the system
  knows either name, Windows 10 and current Debian and Ubuntu among them.
- **A campaign or a project can no longer be given a name nobody can see,** and renaming an agent in the window drops an
  invisible mark pasted along with its name.

## Upgrading from 0.52.4

- **On a Mac, after you drag the new Jason over the old one, Jason asks to restart its runtime.** This is so even when
  Jason's window is closed, because its runtime goes on in the background. The question comes when the new Jason first
  opens, before it sets anything up. **Restart** finishes the update. **Later** leaves the old runtime running with the
  plugins it has and sets up nothing of this release, and the question comes again at the next start; a part of the
  runtime not used before the drag may fail until then. `jason runtime restart` in a terminal does it by hand. Until the
  restart, do not run `jason plugin install`, `jason plugin update` or `jason update apply --finish`, and let no agent run
  them: they place this release's packages under the old runtime, which refuses them. If one was run, `jason runtime
  restart` mends it. A runtime of an earlier version that shares the data directory but was started from another `jason`,
  a second Jason.app or a command-line install in a folder of its own, is not asked about on any system: it goes on
  running, may refuse the plugins this release places, and those run again after `jason runtime restart`.
  [Updating](https://github.com/reply-team/jason-ai/blob/v{{version}}/docs/desktop.md).
- **The plugins you placed are brought to this release's versions, except one you edited.** Jason Desktop's update item
  places them when the new version first starts, with nothing to type, and in a terminal `jason update apply` does. After
  a package manager's upgrade (Homebrew, winget or apt), which runs no `jason update apply`, run `jason plugin update`, or
  `jason plugin update telegram`, `jason plugin update ntfy` or `jason plugin update slack` for one of the three whose fix
  this release brings. Every package of Jason's own moves in this release, since each now declares its settings, so
  `jason plugin update` replaces every one you placed, the journal forwarder and Reply included. A package edited on this machine, such as an ntfy package changed for your own server, is left as
  it is by every one of these, and an edited Telegram, ntfy or Slack keeps the fault this release mends;
  `jason update apply` and `jason plugin update` say so of it. `jason plugin install <id> --replace` puts this release's
  package in its place and drops your edit. No setting is entered again, and your settings stay as they are.
- **A plugin you installed after the update is taken off before going back to 0.52.4**, with `jason plugin remove <id>`:
  `jason update rollback` puts back only the packages the update replaced, and 0.52.4 refuses every package of this
  release, so with one left in place the runtime you went back to loads no plugin at all, Reply's included
  ([Updating](https://github.com/reply-team/jason-ai/blob/v{{version}}/docs/release-and-update.md)).
- **The six new plugins are not placed for you.** Place one with `jason plugin install <id>`: `discord`, `hubspot`,
  `pushover`, `teams`, `resend-email` or `pipedrive`.
- **A script that gives Jason a date in another form than ISO-8601 is now refused.** Write `2027-01-02`, `2027-01-02T10:00`
  or `2027-01-02T10:00:00Z`; one with no offset is read as UTC, as before, and `jason subscription rewind --since` and
  `jason logs --since` still ask for the offset. White space around the value and a comma before the fraction are refused too.
- **This version does not migrate the database.**

## Known issues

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
