# The Notion plugin

A [Notion](https://www.notion.com) database of the people who answered well: one page per person who gave a positive reply
or booked a meeting, and on that page a comment for each verdict Jason records on their replies and for an opt-out. Facts
and classification only, never a reply's text.

**Proven against Notion's documentation only, not yet against the real service.** Its tests run against a stand-in that
answers in the shapes Notion's API reference gives. What that reference leaves open is listed under
[Not yet proven against Notion](#not-yet-proven-against-notion), each with the one step that settles it.

## What it does

One thing: the subscription contract
[`subscription.handle`](../../docs/contracts/subscriptions/subscription.handle.md), for two journal kinds. After Jason
wrote such a line, the plugin finds the person's page by their email address and adds one comment to it:

| Journal kind | The comment says | Makes the page |
|---|---|---|
| `reply_classified` | The verdict on a reply: its category, what the reply is, how sure the verdict is, what is to be done, in which campaign, and when the reply came. It opens with "Positive reply." or "Meeting booked." where it is one. A person's verdict is called so. | Yes, where the verdict is positive |
| `suppression_added` | The email address was put on Jason's do-not-contact list, and when. | No |

**A positive verdict** has the category `interested`, `meeting_requested` or `meeting_booked`, exactly as Jason's responder
role writes it, a confidence of at least 70%, and is about a person's answer, not an automatic one. Below 70% the role
records a guess and asks you; your answer is recorded as a verdict of its own, and that one makes the page. A category you
named yourself in a memory file, `very_interested` say, is recorded under your word, which the plugin does not know: it is
written on a page that exists and makes none.

**The page** has the person's name as its title (the address where Jason holds no name), the address in `Email`, and in its
body the campaign, and the company and the job title where Jason holds them. The first fact is a comment too, like every
later one.

**What does not change on the page after it is made: everything but its comments.** The plugin creates pages and adds
comments, and never edits or deletes anything, so:

- a name, an address, a company or a job title that changes in Jason stays as it was on the page;
- no property shows where a conversation stands: that a meeting was booked, or that the person opted out, is in the
  comments, not in a column you could filter by. Add columns of your own and keep them yourself; the plugin never touches
  them;
- a person whose address changes in Jason is a new person to the plugin, and gets a second page.

**What leaves the machine** is requests to `api.notion.com`: the person's email address in the body of a query, and on a new
page their address, name, company and job title; the campaign's name on the page and in the comments. A request's URL
carries Notion's own ids and nothing of a person, and no log line, failure or envelope carries an address or a name.
It reads Jason by one Runtime API operation, `contact.get`, and writes nothing into Jason.

## What you need

- A Jason release that publishes the package, which `jason plugin install notion` installs.
- A Notion workspace, a connection in it, and a database shared with that connection.

### 1. The database

Make a database in Notion, or take one you have. It needs, beside the title every Notion database has (named as you like):

| Property | Type |
|---|---|
| `Email` | Email |

The name is exact, the capital letter included. Any other property is yours. A database without it ends every line with
`notion_property_missing`, which names it. The database must hold one data source, as a new one does; a linked view of
another database is not one.

A page you made yourself is used where its `Email` is the person's address. Where several are, the oldest is.

### 2. The connection and its token

You must be a workspace owner ([Notion's page](https://developers.notion.com/guides/connections-and-tokens/internal-connections)):

1. In Notion's [Developer portal](https://app.notion.com/developers/connections), choose *New connection*, name it, choose
   *API token* as the authentication method, and create it.
2. On its *Configuration* tab, under *Capabilities*, give it exactly **Read content**, **Insert content**, **Read comments**
   and **Insert comments**. The two for comments are off unless you turn them on; without them a line ends
   `notion_comments_forbidden`. It needs neither *Update content* nor any user information.
3. On its *Content access* tab, choose *Edit access* and select the database, and nothing else.
4. Copy the API token from the *Configuration* tab.

A personal access token works by Notion's pages too, but it reaches everything you can reach and expires after a year at
most.

## Installing it

```sh
jason plugin install notion
jason plugin set-config notion token --actor human:<Your name>
jason plugin set-config notion database --actor human:<Your name>
```

`set-config` asks for each value, or reads it from standard input, and never takes it as an argument. `token` is the token
you copied. `database` is the database's link, as your browser shows it with the database opened as a page of its own, or the
32-character id in that link. In a terminal whose input is not the console (Git Bash's own window, `ssh` without `-t`) the
command seems to hang: there pipe the value in.

Both are kept in Jason's settings file. To keep the token out of it, set `NOTION_TOKEN` in the runtime's environment, restart
the runtime, and add `jason plugin grant notion --env NOTION_TOKEN --actor human:<Your name>`; the setting comes first where
both are there.

Then grant the plugin what it asks for, each with your name:

```sh
jason plugin grant notion --http api.notion.com --actor human:<Your name>
jason plugin grant notion --api read --actor human:<Your name>
jason plugin grant notion --subscription '*' --actor human:<Your name>
```

`--subscription '*'` admits both kinds; name one instead to take only it. The read family is what `contact.get` needs; without
it a verdict ends `plugin_exception`. A kind starts after the journal's last line. Older lines come only when you ask, by
`jason subscription rewind`, and a line already written is found and not written again.

## What becomes of each line

`jason subscription runs --kind <kind>` shows each line's run and what the plugin answered, under the key `notion`:

- `{"outcome": "written", "page": "<id>", "comment": "<id>"}`: the comment was added, and the page made where there was none.
- `{"outcome": "already_written", "page": "<id>"}`: the page already has this line's comment.
- `{"outcome": "skipped", "reason": "…"}`: nothing was written, and this is no failure. The reasons: `person_not_in_notion`
  (the database holds no page for the person, and the line does not make one), `no_contact_on_line`, `contact_not_in_jason`,
  `no_email` (Jason holds no email address for the person), `channel_not_email` (an opt-out of another channel).

## Failures

| Code | Class | Means |
|---|---|---|
| `notion_token_missing` | permanent | No token in the settings or the environment. |
| `notion_database_missing` | permanent | The setting `database` is empty. |
| `notion_database_invalid` | permanent | The setting `database` is not a database's link or id. |
| `notion_database_unsupported` | permanent | The database does not hold exactly one data source. |
| `notion_property_missing` | permanent | The database has no property named `Email` of the type Email. |
| `notion_unauthorized` | permanent | Notion refused the token (401). |
| `notion_forbidden` | permanent | Notion did not allow a read of the database or a new page (403): a content capability is missing, or the workspace is at its block limit. |
| `notion_comments_forbidden` | permanent | Notion did not let the connection read or insert comments (403). |
| `notion_not_found` | permanent | Notion shows the connection no such database or page (404): most often the database is not shared with it. |
| `notion_rate_limited` | transient | Notion asked for fewer requests for now (429). |
| `notion_blocked` | permanent | Notion restricted the connection's access to its API (429, `public_api_request_blocked`). |
| `notion_unavailable` | transient | Notion did not answer, was overloaded or could not finish (no answer, 408, 409, 5xx). |
| `notion_refused` | permanent | Any other refusal. |
| `notion_answer_unreadable` | transient | An answer that is not what Notion's reference describes. |
| `notion_create_unconfirmed` | permanent | Notion may have made the person's page and did not confirm it. Look for the page, then rewind to the line: it finds the page, or makes it. |
| `notion_check_incomplete` | permanent | The page has more than 500 open comments, more than the check reads, so nothing was written. |
| `runtime_answer_lost`, `runtime_timeout` | transient | Jason's own answer to `contact.get` was lost or late. |

A message names the step and the status, never the token, an address or Notion's own words.

**The rate limit.** Notion allows 180 requests a minute for a connection, three a second, on most plans
([request limits](https://developers.notion.com/reference/request-limits)). A line takes three requests where the person has
no page and none is made, up to ten where there is one, and six where it is made. A 429 is not waited out inside the run: the
line is handed back as transient, and Jason tries it again after 30 seconds, then 60, then 120
(`Subscriptions:RetryBackoffSeconds`, `Subscriptions:TransientRetries`), while the kind's later lines wait behind it.

**A line that failed is not lost, and not retried by itself.** After its retries, or at once for a permanent failure, Jason
writes a `subscription_failed` line and goes on to the next; no notification says so. `jason journal list --kind
subscription_failed` lists them. Mend the cause, then hand the lines out again from the first that failed:

```sh
jason subscription rewind --kind <kind> --line <jrn_id of the first failed line> --actor human:<Your name>
```

A failure also withholds that line from the plugins after this one in the kind's chain, which run in plugin-id order unless
`Subscriptions:Order:<kind>` says otherwise ([docs/plugins.md](../../docs/plugins.md), section 16).

## One page, one comment

**One page per person.** Before it makes a page the plugin asks the database for the address, and then reads its hundred
newest pages, since Notion does not say how soon a query by address shows a page made a moment ago. A create that Notion did
not confirm is never repeated by itself (`notion_create_unconfirmed`). A second page is still possible where:

- you put the person's page in the trash: Notion's queries leave it out, so the next positive reply makes a new one. An
  archived page is found;
- the page made a moment ago shows in neither read when the line is handed out again;
- the address on your own page differs from Jason's in capital letters, the page is not among the newest hundred, and Notion's
  query minds case.

**One comment per line.** Each comment ends with a marker such as `jason:line:jrn_01K…`, and the plugin reads the page's
comments for it before it writes. Notion's API lists open comments only, so a line handed out again after somebody resolved
or deleted its comment is written again. Resolving is harmless otherwise.

## The version of Notion's API

Every request names the version `2026-12-01` in the header `Notion-Version`
([versioning](https://developers.notion.com/reference/versioning)). Notion says it has no plan to stop serving older versions.
In this version a database holds data sources, and the pages are asked of the data source
([query a data source](https://developers.notion.com/reference/query-a-data-source)).

## Not yet proven against Notion

1. **The whole path.** Nothing here has run against Notion. Step: record a positive verdict on a contact, and see one page
   with one comment.
2. **How soon a query shows a new page.** Not stated. Step: rewind to the line as soon as its page is made, and see
   `already_written` and one page.
3. **Whether a query by address minds case.** Not stated; the plugin asks for the address as Jason holds it and in lower case.
   Step: make a page whose `Email` has capital letters, record an opt-out of that address, and see whether it is `written` or
   skipped as `person_not_in_notion`.
4. **Whether an archived page takes a comment.** Not stated. Step: archive a person's page, record another verdict, and see
   the comment or the failure's code.
5. **Whether a comment's text comes back with its line breaks.** The marker is looked for as a line of its own. Step: the
   rewind of item 2.
6. **What a missing capability answers.** The reference says 403 for comments and for a new page; for reading a database it
   does not. Step: take *Insert comments* away, record a verdict, and see `notion_comments_forbidden`.
7. **The link's form.** Notion says links may change their form; the plugin takes the last 32 characters before the question
   mark. Step: paste the link your browser shows, and see no `notion_database_invalid`.
