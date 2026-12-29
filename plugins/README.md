# Plugins

Plugins are JavaScript packages that execute Jason's canonical provider operations against a real
vendor tool — and deliver notifications — inside a short-lived plugin-host process that the
runtime starts from its own executable. Official and community plugins use the same mechanism.

**A provider plugin here is reached because a route sends work to it.** A `provider_op` work item is
routed at the claim to the plugin an operator named for that campaign and operation, and to the
account their binding names; without a route it fails at the claim with `no_route`, and nothing falls
back to whichever other plugin happens to implement the operation. An operator writes routes with
`jason route set`; [docs/plugins.md](../docs/plugins.md) §13 lists what is still missing. A
notification plugin is reached because the `Notifications` settings name it, never by a route (its
contract is [`notification.send`](../docs/contracts/notifications/notification.send.md)). A subscriber is reached because the person granted
it journal kinds, never by a route or by the `Notifications` settings; the runtime hands it each line of those kinds after
it wrote it (its contract is [`subscription.handle`](../docs/contracts/subscriptions/subscription.handle.md)).

This directory is the plugin marketplace of the repository. Each plugin lives in its own folder:

```text
<plugin-id>/
├── plugin.yaml   # identity, version, supported contract versions, operations, requested capabilities
├── main.js       # invoke(operation, input, context)
└── modules/      # optional local JavaScript modules bundled with the plugin
```

The index so far:

