# The Discord plugin

Jason's notifications, posted to a [Discord](https://discord.com) channel by a webhook you make: when something waits
for you or went wrong — an approval, a question, a reply, work that failed, a block, an email that bounced, an account
whose events were not read, an item held at a daily limit — a pointer arrives in the channel you chose. The pointer says
how many, and where to look; [the notifications page](../../docs/notifications.md) lists what it is sent for.

**Proven against Discord itself for its one job: a notification sent through it and received in the channel.** The
answers to a wrong webhook token and the other refusals follow Discord's published reference
([Execute Webhook](https://docs.discord.com/developers/resources/webhook#execute-webhook), the
[status and error codes](https://docs.discord.com/developers/topics/opcodes-and-status-codes) and the
[rate limits](https://docs.discord.com/developers/topics/rate-limits)), and are tested in Jason's plugin host against a
stand-in that answers as that reference says Discord answers.

## What it does

One thing: the delivery contract [`notification.send`](../../docs/contracts/notifications/notification.send.md). It posts
the pointer the runtime composes —

> 3 approvals and 1 question are waiting in Jason. Ask your agent what Jason is waiting for, or run jason approval
> list and jason decision list.

— as the plain text of one message, with Discord's Execute Webhook. **Nothing else about the work travels**: the runtime
makes the pointer from counts and, when protective actions failed, at most three campaign ids, and the delivery contract
says exactly what a pointer may carry. The title and the counts the contract hands a plugin are not sent.

What leaves the machine is one request to `discord.com`: the pointer's text, and the webhook's id and token in the path
of the request. The message is sent with no mention parsed from it (`allowed_mentions` empty), so nothing in a pointer
can notify a member of the channel by name, by role or as `@everyone`. The webhook posts under the name and the avatar
you gave it in Discord.

## What you need

- **A webhook in the channel.** In Discord, open the server's settings, then *Integrations*, *Webhooks*, *New Webhook*;
  choose the channel, give it a name if you like, and press *Copy Webhook URL*. It takes the *Manage Webhooks*
  permission in that server.
- **Jason 0.52.5 or newer**, which publishes this package for the install verb.

The URL Discord copies has two parts after `/webhooks/`:

```text
https://discord.com/api/webhooks/1301234567890123456/AbCdEf...the-rest-of-the-token
                                 └── the id ───────┘ └── the token ──────────────┘
```

**The token is the secret**: whoever has it can post in your channel as the webhook, so keep it as you would a password.
The id alone cannot post, but both are kept out of the binding: they are read only from the settings' `Plugins:Config` or
from variables you grant, and the plugin host masks both wherever it writes. The reason is the id's shape. A settings file
is read as text, and a string of digits in it is read back as a number, so an id could never reach a binding as the string
its schema asks for, and at seventeen to twenty digits it is too long for a number to hold exactly. The configuration hands
text over as it was written. A whole URL in a setting would not be masked in the line the host writes about the call, so
the plugin refuses one where the token belongs.

## Installing it

**1. Install the package.** Every release of Jason from 0.52.5 on publishes it as `jason-plugin-discord.zip`, listed in
that release's `checksums.txt`, and the Jason you run installs the one its own release published:

```sh
jason plugin install discord
```

**2. Name it, grant it and give it the id and the token.** The commands come first, because each changes only its own
entry of the settings file and so cannot damage the rest of it, and each reloads the plugins in the same act:

```sh
jason plugin grant discord --http discord.com --actor human:<Your name>
jason plugin set-config discord webhook_id --actor human:<Your name>
jason plugin set-config discord token --actor human:<Your name>
jason notification name discord --actor human:<Your name>
```

Each `set-config` asks for the value without showing it, or reads it from standard input, and never takes it as an
argument, so it stays out of your shell's history. `jason notification name discord` names the channel as the
`Notifications` entry does, with no binding. `jason plugin list --human` says which of the two settings are set and which
are missing.

**Or write the same entries by hand**, in `~/.jason/config/settings.json`. The block below shows only the keys to
**add**: put them inside the `Notifications` and `Plugins` objects the file already has, beside what is there, and make
either object only where the file has none. Never paste the block in place of the file, which may hold `Routes`, `Roles`
and grants for other plugins, and never as a second `Plugins` key beside the first.

```json
{
  "Notifications": {
    "Plugins": {
      "discord": { "Enabled": true }
    }
  },
  "Plugins": {
    "Grants": {
      "discord": { "Http": ["discord.com"] }
    },
    "Config": {
      "discord": {
        "webhook_id": "1301234567890123456",
        "token": "the-last-part-of-the-webhook-url"
      }
    }
  }
}
```

Three entries do three things. `Notifications:Plugins:discord` is what makes it a channel; a plugin not named there is
never invoked, and it is named with `"Enabled": true` and no binding, because the webhook is named in the configuration. `Plugins:Grants:discord` gives
the package the one host its manifest asks for; declaring is not permission. `Plugins:Config:discord` holds the id and the
token, which the plugin reads with `host.config`. An id that is not 17 to 20 digits, or a token that is not the last part
of the URL alone, is refused before any request, and what was written is not repeated in the failure.

**The id and the token can instead come from the environment.** Grant the variables as well —
`"discord": { "Http": ["discord.com"], "Env": ["DISCORD_WEBHOOK_ID", "DISCORD_WEBHOOK_TOKEN"] }` — and put both in the
environment of the runtime, not of your shell. A runtime started at logon, by a logon task, a LaunchAgent or a
`systemd --user` unit, has the account's logon environment, not your shell's profile, so set them as user environment
variables there. Each is read from the settings first and from its variable where the settings say nothing.

**3. Reload:**

```sh
jason plugin reload
jason plugin list --human
```

`discord` is listed `valid`, of kind `notification`. The next burst of waiting things is posted to your channel as well
as shown as a toast.

**When the first one comes.** Not at once: nothing is sent in the first minute after the runtime starts, and a burst of
waiting things is sent only after about 60 quiet seconds (`Notifications:QuietSeconds`). After a notification that
reached anybody, the toast included, the next waits `Notifications:MinIntervalMinutes`, 30 by default.
`jason notification test discord` checks the channel at once, without waiting. [The notifications
page](../../docs/notifications.md#2-when) has the rule.

**4. Check:**

```sh
jason status
```

It prints JSON; read two checks in it. Under `notifications`, `discord` must not be named as a channel that cannot deliver: a
binding that fails the package's schema shows there as "discord is on but cannot deliver: binding_invalid" with the reason, and a
plugin that is not loaded as "unavailable: not loaded". Under `plugin_grants`, `Http` must not be named for `discord`. `Env` is not named for `discord`
while the keys `webhook_id` and `token` hold the id and the token, in the settings file or `JASON_` variables: the plugin
reads each key first, so its variable needs no grant then. It is named while a key holds nothing and neither variable is
granted, and the check never decides whether Jason is ready. For a channel named with a destination, `jason plugin list` and `jason status` still name the stand-in variable; it is expected, and granting it is needed only where the token is kept in the variable.

What the check cannot see is a secret or an address that is wrong, such as a revoked webhook or a mistyped key: that
shows only at a delivery, in the same command, as the `notifications` check `failed` with its reason. A setting that is
missing is named by `jason plugin list --human`. A clean check does not prove a delivery. To try one now, send the
channel a test, which says what it did, delivered, or failed with the code and the detail, and counts toward nothing:

```sh
jason notification test discord --actor human:<Your name>
```

## A second channel

Make a second webhook, and put its id and token beside the first under a name of your choosing — lower-case letters,
digits, `-` and `_`, starting with a letter, such as `sales` — as `<name>_webhook_id` and `<name>_token` under
`Plugins:Config:discord` (`"sales_webhook_id": "…"`, `"sales_token": "…"`, or `jason plugin set-config discord
sales_webhook_id` and `sales_token`), and name it in the binding:
`"Binding": { "destination": "sales" }`. The name must start with a letter because a settings file reads a string of
digits back as a number, so a name of digits alone would never reach the plugin as the string it asks for; for the same
reason the two names `true` and `false` are not usable, since a settings file reads them back as booleans. A name that is
not one is `binding_invalid`. The binding holds that name and nothing else. The installation still has one `discord`
channel, which posts to the one destination its binding names: to post to two at once, a second package under another id
is needed, as for any notification plugin. The variables stand in for the default destination only, the one a binding
without a `destination` reads, and a named destination never falls back to the default's id or token. Where one of its
two is not set, the failure names the setting, `webhook_id` or `token`, as the destination's, never the name itself, since
the failure's line reaches every subscriber of its kind; `jason plugin list` names the key that is missing.

## What it reports

Every outcome is a line in the journal (`jason journal list --kind notification_sent`). The HTTP status decides; the
message and the code in Discord's error body are passed on in the failure's message, cut at two hundred characters, and
a rate limit's `retry_after` with them.

| Outcome | When |
|---|---|
| `delivered` | Discord answered 200 with the message it created, whose id is the receipt, or 204 |
| `failed` `notification_unreachable` (transient) | no answer, a 429 (a rate limit, whichever its scope), a 5xx, or a 200 whose body is not the message Discord documents. The runtime tries once more, thirty seconds later |
| `failed` `notification_unauthorized` (permanent) | 401, 403 or 404 — a token that does not work, or a webhook that was deleted — or no id or no token at all, or a value where the id or the token belongs that is not one. Nothing is sent in the last two cases |
| `failed` `notification_refused` (permanent) | any other answer, such as a 400, and a redirect |
| `failed` `capability_not_granted` (permanent) | no host is granted to the package, which is how it stands right after the install, until step 2, or a host other than `discord.com` is granted |
| `not_attempted` `binding_invalid` | the binding has a `destination` that is not a name, or another field |
| `not_attempted` `unavailable` | the package is not loaded |

The plugin asks Discord to confirm the message (`wait=true`), so a delivery is Discord's answer with the message it created
and its id. A 200 with any other body, such as the page a proxy or a captive gateway answers in Discord's place, is
`notification_unreachable`: nothing may have reached the channel, and a pointer that did not arrive is better tried
again than counted as delivered. The cost is the other way round, a pointer that arrived and was answered wrongly on the
way back is posted twice. So is one whose answer was lost: when Discord does not answer, or its answer does not come back
in time, after it took the message, the runtime tries once more, as for every transient failure, and the pointer may be
posted twice; a webhook takes no key that would let Discord see a repeat. The request carries the `User-Agent` Discord's
reference asks of every client.

A failure never fails the approval or the question the pointer was about: nothing waits on a notification.

## What it cannot do

- **It cannot tell whether you saw it.** `delivered` means Discord accepted the message.
- **It sends the pointer and nothing else**: no embed, no mention, no file, no name of its own — the delivery contract
  allows none.
- **One channel per installation, and not a forum.** A binding names one destination, whose webhook posts to the one
  channel it was made in; a second channel at once would be a second package under another id. A forum or media channel takes a message only in
  a thread, which the binding cannot name, so Discord refuses it there.
