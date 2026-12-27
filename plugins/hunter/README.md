# The Hunter plugin

The people at a list of companies, with their work email addresses, found by [Hunter](https://hunter.io) and landed as a
campaign's audience. You give the companies by web domain; Hunter gives the people it knows there.

## What it does

| Operation | What it asks Hunter | Cost |
|---|---|---|
| [`audience.preview`](../../docs/contracts/operations/audience.preview.md) | how many people it knows at each company (`email-count`) | free |
| [`audience.search`](../../docs/contracts/operations/audience.search.md) | the people of each company, in your order, until the count is reached (`domain-search`) | credits |
| [`audience.availability`](../../docs/contracts/operations/audience.availability.md) | the credits left (`account`) | free |

A search ends inside its call, so [`audience.search_status`](../../docs/contracts/operations/audience.search_status.md) and
[`audience.search_cancel`](../../docs/contracts/operations/audience.search_cancel.md) have nothing to read or stop: they
answer `search_not_found`, and Jason never makes them for a Hunter search.
[`audience.filter_values`](../../docs/contracts/operations/audience.filter_values.md) answers `capability_not_offered`:
Hunter's API lists no values for its filters, and the definition below names them all.

It sends no message and performs no other operation, so another provider goes on sending for the campaign.

## What a search costs

Hunter charges **1 credit for every 10 addresses returned, rounded up for each company**. So one person at each of 50
companies costs up to 50 credits, and ten people at each of 5 companies costs up to 5. A company where Hunter knows nobody
costs nothing.

**From January 12, 2027**, by Hunter's own notice, a search filtered by seniority, job title or verification status costs 1
credit for each address returned. The plugin cannot say a price beforehand; Jason asks you to approve a search, with its
count and definition, before anything is spent, unless you gave that audience an allowance.

**A lost answer is not paid for twice.** Hunter charges nothing for "a repeat of the same search in the same billing
period", so when the first answer is lost, Jason's next attempt makes the same requests again and gets the same people. Where your
billing period may have renewed in between, the plugin searches nothing and the work item fails with
`provider_answer_lost`; look at the usage on your Hunter dashboard, then make a new search.

**People already paid for always land.** Once Hunter has charged for a company, a lost answer, a limit, spent credits or the
time running out ends the search there, so it may hold fewer people than you asked for. The plugin's log says that it was cut
short. In the same billing period, the same search made again is charged only for what the first one did not reach.

## The definition

```json
{ "domains": ["northwind.example", "kavali.example"], "department": ["sales", "executive"], "seniority": ["executive"] }
```

| Key | What it takes |
|---|---|
| `domains` | required: 1 to 50 company domains, with no `https://` and no path |
| `department` | any of `executive`, `it`, `finance`, `management`, `sales`, `legal`, `support`, `hr`, `marketing`, `communication`, `education`, `design`, `health`, `operations`, `product`, `research`, `consulting`, `administrative`, `procurement` |
| `seniority` | any of `junior`, `senior`, `executive` |
| `job_titles` | up to 25 titles, matched on whole words; no comma inside one |
| `decision_maker` | `true`, or left out |
| `verification_status` | any of `valid`, `accept_all`, `unknown`: Hunter's own check of the address |

`people_per_company` is 1 unless you say more, up to 100; a free Hunter plan gives at most 10. Without
`verification_status` an address Hunter could not verify may be among those found: ask for `["valid"]` to take only the
verified ones.

**The preview** counts whole companies, or companies filtered by `department` alone or by `seniority` alone. Hunter's free
count knows no other filter and no two together, so for those the preview answers no count. It never shows a sample.

**Asking for more of the same audience** finds the same people first: Hunter has no way to skip people already found.
Raise `people_per_company`, or search other companies.

## What you need

- **A Hunter account and an API key.** Sign up at <https://hunter.io>; the free plan includes the API and 50 credits a
  month. Copy a key from the API keys page of the dashboard, <https://hunter.io/api-keys>. The key spends the credits of its
  team. Hunter deletes the keys of free accounts left unused for a long time.
- **A Jason release that publishes the package**, from 0.54.0 on.

## Setting it up

The Plugins page of Jason Desktop can install the plugin, take the key and grant the host. It cannot send a campaign's
searches to Hunter: step 4 is done on the command line.

**1. Install the package.**

```sh
jason plugin install hunter
```

**2. Give it the key.** The command asks for it without showing it, and never takes it as an argument:

```sh
jason plugin set-config hunter api_key --actor human:<Your name>
```

This writes the key to Jason's settings file. To keep it out of that file, set `JASON_Plugins__Config__hunter__api_key` in the
runtime's environment instead and restart the runtime; or set `HUNTER_API_KEY` there and add
`jason plugin grant hunter --env HUNTER_API_KEY --actor human:<Your name>`.

**3. Grant it Hunter's API**, the one host it asks for:

```sh
jason plugin grant hunter --http api.hunter.io --actor human:<Your name>
```

**4. Send searches to it.** For every campaign:

```sh
jason route set --global --operation audience.search --plugin hunter --actor human:<Your name>
```

or for one, which also outranks a default route that campaign has of its own:

```sh
jason route set --campaign <cmp_id> --operation audience.search --plugin hunter --actor human:<Your name>
```

The one route serves the preview and the credits too. Everything else the campaign does goes where it went before.

**5. Try it**, for free:

```sh
jason audience availability --campaign <cmp_id> --human
jason audience preview --campaign <cmp_id> --definition '{"domains":["example.com"]}' --human
```

**Then a search.** Start the campaign first if it is still a draft: a draft's work waits, so the search would never come to
you for approval.

```sh
jason campaign start <cmp_id>
```

This starts Jason's own work on the campaign, and nothing at a provider. Jason's manager looks the campaign over now, and again
when the search ends, and may have messages prepared for the people it found. A message to a person waits for your approval
unless you chose to let messages go on their own. `jason campaign pause <cmp_id>` holds the campaign again.

The search, of at most ten people, waits for your approval and then spends your credits:

```sh
jason workitem create <cmp_id> --kind provider_op --operation audience.search --input '{"definition":{"domains":["example.com"]},"count":10}'
```

Windows PowerShell 5.1 strips the quotes inside the JSON; use PowerShell 7 or Git Bash for the preview and the search.

## When it fails

| Code | What it means |
|---|---|
| `unauthorized` | no key is set |
| `capability_not_granted`, `http_host_not_allowed` | step 3 was not done |
| `provider_blocked`, credential | Hunter does not accept the key: make a new one |
| `provider_blocked`, billing | the account's usage limit is reached: wait for the period to renew, or upgrade |
| `rate_limited`, `provider_unavailable` | passing; Jason tries again by itself |
| `provider_answer_lost` | the first answer was lost; the next attempt repeats the search for no credit, as above |
| `definition_rejected` | Hunter refused the definition; its error id is in the message |

**Memory.** The plugin asks the plugin host for 512 MiB, the most a default installation allows
(`Plugins:Limits:MaxMemoryMb`), since the host counts every answer a search reads. An installation that lowered that ceiling
below 512 refuses the package's manifest (`field_invalid`), and that holds every plugin back: a reload is refused whole, and a
start comes up with no plugin loaded. Raise the ceiling to 512 or more and run `jason plugin reload`, or run
`jason plugin remove hunter`.

## What leaves the machine, and what is kept

Requests to `api.hunter.io` with the domains and filters in the query and the key in the `X-API-KEY` header, never in a URL.
No person is named in a request. The plugin writes no address, name, domain or key to a log: only how many people were found
and how many credits Hunter says the search used.

Hunter gives a person no identifier of their own. The identifier Jason keeps for them, which its journal shows, is a digest
of their address, not the address. Hunter's record of the person is kept beside them without its list of source pages; on a
very large search some records are left out, never the people. A LinkedIn link Hunter gives is kept as it is, and a bare
name is taken for the name in a profile link.
