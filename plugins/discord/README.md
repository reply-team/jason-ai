# The Discord plugin

Jason's notifications, posted to a [Discord](https://discord.com) channel by a webhook you make: when something waits
for you or went wrong — an approval, a question, a reply, work that failed, a block, an email that bounced, an account
whose events were not read, an item held at a daily limit — a pointer arrives in the channel you chose. The pointer says
how many, and where to look; [the notifications page](../../docs/notifications.md) lists what it is sent for.

**Proven against Discord's documentation only, not yet against the real service.** Its tests run the package in Jason's
plugin host against a stand-in that answers as Discord's published reference says Discord answers
([Execute Webhook](https://docs.discord.com/developers/resources/webhook#execute-webhook), the
[status and error codes](https://docs.discord.com/developers/topics/opcodes-and-status-codes) and the
[rate limits](https://docs.discord.com/developers/topics/rate-limits)); no message has been sent to Discord itself.

## What it does

One thing: the delivery contract [`notification.send`](../../docs/contracts/notifications/notification.send.md). It posts
the pointer the runtime composes —

> 3 approvals and 1 question are waiting in Jason. Ask your agent what Jason is waiting for, or run jason approval
> list and jason decision list.

— as the plain text of one message, with Discord's Execute Webhook. **Nothing else about the work travels**: the runtime
makes the pointer from counts and, when protective actions failed, at most three campaign ids, and the delivery contract
says exactly what a pointer may carry. The title and the counts the contract hands a plugin are not sent.

What leaves the machine is one request to `discord.com`: the pointer's text and the webhook's id and token, in the path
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
The id alone cannot post. Jason keeps the two apart: the id names the webhook in the binding, and the token is read only
from the settings' `Plugins:Config` or from a variable you grant, which the plugin host masks wherever it writes. A whole
URL in a setting would not be masked in the line the host writes about the call, so the plugin refuses one where the
token belongs.

## Installing it

**1. Install the package.** Every release of Jason from 0.52.5 on publishes it as `jason-plugin-discord.zip`, listed in
that release's `checksums.txt`, and the Jason you run installs the one its own release published:

```sh
jason plugin install discord
```

**2. Name it, grant it and give it the token**, in `~/.jason/config/settings.json`:

```json
{
  "Notifications": {
    "Plugins": {
      "discord": { "Binding": { "webhook": "1301234567890123456" } }
    }
  },
  "Plugins": {
    "Grants": {
      "discord": { "Http": ["discord.com"] }
    },
    "Config": {
      "discord": { "token": "the-last-part-of-the-webhook-url" }
    }
  }
}
```

Three entries do three things. `Notifications:Plugins:discord` is what makes it a channel; a plugin not named there is
never invoked. `Plugins:Grants:discord` gives the package the one host its manifest asks for; declaring is not
permission. `Plugins:Config:discord` holds the token, which the plugin reads with `host.config`.

**The token can instead come from the environment.** Grant the variable as well —
`"discord": { "Http": ["discord.com"], "Env": ["DISCORD_WEBHOOK_TOKEN"] }` — and put `DISCORD_WEBHOOK_TOKEN` in the
environment of the runtime, not of your shell. A runtime started at logon, by a logon task, a LaunchAgent or a
`systemd --user` unit, has the account's logon environment, not your shell's profile, so set it as a user environment
variable there. When both are present the setting wins.

**3. Reload:**

```sh
jason plugin reload
jason plugin list --human
```

`discord` is listed `valid`, of kind `notification`. The next burst of waiting things is posted to your channel as well
as shown as a toast; `jason runtime status --human` says what each channel did last.

## What it reports

Every outcome is a line in the journal (`jason journal list --kind notification_sent`). The HTTP status decides; the
message and the code in Discord's error body are passed on in the failure's message, cut at two hundred characters, and
a rate limit's `retry_after` with them.

| Outcome | When |
|---|---|
| `delivered` | Discord answered 200 with the message it created, whose id is the receipt, or 204 |
| `failed` `notification_unreachable` (transient) | no answer, a 429 (a rate limit, whichever its scope), a 5xx, or a 200 whose body is not the message Discord documents. The runtime tries once more, thirty seconds later |
| `failed` `notification_unauthorized` (permanent) | 401, 403 or 404 — a token that does not work, or a webhook that was deleted — or no token at all, or a value where the token belongs that is not one |
| `failed` `notification_refused` (permanent) | any other answer, such as a 400, and a redirect |
| `failed` `http_host_not_allowed` (permanent) | the grant does not name `discord.com` |
| `not_attempted` `binding_invalid` | the binding has no `webhook`, a `webhook` that is not 17 to 20 digits, or another field |
| `not_attempted` `unavailable` | the package is not loaded |

The plugin asks Discord to confirm the message (`wait=true`), so a delivery is Discord's answer with the message it created
and its id. A 200 with any other body, such as the page a proxy or a captive gateway answers in Discord's place, is
`notification_unreachable`: nothing may have reached the channel, and a pointer that did not arrive is better tried
again than counted as delivered. The cost is the other way round, a pointer that arrived and was answered wrongly on the
way back is posted twice. The request carries the `User-Agent` Discord's reference asks of every client.

A failure never fails the approval or the question the pointer was about: nothing waits on a notification.

## What it cannot do

- **It cannot tell whether you saw it.** `delivered` means Discord accepted the message.
- **It sends the pointer and nothing else**: no embed, no mention, no file, no name of its own — the delivery contract
  allows none.
- **One channel per installation, and not a forum.** The binding names one webhook, which posts to the one channel it was
  made in; a second channel would be a second package under another id. A forum or media channel takes a message only in
  a thread, which the binding cannot name, so Discord refuses it there.
