# Changelog

This package versions independently of the Jason runtime, under SemVer.

## 1.0.2

The version number alone. A release candidate of Jason 0.54.0 carried 1.0.1 under the number 1.0.0, so this is the first package after 1.0.0 that names its own version. What the plugin does is unchanged.

## 1.0.1

Words only. The README says that while Jason finds no `sf` it can start, the journal kinds granted to this plugin wait, for the other plugins granted them too, and gives the way out. What the plugin does is unchanged.

## 1.0.0

First release. A subscriber of six journal kinds - `message_sent_observed`, `provider_send_observed`,
`message_bounce_observed`, `inbound_reply_observed`, `reply_classified` and `suppression_added` - that logs one completed
task per fact on the Salesforce contact, or else the open lead, that holds the person's email address, after looking for the
fact's marker among its own tasks there, so a line handed again logs nothing. The sign-in stays in the Salesforce CLI
(2.136.8 or later), which the plugin asks for an access token. It reads Jason by `contact.get` alone, never a reply's text,
changes and deletes nothing in Salesforce, and creates a lead only for a message Jason sent and only where `create_leads` is
`true`.
