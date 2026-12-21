# The Microsoft Teams plugin

Jason's notifications, delivered to a [Microsoft Teams](https://www.microsoft.com/microsoft-teams) channel or chat: when
something waits for you or went wrong — an approval, a question, a reply, work that failed, a block, an email that
bounced, an account whose events were not read, an item held at a daily limit — a pointer is posted there by a Workflows
flow. The pointer says how many, and where to look; [the notifications page](../../docs/notifications.md) lists what it
is sent for.

**Proven against Microsoft's documentation only, not yet against the real service.** Its tests run against a stand-in
that answers the way Microsoft's published pages say a flow's webhook answers; no post has been made to a real Teams
channel yet.

## What it does

One thing: the delivery contract [`notification.send`](../../docs/contracts/notifications/notification.send.md). It
posts the pointer the runtime composes —

> 3 approvals and 1 question are waiting in Jason. Ask your agent what Jason is waiting for, or run jason approval
> list and jason decision list.

— to the URL a Teams Workflows flow gives, as the Adaptive Card envelope Microsoft documents for those webhooks, with one
text block holding the pointer's text. **Nothing else about the work travels**: the runtime makes the pointer from counts
and, when protective actions failed, at most three campaign ids, and the delivery contract says exactly what a pointer
may carry.

What leaves the machine is one request to your flow's host: the card, to the URL as you copied it. **The whole URL is
the credential** — its `sig` parameter is what lets anybody who holds it post to your channel — so it is never part of
the binding, and the plugin never logs it, returns it or repeats any part of it in a failure. The plugin host masks the
whole value in every line it writes, and its own line about the call names the path, never the query that carries the
signature.

It supports the URL a Workflows flow gives. The Office 365 connectors' incoming webhooks were retired in May 2026, and
their URLs do not work here.

## What you need

- **A Teams channel or chat** you can post to, and the **Workflows** app in Teams.
- **A flow with the trigger "When a Teams webhook request is received"**, which posts to that channel or chat.
- **Jason 0.52.5 or newer**, which publishes this package for the install verb.

## Installing it

**1. Make the flow and copy its URL.** In Teams, open **Workflows**, create a flow from the template that posts to a
channel (or a chat) when a webhook request is received, choose the team and channel, and finish. Leave **Who can trigger
the flow** at **Anyone**: the `sig` in the URL is the credential, and with any other choice the flow will most likely
refuse the post, probably with a 401 (Microsoft does not document what that setting answers). The last step shows the flow's URL: copy it whole. Do not cut it anywhere.

**2. Place the package:**

```sh
jason plugin install teams
```

**3. Name it, grant its host and give it the URL.** The commands come first, because each changes only its own entry of
the settings file and so cannot damage the rest of it, and each reloads the plugins in the same act. The host in the
grant line is a made-up example: write the one in your URL, as the paragraph below the block says.

```sh
jason plugin grant teams --http default0a1b2c3d4e5f60718293a4b5c6d7e8.f9.environment.api.powerplatform.com --actor human:you@example.com
jason plugin set-config teams url --actor human:you@example.com
jason notification name teams --actor human:you@example.com
```

`set-config` asks for the value without showing it, or reads it from standard input, and never takes it as an argument,
so the URL stays out of your shell's history. `jason notification name teams` names the channel as the `Notifications`
entry does, with no binding, and `jason plugin list --human` says whether the URL is set.

**Or write the same entries by hand**, in `~/.jason/config/settings.json`. The block below shows only the keys to
**add**: put them inside the `Notifications` and `Plugins` objects the file already has, beside what is there, and make
either object only where the file has none. Never paste the block in place of the file, which may hold `Routes`, `Roles`
and grants for other plugins, and never as a second `Plugins` key beside the first.

