# The ntfy plugin

Jason's notifications, delivered to an [ntfy](https://ntfy.sh) topic: when Jason starts waiting for you — an approval
parked at a claim, or a question a role raised — a pointer arrives on whatever device follows the topic.

## What it does

One thing: the delivery contract [`notification.send`](../../docs/contracts/notifications/notification.send.md). It
publishes the pointer the runtime composes —

> 3 approvals and 1 question are waiting in Jason. Ask your agent what Jason is waiting for, or run jason approval
> list and jason decision list.

— with the title `Jason`, to one topic, as JSON to the server's root. **Nothing else about the work travels**: the
runtime makes the pointer from counts and, when protective actions failed, at most three campaign ids, and
the delivery contract, [`notification.send`](../../docs/contracts/notifications/notification.send.md), says
exactly what a pointer may carry.

The topic travels in the body rather than in the path, so the line the plugin host writes about the call in
`~/.jason/work/plugins/pin_…/stderr.log` names the server's root and not your topic.

## What you need

- **A topic.** On the public server, **a topic is readable by anyone who knows its name**: ntfy topics have no owner.
  Choose a name nobody would guess — `jason-` followed by a long random string, not your name — or run your own server
  with an access token.
- **The ntfy app, or anything else that follows the topic**, on the device you want the pointer on.
- **Jason 0.52.5 or newer for this version**, 1.1.1, whose manifest says it reads no setting (`config: []`), a section
  an older runtime refuses; an older runtime takes the package from its own release's tree, and every release carries
  the copy that works with it. **Jason 0.32.0 or newer for the install verb.**

## Installing it

