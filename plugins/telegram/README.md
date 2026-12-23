# The Telegram plugin

Jason's notifications, delivered to a [Telegram](https://telegram.org) chat by a bot you make: when Jason starts waiting
for you — an approval parked at a claim, or a question a role raised — a pointer arrives on whatever device follows the
chat.

## What it does

One thing: the delivery contract [`notification.send`](../../docs/contracts/notifications/notification.send.md). It sends
the pointer the runtime composes —

> 3 approvals and 1 question are waiting in Jason. Ask your agent what Jason is waiting for, or run jason approval
> list and jason decision list.

— as plain text to one chat, with the Bot API's `sendMessage`. No formatting mode is asked for, so an `_` in a campaign id
stays an underscore. **Nothing else about the work travels**: the runtime makes the pointer from counts and, when
protective actions failed, at most three campaign ids, and the delivery contract says exactly what a pointer may carry.
The title and the counts the contract hands a plugin are not sent.

What leaves the machine is that text, the chat it goes to and the bot's token, to `api.telegram.org` and nowhere else.

## What you need

- **A bot and its token.** In Telegram, talk to [@BotFather](https://t.me/BotFather): `/newbot`, a name, a username. It
  answers with a token that looks like `123456789:` followed by letters, digits and hyphens. Whoever has the token can
  act as the bot, so keep it as you would a password.
- **A chat the bot can write to.** A bot cannot start a conversation: send it a message first (in a private chat, open
  the bot and press Start; in a group or channel, add the bot, and make it an administrator of a channel).
- **The chat's id** (below).
- **Jason 0.32.0 or newer**, which publishes this package for the install verb. A chat id, the number below, needs the
  package's 1.0.1 or later, which Jason 0.52.5 and later publish; an `@name` works with every version. Its versions
  from 1.1.0 declare its setting in its manifest (`config`), which a runtime older than 0.52.5 refuses; every release
  installs the version its own runtime reads.

## Finding the chat id

1. Send your bot any message, in the chat you want the pointer in.
2. Open `https://api.telegram.org/bot<your token>/getUpdates` in a browser, or fetch it with `curl`. It lists only the
   updates of the last 24 hours, so send the message just before, and it fails while a webhook is set on the bot.
3. Find `"chat":{"id":...}` in the answer. That number is the id. A group's id is negative; a supergroup's or a
   channel's begins `-100`.

A third-party bot that tells you ids on request is a choice, and it sees the message you send it. The way above asks no
one but Telegram.

## The id form

`chat` in the binding is one of:

- **A number**, as the answer above gives it: `-1001234567890`, written in `settings.json` with quotes or without. The
  plugin sends it as text, which the Bot API's `chat_id` takes as well as an integer. Telegram's page says an id has at
  most 52 significant bits, and a number past that is refused.
- **`@name`**, the public name of a channel or a supergroup: `@jason_alerts`, five to thirty-two characters, a letter first
  and then letters, digits and underscores. It cannot name a private chat or a group without a public name.

Anything else fails the binding's schema, and nothing is sent, with one exception for numbers: the settings file's store
reads other spellings of a whole number as numbers too, and a number is sent as JavaScript writes it, so `1e5` reaches the
chat `100000` and `-0` the chat `0`; a spelling that is not a whole number, such as `1e-5`, or is past the limit, such as
`1e400`, is refused.

**Before the package's 1.0.1, a number did not work in `settings.json`.** That file is read through a string store that
turns `"-1001234567890"` back into the number `-1001234567890`, and the schema of 1.0.0 took text only, so every
notification ended `not_attempted` `binding_invalid` with the detail `/chat type`, and `jason runtime status` said
`binding_invalid` of the channel. An `@name` was sent. An update to Jason 0.52.5 or later places 1.1.2
(`jason update apply` says `plugins: telegram 1.0.0 -> 1.1.2`), and so does `jason plugin update telegram` from such a
Jason; the binding stays as you wrote it.

## Installing it

**1. Install the package.** Every release of Jason from 0.32.0 on publishes it as `jason-plugin-telegram.zip`, listed in
that release's `checksums.txt`, and the Jason you run installs the one its own release published:

```sh
jason plugin install telegram
```

**2. Name it, grant it and give it the token.** The commands come first, because each changes only its own entry of the
settings file and so cannot damage the rest of it, and each reloads the plugins in the same act:

```sh
jason plugin grant telegram --http api.telegram.org --actor human:<Your name>
jason plugin set-config telegram token --actor human:<Your name>
jason notification name telegram --binding '{"chat":"-1001234567890"}' --actor human:<Your name>
```

`set-config` asks for the value without showing it, or reads it from standard input, and never takes it as an argument,
so the token stays out of your shell's history. The last line names the channel with its binding, as the `Notifications`
entry does, after checking the binding as a notification would. `jason plugin list --human` says whether the token is
set.

**Or write the same entries by hand**, in `~/.jason/config/settings.json`. The block below shows only the keys to
**add**: put them inside the `Notifications` and `Plugins` objects the file already has, beside what is there, and make
either object only where the file has none. Never paste the block in place of the file, which may hold `Routes`, `Roles`
and grants for other plugins, and never as a second `Plugins` key beside the first.

```json
{
  "Notifications": {
    "Plugins": {
      "telegram": { "Binding": { "chat": "-1001234567890" } }
    }
  },
  "Plugins": {
    "Grants": {
      "telegram": { "Http": ["api.telegram.org"] }
    },
    "Config": {
      "telegram": { "token": "123456789:the-token-botfather-gave-you" }
    }
  }
}
```

Three entries do three things. `Notifications:Plugins:telegram` is what makes it a channel; a plugin not named there is
never invoked. `Plugins:Grants:telegram` gives the package the one host its manifest asks for; declaring is not permission.
`Plugins:Config:telegram` holds the token, which the plugin reads with `host.config`.

**The token can instead come from the environment.** Grant the variable as well — `"Env": ["TELEGRAM_BOT_TOKEN"]` — and put
`TELEGRAM_BOT_TOKEN` in the environment of the runtime, not of your shell. A runtime started at logon, by a logon task, a
LaunchAgent or a `systemd --user` unit, has the account's logon environment, not your shell's profile, so set it as a user
environment variable there. When both are present the setting wins.

**3. Reload:**

```sh
jason plugin reload
jason plugin list --human
```

`telegram` is listed `valid`, of kind `notification`. The next burst of waiting things is sent to your chat as well as shown
as a toast.

**When the first one comes.** Not at once: nothing is sent in the first minute after the runtime starts, and a burst of
waiting things is sent only after about 60 quiet seconds (`Notifications:QuietSeconds`). After a notification that
reached anybody, the toast included, the next waits `Notifications:MinIntervalMinutes`, 30 by default.
`jason notification test telegram` checks the channel at once, without waiting. [The notifications
page](../../docs/notifications.md#2-when) has the rule.

**4. Check:**

```sh
jason status
```

It prints JSON; read two checks in it. Under `notifications`, `telegram` must not be named as a channel that cannot deliver: a
binding that fails the package's schema shows there as "telegram is on but cannot deliver: binding_invalid" with the reason, and a
plugin that is not loaded as "unavailable: not loaded". Under `plugin_grants`, `Http` must not be named for `telegram`. `Env` is not named for `telegram`
while the key `token` holds the token, in the settings file or a `JASON_` variable: the plugin reads the key first, so
`TELEGRAM_BOT_TOKEN` needs no grant then. It is named while the key holds nothing and the variable is not granted, and
the check never decides whether Jason is ready.

What the check cannot see is a secret or an address that is wrong, such as a revoked webhook or a mistyped key: that
shows only at a delivery, in the same command, as the `notifications` check `failed` with its reason. A setting that is
missing is named by `jason plugin list --human`. A clean check does not prove a delivery. To try one now, send the
channel a test, which says what it did, delivered, or failed with the code and the detail, and counts toward nothing:

```sh
jason notification test telegram --actor human:<Your name>
```

## The token travels in the path

The Bot API takes the token in the path of every request, `https://api.telegram.org/bot<token>/sendMessage`; that is
Telegram's design. Jason's plugin host masks every value of `Plugins:Config` and every granted variable wherever it would
write one, so the line it writes about the call, a log line and a failure all show `[redacted]` in the token's place. The
token is never in the binding, the journal or a result.

## What it reports

Every outcome is a line in the journal (`jason journal list --kind notification_sent`). The HTTP status decides, never the
`error_code` in the body, which Telegram's page says may change.

| Outcome | When |
|---|---|
| `delivered` | Telegram answered `ok`; the receipt is the id of the message |
| `failed` `notification_unreachable` (transient) | no answer, a 429 or a 5xx, or a 2xx that is not a Bot API answer. The runtime tries once more, thirty seconds later |
| `failed` `notification_unauthorized` (permanent) | 401 or 404, or no token at all |
| `failed` `notification_refused` (permanent) | any other 4xx (400 and 403 included), a redirect, or a 2xx that says `ok: false` |
| `failed` `capability_not_granted` (permanent) | no host is granted to the package at all, as right after the install, or a host other than `api.telegram.org` is granted |
| `not_attempted` `binding_invalid` | the binding has no `chat`, a `chat` in neither form above, or another field |
| `not_attempted` `unavailable` | the package is not loaded |

A wrong or revoked token is answered 401 by some paths and 404 by others: both are the Bot API's own behaviour, not
something its documentation states, and both are read as a token that does not work. A 403 means the bot may not write
there (it was blocked, removed or never started), and a 400 `chat not found` means the id is wrong or the bot never saw
the chat. A 400 that carries `migrate_to_chat_id` means a group became a supergroup and has a new id. The plugin passes
on only Telegram's `description`, which does not carry it, so look the id up again as in "Finding the chat id".
Telegram's own words for a refusal are in the failure's message.

A failure never fails the approval or the question the pointer was about: nothing waits on a notification.

## What it cannot do

- **It cannot tell whether you saw it.** `delivered` means Telegram accepted the message.
- **It sends the pointer and nothing else**: no formatting, no buttons, no attachment — the delivery contract allows none.
- **One chat per installation.** The binding names one; a second chat would be a second package under another id.
