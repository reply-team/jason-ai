# The Apollo plugin

People found in the database of [Apollo](https://www.apollo.io) by job title, seniority, place, company, industry and
company size, with their work email addresses, and landed as a campaign's audience.

## What it does

| Operation | What it asks Apollo | Cost |
|---|---|---|
| [`audience.preview`](../../docs/contracts/operations/audience.preview.md) | how many people match, and 25 of them (`mixed_people/api_search`) | free |
| [`audience.search`](../../docs/contracts/operations/audience.search.md) | who matches (`mixed_people/api_search`), then the addresses of those it takes (`people/bulk_match`) | the first is free, the second **1 credit a person** |
| [`audience.availability`](../../docs/contracts/operations/audience.availability.md) | the credits left (`usage_stats/credit_usage_stats`) | free |

A search ends inside its call, so [`audience.search_status`](../../docs/contracts/operations/audience.search_status.md) and
[`audience.search_cancel`](../../docs/contracts/operations/audience.search_cancel.md) have nothing to read or stop: they
answer `search_not_found`, and Jason never makes them for an Apollo search. Apollo's API lists no values for its filters, so
`jason audience filter-values` answers `plugin_operation_unsupported`; the definition below says what each filter takes.

It sends no message and performs no other operation, so another provider goes on sending for the campaign.

## What a search costs

One Apollo credit for each person whose details Apollo gives, by [its price list](https://docs.apollo.io/docs/api-pricing);
a workspace on an older plan may pay another price. **A search never pays for more people than its `count`**, and Jason asks
you to approve it, with its count and definition, before anything is spent, unless you gave that audience an allowance.

Apollo's free search names people without a way to reach them. The plugin chooses from it before it pays: it takes only
people Apollo has a verified email address for, and one person of a company unless `people_per_company` says more. It may
still land fewer than it pays for: the free search tells companies apart by name alone, and a person whose address Apollo
then does not give is left out.

**After a lost answer nothing is asked again.** The people in an answer that never arrived may have been charged for.

- Lost at the first addresses: the work item ends with `provider_answer_lost`, and Jason's next attempt searches nothing and
  says the same. Look at the credit usage in Apollo's settings, then make a new search if you want one.
- Lost, refused or limited later on: the people already paid for still land, and the search ends there, so it may hold fewer
  than you asked for. The plugin's log says that it was cut short and how many more credits may have been spent.

**Asking for more of the same audience may pay for the same people again.** Apollo is not told whom an earlier search found.
Raise `people_per_company`, or change the definition, such as another place or company size.

**About 500 people is the most one search takes**, since Apollo gives ten addresses a request. A free Apollo account is given
20 such requests a minute, so there it is about 200.

## The definition

```json
{ "job_titles": ["head of operations"], "company_sizes": ["51-200", "201-500"], "places": ["france"] }
```

At least one of these. A person matches when they match every key given, by any of its values.

| Key | What it takes |
|---|---|
| `job_titles` | up to 25 titles held now. Similar titles are not taken, so name each one you want |
| `seniorities` | any of `owner`, `founder`, `c_suite`, `partner`, `vp`, `head`, `director`, `manager`, `senior`, `entry`, `intern` |
| `places` | up to 25 cities, US states or countries the person lives in |
| `company_domains` | up to 50 company domains, with no `https://` and no path. Apollo matches an employer now **or before**, so somebody who has left may be among them |
| `industries` | up to 25, exactly as Apollo writes them, such as `information technology & services` |
| `company_sizes` | any of `1-10`, `11-50`, `51-200`, `201-500`, `501-1000`, `1001-5000`, `5001-10000`, `10001+` |
| `company_places` | up to 25 cities, US states or countries the company has its headquarters in |

A value Apollo does not know finds nobody and costs nothing. **Preview the definition first**: it is free, and it counts the
people with a verified address, before `people_per_company` is applied.

The address is the person's work address; a personal one is never asked for. With `"include_without_email": true` people
without an address are taken too, to be reached on LinkedIn, and each costs a credit as well.

**Phone numbers are not taken.** Apollo delivers a number later, apart from its answer. A search with `"find_phones": true`
is refused with `capability_not_offered`, and nothing is spent.

## What you need

- **An Apollo account.** Every plan includes the API. A free account has to be registered with a work email
  address to search people and get their addresses, and Apollo may ask more of it.
- **An API key**, which an admin of the Apollo account makes under Settings, Integrations, API Keys
  ([Apollo's page](https://docs.apollo.io/docs/create-api-key)). Give it these three endpoints; a master key is not needed:
  - `api/v1/mixed_people/api_search`
  - `api/v1/people/bulk_match`
  - `api/v1/usage_stats/credit_usage_stats`
- **A Jason release that publishes the package**, from 0.54.0 on.

## Setting it up

The Plugins page of Jason Desktop can install the plugin, take the key and grant the host. It cannot send a campaign's
searches to Apollo: step 4 is done on the command line.

**1. Install the package.**

```sh
jason plugin install apollo
```

**2. Give it the key.** The command asks for it without showing it, and never takes it as an argument:

```sh
jason plugin set-config apollo api_key --actor human:<Your name>
```

This writes the key to Jason's settings file. To keep it out of that file, set `APOLLO_API_KEY` in the runtime's environment
instead, restart the runtime, and add `jason plugin grant apollo --env APOLLO_API_KEY --actor human:<Your name>`.

**3. Grant it Apollo's API**, the one host it asks for:

```sh
jason plugin grant apollo --http api.apollo.io --actor human:<Your name>
```

**4. Send searches to it.** For every campaign:

```sh
jason route set --global --operation audience.search --plugin apollo --actor human:<Your name>
```

or for one, which also outranks a default route that campaign has of its own:

```sh
jason route set --campaign <cmp_id> --operation audience.search --plugin apollo --actor human:<Your name>
```

The one route serves the preview and the credits too. Everything else the campaign does goes where it went before.

**5. Try it**, for free:

```sh
jason audience availability --campaign <cmp_id> --human
```

**Then a search.** Start the campaign first if it is still a draft: a draft's work waits, so the search would never come to
you for approval.

```sh
jason campaign start <cmp_id>
```

This starts Jason's own work on the campaign, and nothing at a provider. Jason's manager looks the campaign over now, and again
when the search ends, and may have messages prepared for the people it found. A message to a person waits for your approval
unless you chose to let messages go on their own. `jason campaign pause <cmp_id>` holds the campaign again.

The search, of at most five people, waits for your approval and then spends up to five credits:

```sh
jason workitem create <cmp_id> --kind provider_op --operation audience.search --input '{"definition":{"job_titles":["head of operations"],"places":["france"]},"count":5}'
```

Windows PowerShell 5.1 strips the quotes inside the JSON; use PowerShell 7 or Git Bash for the last one.

## When it fails

| Code | What it means |
|---|---|
| `unauthorized` | no key is set |
| `capability_not_granted`, `http_host_not_allowed` | step 3 was not done |
| `provider_blocked`, credential | Apollo does not accept the key, or the key lacks one of the three endpoints, or the plan does not include the API; Apollo's own code is in the message |
| `provider_blocked`, billing | the credits are used up: wait for the next cycle, or buy more |
| `feature_unavailable` | Apollo charged for people and gave no address for any of them: see the plan and the credits left |
| `rate_limited`, `provider_unavailable` | passing, and nothing was spent; Jason tries again by itself |
| `provider_answer_lost` | an answer was lost and may have been charged for; nothing is asked again, as above |
| `definition_rejected` | Apollo refused the definition, or it is too long for one request; nothing was spent |
| `capability_not_offered` | the search asked for phone numbers |

## What leaves the machine, and what is kept

Requests to `api.apollo.io`, with the filters in the query of a URL, which Jason does not log, and the key in the `x-api-key`
header, never in a URL. The people whose addresses are asked for are named by Apollo's own identifiers. The plugin writes no
address, name, value of a definition or key to a log: only how many people were paid for and kept, and the credits spent.

Apollo's identifier of a person is kept as theirs. Its record of them is kept too, without your Apollo workspace's own data
on their company; on a very large search some records are left out, never the people.
