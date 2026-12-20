# Changelog

This package versions independently of the Jason runtime, under SemVer.

## 1.0.1

Words only; no change to the code. The README names the second way a duplicate person can follow: one send, a run that
fails after a confirmed create, and a search that does not yet show the new person at the retry. It says what a run without
the read family ends with (`plugin_exception`, not `capability_not_granted`), and it promises no fixed time for a retry.

## 1.0.0

First release. A subscriber of six journal kinds - `message_sent_observed`, `provider_send_observed`,
`message_bounce_observed`, `inbound_reply_observed`, `reply_classified` and `suppression_added` - that adds one note per
fact to the Pipedrive person it concerns, found by an exact search for the person's email address (the lowest id where
several persons hold it), after looking for the fact's marker on the person's notes, so a line handed again writes
nothing. It reads Jason by `contact.get` alone, never a reply's text, never changes or deletes a Pipedrive record, and
creates a person only for a message Jason sent and only where `create_persons` is `true`. The token comes from
`Plugins:Config:pipedrive:token` or `PIPEDRIVE_API_TOKEN` and travels in the `x-api-token` header. Proven against
Pipedrive's documentation only; what that leaves open is in [README.md](README.md).
