# Changelog

This package versions independently of the Jason runtime, under SemVer.

## 1.0.3

Any 2xx from the flow's host is delivered. Only a 202 was before, and every other 2xx was `notification_unreachable` and
tried again, so a flow that answered 200 would have posted each pointer twice and recorded it as failed. A 202 is what the
template's flow answers and the one status Microsoft documents, for the Logic Apps Request trigger; no page gives the
status of the Teams trigger itself.

Words: the README's example URL, its grant line and the manifest's example host take the shape a flow's URL has today, a
host under `environment.api.powerplatform.com` with `:443` written out and an `sp` whose slashes are escaped; a test
holds that shape. Step 1 says to leave **Who can trigger the flow** at **Anyone**, and the 401 row names it as the likely cause, not a documented one. A
destination named `true` or `false` is said to be unusable, and an answer lost after the flow took the request, or a 408 or a 5xx after it, is said
to be tried once more and to post the card twice.

## 1.0.2

Words only. The README's check step says that a granted host that is not your flow's, the example host left in or a mistyped one, is not named under `plugin_grants` either, since Teams takes any granted host: compare the two by eye.

## 1.0.1

Words only. The refusal of a URL that holds a space or a `#` read "holds holds"; it now reads "holds has a space or a #".

Words only. The README ends its set-up with a check: `jason status`, read under `notifications` and `plugin_grants`, with what it can and cannot see. It no longer sends the reader to `jason runtime status --human` for that.

## 1.0.0

First release. Performs the delivery contract `notification.send` version 1: Jason's pointer, posted as an Adaptive Card
to a Microsoft Teams channel or chat by a Workflows flow, with the flow's whole URL from `Plugins:Config:teams:url` (or a
named destination) or `TEAMS_WEBHOOK_URL`. Proven against Microsoft's documentation only. What it does not do, and why,
is in [README.md](README.md).