**1. Place the package.** Every release of Jason from 0.32.0 on publishes it as `jason-plugin-ntfy.zip`. If you edited
`plugin.yaml` in a copy of an earlier version to reach your own server, that copy reads as behind and `jason status`
advises `--replace`. `--replace` drops the edit, and the edit is no longer needed: grant the host and keep the binding,
as [Your own server](#your-own-server) says. A copy whose grant was `"*"` loses its server after `--replace`, since the
star means `ntfy.sh`, so grant the host by name first.

```sh
jason plugin install ntfy
```

It checks the package against its line in `checksums.txt` and, unpacked, against the content digest the release's
manifest gives, and places it as `~/.jason/plugins/ntfy` only once both hold. A copy of the directory from the release
you run works too, on any release since 0.2.0; the directory name is the plugin id, so it has to be `ntfy`.

**2. Name it and grant it.** The commands come first, because each changes only its own entry of the settings file and
so cannot damage the rest of it, and each reloads the plugins in the same act. The second checks the binding as a
notification would before it writes the `Notifications` entry:

```sh
jason plugin grant ntfy --http ntfy.sh --actor human:<Your name>
jason notification name ntfy --binding '{"topic":"jason-7c1f9a2e5b40d613"}' --actor human:<Your name>
```

**Or write the same entries by hand**, in `~/.jason/config/settings.json`. The block below shows only the keys to
**add**: put them inside the `Notifications` and `Plugins` objects the file already has, beside what is there, and make
either object only where the file has none. Never paste the block in place of the file, which may hold `Routes`, `Roles`
and grants for other plugins, and never as a second `Plugins` key beside the first.

```json
{
  "Notifications": {
    "Plugins": {
      "ntfy": { "Binding": { "topic": "jason-7c1f9a2e5b40d613" } }
    }
  },
  "Plugins": {
    "Grants": {
      "ntfy": { "Http": ["ntfy.sh"] }
    }
  }
}
```

Naming it under `Notifications:Plugins` is what makes it a channel; a plugin not named there is never invoked. The
binding takes `topic` and, for another server, `server` (`https://your.host`). The grant gives the package the host
its manifest asks for; declaring is not permission.

**A topic of digits only works from 1.0.4.** `settings.json` is read through a string store that turns `"1234567890"`
back into the number `1234567890`, and the schema of every earlier version took text only, so every notification to
such a topic ended `not_attempted` `binding_invalid` with the detail `/topic type`. 1.0.4 takes the number and sends it
as text. A topic of digits past 9007199254740991, the largest whole number every runtime holds exactly, is refused
rather than sent to other digits. The file's store reads other spellings as numbers too, and a number is sent as
JavaScript writes it: `-0` reaches the topic `0`, `1.0` the topic `1`, `1e5` the topic `100000` and `12e2` the topic
`1200`; a spelling that is not a whole number, such as `1e-5`, or is past the limit, such as `1e400`, is refused. A topic
with any other letter in it stays text, so a topic of digits and one `e` is better given a letter that is not `e`. For the
same reason the two topics `true` and `false` are not usable, since the file's store reads them back as booleans, which
the schema refuses as `binding_invalid`.

**3. Reload:**

```sh
jason plugin reload
jason plugin list --human
```

`ntfy` is listed `valid`, of kind `notification`. The next burst of waiting things is sent to your topic as well as
shown as a toast.

**When the first one comes.** Not at once: nothing is sent in the first minute after the runtime starts, and a burst of
waiting things is sent only after about 60 quiet seconds (`Notifications:QuietSeconds`). After a notification that
reached anybody, the toast included, the next waits `Notifications:MinIntervalMinutes`, 30 by default.
`jason notification test ntfy` checks the channel at once, without waiting. [The notifications
page](../../docs/notifications.md#2-when) has the rule.

**4. Check:**

```sh
jason status
```

It prints JSON; read two checks in it. Under `notifications`, `ntfy` must not be named as a channel that cannot deliver: a
binding that fails the package's schema shows there as "ntfy is on but cannot deliver: binding_invalid" with the reason, and a
plugin that is not loaded as "unavailable: not loaded". Under `plugin_grants`, `Http` must not be named for `ntfy`. `Env` may be named when your server needs no
token and you have not granted `NTFY_TOKEN`: that is expected, not a fault, since the check names what a plugin asks
for and is not granted, and it never decides whether Jason is ready. The package reads no setting, so the token is never
kept in the settings file.

What the check cannot see is a secret or an address that is missing or wrong, such as a revoked webhook or a mistyped key:
that shows only at the first delivery, in the same command, as the `notifications` check `failed` with its reason. A clean
check does not prove a delivery. To try one now, send the channel a test, which says what it did, delivered, or failed
with the code and the detail, and counts toward nothing:

```sh
jason notification test ntfy --actor human:<Your name>
```

## A server that needs a token

An ntfy server with access control takes a bearer token. The package reads one variable, `NTFY_TOKEN`, with
`host.env`, and sends it as `Authorization: Bearer …`. It is never part of the binding, and the plugin never logs it or
returns it.

1. Grant it: `"ntfy": { "Http": ["your.host"], "Env": ["NTFY_TOKEN"] }`.
2. Put `NTFY_TOKEN` in the environment of the runtime — not of your shell. A runtime started at logon — by a
   logon task, a LaunchAgent or a `systemd --user` unit — has the account's logon environment, not your shell's
   profile, so set it as a user environment variable there.

## Your own server

The manifest names `ntfy.sh` and says `any_granted_host: true`: the host is yours to grant, and no file of the package
changes, so `jason update` moves the package on as it does the public server's.

1. Grant your server's host, with `:port` when it is not 443: `"ntfy": { "Http": ["your.host"] }` under
   `Plugins:Grants`. The star in a grant means `ntfy.sh` alone, so a server of your own is named.
2. Name the server in the binding: `"server": "https://your.host"`. The binding's schema accepts `http://` too, but the
   plugin host does not: a server other than on the loopback interface is reached over `https`, and an `http` one fails
   with `http_scheme_not_allowed`.
3. Reload.

## What it reports

Every outcome is a line in the journal (`jason journal list --kind notification_sent`):

| Outcome | When |
|---|---|
| `delivered` | the server answered 2xx; the receipt is the id it gave the message |
| `failed` `notification_unreachable` (transient) | the server did not answer, or answered 429 or 5xx. The runtime tries once more, thirty seconds later |
| `failed` `notification_unauthorized` (permanent) | the server answered 401 or 403: the token is wrong, or one is needed and none was granted |
| `failed` `notification_refused` (permanent) | any other answer the server will not change its mind about, such as 400 for a topic it rejects |
| `failed` `http_host_not_allowed` (permanent) | the binding names a server the grant does not name; the star means `ntfy.sh` alone |
| `failed` `capability_not_granted` (permanent) | no host is granted to the package at all |
| `failed` `http_scheme_not_allowed` (permanent) | the binding names an `http://` server that is not `localhost`, `127.0.0.1` or `::1` |
| `not_attempted` `binding_invalid` | the binding fails the package's schema: no `topic`, a topic with other than letters, digits, `-` and `_`, a topic of digits past 9007199254740991, or a `server` with a path |
| `not_attempted` `unavailable` | the package is not loaded |

A failure never fails the approval or the question the pointer was about: nothing waits on a notification.

A server that did not answer is said as such in the line's `detail`, with the operating system's reason and without the
address it names, the binding's `server`: the line reaches every subscriber of its kind, and a failure's message names
no value of the binding. The plugin host's own refusal `http_host_not_allowed` is the host's words, not the plugin's,
and names the host it refused.

## What it cannot do

- **It cannot tell whether you saw it.** `delivered` means the server accepted the message; whether a phone showed it is
  between the server and the phone.
- **It sends the pointer and nothing else**: no priority, no tags, no click action, no attachment, no other field of
  its own making — the delivery contract allows none.
- **One topic per installation.** The binding names one; a second topic would be a second package under another id.
