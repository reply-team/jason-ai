# Changelog

This package versions independently of the Jason runtime, under SemVer.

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
