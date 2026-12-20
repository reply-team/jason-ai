# Changelog

This package versions independently of the Jason runtime, under SemVer.

## 1.0.3

Words only. The README says that an answer lost after Pushover queued the message is tried once more and may send the
pointer twice.

## 1.0.2

Words only. In the `capability_not_granted` row, "which is how the package stands right after it is installed" now belongs to "no host is granted", not to the other host.

## 1.0.1

Words only. The README no longer lists `http_host_not_allowed` among the outcomes: the manifest asks for one host, so a grant
of any other host is dropped when the package is loaded and the package stands with no host, which is
`capability_not_granted`, and that row now says so.

Words only. The README ends its set-up with a check: `jason status`, read under `notifications` and `plugin_grants`, with what it can and cannot see. It no longer sends the reader to `jason runtime status --human` for that.

## 1.0.0

First release. Performs the delivery contract `notification.send` version 1: Jason's pointer, sent as the title and text of
one message to a Pushover user or group, with the application's token and the user's key from `Plugins:Config:pushover`
(`token`, `user`) or `PUSHOVER_TOKEN` and `PUSHOVER_USER`, in the body of the request. What it does not do, and why, is in
[README.md](README.md).