| Plugin | What it implements |
|---|---|
| [`reply/`](reply/README.md) | every operation this build publishes — `campaign.get`, `campaign.create`, `list_membership.add`, `campaign.enroll`, `campaign.pause`, `campaign.activate`, `optout.record`, `enrollment.stop`, `enrollment.list`, `engagement.summarize`, `conversation.list`, `conversation.get`, `conversation.reply`, `conversation.classify`, `conversation.close`, `conversation.reopen`, `contact.update`, `contact.delete`, `sender.list`, `schedule.list`, `social_invitation.send`, `message.send`, `message.status`, `message.cancel`, `audience.preview`, `audience.search`, `audience.search_status`, `audience.search_cancel`, `audience.filter_values` and `audience.availability` — against a Reply account, performed through the Reply CLI, which owns the credential. Its README is the operator's page: what it needs, how it is installed today, the account a route names, every failure it reports, and what it cannot do. |
| [`ntfy/`](ntfy/README.md) | the delivery contract `notification.send`: Jason's pointer — the counts the runtime composes, and where to look — published to an ntfy topic. Its README says how it is installed from the release, what a topic on the public server means, the settings that name it, the token, a self-hosted server, and every outcome it reports. |
| [`journal-forwarder/`](journal-forwarder/README.md) | the subscription contract `subscription.handle`: each journal line of a kind you grant it, POSTed as JSON to one URL you name, added to a file in a directory you grant, or both, with the envelope answered unchanged. Its README says how it is installed from the release, the settings that grant it, what the receiver gets and that delivery is at least once, a receiver on another host, and every outcome it reports. |
| [`slack/`](slack/README.md) | the delivery contract `notification.send`: Jason's pointer — the counts the runtime composes, and where to look — posted to a Slack channel. Its README says how it is installed from the release, how to make the bot, the settings that name the channel, the token, and every outcome it reports. |
| [`telegram/`](telegram/README.md) | the delivery contract `notification.send`: Jason's pointer — the counts the runtime composes, and where to look — sent to a Telegram chat by a bot you make. Its README says how it is installed from the release, how to make the bot, the settings that name the chat, the token, and every outcome it reports. |
| [`discord/`](discord/README.md) | the delivery contract `notification.send`: Jason's pointer — the counts the runtime composes, and where to look — posted to a Discord channel by a webhook you make. Its README says how it is installed from the release, how to make the webhook, the settings that hold its id and token, every outcome it reports, and that it is proven against Discord itself for its one job, a notification sent and received, with the refusals tested against a stand-in shaped from Discord's documentation. |
| [`hubspot/`](hubspot/README.md) | the subscription contract `subscription.handle`: one note on the HubSpot contact for each message Jason sent, once a read of its status finds it sent, each reply and Jason's verdict on it, each bounce and each opt-out, never a reply's text; it changes no field a person set and deletes nothing, and creates a contact only for a message Jason sent, where you turn that on. Its README says how it is installed from the release, the token, the grants, what becomes of each line, every failure it reports, what a real HubSpot account has proven, and what HubSpot's documentation leaves open. |
| [`pushover/`](pushover/README.md) | the delivery contract `notification.send`: Jason's pointer — the counts the runtime composes, and where to look — sent to a Pushover user or group by an application you register. Its README says how it is installed from the release, how to register the application, the settings that name it, the token and the user key, every outcome it reports, and that it is proven against Pushover itself for its one job, a notification sent and received, with the refusals tested against a stand-in shaped from Pushover's documentation. |
| [`teams/`](teams/README.md) | the delivery contract `notification.send`: Jason's pointer — the counts the runtime composes, and where to look — posted to a Microsoft Teams channel or chat by a Workflows flow you make. Its README says how it is installed from the release, how to make the flow, the settings that name it, the URL that is its one secret, every outcome it reports, and that it is proven against Microsoft's documentation only. |
| [`resend-email/`](resend-email/README.md) | the delivery contract `notification.send`: Jason's pointer — the counts the runtime composes, and where to look — sent as an email through Resend. Its README says how it is installed from the release, what Resend needs of a sender, the settings that hold the key and the addresses, every outcome it reports, and that it is proven against Resend itself for its one job, a notification sent and received, with the refusals tested against a stand-in shaped from Resend's documentation. |
| [`pipedrive/`](pipedrive/README.md) | the subscription contract `subscription.handle`: one note on the Pipedrive person for each message Jason sent, once a read of its status finds it sent, each reply and Jason's verdict on it, each bounce and each opt-out, never a reply's text; it changes no field a person set and deletes nothing, and creates a person only for a message Jason sent, where you turn that on. Its README says how it is installed from the release, the token, the grants, which person a note goes to, what becomes of each line, every failure it reports, what a real Pipedrive account has proven, and what Pipedrive's documentation leaves open. |
| [`hunter/`](hunter/README.md) | the six audience operations — `audience.preview`, `audience.search`, `audience.search_status`, `audience.search_cancel`, `audience.filter_values`, `audience.availability` — over Hunter's API: the people Hunter knows at the company domains you give, landed as a campaign's audience, counted for free first. A search ends inside its call, so there is none to read or stop, and Hunter lists no filter values. Its README says what a search costs, the definition, the key, the grant, the route that sends searches to it, every failure it reports. |
| [`attio/`](attio/README.md) | the subscription contract `subscription.handle`: one note on the Attio person for each message Jason sent, once a read of its status finds it sent, each reply and Jason's verdict on it, each bounce and each opt-out, never a reply's text; it changes and deletes nothing in Attio, and creates a person, or adds one to a list you name, only for a message Jason sent, where you turn that on. Its README says the token and its scopes, the grants, what becomes of each line, every failure it reports. |
| [`notion/`](notion/README.md) | the subscription contract `subscription.handle`: one Notion database of positive replies and booked conversations, one page per person, made by a positive verdict, with each verdict and an opt-out as a comment on it, never a reply's text; it edits and deletes nothing, so a page never changes after it is made but for its comments. Its README says what the database needs, the connection, its capabilities and token, the grants, what becomes of each line, every failure it reports, and where a second page or comment is possible. |
| [`people-data-labs/`](people-data-labs/README.md) | five of the six audience operations — `audience.search`, `audience.search_status`, `audience.search_cancel`, `audience.filter_values`, `audience.availability` — over People Data Labs' Person Search API: people found by job title, seniority, company, industry, company size and place, landed as a campaign's audience, one credit a person. There is no `audience.preview`, since People Data Labs charges for a count, and a search ends inside its call, so there is none to read or stop. Its README says what each plan gives back, what a search costs, the definition, the key, the grant, the route that sends searches to it, every failure it reports and what leaves the machine. |
| [`matrix/`](matrix/README.md) | the delivery contract `notification.send`: Jason's pointer — the counts the runtime composes, and where to look — posted to an unencrypted Matrix room. Its README says which homeservers take the message and which do not, how to check that a room is unencrypted, how to get the access token, the settings that name the room and the homeserver, the grant, and every outcome it reports. |
| [`salesforce/`](salesforce/README.md) | the subscription contract `subscription.handle`: one completed task on the Salesforce contact, or else the open lead, for each message Jason sent, once a read of its status finds it sent, each reply and Jason's verdict on it, each bounce and each opt-out, never a reply's text; it changes no field a person set and deletes nothing, and creates a lead only for a message Jason sent, where you turn that on. The sign-in stays in the Salesforce CLI. Its README says which `sf` it needs and how it is installed on Windows, what granting `sf` allows, the settings, the grants, what becomes of each line, and every failure it reports. |
| [`apollo/`](apollo/README.md) | five of the six audience operations — `audience.preview`, `audience.search`, `audience.search_status`, `audience.search_cancel`, `audience.availability` — over Apollo's API: people found by job title, seniority, place, company, industry and company size, counted for free first, and landed as a campaign's audience with their work email addresses, one credit a person. There is no `audience.filter_values`, since Apollo lists none, and a search ends inside its call, so there is none to read or stop. Its README says what a search costs, the definition, the account and the key it needs, the grant, the route that sends searches to it, and every failure it reports. |
| [`gmail/`](gmail/README.md) | `message.send`, `conversation.list`, `conversation.get`, `conversation.reply` and `sender.list`, and the events contract `events.read`, over a person's own Gmail mailbox, by SMTP and IMAP through `curl`: one letter at a time, a follow-up in the thread of the letter it follows, and the answers to those letters noticed, listed, read and answered, with no letter outside these conversations read. Its README says which mailbox and which `curl` it needs, what granting `curl` and an app password mean, the settings, the grant, the routes, what it does not notice, and every failure it reports. |

