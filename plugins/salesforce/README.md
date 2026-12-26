# The Salesforce plugin

What Jason did and what came back, logged on the Salesforce contact or lead it concerns: for each message Jason sent, once
a read of its status finds it sent, each reply, Jason's verdict on a reply, each bounce and each opt-out, one completed
task on the person's record in [Salesforce](https://www.salesforce.com). Facts and classification only, never a reply's
text.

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

**The task.** Its subject begins `Jason: `, its due date is the fact's own day in UTC, its status is `Completed` unless
you [set another](#settings), and its owner is the user the plugin [signs in as](#which-way-to-sign-in). The last line of
its description is a marker such as `jason:line:jrn_01K…`, which the plugin finds the task by when the same line comes
again. Leave the subject's beginning and the marker as they are: a task without either is not recognised, and a line
handed again would log a second one.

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
- **A way to sign in**: one of the two below.

## Which way to sign in

| | The Salesforce CLI, `sf` | A consumer key and secret |
|---|---|---|
| Who acts in Salesforce | **The CLI acts as you**, or whoever signed in to it: the tasks are yours, and the plugin sees what you see. | **One fixed user an admin picks**, the app's Run As user: every task is that user's, whoever's campaign it is. |
| What this computer keeps | The sign-in, in the CLI. Jason's settings hold no secret. | The app's secret, in Jason's settings, as plain text, until an admin replaces it. |
| What an admin does once | Lets the CLI into the org: a browser sign-in needs the permission *Approve Uninstalled Connected Apps*, which admins have by default. | Makes an External Client App and picks the user. |

Pick the CLI unless the tasks should all be one service user's. **Either way needs an admin once**, unless you are one,
and an edition with API access: Enterprise, Unlimited, Performance and Developer have it, Professional as an add-on
([Salesforce's
page](https://developer.salesforce.com/docs/atlas.en-us.api_rest.meta/api_rest/intro_rest_compatible_editions.htm)). The
plugin takes the consumer key's way as soon as `client_id` or `client_secret` is set, and then never starts `sf`: with one
of the two missing it says so and does not try `sf` in its place.

### The Salesforce CLI

- **`sf` 2.136.8 or later**, where the runtime can see it
  ([Salesforce's page](https://developer.salesforce.com/tools/salesforcecli)). That release, of 27 May 2026, is the first
  with the command the plugin asks for the token with. `sf --version` says yours. On macOS and Linux any of Salesforce's
  installations will do. **On Windows install it with npm**, `npm install --global @salesforce/cli`, which needs Node.js:
  Jason does not start the `sf` that Salesforce's Windows installer places, because that one is a script only a shell can
  run, and `jason plugin list` then shows the plugin as unavailable (`executable_not_runnable`).

**What granting `sf` allows.** The plugin keeps no token. For each line that needs Salesforce it runs `sf org auth
show-access-token --json`, and the CLI answers with an access token of the user you signed in. The token lives in that one
run and goes to your org alone: into no log, no journal line, no error and nothing a role is handed. The token does
whatever that user may do in the org, not only what this plugin does with it; and a grant of `sf` is a grant of every
command of that program, on every org it is signed in to on this computer. Sign in a user with no more rights than the
plugin needs. Salesforce says of these commands: "We also recommend prohibiting these `sf org auth show-*` commands from
any AI coding agent's permissions" ([its announcement](https://github.com/forcedotcom/cli/issues/3560)). This plugin is
fixed code and no agent, but an agent on this computer that may run `sf` can ask for the same token: deny it those
commands in its own permission settings.

### A consumer key and secret

An admin makes an *External Client App* in the org's Setup, with OAuth on, the scope that manages user data via APIs
(`api`), and the *client credentials flow* on, picks in the app's policies the user it runs as (*Run As*), and hands over
the app's consumer key and consumer secret ([Salesforce's
page](https://help.salesforce.com/s/articleView?id=xcloud.remoteaccess_oauth_client_credentials_flow.htm&type=5)). Pick a
user with no more rights than the plugin needs. For each line that needs Salesforce the plugin asks the org itself for a
token, at `/services/oauth2/token` of the address you give, which must be the org's own: Salesforce does not serve this
flow on `login.salesforce.com`. Whoever has the key and the secret acts as that user, so treat the secret as a password.
It goes to your org alone, and neither it nor the token goes into a log, a journal line, an error or anything a role is
handed.

## Installing it

**1. Sign in with the CLI**, as the user the tasks are to be logged by, under the account of this computer the runtime runs
as. With a consumer key there is nothing to do here.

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

With a consumer key, give that and the secret too. The secret is asked for without being shown, and is never an argument:

```sh
echo <consumer key> | jason plugin set-config salesforce client_id --actor human:<Your name>
jason plugin set-config salesforce client_secret --actor human:<Your name>
```

To keep the secret out of `settings.json`, set `JASON_Plugins__Config__salesforce__client_secret` in the runtime's
environment instead, and restart the runtime.

**4. Grant it what it asks for**: the program, your org's host (the address without `https://`), the read of a person, and
the kinds:

```sh
jason plugin grant salesforce --exec sf --actor human:<Your name>
jason plugin grant salesforce --http acme.my.salesforce.com --actor human:<Your name>
jason plugin grant salesforce --api read --actor human:<Your name>
jason plugin grant salesforce --subscription '*' --actor human:<Your name>
```

With a consumer key, leave the first line out: the plugin starts no program.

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
| `client_id`, `client_secret` | The consumer key and secret, to [sign in without the CLI](#a-consumer-key-and-secret). Both or neither. `target_org` then says nothing. |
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

- The plugin looks the address up twice before it creates, and both looks are queries of Salesforce's database, not its
  search.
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
| `salesforce_credentials_incomplete` | permanent | Only some of `instance_url`, `client_id` and `client_secret` are set; the message names the missing ones. |
| `salesforce_credentials_refused` | permanent | The org gave no token for the consumer key; the message carries Salesforce's word, such as `invalid_client`. Check the key, the secret and the address, and in the app that the client credentials flow is on and has a Run As user. A new app may take some minutes to work. |
| `salesforce_unauthorized` | permanent | Salesforce refused the token (401): the CLI's sign-in has ended, so sign in again; or the app's user or access changed. |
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

**What it costs.** A line takes three requests of the org's daily limit, five where it creates a lead, and one start of `sf`
or one request for a token. `sf` starts anew for each line, which takes seconds, so a rewind over many lines is slow.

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
3. **The keychain on Linux.** `sf` keeps its key in the desktop's keychain where `secret-tool` is installed, and a program
   a plugin starts is given a short list of variables, `DBUS_SESSION_BUS_ADDRESS` not among them. Step: on a Linux desktop
   with `secret-tool`, let one line run, and see whether it ends in a task or `salesforce_cli_failed`.
4. **The status.** Step: see that the task shows as completed. In an org that renamed the status it may show as open: set
   `task_status`.
5. **How soon a query shows a new record.** Taken to be at once, since it is no search. Step: rewind a kind right after
   its first task, and see `already_written`.
6. **Older tasks.** Step: rewind to a fact of more than a year ago whose task exists, and see `already_written`.
7. **A converted lead.** Whether the lead's tasks move to the contact, so a line handed again finds them there. Step:
   convert a lead that has one, rewind its kind, and see `already_written`.
8. **The consumer key's way.** Salesforce's help page of the flow was not read by a program; the request and its answer
   are built from [Salesforce's public repository](https://github.com/forcedotcom/sf-skills). Step: with an app as above,
   let one line run and see the task, owned by the Run As user; then change one character of the secret and see
   `salesforce_credentials_refused`.
9. **How many tokens an org gives.** Each line asks for one. Step: rewind over some hundred lines, and see whether any
   ends `salesforce_credentials_refused` or `salesforce_rate_limited`.