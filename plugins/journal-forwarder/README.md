# The journal-forwarder plugin

A reference subscriber. Jason writes everything it does to its journal; this plugin pushes each journal line of the
kinds you grant it to one URL of yours, to a file in a directory you grant, or to both, as JSON, after Jason wrote it. It
is the smallest complete package of
`kind: subscriber` — copy its shape to write your own (see [docs/plugins.md](../../docs/plugins.md), section 17).

## What it does

One thing: the subscription contract
[`subscription.handle`](../../docs/contracts/subscriptions/subscription.handle.md). For each line of a granted kind the
runtime hands it, the plugin sends

```json
{ "line": { "id": "jrn_…", "kind": "workitem_failed", "…": "the line as the journal lists it" },
  "envelope": {},
  "attempt": 1 }
```

to the one URL you name, adds it as one line to the file you name, or both, and answers the envelope it was handed
unchanged, so a forwarder placed anywhere in a chain passes the envelope through. It declares every kind the catalog lets a plugin subscribe to; what it is actually handed is what
you grant (below).

The forwarder takes no `host.call`: it reads nothing of Jason and changes nothing in it, it only pushes what it is
handed. Its manifest asks for `http`, `files` and three environment variables, and for no Runtime API family.

## What the receiver gets

A `POST` with `Content-Type: application/json` and the line's public id in `Jason-Line-Id`, and with
`Authorization: Bearer …` when you set a token. The body is the object above: `line` is the journal line exactly as the
runtime handed it, `envelope` is what the handlers before this one returned (the empty object for the first), and
`attempt` counts how many times this plugin has been handed this line.

**Delivery is at least once.** A line is handed out again after the runtime restarts in the middle of a chain, and a
POST that timed out may have arrived. The receiver drops a line id it has already seen, and `Jason-Line-Id` is the key to
do it by. Any 2xx answer is delivery; its body is not read.

**What leaves the machine.** A line carries what the journal says: campaign and contact names, fields and contexts as they
changed, addresses put on the do-not-contact register, the reasons people typed. A receiver is therefore a place you
trust with that. The grant is the only filter, and `["*"]` sends every kind the package declares, which is every kind a
plugin may subscribe to.

## What you need

