# Changelog

This package versions independently of the Jason runtime, under SemVer.

## 1.0.2

The version number alone. A release candidate of Jason 0.54.0 carried 1.0.1 under the number 1.0.0, so this is the first package after 1.0.0 that names its own version. What the plugin does is unchanged.

## 1.0.1

Words only. The README says that a line this plugin failed still goes to the plugins after it, as Jason does from 0.54.0, and that a rewind hands it to all of them again. What the plugin does is unchanged.

## 1.0.0

First release. A subscriber of six journal kinds - `message_sent_observed`, `provider_send_observed`,
`message_bounce_observed`, `inbound_reply_observed`, `reply_classified` and `suppression_added` - that adds one plain-text
note per fact to the Attio person it concerns, found by the person's email address, after looking for the fact's marker on
the person's notes, so a line handed again writes nothing. It reads Jason by `contact.get` alone, never a reply's text, and
changes or deletes nothing in Attio. For a message Jason sent, and only where you set it, it creates a person Attio does not
hold (`create_persons`) and adds the person to a list (`list`). The token comes from `Plugins:Config:attio:token` or
`ATTIO_ACCESS_TOKEN` and travels in the `Authorization` header.
