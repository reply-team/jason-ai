# The People Data Labs plugin

People found in the database of [People Data Labs](https://www.peopledatalabs.com) by job title, seniority, company,
industry, company size and place, and landed as a campaign's audience.

**Proven against People Data Labs' documentation only, not yet against the real service.** Its tests run against a stand-in
that answers in the shapes [the Person Search reference](https://docs.peopledatalabs.com/docs/reference-person-search-api)
gives; what that reference leaves open is listed under
[Not yet proven](#not-yet-proven-against-a-real-people-data-labs-account).

## Before you search: what your plan gives back

| Plan | What a person found comes with |
|---|---|
| **Free**, up to 100 records a month | name, title, company, place, LinkedIn profile. **No email address and no phone number**: People Data Labs says only that it has one |
| **Pro** and above | the same, with the work email address and, where you ask for it, a phone number |

This is People Data Labs' own rule ([plans](https://docs.peopledatalabs.com/support/billing/compare-plans),
[fields](https://docs.peopledatalabs.com/docs/fields)). So on the free plan:

- An ordinary search takes only people with an email address. It buys one person, sees that the address is withheld, and
  stops: the work item fails with `feature_unavailable`, **one credit is spent**, and nobody is taken.
- A search with `"include_without_email": true` takes people without an address, to be reached on LinkedIn.

## What it does

| Operation | What it asks People Data Labs | Cost |
|---|---|---|
| [`audience.search`](../../docs/contracts/operations/audience.search.md) | the people matching the definition, until the count is reached (`person/search`) | **1 credit a person** |
| [`audience.filter_values`](../../docs/contracts/operations/audience.filter_values.md) | the values of `job_titles`, `company_domains`, `industries` and `places` (`autocomplete`) | free |
| [`audience.availability`](../../docs/contracts/operations/audience.availability.md) | the credits left, read from the answer to a search that matches nobody | free |

**There is no preview.** People Data Labs says how many people match only beside people it charges for, so counting an
audience would spend your credits, and a preview in Jason is always free. `jason audience preview` answers
`plugin_operation_unsupported` and asks nothing. Before you approve a search, its `count` is the most credits it can spend:
start with a small one.

A search ends inside its call, so [`audience.search_status`](../../docs/contracts/operations/audience.search_status.md) and
[`audience.search_cancel`](../../docs/contracts/operations/audience.search_cancel.md) have nothing to read or stop: they
answer `search_not_found`, and Jason never makes them for a People Data Labs search.

It sends no message and performs no other operation, so another provider goes on sending for the campaign.

## What a search costs

One credit for each person People Data Labs returns. **A search never buys more than its `count`**, and Jason asks you to
approve it, with its count and definition, before anything is spent, unless you gave that audience an allowance.

It may land fewer people than it buys. Jason takes one person of a company unless `people_per_company` says more, and People
Data Labs cannot be asked for that: people past the limit in one answer are paid for and left out. The plugin asks in
several small requests, each leaving out the companies already full, to keep that number low.

**After a lost answer nothing is asked again.** The people in an answer that never arrived may have been charged for, and
the same request would be charged again.

- Lost at the first request: the work item ends with `provider_answer_lost`, and Jason's next attempt searches nothing and
  says the same. Look at the usage on your People Data Labs dashboard, then make a new search if you want one.
- Lost, refused or limited later on: the people already bought still land, and the search ends there, so it may hold fewer
  than you asked for. The plugin's log says that it was cut short and how many more credits may have been spent.

**Asking for more of the same audience buys the same people again.** People Data Labs is not told whom an earlier search
found. Raise `people_per_company`, or change the definition, such as another place or company size.

## The definition

```json
{ "job_titles": ["head of operations"], "company_sizes": ["51-200", "201-500"], "places": ["france"] }
```

At least one of these. A person matches when they match every key given, by any of its values.

| Key | What it takes |
|---|---|
| `job_titles` | up to 25 phrases the current title holds. Written out: `chief executive officer`, not `CEO`; `vice president`, not `VP` |
| `seniorities` | any of `cxo`, `director`, `entry`, `manager`, `owner`, `partner`, `senior`, `training`, `unpaid`, `vp` |
| `company_domains` | up to 8 company domains, with no `https://` and no path, searched in your order |
| `industries` | up to 25, exactly as People Data Labs writes them, such as `computer software` |
| `company_sizes` | any of `1-10`, `11-50`, `51-200`, `201-500`, `501-1000`, `1001-5000`, `5001-10000`, `10001+` |
| `places` | up to 25 countries, regions or cities, exactly as People Data Labs writes them: `france`, `california`, `berkeley, california, united states` |

A value it does not know finds nobody and costs nothing. Ask for the right ones, for free:

```sh
jason audience filter-values --campaign <cmp_id> --filter industries --query software --limit 20
```

The email address is the person's current work address. A personal address is never asked for, and somebody with only a
personal one counts as having none. With `"find_phones": true` a phone number is asked for too.

A key is given ten search requests a minute unless its plan says otherwise, and a search cannot wait for the next minute. So
one search buys about 900 people at most, and two large ones within a minute may cut the second short.

## What you need

- **A People Data Labs account and an API key.** Sign up at <https://www.peopledatalabs.com/signup>; the key is on the API
  Keys page of the dashboard, <https://dashboard.peopledatalabs.com/api-keys>. For email addresses, a Pro plan.
- **A Jason release that publishes the package**, from 0.54.0 on.

## Setting it up

The Plugins page of Jason Desktop can install the plugin, take the key and grant the host. It cannot send a campaign's
searches to People Data Labs: step 4 is done on the command line.

**1. Install the package.**

```sh
jason plugin install people-data-labs
```

**2. Give it the key.** The command asks for it without showing it, and never takes it as an argument:

```sh
jason plugin set-config people-data-labs api_key --actor human:<Your name>
```

This writes the key to Jason's settings file. To keep it out of that file, set `PDL_API_KEY` in the runtime's environment
instead, restart the runtime, and add `jason plugin grant people-data-labs --env PDL_API_KEY --actor human:<Your name>`.

**3. Grant it People Data Labs' API**, the one host it asks for:

```sh
jason plugin grant people-data-labs --http api.peopledatalabs.com --actor human:<Your name>
```

**4. Send searches to it.** For every campaign:

```sh
jason route set --global --operation audience.search --plugin people-data-labs --actor human:<Your name>
```

or for one, which also outranks a default route that campaign has of its own:

```sh
jason route set --campaign <cmp_id> --operation audience.search --plugin people-data-labs --actor human:<Your name>
```

The one route serves the filter values and the credits too. Everything else the campaign does goes where it went before.

**5. Try it**, for free:

```sh
jason audience availability --campaign <cmp_id> --human
```

Then a search of at most five people, which waits for your approval and spends up to five credits:

```sh
jason workitem create <cmp_id> --kind provider_op --operation audience.search --input '{"definition":{"job_titles":["head of operations"],"places":["france"]},"count":5}'
```

Windows PowerShell 5.1 strips the quotes inside the JSON; use PowerShell 7 or Git Bash for the last one.

## When it fails

| Code | What it means |
|---|---|
| `unauthorized` | no key is set |
| `capability_not_granted`, `http_host_not_allowed` | step 3 was not done |
| `feature_unavailable` | your plan withholds email addresses: see the top of this page |
| `provider_blocked`, credential | People Data Labs does not accept the key: copy it again, or make a new one |
| `provider_blocked`, billing | the credits are used up: wait for the next cycle, or upgrade |
| `rate_limited`, `provider_unavailable` | passing, and nothing was spent; Jason tries again by itself |
| `provider_answer_lost` | an answer was lost and may have been charged for; nothing is asked again, as above |
| `definition_rejected` | People Data Labs refused the definition |
| `plugin_operation_unsupported` | a preview was asked for: there is none |

## What leaves the machine, and what is kept

Requests to `api.peopledatalabs.com`, with the filters and the key in the `X-Api-Key` header, never in a URL. A search names
the people it already bought by People Data Labs' own identifiers, so as not to buy them twice, and no person by name. Text
typed for a filter's values goes in the query of a URL, which Jason does not log. The plugin writes no address, name, value
of a definition or key to a log: only how many people were bought and kept.

People Data Labs' identifier of a person is kept as theirs, and its record is kept beside them, with the fields above and
no others; on a very large search some records are left out, never the people.

## Not yet proven against a real People Data Labs account

1. **That a search nobody matches is free and says the credits left.** The reference says both, in two places; if the
   header were missing, the credits left would be shown as unknown.
2. **That leaving out companies and people already bought works at the size of a large search.** The reference allows up to a
   thousand identifiers and warns that very long queries may be limited one day.
3. **That a title is matched as a phrase.** The query uses the text form of the title that the published field mapping has;
   the reference shows no example with it.
4. **That the free plan answers `true` for a withheld address** in a search, as it says for the fields in general.
5. **That names and companies come back capitalised** as asked, with identifiers left as they are.
