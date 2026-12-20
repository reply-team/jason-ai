# Changelog

This package versions independently of the Jason runtime, under SemVer.

## 1.0.1

Words only. The refusal of a URL that holds a space or a `#` read "holds holds"; it now reads "holds has a space or a #".

## 1.0.0

First release. Performs the delivery contract `notification.send` version 1: Jason's pointer, posted as an Adaptive Card
to a Microsoft Teams channel or chat by a Workflows flow, with the flow's whole URL from `Plugins:Config:teams:url` (or a
named destination) or `TEAMS_WEBHOOK_URL`. Proven against Microsoft's documentation only. What it does not do, and why,
is in [README.md](README.md).
