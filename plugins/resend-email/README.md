# The Resend email plugin

Jason's notifications, sent as an email through [Resend](https://resend.com): when something waits for you or went
wrong — an approval, a question, a reply, work that failed, a block, an email that bounced, an account whose events
were not read, an item held at a daily limit — a pointer arrives in the inbox you chose. The pointer says how many, and
where to look; [the notifications page](../../docs/notifications.md) lists what it is sent for.

**Proven against Resend's documentation only, not yet against the real service.** Its tests run the package in Jason's
plugin host against a stand-in that answers as Resend's published reference says Resend answers
([Send Email](https://resend.com/docs/api-reference/emails/send-email), the
[error codes](https://resend.com/docs/api-reference/errors) and the
[rate limits](https://resend.com/docs/api-reference/rate-limit)); no email has been sent through Resend itself.

## What it does

One thing: the delivery contract [`notification.send`](../../docs/contracts/notifications/notification.send.md). It sends
the pointer the runtime composes —

> 3 approvals and 1 question are waiting in Jason. Ask your agent what Jason is waiting for, or run jason approval
> list and jason decision list.

— as the plain text of one email whose subject is the pointer's title, `Jason`, with Resend's Send Email. **Nothing else
about the work travels**: the runtime makes the pointer from counts and, when protective actions failed, at most three
campaign ids, and the delivery contract says exactly what a pointer may carry. The counts the contract hands a plugin
are not sent separately. The email is to one address, with no copy and no blind copy, and no HTML.

What leaves the machine is one request to `api.resend.com`: the pointer, the sender and the recipient addresses, and
the API key in the request's `Authorization` header.

## What you need

- **A Resend account and an API key.** In Resend, open *API Keys* and create one. A key restricted to sending emails is
  enough, and is the one to use.
- **A sender Resend will send from.** Resend's test sender, `onboarding@resend.dev`, **sends only to the address of your own
  Resend account**: with it, the recipient is that address, and any other recipient is refused by Resend. To send to anyone
  else, or from your own address, verify a domain in Resend (*Domains*, then the DNS records it shows) and use an address on
  it as the sender. Resend's [own page on this error](https://resend.com/docs/knowledge-base/403-error-resend-dev-domain)
  says the same.
- **Jason 0.52.5 or newer**, which publishes this package for the install verb.

**The API key is the secret**: whoever has it can send mail as your account, so keep it as you would a password. It is kept
out of the binding: it is read only from the settings' `Plugins:Config` or from a variable you grant, and the plugin host
masks it wherever it writes. The two addresses are not secrets, but they are a person's own, so they are kept in the same
place and out of the binding, out of every line the host writes about the call and out of every failure's text.

## Installing it

**1. Install the package.** Every release of Jason from 0.52.5 on publishes it as `jason-plugin-resend-email.zip`,
listed in that release's `checksums.txt`, and the Jason you run installs the one its own release published:

```sh
jason plugin install resend-email
```

**2. Name it, grant it and give it the key and the addresses**, in `~/.jason/config/settings.json`:

```json
{
  "Notifications": {
    "Plugins": {
      "resend-email": { "Binding": {} }
    }
  },
  "Plugins": {
    "Grants": {
      "resend-email": { "Http": ["api.resend.com"] }
    },
    "Config": {
      "resend-email": {
        "api_key": "re_your_api_key",
        "from": "Jason <jason@your-verified-domain.example>",
        "to": "you@your-company.example"
      }
    }
  }
}
```

Three entries do three things. `Notifications:Plugins:resend-email` is what makes it a channel; a plugin not named there is
never invoked, and the binding is empty because the addresses are named in the configuration. `Plugins:Grants:resend-email`
gives the package the one host its manifest asks for; **declaring is not permission**, and until the grant is written the
package is refused (see the table below). `Plugins:Config:resend-email` holds the key, the sender and the recipient, which the
plugin reads with `host.config`. The sender is one address, or a name and an address written as `Name <address>`; the
recipient is one address, with no name and no list. A value that is not one is refused before any request, and what was
written is not repeated in the failure.

**The three can instead come from the environment.** Grant the variables as well —
`"resend-email": { "Http": ["api.resend.com"], "Env": ["RESEND_API_KEY", "RESEND_FROM", "RESEND_TO"] }` — and put them in the
environment of the runtime, not of your shell. A runtime started at logon, by a logon task, a LaunchAgent or a
`systemd --user` unit, has the account's logon environment, not your shell's profile, so set them as user environment
variables there. Each is read from the settings first and from its variable where the settings say nothing.

**3. Reload:**

```sh
jason plugin reload
jason plugin list --human
```

`resend-email` is listed `valid`, of kind `notification`. The next burst of waiting things is sent to your inbox as well
as shown as a toast; `jason runtime status --human` says what each channel did last.

## A second recipient

Put a second address beside the first under a name of your choosing — lower-case letters, digits, `-` and `_`, starting
with a letter, such as `sales` — as `<name>_to` under `Plugins:Config:resend-email` (`"sales_to": "…"`), and name it in the
binding: `"Binding": { "destination": "sales" }`. The name must start with a letter because a settings file reads a string of
digits back as a number, so a name of digits alone would never reach the plugin as the string it asks for; a name that is
not one is `binding_invalid`. The binding holds that name and nothing else. The key and the sender are the account's and
are the same for every destination. The installation still has one `resend-email` channel, which sends to the one
recipient its binding names: to send to two at once, a second package under another id is needed, as for any notification
plugin. The variable `RESEND_TO` stands in for the default recipient only, and a named destination never falls back to the
default's address or to the variable.

## What it reports

Every outcome is a line in the journal (`jason journal list --kind notification_sent`). The HTTP status decides; Resend's
own name for the error, from the table on its errors page, is passed on in the failure's message, and a wait's
`retry-after` with it. Resend's message is never passed on: for the test sender's refusal it names your account's address.

| Outcome | When |
|---|---|
| `delivered` | Resend answered 200 with the id of the email, which is the receipt |
| `failed` `notification_unreachable` (transient) | no answer, a 429 (a rate limit, or the daily or monthly quota), a 5xx, a 409 that says another request with the same key is in progress, or a 200 whose body is not the id Resend documents. The runtime tries once more, thirty seconds later |
| `failed` `notification_unauthorized` (permanent) | 401 or 403 — a key that is missing, restricted, not active, suspended or invalid — or no key at all, or a value where the key belongs that is not one. Nothing is sent in the last two cases |
| `failed` `notification_refused` (permanent) | a 403 `validation_error`, which Resend answers an email it will not send as it stands: a sender whose domain is not verified, or the test sender writing to an address that is not your account's own; any other answer, such as a 400 or a 422; and, before any request, no sender or no recipient, or a value for either that is not an address |
| `failed` `http_host_not_allowed` (permanent) | a host is granted to the package, but not `api.resend.com` |
| `failed` `capability_not_granted` (permanent) | no host is granted to the package at all, which is how it stands right after the install, until step 2 |
| `not_attempted` `binding_invalid` | the binding has a `destination` that is not a name, or another field |
| `not_attempted` `unavailable` | the package is not loaded |

A 200 with any other body, such as the page a proxy or a captive gateway answers in Resend's place, is
`notification_unreachable`: nothing may have been sent, and a pointer that did not arrive is better tried again than counted as
delivered. The notification's own id travels as the `Idempotency-Key`, so the one repeat the runtime makes cannot send the
email twice: a key is kept for 24 hours, and Resend's reference gives it to prevent duplicated emails. The request carries the `User-Agent` Resend's
reference asks of every client, since a request without one is answered with a 403.

A failure never fails the approval or the question the pointer was about: nothing waits on a notification.

## What it cannot do

- **It cannot tell whether you read it, or whether it arrived.** `delivered` means Resend accepted the email for sending; a
  mailbox that refuses it afterwards, or files it as spam, is outside what a plugin is told.
- **It sends the pointer and nothing else**: no HTML, no attachment, no copy, no tag and no header of its own — the delivery
  contract allows none.
- **One recipient per destination, and a plan's own limits.** A free Resend account has a daily and a monthly sending quota
  and a limit of requests per second, which a burst of Jason's pointers does not come near; Resend answers a 429 when one is
  reached, and the failure says which.
