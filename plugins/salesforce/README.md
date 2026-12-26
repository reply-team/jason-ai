# The Salesforce plugin

What Jason did and what came back, logged on the Salesforce contact or lead it concerns: for each message Jason sent, once
a read of its status finds it sent, each reply, Jason's verdict on a reply, each bounce and each opt-out, one completed
task on the person's record in [Salesforce](https://www.salesforce.com). Facts and classification only, never a reply's text.

**Proven against Salesforce's documentation only, not yet against the real service.** Its tests run against a stand-in that
answers in the shapes Salesforce's API reference and the Salesforce CLI's public source give; what those leave open is
listed under [Not yet proven](#not-yet-proven-against-a-real-org).

## What it does

One thing: the subscription contract
[`subscription.handle`](../../docs/contracts/subscriptions/subscription.handle.md), for six journal kinds. For each line of
a kind you grant it, it finds the person in Salesforce by email address, looks whether it already logged this fact there,
and if not logs one task:

| Journal kind | The task says |
|---|---|
| `message_sent_observed` | Jason sent a message by email (or LinkedIn) in the campaign, and through which plugin. |
| `provider_send_observed` | A message went in the provider's campaign behind the Jason campaign, read from the account. |
| `message_bounce_observed` | A message Jason sent bounced: hard or soft, with the provider's own word for it; where the bounce stops the address, that Jason stopped writing to it. |
| `inbound_reply_observed` | The person wrote back, on which channel, in which campaign; that the provider marks it as asking for a meeting, where it does. |
| `reply_classified` | The verdict on a reply: the category, how sure, what to do, and whether a person or Jason recorded it. |
| `suppression_added` | The address was put on Jason's do-not-contact list. Email only. |

**The task.** Its subject begins `Jason: `, its due date is the fact's own day in UTC, its status is `Completed` unless you
[set another](#settings), and its owner is the user signed in to `sf`. The last line of its description is a marker such as
`jason:line:jrn_01K…`, which the plugin finds the task by when the same line comes again. Leave the subject's beginning and
the marker as they are: a task without either is not recognised, and a line handed again would log a second one.

**Which person.** The contact that holds the address; where there is none, the lead that does and is not converted. Where
several do, the first by record id, every time while the records holding the address do not change. A person the signed-in
user cannot see is, for the plugin, a person Salesforce does not hold.

**When a sent message is logged.** `message_sent_observed` is written when a read of the send's status
([`message.status`](../../docs/contracts/operations/message.status.md)) finds it sent, not at the moment of sending. Jason
makes that read by itself for a send scheduled for a set time; any other waits for a role or a person to ask.

**What it never does.** It never reads or writes a reply's text: the one Runtime API operation it calls is `contact.get`,
for the person's email address and, where it creates a lead, their name, company and title. It changes no field a person
set and deletes nothing in Salesforce: it reads by queries and adds tasks. The fields Salesforce computes, such as a
record's last activity, move as they do for any task, and your org's own automations run on a new task or lead as they do on
one made by hand. It writes nothing into Jason.

**What leaves the machine** is requests to your org's own address, and nothing else. Each query travels in the body of a
request, so the person's address is in no URL. The plugin host logs a request's path and a program's arguments; neither
carries an address, a name or the token, and no failure or envelope does either.

## What you need

- **A Salesforce org whose edition allows the API**, and a user who may read contacts and leads and create tasks, and leads
  where you turn that on.
- **The Salesforce CLI, `sf`, 2.136.8 or later**, where the runtime can see it
  ([Salesforce's page](https://developer.salesforce.com/tools/salesforcecli)). That release, of 27 May 2026, is the first
  with the command the plugin asks for the token with. `sf --version` says yours. On macOS and Linux any of Salesforce's
  installations will do. **On Windows install it with npm**, `npm install --global @salesforce/cli`, which needs Node.js:
  Jason does not start the `sf` that Salesforce's Windows installer places, because that one is a script only a shell can
  run, and `jason plugin list` then shows the plugin as unavailable (`executable_not_runnable`).

**What granting `sf` allows.** The plugin keeps no token and has no setting for one. For each line that needs Salesforce it
runs `sf org auth show-access-token --json`, and the CLI answers with an access token of the user you signed in. It lives
in that one run and goes to your org alone: into no log, no journal line, no error and nothing a role is handed. The token
does whatever that user may do in the org, not only what this plugin does with it; and a grant of `sf` is a grant of every
command of that program, on every org it is signed in to on this computer. Sign in a user with no more rights than the
plugin needs. Salesforce says of these commands: "We also recommend prohibiting these `sf org auth show-*` commands from
any AI coding agent's permissions" ([its announcement](https://github.com/forcedotcom/cli/issues/3560)). This plugin is fixed
code and no agent, but an agent on this computer that may run `sf` can ask for the same token: deny it those commands
in its own permission settings.

## Installing it

**1. Sign in**, as the user the tasks are to be logged by, under the account of this computer the runtime runs as:

```sh
sf org login web --set-default --alias my-org
sf org display
```

`sf org display` shows your org's address as *Instance Url*, such as `https://acme.my.salesforce.com`. It is not the address
your browser shows, which ends in `lightning.force.com`.

**2. Install the package**:

```sh
jason plugin install salesforce
```

**3. Give it your org's address**, with your name:

```sh
echo https://acme.my.salesforce.com | jason plugin set-config salesforce instance_url --actor human:<Your name>
```

**4. Grant it what it asks for**: the program, your org's host (the address without `https://`), the read of a person, and
the kinds:

```sh
jason plugin grant salesforce --exec sf --actor human:<Your name>
jason plugin grant salesforce --http acme.my.salesforce.com --actor human:<Your name>
jason plugin grant salesforce --api read --actor human:<Your name>
jason plugin grant salesforce --subscription '*' --actor human:<Your name>
```

`--subscription '*'` admits the six kinds; name one kind at a time instead to take fewer. The host has to be yours by name:
the one the manifest names, `mydomainname.my.salesforce.com`, is the placeholder of Salesforce's reference, and `'*'` would
grant that one alone.

From then on each new line of a granted kind becomes a task. Older facts come only when you ask for them, by
`jason subscription rewind`.

## Settings

| Key | What it says |
|---|---|
| `instance_url` | Required. Your org's own address. |
| `target_org` | The alias `sf` knows the org by, where it is not the CLI's default org. An alias, never a username: a username has the form of an email address, and the plugin host logs the command line. `sf alias set my-org=<username>` makes one. It must be the org of `instance_url`. |
| `create_leads` | `true` creates a missing lead ([below](#creating-leads)). Off when unset. |
| `task_status` | The status each task is saved with, one your org counts as closed. `Completed` when unset; an org that renamed that status needs its own word here. |

Set each with `jason plugin set-config salesforce <key> --actor human:<Your name>`, which reads the value from standard
input, or write it by hand in `~/.jason/config/settings.json` and run `jason plugin reload`. The block below shows only the
keys to **add** inside the `Plugins` object the file already has; never paste it in place of the file.

```json
{ "Plugins": { "Config": { "salesforce": { "target_org": "my-org", "create_leads": "true" } } } }
```

## Creating leads

By default a fact about a person Salesforce does not hold is skipped. With `create_leads` set to `true`, a message Jason
sent, by any channel, creates a lead at the person's email address, with the first and last name, company and title Jason
holds. Salesforce requires a last name and a company: where Jason holds no last name, the first name or else the address
stands for it, and `[not provided]` for a missing company. No other kind creates one.

- The plugin looks the address up twice before it creates, and both looks are queries of Salesforce's database, not its search.
- Your org's validation, assignment and duplicate rules apply. A lead they refuse ends `salesforce_refused` with
  Salesforce's code, such as `DUPLICATES_DETECTED`.
- A create whose answer did not come, or was not clear, is not tried again, since that could make a second lead. It ends
  `salesforce_create_unconfirmed`: look for the lead, then rewind the kind to that line.
- A lead made this way carries no note of an earlier opt-out, because that line was skipped while Salesforce held nobody.

## What becomes of each line

`jason subscription runs --kind <kind>` shows each line's run and what the plugin answered, under the key `salesforce`:

- `{"outcome": "written", "person": "<id>", "object": "contact", "task": "<id>"}`: the task was logged; `object` is
  `contact` or `lead`.
- `{"outcome": "already_written", …}`: the record already has this fact's task.
- `{"outcome": "skipped", "reason": "…"}`, which is no failure: `no_contact_on_line`, `contact_not_in_jason`, `no_email`
  (Jason holds no email address for the person), `person_not_in_salesforce`, `channel_not_email` (an opt-out of another
  channel).

## Failures

| Code | Class | Means, and what to do |
|---|---|---|
| `salesforce_instance_url_missing` | permanent | No `instance_url` is set. |
| `salesforce_instance_url_invalid` | permanent | `instance_url` is not `https://` and a host alone, or is the browser's `lightning.force.com` address. |
| `salesforce_target_org_invalid` | permanent | `target_org` is a username, or begins with a dash. Give the org an alias. |
| `salesforce_cli_too_old` | permanent | `sf` is older than 2.136.8. Update it. Where Jason finds this when it loads its plugins, no line runs: `jason plugin list` shows the plugin as unavailable (`executable_incompatible`). |
| `salesforce_not_signed_in` | permanent | `sf` has no default org, or does not know the alias. Sign in, or correct `target_org`. |
| `salesforce_cli_no_token` | permanent | `sf` answered without a token. Sign in again. |
| `salesforce_cli_failed` | permanent | `sf` failed in another way. Run `sf org display` to see its own words, which the plugin never repeats. |
| `salesforce_cli_timed_out` | transient | `sf` did not end within 30 seconds. |
| `salesforce_unauthorized` | permanent | Salesforce refused the token (401): the sign-in has ended. Sign in again. |
| `salesforce_forbidden` | permanent | The user is not allowed the request, or the org's edition has no API (403). |
| `salesforce_refused` | permanent | Any other refusal, with Salesforce's own error code: a field hidden from the user, a validation or duplicate rule. |
| `salesforce_rate_limited` | transient | The org's limit of API requests is reached. |
| `salesforce_unavailable` | transient | Salesforce did not answer, failed (5xx), or the record was locked. |
| `salesforce_answer_unreadable` | transient | An answer that is not the one Salesforce's reference describes. Nothing is taken as found. |
| `salesforce_check_incomplete` | permanent | The record has 1,000 tasks of this plugin's or more, more than the check reads, so nothing was logged. |
| `salesforce_create_unconfirmed` | permanent | The lead may have been made ([above](#creating-leads)). |
| `runtime_answer_lost`, `runtime_timeout` | transient | Jason's own answer to the read of the person was lost or late. |

A run that ends `capability_not_granted`, `executable_not_allowed` or `http_host_not_allowed` misses a grant of step 4: the
last one means the granted host is not the host of `instance_url`.

A transient failure is tried again later, by default three times; then, like every other failure, the line ends with a
`subscription_failed` line and the kind moves on. Nothing notifies you of that: look with
`jason journal list --kind subscription_failed`. When the cause is mended, bring the lines back:

```sh
jason subscription rewind --kind <kind> --line <jrn_id of the first failed line> --actor human:<Your name>
```

**What it costs.** A line takes one start of `sf` and three requests of the org's daily limit; five where it creates a
lead. `sf` starts anew for each line, which takes seconds, so a rewind over many lines is slow.

## A line that comes again

A line can be handed to the plugin more than once: on a retry, after a restart, after a rewind. The plugin reads its own
tasks on the record before it writes, archived ones too, and logs nothing where one carries the fact's marker. A message
Jason sent and the same message read from the account's events share one marker where both carry the provider's message id,
so they make one task. A second task remains possible where:

- a send's status read gave no message id, so its two kinds have different markers;
- the two kinds of one send are handled in the same second;
- somebody deleted the task, or changed its subject's beginning or its marker;
- the person's record changed in between: a contact made by hand beside the lead, say, or a lead converted
  ([not yet proven](#not-yet-proven-against-a-real-org), item 7).

## Not yet proven against a real org

Each is what the pages do not settle, with the one step that does. A free
[Developer Edition](https://developer.salesforce.com/signup) org is enough.

1. **The token.** Step: let one reply be classified about a contact of the org, and see the task.
2. **The version check at a cold start.** Jason gives `sf --version` 5 seconds at a plugin reload
   (`Plugins:Invoker:VersionCheckTimeoutMs`). Step: restart the computer, run `jason plugin reload`, and see whether the
   plugin is available; raise the setting where it is not.
3. **The keychain on Linux.** `sf` keeps its key in the desktop's keychain where `secret-tool` is installed, and a program a
   plugin starts is given a short list of variables, `DBUS_SESSION_BUS_ADDRESS` not among them. Step: on a Linux desktop
   with `secret-tool`, let one line run, and see whether it ends in a task or `salesforce_cli_failed`.
4. **The status.** Step: see that the task shows as completed. In an org that renamed the status it may show as open: set
   `task_status`.
5. **How soon a query shows a new record.** Taken to be at once, since it is no search. Step: rewind a kind right after its
   first task, and see `already_written`.
6. **Older tasks.** Step: rewind to a fact of more than a year ago whose task exists, and see `already_written`.
7. **A converted lead.** Whether the lead's tasks move to the contact, so a line handed again finds them there. Step:
   convert a lead that has one, rewind its kind, and see `already_written`.
