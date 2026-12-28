# Changelog

This package versions independently of the Jason runtime, under SemVer.

## 1.0.2

The version number alone. A release candidate of Jason 0.54.0 carried 1.0.1 under the number 1.0.0, so this is the first package after 1.0.0 that names its own version. What the plugin does is unchanged.

## 1.0.1

Words only. The README says that a line this plugin failed still goes to the plugins after it, as Jason does from 0.54.0, and that a rewind hands it to all of them again. What the plugin does is unchanged.

## 1.0.0

First release. A subscriber of two journal kinds, `reply_classified` and `suppression_added`, that keeps one Notion database
of positive replies and booked conversations: a positive verdict makes the person's page where the database holds none for
their email address, and each verdict and an opt-out is one comment on that page, looked for by its marker before it is
written. It creates pages and adds comments, and edits and deletes nothing. It reads Jason by `contact.get` alone, never a
reply's text. The token comes from `Plugins:Config:notion:token` or `NOTION_TOKEN`, the database from
`Plugins:Config:notion:database`.
