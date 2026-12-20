# Changelog

This package versions independently of the Jason runtime, under SemVer.

## 1.0.2

Words only; no change to the code. The README no longer promises a retry after a fixed number of seconds: a transient
failure is tried again later, by the subscription's wait.

## 1.0.1

A note is counted as written only when HubSpot answers its creation with a JSON object that has an `id`. Any other success
answer (a proxy's page, an empty body, an object with no `id`) ends `hubspot_answer_unreadable`, transient, where 1.0.0
recorded the line as written with no note; the retry reads the contact's notes first, so it writes the note once, unless HubSpot's search has not yet shown a note that did land.

## 1.0.0

First release. A subscriber of six journal kinds - `message_sent_observed`, `provider_send_observed`,
`message_bounce_observed`, `inbound_reply_observed`, `reply_classified` and `suppression_added` - that adds one note per
fact to the HubSpot contact it concerns, found by the person's email address in a batch read's body, after looking for
the fact's marker on the contact's notes, so a line handed again writes nothing. It reads Jason by `contact.get` alone,
never a reply's text, never changes or deletes a HubSpot record, and creates a contact only where `create_contacts` is
`true`. The token comes from `Plugins:Config:hubspot:token` or `HUBSPOT_TOKEN`. Proven against HubSpot's published
documentation only; what that leaves open is in [README.md](README.md).
