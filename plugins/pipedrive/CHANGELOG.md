# Changelog

This package versions independently of the Jason runtime, under SemVer.

## 1.0.2

With creating persons on, a person is no longer made before the plugin has also read the hundred newest persons of the
company from Pipedrive's list of persons (`GET /api/v2/persons`, newest first by add time), which is not the search, and
used a person holding the address there. The read comes after the two searches and is the last before the create; it
carries no address in its URL and costs 10 of the company's daily request tokens, only where a person is about to be made.
It closes two ways a second person could follow while the search did not yet show the first, if the list does: a run that
failed after a confirmed create and was tried again, and two sends to one new address handled one after the other. A second
person remains possible where the list does not show the new person either, which Pipedrive's pages do not say, or where
more than a hundred persons were added between the first creation and the retry. What the list answers for a company with
no persons is not documented: `data` null and an empty array are both read as nobody. Any other answer, or a malformed
person in it, ends `pipedrive_answer_unreadable` and nothing is created. No new failure code.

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
