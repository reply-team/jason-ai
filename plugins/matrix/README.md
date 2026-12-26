# The Matrix plugin

Jason's notifications, delivered to a room on [Matrix](https://matrix.org): when something waits for you or went wrong — an
approval, a question, a reply, work that failed, a block, an email that bounced, an account whose events were not read, an
item held at a daily limit — a pointer is posted there. The pointer says how many, and where to look; [the notifications
page](../../docs/notifications.md) lists what it is sent for.

**Unencrypted rooms only.** The plugin cannot encrypt. To check a room in Element, open its settings and then **Security &
Privacy**: **Encryption** must be off. Encryption that is on can never be turned off, so for an encrypted room make a new one
and turn encryption off as you create it. Before each message the plugin asks the homeserver the same question, and posts
nothing to an encrypted room. Whoever runs the homeserver of anybody in an unencrypted room can read what is posted there.

**Proven against Matrix's documentation only, not yet against the real service.** Its tests run against a stand-in that
answers as the [client-server specification](https://spec.matrix.org/latest/client-server-api/) and the published source of
Synapse and Dendrite say a homeserver answers; no message has been posted to a real room yet.

**It works with a homeserver that runs Synapse or Dendrite.** The specification sends a message with `PUT`, and a Jason
plugin can send only `GET` and `POST`. Synapse and Dendrite also take a `POST`, by their source
([Synapse](https://github.com/element-hq/synapse/blob/develop/synapse/rest/client/room.py),
[Dendrite](https://github.com/element-hq/dendrite/blob/main/clientapi/routing/routing.go)); the specification does not list
it, so another server need not, and a later version of these two may stop. By their source, Tuwunel and Continuwuity do not
take it. On such a server every notification ends `notification_refused`, saying so.

## What it does

One thing: the delivery contract [`notification.send`](../../docs/contracts/notifications/notification.send.md). It posts
the pointer the runtime composes —

> 3 approvals and 1 question are waiting in Jason. Ask your agent what Jason is waiting for, or run jason approval
> list and jason decision list.

— as a plain text message to one room, marked as mentioning nobody. **Nothing else about the work travels**: the runtime
makes the pointer from counts and, when protective actions failed, at most three campaign ids, and the delivery contract
says exactly what a pointer may carry. The title and the counts the contract hands a plugin are not sent.

What leaves the machine is two requests to your homeserver: whether the room is encrypted, and the message. The access
token travels in the `Authorization` header, never in an address. The room's id is in the path of both, which is Matrix's
design; the plugin host masks it, as it masks the token, in every line it writes.

## What you need

- **A Matrix account for Jason**, apart from your own. Matrix apps do not notify you of messages your own account sends, so
  a pointer posted as you would arrive silently.
- **An unencrypted room** that account and you have both joined. Invite the account, sign in as it once and accept.
- **The room's internal id.** In Element: the room's settings, **Advanced**, **Internal room ID**. It begins with `!`. An
  address that begins with `#` is not the id.
- **The account's access token** (below).
- **Jason 0.54.0 or newer**, which publishes this package for the install verb.

## Getting the access token

**The token gives full access to the account**, not to one room. That is the other reason for an account of its own. Keep
the token as you would a password.

**On matrix.org, do not copy the token Element shows.** A token that begins with `mat_` is short-lived and renewed by the
app, so it soon stops working. Sign in with the account's password instead, which gives a token that begins with `mct_` and
usually does not expire. Write a file `login.json`, with the account's name and password in it:

```json
{
  "type": "m.login.password",
  "identifier": { "type": "m.id.user", "user": "jason-alerts" },
  "password": "the-password-of-that-account",
  "initial_device_display_name": "Jason"
}
```

Send it (on Windows, write `curl.exe`), copy the `access_token` of the answer, and delete the file:

```sh
curl -X POST -H "Content-Type: application/json" --data "@login.json" https://matrix-client.matrix.org/_matrix/client/v3/login
```

An account made through Google, GitHub or another sign-in has no password to use here, so make this one with a password.

**On another homeserver**, the same request to its address works where it takes a password. Where it does not use the newer
sign-in, the token Element shows under **Settings**, **Help & About**, **Advanced**, **Access Token** works too, until that
session is signed out: close the window rather than signing out.

To take the token back, sign the account's `Jason` session out in Element, under **Settings**, **Sessions**.

## Installing it

**1. Install the package:**

```sh
jason plugin install matrix
```

**2. Grant it its host, give it its settings and name it.** The commands come first, because each changes only its own
entry of the settings file and so cannot damage the rest of it, and each reloads the plugins in the same act:

```sh
jason plugin grant matrix --http matrix-client.matrix.org --actor human:<Your name>
jason plugin set-config matrix token --actor human:<Your name>
jason plugin set-config matrix room --actor human:<Your name>
jason notification name matrix --actor human:<Your name>
```

Each `set-config` asks for the value without showing it, or reads it from standard input, and never takes it as an
argument, so the token stays out of your shell's history. The last line names the channel, with no binding.

**On a homeserver other than matrix.org**, grant that server's host instead, and give the plugin its address, `https://`
and the host with nothing after:

```sh
jason plugin grant matrix --http matrix.example.com --actor human:<Your name>
jason plugin set-config matrix homeserver --actor human:<Your name>
```

The address is the one apps connect to, which is not always the name after the colon in your user id: open
`https://<that name>/.well-known/matrix/client` in a browser, and `base_url` under `m.homeserver` is it. A server on a port
of its own is granted with the port, `matrix.example.com:8448`.

**Or write the same entries by hand**, in `~/.jason/config/settings.json`. The block below shows only the keys to
**add**: put them inside the `Notifications` and `Plugins` objects the file already has, beside what is there, and make
either object only where the file has none. Never paste the block in place of the file, which may hold `Routes`, `Roles`
and grants for other plugins, and never as a second `Plugins` key beside the first.

```json
{
  "Notifications": {
    "Plugins": {
      "matrix": { "Enabled": true }
    }
  },
  "Plugins": {
    "Grants": {
      "matrix": { "Http": ["matrix-client.matrix.org"] }
    },
    "Config": {
      "matrix": { "token": "the-access-token", "room": "!the-room-id:matrix.org" }
    }
  }
}
```

**The token can instead come from the environment.** Grant the variable as well — `"Env": ["MATRIX_ACCESS_TOKEN"]` — and put
`MATRIX_ACCESS_TOKEN` in the environment of the runtime, not of your shell. A runtime started at logon has the account's
logon environment, not your shell's profile, so set it as a user environment variable there. When both are present the
setting wins.

**3. Reload**, after an edit by hand, and look:

```sh
jason plugin reload
jason plugin list --human
```

`matrix` is listed `valid`, of kind `notification`, with the settings that are set and those that are missing. The next
burst of waiting things is posted to your room as well as shown as a toast.

**When the first one comes.** Not at once: nothing is sent in the first minute after the runtime starts, and a burst of
waiting things is sent only after about 60 quiet seconds (`Notifications:QuietSeconds`). After a notification that
reached anybody, the toast included, the next waits `Notifications:MinIntervalMinutes`, 30 by default.
`jason notification test matrix` checks the channel at once, without waiting. [The notifications
page](../../docs/notifications.md#2-when) has the rule.

**4. Check.** `jason status` names a channel that cannot deliver under `notifications`, and a grant that is missing under
`plugin_grants`. It cannot see a wrong token, a wrong room or an encrypted one: that shows only at a delivery. Send the
channel a test, which says delivered, or failed with the code and the reason, and counts toward nothing:

```sh
jason notification test matrix --actor human:<Your name>
```

## What it reports

Every outcome is a line in the journal (`jason journal list --kind notification_sent`). A failure says the status, Matrix's
own code for it, such as `M_FORBIDDEN`, and the plugin's own sentence; never the homeserver's text, which may name the
account and the room.

| Outcome | When |
|---|---|
| `delivered` | the homeserver answered with the message's event id, which is the receipt |
| `failed` `notification_unreachable` (transient) | no answer, a 429 or a 5xx, or a 2xx to the message that is not Matrix's. The runtime tries once more, thirty seconds later |
| `failed` `notification_unauthorized` (permanent) | no token, a token with a space in it, or a 401: the token is wrong, expired or signed out |
| `failed` `notification_refused` (permanent) | the room is encrypted; a 403, where the account has not joined the room or may not post in it; no room, or a value that is not a room's id; a homeserver's address that is not one, or that answers as no homeserver does; a homeserver that does not take a `POST`; any other refusal |
| `failed` `http_host_not_allowed` (permanent) | the homeserver's host is not the one granted |
| `failed` `http_scheme_not_allowed` (permanent) | the homeserver's address is `http://` and not on this machine |
| `failed` `capability_not_granted` (permanent) | no host is granted, which is how the package stands right after it is installed |
| `not_attempted` `binding_invalid` | the notification entry has a binding with any field in it |
| `not_attempted` `unavailable` | the package is not loaded |

**You may see the same pointer twice.** When the homeserver took the message and its answer was lost, or it answered a 5xx
after taking it, the runtime tries once more, as for every transient failure, and the room shows two messages. Matrix tells a
repeat by a transaction id, which only the `PUT` carries. It is the same pointer, and nothing in Jason was done twice.

A failure never fails the approval or the question the pointer was about: nothing waits on a notification.

## What it cannot do

- **It cannot post to an encrypted room**, and cannot make a room unencrypted.
- **It cannot renew a token.** One that expires ends every notification `notification_unauthorized` until you set another.
- **It cannot tell whether you saw it.** `delivered` means the homeserver accepted the message; whether your phone makes a
  sound is your Matrix app's notification settings for the room.
- **It posts the pointer and nothing else**: no formatting, no mention, no attachment — the delivery contract allows none.
- **One room per installation.** A second would be a second package under another id.
