# Changelog

This package versions independently of the Jason runtime, under SemVer.

## 1.0.0

First release. A subscriber of two journal kinds, `reply_classified` and `suppression_added`, that keeps one Notion database
of positive replies and booked conversations: a positive verdict makes the person's page where the database holds none for
their email address, and each verdict and an opt-out is one comment on that page, looked for by its marker before it is
written. It creates pages and adds comments, and edits and deletes nothing. It reads Jason by `contact.get` alone, never a
reply's text. The token comes from `Plugins:Config:notion:token` or `NOTION_TOKEN`, the database from
`Plugins:Config:notion:database`. Proven against Notion's published documentation only; what that leaves open is in
[README.md](README.md).
