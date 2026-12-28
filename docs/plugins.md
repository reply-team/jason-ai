# Plugins

How to write a Jason plugin: what a package is, every rule its manifest is held to, what the
JavaScript may do, and what the runtime does with the answer. A plugin is the only way a vendor tool
is ever called on your behalf, so this document is the whole contract.

A `provider_op` work item reaches a plugin because a **route** sends it there: which plugin performs an
operation for a campaign, and which account of that plugin it works in, is configured rather than
built in, and never guessed. That side of it belongs to whoever operates an installation, with
`jason route set`; this document is the author's guide.

## 1. What a plugin is

A plugin is a **stateless JavaScript package** that implements canonical operations against one
vendor tool. The runtime hands it an operation name, an input object and a context; it does the work
— usually by running the vendor's CLI or calling the vendor's HTTP API — and answers with a result or
a classified failure.

The runtime starts the shipped executable in plugin-host mode, which runs exactly **one invocation
and exits**: globals do not survive, there is no plugin-local state and no warm pool. The engine is
Jint, embedded in that host, so there is no Node, no npm install step and no native module — a
package is the JavaScript you ship in it. Official and community plugins use exactly this mechanism;
there is no private extension path. What is **not** here yet: a command that installs a package
no release publishes (`plugin install` and `plugin update` place only a release's own, `plugin remove` takes any
package off, and any other is a directory copied in); signing and trust.
The plugin store's catalog lists Jason's own plugins, the ones the Reply team plans, and plugins of outside authors once
accepted; `jason plugin search` and
`jason plugin info` read it (§4).

## 2. The package

A package is a directory under the plugins directory of the data area, named exactly as the plugin's
id:

```text
~/.jason/plugins/fake-provider/
├── plugin.yaml          # the manifest: identity, contracts, operations, capabilities, limits
├── main.js              # the entry module: export function invoke(operation, input, context)
├── modules/helper.js    # any local modules, imported by relative path
└── README.md            # anything else you ship; it is part of the package
```

The directory name **is** the id: a manifest whose `id` says something else is refused with
`id_mismatch`, which is also why two plugins can never share an id. A directory whose name starts
with `.` is not a candidate at all, and a directory without a `plugin.yaml` is skipped with
`manifest_missing` rather than treated as a broken plugin. `modules/` is a convention — any `.js` or
`.mjs` file under the package root can be imported by a relative specifier.

A package holds at most **1024 files** and **16 MiB** in total, hidden paths excluded; over either it
is refused with `package_too_large`, so hashing one stays cheap. A `plugin.yaml` that cannot be read at load,
and a package whose files cannot be read while it is hashed (an I/O error, or no permission to read them), are
refused with `package_unreadable`, located at `plugin.yaml` and at `(package)` respectively.

**The digest** is `sha256:` and 64 hex characters over a canonical stream: every file whose relative
path has no segment starting with `.`, sorted ordinally by its forward-slashed relative path, each
contributing its path, a zero byte, its decimal byte length, a zero byte, then its bytes. Line
endings are not normalised — the bytes that will run are the bytes that are hashed, so a digest is
the identity of *this* package on *this* machine. It is shown by `plugin list`, carried in every
invocation, and recomputed by the child before it runs a line of JavaScript. The one exception is
code under a hidden name — an `entry.module` or an imported module with a segment that starts with `.` — which
a reload still loads and runs and the digest leaves out; `plugin validate` refuses such an entry module, so keep
a package's code under names without a leading dot.

**A package's version is its content:** change any file of a package, its README and its changelog included, and the
version changes with it, because the runtime compares an installed package's digest with the package its own release
carries, and reads the versions only when the two differ; two packages under one version would make an earlier release's
package look like one edited here, so `jason status` would not say it was left behind. The marketplace records the digest
of each version the Reply package has had from 0.9.0 on, and of the earlier versions a release published, in
[`plugins/reply.digests`](../plugins/reply.digests), and of each version the journal forwarder's has had, from the 1.0.0
that 0.29.0 shipped in its tree, in [`plugins/journal-forwarder.digests`](../plugins/journal-forwarder.digests); ntfy's,
Slack's, Telegram's, Discord's, HubSpot's, Pushover's, Microsoft Teams', Resend email's, Pipedrive's, Hunter's, Attio's, Notion's, People Data Labs', Matrix's, Salesforce's, Apollo's and Gmail's have lists of their own beside it, [`plugins/ntfy.digests`](../plugins/ntfy.digests), from
the 1.0.0 that 0.2.0 shipped in its tree, [`plugins/slack.digests`](../plugins/slack.digests),
[`plugins/telegram.digests`](../plugins/telegram.digests), [`plugins/discord.digests`](../plugins/discord.digests),
[`plugins/hubspot.digests`](../plugins/hubspot.digests), [`plugins/pushover.digests`](../plugins/pushover.digests),
[`plugins/teams.digests`](../plugins/teams.digests), [`plugins/resend-email.digests`](../plugins/resend-email.digests),
[`plugins/pipedrive.digests`](../plugins/pipedrive.digests), [`plugins/hunter.digests`](../plugins/hunter.digests),
[`plugins/attio.digests`](../plugins/attio.digests), [`plugins/notion.digests`](../plugins/notion.digests),
[`plugins/people-data-labs.digests`](../plugins/people-data-labs.digests), [`plugins/matrix.digests`](../plugins/matrix.digests),
[`plugins/salesforce.digests`](../plugins/salesforce.digests), [`plugins/apollo.digests`](../plugins/apollo.digests) and
[`plugins/gmail.digests`](../plugins/gmail.digests).

## 3. The manifest

`plugin.yaml` is read as one YAML 1.2 document by the core schema: `yes` is the string "yes", and a
leading zero means nothing — `0644` is the integer 644, while `0o644` is octal and `0x1a4` is
hexadecimal. Anchors and aliases, a duplicate key, a second document in the file and nesting
deeper than 32 levels are all refused as `yaml_invalid`. **Unknown keys are errors anywhere in the
file** (`unknown_field`): a typo is the common failure. Forward compatibility arrives with a new
`manifest_version`, except for a key whose whole point is that an older runtime refuses it: such a key may arrive at
version `1`, because the older runtime's `unknown_field` is the guard it was meant to meet. Every rule is checked and every problem reported, so a file with three mistakes
is answered with three problems rather than one per reload.

```yaml
manifest_version: 1              # required; this runtime reads 1
id: fake-provider                # required; must equal the directory name
version: 1.0.0                   # required; SemVer core, optional prerelease, no build metadata
kind: provider                   # required; provider | notification | subscriber
name: Fake provider              # optional
description: The test double every plugin-host test drives; copy its shape.
homepage: https://example.com    # optional; absolute https URL
contracts:
  protocol: [1]                  # required; plugin-host protocol versions this plugin speaks
  operations: [1]                # required for a provider; canonical-operation contract versions
  events: [1]                    # optional, a provider only: the events contract versions it reads accounts by
operations: [echo.run, exec.run] # required non-empty for a provider; absent/empty for notification and subscriber
entry:                           # optional; defaults to main.js / invoke
  module: main.js
  function: invoke
capabilities:                    # every section optional; absent means "not requested"
  exec:
    executables:                 # 1..16; the ONLY programs host.exec may ever start
      - name: provider-cli       # the vendor program itself, by its own name: a bare file name, no
                                 # path separators, no extension. Never a language runtime — granting
                                 # one of those reaches every program it can be handed.
        min_version: 2.4.0       # optional; needs a version_command
        version_command: ["--version"]
  http:
    hosts: ["api.example.com", "localhost:5555"]   # 1..32; exact match, no wildcards
    any_granted_host: true       # optional; a person may grant a host beyond these (§9)
  env:
    variables: [FAKE_TOKEN]      # 1..32; the variables host.env may read
  api: [read, journal.append]    # optional; the Runtime API families host.call may reach (§9)
  files:
    append: true                 # optional; host.appendLine. It names no place: the directories are a grant (§9)
limits:                          # optional; asks, never raises
  timeout_ms: 20000
  memory_mb: 64
binding:                         # optional; a schema, in the published dialect, that a route must satisfy
  type: object
  additionalProperties: false
  required: [workspace]
  properties:
    workspace: { type: string }
subscriptions: [workitem_failed] # optional; required for a subscriber: the journal kinds the plugin handles
config:                          # optional; the settings host.config reads, in the order a page shows them
  - key: token                   # the name host.config reads its value by
    label: API token             # what a page and jason plugin list call it
    help: Settings, then API, then a new token.
    secret: true                 # a page masks it; required where the key reads like a credential
    required: true               # the plugin cannot do its work without it
    variable: FAKE_TOKEN         # optional; a variable capabilities.env requests, read where the settings say nothing
  - key: url
    label: API address
  - key: create_contacts
    label: Create missing contacts
    values: ["true", "false"]    # optional; the texts the setting accepts, never on a secret or beside a variable
```

| Field | Rule | Problem code |
|---|---|---|
| `manifest_version` | required; must be `1` | `field_required`, `manifest_version_unsupported` |
| `id` | required; `^[a-z][a-z0-9-]{1,63}$` (2–64 characters); must equal the directory name | `field_required`, `field_invalid`, `id_mismatch` |
| `version` | required; `major.minor.patch` with an optional `-prerelease`, no build metadata | `field_required`, `version_invalid` |
| `kind` | required; `provider`, `notification` or `subscriber` | `field_required`, `kind_invalid` |
| `name` | optional text, at most 100 characters | `field_invalid` |
| `description` | optional text, at most 1000 characters | `field_invalid` |
| `homepage` | optional; absolute `https` URL | `field_invalid` |
| `contracts.protocol` | required non-empty list of whole numbers; must include `1` | `field_required`, `field_invalid`, `contract_unsupported` |
| `contracts.operations` | required for a provider, optional for a notification, absent on a subscriber; must include `1` | `field_required`, `field_invalid`, `contract_unsupported` |
| `contracts.events` | optional, and only on a provider; when present, must include `1` | `field_invalid`, `contract_unsupported`, `events_not_allowed` |
| `contracts.feedback` | optional, and only on a provider; when present, must include `1` (§18) | `field_invalid`, `contract_unsupported` |
| `operations` | required non-empty for a provider; each `^[a-z][a-z0-9_]*(\.[a-z][a-z0-9_]*)+$` — at least one dot — and unique | `field_required`, `field_invalid`, `operation_invalid`, `operation_duplicate` |
| `operations` on a `notification` or a `subscriber` | must be absent or empty | `operations_not_allowed` |
| `operations` listing `audience.search` | lists `audience.search_status` and `audience.search_cancel` too: a search the provider keeps running is read by its status, and spends until its stop ends it | `audience_family_incomplete` |
| `entry.module` | `.js` or `.mjs`, relative, no `..` segments, inside the package, must exist | `field_invalid`, `entry_module_outside_package`, `entry_module_missing` |
| `entry.function` | `^[A-Za-z_$][A-Za-z0-9_$]*$` | `entry_function_invalid` |
| `capabilities.exec.executables` | required inside `exec`; 1..16 entries | `field_required`, `field_invalid` |
| `…executables[i].name` | required; `^[A-Za-z0-9][A-Za-z0-9._-]{0,63}$`, no separators, no duplicates. Resolved on the search path at every reload: an executable file, or on Windows the cmd shim npm writes, which resolves to `node.exe` plus the entry script the shim names, or to the executable it starts (§13) | `field_required`, `field_invalid`, `executable_missing`, `executable_not_runnable` |
| `…executables[i].min_version` | `major.minor.patch`; needs a `version_command` | `field_invalid` |
| `…executables[i].version_command` | exactly one of `["--version"]`, `["-v"]`, `["-V"]`, `["version"]` | `field_invalid` |
| `capabilities.http.hosts` | required inside `http`; 1..32 lowercase `host` or `host:port` (port 1–65535), exact, unique, no scheme, no path, no wildcards | `field_required`, `field_invalid`, `host_invalid` |
| `capabilities.http.any_granted_host` | optional; `true` or `false`, and `false` when absent. A switch, never text that reads like one | `field_invalid` |
| `capabilities.env.variables` | required inside `env`; 1..32 names `^[A-Z][A-Z0-9_]{0,63}$`, unique | `field_required`, `field_invalid`, `variable_name_invalid` |
| a variable named `JASON_…` | never; the prefix is reserved for the runtime | `variable_reserved` |
| a variable that decides what a program loads | never; the same names `host.exec` refuses — `LD_*`, `DYLD_*`, `COMPlus_*`, `CORECLR_*`, `DOTNET_STARTUP_HOOKS`, `NODE_OPTIONS`, `PYTHONPATH`, `JAVA_TOOL_OPTIONS`, `PATH` and the rest listed under `host.exec` below. A granted variable is copied into every child the plugin starts, so being handed one and setting one end in the same place | `field_invalid` |
| `capabilities.api` | optional; a list of 1..7 Runtime API families, each named once: `read`, `campaign`, `contact`, `workitem`, `suppression`, `report`, `journal.append`. They are what a handler's `host.call` may reach once granted (§9) | `field_invalid`, `api_family_unknown` |
| `capabilities.files` | optional; a mapping of `append: true` and nothing else, so no key names a path: the directories are a person's grant (§9) | `field_invalid` |
| `limits.timeout_ms` | 1000 .. `Plugins:Limits:MaxTimeoutMs` (3 600 000 by default) | `field_invalid` |
| `limits.memory_mb` | 16 .. `Plugins:Limits:MaxMemoryMb` (512 by default) | `field_invalid` |
| `binding` | optional; a schema of `type: object` in the dialect of `docs/contracts/`, at most 64 KiB. A problem inside it is located as `binding#<json pointer>` — including a pattern that cannot finish matching the short probe or the 64 KiB one within the dialect's 100 ms on a warm engine, twice | `field_invalid` |
| a field a `binding` declares, at any depth | never named like a credential — any of `token`, `secret`, `password`, `passwd`, `api_key`, `apikey`, `credential`, `private_key`, `authorization`, `bearer`, `cookie`, matched case-insensitively anywhere in the name and with every separator ignored, so `x-api-key`, `API.KEY` and `api key` are all that same name | `binding_secret_like` |
| `arguments` | optional, and only on a provider; a mapping of operations to the arguments the plugin takes on some of that operation's channels, each a non-empty list of channels without duplicates. An operation the plugin does not implement or this build publishes no document for, an argument the operation's document does not name under `channel_arguments`, and a channel the operation's arguments do not take are refused | `field_invalid`, `argument_invalid` |
| `settles_by_key` | optional, and only on a provider; a non-empty list of the operations whose lost answer the plugin settles by the work item's key, without duplicates. An operation the plugin does not implement, one this build publishes no document for, and one whose document's recovery read does not rest on the key (`recovery_read.by_key`) are refused | `field_invalid`, `settles_by_key_invalid` |
| `templates` | optional, and only on a provider; a mapping of operations to the channels the plugin writes that operation's message on as a template, each a non-empty list without duplicates. An operation the plugin does not implement or this build publishes no document for, one whose document names no channel under `channel_templates`, and a channel the document does not name there are refused | `field_invalid`, `template_invalid` |
| `audience_definition` | optional, and only on a provider; required where `operations` lists `audience.search` or `audience.preview`, and refused where it lists neither. A mapping of `schema` and an optional `keys`. `schema` is a schema of `type: object` in the dialect of `docs/contracts/`, at most 64 KiB, and every property under its `properties` carries a `description` of 1 to 500 characters; a problem inside it is located as `audience_definition#/schema<json pointer>`, a pattern that cannot finish its probe included, as for `binding`. `keys` maps a property `schema.properties` declares to its annotations, `side` (`person` or `company`) and `typeahead` (`^[a-z][a-z0-9_-]{0,63}$`), both optional; any other member is an unknown key | `field_required`, `field_invalid` |
| `subscriptions` | optional on a provider and a notification plugin, required on a subscriber; a non-empty list of the journal kinds the plugin handles, each named once. A kind the runtime does not write to its journal, and one it writes that no plugin may subscribe to, are refused. Declaring a kind is not being given it: the grant decides (§9) | `field_required`, `field_invalid`, `subscription_kind_unknown`, `subscription_kind_not_subscribable` |
| `config` | optional, on any kind of plugin; a list of at most 64 settings, each a mapping of the fields below and no other; `config: []` declares that the plugin reads none. A problem is located at its setting, `config[i].<field>` | `config_invalid` |
| `config[i].key` | required; `^[a-z][a-z0-9_-]{0,63}$` and never `__`, which a variable of the environment reads as a separator; unique without regard to case, as a configuration key is read | `config_invalid`, `config_key_duplicate` |
| `config[i].label`, `config[i].help` | `label` required, 1 to 64 characters; `help` optional, 1 to 400; neither holds a control character or a format character (a bidirectional override or isolate, a zero-width space), the zero-width joiner and non-joiner aside, since a page shows them beside its own words | `config_invalid` |
| `config[i].secret`, `config[i].required` | optional; `true` or `false`, and `false` when absent. `secret` is `true` wherever the key, or the fixed text of its `destination_key`, is named like a credential, by the same fragments `binding` refuses | `config_invalid`, `config_secret_undeclared` |
| `config[i].variable` | optional; one of the variables `capabilities.env.variables` requests, named by one setting only | `config_invalid`, `config_variable_undeclared` |
| `config[i].destination_key` | optional, and only on a notification plugin whose `binding` declares `destination` as a string held to a `pattern`, with nothing beyond that property holding it: no `allOf`, `anyOf`, `not`, `$ref`, `enum` or `const` at the binding's root, and no `$ref` inside the property, since a key is read against the property alone; `{destination}` followed by nothing or by `[_-][a-z0-9_-]{0,47}`, never holding `__`. No two settings' suffixes end alike, and a bare `{destination}` stands alone. A destination the binding's pattern admits but that resolves to no setting the plugin declares, or to another of its settings, a key the template makes of it holding `__` or `:` (as `sales__eu`, or `sales_` before `_token`) or being another setting's, is refused when a channel is named and never delivered to, as `binding_invalid` (§14) | `config_invalid`, `config_destination_invalid` |
| `config[i].values` | optional; 2 to 16 distinct texts, each 1 to 64 characters with no control or format character, the joiners aside, and never on a `secret` or beside a `variable`, since a text a variable gives is never said (§4) | `config_invalid` |

`binding` says what an installation has to tell this plugin before it can act — which account, which
workspace, which mailbox. It never carries the credential: the plugin reaches that through the
environment variables the user granted it, and a binding is written and read by the people who
operate the installation, so a field named like a secret is refused rather than filled in. Every route
to this plugin is held to that schema — at activation, and again at the claim against the package in
front of it — so a route that does not satisfy it never reaches your code. A route with no binding is
measured against the schema as the empty object and reaches your code as `null`, so a plugin requires a binding
exactly when its schema refuses `{}`. It is still a route of its own: it has no identity where `{}` has one,
so trading one for the other is a change of account in provenance, in event sources and in reads by the
account a person was learned in. The key is optional and additive, so `manifest_version` stays `1`. §7 is the
same key from the plugin's side: what a binding is for, and what reaches the code as `context.binding`.

`arguments` says where the plugin takes an argument that a provider offers on some of an operation's channels and
not on others. An operation's document names such arguments under `channel_arguments` — today `send_after` on
`message.send` and `social_invitation.send`, and `follows` on `message.send` — and a plugin that takes one lists the
channels it takes it on:

```yaml
arguments:
  message.send:
    send_after: [email, linkedin]
  social_invitation.send:
    send_after: [linkedin]
```

The claim reads the list before anything runs. Work that carries such an argument on a channel the routed plugin
does not list is refused, `argument_unsupported`, so your code never meets an argument it would have to drop or
ignore; work that does not carry it reaches your code as it always has. An argument asks something of your code only
where its value does: `follows` written `new_thread` asks for a letter of its own, which every plugin sends, so it is
taken whatever the list says, and your code reads the runtime's decision at the root `follows`, never the argument. The list asks for nothing a person grants, so it is
no capability, and like `binding` the key is optional and additive: `manifest_version` stays `1`, and a runtime too
old to read the key rejects the reload, as every package problem does, rather than send it an argument it never checked.

`capabilities.http.any_granted_host` is additive the same way: `manifest_version` stays `1`, and a runtime older than
0.31.0 rejects the reload, as every package problem does, by the same unknown-key rule. §9 says what the word does and
what it costs. `capabilities.files` is additive in the same way from 0.32.0, and any kind of plugin may ask. No key of a
manifest holds a secret: a secret belongs under `Plugins:Config` (§6, `host.config`) or in the environment (§6,
`host.env`), never in `plugin.yaml`, which is the package and travels with it. A `Plugins:Config` value given as a
variable of the runtime's environment, `JASON_Plugins__Config__<id>__<field>`, is kept from every child the runtime
starts: a plugin host is given no `JASON_*` variable (§6), and an AI role's agent is launched without any of the
runtime's configuration ([work-execution.md](work-execution.md)), so it reaches this plugin through `host.config` alone.
A variable granted for `host.env` is kept from every AI role's agent in the same way, unless it is one of the machine
configuration names every plugin host is given (§6), a proxy say, which an agent keeps whether or not it is granted.
So are the four certificate names `SSL_CERT_FILE`, `SSL_CERT_DIR`, `NODE_EXTRA_CA_CERTS` and `REQUESTS_CA_BUNDLE`: each
is the path to a trust store and never a secret, and an agent without it cannot reach its vendor inside a corporate
network.
This keeps a plugin's secret out of a dump of an agent's environment; it is not a wall, since a role's agent runs as the
person and can read what the person can.

