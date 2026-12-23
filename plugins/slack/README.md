# The Slack plugin

Jason's notifications, delivered to a [Slack](https://slack.com) channel: when Jason starts waiting for you — an approval
parked at a claim, or a question a role raised — a pointer is posted to the channel you chose.

## What it does

One thing: the delivery contract [`notification.send`](../../docs/contracts/notifications/notification.send.md). It
posts the pointer the runtime composes —

> 3 approvals and 1 question are waiting in Jason. Ask your agent what Jason is waiting for, or run jason approval
> list and jason decision list.

— as plain text to one channel, with Slack's `chat.postMessage`. **Nothing else about the work travels**: the runtime makes
the pointer from counts and, when protective actions failed, at most three campaign ids, and the delivery contract,
[`notification.send`](../../docs/contracts/notifications/notification.send.md), says exactly what a pointer may carry.

What leaves the machine is one request to `slack.com`: the channel, the pointer's text and the bot token in the
`Authorization` header. The text is sent with Slack's `mrkdwn` formatting turned off, so an underscore in a campaign id
stays an underscore. The token is never part of the binding, and the plugin never logs it or returns it.

## What you need

- **A Slack app with a bot token.** Create an app at [api.slack.com/apps](https://api.slack.com/apps), give its bot the
  `chat:write` scope, install it to your workspace and copy the *Bot User OAuth Token* (it starts with `xoxb-`).
- **The bot in the channel.** Invite it from the channel itself (`/invite @your-bot`); a bot that is not a member cannot
  post to a channel, except a public one when the bot has `chat:write.public`.
- **Jason 0.32.0 or newer**, which installs the package with `jason plugin install slack`. This version, 1.1.1, declares
  its setting in its manifest (`config`), which a runtime older than 0.52.5 refuses; every release installs the version
  its own runtime reads.

## Installing it

**1. Place the package:**

```sh
jason plugin install slack
```

**2. Name it, grant it and give it the token.** The commands come first, because each changes only its own entry of the
settings file and so cannot damage the rest of it, and each reloads the plugins in the same act:

```sh
jason plugin grant slack --http slack.com --actor human:<Your name>
jason plugin set-config slack token --actor human:<Your name>
jason notification name slack --binding '{"channel":"C0123ABCDEF"}' --actor human:<Your name>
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
      "slack": { "Binding": { "channel": "C0123ABCDEF" } }
    }
  },
  "Plugins": {
    "Grants": {
      "slack": { "Http": ["slack.com"] }
    },
    "Config": {
      "slack": { "token": "xoxb-…" }
    }
  }
}
```

Naming the plugin under `Notifications:Plugins` is what makes it a channel; a plugin not named there is never invoked.
The grant gives the package the one host its manifest asks for; declaring is not permission.

**The binding names the channel.** Prefer the channel's **id** (`C0123ABCDEF`; in Slack, the channel's details dialog
shows it at the bottom): an id survives a rename. A name, with or without the leading `#`, is sent as written. The
binding takes `channel` and nothing else.

**A channel name of digits only works from 1.0.1.** `settings.json` is read through a string store that turns `"2026"`
back into the number `2026`, and 1.0.0's schema took text only, so every notification to such a channel ended
`not_attempted` `binding_invalid` with the detail `/channel type`. 1.0.1 takes the number and sends it as text. A name of
digits past 9007199254740991, the largest whole number every runtime holds exactly, is refused rather than sent to other
digits. The file's store reads other spellings as numbers too, since a Slack name may hold an `e`, a `.` and a `-`, and
a number is sent as JavaScript writes it: `-0` reaches the channel `0`, `2.0` the channel `2`, `1e5` the channel `100000`
and `12e2` the channel `1200`; a spelling that is not a whole number, such as `2.5` or `1e-5`, or is past the limit, such
as `1e400`, is refused. The plugin cannot see how the name was spelled, so **write such a channel by its id**. A name
with any other letter in it stays text; `true` and `false` are read back as booleans and refused.

**The token** is read from `Plugins:Config:slack:token`, and where that says nothing from the environment variable
`SLACK_BOT_TOKEN`. To keep it out of the settings file, grant the variable instead —
`"slack": { "Http": ["slack.com"], "Env": ["SLACK_BOT_TOKEN"] }` — and put `SLACK_BOT_TOKEN` in the environment of the
runtime, not of your shell. A runtime started at logon — by a logon task, a LaunchAgent or a `systemd --user` unit — has
the account's logon environment, not your shell's profile, so set it as a user environment variable there.

**3. Reload:**

```sh
jason plugin reload
jason plugin list --human
```

`slack` is listed `valid`, of kind `notification`. The next burst of waiting things is posted to your channel as well as
shown as a toast; `jason runtime status --human` says what each channel did last.

**When the first one comes.** Not at once: nothing is sent in the first minute after the runtime starts, and a burst of
waiting things is sent only after about 60 quiet seconds (`Notifications:QuietSeconds`). After a notification that
reached anybody, the toast included, the next waits `Notifications:MinIntervalMinutes`, 30 by default. A test checks the
channel at once, without waiting, and [the notifications page](../../docs/notifications.md#2-when) has the rule. To try
the channel now, send it a test, which says what it did, delivered, or failed with the code and the detail, and counts
toward nothing:

```sh
jason notification test slack --actor human:<Your name>
```

## What it reports

Each notification is one line in the journal (`jason journal list --kind notification_sent`), with every channel's
outcome. A delivery Slack answered with `ok: false` carries Slack's own error word in the line's `detail`, or
`unspecified` when the answer is not a word; any other failure carries the package's own sentence.

| Outcome | When |
|---|---|
| `delivered` | Slack answered `ok`; the receipt is the message's `ts` |
| `failed` `notification_unreachable` (transient) | Slack did not answer, answered 429 or 5xx, answered something that is not its documented JSON, or said `ratelimited`, `rate_limited`, `fatal_error`, `internal_error`, `service_unavailable`, `request_timeout`, `team_added_to_org` or `org_login_required`. The runtime tries once more, thirty seconds later |
| `failed` `notification_unauthorized` (permanent) | no token was found, Slack answered 401 or 403, or said `invalid_auth`, `not_authed`, `token_revoked`, `token_expired`, `account_inactive`, `missing_scope`, `not_allowed_token_type`, `no_permission` or `team_access_not_granted` |
| `failed` `notification_refused` (permanent) | any other answer, such as `channel_not_found`, `not_in_channel` or `is_archived`, and any word this table does not list |
| `failed` `http_host_not_allowed` (permanent) | the grant does not name `slack.com` |
| `not_attempted` `binding_invalid` | the binding fails the package's schema: no `channel`, a name with other than lower-case letters, digits, `.`, `_` and `-`, or a second field |
| `not_attempted` `unavailable` | the package is not loaded |

A failure never fails the approval or the question the pointer was about: nothing waits on a notification.

## What it cannot do

- **It cannot tell whether you saw it.** `delivered` means Slack accepted the message; whether anyone read it is between
  Slack and the channel's members.
- **It sends the pointer and nothing else**: no title, no blocks, no thread, no mention of its own making — the delivery
  contract allows none.
- **One channel per installation.** The binding names one; a second channel would be a second package under another id.
