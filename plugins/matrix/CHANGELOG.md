# Changelog

This package versions independently of the Jason runtime, under SemVer.

## 1.0.0

First release. Performs the delivery contract `notification.send` version 1: Jason's pointer, posted as plain text to one
unencrypted Matrix room, on matrix.org or on a homeserver the person grants. Before each message it asks the homeserver
whether the room is encrypted, and posts nothing to one that is. It sends with `POST`, which Synapse and Dendrite take and
the Matrix specification does not list.