`settles_by_key` says which of the sends whose document settles a lost answer by the work item's key — today
`message.send` and `social_invitation.send` — the plugin makes under that key on every attempt, so that a repeat is
answered with what the provider took the first time:

```yaml
settles_by_key: [message.send, social_invitation.send]
```

It is the package's promise about its own code, so it is no capability and nobody grants it, and it is what the
runtime reads before it repeats such a send after an ambiguous end (§7): a package that does not list the send has
that end final. A name the list cannot mean — an operation the plugin does not implement, or one whose document does
not rest its recovery read on the key — is a package problem, so a misplaced promise rejects the reload rather than
sit unread. The same holds for this key as for `arguments`: it is optional and additive, `manifest_version` stays `1`,
and a runtime too old to read it rejects the reload with `unknown_field`, as every package problem does, which is the
guard it was meant to meet.

`templates` says on which channels the plugin writes an operation's message as a template — one the provider fills in
for the person — rather than only as final text. An operation's document names the channels its message may be a
template on under `channel_templates` — today `email` and `linkedin` on `message.send` — and a plugin that writes one
lists the channels it writes it on:

```yaml
templates:
  message.send: [email, linkedin]
```

The claim reads the list before anything runs. A template on a channel the routed plugin does not list is refused,
`template_not_offered`, `permanent`, so your code never meets a template it would have to send as written or turn
down; a final message reaches your code as it always has. An absent key means none: a package written before the key
existed writes a template nowhere as far as the claim knows, so the Reply package older than 0.14.0 has its email
templates refused `template_not_offered` under this runtime until it is updated. A name the list cannot mean is a
package problem, `template_invalid`, which rejects the reload; like `arguments` the key asks for nothing a person
grants, is optional and additive, and leaves `manifest_version` at `1`.

`audience_definition` says what an audience's definition carries for this provider. The documents of the audience
operations publish the envelope a search is asked in — how many people, how many of one company — and
two of them carry a definition inside it, `audience.search` and `audience.preview`. The definition is the provider's own
shape — which industries, which titles, which company sizes, as the provider names them — so the provider declares it
here, as a schema in the dialect of `docs/contracts/`:

```yaml
audience_definition:
  schema:
    type: object
    additionalProperties: false
    anyOf: [{ required: [industries] }, { required: [titles] }]
    properties:
      industries:
        description: Industries the company is in, as the provider names them, each to include or leave out.
        type: array
        maxItems: 25
        items: { $ref: "#/$defs/term" }
      titles:
        description: Job titles, each to include or leave out.
        type: array
        maxItems: 25
        items: { $ref: "#/$defs/term" }
    $defs:
      term:
        type: object
        additionalProperties: false
        required: [value, type]
        properties:
          value: { type: string, minLength: 1, maxLength: 200 }
          type: { enum: [include, exclude] }
  keys:
    industries: { side: company, typeahead: industries }
    titles: { side: person }
```

The claim holds a search's definition to that schema, `definition_invalid`, class `validation`, once the envelope around
it satisfies the operation's own schema, and `audience.preview` holds it there before anything runs; never
`workitem.create`, which validates the envelope only, because the route, and so the schema, is resolved at the claim. Every
property carries a description of its own, which is what whoever writes a definition reads: `jason operation describe
audience.search --campaign <id>` prints the schema and the keys. A description is manifest text, so it is bounded, holds
no control character, since a terminal prints it as written, and is never logged and never in a bundle. `keys` sits beside the schema rather than inside it because the dialect refuses a keyword
it does not publish: `side` says which side of a person a property filters on, and `typeahead` names the filter
`audience.filter_values` lists values for. The runtime reads neither and answers both as declared. The key is required
where the plugin performs either operation — no schema, no search — and refused where it performs neither, since nothing
would read it; a plugin that performs `audience.search` performs `audience.search_status` and `audience.search_cancel`
too (`audience_family_incomplete`), and one whose provider searches inside one call answers `finished`, so its status read is
never created. Like `arguments` the key asks for nothing a person grants, is optional and additive, and leaves
`manifest_version` at `1`: a runtime too old to read it rejects the reload with `unknown_field`, and publishes no audience
operation either. `plugin.list` shows it as `audience_definition`, beside `binding_schema`, and null where the plugin
declares none.

`config` says which settings your code reads with `host.config` (§6), so that `jason plugin list` can say which are set
and which are missing before anything runs (§4). It is your word about your own code: it grants nothing, gives no
setting a value, and a value stays the person's, under `Plugins:Config:<id>`, never in the package. `config: []` says
the plugin reads no setting, and a manifest without the key says nothing either way. A person gives a declared setting
its value with `jason plugin set-config` and takes it out with `jason plugin unset-config` (§4), which refuse a key no
setting declares; a key written by hand that no setting declares still reaches the plugin. There are no defaults and no
types: every value is text, a switch is the text
`true` or `false`, and `values` lists the texts a setting accepts, for a page to offer and for `jason plugin list` to
say which one is in force, written quoted, `["true", "false"]`, because YAML reads a bare `true` as a boolean. A setting
your code also reads from a variable of the environment names it as `variable`, so a person who keeps the secret there
is not told it is missing. For the same reason `jason plugin list --human`, `jason plugin install --human` and the
`plugin_grants` check of `jason status` do not ask a person to grant an `Env` capability for that variable while the
setting holds a value, from the settings file or a `JASON_` variable: the plugin reads the setting first, so the grant
would add nothing.

A notification plugin that delivers to more than one place reads a key of its own for each. Its binding names the
place in a `destination` property held to a pattern, and a setting's `destination_key` is the key read instead of its
own when a channel is named with one: under `{destination}_token`, a channel whose binding is `{"destination":"sales"}`
reads `sales_token`, and no variable stands in for it, since the variable is the account's. A key is read as a setting
in two steps: first the setting whose own key it is, without regard to case; then the setting whose template's suffix
ends it, where the name before the suffix is one the binding's `destination` admits. The first step wins, so a Teams
destination named `url` reads the key `url`, which is the address of the account's own flow. A key neither step reads
belongs to no setting. Like `arguments` the key asks for nothing a person grants, is optional and additive, and leaves
`manifest_version` at `1`: a runtime too old to read it rejects the reload with `unknown_field`.

An invocation's effective timeout and memory are `min(what the manifest asks for, the installation's
ceiling)`, and a caller's own budget may lower the timeout further, never raise it. A manifest with
no `limits` gets `Plugins:Limits:TimeoutMs` (300 000 ms — the budget of the slowest operation this
build publishes, so the defaults can run everything the runtime publishes) and
`Plugins:Limits:MemoryMb` (64 MiB).

**The memory budget counts what an invocation allocates, not what it is still holding.** Every answer
a script reads is charged against it — a `host.exec` answer, a `host.http` body, the JSON it parses
out of them — whether or not the script keeps any of it, because the engine measures allocation
rather than the live heap. So the budget is what bounds how many provider calls one invocation can
make: four answers of a megabyte each cost four megabytes even though the script holds one at a time,
and a package that reads ten large answers in one invocation will exceed the 64 MiB default and end
with `plugin_memory_exceeded`. A package that needs more asks for it in its own manifest
(`limits.memory_mb`, up to `Plugins:Limits:MaxMemoryMb` — 512 MiB by default); a package that can
read less should, because a smaller answer is cheaper than a larger ceiling.

`kind: notification` plugins are invoked for the delivery contract, never for a canonical operation: §14.

**Why `version_command` is a fixed list.** A reload runs that command on the user's machine. If the
manifest could name the arguments, a version check would be a way to run anything.

## 4. Installing, reloading and listing

**Finding one: the catalog.** The plugin store at `plugins.jasonharness.ai` publishes one file, `catalog.json`, that
lists each plugin it knows: Jason's own, which a release publishes, the ones the Reply team plans, marked Coming soon,
which have no package and cannot be installed, and plugins of outside authors once accepted. `jason plugin search [<words>]` reads it and prints each entry brief — its
`id`, `name`, `state` (`ready`, `coming_soon` or `not_installable`), `kind` and `tags` — every entry with no words, and with words the
entries every word occurs in, in the id, name, description, kind, category or a tag, in any case. The words are matched on
this machine after the file arrived and are never sent anywhere. The JSON keeps the catalog's order; under `--human` the
entries stand in the Plugins card's order, ready ones first, then Coming soon, then any other, each group as the catalog
lists it. `jason plugin info <id>` prints one entry whole: its
state, description, author, version, content digest, licence, what its package asks for, and `install_command`, the line
that installs it where this release publishes that plugin (the catalog runs ahead of releases, so a ready plugin of Jason's
own may be one a newer release publishes, and `jason update check` says whether one is out); a Coming soon entry has every package field (version, digest,
licence, stars) null whatever the file says and is said to be planned and not installable, and a ready entry of Jason's own
has no stars, Official standing in their place, as on the catalog card. Under `--human` it also says whether the plugin is
placed here, with the version placed, as `jason plugin list` says it: a ready plugin of Jason's own that is placed here is
not offered for install, and where the catalog lists a newer version than the one placed it names `jason plugin update
<id>`, which brings it to what this release publishes. That is the one thing it asks the runtime, `plugin.list`, and only
under `--human`, waited for five seconds at most; with no runtime answering in time, a token or a descriptor refused, or
an answer it cannot read, it says that was not read and why, and still answers. The JSON is the catalog's entry
alone and asks the runtime nothing: `jason plugin list` says what is placed. An entry whose availability is neither of the two is `not_installable`. An entry of the
file that is no entry this Jason reads (an element that is no object, an id that is no plugin's, a name, description,
kind, availability or tags missing, a field of the wrong type, a null in one of its lists) is left out and counted, as
`skipped` in `plugin search`'s answer, and the others answer; so are both entries of an id listed twice. Only the file's
own fields (`schemaVersion`, `generatedAt`, `links`, a `plugins` that is a list) refuse the whole file, as
`plugin_catalog_invalid`. `plugin info` names the count when it finds no entry of the id asked for. Under `--human` every
word the catalog gave reaches the terminal by the one rule the human views hold for a person's text: a control character,
a direction override or a line separator is shown as U+FFFD, a mark that can be seen. A catalog's answer of 404 is not retryable. Both read the
address they were built with, `https://plugins.jasonharness.ai/catalog.json`, unless `--catalog` names another — https,
or http on this machine — as `plugin install` reads the release feed: they read no settings and ask the runtime nothing
but that one read of `plugin info --human`,
and in a chat of Jason Desktop (`JASON_CONFINED` or `JASON_CHAT_TURN` set) or inside a run (`JASON_ATTEMPT_ID` set)
`--catalog` is refused, so a chat or a run reads only that address. Offline they say so and exit 1 (`plugin_catalog_unreachable`), and a certificate this machine
does not trust is said as that, under the same code, never as a machine offline, with the two places it comes from: the
site, or a network between that intercepts secure connections. A connection closed during the handshake, or an answer in
plain text where a secure one was asked, is said as offline. Nothing else needs the catalog; a
catalog written in a newer version of its format than the one this Jason reads, 2, is refused
(`plugin_catalog_newer`), and a newer Jason reads it. `plugin install` reads no catalog: it installs what the release
publishes, and for an id the release does not publish its refusal names `jason plugin info <id>` and `jason update check`,
which says whether a newer release publishes it. In Claude Code's desktop app the agent shows the same catalog on two
cards, `show_plugins` for every entry and `show_plugin` for the one it offers, read by the same code from the compiled
address alone; neither installs anything, and Install, a button right under the card of one entry, only sends a
sentence of fixed words as the person's own message ([docs/cards.md](cards.md)).

Installing a plugin is placing its directory in `~/.jason/plugins/` (override the data directory
with `JASON_DATA_DIR`). Nineteen packages of this repository are also published with every release: the Reply
plugin from 0.11.0 on as `jason-plugin-reply.zip`, the journal forwarder from 0.30.0 on as
`jason-plugin-journal-forwarder.zip`, and ntfy, Slack and Telegram from 0.32.0 on as `jason-plugin-ntfy.zip`,
`jason-plugin-slack.zip` and `jason-plugin-telegram.zip`, each with its files at the archive's root, and Discord, HubSpot, Pushover, Microsoft Teams, Resend email and Pipedrive
from 0.52.5 on as `jason-plugin-discord.zip`, `jason-plugin-hubspot.zip`, `jason-plugin-pushover.zip`, `jason-plugin-teams.zip`, `jason-plugin-resend-email.zip` and `jason-plugin-pipedrive.zip`, and Hunter, Attio, Notion, People Data Labs, Matrix, Salesforce, Apollo and Gmail from 0.54.0 on as `jason-plugin-hunter.zip`, `jason-plugin-attio.zip`, `jason-plugin-notion.zip`, `jason-plugin-people-data-labs.zip`, `jason-plugin-matrix.zip`, `jason-plugin-salesforce.zip`, `jason-plugin-apollo.zip` and `jason-plugin-gmail.zip`, laid out the same way, and the release's
`manifest.json`
names each with the content digest of the tree it unpacks to. `jason plugin install <id>`
installs a package the release you run publishes: it downloads the file the manifest names, from that
release's own directory, checks it against the release's `checksums.txt` and, unpacked, against that
digest, and moves it in whole as `~/.jason/plugins/<id>`, or places nothing and exits 1 saying why. A
different package already there under that id is kept unless `--replace` says to swap it whole; the
release's own already there is left as it is. When the runtime answers, the verb then asks it to reload;
otherwise the package loads at the runtime's next start, and the verb never starts one. A runtime that
answers and refuses the reload leaves the package placed, and the verb exits 1 with `load: rejected` in its
body and the runtime's refusal under `error`. After a reload that answered, the body also carries the plugin's `status`,
its `problems` with the runtime's messages, its `capabilities` as the reload answered them — requested and granted, per
capability — and `settings_file`, the settings file this CLI uses; with `--human` the verb prints each problem's code
with its message and, for each capability the plugin asks for and is granted nothing of, one sentence naming what it
asks for and the `jason plugin grant` command that grants it, in force at once; `plugin list` and `plugin reload` say the
same sentence under their tables. A variable that stands in for a setting holding a value is left out of it, since the
plugin reads the setting first and the grant would add nothing, and an `Env` capability left with no variable gets no
sentence. Where the manifest says `any_granted_host`, the sentence asks for the host of the address
the plugin sends to, the one the person set or, where they set none, the plugin's default, with its port where that is
not the scheme's default, since a grant is matched on host and port; it names the host the manifest declares only as
its default or an example, which may not be that host, and never offers it as the host to grant: the CLI cannot tell
which of the two it is. A
`.staging-<id>-…` or `.old-<id>-…` directory beside the
packages is what an interrupted install, update or remove left: the runtime never reads it, and an `.old-` one holds
the package an install or an update replaced, or the one a remove was taking off. Every other package is installed by
copying its directory in.