```json
{
  "Notifications": {
    "Plugins": {
      "teams": { "Enabled": true }
    }
  },
  "Plugins": {
    "Grants": {
      "teams": { "Http": ["default0a1b2c3d4e5f60718293a4b5c6d7e8.f9.environment.api.powerplatform.com"] }
    },
    "Config": {
      "teams": { "url": "https://default0a1b2c3d4e5f60718293a4b5c6d7e8.f9.environment.api.powerplatform.com:443/powerautomate/automations/direct/workflows/…/triggers/manual/paths/invoke?api-version=1&sp=%2Ftriggers%2Fmanual%2Frun&sv=1.0&sig=…" }
    }
  }
}
```

Naming the plugin under `Notifications:Plugins` is what makes it a channel; a plugin not named there is never invoked.

**The URL** is pasted as `url`, exactly as you copied it. Where `Plugins:Config:teams:url` says nothing, it is read from
the environment variable `TEAMS_WEBHOOK_URL`: to keep it out of the settings file, grant that variable as well —
`"teams": { "Http": ["…"], "Env": ["TEAMS_WEBHOOK_URL"] }` — and put it in the environment of the runtime, not of your
shell. A runtime started at logon has the account's logon environment, so set it as a user environment variable there.

**The grant names your flow's host**: the part of the URL between `https://` and the next `/` or `:`, an environment's
host under `environment.api.powerplatform.com`, without the `:443` the URL writes after it. The host above is a made-up
example of that shape; yours is in the URL you copied. It is your tenant's, so the manifest says `any_granted_host` and
names only that made-up example; the star in a grant means that example alone, so your host is named, in the `grant`
command above as in the block.

**4. Reload:**

```sh
jason plugin reload
jason plugin list --human
```

`teams` is listed `valid`, of kind `notification`. The next burst of waiting things is posted to your channel as well as
shown as a toast.

