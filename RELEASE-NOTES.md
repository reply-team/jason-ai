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

# Jason 0.52.4

Jason 0.52.4 brings the plugin store to Jason. You can now see which plugins exist, including the ones the Reply team plans
and has not built, look at one in full, keep the plugins you placed in step with the release, take one off, and, if you
write plugins, check a package, start a new one from a skeleton and open the form that lists it in the store's catalog.
Your agent can offer a plugin from the conversation when you ask for something Jason does not connect to yet.

## What is new since 0.52.3

- **`jason plugin search` and `jason plugin info` read the plugin store's catalog.** The catalog is one file, kept at
  `plugins.jasonharness.ai`, that lists Jason's own plugins and the ones the Reply team plans. `jason plugin search` with
  no words lists every entry briefly: its id, name, state, kind and tags. With words, it keeps the entries that contain
  every word. `jason plugin info <id>` prints one entry whole. A plugin that is **ready** is one this release can place
  for you with `jason plugin install <id>`. A plugin marked **Coming soon** is planned: it has no package, no version and
  no install command, and nothing can install it. Offline, the two verbs say so and exit 1; nothing else needs the
  catalog, and `jason status` never reads it.
  [Plugins](https://github.com/reply-team/jason-ai/blob/v{{version}}/docs/plugins.md).
- **`jason plugin update` and `jason plugin remove` look after the packages placed here.** `jason plugin update [<id>]`
  brings each placed package that this release publishes to the release's version, and says of each whether it was
  updated, was already current, was left or failed. A package you built or edited here is left as it is. After a package
  manager's upgrade, which runs no `jason update apply`, it is the command that brings the packages along. `jason plugin
  remove <id>` takes a placed package off: the runtime reloads without it, and only then is the folder deleted; where the
  runtime refuses, for a route that still names the plugin say, or nobody answers, the package is put back as it was,
  unless the plugins the runtime runs do not hold it: such a package is taken off whatever the reload answers, so two
  broken packages never keep each other in. Neither touches a grant, a configuration, a notification channel or a route,
  and the answer names the settings that are left; a notification channel left there stops delivering.
  [Plugins](https://github.com/reply-team/jason-ai/blob/v{{version}}/docs/plugins.md).
- **For a plugin's author: `jason plugin validate`, `jason plugin new` and `jason plugin submit`.** `jason plugin
  validate <dir>` holds a package in a folder of this machine to the checks a reload makes and gives its digest, and loads
  nothing: the plugins in force stay as they are. It is a new operation of the Runtime API, `plugin.validate`. `jason
  plugin new <id> [--kind provider|notification|subscriber]` writes a skeleton to start from as a new folder in your
  plugins folder, never over one, and each skeleton passes `plugin validate`. `jason plugin submit <dir>` checks the
  package the same way, then opens in your browser, or prints, the form on github.com that lists it in the catalog, or
  updates its listing; you fill it in and send it there. Jason sends nothing.
  [Plugins](https://github.com/reply-team/jason-ai/blob/v{{version}}/docs/plugins.md),
  [the Runtime API](https://github.com/reply-team/jason-ai/blob/v{{version}}/docs/runtime-api.md).
- **Two cards in Claude Code's desktop app show the catalog.** The Plugins card lists every entry with its state, what is
  Official, what is placed here and its tags. The card of one plugin is the one your agent draws when it offers it.
  A card installs nothing: a plugin is installed on your yes, in words or by one press of Install, a button right under
  the card of one plugin, which sends a sentence as your own message. A plugin placed here is said as placed, with its
  version, and is not offered for install again.
  [Cards](https://github.com/reply-team/jason-ai/blob/v{{version}}/docs/cards.md).
- **Your agent offers a plugin when you ask for one.** A new skill, `offering-a-plugin`, loads when you name a tool,
  channel or service Jason does not work with for you yet, or ask what Jason connects to. Your agent reads the catalog's
  brief list, looks closer at one entry only when it may fit, and offers it in one sentence that says whether it is ready
  or only planned. It reads the catalog only then, never at a session's start, and writes nothing into your memory files.
  `customising-jason`, `quick-start` and `managed-campaign-work` point to it.
- **In Jason Desktop's chat, and inside a run.** In the chat, `plugin search` and `plugin info` run with no card in
  every mode, Plan only included, and `--catalog` is refused in every mode. On Claude Code, Ask first and Auto-edit show
  `plugin remove` as a card in every form, since it may take off a package of your own that no release puts back, and
  `plugin update` as one with `--feed`, the form that names another source; Plan only refuses both, and Full access
  runs both with no card, as it runs every command that names none of Jason's own settings, data or variables. Inside a
  role's run, `plugin update`, `plugin remove`, `plugin new` and `plugin submit` are refused with `plugin install`, and
  so is `--catalog`.
  "Allow for this chat" is no longer offered for a command that runs a file or a program the agent may change before
  it runs again, such as `source`, `eval`, `ssh` or `git config`: each run of one is asked again; the chat's page lists
  them.
  [Jason Desktop](https://github.com/reply-team/jason-ai/blob/v{{version}}/docs/desktop.md).
- **What leaves your machine.** `jason plugin search`, `jason plugin info`, `jason plugin submit` and the two cards fetch
  one file, the catalog, from the plugin store's site, which GitHub Pages serves: one `GET` that identifies only the Jason
  version, and nothing you typed. The words you search for are matched on your machine after the file has arrived, and are
  never sent. `jason plugin update` reads the release feed, as `jason plugin install` does, and `jason plugin remove`
  reads nothing on the web.
  [Responsible use](https://github.com/reply-team/jason-ai/blob/v{{version}}/docs/responsible-use.md).
- **Jason's notifications reach a Discord channel.** A new plugin of Jason's own, `discord`, posts the pointer Jason
  sends when something waits for you or went wrong to one channel, through an incoming webhook you make in Discord. The release
  publishes its package, and `jason plugin install discord` places it. The webhook's id and its
  token, the part of the webhook's URL that can post, are read only from `Plugins:Config:discord` or variables you
  grant, so the plugin host masks both in every line it writes. The message is sent with no mention parsed from it. The
  plugin is proven against Discord's published documentation only, by tests against a stand-in that answers as that
  documentation says; it has not yet sent a message to Discord itself.
  [The Discord plugin](https://github.com/reply-team/jason-ai/blob/v{{version}}/plugins/discord/README.md).
- **What Jason did lands on the HubSpot contact.** A new plugin of Jason's own, `hubspot`, adds one note to the HubSpot
  contact for each message Jason sent, each reply and Jason's verdict on it, each bounce and each opt-out, as soon as
  Jason writes the fact down. It writes facts and classification, never a reply's text. It changes and deletes nothing in
  HubSpot, and it creates a contact only where you turn `create_contacts` on. The contact is found by the person's email
  address, which travels only in the body of HubSpot's lookup, never in a request's path or a log line. A fact handed to
  the plugin again, after a restart, a retry or a rewind, finds its note and writes no second, except within moments of
  the first, before HubSpot's search shows it, or where one send's two kinds are handled side by side in those moments,
  or give it moments more than a day apart, as its README says. A token that stops working, or HubSpot's daily limit, leaves
  the lines in between unwritten until you rewind them, and the README says how. The release publishes its package, and `jason plugin install hubspot` places
  it; it takes one HubSpot token, given in the runtime's environment rather than in `settings.json`. The
  plugin is proven against HubSpot's published documentation only, by tests against a stand-in that answers as that
  documentation says; it has not yet written to a real HubSpot account, and its README lists what that leaves open.
  [The HubSpot plugin](https://github.com/reply-team/jason-ai/blob/v{{version}}/plugins/hubspot/README.md).
- **Jason's notifications reach your phone through Pushover.** A new plugin of Jason's own, `pushover`, sends the pointer
  Jason sends when something waits for you or went wrong to your Pushover account or a delivery group, as one ordinary message
  to every device on it. The release publishes its package, and `jason plugin install pushover` places it. The application's
  token and your user key are both secrets: they are read only from `Plugins:Config:pushover` or variables you grant, and
  travel in the body of the request, never in its address, so the plugin host masks them in every line it writes. The plugin
  is proven against Pushover's published documentation only, by tests against a stand-in that answers as that documentation
  says; it has not yet sent a message to Pushover itself.
  [The Pushover plugin](https://github.com/reply-team/jason-ai/blob/v{{version}}/plugins/pushover/README.md).
- **Jason's notifications reach a Microsoft Teams channel or chat.** A new plugin of Jason's own, `teams`, posts the
  pointer Jason sends when something waits for you or went wrong as an Adaptive Card, through a Workflows flow you make
  in Teams with the trigger "When a Teams webhook request is received". The release publishes its package, and
  `jason plugin install teams` places it. The flow's whole URL is its one secret: it is pasted as copied into
  `Plugins:Config:teams:url` or a variable you grant, never into the binding, the plugin host masks it in every line it
  writes, and the plugin repeats no part of it in a failure. A URL that is not https or carries no `sig` parameter is
  refused before any request. Its host is your tenant's, so you grant it by name. A 202 from the flow means the flow
  accepted the request, not that Teams showed the card. The plugin is proven against Microsoft's published documentation
  only, by tests against a stand-in that answers as that documentation says; it has not yet posted to Teams itself.
  [The Microsoft Teams plugin](https://github.com/reply-team/jason-ai/blob/v{{version}}/plugins/teams/README.md).
- **Jason's notifications reach an inbox, by email through Resend.** A new plugin of Jason's own, `resend-email`, sends the
  pointer Jason sends when something waits for you or went wrong as one plain-text email, through your Resend account. The
  release publishes its package, and `jason plugin install resend-email` places it. The API key, the sender and the
  recipient are read only from `Plugins:Config:resend-email` or from variables you grant, never from the binding, and none
  of the three is written to a log line or repeated in a failure. Resend's test sender writes only to your own account's
  address; any other recipient needs a sender on a domain you have verified in Resend. The plugin is proven against Resend's
  published documentation only, by tests against a stand-in that answers as that documentation says; it has not yet sent an
  email through Resend itself.
  [The Resend email plugin](https://github.com/reply-team/jason-ai/blob/v{{version}}/plugins/resend-email/README.md).
- **What Jason did lands on the Pipedrive person.** A new plugin of Jason's own, `pipedrive`, adds one note to the
  Pipedrive person for each message Jason sent, each reply and Jason's verdict on it, each bounce and each opt-out, as
  soon as Jason writes the fact down. It writes facts and classification, never a reply's text. It changes and deletes
  nothing in Pipedrive and creates no deal; it creates a person only for a message Jason sent, and only where you turn
  `create_persons` on. The person is found by an exact search for the email address, which Pipedrive's API takes in the
  search's query, so the address is sent to Pipedrive there; it is in no log line, failure or envelope of Jason's, and the
  token travels in a header, never in a URL. Where several persons hold the address, the note goes to the one with the
  lowest id, every time while the persons holding the address do not change. A fact handed to the plugin again, after a
  restart, a retry or a rewind, finds its note on the person's list of notes and writes no second, except where two
  attempts write the same fact at the same moment: one send's two kinds handled side by side, or a note that landed while
  its answer was lost and the list did not yet show it, as its README says. With creating persons on, the plugin reads the
  hundred newest persons from Pipedrive's list, which is not the search, before it makes one, so two sends to one new
  address, or a run tried again after it failed past the create, find the person already made; a second person can still
  follow where Pipedrive's list does not show a new person in time either, which its pages do not say, or where more than a
  hundred persons were added meanwhile. A create whose answer was lost is not tried again: it ends saying so, for you to
  look in Pipedrive and rewind. A token that stops working, or the company's daily budget of requests, leaves the lines in between
  unwritten until you rewind them, and the README says how. The release publishes its package, and
  `jason plugin install pipedrive` places it; it takes one Pipedrive user's API token, given in the runtime's environment
  rather than in `settings.json`. The plugin is proven against Pipedrive's documentation only, by tests against a
  stand-in that answers as that documentation says; it has not yet written to a real Pipedrive account, and its README
  lists what that leaves open.
  [The Pipedrive plugin](https://github.com/reply-team/jason-ai/blob/v{{version}}/plugins/pipedrive/README.md).

## Fixed since 0.52.3

- **Telegram sends to a chat named by its id, and ntfy to a topic of digits only.** Since Jason 0.32.0, a Telegram chat
  id written in `settings.json` never reached the chat. That is the form the Telegram plugin's README shows, and what
  Jason Desktop's Telegram setup has written since 0.34.0 when you type an id, so a channel set up that way in the desktop
  was silent too. The settings file is read through a store that turns a value of digits back into a number, quoted or
  not, and the plugin took text only: every notification ended `not_attempted` `binding_invalid` with the detail
  `/chat type`, nothing was sent, and `jason runtime status` said `binding_invalid` of the channel. A chat named by its
  `@name` was sent. The ntfy plugin had the same fault for a topic of digits only. The Telegram plugin 1.0.2 and the ntfy
  plugin 1.0.5 take the number and send it as text. What brings them depends on how you update Jason. Jason Desktop's
  update item places them when the new version first starts, with nothing to type. In a terminal, `jason update apply`
  replaces them and prints `plugins: telegram 1.0.0 -> 1.0.2`. After a package manager's upgrade (Homebrew, winget or apt),
  which runs no `jason update apply`, run `jason plugin update`, or `jason plugin update telegram` for this one alone. A
  package that was never placed here is placed by `jason plugin install telegram`. After that, the same setting works, a
  chat id set through Jason Desktop or written as a number in `settings.json` included: no setting is entered again, and
  your settings stay as they are.
  [The Telegram plugin](https://github.com/reply-team/jason-ai/blob/v{{version}}/plugins/telegram/README.md),
  [the ntfy plugin](https://github.com/reply-team/jason-ai/blob/v{{version}}/plugins/ntfy/README.md).
- **`jason plugin install` no longer offers a plugin's declared host as the one to grant:** for a plugin that may reach a
  host of your own, such as a Teams flow or your own ntfy server, the next step it prints (and `jason plugin list` and
  `jason plugin reload` print the same) asks you to grant the host of the address you set, and names the host the plugin
  declares, such as `ntfy.sh`, only as the plugin's own, which may not be yours.
- **`jason runtime status --human` says when a notification channel cannot deliver:** a channel whose plugin is not loaded,
  or whose settings its plugin refuses, now reads `cannot deliver` with the reason, as `jason status` says, where it read
  `on, nothing sent yet`.
- **A subscribing plugin that is tried again after a failure, the HubSpot, Pipedrive or journal-forwarder plugin say, now
  runs again when its wait ends.** Before, it sometimes waited until a line of another subscribed kind was written, or,
  with no such kind or with `Subscriptions:MaxParallel` at 1, until Jason started again.

## Upgrading from 0.52.3

- **Updating from 0.52.3.** On macOS and Windows, Jason Desktop's update item takes this version, and so does
  `jason update apply` in a terminal. On Linux, a deb takes it with the system's own updates, and an AppImage by its own
  update item or `jason update apply`. The first start of this version then sets Jason up again, as after any update, and
  the new skill reaches your agent with it.
- **On Windows, Jason Desktop's installer ends the cards' server of each Claude Code session open with Jason's plugin,**
  as at every update. The session goes on without Jason's cards until Claude Code starts the server again: a new session
  always does, and in a terminal so does Reconnect for Jason's server in `/mcp`.
- **A package manager's upgrade runs no `jason update apply`:** after one, `jason plugin update` places the plugins you
  had placed at this release's versions.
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
- The Telegram plugin 1.0.2 sends a numeric chat id as text, which Telegram's Bot API documents `chat_id` as taking (an
  integer or a string). It has been proven against a stand-in that answers as that documentation says, and has not yet
  sent to a real chat.