**From nothing to a working plugin.** A person installs it (`jason plugin install <id>`), gives it the settings its
manifest declares (`jason plugin set-config`, below), allows it what it asks for (`jason plugin grant`), and, for a
notification plugin, names it as a channel and checks it with a test ([notifications.md](notifications.md) §8 walks the
five steps); `jason plugin list --human` says what is still missing of the settings and the grants, and a channel that
names the plugin, or a test of it, is said by the plugin's page and by `jason notification test <id>`, which refuses a
channel it cannot try and says what is missing. In Jason Desktop the plugin's page under
Plugins does the same, step by step, with the same commands underneath ([ui.md](ui.md#plugins),
[desktop.md](desktop.md#plugins)), and the settings file stays a way to every one of them.

**Keeping one current, taking one off.** `jason plugin update [<id>]` brings the packages placed here that the release
you run publishes to the version it publishes, from the release `plugin install` reads and through the same two
checks. A package at an earlier version the release's record holds is replaced whole; one already at the published
digest is left, and said so (`current`); one the record does not know — built or edited on this machine, or older
than the record — a later one, and one that cannot be read are left as they are (`left`), and
`jason plugin install <id> --replace` swaps one. With no id it looks at every package placed here that the release
publishes, and its body says of each its `installed` and `published` versions and its `state`; with an id, an id the
release does not publish is refused (`plugin_not_published`), naming those it does publish, and so is one that is not
placed (`plugin_not_placed`), naming `jason plugin install <id>`. Where a package was replaced it asks the reload
once, as `plugin install` does, and a reload the runtime refuses leaves the packages placed and exits 1 with
`load: rejected`; one it took and did not answer in time leaves them placed too and exits 1 with `request_timed_out`
under `error` and no `load`, and `jason plugin list` says what it loaded. A package that could not be fetched, checked or moved in is left as it was (`failed`), and the verb
exits 1. `jason plugin remove <id>` takes the package placed as `<id>` off, the release's or one of your own: it moves
`~/.jason/plugins/<id>` aside, asks the runtime to reload without it, and deletes it once the runtime has loaded its
plugins without it. A runtime that refuses — a route still names the plugin (`route_plugin_unknown`,
[docs/routing.md](routing.md) §6), say — keeps the plugins it had, and the package is put back as it was: the verb
exits 1 with `removed: false`, `load: rejected`, the refusal under `error`, each such route under `routes` and each
package the refusal names under `refused_packages`, and `jason route unset` takes a route away; a refusal for another
package than `<id>` says so in words, by that package's id. After a refused reload the verb asks `plugin.list` whether the
plugins in force hold `<id>`, and a package they do not hold — one the load that started the runtime refused, or one
placed since — is taken off whatever the reload answered, since taking it off changes nothing they run: the verb exits 1
with `removed: true`, `load: rejected` and the refusal, so two broken packages never keep each other in. With no runtime answering nothing is removed and the verb exits 3: only the
runtime can say whether a route names the plugin, and a route that names a plugin no package is placed for keeps the
next start from loading any plugin. A runtime that takes the reload and does not answer it in time is
`request_timed_out`, exit 1: the package is put back, since only an answer says the runtime loaded its plugins
without it; it may have, so `jason plugin list` says what it loaded, and `jason plugin reload` loads the package again.
A remove stopped between the move and the runtime's answer (its console closed, say) can leave the package as
`~/.jason/plugins/.old-<id>-<n>` with nothing at `~/.jason/plugins/<id>`, which a route that still names the plugin
keeps the next start from loading any plugin with: move it back as `~/.jason/plugins/<id>`, and run
`jason plugin remove <id>` again if it is to go. A package taken off that could not be deleted (a file a plugin child
still holds on Windows, say), or one refused that could not be put back, is named where it now is, under `left_at`.
Its grants and configuration under `Plugins:Grants:<id>` and `Plugins:Config:<id>`, a notification channel under
`Notifications:Plugins:<id>`, its routes and the data are never touched; the body's `settings_kept` names the keys the
settings file still holds for the id, never a value, and a package placed again under that id is granted, configured
and delivered through by them. A notification plugin is never routed, so no reload refuses its removal: a channel left
under `Notifications:Plugins:<id>` stops delivering, each notification saying it was not attempted, until a package of
that id is placed again or the entry is taken out, and `--human` says so. Neither verb reads the catalog or writes a
setting, and neither starts a runtime; of the runtime `update` asks only the reload, and `remove` the reload and, when
that is refused, `plugin.list`; `remove` reads the settings file only to name, by key and never by value, the grants,
configuration and notification channel it leaves for the id.
Step 3 of [the wiring check](golden-path.md) runs `jason plugin install reply`.
The runtime carries each package its own release publishes and says in `system.info`'s `released_plugins` whether the
one installed of that id is it, by content digest, so `jason status` names an earlier release's package left behind
by a package manager's upgrade, or by an update that could not replace it. Before the update, `jason update check`
names it from the other side: the newer release's manifest records the digest of each version on the package's list,
so the check says which version is installed and which one that release publishes. It never names a package the list
does not know: built or edited on that machine, or, for Reply's package, a version before its list's first line,
0.3.2. Whether that one is behind is `jason status`'s to say, by its version. `jason update apply` replaces exactly
the packages the check names with the new release's, held to the same two checks before anything moves, and leaves
every other package as it is.

`jason plugin new <id> [--kind provider|notification|subscriber]` writes a package to start from: the skeleton of that
kind this release carries, `provider` by default, as the new folder `~/.jason/plugins/<id>` — whole or not at all, and
never over a folder already there, which exits 1 with `plugin_folder_exists` and is left as it is. The id names the
folder, the manifest's `id` and where the README mentions it. It holds `plugin.yaml`, `main.js`, a README and a changelog, with the
provider's calls in `modules/api.js`; each skeleton passes `plugin validate`, and its name, its description, its
vendor's address, the variable that holds its token, its `homepage`, a repository on github.com under `yourname`, which
`plugin submit` reads as the package's own, and its README, which says so under its title, are placeholders to replace.
It asks the
runtime nothing and loads nothing: the next reload does. Inside a run it is refused before anything is written, as
`plugin install` is.

`jason plugin submit <dir> [--repo <url>]` checks a package as `plugin validate` does (§12), then reads the plugin
store's catalog as `jason plugin search` does, and opens in the default browser one of the two forms the catalog
publishes, or prints its address, with `--no-open` or where no browser can be started: the update form where the
catalog already lists the package's id from the package's own repository, the submission form otherwise. The package's
repository is `--repo`, else the manifest's `homepage`, each compared as `https://github.com/<owner>/<name>` in any
case, where an address in a repository's tree, `https://github.com/<owner>/<name>/tree/<ref>/<path>` as the homepage of
most packages Jason's release publishes is, names that repository; a homepage that is no repository's address, as
`reply`'s `https://reply.io` is, names none, so for such a package the verb needs `--repo` wherever the catalog lists the id. Where the catalog lists the id from another
repository the verb says so on stderr, since the catalog refuses a second listing of an id; where it lists the id and
neither `--repo` nor the homepage names a repository on github.com, no form fits, so the verb opens and prints none and
exits 1 with `plugin_repository_unknown`, saying to pass `--repo`. Under `--human` the form's address is said once, in
the text on stdout; beside the JSON document a line on stderr says it for a person. It sends nothing: the form asks for the public repository the
package is published in, and the author fills it in and sends it there. Whatever a catalog says, a form is opened or
printed only where it is a repository's new-issue form on github.com, `https://github.com/<owner>/<repository>/issues/new`
with its query, over https, on github.com's own port, with no user in the address and nothing after the query: the
store's forms are GitHub issue forms, and the browser it is handed is one the person is signed in to, so no other page
of github.com, an app's consent page say, is opened either. A package the
check refuses opens nothing and reads no catalog, and the verb exits 1 with the refusal; a catalog that cannot be read,
or that names its form anywhere else, exits 1 too. `--catalog` reads another catalog, and in a chat of Jason Desktop it
is refused before any request, as for `plugin search`. Inside a run the verb is refused whole before anything is read or
asked, as `plugin install` is: the store's form it hands the person's browser is the person's to open and send, not a run's. Under `JASON_CONFINED`, set on a chat turn that
can only read and propose, the verb is refused whole before any request, as `ui` and `session` are: such a turn opens no
page in the person's browser. There is no verb that takes a listing away.

```sh
cp -r ./fake-provider ~/.jason/plugins/
jason plugin reload --reason "installed the fake provider"
jason plugin list --human
```

```text
ID             VERSION  KIND      STATUS  OPERATIONS              GRANTS                                           DIGEST
-------------  -------  --------  ------  ----------------------  -----------------------------------------------  ------------
fake-provider  1.0.0    provider  valid   echo.run, exec.run ...  exec 1/1 | http 0/2 | env 1/2 | subscriptions -  3f2a9c1b4d5e

fake-provider settings: create_contacts, url set, FAKE_TOKEN in the environment; nothing missing.
```

`GRANTS` is granted-over-requested per capability, the journal kinds a plugin subscribes to among them (§16), `-` where
the manifest requested nothing, and `files` and a count of the directories granted where it asks to write, since a
manifest names no place to count them against; `DIGEST`
is the first 12 hex characters. Under the table, after what each plugin still needs to be granted, one line for each
plugin that declares a setting or has one set says the keys set, the variables of the environment that stand in for a
setting, and the keys missing, or that nothing is; a plugin whose manifest declares no setting is said by its keys set
alone, since nobody can say what it misses. Without `--human` the verb prints the API body, which carries all of
it in full:

```json
{
  "snapshot": { "id": "snp_01J4…", "loaded_at": "2026-09-14T12:00:00.000Z", "source": "reload", "plugin_count": 1 },
  "routing_snapshot_id": "rts_01J4…",
  "plugins": [
    { "id": "fake-provider", "version": "1.0.0", "kind": "provider", "name": "Fake provider",
      "description": "…", "homepage": null, "root": "<data dir>/plugins/fake-provider",
      "digest": "sha256:3f2a9c1b4d5e…", "contracts": { "protocol": [1], "operations": [1] },
      "operations": ["echo.run", "exec.run"], "entry": { "module": "main.js", "function": "invoke" },
      "capabilities": {
        "exec": { "requested": [ { "name": "provider-cli", "path": "/usr/local/bin/provider-cli", "version": "2.4.1", "min_version": null, "launch": null } ], "granted": ["provider-cli"] },
        "http": { "requested": ["localhost:5555", "api.example.com"], "granted": [] },
        "env":  { "requested": ["FAKE_TOKEN", "OTHER_TOKEN"], "granted": ["FAKE_TOKEN"] },
        "api": null,
        "subscriptions": null },
      "limits": { "timeout_ms": 20000, "memory_mb": 64 }, "binding_schema": null, "status": "valid", "problems": [],
      "audience_definition": null,
      "config": {
        "declared": [ { "key": "token", "label": "API token", "secret": true, "required": true,
                        "help": "Settings, then API, then a new token.", "variable": "FAKE_TOKEN",
                        "destination_key": null, "values": null, "value": null },
                      { "key": "url", "label": "API address", "secret": false, "required": false, "help": null,
                        "variable": null, "destination_key": null, "values": null, "value": null },
                      { "key": "create_contacts", "label": "Create missing contacts", "secret": false,
                        "required": false, "help": null, "variable": null, "destination_key": null,
                        "values": ["true", "false"], "value": "true" } ],
        "set": ["create_contacts", "url"], "variables": ["FAKE_TOKEN"], "missing": [] } } ],
  "last_reload": { "at": "2026-09-14T12:00:00.000Z", "source": "reload", "activated": true,
                   "candidates": [ { "directory": "fake-provider", "id": "fake-provider", "status": "valid", "problems": [] } ],
                   "routes": [], "subscriptions": [] },
  "activated": true
}
```

`last_reload.routes` lists the routes that load refused, each named the way it is written — `Routes:Default`,
`Routes:Operations:<operation>`, `campaign:<cmp_…>/routes/<operation>` or `…/routes/default` — with its code and
message, so it is empty when the load activated; a search the load's routes would have left without its account is
named `campaign:<cmp_…>/searches/<wi_…>`, under `route_orphans_search`, and a send still held for a later moment
`campaign:<cmp_…>/sends/<wi_…>`, under `route_orphans_send` ([routing](routing.md) §6). The routes a load froze are not listed there: `routing_snapshot_id`
names the snapshot they are in, and the activation journals them in `plugins_reloaded` (below).
`last_reload.subscriptions` is the same for the order of each journal kind's subscribers (§16): each refusal is named by
its setting, `Subscriptions:Order:<kind>[<index>]`, with its code and message. `capabilities.subscriptions` is the kinds
a plugin declares against the kinds it is granted, `null` when it declares none. `capabilities.files`, there only where
the manifest asks to write, is `{ "append": true, "granted": ["<directory>"] }`, each directory as the person wrote it.

`config` says the plugin's settings by name, and a value only as one of the manifest's own words. `declared` is the
manifest's `config` (§3) in its order, each setting as written, and null where the manifest has no section. A setting
that lists `values` says in `value` which of them the key the plugin will read holds, spelled as the manifest spells it;
a text that equals none of them exactly, whoever wrote it, is said as none, so the key is in `set` and `value` is null.
A setting that lists no `values`, a secret among them, always has a null `value`. `set` names every key under
`Plugins:Config:<id>` that held text at the load, declared or written by hand, as the settings in force spell it and
sorted without regard to case; a key a `JASON_Plugins__Config__<id>__<key>` variable gives is in force, so it is set.
`variables` names the settings' variables that the plugin is granted, `*` included, and that held text in the runtime's
environment at the load; only that each is there is said. `missing` names the keys of the required settings that the
plugin will read and that neither gives it, in the manifest's order, and is null where `declared` is. A plugin named as
a notification channel with a binding whose `destination` is text that the binding's own `destination` property admits,
and that gives no key holding `__` or `:`, reads a setting that has a `destination_key` by its template with that name
in place, and nothing stands in for that key; every other setting, and every setting where the name is refused, is read
by its own key, which its variable in `variables` also gives, so no key is ever named that no setting admits; a
setting's `value` is read from that same key. What a plugin misses and which
text it holds are worked out at each answer from the load and the channel's binding in force, so a channel named again
is answered without a reload, a value written by hand or a variable given is said after the next one, and a value
`jason plugin set-config` gives is said in its own answer. `plugin.reload`, `plugin.grant`, `plugin.revoke`,
`plugin.set_config`, `plugin.unset_config` and `plugin.validate` answer the same `config`.

**Giving a setting its value.** `jason plugin set-config <id> <key>` gives one setting the plugin's manifest declares its
value, and `jason plugin unset-config <id> <key>` takes it out, the sections it leaves empty with it. The value is read
from standard input, the whole of it less one final line break, and never from the command line, where a shell's
history and the machine's list of processes would keep it; at a terminal the verb asks for it and reads it without
showing it. In a terminal whose input is not the console, such as mintty without a pseudo console or `ssh` without `-t`,
the verb cannot hide what is typed and asks nothing: pipe the value in, as the second line below does, or use another
terminal. A word after the key is refused as a usage error before anything is asked or sent, and the refusal repeats no
word of the command line, since that word may be the value:

```sh
jason plugin set-config fake-provider token --actor human:<Name>
printf '%s' 'https://api.example.com/v2' | jason plugin set-config fake-provider url --actor human:<Name>
jason plugin unset-config fake-provider url --actor human:<Name>
```

Both name a person with `--actor human:<Name>`, write the one key under `Plugins:Config:<id>` through the runtime's one
writer of the settings file, which keeps every other byte of it, and run the reload in the same act, so what they change
is in force when they answer; a reload that refuses puts the file back as it was, and the refusal says so. The key is
read in the two steps above, without regard to case, and the file keeps the spelling it already holds: the setting's own
key, or the key a template makes for a destination the binding admits, `sales_token` under `{destination}_token`. The
verb is stricter than the file, on purpose: a key no setting declares is refused with `config_key_undeclared` and nothing
is written, where the same key written by hand still reaches the plugin, and the refusal names the keys the manifest
declares. A value is at most 4,000 characters, holds no control character, a line break or a tab among them, and no half
of a surrogate pair, does not begin or end with white space, and is one of the setting's `values` exactly where it lists
them; each is refused with `validation_failed` naming the rule it breaks, never the text. A setting a
`JASON_Plugins__Config__<id>__<key>` variable gives is refused with `setting_shadowed`, since the file's value is not the
one in force. A value the settings already hold, and the unset of a key that holds none, write nothing and answer with
`activated` false. Each change is journaled as `plugin_config_updated`: the plugin, the setting its manifest declares,
whether a destination shaped the key written, and whether a value was held before and after, as the reload froze them;
never the value, its size or its hash, and never the key a destination shaped, which holds a person's word. The answer
is the plugins' list, which names keys and never a value, and nothing the CLI prints holds the value. Work already running
keeps what it was started with. From inside a run both are refused with `decided_inside_a_run`.

Your own AI can write, load and grant a plugin for you: choose Open in › Change Jason itself in the desktop, or run `jason session open --setup`; [Changing Jason](customising.md) says what it does and when each change takes effect.

### Two kinds of problem

**Package problems** — anything about the files: YAML, fields, ids, versions, contracts, operations,
the entry module, capability declarations, size, readability. One of these in **any** candidate
rejects the whole reload: the previous snapshot stays active, `plugin reload` answers
`409 plugin_reload_rejected` (`retryable: false`) with one detail per problem and exits 1, and
`plugin list` keeps showing the old snapshot with `"activated": false` on the root and the same
problems under `last_reload`. A `settings.json` the reload cannot read rejects it as well, with a
`settings_file_unreadable` detail in the 409 (§9), and so does a `Plugins` section of the settings file that fails
its validator (`plugins_settings_invalid`). A directory in a `Files` grant that may not stand (§9) rejects it the same
way, `grant_path_refused` at `grants.files[i]`: the mistake is in the settings, and a load that froze it would open a
place no plugin may write in.

At the first load there is no previous snapshot to keep, so the same rule empties the registry: one
bad package leaves every other package unloaded until it is fixed, and the startup report names it
with its problems rather than passing over it in silence. `jason status` tells the two apart by how
many plugins are active, and is not ready in either: the package is still there for the next start to
refuse. A set that loads is a set that was read
whole — the alternative is a runtime that quietly runs with one plugin missing.

**Environmental problems** — `executable_missing`, `executable_not_runnable`,
`executable_incompatible`, `executable_version_check_failed`, and at a start only `probe_timed_out`
— are about the machine rather than the package. They make that one plugin `status: unavailable`
with its problems listed, and change nothing else: the set still activates and the other plugins
stay usable. An autostarted runtime sees a different search path than a shell does, and one
uninstalled vendor tool must not empty the registry. Only the entries of the search path that are full
paths are searched: an empty entry, `.` or a relative folder names wherever the runtime happens to stand, and a
program found only there is `executable_missing`. A missing program's message and an
`executable_incompatible` one end on the repair in the runtime's own words, naming no package manager: for a program
older than `min_version` it is "Install '<name>' <min_version> or later where the runtime can see it and run
`jason plugin reload`." `probe_timed_out` is a binding pattern that did
not finish its load-time probe on either of a start's two loads (below); a live reload refuses such
a package as `field_invalid` instead.

A problem's `path` is the place inside the manifest — `kind`, `capabilities.http.hosts[1]`,
`capabilities.exec.executables[0].name` — or `(root)` when the document is not a mapping,
`plugin.yaml#<line>:<col>` for a YAML syntax error, `plugin.yaml` for `manifest_missing`, `(package)`
for a package-level problem, `grants.http[0]` for a grant warning. In the 409 details and in
`--human` output the file is named exactly once: `fake-provider/plugin.yaml#kind`.

### At startup, and the journal

The load at startup follows exactly the same path. If the candidate set has a package problem the
runtime **still starts**, with an empty active snapshot and the diagnostics on record — a broken
plugin must never stand between you and your campaigns, and an empty registry is honest rather than
half-working. One case is loaded once more first: when the only thing wrong is a binding pattern
whose load-time probe timed out twice (reported as `field_invalid`, naming `pattern_timed_out`), or
a route set held back only by bindings no pattern could finish measuring, the
start builds the whole load again on the now warm engine, because a cold engine on a busy machine is
not yet a fault in the package. A package whose probe still cannot finish on that second load loads
`unavailable` with `probe_timed_out`, and the rest of the load stands: its routes are kept with
their bindings unmeasured, and work on them ends `plugin_unavailable` until a reload measures them.
A start and a reload differ here on purpose: at a start nobody is there to send the load again, and
a busy machine is not the package's fault; at a reload the engine is warm and an operator is there,
so the package is refused as `field_invalid` and the previous snapshot is kept. A live `jason plugin
reload` is not repeated. `jason runtime status --human` says which of the two it is:

```text
Plugins:    1 active | snapshot snp_01J4… | loaded 2026-09-14 12:00:00 UTC
Plugins:    none active | last reload rejected
```

An **activated** load writes one global journal entry of the reserved kind `plugins_reloaded`
carrying the snapshot id, its source, `{id, version, digest, status, subscriptions}` per plugin —
`subscriptions` being how many journal kinds the plugin is granted — the routes it froze as
`{snapshot_id, global_default, override_count, campaign_route_count}`, and the chains it froze as
`subscriptions: {kind_count, subscriber_count}`: how many kinds some plugin handles, and how many
plugins handle at least one. The line counts and names no kind and no order; `plugin.list` says
which. Actor `system` for the load at startup, the request's actor and reason for a reload. A
**rejected** load writes none; it is visible in the log and in `last_reload`. `journal.append`
refuses the kind, so nothing but a real activation can write one.

## 5. Writing `invoke`

`main.js` is an ES module. The entry is the named export the manifest asks for (`invoke` by default),
falling back to the module's `default` export; if neither is callable the invocation fails
`permanent` with `entry_function_missing`.

```js
import { helper } from "./modules/helper.js";

export function invoke(operation, input, context) {
  switch (operation) {
    case "echo.run":
      return { result: { echo: input, helped: helper(input.value) } };

    case "list_membership.add": {
      const contact = input.contacts[0];
      const answer = host.exec({ executable: "reply", args: ["list", "add", "--json"], stdin: JSON.stringify(input.args) });
      if (answer.exit_code !== 0) {
        // Not every non-zero exit is the same not-knowing. A program that never started (`-1`) or that
        // refused the call before doing anything (2 here — your provider's own convention) cannot have
        // acted, so that is `permanent`. A timeout, or an exit once the call was under way, may have
        // acted: that is what `ambiguous` means, and the contract's recovery read is how the next attempt
        // finds out (§7).
        const acted = answer.timed_out || (answer.exit_code !== -1 && answer.exit_code !== 2);
        throw host.fail({
          class: acted ? "ambiguous" : "permanent",
          code: acted ? "provider_answer_lost" : "provider_call_failed",
          message: answer.stderr.slice(0, 500),
        });
      }

      const added = JSON.parse(answer.stdout);
      return {
        result: { items: [{ contact_id: contact.id, status: added.status, external_ids: { contact: added.id } }] },
        external_ids: { contact: added.id },
      };
    }

    default:
      // Unreachable by construction, not a pattern: the runtime invokes only the operations the manifest lists,
      // and each has its case above. A code no operation declares is refused as result_invalid (section 8).
      throw host.fail({ class: "validation", code: "unknown_operation", message: "unknown operation " + operation });
  }
}
```

**The return contract.** `invoke` returns `{ result, external_ids?, external_id_origins? }`, or a Promise of
it. `result` is any JSON value up to 1 MiB (`result_too_large` above that); `external_ids` is an object of at most
64 string values of at most 256 characters, keyed by the **provider's** own names, which travel
verbatim. Because an identifier is later printed to a person exactly as you returned it, a value
carrying a control character — a newline, an escape sequence — is refused the way an undeclared kind
is, and is never written down. Anything else — a bare value, `undefined`, an array, an object without
`result` — fails `permanent` with `bad_return`. `external_id_origins` is optional, on the success answer only: every
key of it is a key of `external_ids` in the same answer, spelled exactly, and every value is exactly `"found"` — the
provider held the entity before the call — or `"created"` — the call created it; anything else fails `permanent` with
`bad_return`, the same rule a malformed `external_ids` has. An optional key added to the success answer is additive,
so the protocol stays at version 1.

**Failing.** `throw host.fail({ class, code, message, details?, external_ids?, block? })` is the only way to
report a business failure with its class. Anything else thrown fails `permanent` with
`plugin_exception`, keeping the message and the JavaScript stack in `details.stack`. **Know where
`details` ends up**: for a provider operation it is flattened into the attempt's free-text `trace`,
and it is stripped from the work item's `last_error` entirely — so put what a person needs to act on
in `message`, and treat `details` as something a developer reads from the attempt rather than as
structure anything will parse. The class is a
judgement only you can make, and `ambiguous` is the expensive one — it ends the work item and waits
for a person (§8), so spend it only where the effect really may have landed. In the snippet above
`provider_answer_lost` is a code every published contract declares; `provider_call_failed` is
that plugin's own word for a call that never became work, and a contract expecting it would list it
among its `failure_codes` (§7).

**Promises.** `async function invoke` works: the host drains the job queue and unwraps the promise
within the budget. The eight `host.*` functions are synchronous — they block until the program or the
request finishes — so there is nothing to `await` on them, nor on `host.call`.

**Modules.** Only relative specifiers ending in `.js` or `.mjs`, only inside the package: `./x.js`,
`../shared/y.mjs`. A bare specifier (`lodash`), an absolute path, a URL, a `.json` import or a path
resolving outside the package root is refused with `module_not_allowed`; at most 256 modules per
invocation, each at most 1 MiB. **There is no `console`, no `require`, no `fetch`, no filesystem and
no CLR**; `eval` and `new Function` do not compile. Everything a plugin can reach is on `host`, and the one thing it can
do to a file is add a line, with `host.appendLine`, in a directory a person granted.

**`context`** is the third argument:

```json
{ "invocation_id": "pin_01J4…", "correlation_id": "att_01J4…",
  "attempt_id": null, "attempt_number": null,
  "work_item_id": null, "campaign_id": null, "binding": null, "timeout_ms": 20000, "deadline": "2026-09-14T12:00:20.000Z",
  "plugin": { "id": "fake-provider", "version": "1.0.0" }, "runtime_version": "0.1.0" }
```

`binding` is the caller's non-secret note to the plugin, in the shape the manifest's `binding` schema
declares (§3 and §7), or `null` when the route carries none, at most 64 KiB; `attempt_id`,
`attempt_number`, `work_item_id` and `campaign_id` are filled once provider operations are routed —
`attempt_number` is what tells a plugin it is being repeated. `unsettled_since` is there only on a later attempt of a
provider operation after one that may have acted: the moment the earliest such attempt of the work item was claimed, in
UTC. It is absent where none did; read absent and `null` alike. An attempt may have acted when it ended `ambiguous`, whether you said so or no answer of the protocol
came back; any other answer of yours settled it. `unsettled_reference` is there beside it where such an attempt returned
the work item's own `send` identifier: the reference the latest one returned. It is absent where none did; read absent
and `null` alike. No secret is ever in `context`.

## 6. The Host SDK

`host` is a plain JavaScript object with exactly eight read-only functions, closed to extension, and a ninth,
`host.call`, only where the invocation carries a door to the Runtime API. It is not a wrapped CLR instance, so there
is no member surface beyond those functions and no type to walk back into the host program. `host.exec`, `host.http` and
`host.fail` take **one options object** and refuse an unknown key with a `TypeError` you can catch: `timeoutMs` next to
`timeout_ms` would otherwise make a capped call look uncapped. A key whose value is `undefined` counts as absent. The others
take the arguments their sections show.

Calling a capability the user did not grant is **not** a catchable error: the whole invocation fails
`permanent` with `capability_not_granted` and `details: { capability, requested }`, because a plugin
must not be able to probe its grants and quietly fall back to something else.
`host.call` refuses the same way, with `details: { capability: "api", operation }`.

### `host.exec`

```js
const answer = host.exec({ executable: "reply", args: ["--version"], stdin: null, timeout_ms: 5000, env: { LANG: "C" } });
// → { exit_code: 0, stdout: "…", stderr: "", truncated: { stdout: false, stderr: false }, timed_out: false, duration_ms: 42 }
```

`executable` is a **name** from the granted list, started at the path the runtime resolved at reload.
There is no path lookup in the child, absolute paths are not accepted, and nothing is ever handed to
a shell: arguments go through an argument array, one at a time. A name that is not granted — or any
name containing `/`, `\` or `:` — fails with `executable_not_allowed`.

A name may resolve to a program **plus leading arguments** — on Windows, where npm installed the CLI
as a cmd shim that names an entry script, that is `node.exe` and the script (§13); a shim that names an
executable the package ships resolves to that executable with no leading arguments. Those arguments are the
runtime's: they go ahead of everything in `args`, a plugin can neither see nor set them, and they are
not counted against the `args` cap, because a limit should not depend on how a vendor packaged its
CLI. They travel in the envelope as the grant's `launch` and are recorded on the `exec` line, so what
was actually started is on the record rather than inferred from the name.

| Key | Rule |
|---|---|
| `executable` | required string, at most 256 characters, a granted name |
| `args` | at most 256 strings, at most 1 MiB together |
| `stdin` | string of at most 1 MiB, written as UTF-8 without a byte-order mark, then closed |
| `timeout_ms` | 1 .. the invocation's `timeout_ms`, then clamped to what is left of the budget; default: what is left, less the kill grace |
| `env` | at most 32 entries, names `^[A-Za-z_][A-Za-z0-9_]*$`, never `JASON_*` and never a loader or interpreter hook, values at most 4096 bytes, for this child only |

The child's working directory is the invocation directory, and it inherits the plugin host's own
environment — the base set below plus the granted variables — with `env` added on top. A name that
decides what a program loads is refused with a `TypeError` at the call, whose message names the rule
as `exec_env_not_allowed`: `LD_*`, `DYLD_*`, `COMPlus_*`,
`CORECLR_*`, `DOTNET_STARTUP_HOOKS`, `DOTNET_ROOT`, `NODE_OPTIONS`, `NODE_PATH`, `PYTHONPATH`,
`PYTHONSTARTUP`, `RUBYOPT`, `PERL5OPT`, `JAVA_TOOL_OPTIONS`, `CLASSPATH`, `PATH`, `PATHEXT`,
`COMSPEC` and `SHELL` among them. Ordinary variables of the same runtimes — `NODE_ENV`,
`DOTNET_NOLOGO`, `PYTHONUNBUFFERED` — are yours to set. `stdout` and
`stderr` are read as UTF-8 and captured up to `Plugins:Exec:OutputBytes` (4 MiB) each, the first bytes
kept and the crossing flagged in `truncated`. UTF-8 is the rule on every platform, whatever the console's
code page — what a node program reads and writes on a pipe — so a name or a message outside ASCII reaches
the program as it was written. A call's **kill grace** is the smaller of 5 s and half of what is
left of the budget when the call is made — with 20 s left, a call without `timeout_ms` runs for 15 s
and keeps a grace of 5 s; with 4 s left, 2 s and 2 s. Kept back from a call that asked for no timeout,
it means the plugin is told its program timed out while it still has time to answer for itself. On a
timeout the whole process tree is killed and the call **returns** with `timed_out: true` rather than
throwing — the plugin decides what that means, usually `ambiguous`. The grace bounds everything the
host waits for once the program has ended — the killed program going, and the reading of the output
however the program ended: a program may leave a helper running that inherited its pipes, an exit of
its own accord says nothing about what it left behind, and the call comes back with whatever was
captured rather than waiting for a handle the program it ran no longer holds. A killed program that is
not seen to end within the grace is said once, as an `exec_kill_unconfirmed` line with its process id
and the grace in milliseconds, and the call still returns `timed_out: true`; a read that ran out after
the program was seen to end is not a kill that failed, and says nothing. A kill that is itself slow
does not hold the call past its grace, and the host does not exit before a kill it started has ended:
one still running at the invocation's deadline is said once, as an `exec_kill_unfinished` line with
its process id and the deadline, and the host goes on waiting; should the runtime's own kill come
first, it ends the host with the program, and the invocation ends `plugin_timeout` rather than with
your answer. A granted program that will not start at all is an answer too: `exit_code: -1` with the
reason in `stderr`, and an `exec_launch_failed` line on stderr. At most `Plugins:Exec:MaxCalls` (64)
calls per invocation; the next fails `exec_limit`. Every call is logged as one `exec` line:
executable, what the runtime resolved that name to (`launch`), arguments, exit code, duration, timed
out, truncated.

### `host.http`

```js
const response = host.http({ method: "POST", url: "https://api.example.com/v1/contacts",
                             headers: { "Content-Type": "application/json", Authorization: "Bearer " + host.env("FAKE_TOKEN") },
                             body: JSON.stringify(input), timeout_ms: 10000 });
// → { status: 201, headers: { "content-type": "application/json" }, body: "…", truncated: false, duration_ms: 118 }
```

| Rule | Code when broken |
|---|---|
| `method` is `GET` or `POST` | `http_method_not_allowed` |
| `url` is absolute, at most 4096 characters | a `TypeError` |
| the scheme is `https`, or `http` only to `localhost`, `127.0.0.1` or `::1` | `http_scheme_not_allowed` |
| the host — with its port when it is not the scheme's default — is in the **granted** hosts, compared case-insensitively, no wildcards | `http_host_not_allowed` |
| `headers`: at most 32 entries, values at most 8 KiB; `Host`, `Content-Length`, `Transfer-Encoding` and `Connection` belong to the connection | `http_header_not_allowed` |
| `body` is a string of at most `Plugins:Http:RequestBytes` (1 MiB) | `http_limit` |
| at most `Plugins:Http:MaxCalls` (64) requests per invocation | `http_limit` |

The URL is parsed **before** the grant check, so a malformed URL is a `TypeError` whether or not the
capability was granted. `timeout_ms` accepts 1 .. the invocation's `timeout_ms`, defaults to
`Plugins:Http:TimeoutMs` (30 000) and is clamped to the remaining budget. The response body is read
as UTF-8 text up to `Plugins:Http:ResponseBytes` (4 MiB) with `truncated` flagged; header names come
back lowercased.

**Redirects are never followed** — a 3xx is returned to the plugin, and a plugin that wants to follow
it issues a new request that passes the same allowlist, which makes "no cross-host redirects" true by
construction. No cookies. The only header the host adds is `User-Agent: jason-plugin-host/<version>`;
no credential is ever injected. A request that never completed comes back as
`{ status: 0, body: "", error: "<why>" }` rather than throwing, with an `http_failed` line on stderr.
Each request is logged as an `http` line with method, scheme, host, path, status and duration — never
the query string, never headers, never bodies.

### `host.env`

```js
const token = host.env("FAKE_TOKEN");   // a string, or undefined
```

The value of a variable that is **both** declared in the manifest and granted by the user, read from
the child's own environment. Anything else — an undeclared name, a declared but ungranted one, a
`JASON_*` name whatever a grant says — is `undefined`, and the attempt is written to stderr as an
`env_probe` line naming the variable and never a value, so a plugin probing for what it was not given
is visible. A variable's value never travels in the envelope; it reaches the child by name.

### `host.config`

```js
const url = host.config("url");   // a string, or null
```

What the person set for this plugin under `Plugins:Config:<id>` in `~/.jason/config/settings.json`, with
`jason plugin set-config` or by hand, as the last load froze it:

```json
{ "Plugins": { "Config": { "fake-provider": { "url": "https://api.example.com/v2", "token": "a-token-of-yours" } } } }
```

No grant admits it: it is a value channel and opens nothing. A host, a program or a variable it names is reached only by
a grant (§9). Your manifest declares the keys your code reads under `config` (§3), so that `jason plugin list` says which
are set and which are missing; declaring a key gives it no value, and a key the person writes that no setting declares
still reaches your code. There are no defaults and no types: a key the section does not hold is `null`, an optional
setting's ordinary answer, so nothing is recorded for it, and a default is your own code's.

**A value is text.** A section is a flat map from a key to a string. `host.config` hands back what the settings hold,
so a token of digits arrives as written, a number as its text, and a boolean as the text the settings keep for it: `true`
in the settings file arrives as `"True"`, and a `JASON_*` variable's text as it was written. A plugin that wants a number
parses its text. A key is matched as a configuration key is, without
regard to case. A key with children, a nested object or a list, is refused by its path, and so is a key or a plugin's id
of digits alone, because the settings cannot tell one from a list's index: a start fails, saying where, a live edit keeps
the last good settings, and a reload keeps the previous snapshot. A value left `null` or `{}` holds nothing and answers
`null`. An empty list arrives as the empty text, and a key written with a colon is read as a key with children and
refused like one.

**A load freezes it**, as it freezes a grant: `jason plugin set-config` and `jason plugin unset-config` write the file and
run that load in the same act, so what they change is in force when they answer, and a change made by hand takes effect
at the next `jason plugin reload`. A section for
a plugin that is not installed is handed to nothing, and its shape is checked like any other, so a person may configure a
package before installing it. This is settings, read by the runtime for the plugin; it is never a named preference, which
is what a person states about the client ([`docs/projects.md`](projects.md) §7).

**A value is a secret of the invocation.** It reaches the child on stdin and no other place of the child's: never its
environment, its argv or a file of its working directory; and no answer holds a value a person typed. The host masks each value wherever it writes, a failure's message and details
included, and the runtime masks them in the stderr it copies. No value is in the log, the journal, an attempt, the
provenance, `jason plugin list`, which names the keys that hold one and says a value only as one of the texts its
manifest lists under `values`, the `plugins_reloaded` line, or the `plugin_config_updated` line a setting given a value or
taken out writes, which names the setting your manifest declares and never the key a destination shaped. Among what a
`jason doctor` bundle never carries, its help and the bundle list a plugin's configuration: `Plugins:Config` of the
settings file, and a `JASON_` variable that sets it, travel under no flag, keys and values; the journal names the
declared setting a person set or unset, never its value and never a key a destination shaped; a channel's failure text
travels under `--include-journal`, as the list already says. The bundle marks the section's place as withheld. Two limits
are yours to know. A value under 8 characters is not masked, since
masking text that short would mangle ordinary words. And a successful result is not masked at all: what you return is
yours to keep clean, so returning a configured value is a conformance failure of your plugin, not something the host
catches.

**Keep a secret out of `settings.json`.** A value under `Plugins:Config` there is in a file a command of the desktop's
Codex chat can read, on every system, as any program you run can ([desktop.md](desktop.md)). Give a secret as a variable
of the runtime's environment instead, `JASON_Plugins__Config__<id>__<field>`: that keeps it out of `settings.json` and
out of the environment of a chat turn and of an AI role's agent. It does not keep it out of the place where you set the
variable: a shell profile, a launchd or a systemd unit is a file a Codex command can read on macOS and Linux, and on
Linux the runtime process's environment (`/proc/<pid>/environ`) is readable by your account. `jason plugin set-config`
writes `settings.json`, and refuses a setting such a variable gives, which the variable would go on overriding.

### `host.log`

```js
host.log("info", "enrolled the contact", { contact: created.id });
```

`level` is `debug`, `info`, `warn` or `error`; `message` is a string; `data` is any JSON. One JSON
line on stderr. Before anything is written, every granted variable's value of at least 8 characters
is replaced by `[redacted]` in both the message and the serialised data. The message keeps its first
4096 characters and `data` its first `Plugins:Invoker:LogLineBytes` (16 KiB), with `"truncated": true`
on the line; after `Plugins:Invoker:StderrBytes` (4 MiB) in one invocation, a final `log_truncated`
line is written and the log goes silent.

### `host.channelKey`

```js
const key = host.channelKey("linkedin", held);   // "https://www.linkedin.com/in/marta-example", or null
```

The value the runtime's contacts, its do-not-contact register and its claim compare for a value on a channel: the
runtime's own key, by the very function the runtime calls, or `null` where the runtime would store none. Compare a
provider's spelling of an address with the one the runtime stored through it, and you compare as the register does,
never by a copy of the rule that could come to differ. The channel's name is read as the runtime reads one, so
`LinkedIn` and `linkedin` key alike; an email address is keyed in lower case and without the invisible characters
pasted along with it, a zero-width space say, but for a joiner between two characters outside ASCII; a channel without
a rule of its own keys a value as its text trimmed. The input bound is the stored value's, 500 characters after
trimming: anything longer is `null`. Both arguments must be strings,
or it is a `TypeError`. It is a pure function — no grant, no budget, nothing written to stderr — and a runtime older
than 0.13.0 has no such function.

### `host.appendLine`

```js
host.appendLine("/srv/lines/acme.jsonl", JSON.stringify(record));
```

Adds one line to a file directly in a directory a person granted (§9), and returns nothing. It is the only way a plugin
writes a file. `path` is the granted directory, as the person wrote it or as it resolved at the load, and a file name;
`text` is the line, written as UTF-8 with no byte order mark and a line feed added. Nothing in it is masked, because a
line is data, as a request's body is. The file is made when it is not there, the granted directory with it if need be,
and it is never truncated, renamed or deleted. The line is on the disk before the call returns. Both arguments must be
strings, or it is a `TypeError`.

A file name starts with a letter or a digit and goes on in letters, digits, `.`, `-` and `_`, at most 100 of them, with
no dot last. `CON`, `NUL`, `PRN`, `AUX`, `COM1` to `COM9` and `LPT1` to `LPT9`, with or without an extension, are refused
on every platform, although only Windows keeps them for its devices, so a package behaves the same everywhere.

| What holds | Otherwise | How |
|---|---|---|
| the plugin was granted a directory | `capability_not_granted`, `details: { capability: "files" }` | ends the invocation |
| the path names a granted directory and a well-formed name | `file_path_not_allowed` | ends the invocation |
| the text holds no line break | `file_line_multiline` | ends the invocation |
| the line, with its line feed, is at most `Plugins:Files:LineBytes` (1 MiB) in UTF-8 | `file_line_too_large`, `details: { limit: "files.line_bytes", max }` | ends the invocation |
| at most `Plugins:Files:MaxCalls` (64) lines per invocation | `file_limit`, `details: { limit: "files.max_calls", max }` | ends the invocation |
| the disk took the line | `file_write_failed`, `transient`, `details: { file }` | a failure you can catch |

Whatever breaks a rule is `permanent` and ends the invocation like a capability that was not granted, because no plugin
code can make it right. A directory, a named pipe or a link where the file should be is `file_path_not_allowed`, and so
is a directory that a link moved since the load, until a reload freezes where it leads now. Only what the disk did is
yours to catch: `file_write_failed` is the failure `host.fail` builds, with `name` `JasonFailure`, so a plugin with
another place to report to can go on and report there, and end on a word of its own with `host.fail`. One that does not
catch it, or throws it on as it came, ends as §8 says.

**One open per line.** A subscription runs one chain per kind, so several hosts may write one file at the same moment.
Each line takes its own open, which keeps every other writer out for as long as the line takes. A reader that takes no
lock, as `tail -f` and a log shipper do, is not in the way, nor is one that closes between reads, as PowerShell's
`Get-Content -Wait` does; on Linux and macOS a .NET program that keeps the file open holds a shared lock for as long as
it does, and an append then waits up to ten seconds and fails `file_write_failed`. Measured with four processes: any
wider sharing loses lines. A file other writers hold is waited for while they are appending to it, until ten seconds
pass in which nobody appended, and never past what is left of the invocation less the time kept for the plugin to answer:
a second, or half of what is left when that is less than two seconds; past that the call is `file_write_failed`. A
holder that keeps the file open and writes nothing fails the append at ten seconds. Grant a directory on a local disk:
a file system without `flock` locks nothing and says nothing. On Linux and macOS the exclusion holds against writers
that take the lock: a shell's `>>` takes none and can interleave.

**A refused line comes off.** Whatever of a line the disk took before it refused the rest is cut away while the open is held,
so the next line starts where this one did. What a killed process left cannot be: after a kill a reader drops a line without
a line feed, and one a later line has joined does not parse.

A line that passed the rules counts as a call that may have acted, so a timeout after one is `ambiguous` (§8), and the
outcome's diagnostics count them as `file_calls`. On stderr each line is an `append`
record and each failure an `append_failed` one, with `file` and `bytes`. The name is all that is said of the path:
neither these records nor any message or detail carries the directory, which is a person's, and which, set through
`Plugins:Config`, would read as a mask. A runtime older than 0.32.0 has no such function.

### `host.fail`

```js
throw host.fail({ class: "transient", code: "rate_limited", message: "429 from the provider",
                  details: { retry_after: 30 }, external_ids: { contact: "r_123" } });
```

`class` is one of `transient`, `permanent`, `validation`, `ambiguous`, `blocked`. `code` is your own vocabulary,
lower snake_case, at most 64 characters; `message` at most 2000 characters; `details` any JSON, which
`host.fail` refuses with a `TypeError` over 64 KiB and the host drops to `null` if it is over the cap
when the thrown failure is read back — losing the details is better than losing the failure.
`external_ids` follows the same rule as on a success. The function returns an ordinary JavaScript
`Error` for you to throw, so the failure travels the language's own way: out through `finally`
blocks, and out of a rejected promise. The message, the details and the block are redacted on the way out,
the same way a log line is.

`block` goes with the class `blocked` and with no other: the class without a block, or a block beside another class,
is a `TypeError`, and so is a block that is not an object or is over 8 KiB. It says what the provider refused this call
for — the account or one sender, on the channel the call was asked to send on or on every channel, the reason, where
a person clears it, and when it clears by itself if the provider says — in the fields the
[provider block](contracts/block/provider_block.md) publishes; the runtime holds it to that page when it records
the failure, not here (§8). A host from 0.18.0 accepts `block`; an older host answers
`host.fail`'s `block` with a `TypeError`, which ends the invocation `plugin_exception`, `permanent`. That is a refusal
the plugin can see, never a block mistaken for something else.

```js
throw host.fail({ class: "blocked", code: "provider_blocked", message: "the account is out of credits",
                  block: { scope: "account", reason: "billing", link: "https://provider.example/billing" } });
```

### `host.call`

```js
const page = host.call("campaign.list", { limit: 20 });           // the API's answer, as an object
host.call("journal.append", { campaign_id: id, kind: "forwarder_sent", new: { to: "crm" } });
```

One Runtime API operation, made by the host through the **door** an invocation may carry. A door is opened by the
runtime for one invocation about one journal line, and only for a plugin granted at least one Runtime API family
(§9); an invocation without one has no `host.call` at all. The first argument is the operation's name as the API
publishes it, the second an object of its arguments, or nothing. What comes back is the API's answer exactly as
`POST /v1/<operation>` returns it.

The host speaks for the handler, and says who and why: every call carries the actor `{ type: "plugin", id: <this
plugin's id> }` and the reason `journal <line id>`, so the journal names the plugin that acted and the line it acted
on. `actor` or `reason` among the arguments is a `TypeError`; they are the host's to set. The API accepts the actor
`plugin` from that plugin's own door and from no other caller.

| Rule | Code when broken |
|---|---|
| the operation is one the door opens: in the families the person granted, and never one no grant opens (§9) | `capability_not_granted`, not catchable |
| the second argument is an object; `actor` and `reason` are not in it | a `TypeError` |
| the request is at most 1 MiB | `api_limit` |
| at most 100 calls per invocation | `api_limit` |

An operation outside the door ends the invocation `permanent` before anything leaves the process, like an exec, http
or env refusal; the API refuses it again with `403 operation_not_granted`. Every call is bounded by the smaller of 30
seconds and what remains of the invocation, and reads at most 1 MiB of answer. The bounds are the protocol's own,
not settings. A call that fails otherwise throws an error you can catch, with `class`, `code`, `message`, `details`
(`operation`, the HTTP `status` where one came) and `retryable`:

| Code | Class | Means |
|---|---|---|
| an API error code, such as `not_found` | `transient` where the API said `retryable`, else `permanent` | the API refused the call; its own `details` are under `details.details` |
| `runtime_unreachable` | `transient`, `retryable` | nothing accepted the connection, so the request never left |
| `runtime_answer_lost` | `ambiguous` | the connection broke after the request left; the call may have acted |
| `runtime_timeout` | `ambiguous` | no answer within the call's bound; the call may have acted |
| `response_too_large` | `permanent` | the answer is over 1 MiB; the call may have acted |
| `runtime_answer_invalid` | `permanent` | what came back is not the Runtime API's answer or its error |

A call that runs out with the invocation itself ends the invocation `plugin_timeout`, as any other host call does.
Every call is said on stderr as one `api` line, with the operation, the status and the duration, or as one
`api_failed` line where no answer came; the capability is never written there or anywhere else the host writes.

### The environment a child sees

The plugin-host process — and therefore every program `host.exec` starts — is given an environment
**built from nothing**, not inherited. Copied when present in the runtime's own environment:

- always: `PATH`, `DOTNET_ROOT`, `HTTP_PROXY`, `HTTPS_PROXY`, `NO_PROXY`, `http_proxy`,
  `https_proxy`, `no_proxy`;
- on Windows: `PATHEXT`, `SystemRoot`, `SystemDrive`, `windir`, `ComSpec`, `TEMP`, `TMP`,
  `USERPROFILE`, `HOMEDRIVE`, `HOMEPATH`, `APPDATA`, `LOCALAPPDATA`, `ProgramData`, `ProgramFiles`,
  `ProgramFiles(x86)`, `ProgramW6432`, `NUMBER_OF_PROCESSORS`, `PROCESSOR_ARCHITECTURE`, `OS`,
  `USERNAME`;
- on everything else: `HOME`, `XDG_CONFIG_HOME`, `TMPDIR`, `TZ`, `LANG`, `LC_ALL`, `LC_CTYPE`, `USER`,
  `LOGNAME`, `SHELL`, `TERM`;
- plus the granted `env` variables, by name.

Never anything else, and **never a `JASON_*` variable** — not even `JASON_DATA_DIR`. A plugin that
dumps its own environment learns nothing about the runtime that started it, and cannot locate the
database.

## 7. Implementing a canonical operation

A **canonical operation** is one unit of SDR work named in the practitioner's language, with no vendor
in the name: `campaign.get`, `list_membership.add`, `campaign.enroll`. Each one is published as a
single machine-readable document under [`docs/contracts/operations/`](contracts/operations), and that
same file is embedded into the runtime as a resource — the contract you read is the contract the
runtime applies, so there is no second copy to drift from it. The `.md` page beside each document
explains it for a person, and [`docs/contracts/README.md`](contracts/README.md) covers the schema
dialect, what every field means and how versions move.

All of it runs. A `provider_op` work item naming an operation this build publishes no contract for is
refused when it is created, and the arguments it carries are measured against that operation's schema
there and then; at the claim the item is routed to a plugin, the whole input below is composed and
validated, and your answer is measured against the operation's output schema before it becomes the
item's result. Which plugin a campaign's work goes to, and which account of it, is an operator's
business rather than yours: a route names it, and work with no route fails at the claim with `no_route`
before your package is started.

Listing an operation nobody publishes a contract for is not a manifest error — the rule there is only
that the name is well formed. It is simply an operation no work item can ever name.

### Reading a document

The first group of fields is the vendor-neutral contract: what the operation reaches, whether it can
be undone, what approval it needs, what it costs, and what must be observed before it is run again.
Those decide whether an operation may run at all, and they are not a plugin's to reinterpret.

The second group is about executing it, and it is the half you implement:

| Field | What it asks of you |
|---|---|
| `preflight`, `contact_projection` | what you are handed: whether a contact comes with the call, and exactly which of its fields and channels; and, under `preflight.provider_contact`, how you find the provider's own contact for that person — the contact proxy rule below |
| `precondition` | what must be true at the provider before you may act, beyond how its contact is found |
| `input_schema` | the whole input you receive, already valid by the time it reaches you |
| `output_schema` | what a succeeded `result` must look like |
| `external_ids` | the kinds of provider identifier you may return, and what each one identifies |
| `recovery_read`, `repeat_after_ambiguous` | what to read, and when, before repeating something that may already have happened |
| `failure_codes` | the code to report for each situation the operation knows about, and the class it carries |
| `timeout_ms` | the budget of one invocation of this operation |
| `conformance` | the behaviours a conforming plugin demonstrates — the list to test yourself against |

### The budget your invocation gets, and the ceiling you set yourself

One invocation is given the operation's own `timeout_ms` — never what is left of the work item's
lease, so the same operation behaves the same however busy the runtime was when it was claimed. Your
plugin's **effective limit is a ceiling on that budget**: the two are combined by taking the lower, so
a plugin can lower what an operation asks for and can never raise it. That effective limit is
`limits.timeout_ms` from your manifest when you declare one, and `Plugins:Limits:TimeoutMs` — **300 000
ms**, the budget of the slowest operation this build publishes — when you do not; either is itself
capped by `Plugins:Limits:MaxTimeoutMs`. That setting is held to that floor when the runtime starts,
naming the operation that forces it, so an installation's defaults can always run the operations the
runtime publishes.

Your own limit is held to nothing of the kind, and that is the trap worth stating plainly. The
reference package declares `timeout_ms: 20000` while `list_membership.add` declares `120000`, so an
invocation of that operation is killed after 20 s — long enough for a stand-in provider, and far too
short for a real one. Nothing in the manifest vocabulary refuses that: what a package declares is
checked for range and never against the operations it lists. A plugin implementing a slow operation
must therefore declare a limit **at least as large as that operation's contract**, or every attempt
that takes longer than its own ceiling is killed and reported `plugin_timeout`, which is
**ambiguous**: the provider may already have acted, and the next attempt has to find out. Declaring no
`limits` at all is the safe choice here rather than the careless one — the installation default holds
every published operation.

### The input you are handed

The runtime composes it from the work item; a plugin never sees a work item's context.

```json
{
  "args": { "list": { "external_id": "L-1129" }, "channel": "email" },
  "contacts": [ { "id": "cnt_…", "first_name": "Marta", "company": "Puerto Analytics",
                  "channels": [ { "channel": "email", "value": "marta@example.com", "primary": true } ],
                  "external_ids": { "contact": "p_88421" } } ],
  "campaign": { "id": "cmp_…", "name": "Q3 LatAm founders", "status": "active",
                "external_ids": { "campaign": "c_7714" } },
  "idempotency_key": "wi_…"
}
```

- **`args`** is what the caller wrote under the work item's `context.input`, and nothing else from
  that context. It is always present — `{}` when the operation takes no arguments. Its one reserved member,
  `provider`, is the caller's object for your package ([the rule](contracts/README.md#the-input-a-plugin-receives)):
  a package that reads it and cannot make sense of what it was given fails the item before any call with
  `provider_input_invalid`, class `validation`, the one code reserved for that beside every operation, with a
  message that names the shape it expects and never quotes what it was given, and a package that does not read it
  ignores it.
- **`contacts`** appears when the operation's pre-flight says a contact is `required`, or when it says
  `optional` and the work item names one. It carries exactly one person, and is cut to the **declared
  projection**: the fields the document names, and only the one channel the operation consumes, or none.
  The rest of a person's reachability is not yours to see, and widening that is a change to the
  document. An operation whose contact is `optional` runs with a person or without one, so look for
  `contacts` before reading it.
- **`campaign`** is Jason's own record of the campaign the work item belongs to. A read a person asks
  for — a person's threads, one thread's messages — runs outside any work item and carries no
  `campaign`, so an operation whose document lets the campaign go unnamed must not expect one. A campaign's read — an
  audience's preview, a filter's values, whether the account may search — carries the campaign it was asked for.
- **`idempotency_key`** is the *work item's* own identifier, present when the operation requires one.
  It is stable across every attempt, which is what makes "what did the prior run under this key do"
  a question a provider's ledger can answer.
- **`send`** appears where the operation's input schema declares it — today `message.status` and
  `message.cancel`. The runtime composes it from the succeeded attempt of the send `args.send` names:
  that work item, its operation and your reference for the send. A caller never writes it, so read the
  send by `send.reference` and by nothing in `args`.
- **`search`** appears the same way — today `audience.search_status` and `audience.search_cancel` — composed from the
  succeeded attempt of the search `args.search` names: that work item and your reference for the search, returned under
  `external_ids.search`, and for the status read the `cursor` the next read starts at, yours, stored and never parsed,
  and null to read from the start. A search that answered `finished` inside its call kept no reference, so nothing reads
  or stops it.
- **`definition`** appears at the root of `audience.search` and `audience.preview`: the audience's definition, in your
  provider's own shape and already held to the schema your manifest declares under `audience_definition` (§3). The
  runtime composes it from `args.definition`, or, for an audience named by its number, from the audience the campaign
  holds; read it there and nowhere else.
- **`follows`** appears where the operation's input schema declares it — today `message.send` — composed at the claim
  from `args.follows` and the campaign's own earlier sends: the letter the message follows, by its work item, its
  operation and your reference for that send, or, with all three null, a new letter, and in `because` why. Place the
  message by it and never by `args.follows`: one with a reference goes into the thread of that send, as a reply to it,
  or fails before anything is sent; one with none, or none at all, is a new letter.
- Every `external_ids` object is filtered to **your own** pins — identifiers your plugin returned
  before. Another plugin's identifier for the same person is never visible to you.

### A read on request

Two operations are invoked when a person asks, by an API request outside any work item: `conversation.list` for a
person's threads (`contact.threads`) and `conversation.get` for one thread (`contact.thread`). The invocation is the
same, but the runtime takes only the route's half of the claim: the plugin is loaded and available, it performs the
operation, and the route's binding passes its checks. It skips the claim's other half, and with it the attempt,
provenance, the journal, pins, approval and retry, so nothing is recorded about the read, no identifier you return is
pinned, and the invocation's `context` carries no attempt, work item or campaign. Such a read has no bound of its own:
it runs outside the handler pool `Dispatcher:MaxParallel` sizes, one child each.

Three more are invoked for a campaign when a person or an agent asks: `audience.preview`, `audience.filter_values` and
`audience.availability`. Each is routed by the campaign's route for `audience.search`, the search it serves, not by a
person's pin, and held to the same half of the claim for its own operation; the input carries the campaign with your own pins of it, and the preview's carries the
definition, held to your declared schema first. Nothing else differs: nothing is recorded, and nothing you return is
pinned.

One more is invoked for a campaign the same way: `sender.list`, routed by the campaign's route for `sender.list` itself
on the channel its `sender_channel` names, as its work item is, and held to the same half of the claim; the input carries
the campaign with your own pins of it. Nothing is recorded, and nothing you return is pinned. It stays an operation you
may be invoked for as work too.

### The contact proxy rule

A provider's list or campaign holds the *provider's* contacts, not Jason's, so an operation about a person has you find
the provider's own contact for them. How is data, not prose: each document says it under `preflight.provider_contact`,
in one of four words, and the rule below is the same for every one of them.

| `preflight.provider_contact` | What you do for a person carrying no pin of yours | Published today |
|---|---|---|
| `find_or_create` | Look the person up by the value of the channel `args.channel` names, and create the contact from that value and the person's own fields only when the provider holds nobody under it. | `campaign.enroll`, `list_membership.add`, `optout.record`, `contact.update`, `social_invitation.send`, `message.send` |
| `find_only` | Find the person — by that value, or through what the operation names — and create nobody. | `enrollment.stop`; `conversation.reply`, through its thread |
| `pinned_only` | Work by the pin alone: a person with none fails `contact_not_linked` before anything is called. | `conversation.list`, `contact.delete` |
| `not_used` | The operation names nobody, so there is nobody to find. | every other operation |

The loader holds each word to what it implies, so a document cannot say one thing and declare another: a way that
finds the person declares `external_ids.contact`, `find_or_create` takes its channel `from_args`, `pinned_only` declares `contact_not_linked`, and `not_used` is said
of exactly the documents whose `preflight.contact` is `not_used`. A document's `precondition` says only what its word
does not.

The rule has four parts.

1. **The plugin owns the binding.** With no pin, find the provider's contact by the consumed channel's value, compared
   the way the runtime keys that value — `host.channelKey` answers that key: an email address without regard to case and
   without the invisible characters pasted along with it, and a LinkedIn profile link by the name after `/in/`, decoded
   once, composed and lowercased, whatever host of linkedin.com's, slashes, query or fragment it carries — and read the
   lookup to its end. The value you are handed is that key already, so compare it as it stands. A provider's search may
   match by resemblance, so the comparison is
   yours; and
   a lookup you cannot finish says nothing about a second match, so it is refused, never taken for nobody or for one.
   More than one match is `contact_not_unique`, and nothing is done. Create only where the word is `find_or_create`,
   and return the provider's identifier under `external_ids.contact` — on `error.external_ids` too, when the call
   fails after you learned it. The runtime never guesses one. On a success, say under `external_id_origins.contact`
   whether the provider found the contact (`"found"`) or the call created it (`"created"`), and say nothing when you
   cannot tell: the runtime writes the line that says which only where you said it.
2. **A pin is worked by, and never overwritten.** Once `contacts[0].external_ids.contact` is present it is the
   provider's identifier for this person, whatever the operation, and nobody matches the person by address again — which
   is what stops two spellings of one address becoming two people. If the provider answers with another identifier,
   return the one it answered: the runtime records it beside the pin as a divergence, keeps the pin, and the attempt
   still succeeds.
3. **Deleting a Jason contact never deletes the provider's.** A provider's contact is deleted only by an operation whose
   whole purpose that is — `contact.delete`, approved by a person, by the pin — never as a side effect of another, and
   never because the person went away in Jason. Nor does deleting the provider's contact change Jason's: the person,
   their pins and the do-not-contact register stay as they were.
4. **Fields and lists travel with the operation that needs them.** You send what the operation's `contact_projection`
   and its arguments hand you — the fields `contact.update` sets, for one — when the operation runs. Nothing is copied to the provider in the background, and the runtime keeps no
   copy of the provider's contact.

LinkedIn values written under an earlier key are rewritten to the key when the runtime starts, before anything is
claimed, so the value you are handed is a key. Two rewrites have run. The first lowercased the path on linkedin.com,
collapsed two spellings of one person on the register into that person's one stop, the earliest, with its reason, and
kept a contact's two channels that became one value as one, the primary where one of them was. The second keys a link
by the profile's name and deletes nothing: a value the rule refuses is left as it stands, and of several of one
contact's values, or several of the register's entries, that come to share a key, one holds it and the others are left
as they stood — so a value you are handed can, rarely, be one the runtime keys as no profile, which matches nothing a
provider holds. Where the value the claim reads for a contact is left beside the one holding the key, the primary moves
to the holder, so the claim asks the register about the key. A contact that still holds a value left so cannot be
updated with its channels as read: the value the rule refuses answers `invalid`, and the one left beside the key answers
`duplicate`, because it keys to the key the contact already holds. No stop is lost by either rewrite, the journal keeps
every line it had, and neither adds one.

An email address a version up to 0.53.0 stored with invisible characters is brought to its key the same way, by the
second rewrite's rules, but at every start rather than once, since an earlier version run on the data again may store
more. So the address you are handed holds none, but for a text that is no address without them. A provider that keeps
them, and looks an address up by its exact text, does not find its own record by the address you are handed: such a
record is reached through its pin alone, and with no pin the person is one the provider does not hold.

### Repeating after a lost answer

`context.attempt_number` is what tells you that you are being repeated. The runtime does not reason
about what the last attempt achieved, and neither should you.

When a document says `repeat_after_ambiguous: "after_recovery_read"`, the `recovery_read` it declares
is **a call you have to make** on every attempt after the first — not a state check you can reason
your way out of. Read the ledger under the idempotency key, and the membership or participation the
operation writes, *before* writing anything, and answer from that reading when the effect already
happened. A plugin that skips the reading looks perfectly correct against a provider that happens to
be idempotent, and bills twice against one that is not; performing it is what makes one crash cost one
effect. `campaign.get` says `safe` instead, because a read may simply be asked again.

Where the provider keeps the work item's idempotency key on the effect itself, the recovery read can be the same call
made again under the same key, which the provider answers with what it took the first time: `message.send` and
`social_invitation.send` read it that way. Where you cannot tell that the provider keeps the key, the repeat is not
settled: fail `send_not_settled`, `permanent`, with nothing sent, rather than reach the person a second time. A
provider keeps such a key for a bounded time only, so count that time from `context.unsettled_since`: a repeat after
the provider's window from it is not settled either. Where `context.unsettled_reference` names the send an earlier
attempt returned, read that send first, inside the window and past it: a read never makes a send twice, and what the
provider says became of the send answers the work item without the key. A read the provider answers as another
account's send is not settled either. Only where the read finds nothing, or gets no answer, does the window decide.
Because that reading rests on your sending under the key, the runtime repeats such a send only where your manifest
lists it under `settles_by_key` (§3): under a package that does not, an ambiguous end of the send is final, and a
repeat already claimed is refused at the claim, `provider_answer_lost`, before your code runs. The claim refuses it the
same way where the routed package, by its id and digest, or its binding is not the one the unsettled attempt ran under,
since the key settles a send only at the provider and the account that took it, and where the input composed for the
repeat is not the one that attempt was composed with — its arguments, the person's projected fields and the value of the
channel it consumes, the person's and the campaign's pins, and the campaign but for its status, leaving out only the
pins that attempt and every later attempt of the item learned from their answers — since the key settles only the
request it went with: a provider holding it answers a repeat with the earlier send.

A metered operation whose recovery read does not rest on the key — `audience.search`, `campaign.enroll` and
`campaign.activate` — is held at the claim to the plugin by its id, the binding and the input the unsettled attempt was
composed with, but not to the package's digest: an update between a lost answer and its repeat replaces an unedited
package, and a repeat refused for it would leave the work final for good. So **the recovery read must find what an
earlier attempt did whichever version of the same package made it**: whatever it matches by — a name or a mark your
package gives what it makes at the provider — is part of your package's contract with its own earlier versions, and
never changes between them. The same holds for the references your package answers: a later version keeps reading
every reference an earlier one gave, since a search's read or stop that fails `search_not_found` ends that search
`cancelled` while it may still run at the provider.

### What to return

```json
{
  "result": { "items": [ { "contact_id": "cnt_…", "status": "added", "external_ids": { "contact": "p_88421" } } ] },
  "external_ids": { "contact": "p_88421" },
  "external_id_origins": { "contact": "created" }
}
```

The provider's identifiers come back in **two places, and both are wanted**. The `external_ids` beside
`result` is the invocation's own answer: the pins the runtime will record, and what a later call
receives back where that entity sits in its input — `contacts[0].external_ids` for a person,
`campaign.external_ids` for a campaign. The `external_ids` inside each item
of the result is the record of *who got what* — which person this identifier belongs to — and it stays
right when a call addresses more than one person. They are not copies of each other; return both.

A kind whose document says its entity is `work_item` is not a pin. `send`, on `message.send` and
`social_invitation.send`, is the provider's reference for the send this work item made it take: one item is one send,
so the runtime keeps it on the attempt's provenance and in the item's frozen result, and no later call receives it
back. The result says it too, at `items[0].reference`, and the two are one value — both, or neither and a null
reference; an answer that says them apart is `result_invalid`.

**Say whether the provider found it or created it, when you know.** `external_id_origins` beside `external_ids`
says, kind by kind, whether the provider already held the entity (`"found"`) or the call created it (`"created"`).
The runtime writes a reserved `external_id_origin` line right after the pin, or the divergence, it speaks of, and keeps
what you said on the attempt's provenance. A kind you say nothing about is unknown, and nothing is guessed in its
place; an identifier the runtime had already pinned to the same value writes no line at all. The word is about this
attempt's own call: an attempt after a lost answer may find what an earlier attempt of the same item created, and
then says `"found"` — what the earlier call did is not this one's to say.

**A failure's identifiers go on `error.external_ids`.** That is where `host.fail` puts them and the
only place the runtime reads them on a failed answer: a top-level `external_ids` beside a failure is
accepted by the validator and then silently dropped, which is exactly the answer-lost case where a pin
is the only trace that anything happened. Return what you learned before the call went wrong — the
provider's identifier for a contact you created — inside the failure, and the runtime writes it down
even though the attempt failed, so the recovery read on the next attempt has something to read by.

**Translating the provider's words is your job.** A document's vocabulary is neutral and a provider's
is not: `campaign.get` answers with `draft | live | paused | archived | other`, and only your plugin
knows which of those a given provider state is. Where nothing fits, answer with the contract's
catch-all — `other` — rather than the closest-looking word, and let the provider's own word travel
untranslated in the free-form `vendor` object beside the neutral result. Nothing is lost that way, and
nobody downstream reasons over a word you guessed.

### Pages

A read that answers a page — `enrollment.list`, `conversation.list`, `conversation.get`, `sender.list`,
`schedule.list` — is handed `args.limit` and `args.offset` and answers at most `limit` items from `offset`, with `has_more`. Ask the
provider for that page, map what comes back, and **stop adding items before the result would pass
768 KiB**, counted the way the runtime counts a result: six bytes for DEL, for every character outside
ASCII and for each of `<`, `>`, `&`, `'`, `"`, `+` and the backtick, twelve for one outside the Basic
Multilingual Plane. Then say `has_more: true`. The runtime refuses a result above 1 MiB however few items
it holds, and a page of long text in a non-Latin script passes that well below `limit`. The caller asks
for the next page at `offset` plus the number of items you returned. Always return at least one item when
the provider returned any: the documents bound every output string so that one fits.
`plugins/reply/modules/page.js` is a count that only ever errs short.

**An answer you could not read whole.** `host.exec` reads a program's stdout up to
`Plugins:Exec:OutputBytes` and says so in `truncated.stdout`. On a read, report
`provider_answer_too_large`, permanent, which every read declares: asking again would be cut at the same
place, and the remedy is a smaller page or a larger setting. On a write, a cut answer is a lost answer —
the write may have happened — and its class is the write's own.

### The `binding`

`binding:` in the manifest (§3) is a schema — in the same dialect as the contracts — for what an
installation must tell your plugin before it can act: which account, which workspace, which mailbox.
The value satisfying it reaches you as `context.binding`. A route with no binding hands you `null`, also when your
schema declares fields (all of them optional); read it as `{}`.

**A binding selects an identity; it never carries a credential.** A declared property named anything
like one is refused at load with `binding_secret_like`, because a binding is written and read by the
people who operate an installation, and a field named `api_token` is an invitation to put a secret in
a file that was never meant to hold one. Punctuation is no way around it: the name is read with its
separators dropped, so `x-api-key` is refused exactly as `api_key` is. A credential reaches you the way every secret does: through a
variable your manifest declares under `capabilities.env`, granted by the user and read with `host.env`,
or through what the person wrote under `Plugins:Config:<id>` and `host.config` reads (§6), never through
a binding. The worked example below is exactly this shape — its binding names
the account to act in, and the program it acts with comes from a granted variable.

### Checking yourself against the fixtures

Every operation ships argument and answer vectors under `docs/contracts/fixtures/<operation>/`, and
each of them is executed by a test in this repository, which is what keeps the documents and the
runtime from drifting apart. An **input fixture**'s `input` is a whole plugin input, so it is also the
body of a hand-written envelope: take one, put it under `"input"` in the envelope of §10 with
`"digest": null`, and drive the invocation yourself (§12):

```sh
cat invocation.json | jason plugin-host --protocol 1 --plugin my-plugin --operation list_membership.add --correlation dev
```

The **outcome fixtures** beside them are the other half: what a conforming answer looks like, with the
status, class and retriability each one implies. Compare what came back on stdout with those, and read
the operation's `conformance` list for the behaviours your own tests should cover.

### What the runtime holds you to

Each operation's own `conformance` list is the behaviour of that operation. These four are the rules
every operation's plugin is held to, and the runtime enforces each of them:

1. **On any attempt after the first, perform the declared recovery read before writing.**
   `context.attempt_number` is what tells you which attempt this is; when the document says
   `repeat_after_ambiguous: "after_recovery_read"`, the `recovery_read` it declares is a call you make,
   not a state you reason about. It is the only reason the runtime is willing to repeat an ambiguous
   end at all, and a plugin that skips it turns one crash into two effects.
2. **Return the provider's identifiers in the right place** — on `external_ids` beside a result, on
   `error.external_ids` inside a failure — and only kinds the operation declares. An undeclared kind
   makes a *success* `result_invalid`; on a failure it is refused and named beside the failure the
   plugin reported, which is kept. **A top-level `external_ids` on a failed outcome is dropped without
   a word**: the host writes null there for a failure, so the identifier you meant to record is lost
   exactly where it matters most — after a lost answer, where the pin is the only trace that anything
   happened.
3. **Answer in the operation's own vocabulary**, so that a result satisfies its output schema and a
   failure carries a code the operation declares, under the class it declares it with. An answer that
   does not is `result_invalid`, is never repeated, and is kept on the attempt.
4. **Find the person as the contact proxy rule says**: work by a pin when you are given one, and otherwise find or
   create exactly as the document's `preflight.provider_contact` says.
5. **Carry the provider's own refusal back, in the runtime's vocabulary.** A provider may know something
   the runtime cannot: a person suppressed at the provider between the moment the work was claimed and
   the moment you act on it is the ordinary case. Your job is not to re-check anything the runtime
   already checked — it is to recognise the provider's refusal and report it as `suppressed` with class
   `permanent`, so the item ends in a person's inbox rather than being retried into the same wall — unless
   the document declares `preflight.suppression: not_applicable`: an operation that only takes a person out
   is for exactly the people a suppression names, and declares no `suppressed` to report. The
   reference plugin does exactly this and nothing more: the re-check happens at the provider, and the
   plugin maps the answer.

And one thing the runtime does for you, which it is easy to write a plugin that does not expect: every
`external_ids` object in your input is filtered to **your own** pins. What another plugin calls the
same person or campaign never reaches you, and after a disagreement you keep receiving the value Jason
recorded rather than the one it disputes.

### The worked example

`plugins/reply/` is the one to read: a marketplace package that implements every one of the thirty published
operations against a real provider by driving that provider's own command-line program. Its README
says what each operation maps onto, what the provider will not answer, and which of its claims were
checked against a live account; its `modules/errors.js` is the whole error table written as data, so
the mapping can be read rather than traced through code.

`plugins/hunter/` is the shorter one: the six audience operations over a provider's HTTP API, with its key read from a
setting, every request made in `modules/http.js` beside the table of what each refusal means, and a declared
`audience_definition`. For the shape of a package
alone — a manifest, a grant, one call and every outcome its contract defines — `plugins/ntfy/` is the smallest
complete one, though it implements the delivery contract (§14) rather than an operation.

## 8. Failure classes

Every failure carries one of five classes: the class is what the runtime acts on; the code is held to the operation's list.

| Class | Meaning | What the runtime does |
|---|---|---|
| `transient` | it may work next time: a 429, a connection reset, a busy provider | retried, within the work item's attempt budget |
| `permanent` | it would fail the same way again: a bad request, a missing resource, a bug | final |
| `validation` | the input was wrong | final |
| `ambiguous` | **it may already have happened** at the provider | the operation decides |
| `blocked` | the provider refused it for a reason outside the work item, and **did nothing** for it | work a block holds waits on the block; anything else is final, with the block kept |

`ambiguous` is never repeated blindly: a blind repeat could send the same message twice, and that is
the user's reputation rather than a retry budget.

`blocked` is the provider saying no to the account or to one sender rather than to this item: the money or the plan,
an allowance it counts, a credential it no longer accepts, a channel disconnected or paused. Report it only where the
provider did nothing for the call; where you cannot tell, the class is `ambiguous`. Every published operation declares
it under one code, `provider_blocked`, and the failure carries a `block` the
[provider block](contracts/block/provider_block.md) page publishes. Where the provider refused for a block and did
nothing, say `provider_blocked` with the block even where the operation also declares an older code for the condition
(`sender_limit_reached`, `insufficient_credits`, `sender_unavailable`, `unauthorized`); those codes stand for an answer
you cannot read as a block. The block is kept on the attempt and on the item's `last_error`, where a person reads what
to clear. Where the operation is one a block holds — its contract says `dispatch.under_provider_block: waits` — the attempt
ends `blocked`, never counted, and the item waits on the block until it clears or a trial gets past it; any other
operation ends there, final. So report `blocked` only for a refusal that concerns the account or the sender rather
than the call: work waits on it. A sender's block names the channel the sender is blocked on wherever the provider
numbers its accounts on one channel apart from those on another, as Reply numbers its mailboxes apart from its
LinkedIn accounts: without it, one identifier's block holds and clears that identifier's work on every channel. Name
the channel the call was asked to send on, never another, and none for a call that names none: a block naming another
channel, or one for a call that names none, is refused as one outside its schema is. A block outside its schema is recorded `permanent`, with what is wrong with it named
beside the failure. The events and delivery families declare no
block, so a `blocked` answer there is an answer outside the contract, `result_invalid`.

What may be done about an ambiguous end is a property of the operation, and every published contract
states it as `repeat_after_ambiguous`: `safe` for a read, which may simply be asked again, and for a
reversible control that costs nothing, whose second performance changes nothing — pausing a paused campaign,
closing a closed thread; `after_recovery_read` for a write that declares the reading which settles the question;
`never` where nothing can settle it — `conversation.reply`, a send no read tells apart from another — and an item
that ends that way waits for a human or a manager role. The
runtime reads that field when it decides, and nothing else but, where the document's recovery read rests on the work
item's key (`recovery_read.by_key`), whether the package the attempt ran under lists the operation under
`settles_by_key`; your half is to make the permission true:
when you are handed an attempt number above 1, perform the declared recovery read before you write
anything (§7). One exception belongs to neither of you: an answer that arrived and does not satisfy
the operation's output schema is `result_invalid`, which is ambiguous and never repeated whatever the
document allows, because the next attempt would run the same code over the same answer.

A contract also names the **codes** an operation may report and the class each carries, so that two
plugins for two providers answer the same situation with the same word. The runtime holds a failure to
that list: a code the operation does not declare, or a declared code under a class the operation does
not give it, is an answer outside the contract — `result_invalid`, ambiguous and never repeated, with the
failure's detail pointing at `/error/code` or `/error/class`. The class is what everything after the
attempt reads, and a code outside the list is a code no planner was written for. Such a failure keeps
no block and pins nothing; what you reported — code, class, message and details — is kept on the
attempt's trace. A read made on a person's request outside any work item is held to the list by the same
check, and answered `result_invalid` the same way. The host's own codes below belong to no operation, and
pass beside every one under the class the host writes them with; the same code under another class is
yours, and is refused like any other code the operation does not declare. `provider_input_invalid`, the
code reserved for a provider's object you cannot read (§7), passes the same way, under `validation` alone.
`capability_not_offered`, the code reserved for a capability the provider does not offer yet (below),
passes the same way, under `permanent` alone. The events family is the one exception: its reads refuse
every code the events contract does not declare, the host's included (§15).

**A capability the provider does not offer yet** is answered `capability_not_offered`, `permanent`. A package runs ahead
of its provider: declaring an operation in the manifest says that the package knows how to call it, not that the
provider offers it today. How a package tells that the provider does not offer what was asked is stated once, in [the
contracts README](contracts/README.md#a-capability-the-provider-does-not-offer-yet), which also lists the capabilities a
provider may lack for a while. Where it tells, report this code rather than your generic refusal, with a message that
names what is missing: the operation, the argument by its name in the operation's document, or a member of the
provider's own object. Quote nothing of the provider's text in the message beyond its own code; what it said belongs in `details`. It is reserved: no operation
declares it, and every one passes it as `permanent` and under no other class, because asking again with the same
arguments meets the same provider: the work item ends `failed`, as on any permanent failure, and what to do instead is
the agent's to choose, never a fallback the runtime makes. It is not `plugin_operation_unsupported`, where your package
does not implement the operation; not `capability_not_granted`, where the operator granted your package less than its
manifest asks for (§9); and not an operation's own `feature_unavailable`, where the provider offers the thing and the
account's plan or role does not include it. The events family keeps its own word for an account with no feed of events,
`events_unsupported` (§15).

**Protocol failures** mean the runtime never got an answer at all. They are classified by how much
may already have run.

| Code | Class | When |
|---|---|---|
| `plugin_launch_failed` | transient | the child could not be started at all |
| `plugin_not_loaded` | permanent | no plugin of that id is in the active snapshot |
| `plugin_unavailable` | permanent | the plugin is loaded but its environment is not usable |
| `plugin_operation_unsupported` | permanent | the plugin does not implement the operation |
| `plugin_kind_not_invocable` | permanent | a `notification` plugin was asked for a canonical operation, or a provider for a delivery |
| `plugin_invocation_rejected` | permanent | the child refused before any JavaScript ran (exit 2 or 3) |
| `plugin_input_too_large` | permanent | the input is over 1 MiB, so nothing was started |
| `plugin_binding_too_large` | permanent | the binding is over 64 KiB, so nothing was started |
| `plugin_timeout` | ambiguous | the child did not exit in time and its tree was killed |
| `plugin_killed` | ambiguous | the caller cancelled and the tree was killed |
| `plugin_no_outcome` | ambiguous | the child exited without writing an outcome, a host failure included |
| `plugin_malformed_outcome` | ambiguous | what it wrote is not a valid outcome for this invocation |
| `plugin_output_too_large` | ambiguous | it wrote more to stdout than the invoker will read |

An unknown protocol code is ambiguous: the safe assumption about an unknown failure is that it may
have done something.

**`plugin_timeout` has two shapes and one code.** When the engine's budget runs out inside
JavaScript, the **child** ends the invocation and writes a normal `failed` outcome with that code,
class `permanent` if no `host.exec`, `host.http` or `host.appendLine` call had been started and `ambiguous` if one had —
the host knows, and the plugin never has to reason about it. When the child itself hangs past the
budget and the grace period, the **runtime** kills the tree and reports the protocol failure
`plugin_timeout`, which is always ambiguous. Reading what that child wrote is bounded by the same
grace however the child ended, exactly as `host.exec` bounds its own: a child may leave a helper
running that inherited its pipes, and exiting cleanly says nothing about what it left behind — so an
invocation is classified from what was captured by the end of the grace rather than waiting on a
handle that nobody is coming back for.

The other codes the host itself writes into a failed outcome — as opposed to your own vocabulary —
are `plugin_exception`, `bad_return`, `result_too_large`, `entry_function_missing`,
`plugin_syntax_error`, `plugin_memory_exceeded`, `plugin_statement_limit`, `plugin_recursion_limit`,
`capability_not_granted`, `executable_not_allowed`, `exec_limit`, `http_host_not_allowed`,
`http_scheme_not_allowed`, `http_method_not_allowed`, `http_header_not_allowed`, `http_limit`,
`module_not_allowed`, `api_limit`, `file_path_not_allowed`, `file_line_too_large`, `file_line_multiline`, `file_limit` and
`file_write_failed`. All of them are `permanent` but `file_write_failed`, which is `transient` to a plugin that catches it.
Nothing caught, it ends `ambiguous` once a `host.exec`, `host.http` or `host.call` was started in the invocation, since a
repeat would make that call again, and `transient` otherwise; the append's own count is left out, since the disk refused it.
Every operation's check passes them but the events family's (§15).

## 9. Capabilities and grants

**Declaring a capability is not being given it.** A manifest says what a plugin wants; the user says
what it gets, in `~/.jason/config/settings.json`:

```json
{
  "Plugins": {
    "Grants": {
      "fake-provider": { "Exec": ["*"], "Http": ["api.example.com"], "Env": ["FAKE_TOKEN"] },
      "forwarder": { "Api": ["read", "journal.append"], "Files": ["/srv/lines"] }
    }
  }
}
```

Four lists per plugin id, each naming things **out of what that plugin's manifest requested**. `*`
grants everything requested for that capability. An absent list, an absent plugin, or a freshly
copied package grants nothing — the default is nothing, and a plugin with no grants still loads as
`valid`. An entry the manifest never requested grants nothing and is reported as a
`grant_unrequested` warning at `grants.<capability>[i]`; it does not make the plugin unavailable.
One word changes that for one list. Where a manifest says `capabilities.http.any_granted_host: true`, an explicit host in
`Http` is honoured though the manifest does not name it, and is compared as a declared host is; an entry that is no host
still grants nothing and is the same warning. `*` still means the declared hosts alone, `plugin list` shows the grant as
it shows every grant and the word beside the capabilities, and with no grant nothing is granted. A package that says the
word asks for more than one that does not: it leaves where its requests may go to the person, and the person's grant is
all that holds it to that place. It suits a plugin whose host is the person's own, such as a receiver, and a plugin that
talks to one vendor's API has no use for it. The [Plugins page](ui.md#plugins) asks for one host of such a plugin before
it calls it set up, except of one that adds to a file instead: give the setting that holds the address the key `url`, or
one that ends in `_url`, so the page can tell whether an address is set.
A fifth list, `Subscriptions`, grants journal kinds out of those the manifest's `subscriptions`
declares, by the same rules: `*` admits every declared kind, a kind the manifest does not declare
admits nothing and is a `grant_unrequested` warning at `grants.subscriptions[i]`, and a declared kind
nobody granted is simply not admitted. Grants are resolved per plugin at load time and frozen into the snapshot, so a change written by hand takes effect at
the next `jason plugin reload`, one made with `jason plugin grant` or `jason plugin revoke` is written and in force at
once, and `plugin list` always shows requested next to granted. The reload
reads `settings.json` itself before it resolves anything, and waits for an edit the settings watch is
still applying. So a reload sent straight after an edit holds it, and after two quick saves it holds
the later one. A file that is there and cannot be read — not valid JSON, or held open by an
editor — rejects the reload as a package problem does: `409 plugin_reload_rejected` with one
`settings_file_unreadable` detail at `settings.json`, naming the failure by its type and, for JSON,
by its line and byte, never by what the file holds; the previous snapshot stays active, nothing is
journaled, and `plugin reload` exits 1. A file that is not there rejects nothing: the reload resolves
the settings in force, and the runtime's log says by the failure's type that the file could not be
read. Where no setting has come from the file, as on an installation that has never had one, those
are the defaults and nothing is said. The runtime itself writes this file only through a verb, which keeps every other
byte of it, and three pairs of verbs run this reload in the same act: `jason route set --global` and
`jason route unset --global` edit the `Routes` section ([docs/routing.md](routing.md), §3), `jason plugin grant` and
`jason plugin revoke` one list under `Plugins:Grants:<id>`, and `jason plugin set-config` and `jason plugin unset-config`
one setting under `Plugins:Config:<id>` (§4).

**From the command line.** `jason plugin grant <id>` takes one grant, named by its flag: `--exec <program>`,
`--http <host>`, `--env <name>`, `--api <family>`, `--files <path>` or `--subscription <kind>`, with `*` for everything
the manifest requests of a capability that names things; `jason plugin revoke` takes the same flags and takes one back.
Both name a person with `--actor human:<Name>`, since a grant changes what a plugin may reach and run. The verb is
stricter than the file, on purpose: an entry the manifest does not request is refused with `grant_unrequested` and
nothing is written, where the same entry written by hand is the warning above and grants nothing. The rule is the
load's own, run over the one entry, so a host the manifest does not name is granted where it says `any_granted_host`,
and `*` still means the declared hosts alone. A directory the load would refuse is refused before anything is written,
with the same sentence. A grant already held, and a revoke of what is not granted, write nothing and answer success,
with `activated` false.
An entry a `*` in the same list grants is not taken back (`grant_held_by_star`): the verb takes one entry out and never
rewrites the star into the names it stands for today, so take back `*` and grant what it should keep. The verb owns
the list it edits, so a comment inside its brackets goes when the list is written again; a list a `JASON_` environment
variable sets an element of is refused with `setting_shadowed`, since the file's list is not the one in force. Work
already running keeps what it was started with. Each change of what a plugin may use is journaled as
`plugin_grants_updated`: the plugin, the capability, and what it may use of it before and after, as the reload froze
them: names and directories, never a variable's value. A grant taken back from a plugin that is not loaded changes
nothing it may use, so it is journaled only as the reload, `plugins_reloaded`. From inside a run both are refused with
`decided_inside_a_run`, and so is `plugin.reload`: a role Jason launches never changes Jason itself.

Two consequences worth knowing. A capability the manifest never requested is **absent** from the
invocation rather than empty, which is a different thing from one that is present and always says no.
And the version check of a declared executable runs only for an executable the user **granted** — a
reload must never start a program nobody consented to; an ungranted one is resolved for presence only
and lists `"version": null`.

### The `files` grant: where a plugin may write

`Files` is the one list that does not name things out of the manifest. A manifest asks with `capabilities.files:
{ append: true }` and names no place, because where a plugin may write is yours to say, so each entry is a directory: an
absolute path, resolved at the load and frozen with the other grants. A directory that is not there yet is resolved by
its nearest folder that is, made at the first write, and held then to what was frozen. A `Files` list for a plugin whose
manifest does not ask grants nothing and is the usual `grant_unrequested` warning, at `grants.files[i]`. `plugin list`
shows the directories, and a `jason doctor` bundle carries no grant, this one included.

A directory may not be the home directory, the top of a drive, a folder holding the home directory, the data directory, a
folder inside it or one holding it, the harness root, a folder inside it or one holding it. The harness root's folders hold
memory files the runtime never writes a word of, and its door does not write there for a plugin either. What is compared is
where a path leads, so a link does not reach any of them. A
relative path and `~` are refused, and so is `*`, which has nothing to expand when no manifest names a path. A directory
refused for any of these is a package problem, not a warning: `grant_path_refused` at `grants.files[i]` rejects the whole
reload (§4), since a load that froze it would open a place no plugin may write in.

Grant a directory of its own to a plugin rather than one that holds other things: it may add a file of any well-formed
name there (§6, `host.appendLine`), and it can read none of them back.

### The `api` grant: what a handler may call

`Api` names Runtime API families, out of the ones the manifest's `capabilities.api` requested, and decides which
operations a handler's `host.call` may make (§6). Every operation of the Runtime API is a read, in exactly one write
family, or in none:

| Family | Opens |
|---|---|
| `read` | every operation that only reads: its verb is `get`, `list`, `count`, `summary`, `activity`, `activity_by_period`, `list_contacts`, `list_standing`, `resolve`, `sources`, `kinds`, `describe` or `audience`, and its noun is not `system`, `ui` or `sender` |
| `campaign` | `campaign.create`, `campaign.update`, `campaign.start`, `campaign.pause`, `campaign.archive`, `campaign.update_context`, `campaign.add_contacts`, `campaign.remove_contacts`, `campaign.finish_contacts`, `campaign.continue_contacts` |
| `contact` | `contact.create`, `contact.update`, `contact.archive` |
| `workitem` | `workitem.create`, `workitem.update`, `workitem.cancel` |
| `suppression` | `suppression.add`; where the call gives `read` in place of the channel and the value, the `read` family is needed too |
| `report` | `report.submit` |
| `journal.append` | `journal.append` |

Wherever an operation takes `read`, a handler may give it only where the grant holds the `read` family beside the one
that opens the operation. Without it the call is refused `403 read_not_granted`, the same whatever the id names, and the
operation's other arguments are open as ever.

No grant opens the rest: the installation's and the UI's own doors (every `system.` and `ui.` operation,
`plugin.reload`, `plugin.grant`, `plugin.revoke`, `plugin.set_config`, `plugin.unset_config`, `plugin.validate`, which
reads a folder of the machine, `route.set`, `route.unset`, `project.create`, `project.update`, `project.link`, `preference.set`,
`preference.unset`, `role.add`, `role.set_profile`, `rolenote.set`, the profiles' writes, `notification.enable`,
`notification.disable`, `notification.name`, `notification.test`, `events.backfill`, `events.signal`, `subscription.rewind`), a person's decisions (`approval.approve`, `approval.reject`, `approval.set_standing`,
`approval.unset_standing`, `decision.raise`, `decision.answer`, `block.clear`, `reply.record`, `workitem.resume`,
`launches.lift`, `campaign.review`, `suppression.remove`, `campaign.set_send_mode`, `campaign.reopen_contacts`), a send's review (`workitem.review`), which a run or a person makes, a person's feedback on Jason (`feedback.preview`, `feedback.send`), which is theirs to the team that makes it, an
executor's fenced verbs (`workitem.heartbeat`, `workitem.set_result`, `workitem.complete`, `workitem.wait`), and the
conversation reads `contact.threads` and `contact.thread`, a campaign's audience reads `audience.preview`,
`audience.filter_values` and `audience.availability`, and the provider's accounts, `sender.list`, which are no read here
because answering one spends a provider call, and `subscription.runs`, whose records carry the envelopes other plugins'
handlers made: a handler in a chain already holds the envelope handed to it, and a person reads the final one through
the run token, so no plugin reads another chain's envelopes. `subscription.list` is a read by the rule above. An
operation the API adds later is in none until it is classified, which a test holds. A family the manifest names that is
not one of the seven is `api_family_unknown`.

A subscriber granted `workitem` writes can feed itself through a role: an item it creates may run a role, and what
that role does afterwards is ordinary work.

The families granted are resolved to their operations at each load and frozen with the snapshot, like every grant.
The runtime mints a handler's capability with exactly that set, the host refuses anything outside it before a call
leaves the process, and the API refuses it again.

## 10. The protocol

The runtime starts the shipped executable in plugin-host mode, and you can do the same by hand (§12):

```text
jason plugin-host --protocol 1 --plugin <id> --operation <op> --correlation <id>
```

All four are required, order does not matter, and nothing else is accepted. Inside a run, where the environment names
an attempt in `JASON_ATTEMPT_ID`, the mode is refused, exit 3, before it reads either: the runtime starts it from an
environment that names none. They are public values a
process listing may show, and they are repeated inside the envelope — the child refuses a
disagreement. Everything else, the input, the binding and the resolved grants included, is on stdin.

The wire is **ASCII both ways**. Each stream is UTF-8 without a byte-order mark, and the envelope and
the outcome are JSON with each character outside ASCII written as an escape, so not one byte above 127
crosses in either. That is a second defence beside the encoding: a child started without a window of
its own is given a fresh console on the system's legacy code page, and a byte above 127 would be read
through that page by a program that did not choose an encoding, whatever encoding it was written in. An
escape reads the same in any page. A UTF-16 unit that is half of a surrogate pair and stands alone, in
any string a plugin hands the host — a result, an identifier, a failure's message, details or block, a
log line's data, a host function's options, a key — is written as U+FFFD, the replacement character; a
whole pair is written as it is.

### The envelope: stdin, one JSON object, then end of file

```json
{
  "protocol_version": 1,
  "invocation_id": "pin_01J4…",
  "correlation_id": "att_01J4…",
  "plugin": { "id": "fake-provider", "version": "1.0.0", "kind": "provider",
              "root": "<data dir>/plugins/fake-provider", "digest": "sha256:3f2a…",
              "entry": { "module": "main.js", "function": "invoke" } },
  "operation": "echo.run",
  "operation_contract_version": 1,
  "input": { "…": "the operation's arguments, at most 1 MiB" },
  "context": { "binding": null, "attempt_id": null, "attempt_number": null,
               "work_item_id": null, "campaign_id": null, "runtime_version": "0.1.0" },
  "config": { "url": "https://api.example.com/v2" },
  "grants": { "exec": { "executables": [ { "name": "provider-cli", "path": "/usr/local/bin/provider-cli", "launch": null } ] },
              "http": { "hosts": ["api.example.com"] },
              "env": { "variables": ["FAKE_TOKEN"] },
              "files": { "directories": [ { "written": "/srv/lines", "real": "/srv/lines" } ] } },
  "limits": { "timeout_ms": 20000, "memory_bytes": 67108864, "max_statements": 10000000, "max_recursion": 64,
              "exec": { "output_bytes": 4194304, "max_calls": 64 },
              "http": { "response_bytes": 4194304, "request_bytes": 1048576, "max_calls": 64, "timeout_ms": 30000 },
              "log": { "line_bytes": 16384, "total_bytes": 4194304 },
              "files": { "line_bytes": 1048576, "max_calls": 64 } }
}
```

A child is started for one of four purposes, and `operation` says which: a canonical operation by its name, the
delivery contract as `notification.send` (§14), the events contract as `events.read` (§15), or a subscription as the
kind of the journal line its handler is handed (§17), with `operation_contract_version` the version of the contract
that purpose speaks.

The grants here are the **resolved policy** — what the user granted out of what the manifest
requested — so the child enforces what the runtime decided and reads no settings of its own. Two things in the
envelope are secret and nothing else is. `config`, absent where the person wrote nothing, is what they wrote under
`Plugins:Config:<id>`, frozen at the load and read with `host.config` (§6): it travels on stdin only, and the host and
the runtime mask each value as §6 says, a value under 8 characters excepted. And a handler's `door`, where the invocation
has one, carries the capability the runtime minted for that invocation, beside the address, the journal line, the
operations it opens and the limits. It
travels on stdin only, never on argv, in the environment or in a file; the host masks it wherever it writes and the
runtime redacts it from the stderr it copies; and it is dead when the invocation ends however it ends, at the latest at
the invocation's deadline plus the kill grace and one call's bound of 30 seconds, which covers the start of the child
and a call in flight at the deadline, and with any restart of the runtime, which keeps capabilities in memory only. A capability the manifest never requested is `null` here. An
executable's `launch` is `null` for an ordinary program and carries the arguments that go before the
plugin's own where the name resolved to an interpreter and a script (§13).

### The outcome: stdout, exactly one JSON object

```json
{ "protocol_version": 1, "invocation_id": "pin_01J4…", "status": "succeeded",
  "result": { "echo": { "a": 1 } }, "external_ids": { "contact": "r_123" }, "error": null,
  "diagnostics": { "duration_ms": 412, "exec_calls": 1, "http_calls": 0, "log_lines": 3 } }
```

```json
{ "protocol_version": 1, "invocation_id": "pin_01J4…", "status": "failed",
  "result": null, "external_ids": null,
  "error": { "class": "transient", "code": "rate_limited", "message": "429 from the provider",
             "details": { "retry_after": 30 }, "external_ids": { "contact": "r_123" } },
  "diagnostics": { "duration_ms": 118, "exec_calls": 0, "http_calls": 1, "log_lines": 0 } }
```

A failure's identifiers belong **inside the error**, as above. The top-level `external_ids` is read
only on a succeeded outcome: beside a failure it is accepted by the validator and then dropped, and
what is dropped there is usually the one trace that anything happened at all (§7).

Stdout belongs to the host alone — there is no `console` — so nothing a plugin writes can corrupt the
channel. The runtime re-validates the outcome after the child exits: exactly one JSON document, this
invocation's id, `protocol_version` 1, a known status, an error exactly when the status is `failed`,
a result of at most 1 MiB, `details` of at most 64 KiB, a lower snake_case code of at most 64
characters, a message of at most 2000 characters, `external_ids` of at most 64 string values of at
most 256 characters, `external_id_origins` only on a succeeded outcome and only under kinds `external_ids` names,
each `"found"` or `"created"`, and `error.block` exactly when the class is `blocked`, an object of at most 8 KiB.
Anything else is `plugin_malformed_outcome`. The operation's own `output_schema`
is **not** applied here — this check is about the envelope. The runtime applies it a moment later, when
it turns the answer into the work item's outcome: a result that does not satisfy the schema, or an
identifier of a kind the operation never declared or carrying a control character, ends the item with
`result_invalid` and the failing pointers, rather than with a malformed outcome (§7).

### stderr: JSON Lines

```json
{"ts":"2026-09-14T12:00:00.123Z","level":"info","source":"host","plugin":"fake-provider","invocation_id":"pin_01J4…","message":"exec","data":{"executable":"provider-cli","args":["--version"],"exit_code":0,"timed_out":false,"duration_ms":42,"truncated":false}}
```

`source` is `host` or `plugin`; `data` and `truncated` appear only when they apply. The host's own
messages are `invocation_rejected`, `digest_unverified`, `env_probe`, `exec`, `exec_launch_failed`,
`exec_kill_unconfirmed`, `exec_kill_unfinished`, `http`, `http_failed`, `api`, `api_failed` and `log_truncated`. The runtime copies the stream, redacted, to
`stderr.log` in the invocation directory and keeps the last 4096 characters as the trace that travels
with a protocol failure. It is read in fixed chunks and copied line by line, up to
`Plugins:Invoker:StderrBytes` (4 MiB); past that the file ends with a single `[stderr truncated]`
notice. A line is kept or dropped whole, never cut — half a JSON line is not a line, and half a
redacted value is not redacted — so a line longer than 128 Ki characters, which is far more than any
line this host writes, is replaced by an `[stderr line dropped: …]` notice instead. Write your
diagnostics as lines and the runtime keeps every one of them; write megabytes without a line ending
and it keeps none of them.

### Exit codes

| Code | Meaning |
|---|---|
| `0` | the protocol completed and an outcome was written — succeeded **or** failed |
| `2` | usage: the command line was not one this build accepts, or the protocol version is unsupported. One line on stderr, nothing on stdout |
| `3` | the invocation was refused before any JavaScript ran |
| `4` | the host itself broke. A plain-text stack on stderr, and never a business answer |

Everything that happens inside or because of the plugin's code — an engine limit, a thrown error, a
refused capability — is a **failed outcome with exit 0**, because the protocol did complete and the
business answer is "it failed, here is why".

Exit 3 carries one of eight rejection codes on stderr: `envelope_unreadable`, `envelope_invalid`,
`argv_mismatch`, `protocol_unsupported`, `package_root_missing`, `package_unreadable`,
`digest_mismatch` and `entry_module_missing`. The runtime reports exit 2 and exit 3 alike as
`plugin_invocation_rejected`, quoting the host's own last message; exit 4 becomes
`plugin_no_outcome`.

## 11. Isolation, honestly

Isolation here is **process isolation plus interpreter isolation**, and that is the whole claim.

What is prevented: the plugin cannot reach the runtime's memory, its database, its API or its
capability token, because it runs in a different process that was never told any of them; its engine
has no CLR access, no `require`, no filesystem, no `eval` and no `new Function`; the one thing it can do to a file is add
a line, in a directory you granted; its modules cannot leave the package root; the programs it may start are a fixed list of names the runtime resolved, run
through an argument array and never a shell; its HTTP is two methods to an exact allowlist with no
redirects and no injected credentials; its environment is built from nothing and holds no `JASON_*`
name; and memory, statements, recursion and wall-clock time are all bounded, with the whole process
tree killed when the budget runs out.

`env` on `host.exec` is a **trust decision** rather than a detail of the call: whatever it sets reaches
a program you granted, so the loader and interpreter hooks — the variables that make an operating
system, a runtime or an interpreter load somebody's code before the program's own first line — are
refused. Without that, granting one program would quietly grant everything the plugin brought with it.

What is **not** prevented: this is not a container, a virtual machine or a kernel-level isolation
boundary — it is not a sandbox, and the documentation will not call it one. The plugin host runs
under your own operating-system identity with your own permissions. A granted program can do whatever
that program can do, a granted host can be sent whatever the plugin wants to send it, and a granted directory can be
given any file and any line the plugin wants to write there, so never grant a folder another program runs from or reads
its instructions from (a logon's startup folder, LaunchAgents, autostart, `.ssh`, an agent host's instruction folder). Plugin
packages are **executable local code that you installed**, and the grants are the real boundary —
which is why the default is that nothing is granted.

Signing, publisher identity, trust levels, install-time capability review and operating-system
resource control are deliberately not in this version. Read a package before you install it, and
grant it the narrowest set of executables, hosts, variables and directories that lets it do its job.

## 12. Testing a plugin locally

**Through the runtime.** Copy the package, reload, read the diagnostics. A rejected reload prints
every problem with its location and code, and changes nothing.

```sh
cp -r ./my-plugin ~/.jason/plugins/
jason plugin reload --human        # exit 1 and the 409 body if any package is broken
jason plugin list --human          # status, granted-over-requested, digest
```

**Without loading it.** `jason plugin validate <dir>` has the runtime hold one package to the checks a reload makes,
and hash it, while the plugins in force stay as they are: the operation `plugin.validate`
([the Runtime API](runtime-api.md)). The folder is named by the plugin's id, as a package in the plugins directory is,
and may be anywhere on this machine but on a share (on Windows, where a path names one or a link in it leads to one;
elsewhere a share is the folder it is mounted at), the home directory, the top of a drive, the data directory or a
folder holding any of them, or a folder inside the data directory that is not below its plugins directory (the plugins
directory itself is refused). Inside it, a link or a junction is refused where it
is met, `plugin.yaml` among them, and never followed; a hidden name is neither entered nor counted; the walk stops at a
package's size, a `plugin.yaml` over 1 MiB is refused before it is read, and an `entry.module` under a hidden name is
refused, since the digest would not cover the code that runs ([the Runtime API](runtime-api.md) says each rule). Those
are the validation's own refusals, stricter than a reload's, since a validation reads a folder anyone may name: a reload
of the same package refuses none of them. A package that passes is answered as `plugin list` shows one, its digest among
it; one that does not exits 1 with `plugin_invalid`, each problem either one a reload gives it, with the reload's own code
and located as a rejected reload locates it, or one of the validation's own. Nothing is loaded, written or journaled, and no program is
started, so a granted program's version is left unread: `executable_incompatible` and
`executable_version_check_failed` are a reload's to say.

```sh
jason plugin validate ./my-plugin --human
```

**By hand.** The plugin host is a mode of the same executable and the envelope is public, so you can
drive one invocation yourself without going near the runtime's state:

```sh
cat invocation.json | jason plugin-host --protocol 1 --plugin my-plugin --operation echo.run --correlation dev
```

Write `invocation.json` to the shape in §10, with `"root"` pointing at your package directory. A
hand-written envelope may set `"digest": null` — the host then skips the verification, runs the
package as it is on disk, and says so with a `digest_unverified` line on stderr. The runtime always
sends a digest, so this is strictly a development path. Export the granted variables in your shell
first, since `host.env` reads the process's own environment. The outcome comes back on stdout as one
JSON object, the diagnostics on stderr as JSON Lines, and the exit code says whether the protocol
completed.

**The shape to copy.** `plugins/ntfy/` in this repository is the smallest complete, valid package —
manifest, `main.js`, a grant and every outcome its contract defines; `plugins/reply/` adds local modules
under `modules/` and implements every published operation. Read either before you write your own.

**Against the published vectors.** The argument and answer fixtures under `docs/contracts/fixtures/`
are the operations' own examples; §7 says how to drive one through the host by hand.

## 13. Known limitations of this version

- **Windows: only `.exe`, `.com` and npm's own cmd shim.** A bare name that resolves only to a `.bat`
  or a `.ps1` — or to a `.cmd` that is anything other than the shim `npm install -g` writes today — is
  `executable_not_runnable`, because starting one means `cmd.exe` interprets the arguments, the shell
  the argument-array rule exists to exclude. The one exception is that shim, which every Node-based
  vendor CLI installed by npm resolves to: the runtime reads it, takes the entry script it names, and
  starts `node.exe <entry script> <your arguments>` through the argument array, so no shell is
  involved at any point. Before the script such a shim may hand node exactly one option, `--no-deprecation`, once, and
  the runtime hands it to node in the same place; a shim with any other option there is refused. For a target with no
  shebang — an executable the package ships, such as
  `bin/claude.exe` in `@anthropic-ai/claude-code` — npm writes a shorter shim that starts the target
  itself, and the runtime reads that form too: it starts the executable with `<your arguments>` and
  nothing in front of them, never the shim, and only where the target's name ends in `.exe` or `.com`;
  a `.cmd`, `.bat`, `.ps1` or any other target is refused, because Jason starts programs, never shells,
  and a target the disk does not hold is `executable_missing`. It is the **last** resort, never the
  first: the search path is walked to its end, any `.exe` or `.com` in any directory wins outright, and
  only then is the first `.cmd` that was found read. Every one of these has to hold, and a file that
  breaks one is refused with that rule named:
  - the file is at most 8 KiB and matches one of npm's two current `:find_dp0` templates —
    the one that hands an entry script to node, held to its four marker lines and its call line, or the one
    whose call is the target alone, held line for line — so an older template, whose markers are missing, or a call
    line neither form holds, is refused;
  - the package is one directory under `node_modules`, or two for a **scoped package**
    (`node_modules\@scope\name\…`), and each of them reads as a name before any path is built from it —
    the scope as `@` and a package name, the package as a package name — so a segment that is not a
    name at all, such as `..`, a drive letter, a bare `@` or a scope under a scope, is refused with its
    rule;
  - that package's own `package.json` maps **this declared name** to **this same entry**, either as a
    `bin` object keyed by the name or as a bare `bin` string on a package whose own `name` is the
    declared name, or `@scope/` and the declared name for a scoped package — no other shape is read;
  - the entry lies inside the package directory as the disk really holds it, followed link by link
    from that directory down — so a `..` in the entry path is refused, and so is a junction or a
    symbolic link that leaves the package, at `node_modules`, at the scope, at the package itself, at
    any directory inside it, or at the entry file;
  - for a shim that hands an entry script to node, `node.exe` is found beside the shim or on the same
    search path, and recorded as an absolute path.

  What the name resolved to is visible in `plugin list` and in the envelope as `launch`, and every
  `host.exec` line records it.

  Resolving a shim means the runtime now reads a file to decide what to start, which it did not do
  before. It does not widen who can substitute the program — anyone who can write npm's directory can
  already replace an `.exe` on the search path — but it is a new kind of trust, so it is narrow on
  purpose: npm's template, the package's own `bin` entry as a cross-check, the entry script held
  inside the package directory, an absolute interpreter or a program image by its name, and the whole
  thing re-read at every reload, never remembered from the last one. A file that deviates in any of
  those is refused with the rule it broke, exactly as a `.cmd` is refused today.
- **Proxies come from the base environment.** `HTTP_PROXY`, `HTTPS_PROXY`, `NO_PROXY` and their
  lowercase forms are passed through and honoured; there is no proxy configuration of Jason's own and
  no custom TLS.
- **`host.http` is deliberately narrow**: `GET` and `POST`, exact hosts with no wildcards, text
  bodies only — no binary, no streaming — no automatic redirects, no cookies, no injected
  credentials.
- **`host.appendLine` checks, then opens.** A symbolic link or a junction in the file's place is refused. A hard link is
  not: it is a plain file to the check, and the line goes where it points. Between the last check and the open another
  program running under the same account could put a link there, or swap the directory or one of its ancestors, and the
  line would follow it. The host makes no link; a program granted to `host.exec` can.
- **Invocation directories are kept.** `~/.jason/work/plugins/<invocation_id>/` holds `stderr.log`
  and nothing else, and nothing is cleaned up in this version.
- **One installed version per id**, because the id is the directory name. Two plugins may implement
  the same operation; which one a campaign uses is a routing question: a route names the plugin, per
  campaign or for the whole installation.
- **No cascades reach one step only.** A subscription passes over a line a plugin wrote and a line about a work item
  a plugin created (§17), but not what follows from that work: a work item a plugin created may run a role, and a line
  that names that item is passed over whoever wrote it, but what the role creates afterwards — new work items, new
  contacts, its lines on other entities — is the role's own work and is handed to subscribers as any work's is, although
  a handler caused it at one remove. A subscriber granted the `workitem` family can therefore feed itself
  through a role; nothing in this version follows a cause further back, or bounds how often a kind's chains run.
- **Notification plugins are not routed**: a route to one is refused at activation with
  `route_plugin_kind_not_invocable`; they are reached through the `Notifications` settings instead (§14).
- **A release's own packages are installed and updated by a command; no signing, no trust model.** Any other package
  is installed, and updated, by copying a directory; `jason plugin remove` takes any package off.
- **The catalog is read, not installed from.** `plugin search` and `plugin info` say what the plugin store lists; an
  entry that is not a package a release publishes, an outside author's or one coming soon, is installed by no command.

The operations themselves, with their schemas, fixtures and the dialect they are written in, are in
[docs/contracts/](contracts/README.md). Nothing else is part of the contract: Jason's own design notes are
not published, and this guide and those documents are the whole of what a plugin is held to.

## 14. Writing a notification plugin

A notification plugin carries Jason's pointer — how many approvals and questions are waiting, how many replies came in,
whether protective actions failed, accounts have events Jason did not read, provider blocks are open, items wait on a
daily limit of launches or emails bounced, and where to look — to a service a person reads. It is invoked for one thing, the delivery contract
[`notification.send`](contracts/notifications/notification.send.md), by the runtime's own notifier, and only when an
operator has named it under `Notifications:Plugins:<id>`, which `jason notification name` writes and `jason notification
test` checks ([notifications.md](notifications.md) §9). No work item names it and no route reaches it.
[`plugins/ntfy`](../plugins/ntfy/README.md) is the reference.

**The manifest.** `kind: notification`; `contracts.operations` lists the versions of the delivery contract it speaks,
which this build reads as `[1]`; and no `operations` list, because it implements no canonical operation:

```yaml
manifest_version: 1
id: my-notifier
version: 1.0.0
kind: notification
contracts:
  protocol: [1]
  operations: [1]          # the delivery contract notification.send, version 1
capabilities:
  http:
    hosts: [notify.example.com]
  env:
    variables: [MY_NOTIFIER_TOKEN]
binding:
  type: object
  properties:
    channel: { type: string, minLength: 1, maxLength: 64 }
  required: [channel]
  additionalProperties: false
```

A notification plugin that declares no version of the delivery contract is recorded as `not_attempted`,
`not_declared` — listed, never invoked, and never left out silently.

**What it is handed.** `operation` is `notification.send`; `input` is `{ title, message, counts: { approvals,
decisions } }`, where `message` is one line ready to send; `context.binding` is the operator's binding; the context
names no campaign, work item or attempt. **What it answers:** `{ result: { receipt } }` with the service's own id for
the message, or `{ result: {} }`; a result outside the contract is recorded as an ambiguous failure, because the
pointer may have arrived. A failure is one of three codes — `notification_unreachable` (transient: the runtime tries
once more, thirty seconds later), `notification_refused` and `notification_unauthorized` (permanent) — thrown with
`host.fail`.

**The binding names an account, never a credential.** A field named like a credential at any depth is refused before
anything starts, as `binding_invalid`, and so is a binding the manifest's own `binding` schema refuses, and one whose
destination resolves to no setting the plugin declares, or to another of its settings: a key a `destination_key`
template makes of it holds `__` or `:`, or is another setting's, so the plugin would read nothing set for that channel,
or the value of another setting, and no verb could set it. A secret is
read with `host.env` from a variable the manifest declares under `capabilities.env` and the operator grants, or with
`host.config` from what the operator wrote under `Plugins:Config:<id>`; it is sent
in a header, and never logged or returned. A channel that delivers to more than one place names the place in its
binding's `destination` and reads a key of its own for each, which its manifest declares with `destination_key` (§3).
Declare every key you read under `config` (§3): that is what lets a person's Plugins page draw a field for it, mark a
secret, and say it is missing before the first notification fails.

**A self-hosted service.** `capabilities.http.hosts` names the hosts the package may reach, and a grant can only
narrow it unless the manifest says `any_granted_host` (§9). A plugin for a service people also run themselves names the
public host. Where the manifest does not say the word, an operator who runs their own edits `hosts` in their copy,
grants the same host, and names the server in the binding; the edit changes the package's `sha256:` digest, so their
copy is a package of its own. Where it does, the operator grants the host by name and names the server in the binding,
and the package stays the one that was published.

**The outcomes a person sees** are the `notification_sent` line's: `delivered` with the receipt, `failed` with the
code and class, or `not_attempted` with `unavailable`, `not_declared` or `binding_invalid` — in `jason runtime status
--human`, and in `jason status`'s `notifications` check.

**Testing it.** A loopback server stands in for the service. Grant `127.0.0.1:<port>` and put that host in a copy of the
manifest, or grant it alone where the manifest says `any_granted_host`, then invoke the package through the plugin host
the way §12 describes, with an input like the one above. The ntfy package's own tests do the latter, end to end.

## 15. Writing an events plugin

An events plugin is a provider plugin that also reads what happened in its accounts: a thread that moved, a reply the
provider detected, an invitation accepted, a message that bounced, a message the account sent. It is invoked for the
events contract [`events.read`](contracts/events/events.read.md) by the runtime itself, once for each page of a read,
with the binding of the account it reads; no work item names it and no route carries it. A read belongs to no
campaign, and the runtime finds the campaigns an event concerns by the identifiers your operations pinned or, where that
finds none, by the contact pinned at the plugin, through every campaign that is not archived and holds them as a
member; a message the account sent is found by its provider campaign alone, and never by the person.

**The manifest.** `kind: provider`, its `operations` as ever, and the events contract version it speaks:

```yaml
contracts:
  protocol: [1]
  operations: [1]
  events: [1]              # the events contract events.read, version 1
```

**What it is handed.** `operation` is `events.read`; `input` is `{ cursor, since, until, limit }`, every field present:
a cursor your plugin returned with an earlier page, or a moment to read from by date, with `until` the end of a range
or `null`; `limit` is at most 100. `context.binding` is the route's binding, and the context names no campaign, work
item or attempt.

**What it answers.** `{ result: { events, cursor, has_more } }`: the events of the page in the provider's order, a
cursor to read on from — always, even when the page is empty — and whether more follow now. Every event is one of five
closed kinds of identifiers, moments and the provider's own flags; a subject, a preview or a name is refused with the
whole page. The cursor is yours: 1 to 2048 printable ASCII characters with no space, which the runtime stores and hands
back unchanged and never reads. Say who moved a thread with `moved_by` — `other_side`, `account`, `provider`, or
`null` only where the provider cannot say — because only a move by the other side reads as a reply, and Jason's own
replies, categories and read flags move threads too. Name a thread that moved as `conversation.list` names it — its
`thread` the thread's `external_id` there, its `occurred_at` the moment the thread last moved, which `conversation.list`
reports as `last_activity_at`, to the millisecond — so that a move both reads find is said once. Keeping the two moments
the same is your plugin's to do, since the runtime cannot tell a second moment from a second move: one move given two
says the reply twice, and once its responder has ended wakes another. Name under `campaign`
the provider campaign a moved thread belongs to wherever the provider keeps one, by the identifier `campaign.get` pins,
and `null` only for a thread outside every provider campaign: the runtime leaves a campaign's inbound read to your
plugin on the strength of that. A move that names no campaign reaches, by the person, every campaign that is not archived
and holds them as a member; naming the campaign is still the right course, because the first rule decides alone when it
finds one, and because a reply that names no campaign is taken as a campaign's own where that campaign alone had
written to the person before it, as the reply to a direct send is: a sequence's thread left unnamed would be answered
by a campaign that never wrote in it. Report a message sent as the account, by whoever sent it,
as `message_sent` where you can give the moment the message was sent, and otherwise leave it out; never as a move by
the other side. Name under `campaign` the provider campaign it belongs to, by the identifier `campaign.get` pins, and
give as `occurred_at` the moment it was sent, the same at every read: a send reaches a campaign by that identifier
alone, one that names none reaches no campaign, and one given two moments is said twice. Return no `external_ids`: a
read pins nothing.

**Reading by date.** With `since`, return across the pages your cursors chain every event at or after it (and before
`until`); page a provider that pages only by offset newest first until the last item's moment passes `since`, and
answer what a provider holds when it holds less.

**Failures,** thrown with `host.fail`: `events_unreachable` (transient), `events_unauthorized`, `events_unsupported`
and `events_cursor_unknown` (permanent) — the last for a cursor your plugin can no longer read, after which the runtime
reads by date. Any other failure, the host's own codes of §8 included, is answered `result_invalid`.

**How the runtime reads.** Every account a route binds at a provider that declares the contract is read on the
installation's cadence, `Dispatcher:EventsCadenceSeconds` — ten minutes unless set otherwise — and at once when the
runtime starts: up to twenty pages a read, one child each, the first read of an account reaching thirty days back. After
`events_unauthorized` or `events_unsupported` the next read is a day off, and comes sooner once a reload changed your
plugin's settings, grants, package or status, and after `events_unauthorized` also once an operation of the account
succeeds ([events](events.md) §5). The fixtures under
[`contracts/fixtures/events.read/`](contracts/fixtures/events.read/) are what to check a plugin against.

## 16. Subscriptions: declaration, grant, order

A plugin may ask to be handed journal lines of the kinds it names. Like a capability, that takes two parties: the
manifest declares the kinds, and the person grants them. Which kinds a plugin may name is the runtime's list of journal
kinds; a kind the runtime does not write, or one it keeps to itself, is refused when the package is read.

**The declaration.** `subscriptions` is a list of journal kinds, each named once:

```yaml
manifest_version: 1
id: my-forwarder
version: 1.0.0
kind: subscriber
contracts:
  protocol: [1]
subscriptions: [workitem_failed, campaign_created]
```

A plugin of `kind: subscriber` does nothing else: it implements no canonical operation, delivers no notification and
reads no provider's events, so it carries no `operations`, `contracts.operations`, `contracts.events`, `arguments`,
`templates` or `settles_by_key`, and it must declare `subscriptions`. A provider or a notification plugin may declare
`subscriptions` as well, and that changes nothing else about it: a route reaches a provider that subscribes exactly as
one that does not, and its status decides both its routed work and its subscriptions. A kind the runtime does not write
is `subscription_kind_unknown`; one the runtime writes but no plugin may subscribe to is
`subscription_kind_not_subscribable`. Both are package problems, so either rejects the whole reload.

**The grant.** `Plugins:Grants:<id>:Subscriptions` lists the kinds the person admits the plugin to, out of those it
declares (§9):

```json
{
  "Plugins": {
    "Grants": {
      "my-forwarder": { "Subscriptions": ["*"] }
    }
  }
}
```

`*` admits every declared kind and nothing more. A kind the manifest does not declare admits nothing and is a
`grant_unrequested` warning at `grants.subscriptions[i]`; it does not make the plugin unavailable. A declared kind
nobody granted is simply not admitted, and is no problem. The grant is resolved at the load and frozen with the plugin,
so a change written by hand takes effect at the next `jason plugin reload`, and one made with
`jason plugin grant <id> --subscription <kind>` or `jason plugin revoke` is in force at once (§9).

**The order.** Every kind that at least one plugin is admitted to has one chain: the plugins handed its lines, one
after another. `Subscriptions:Order:<kind>` says who goes first:

```json
{
  "Subscriptions": {
    "Order": {
      "workitem_failed": ["my-forwarder", "my-auditor"]
    }
  }
}
```

The ids listed come first, in the order written; every other plugin admitted to that kind follows in plugin-id order.
A kind with no list, or with an empty one, runs in plugin-id order alone. A plugin that loaded `unavailable` keeps its
place in a chain: its availability is decided again only at the next load. The order is read when the runtime starts
and at each plugin reload, and never in between, so plugins, grants and chains always change together.

An order that names a plugin holding no admitted subscription to that kind — one that is not installed, whose manifest
does not declare the kind, or that the settings do not grant it — is `subscription_order_ungranted`, and the message
says which. Like a route to a plugin the reload does not have, it rejects the whole reload with both the plugin and the
route snapshots kept; edit the order before reloading. An order the settings cannot hold at all — a key that is not a
journal kind a plugin may subscribe to, an entry that is not a plugin id or is listed twice, text where a list belongs —
stops a start, naming the setting, and rejects a reload with `subscriptions_settings_invalid` at the setting's path. A
reload refused for both a route and an order names both. Neither problem names what was written, only where.

## 17. Writing a subscriber

A subscriber is handed journal lines of the kinds it was granted (§16), after the runtime wrote them. It is invoked for
the subscription contract [`subscription.handle`](contracts/subscriptions/subscription.handle.md) by the runtime's own
subscription runner; no work item names it and no route carries it. The contract page says what a handler is handed and
what it may answer; this section says how the runtime runs the chains.

**What it is handed.** `operation` is the line's kind, so one `main.js` tells the kinds it subscribes to apart as a
provider tells its operations apart; `input` is `{ line, envelope, attempt }`: the line as `journal.list` returns it,
the envelope the last handler before it that succeeded returned — the empty object where none did, so for the first — and how many times this plugin has been
handed this line in this chain's record, this time included; a rewind opens a new chain, which counts from 1 again. The correlation id is the line's id, and the context names no campaign, work item
or attempt. A handler granted a Runtime API family (§9) carries a door for the line, and reads and writes Jason through
`host.call` (§6).

**What it answers.** `{ result: { envelope } }`: an object, handed as it stands to the next handler and kept with the
chain's run when no handler after this one succeeds. It pins no identifier, and an envelope longer than
`Subscriptions:EnvelopeBytes` — 64 KiB unless set otherwise, in bytes of the compact JSON the runtime writes to the handler — is refused against the handler
that returned it, as `subscription_envelope_too_large`; an answer of any other shape is `subscription_answer_invalid`.

**One line of a kind at a time, in the journal's order.** A kind's chain takes its next line only when the one before
it has ended, and a kind is taken up to fifty lines at a turn before the next scan offers it again; different kinds run
side by side, so two handlers may write one file at the same moment, and `host.appendLine` (§6) keeps each line whole.
`Subscriptions:MaxParallel` — 2 unless set otherwise, at most 16 — is how many handlers, one child each,
run at once across every kind. Each handler is given the contract's own timeout of an hour, lowered to the plugin's own
`limits.timeout_ms`.

**At least once.** The runtime records each handler's start before the child exists and its outcome after it ends, so a
runtime stopped in the middle of a chain writes nothing more, and the next start runs the chain for the same line again
from its first handler, each handler that was handed the line before seeing `attempt` above 1. A handler that had failed
for good is passed over: its failure stands, and is said when the chain ends, also where the plugin has left the chain
meanwhile. Only a rewind hands it the line again. An effect a handler
causes is one it can tell it already caused. A turn that cannot finish for a reason of the runtime's own is logged, once
for as long as the same failure repeats, and the kind holds no child and is not offered again, from the same line, until
a wait has passed: `Subscriptions:RetryBackoffSeconds` after the first such turn, doubled after each one in a row and
held to an hour, and back to the first wait once a turn of the kind ends without one. `jason subscription list` says when
that wait ends, as `rest_until`, while it lasts. The wait is kept in memory, so `rest_until` is null after a restart,
which offers the kind at once, and it is not `in_flight.retry_at`, which is a handler's own retry within a chain.

**Failures.** A `transient` failure is tried again by the same handler, with the envelope as it stood before it, up to
`Subscriptions:TransientRetries` times — 3 unless set otherwise. The first wait is `Subscriptions:RetryBackoffSeconds` —
30 unless set otherwise, the same number that paces a turn that could not finish — and each one after doubles it, held
to an hour; a chain waiting out its backoff holds no child, so other kinds run meanwhile, and the kind waits at that
line, the handlers after this one with it. Every other class, and a transient one whose retries are spent, is final for
that handler and that line, and keeps the line from nobody: the handlers after it are handed the line, with the envelope
as it stood before the one that failed. When the last handler has ended, the runtime writes one `subscription_failed` line
for each handler that failed, naming the kind, the line, the plugin, the class, the code and the attempts — never the
envelope or the failure's message — and the kind moves on to its next line. A chain whose handlers all succeed writes no
journal line. To hand a line again to the one that failed, a person rewinds the kind, which hands it to every handler
again; a rewind ends the chain it
overtakes, which writes nothing more and hands the line to no further handler. Where a load leaves the kind with no subscriber in the middle of a chain,
nobody hands the line again, so the failures it had are written.

**A plugin that cannot run.** A member of a chain that loaded `unavailable` keeps its place (§16), and its kind waits at
the line it reached, logged once for each load, until a reload makes the plugin available or takes it out of the chain.
That is not a failure of the line, so nothing is written for it.

**The position.** Each kind has a position in the journal: the line it stands after, of any kind. A kind first admitted
by a load stands after the journal's last line then, never at its beginning; then after each line of the kind its chain
finished with; and after a rewind, after the line before the first one it hands again. The position is read afresh
before each line and moved only by the end that read it, so a rewind of the position during a turn is seen at the next
line, never later. A kind no chain holds any more loses its position, and starts afresh if a later load admits it again.
How a person reads where a kind stands, reads its chains' record and rewinds it is in the `subscription` section of
[docs/runtime-api.md](runtime-api.md).

**No cascades.** A line written by a plugin — its actor is `plugin`, as everything a handler writes through `host.call`
is — and a line about a work item a plugin created are passed over: the position moves past them, and no handler is
invoked and no run recorded for them. What a handler does is therefore never handed to another handler as a new line.
The rule reads one step only (§13): a work item a plugin created may run a role; a line that names that item is passed
over whoever wrote it, but what the role creates afterwards — new work items, new contacts, its lines on other entities —
is the role's own work, handed out as any work is.

**The record.** The runtime keeps a record of each chain it started — its line, each handler's attempts and outcomes,
the first failure where any handler failed, which makes the whole record `failed`, and the envelope the last handler that
succeeded returned, none where no handler did — and keeps `Subscriptions:RunRecordsPerKind` of them for each kind, 1000 unless
set otherwise; the oldest beyond that are deleted when the kind's next chain starts, and a chain in flight is never
deleted. The lasting record of each failure is its `subscription_failed` line. The numbers under `Subscriptions` apply
live; the order is read at a start and at each reload (§16).

**The smallest complete subscriber.** [`plugins/journal-forwarder`](../plugins/journal-forwarder/README.md) is a
`kind: subscriber` package of one `main.js`: for each line it is handed it POSTs the line, the envelope and the attempt
as JSON to one URL the person names, under `host.http` and a granted host, adds the same JSON as one line to a file in a
directory the person grants, under `host.appendLine`, or does both, and answers the envelope it was handed unchanged. It declares every kind the catalog lets a plugin subscribe to, the person narrows them by the
grant, and it takes no Runtime API family and so no `host.call`. Its README is the operator's page, and its failure
codes (`forwarder_unreachable`, `forwarder_unauthorized`, `forwarder_refused`, `forwarder_receiver_missing`,
`forwarder_url_invalid`) show how a handler's own codes sit under the five classes.

## 18. Sending a person's feedback

A provider may carry a person's feedback on Jason — a problem, an idea or a question they read and agreed to send — to
the team that makes it, as a request under that person's own account at the provider. It is invoked for the feedback
contract [`feedback.send`](contracts/feedback/feedback.send.md) by the runtime itself, once for each item a person
sends, with the binding of the account it goes under; no work item names it and no route carries it.

**The manifest.** `kind: provider`, its `operations` as ever, and the feedback contract version it speaks:

```yaml
contracts:
  protocol: [1]
  operations: [1]
  feedback: [1]            # the feedback contract feedback.send, version 1
```

**What it is handed.** `operation` is `feedback.send`; `input` is `{ kind, title, description, idempotency_key }`, every
field present and already masked and composed by the runtime: send `title` and `description` as they are. `context.binding`
is the binding of the account the runtime chose — the global default route's, else the first account a route binds at a
provider that declares this contract, or the one the person named — and the context names no campaign, work item or
attempt. `idempotency_key` is a digest of the kind, the title and the description, the same for every send of the same
item; hand it to the provider where it takes one. Where the person added files, `input.files` lists each by `path`,
`name` and `size`, up to ten: the runtime has read none of them, and none is masked. Make the request first, then add each
file to it, in order, one call a file, reading it from its path as given; give the call that makes the request at most
60 seconds of the budget and the files the rest.

**What it answers.** `{ result: { id, status, created_at } }`: the provider's identifier of the request, where it stands
in the contract's words, and when it was made; with files, `files` too, one `{ path, outcome }` for each in the input's
order, `attached`, `not_attached` or `unknown`. A request made is answered as one whatever became of its files, and a file
is never tried twice. Where the item has files and the plugin cannot add a file with the tools installed for it, answer
`feedback_files_unsupported` before making any request. Return no `external_ids`: a send pins nothing.

**Failures,** thrown with `host.fail` under the codes and classes the contract declares. Only `feedback_outcome_unknown`,
`ambiguous`, says a request may have been made; the runtime then keeps the preview from being sent again. After
`feedback_refused`, `feedback_requester_unresolved` and `feedback_failed` the runtime hands the item to the person to post
themselves. A failure under a code the contract does not declare, or under a class it does not declare the code with,
the host's own codes of §8 included, is read by its class: `ambiguous` as `feedback_outcome_unknown`, `transient` as
`feedback_unavailable`, and any other as `feedback_failed`. A success the contract refuses is taken as
`feedback_outcome_unknown`: the provider answered, so the request may stand.

**How the runtime sends.** Never by itself and never twice: a person sends a preview they read, by its mark, and the
runtime invokes the plugin once for it, keeps the answer, and answers a second send of the same mark from what the first
returned. The fixtures under [`contracts/fixtures/feedback.send/`](contracts/fixtures/feedback.send/) are what to check a
plugin against.