Each is published with every release, Reply's from 0.11.0, the journal forwarder's from 0.30.0, and ntfy's,
Slack's and Telegram's from 0.32.0, and Discord's, HubSpot's, Pushover's, Microsoft Teams', Resend email's and Pipedrive's from 0.52.5, and Hunter's, Attio's, Notion's, People Data Labs', Matrix's, Salesforce's, Apollo's and Gmail's from 0.54.0, as `jason-plugin-<id>.zip`, and
`jason plugin install <id>` places it.

[`reply.digests`](reply.digests) lists the digest of each version the Reply package has had from 0.9.0 on, and of the
earlier versions a release published — the digest `jason plugin list` reports for an installed copy, whole in its JSON
answer; `--human` shows the first twelve hexadecimal characters after `sha256:` — so a person can check an installed
package against its version's line, and a copy whose digest is not its version's line is not that version.
[`journal-forwarder.digests`](journal-forwarder.digests) does the same for the journal forwarder's package, from 1.0.0,
the package 0.29.0 shipped in its tree; [`ntfy.digests`](ntfy.digests) for ntfy's, from the 1.0.0 that 0.2.0 shipped in
its tree; and [`slack.digests`](slack.digests), [`telegram.digests`](telegram.digests), [`discord.digests`](discord.digests),
[`hubspot.digests`](hubspot.digests), [`pushover.digests`](pushover.digests), [`teams.digests`](teams.digests), [`resend-email.digests`](resend-email.digests),
[`pipedrive.digests`](pipedrive.digests), [`hunter.digests`](hunter.digests), [`attio.digests`](attio.digests), [`notion.digests`](notion.digests), [`people-data-labs.digests`](people-data-labs.digests), [`matrix.digests`](matrix.digests), [`salesforce.digests`](salesforce.digests), [`apollo.digests`](apollo.digests) and [`gmail.digests`](gmail.digests) for Slack's, Telegram's, Discord's, HubSpot's, Pushover's, Microsoft Teams', Resend email's, Pipedrive's, Hunter's, Attio's, Notion's, People Data Labs', Matrix's, Salesforce's, Apollo's and Gmail's.

**Writing one?** [docs/plugins.md](../docs/plugins.md) is the author's guide — package layout, every
manifest rule and its problem code, the Host SDK with every limit, capabilities and grants, the
invocation protocol, and how to test a package locally.

**What to implement** is §7 of that guide, "Implementing a canonical operation": the operations
themselves are published under [docs/contracts/](../docs/contracts/README.md), one document each,
and every one of them ends with the `conformance` list a conforming plugin has to demonstrate. The
four rules that hold whatever the operation — the recovery read on a repeated attempt, where a
failure's identifiers go, answering in the operation's own vocabulary, and working by a pin — are
under "What the runtime holds you to" in that same section.

[`ntfy/`](ntfy/README.md) is the smallest complete package to copy the shape of for a notification plugin,
[`journal-forwarder/`](journal-forwarder/README.md) for a subscriber, and
[`reply/`](reply/README.md) the one that implements every published operation. The stand-in package the
runtime's own tests drive is not published.
