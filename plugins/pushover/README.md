# The Pushover plugin

Jason's notifications, delivered to your devices by [Pushover](https://pushover.net): when something waits for you or went
wrong — an approval, a question, a reply, work that failed, a block, an email that bounced, an account whose events were
not read, an item held at a daily limit — a pointer arrives in the Pushover app on whatever devices your account has. The
pointer says how many, and where to look; [the notifications page](../../docs/notifications.md) lists what it is sent for.

**Proven against Pushover itself for its one job: a notification sent through it and received on a device.** The
answers to a wrong application token or user key and the other refusals follow Pushover's published reference
([pushover.net/api](https://pushover.net/api): pushing messages, the response format, the limits and being friendly to the
API), and are tested in Jason's plugin host against a stand-in that answers as that reference says Pushover answers. The reference prints one error body, for a user key; the bodies the
stand-in gives for a bad application token and a blank message follow the shape it describes, and are the part most worth
confirming against the service.

## What it does

One thing: the delivery contract [`notification.send`](../../docs/contracts/notifications/notification.send.md). It sends
the pointer the runtime composes —

> 3 approvals and 1 question are waiting in Jason. Ask your agent what Jason is waiting for, or run jason approval
> list and jason decision list.

— as the text of one message, under the title `Jason`, with Pushover's messages API. **Nothing else about the work
travels**: the runtime makes the pointer from counts and, when protective actions failed, at most three campaign ids, and
the delivery contract says exactly what a pointer may carry. The counts the contract hands a plugin are not sent.

What leaves the machine is one request to `api.pushover.net`: the pointer's title and text, with your application's token
and your user key, in the body of the request. No priority, sound, link or device is sent, so a pointer is a normal
message to every device on the account, and never the kind that repeats until you acknowledge it.

## What you need

- **A Pushover account, and the Pushover app on a device that follows it.** Pushover's own pages say what the app costs.
- **An application of your own.** Register one on pushover.net, as the *Application Registration* part of
  [the API reference](https://pushover.net/api) describes, and name it `Jason`: its icon is the one shown beside each
  message. Pushover gives it a token of 30 letters and digits, which is the `token` below.
- **Your user key**, 30 letters and digits, which Pushover gives every account, or the key of a delivery group you made,
  which is the `user` below. A group's key reaches every active member, and a message to a group counts once for each of
  them in the monthly quota. One key only: the API also takes a comma-separated list of keys, which this plugin does not.
- **Jason 0.52.5 or newer**, which publishes this package for the install verb.

**Both are secrets**: whoever has the token can send as your application, and whoever has the key can send to you, so keep
them as you would a password. Jason keeps them out of the binding: they are read only from the settings' `Plugins:Config` or
from variables you grant, which the plugin host masks wherever it writes. They travel in the request's body and never in
its address, which the host writes in its line about the call.

## Installing it

**1. Install the package.** Every release of Jason from 0.52.5 on publishes it as `jason-plugin-pushover.zip`, listed in
that release's `checksums.txt`, and the Jason you run installs the one its own release published:

```sh
jason plugin install pushover
```

**2. Name it, grant it and give it the two secrets.** The commands come first, because each changes only its own entry of
the settings file and so cannot damage the rest of it, and each reloads the plugins in the same act:

```sh
jason plugin grant pushover --http api.pushover.net --actor human:<Your name>
jason plugin set-config pushover token --actor human:<Your name>
jason plugin set-config pushover user --actor human:<Your name>
jason notification name pushover --actor human:<Your name>
```

Each `set-config` asks for the value without showing it, or reads it from standard input, and never takes it as an
argument, so a secret stays out of your shell's history. `jason notification name pushover` names the channel as the
`Notifications` entry does, with no binding. `jason plugin list --human` says which of the two are set and which are
missing.

**Or write the same entries by hand**, in `~/.jason/config/settings.json`. The block below shows only the keys to
**add**: put them inside the `Notifications` and `Plugins` objects the file already has, beside what is there, and make
either object only where the file has none. Never paste the block in place of the file, which may hold `Routes`, `Roles`
and grants for other plugins, and never as a second `Plugins` key beside the first.

```json
{
  "Notifications": {
    "Plugins": {
      "pushover": { "Enabled": true }
    }
  },
  "Plugins": {
    "Grants": {
      "pushover": { "Http": ["api.pushover.net"] }
    },
    "Config": {
      "pushover": { "token": "your-application-token", "user": "your-user-key" }
    }
  }
}
```

Three entries do three things. `Notifications:Plugins:pushover` is what makes it a channel; a plugin not named there is
never invoked, and it takes no binding, because Pushover's account is the two secrets. `Plugins:Grants:pushover` gives the
package the one host its manifest asks for; declaring is not permission. `Plugins:Config:pushover` holds the token and the
key, which the plugin reads with `host.config`.

**Either can instead come from the environment.** Grant the variable as well —
`"pushover": { "Http": ["api.pushover.net"], "Env": ["PUSHOVER_TOKEN", "PUSHOVER_USER"] }` — and put `PUSHOVER_TOKEN` and
`PUSHOVER_USER` in the environment of the runtime, not of your shell. A runtime started at logon, by a logon task, a
LaunchAgent or a `systemd --user` unit, has the account's logon environment, not your shell's profile, so set them as
user environment variables there. Each is read on its own, and the setting wins over the variable.

**3. Reload:**

```sh
jason plugin reload
jason plugin list --human
```

`pushover` is listed `valid`, of kind `notification`. The next burst of waiting things is sent to your devices as well as
shown as a toast.

**When the first one comes.** Not at once: nothing is sent in the first minute after the runtime starts, and a burst of
waiting things is sent only after about 60 quiet seconds (`Notifications:QuietSeconds`). After a notification that
reached anybody, the toast included, the next waits `Notifications:MinIntervalMinutes`, 30 by default.
`jason notification test pushover` checks the channel at once, without waiting. [The notifications
page](../../docs/notifications.md#2-when) has the rule.

**4. Check:**

```sh
jason status
```

It prints JSON; read two checks in it. Under `notifications`, `pushover` must not be named as a channel that cannot deliver: a
binding that fails the package's schema shows there as "pushover is on but cannot deliver: binding_invalid" with the reason, and a
plugin that is not loaded as "unavailable: not loaded". Under `plugin_grants`, `Http` must not be named for `pushover`. `Env` is not named for `pushover`
while the keys `token` and `user` hold the token and the user key, in the settings file or `JASON_` variables: the plugin
reads each key first, so its variable needs no grant then. It is named while a key holds nothing and neither variable is
granted, and the check never decides whether Jason is ready.

What the check cannot see is a secret or an address that is wrong, such as a revoked webhook or a mistyped key: that
shows only at a delivery, in the same command, as the `notifications` check `failed` with its reason. A setting that is
missing is named by `jason plugin list --human`. A clean check does not prove a delivery. To try one now, send the
channel a test, which says what it did, delivered, or failed with the code and the detail, and counts toward nothing:

```sh
jason notification test pushover --actor human:<Your name>
```

## What it reports

Every outcome is a line in the journal (`jason journal list --kind notification_sent`). The HTTP status decides, and the
words in Pushover's `errors` array are passed on in the failure's message, cut at two hundred characters.

| Outcome | When |
|---|---|
| `delivered` | Pushover answered 200 with `status` 1, whose `request` token is the receipt |
| `failed` `notification_unreachable` (transient) | no answer, a 5xx, or a 2xx whose body is not the JSON Pushover documents. The runtime tries once more, thirty seconds later |
| `failed` `notification_unauthorized` (permanent) | 401 or 403, or an answer that names the `token` or the `user` invalid, or no token or key at all, or a value where one belongs that is not 30 letters and digits |
| `failed` `notification_refused` (permanent) | any other answer, such as a 400 about the message, a 429 (the account's monthly limit, with the limit, what is left and when the count resets where Pushover's headers say), a `status` other than 1 under a 200, and a redirect |
| `failed` `capability_not_granted` (permanent) | no host is granted, which is how the package stands right after it is installed (step 2 above grants it), or a host other than `api.pushover.net` is granted |
| `not_attempted` `binding_invalid` | the notification entry has a binding with any field in it |
| `not_attempted` `unavailable` | the package is not loaded |

A 2xx with any other body, such as the page a proxy or a captive gateway answers in Pushover's place, is
`notification_unreachable`: nothing may have been queued, and a pointer that did not arrive is better tried again than
counted as delivered. The cost is the other way round, a pointer that arrived and was answered wrongly on the way back is
sent twice. So is one whose answer was lost: when Pushover does not answer, or its answer does not come back in time, after
it queued the message, the runtime tries once more, as for every transient failure, and the pointer may be sent twice;
Pushover's messages API takes no key that would let it see a repeat.

A failure never fails the approval or the question the pointer was about: nothing waits on a notification.

## What it cannot do

- **It cannot tell whether you saw it.** `delivered` means Pushover queued the message for your devices.
- **It cannot tell that no device will receive it.** With no active device on the account, Pushover still accepts the
  message, so Jason records `delivered` with a receipt and nothing reaches a phone. Pushover's own `users/validate`
  answers "no active devices" for such an account; the send does not, and this plugin makes no validate call. If nothing
  arrives, look in the Pushover app, signed in on a device that follows the account.
- **It sends the pointer and nothing else**: no priority, sound, link, device or attachment — the delivery contract allows
  none. Every device on the account gets it.
- **One account or group per installation.** A second would be a second package under another id.
- **It is bound by Pushover's monthly limit**, 10,000 messages for an account, shared by every application of it, and a
  message sent to a group counts once for each member. Past it Pushover answers 429 until the count resets, and says that
  repeating a refused request "will not work, no matter how many times you retry it", so the plugin does not: the pointer
  that failed is refused and not sent again later, and the next burst of waiting things sends a new one.