**When the first one comes.** Not at once: nothing is sent in the first minute after the runtime starts, and a burst of
waiting things is sent only after about 60 quiet seconds (`Notifications:QuietSeconds`). After a notification that
reached anybody, the toast included, the next waits `Notifications:MinIntervalMinutes`, 30 by default.
`jason notification test teams` checks the channel at once, without waiting. [The notifications
page](../../docs/notifications.md#2-when) has the rule.

**5. Check:**

```sh
jason status
```

It prints JSON; read two checks in it. Under `notifications`, `teams` must not be named as a channel that cannot deliver: a
binding that fails the package's schema shows there as "teams is on but cannot deliver: binding_invalid" with the reason, and a
plugin that is not loaded as "unavailable: not loaded". Under `plugin_grants`, `Http` must not be named for `teams`: the grant is the host of your flow's URL, written in step 3. `Env` is not named for `teams`
while the key `url` holds the flow's URL, in the settings file or a `JASON_` variable: the plugin reads the key first, so
`TEAMS_WEBHOOK_URL` needs no grant then. It is named while the key holds nothing and the variable is not granted, and
the check never decides whether Jason is ready. For a channel named with a destination, `jason plugin list` and `jason status` still name the stand-in variable; it is expected, and granting it is needed only where the token is kept in the variable.

A granted host that is not your flow's is not shown here either; compare the two by eye.

What the check cannot see is a secret or an address that is wrong, such as a revoked webhook or a mistyped key: that
shows only at a delivery, in the same command, as the `notifications` check `failed` with its reason. A setting that is
missing is named by `jason plugin list --human`. A clean check does not prove a delivery. To try one now, send the
channel a test, which says what it did, delivered, or failed with the code and the detail, and counts toward nothing:

```sh
jason notification test teams --actor human:you@example.com
```

## A second Teams channel

Make a second flow, and put its URL beside the first under a name of your choosing — a lower-case letter, then lower-case
letters, digits, `-` and `_`, such as `"sales": "https://…"` under `Plugins:Config:teams` — and name it in the binding:
`"Binding": { "destination": "sales" }`. The name begins with a letter because a value of digits alone in
`settings.json` is read back as a number, not as text
([routing.md](../../docs/routing.md), "What a global binding cannot express"), and the binding takes text; for the same
reason the two names `true` and `false` are not usable, since a settings file reads them back as booleans. The binding holds that name and nothing else; a binding that holds a URL, or any
field but `destination`, is refused. The installation still has one `teams` channel: to post to two at once, a second
package under another id is needed, as for any notification plugin. `TEAMS_WEBHOOK_URL` stands in for the default
destination only, the one a binding without a `destination` reads. `jason plugin set-config teams sales` sets the
second URL as the first. Where a named destination's URL is not set, the failure names the setting, `url`, as the
destination's, never the name itself, since the failure's line reaches every subscriber of its kind; `jason plugin list`
names the key that is missing.

## What it reports

Each notification is one line in the journal (`jason journal list --kind notification_sent`), with every channel's
outcome. A failure says the status the flow answered and the plugin's own sentence; never the URL, the flow's own error
text or the host's.

| Outcome | When |
|---|---|
| `delivered` | the flow answered a 2xx: 202 Accepted is what the template's flow answers, the one answer Microsoft documents for a flow without a Response action, and another 2xx from the flow's host is taken as accepted too. It means the flow accepted the request, not that Teams showed the card; there is no receipt |
| `failed` `notification_unreachable` (transient) | the flow's host did not answer, or answered 408, 429 or 5xx; a 429's `Retry-After` is said in the detail. The runtime tries once more, thirty seconds later |
| `failed` `notification_unauthorized` (permanent) | no URL was found; the value is not an `https` URL with a host, a path and a `sig` parameter, or holds a space or a `#`; or the flow answered 401, 403 or 404 (a wrong URL, a flow turned off or deleted, or, most likely, **Who can trigger the flow** set to anything but **Anyone**) |
| `failed` `notification_refused` (permanent) | any other answer, such as 400 for a body the flow does not read |
| `failed` `http_host_not_allowed` (permanent) | a host is granted, but not the URL's: grant the host the URL names. The refusal names the host, never the path or the query |
| `failed` `capability_not_granted` (permanent) | no host is granted to the package at all, as right after `jason plugin install teams`: grant your flow's host (step 3) |
| `not_attempted` `binding_invalid` | the binding fails the package's schema: a `destination` that is not a name beginning with a letter, or any other field |
| `not_attempted` `unavailable` | the package is not loaded |

Any 2xx is delivered, not only the 202 the template's flow answers: no Microsoft page gives the status of the Teams
trigger itself, the answer comes from the host the URL names, and a 2xx tried again would post a card the flow may
already have taken a second time. A lost answer is the other way round: when the flow's host does not answer, or the
answer does not come back in time, after the flow took the request, the runtime tries once more, as for every transient
failure, and the card may be posted twice. A 408 or a 5xx is tried again the same way and can post it twice as well: a
flow can post the card and then answer one of them, by a Response action that times out or a gateway that fails after it
took the request. A Workflows webhook takes no key that would let the flow see a repeat.

Every refusal the plugin makes of the URL is made before any request. A failure never fails the approval or the question
the pointer was about: nothing waits on a notification.

## What it cannot do

- **It cannot tell whether the card was shown.** A flow without a Response action answers 202 as soon as it is started;
  whether its next step posted the card is in the flow's run history in the Workflows app, which is where to look when
  `delivered` is reported and nothing appears.
- **It posts as the flow does**, which Teams shows as the Workflows bot, not as you.
- **It sends the pointer and nothing else**: no title, no buttons, no mention of its own making — the delivery contract
  allows none.
- **A flow edited to another trigger, or to an action that does not post the card, is not read** the same way; keep the
  template's trigger. A flow given a Response action answers what that action says: a 2xx is counted as delivered whether
  or not the card was posted, and anything else is a failure.
- **It is not yet proven against a real tenant.** The answers it maps — the 401, 403 and 404 a wrong or deleted flow
  gets, a 429's `Retry-After`, whether a body other than a card is shown — are Microsoft's to confirm, and so is the status
  a real flow answers on success: 202 is documented only for the Logic Apps Request trigger, and the Teams pages give no
  status at all, so any 2xx is taken as delivered. No Microsoft page says what **Who can trigger the flow** set to
  anything but **Anyone** answers either: a 401 is the likely answer, not a documented one. The first real post is the
  check.
