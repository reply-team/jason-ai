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
channel (or a chat) when a webhook request is received, choose the team and channel, and finish. The last step shows
the flow's URL: copy it whole. Do not cut it anywhere.

**2. Place the package:**

```sh
jason plugin install teams
```

**3. Name it, grant its host and give it the URL**, in `~/.jason/config/settings.json`:

```json
{
  "Notifications": {
    "Plugins": {
      "teams": { "Enabled": true }
    }
  },
  "Plugins": {
    "Grants": {
      "teams": { "Http": ["prod-12.northeurope.logic.azure.com"] }
    },
    "Config": {
      "teams": { "url": "https://prod-12.northeurope.logic.azure.com:443/workflows/…/triggers/manual/paths/invoke?api-version=…&sp=…&sv=1.0&sig=…" }
    }
  }
}
```

Naming the plugin under `Notifications:Plugins` is what makes it a channel; a plugin not named there is never invoked.

**The URL** is pasted as `url`, exactly as you copied it. Where `Plugins:Config:teams:url` says nothing, it is read from
the environment variable `TEAMS_WEBHOOK_URL`: to keep it out of the settings file, grant that variable as well —
`"teams": { "Http": ["…"], "Env": ["TEAMS_WEBHOOK_URL"] }` — and put it in the environment of the runtime, not of your
shell. A runtime started at logon has the account's logon environment, so set it as a user environment variable there.

**The grant names your flow's host**: the part of the URL between `https://` and the next `/` or `:`. It is your
tenant's, so the manifest says `any_granted_host` and names only the example host Microsoft's documentation gives; the
star in a grant means that example alone, so your host is named. From the command line:

```sh
jason plugin grant teams --http prod-12.northeurope.logic.azure.com --actor human:you@example.com
```

**4. Reload:**

```sh
jason plugin reload
jason plugin list --human
```

`teams` is listed `valid`, of kind `notification`. The next burst of waiting things is posted to your channel as well as
shown as a toast.

**5. Check:**

```sh
jason status
```

It prints JSON; read two checks in it. Under `notifications`, `teams` must not be named as a channel that cannot deliver: a
binding that fails the package's schema shows there as "teams is on but cannot deliver: binding_invalid" with the reason, and a
plugin that is not loaded as "unavailable: not loaded". Under `plugin_grants`, `Http` must not be named for `teams`: the grant is the host of your flow's URL, written in step 3. `Env` may be named when you keep
the flow's URL in the settings file rather than in the environment: that is expected, not a fault, since the check names what a
plugin asks for and is not granted, and it never decides whether Jason is ready.

A granted host that is not your flow's is not shown here either; compare the two by eye.

What the check cannot see is a secret or an address that is missing or wrong, such as a revoked webhook or a mistyped key:
that shows only at the first delivery, in the same command, as the `notifications` check `failed` with its reason. A clean
check does not prove a delivery. The first notification goes out when something first waits for you; there is no verb that
sends a test one.

## A second Teams channel

Make a second flow, and put its URL beside the first under a name of your choosing — a lower-case letter, then lower-case
letters, digits, `-` and `_`, such as `"sales": "https://…"` under `Plugins:Config:teams` — and name it in the binding:
`"Binding": { "destination": "sales" }`. The name begins with a letter because a value of digits alone in
`settings.json` is read back as a number, not as text
([routing.md](../../docs/routing.md), "What a global binding cannot express"), and the binding takes text. The binding holds that name and nothing else; a binding that holds a URL, or any
field but `destination`, is refused. The installation still has one `teams` channel: to post to two at once, a second
package under another id is needed, as for any notification plugin. `TEAMS_WEBHOOK_URL` stands in for the default
destination only, the one a binding without a `destination` reads.

## What it reports

Each notification is one line in the journal (`jason journal list --kind notification_sent`), with every channel's
outcome. A failure says the status the flow answered and the plugin's own sentence; never the URL, the flow's own error
text or the host's.

| Outcome | When |
|---|---|
| `delivered` | the flow answered 202 Accepted, the one answer Microsoft documents for a flow without a Response action. It means the flow accepted the request, not that Teams showed the card; there is no receipt |
| `failed` `notification_unreachable` (transient) | the flow's host did not answer, or answered 408, 429 or 5xx, or a 2xx that is not 202; a 429's `Retry-After` is said in the detail. The runtime tries once more, thirty seconds later |
| `failed` `notification_unauthorized` (permanent) | no URL was found; the value is not an `https` URL with a host, a path and a `sig` parameter, or holds a space or a `#`; or the flow answered 401, 403 or 404 (a wrong URL, a flow turned off or deleted) |
| `failed` `notification_refused` (permanent) | any other answer, such as 400 for a body the flow does not read |
| `failed` `http_host_not_allowed` (permanent) | a host is granted, but not the URL's: grant the host the URL names. The refusal names the host, never the path or the query |
| `failed` `capability_not_granted` (permanent) | no host is granted to the package at all, as right after `jason plugin install teams`: grant your flow's host (step 3) |
| `not_attempted` `binding_invalid` | the binding fails the package's schema: a `destination` that is not a name beginning with a letter, or any other field |
| `not_attempted` `unavailable` | the package is not loaded |

A 2xx other than 202, such as the page a proxy or a gateway answers in the flow's place, is `notification_unreachable`:
nothing may have reached Teams, and a pointer that did not arrive is better tried again than counted as delivered. The
cost is the other way round, a flow that took the request and was answered wrongly on the way back posts the card twice.
Keep the template's trigger and no Response action, so that the flow answers 202.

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
  template's trigger. A flow given a Response action answers what that action says, which is not 202 unless it says so,
  and is not counted as delivered.
- **It is not yet proven against a real tenant.** The answers it maps — the 401, 403 and 404 a wrong or deleted flow
  gets, a 429's `Retry-After`, whether a body other than a card is shown — are Microsoft's to confirm, and so is the status
  a real flow answers on success: 202 is documented only for the Logic Apps Request trigger, and the Teams pages give no
  status at all, so a flow that answers another 2xx is reported as `notification_unreachable`. The first real post is the
  check.