- **A place for the lines**: a receiver, which is anything that takes a `POST` of JSON at a URL, a file in a directory you
  grant ([below](#a-file-instead-of-a-receiver-or-beside-one)), or both.
- **Jason 0.52.5 or newer** for this version of the package, whose manifest declares kinds an earlier runtime does not
  write, and its settings (`config`), both of which an earlier runtime refuses. A release publishes the package its own
  runtime reads; 0.52.5 publishes 1.12.2, 0.51.0 to 0.52.4
  published 1.9.0, 0.50.0 published 1.8.0, 0.48.5 and the 0.49 releases published 1.7.0, 0.47.0 to 0.48.4 published 1.6.0, 0.46.0 published 1.5.0, 0.43.0
  to 0.45.0 published 1.4.0, 0.36.0 to 0.42.0 published 1.3.0, 0.32.0 to 0.35.0 published 1.2.0, 0.31.0 published 1.1.0
  and 0.30.0 published 1.0.1. Subscriptions arrived in 0.29.0, which published none.

## Installing it

**1. Install the package.** Every release of Jason from 0.30.0 on publishes it as
`jason-plugin-journal-forwarder.zip`, listed in that release's `checksums.txt`, and the Jason you run installs the one
its own release published:

```sh
jason plugin install journal-forwarder
```

It checks the package against its line in `checksums.txt` and, unpacked, against the content digest the release's
manifest gives, and places it as `~/.jason/plugins/journal-forwarder` only once both hold. A different package already
there is kept unless `--replace` says otherwise. When the runtime answers, the verb asks it to reload; the reload of
step 4 is then the one that picks up the grant.

**2. Grant it.** The commands come first, because each changes only its own list of the settings file and so cannot damage
the rest of it, and each reloads the plugins in the same act. One grant to a command:

```sh
jason plugin grant journal-forwarder --http localhost:8787 --actor human:<Your name>
jason plugin grant journal-forwarder --env JOURNAL_FORWARDER_URL --actor human:<Your name>
jason plugin grant journal-forwarder --env JOURNAL_FORWARDER_TOKEN --actor human:<Your name>
jason plugin grant journal-forwarder --subscription workitem_failed --actor human:<Your name>
jason plugin grant journal-forwarder --subscription approval_requested --actor human:<Your name>
```

**Or write the same entries by hand**, in `~/.jason/config/settings.json`. Every block of this page shows only the keys to
**add**: put them inside the `Plugins` object the file already has, beside what is there, and make it only where the file
has none. Never paste a block in place of the file, which may hold `Routes`, `Roles` and grants for other plugins, and
never as a second `Plugins` key beside the first.

```json
{
  "Plugins": {
    "Grants": {
      "journal-forwarder": {
        "Http": ["localhost:8787"],
        "Env": ["JOURNAL_FORWARDER_URL", "JOURNAL_FORWARDER_TOKEN"],
        "Subscriptions": ["workitem_failed", "approval_requested"]
      }
    }
  }
}
```

`Subscriptions` is the list of journal kinds you admit it to; `["*"]` admits every kind it declares. A plugin is handed
nothing it was not granted, and declaring a kind is not permission to receive it. If other subscribers share a kind, the
order they run in is `Subscriptions:Order:<kind>` (section 16 of the plugin guide).

**3. Name the URL**, as an environment variable of the runtime — not of your shell. A runtime started at logon — by a
logon task, a LaunchAgent or a `systemd --user` unit — has the account's logon environment, not your shell's profile, so
set it as a user environment variable there:

| Variable | What it is |
|---|---|
| `JOURNAL_FORWARDER_URL` | the one URL every line is POSTed to: `http://localhost:8787/jason`, or an `https://` URL of your receiver |
| `JOURNAL_FORWARDER_TOKEN` | optional: a bearer token for a receiver that requires one. It is read with `host.env`, sent only as the `Authorization` header, and never logged or returned |

The settings file can say both instead, and what it says comes first: see
[The configuration](#the-configuration). Neither belongs in `plugin.yaml`.

A token kept in its own setting is masked wherever it appears; a secret written inside a URL's path is masked only as part
of the whole URL, which the diagnostics do not print. Keep a secret in the token setting, never in the URL's path: the host
masks a token it knows, and a path is printed as a path in the http records.

**4. Reload:**

```sh
jason plugin reload
jason plugin list --human
```

`journal-forwarder` is listed `valid`, of kind `subscriber`, and the lines of the granted kinds written from then on are
pushed. Lines written before the reload are not: a kind starts at the end of the journal.

## A receiver elsewhere than the loopback

The manifest names `localhost:8787` and says `any_granted_host: true`: the host is yours to grant, and no file of the
package changes. Two entries of `~/.jason/config/settings.json` say it, beside what step 2 wrote there.

### The grant

`Plugins:Grants:journal-forwarder:Http` names the receiver's host, with `:port` when it is not 443. The command comes
first, and the entry follows it, to add to the file as step 2 says:

```sh
jason plugin grant journal-forwarder --http receiver.example.com --actor human:<Your name>
```

```json
{
  "Plugins": {
    "Grants": {
      "journal-forwarder": {
        "Http": ["receiver.example.com"],
        "Subscriptions": ["workitem_failed", "approval_requested"]
      }
    }
  }
}
```

`["*"]` does not say it: a star means the hosts the manifest declares, so `localhost:8787` alone. A package that says
`any_granted_host` asks for more than one that does not, and `jason plugin list --human` shows the word beside the
capabilities. The plugin does not check the URL's host itself: the plugin host does, against the grant. A URL whose host
the grant does not name ends the invocation as `http_host_not_allowed`, and nothing is sent.

### The configuration

`Plugins:Config:journal-forwarder` holds the URL and, where the receiver wants one, the token. The command line writes the
same keys and reloads the plugins in the same act; it asks for the value without showing it, or reads it from standard
input, and never takes it as an argument, so a token stays out of your shell's history:

```sh
jason plugin set-config journal-forwarder url --actor human:<Your name>
jason plugin set-config journal-forwarder token --actor human:<Your name>
```

Or add the entry to the file by hand, as step 2 says:

```json
{
  "Plugins": {
    "Config": {
      "journal-forwarder": { "url": "https://receiver.example.com/jason", "token": "a-token-of-yours" }
    }
  }
}
```

The plugin reads `url` and `token` first, and `JOURNAL_FORWARDER_URL` and `JOURNAL_FORWARDER_TOKEN` where these say
nothing, so with both keys set the `Env` grant is not needed. It stays while either key is read from the environment;
without it, a key the settings do not hold is probed once per invocation, and the probe is one debug line. A value here
is handed to the plugin on stdin at each
invocation; it is no part of the package, of the journal, of the logs, of `jason plugin list` or of a `jason doctor`
bundle. A receiver other than on the loopback interface is reached over `https`; an `http` one fails with
`http_scheme_not_allowed`.

Run `jason plugin reload` after changing either entry: a load freezes both, as it freezes every grant.

`file` ([below](#a-file-instead-of-a-receiver-or-beside-one)) is set the same way, with `set-config journal-forwarder
file`. `jason plugin list --human` names the keys that are set; none is required alone, since a receiver or a file will do.

The package stays the one the release published, with the digest `jason plugin list` shows, so `jason update` moves it to
the next version and both entries stand, since neither is in the package.

## A file instead of a receiver, or beside one

The plugin adds each line to a file when you name one. What it adds is the body of the POST above, one JSON object per
line, in UTF-8 with no byte order mark, so anything that reads JSON Lines reads the file. The manifest names no place:
where it may write is yours to say, in two entries of `~/.jason/config/settings.json`, beside what step 2 wrote there.
The commands come first, and the entries follow them, to add to the file as step 2 says:

```sh
jason plugin grant journal-forwarder --files /srv/jason-lines --actor human:<Your name>
jason plugin set-config journal-forwarder file --actor human:<Your name>
```

```json
{
  "Plugins": {
    "Grants": {
      "journal-forwarder": {
        "Files": ["/srv/jason-lines"],
        "Subscriptions": ["workitem_failed", "approval_requested"]
      }
    },
    "Config": {
      "journal-forwarder": { "file": "/srv/jason-lines/journal.jsonl" }
    }
  }
}
```

`Files` lists directories, as absolute paths, and the file stands directly in one of them; give the plugin a directory
of its own, and never a folder another program runs from or reads its instructions from (a logon's startup folder,
LaunchAgents, autostart, `.ssh`, an agent host's instruction folder). The directory and the file are made at the first
line, and the file is only ever added to: nothing in Jason trims, renames or deletes it. `file` may instead be
`JOURNAL_FORWARDER_FILE` in the runtime's environment, listed under `Env` in the grant, and the key comes first, as
`url` does. With a file alone, the grant names no host and no URL is needed. Run `jason plugin reload` after changing
either entry. Section 9 of the [plugin guide](../../docs/plugins.md) lists the directories that may not be granted, and
section 6 the file names the plugin host refuses.

**What stays on the disk.** A line carries what the journal says, as it does for a receiver: campaign and contact names,
fields and contexts as they changed, addresses put on the do-not-contact register, the reasons people typed. The file is
therefore a place you trust with that, and so is everyone who can read it. The grant is the only filter, and `["*"]` writes
every kind the package declares.

**The file is at least once too.** One invocation has one outcome, so a POST that fails for now hands the line out again and
the file takes it again: a failed POST does not undo the appended line. A line's `line.id` is the key to drop a repeat by,
and `attempt` says which try wrote it.

**With both, the file goes first.** When the disk refuses the line the plugin still POSTs it, so the receiver has it, and
then ends as `file_write_failed`, and the runtime tries again. A repeat therefore reaches the receiver too, which drops it.
A permanent refusal of the POST is reported only once the disk accepts again.

**A refused rule is a misconfiguration.** A file outside the directories you granted, a name the plugin host refuses, no
directory granted at all, or a line longer than the host allows ends the invocation where it stands, in either order of
receivers: nothing further is sent, the failure is permanent, and only a change to the settings repairs it. A URL that is
not one (`forwarder_url_invalid`) is found first, so nothing has been added to the file by then.

A reader that takes no lock, as `tail -f` and a log shipper do, is not in the way, nor is one that closes between reads,
as PowerShell's `Get-Content -Wait` does; on Linux and macOS a .NET program that keeps the file open holds a shared lock
for as long as it does, and an append then waits up to ten seconds and fails `file_write_failed`.

A line the disk refused part of the way comes off again; what a killed process left cannot, so after a kill a reader drops a
line without a line feed, and one a later line has joined is not JSON.

## Start an n8n workflow

An [n8n](https://n8n.io) workflow that begins with a **Webhook** node is a receiver: each line starts one run.

**In n8n**, add a Webhook node to a workflow and set:

| Setting | Value |
|---|---|
| HTTP Method | `POST` |
| Path | `jason`, or any path of yours |
| Authentication | Header Auth, with a credential whose name is `Authorization` and whose value is `Bearer ` followed by a token you make up |
| Respond | Immediately |

Then publish the workflow and copy the node's **Production URL**. The test URL listens only for a short while after you
ask it to, so it is for trying one line, never for `url`.

**In Jason**, with the package installed ([above](#installing-it)), grant the host, the kinds you mean to send, and give
the two settings. Each `set-config` asks for its value: the Production URL for `url`, and for `token` the token alone,
without the word `Bearer`. Set the token before the address: a token you had for another receiver is replaced by
this one before anything goes to n8n, and the setting comes before the variable `JOURNAL_FORWARDER_TOKEN`.

```sh
jason plugin grant journal-forwarder --http localhost:5678 --actor human:<Your name>
jason plugin grant journal-forwarder --subscription workitem_failed --actor human:<Your name>
jason plugin grant journal-forwarder --subscription approval_requested --actor human:<Your name>
jason plugin set-config journal-forwarder token --actor human:<Your name>
jason plugin set-config journal-forwarder url --actor human:<Your name>
```

For an n8n on this computer, the URL is `http://localhost:5678/webhook/jason` where n8n listens on its usual port, and
the grant is that host and port as the URL spells them. For an n8n on a host of yours, the URL is
`https://n8n.example.com/webhook/jason` and the grant is `--http n8n.example.com`; an `http` address is refused for any
host but this computer.

**What the workflow receives.** The node's output holds the request: the object under `body`, the headers under
`headers`, with their names in lower case. So the kind is `{{ $json.body.line.kind }}` and the line's id is
`{{ $json.body.line.id }}`, also in the header `jason-line-id`. The `body` for a work item that failed:

```json
{"line":{"id":"jrn_2","ts":"2026-10-14T10:00:00.000Z","actor":{"type":"system","id":"runtime"},"kind":"workitem_failed","campaign_id":"cmp_1","work_item_id":"wi_2","attempt_id":"att_1","key":"att_1","old":null,"new":{"code":"provider_error","message":"It did not work.","retriable":false},"reason":null,"contact_id":"cnt_4","campaign_name":"Spring","contact_name":"Cleo Example","work_item_kind":"provider_op","work_item_role":null,"work_item_operation":"campaign.enroll","actor_role":null},"envelope":{},"attempt":1}
```

and for an approval that was asked for:

```json
{"line":{"id":"jrn_1","ts":"2026-10-15T16:00:00.000Z","actor":{"type":"system","id":"dispatcher"},"kind":"approval_requested","campaign_id":"cmp_1","work_item_id":"wi_1","attempt_id":null,"key":"approval","old":null,"new":{"id":"apr_1","operation":"campaign.enroll","subject_hash":"sha256:recorded-1"},"reason":null,"contact_id":"cnt_1","campaign_name":"Spring","contact_name":"Ada Example","work_item_kind":"provider_op","work_item_role":null,"work_item_operation":"campaign.enroll","actor_role":null},"envelope":{},"attempt":1}
```

**What this does not do.**

- **It does not drop a repeat.** A line handed again starts a second run. Where that matters, the workflow remembers
  `line.id` and stops at one it has seen.
- **It does not tell Jason how the workflow ended.** With Respond set to Immediately, a run that fails later was still
  delivered.
- **It does not choose who reads it.** Whoever can see the workflow's executions in that n8n can read every line, and
  without the Header Auth anyone who has the URL can start a run with lines of their own making.
- **It does not strip anything from a line.** Grant only the kinds you mean to send. Lines about a person carry their
  name (`contact_name`), and `reason` and `actor` carry what somebody typed and who. `suppression_added` and
  `suppression_removed` carry an address or a number. `campaign_updated`, `context_updated` and
  `workitem_context_updated` carry campaign and work item text as it changed. `workitem_failed` carries the error's
  message, `decision_answered` the answer chosen, and `reply_classified` a role's words about a reply. `["*"]` sends
  all of them.

## Add a row to a Google Sheet

One row for each line. There are two ways: through an n8n workflow, which tells Jason when the row was not added, and
with a script in the sheet itself, which does not. Both take the place of the one URL, so a forwarder sends to one of
them.

### With n8n

Take the workflow [above](#start-an-n8n-workflow), with its grants and settings, and change it in three places:

1. After the Webhook node add n8n's [Google Sheets](https://docs.n8n.io/integrations/builtin/app-nodes/n8n-nodes-base.googlesheets/)
   node. It needs a [Google credential](https://docs.n8n.io/integrations/builtin/credentials/google/) in n8n that may
   edit your spreadsheet. Set Resource to **Sheet Within Document** and Operation to **Append Row**, choose the document
   and the sheet, and map each column to a value, such as `{{ $json.body.line.ts }}`, `{{ $json.body.line.kind }}`,
   `{{ $json.body.line.campaign_name }}`, `{{ $json.body.line.contact_name }}` and `{{ $json.body.line.id }}`. Under
   Options set Cell Format to **Let n8n format**, so text lands as text.
2. After it add a **Respond to Webhook** node.
3. In the Webhook node set Respond to **Using 'Respond to Webhook' Node**.

A workflow that fails before it reaches the Respond to Webhook node answers 500. Jason takes that as
`forwarder_unreachable`, tries the line again, and writes `subscription_failed` once its retries are spent. Leave the
Google Sheets node to stop the workflow on an error: one set to carry on answers as a success.

### With a script in the sheet

In the spreadsheet open **Extensions > Apps Script**, paste this in place of what is there, and put your own values in the
first two lines: the spreadsheet's id (the part of its address after `/d/`) and a key you make up, long and random,
of letters and digits.

```js
const SHEET_ID = "your-spreadsheet-id";
const KEY = "a-long-random-key-of-yours";

function doPost(e) {
  if (e.parameter.key !== KEY) {
    return HtmlService.createHtmlOutput("refused");
  }
  const line = JSON.parse(e.postData.contents).line;
  const cells = [line.ts, line.kind, line.campaign_name, line.contact_name, line.id, JSON.stringify(line)];
  SpreadsheetApp.openById(SHEET_ID).getSheets()[0].appendRow(cells.map(cell));
  return HtmlService.createHtmlOutput("ok");
}

// Text that begins like a formula stays text, and a cell takes only so many characters.
function cell(value) {
  const text = value === null || value === undefined ? "" : String(value).slice(0, 49000);
  return /^[=+\-@]/.test(text) ? "'" + text : text;
}
```

Then **Deploy > New deployment**, of type **Web app**, with "Execute as" set to yourself and "Who has access" set to
anyone, authorize it, and copy the address that ends in `/exec`. Google's page on
[web apps](https://developers.google.com/apps-script/guides/web) describes these settings. A change to the script takes a
new version of the deployment.

In Jason, grant the host and the kinds, and give the address with your key after it as the `url` setting:
`https://script.google.com/macros/s/…/exec?key=your-key`. Set no token; a script cannot read the header it would be sent
in. Where you had a token for another receiver, the first two commands take it out, so that it is never sent to Google:
the setting, and the grant of the variable `JOURNAL_FORWARDER_TOKEN`. Run them before you change the address. Where you
granted variables with `*`, take that back too, with `--env '*'`.

```sh
jason plugin unset-config journal-forwarder token --actor human:<Your name>
jason plugin revoke journal-forwarder --env JOURNAL_FORWARDER_TOKEN --actor human:<Your name>
jason plugin grant journal-forwarder --http script.google.com --actor human:<Your name>
jason plugin grant journal-forwarder --subscription workitem_failed --actor human:<Your name>
jason plugin set-config journal-forwarder url --actor human:<Your name>
```

**The address is a secret.** Whoever has it, key and all, can add rows. Jason's logs keep the address's path and not what
follows the `?`, so the key is not in them.

**What neither way does.**

- **It does not drop a repeat.** A line handed again adds a second row. The line's id is in a column to find it by.
- **With the script, a row can be missing without Jason knowing.** An error in the script, or a key that does not match,
  still answers as a success. The **Executions** page of the Apps Script project shows the runs that failed.
- **It does not choose who reads it.** Everyone the spreadsheet is shared with reads every row.
- **It does not strip anything from a line.** The script's last column holds the whole line. Grant only the kinds you mean
  to send; the list of what carries names, addresses and typed words is [above](#start-an-n8n-workflow).

## What it reports

A failure of a line is one `subscription_failed` journal line (`jason journal list --kind subscription_failed`), which
names the kind, the line, the plugin, the class, the code and the attempts. It never carries the URL, the token, the file's
path or anything the receiver answered. A failure that is permanent ends the chain at this plugin for that line, and the kind
moves on to its next line; a transient one is tried again after a wait that doubles.

| Outcome | When |
|---|---|
| delivered | the receiver answered 2xx, the file took the line, or both where both are named; the chain goes on with the envelope unchanged |
| `forwarder_unreachable` (transient) | the receiver did not answer within the twenty seconds the plugin allows, or answered 408, 429 or 5xx. The runtime tries again after a wait that doubles |
| `forwarder_unauthorized` (permanent) | the receiver answered 401 or 403: the token is wrong, or one is needed and none was set |
| `forwarder_refused` (permanent) | any other answer the receiver will not change its mind about, such as 400 or 404, or a redirect, which is never followed |
| `forwarder_receiver_missing` (permanent) | neither a URL nor a file is named: the keys `url` and `file` under `Plugins:Config:journal-forwarder` say nothing, and `JOURNAL_FORWARDER_URL` and `JOURNAL_FORWARDER_FILE` are not set in the runtime's environment or the grant does not list them under `Env` |
| `forwarder_url_invalid` (permanent) | the URL is not an `http://` or `https://` URL |
| `http_host_not_allowed` (permanent) | the URL names a host the grant does not name |
| `http_scheme_not_allowed` (permanent) | the URL is `http://` to a host that is not `localhost`, `127.0.0.1` or `::1` |
| `file_write_failed` (transient) | the disk did not take the line: it is full, the file is read-only, another writer held it too long, or on Linux or macOS a .NET program keeps the file open. The runtime tries again after a wait that doubles |
| `file_path_not_allowed` (permanent) | the file does not stand directly in a directory you granted, its name is one the plugin host refuses, or something other than a plain file stands in its place |
| `capability_not_granted` (permanent) | a file is named and `Plugins:Grants:journal-forwarder:Files` grants no directory |
| `file_line_too_large` (permanent) | the line is longer than `Plugins:Files:LineBytes`, 1 MiB unless you set it |
| `unknown_operation` (validation) | the plugin was invoked under anything but the line's own kind, which the runtime does not do |

A timeout is reported as `forwarder_unreachable`, not as an ambiguous failure: delivery is at least once already, so a
repeat is expected and the receiver drops it.

**Beside another subscriber.** Every plugin granted a kind shares that kind's one chain and its one position in the
journal: each line goes to the plugins one after another, in plugin-id order, which is alphabetical by the plugin's id, unless
`Subscriptions:Order:<kind>` says otherwise
([docs/plugins.md](../../docs/plugins.md), section 16). So where this plugin and another, a CRM plugin for one, are granted
the same kind, a failure ends the chain for that line at the plugin that failed: a line a plugin before this one failed is
withheld from it, and one this plugin failed, a receiver that is down or a file that is full once its retries are spent,
is withheld from every plugin after it, until the kind is rewound to that line, which hands it to
the whole chain again from the first plugin. `jason subscription runs --kind <kind>` shows only the plugins that ran, so
a line withheld from this plugin shows no `journal-forwarder` envelope.

## What it cannot do

- **It cannot tell what the receiver did with a line.** Delivered means the receiver answered 2xx.
- **It filters by kind and nothing else**: the grant is the only filter; a receiver that wants a subset of a kind drops
  the rest.
- **It sends to one URL and one file.** A second of either would be a second package under another id.
- **It cannot change anything in Jason**, and what it pushes is not handed to another handler as a new line.
