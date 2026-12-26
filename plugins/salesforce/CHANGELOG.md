# Changelog

This package versions independently of the Jason runtime, under SemVer.

## 1.0.0

First release. A subscriber of six journal kinds - `message_sent_observed`, `provider_send_observed`,
`message_bounce_observed`, `inbound_reply_observed`, `reply_classified` and `suppression_added` - that logs one completed
task per fact on the Salesforce contact, or else the open lead, that holds the person's email address, after looking for the
fact's marker among its own tasks there, so a line handed again logs nothing. The access token comes from the
Salesforce CLI (2.136.8 or later), which holds the person's sign-in, or, where `client_id` and `client_secret` are set, from
the org for an app's consumer key and secret. It reads Jason by `contact.get` alone, never a reply's text,
changes and deletes nothing in Salesforce, and creates a lead only for a message Jason sent and only where `create_leads` is
`true`. Proven against Salesforce's documentation only; what that leaves open is in [README.md](README.md).
