using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Jason.Contracts.Json;
using Jason.Runtime.Tests.Documentation;

namespace Jason.Runtime.Tests;

/// <summary>
/// The Runtime API's recorded exchanges under <c>docs/api/fixtures/</c>: what a consumer may render, held to what
/// the runtime produced. A recording test posts through <see cref="RuntimeApiFixture.RecordAsync{T}"/>, asserts
/// on the answer as any test does, and the exchange is compared with the committed file; a difference fails here,
/// and only <c>JASON_UPDATE_FIXTURES=1</c> rewrites. Ids, digests, the data directory and the few values that are
/// not the clock's are scrubbed so a file is the same on every machine.
/// </summary>
public static partial class ApiFixtures
{
    public const string UpdateVariable = "JASON_UPDATE_FIXTURES";

    // The "card-" files are the desktop chat's cards' exchanges, recorded as stories (CardExchangesTests and
    // CardAccountsReplyExchangesTests). The list below is sorted by operation, so a story's files are not together;
    // this says which files belong to which. Ids are numbered afresh in each story, so cmp_1, cnt_1 or wi_1 mean other
    // things in one story than in another: a screen test stays inside ONE story's files and never mixes two.
    //
    //   message waiting:  approval.list card-message-pending|-after-edit|-reasked, approval.get card-message|
    //                     -withdrawn|-reasked, workitem.get card-message-parked, workitem.update card-message-edited,
    //                     sender.list card-message-sender|card-sender-other|card-sender-unnamed; the same lists as
    //                     every campaign's are read (approval.list card-message-all-pending|-all-after-edit|
    //                     -all-reasked), the reads of a row a list keeps after its edit (workitem.get
    //                     card-message-requeued|-reparked, approval.list card-message-item-after-edit|-item-reasked, and
    //                     every status of the item's approvals, card-message-item-all-after-edit|-all-reasked), and the
    //                     approval asked again, approved (approval.approve card-message-reasked), then read by a list that
    //                     never held it (workitem.get card-message-approved, approval.list card-message-all-approved|
    //                     -item-approved|-item-all-approved).
    //   follow-up:        approval.get card-follow (a letter that goes under the first one), workitem.get
    //                     card-follow-parked (the follow-up) and card-follow-letter (the letter it follows).
    //   invitation:       approval.list card-invitation-pending, approval.get card-invitation, workitem.get
    //                     card-invitation-parked.
    //   reply:            approval.list card-reply-pending, approval.get card-reply (a reply in a thread, which
    //                     names no account it goes from).
    //   questions:        decision.list card-questions-pending|-after-answer, decision.get card-question-2|-3,
    //                     decision.answer card-free-text.
    //   many messages:    approval.list card-messages-first-page|-next-page.
    //   status:           campaign.get|summary card-status, campaign.summary
    //                     card-status-later (the same request after one more member), journal.list
    //                     card-choice-acts|-none (a person's pause since a moment, and none), campaign.activity card-status-30-days,
    //                     approval.list|decision.list card-status-waiting|card-needs-all, campaign.list_contacts
    //                     card-people-first|-query|-waiting|-empty, contact.list card-people-everyone|-query|-nobody,
    //                     campaign.get|summary card-status-draft|card-plan-draft, campaign.get|summary
    //                     card-unknown-campaign, route.resolve card-plan-message-send|-email|-linkedin, campaign.list|summary
    //                     card-chips, plugin.list|route.list card-accounts, and last an archived campaign:
    //                     campaign.get|summary|list_contacts, approval.list|decision.list card-archived, campaign.activity
    //                     card-archived-30-days; then approval.get card-needs-pending, decision.get card-needs-question, and
    //                     after a person approves that approval, approval.get card-needs-decided.
    //   no route:         route.resolve card-plan-no-route|-no-route-email, campaign.get|summary card-plan-unrouted,
    //                     sender.list card-sender-unread.
    //   accounts (Reply): plugin.list|route.list|sender.list card-accounts-reply.
    //   accounts by route: plugin.list card-accounts-routes (the Reply package beside two bare stand-ins, other-tool,
    //                     which sends messages, and records-tool, which sends none), and route.resolve
    //                     card-accounts-spring|autumn|winter-email|-linkedin, one campaign each: two Reply accounts by
    //                     profile (cmp_1), a route that names no profile and one that names a team (cmp_2), and a channel
    //                     to the stand-in and one routed nowhere (cmp_3), with no global route; then route.list
    //                     card-accounts-linkedin-route, a global route for LinkedIn messages alone, and after a global
    //                     default to records-tool and cmp_3's email route taken away, route.resolve
    //                     card-accounts-winter-later-email|-linkedin. Held back by an old Reply CLI: plugin.list|route.list
    //                     reply-unavailable, the route list after a global route for LinkedIn messages was written beside
    //                     the default.
    //   own list:         campaign.get own-list (a draft), campaign.add_contacts own-list|-again, campaign.get
    //                     own-list-running|-automatic|-paused|-archived, and campaign.add_contacts own-list-archived
    //                     (refused whole).
    //   archive:          campaign.list|summary archive-before|-after, campaign.summary|get archive-spring|-spring-archived,
    //                     campaign.summary archive-spring, workitem.list archive-open, approval.list
    //                     archive-asked-and-given, decision.list archive-pending, route.resolve archive-pause,
    //                     campaign.archive archive-spring|-spring-again|-unknown (the agent page's archive, its own story).
    //
    // The "needs-" files are Needs you's, recorded as one story (NeedsExchangesTests): approval.list needs-inbox (a first
    // message beside an answer to a reply, two campaigns), approval.get needs-message|-reply, workitem.get
    // needs-message-parked, workitem.update needs-message-edited, approval.list needs-after-edit, workitem.get
    // needs-message-requeued and approval.list needs-message-all-after-edit (the person's edit of the message), then
    // workitem.get needs-message-cancelled and approval.list needs-message-all-cancelled (its work cancelled after it), decision.list needs-questions and decision.get needs-question (a question beside them),
    // approval.list needs-first-page|-next-page (two more than the default page, read by its cursor), approval.get
    // needs-page-two, workitem.get needs-page-two-parked, approval.approve needs-page-two-approved and approval.list
    // needs-next-page-after (the second page's first approved, the page read again).
    // A second Needs you story, two first messages of one campaign (NeedsExchangesTests, its own ids): approval.list
    // needs-two and needs-two-after, approval.get needs-two-first|-second, workitem.get needs-two-first-parked and
    // approval.approve needs-two-first-approved (the first approved, the second left waiting).
    // A third, a question the responder raised about a reply beside one about no thread (NeedsExchangesTests): decision.list
    // needs-inbox-questions and decision.get needs-inbox-question.
    //
    // The "search-" files are a paid search waiting on a person, recorded as one story (SearchApprovalExchangesTests): a
    // first search and a top-up of the audience it made, both parked by the claim (approval.list
    // search-pending|-campaign-pending, decision.list search-campaign-none, approval.get search-first|-top-up), the Work
    // items page's reads of the first (workitem.list|count search-now, workitem.count search-planned|-done, workitem.get,
    // journal.list search-first, approval.list search-first-item), then the top-up approved (approval.approve
    // search-top-up) and what waits read again (approval.list search-after-top-up). Its plugin is a stand-in named reply
    // whose definition takes the Reply package's shape.
    //
    // The "plugins-page" files are the console's Plugins page, recorded as one story (PluginsScreenExchangesTests): two
    // stand-in packages, team-chat (a notification plugin named as a channel and granted nothing) and crm-notes (a
    // subscriber granted what it asks for), beside a release that publishes crm-notes newer and pager-push, not installed.
    // plugin.list|system.info|subscription.list plugins-page, journal.list plugins-page-tested (the channels' tests, none
    // yet), subscription.runs plugins-page-sent-latest|-reply|-suppression (the newest run of each kind, none, which the
    // list and the subscriber's own page read), subscription.runs|rewind plugins-page-sent (one kind's runs whole, for its
    // History, then its lines since a day sent again), plugin.grant|revoke plugins-page-chat-host (its host allowed, then taken
    // back), plugin.reload plugins-page, notification.disable|enable plugins-page-chat (its channel off, then on), and
    // plugin.reload|list plugins-page-refused (a package the runtime refuses placed beside them: the reload refused, then
    // the plugins read again, with the last reload's reasons).
    //
    // The "subscriber-" files are the Plugins page while a person sets up two shipped plugins from it, recorded as one story
    // (SubscriberScreenExchangesTests): the HubSpot package, its token given and nothing granted, pointed at a stand-in of
    // HubSpot on the loopback interface (its port written as 61001), beside the Microsoft Teams package, named as a channel
    // with nothing set or granted, pointed at a stand-in flow that refuses every post (its port written as 61002), with a
    // release that publishes no package. plugin.list subscriber-before, system.info subscriber, journal.list
    // subscriber-untested (no test) and subscription.list subscriber-before (no kind), then plugin.grant and
    // subscription.list subscriber-host|-read|-kinds (the stand-in's host, the read family and every kind, the kinds read
    // after each), subscription.runs subscriber-sent|-provider-sent|-bounce|-reply|-verdict|-suppression (each kind's
    // newest run, none), subscription.list|runs subscriber-written (a person put on the do-not-contact list, a note written
    // for it: the kind's runs whole, and subscriber-written-latest its newest), subscription.list|runs subscriber-skipped (a
    // phone number put on the list, skipped: the runs whole, subscriber-skipped-latest the newest, and
    // subscriber-skipped-earlier the one before it, which a skipped run sends the page on to), subscription.list|runs
    // subscriber-failed (the stand-in refusing the token, the next address's run failed: the runs whole, and
    // subscriber-failed-latest the newest), plugin.set_config
    // subscriber-teams-url (the flow's URL saved), plugin.grant subscriber-teams-bad-host (a whole URL refused where a host
    // goes) and subscriber-teams-host (the URL's host allowed), notification.test subscriber-teams (the flow refusing the
    // test), journal.list subscriber-tested (that test), and plugin.list and system.info subscriber-granted (the plugins
    // and the report as they stand then). Beside it, the "subscriber-every-kind" files: the shipped journal forwarder told
    // about every kind by the star and granted no host, beside the shipped ntfy, granted nothing; plugin.list, system.info
    // and subscription.list subscriber-every-kind (every kind the forwarder declares), subscription.runs
    // subscriber-every-kind (the newest run of one of them, none), and plugin.reload subscriber-every-kind (the page's
    // Reload, nothing moved). Beside both, the "shared-chain" files: HubSpot, set up, and after it in one kind's
    // chain the journal forwarder, set up to write a file alone, in a folder granted to it. plugin.list, system.info,
    // subscription.list and subscription.runs shared-chain (no run yet), plugin.set_config shared-chain-url and plugin.grant
    // shared-chain-host (an address given to the forwarder too, then its host), plugin.list shared-chain-granted, then
    // subscription.list|runs shared-chain-retrying (HubSpot's handler succeeded, the receiver away, the run to be tried
    // again), shared-chain-failed (the receiver refusing it), subscription.rewind shared-chain and
    // subscription.list|runs shared-chain-sent (the line sent again, and taken), the runs whole each time and, as
    // -latest, the newest alone; last plugin.list, subscription.list and subscription.runs shared-chain-removed (another run
    // waiting on the forwarder, which was removed meanwhile: the newest run, and as -earlier the one before it).
    //
    // The "desktop-cards" files are what the Plugins page reads of an installation Jason Desktop's old setup cards set up
    // (DesktopCardSettingsTests): the settings file those cards wrote for Slack, Telegram, ntfy and the journal forwarder,
    // frozen under dotnet/tests/fixtures/settings/, beside the four packages the release ships, with notifications on and
    // a release that publishes no package. plugin.list|system.info|subscription.list desktop-cards and journal.list
    // desktop-cards-tested (the channels' tests, none). The packages are the real ones, so these files move with their
    // manifests, which is what they are for: a manifest that no longer takes what the cards wrote shows here. Beside
    // them, the "desktop-cards-unnamed" files: the same file with Slack's channel taken out, so Slack is placed and given
    // its token but named as no channel. plugin.list|system.info|subscription.list desktop-cards-unnamed, journal.list
    // desktop-cards-unnamed-tested, then plugin.set_config desktop-cards-unnamed-forwarder-url (the forwarder's receiver
    // saved again) and notification.name desktop-cards-unnamed-slack (Slack named with the channel #sales).
    //
    // The "settings" files are a person giving a plugin's settings their values, recorded as one story
    // (PluginSettingsExchangesTests): two stand-in packages, crm-sync (a subscriber that declares a secret token, a region,
    // a switch and a choice of two plan tiers, its region already in the settings file) and team-room (a notification
    // plugin whose one setting is read, for a destination, by the key its template makes), with a release that publishes
    // no package. plugin.list|system.info|subscription.list settings and journal.list settings-tested (what the Plugins
    // page reads as it opens), plugin.set_config settings-token (the
    // token given a value), settings-switch (the switch one of its own texts) and settings-destination (the key the
    // template makes for the destination sales), then three refused: settings-undeclared (a key the manifest does not
    // declare), settings-not-allowed (a text the switch does not list) and settings-white-space (a value with white space
    // at an end); then plugin.unset_config settings-token (the token taken out); last plugin.set_config settings-choice
    // (the choice given premium, the second of its values). The value given is placeholder-value, and no answer holds it.
    //
    // workitem.get inside-a-run (RunAnswersTests) is one exchange of a request from inside a run, a conversation read: it names
    // the header the request carried, under "headers", which no other file has.
    //
    // What a file holds, the runtime's own or a stand-in's. Every state, count, id, status, error and the claim, the
    // approvals and the questions are the runtime's own answers. A stand-in stands where a provider would answer, and
    // its content is invented: (1) the test plugin of the message, invitation, status and no-route stories is a bare
    // one (version 1.0.0, digest sha256 recorded-1, null name, description and homepage, five operations, an invented
    // binding {workspace: a}), so plugin.list/card-accounts and the binding in route.list/card-accounts and
    // route.resolve/card-plan-message-send show a stand-in's content, not a real package's; (2) the provider's own
    // answers are a stand-in's: the external id c_7714 in campaign.get/card-status, and every account (name, address,
    // vendor block) in sender.list/card-message-sender, card-sender-other and card-sender-unnamed. The accounts (Reply)
    // story is the exception: the package is the real plugins/reply one (its manifest in plugin.list, its route, its own code run in
    // the plugin host), and only the vendor's command-line tool is the test harness's fake, holding invented accounts, so
    // plugin.list|route.list|sender.list card-accounts-reply are what an installation with that package would answer
    // (the executable's path is recorded as <bin>/reply). A card that shows plugins or accounts is drawn from the -reply files.
    /// <summary>Every recorded case, as <c>operation/case</c>. A recording not listed here fails; a file not listed here fails the catalog test.</summary>
    public static readonly string[] Cases =
    [
        "approval.approve/already-decided",
        "approval.approve/approved",
        "approval.approve/approved-and-allowed",
        "approval.approve/card-message-reasked",
        "approval.approve/card-reply-marked-reasked",
        "approval.approve/card-reply-marked-refused",
        "approval.approve/from-campaign-row",
        "approval.approve/from-campaign-row-again",
        "approval.approve/needs-page-two-approved",
        "approval.approve/needs-two-first-approved",
        "approval.approve/panel-doubted",
        "approval.approve/search-top-up",
        "approval.get/by-work-item",
        "approval.get/card-follow",
        "approval.get/card-invitation",
        "approval.get/card-message",
        "approval.get/card-message-reasked",
        "approval.get/card-message-withdrawn",
        "approval.get/card-needs-decided",
        "approval.get/card-needs-pending",
        "approval.get/card-reply",
        "approval.get/card-reply-marked",
        "approval.get/card-reply-marked-reasked",
        "approval.get/email-message",
        "approval.get/for-campaign-row",
        "approval.get/linkedin-message",
        "approval.get/modes-chosen",
        "approval.get/needs-message",
        "approval.get/needs-page-two",
        "approval.get/needs-reply",
        "approval.get/needs-two-first",
        "approval.get/needs-two-second",
        "approval.get/other-pending",
        "approval.get/panel-doubted",
        "approval.get/panel-moved",
        "approval.get/park-answers-no-verdict",
        "approval.get/park-awaiting-judgement",
        "approval.get/park-awaiting-nature",
        "approval.get/park-daily-ceiling",
        "approval.get/park-doubted",
        "approval.get/park-edited-after-review",
        "approval.get/park-escalated",
        "approval.get/park-not-reviewed",
        "approval.get/park-reply-not-from-a-person",
        "approval.get/park-sent-from-chat",
        "approval.get/pending-with-preview",
        "approval.get/released-automatically",
        "approval.get/search-first",
        "approval.get/search-top-up",
        "approval.get/with-doubts",
        "approval.list/archive-asked-and-given",
        "approval.list/by-campaign-pending",
        "approval.list/by-work-item",
        "approval.list/card-archived",
        "approval.list/card-invitation-pending",
        "approval.list/card-message-after-edit",
        "approval.list/card-message-all-after-edit",
        "approval.list/card-message-all-approved",
        "approval.list/card-message-all-pending",
        "approval.list/card-message-all-reasked",
        "approval.list/card-message-item-after-edit",
        "approval.list/card-message-item-all-after-edit",
        "approval.list/card-message-item-all-approved",
        "approval.list/card-message-item-all-reasked",
        "approval.list/card-message-item-approved",
        "approval.list/card-message-item-reasked",
        "approval.list/card-message-pending",
        "approval.list/card-message-reasked",
        "approval.list/card-messages-first-page",
        "approval.list/card-messages-next-page",
        "approval.list/card-needs-all",
        "approval.list/card-reply-marked-after-edit",
        "approval.list/card-reply-marked-all-after-edit",
        "approval.list/card-reply-marked-all-pending",
        "approval.list/card-reply-marked-all-reasked",
        "approval.list/card-reply-marked-item-after-edit",
        "approval.list/card-reply-marked-item-all-after-edit",
        "approval.list/card-reply-marked-item-all-reasked",
        "approval.list/card-reply-marked-item-reasked",
        "approval.list/card-reply-marked-pending",
        "approval.list/card-reply-marked-reasked",
        "approval.list/card-reply-pending",
        "approval.list/card-status-waiting",
        "approval.list/decided",
        "approval.list/empty",
        "approval.list/messages-pending",
        "approval.list/needs-after-edit",
        "approval.list/needs-first-page",
        "approval.list/needs-inbox",
        "approval.list/needs-message-all-after-edit",
        "approval.list/needs-message-all-cancelled",
        "approval.list/needs-next-page",
        "approval.list/needs-next-page-after",
        "approval.list/needs-two",
        "approval.list/needs-two-after",
        "approval.list/one-mode-unset",
        "approval.list/panel-doubted",
        "approval.list/panel-moved",
        "approval.list/pending",
        "approval.list/search-after-top-up",
        "approval.list/search-campaign-pending",
        "approval.list/search-first-item",
        "approval.list/search-pending",
        "approval.list/summer-pending",
        "approval.list/unauthorized",
        "approval.list_standing/listed",
        "approval.reject/from-work-item",
        "approval.reject/rejected",
        "approval.set_standing/allowance",
        "approval.set_standing/archived-campaign",
        "approval.set_standing/operation-not-coverable",
        "approval.set_standing/role-refused",
        "approval.set_standing/set",
        "approval.unset_standing/allowance",
        "approval.unset_standing/unset",
        "audience.availability/available",
        "audience.filter_values/industries",
        "audience.preview/audience-unknown",
        "audience.preview/by-definition",
        "audience.preview/by-number",
        "audience.preview/definition-invalid",
        "block.clear/cleared",
        "block.clear/not-open",
        "block.get/one",
        "block.get/unknown",
        "block.list/cleared",
        "block.list/open",
        "campaign.activity/all-30-days",
        "campaign.activity/all-7-days",
        "campaign.activity/all-today",
        "campaign.activity/audience",
        "campaign.activity/audience-nobody-landed",
        "campaign.activity/card-archived-30-days",
        "campaign.activity/card-status-30-days",
        "campaign.activity/contacted-by-the-sequence",
        "campaign.activity/last-7-days",
        "campaign.activity/many",
        "campaign.activity/many-one",
        "campaign.activity/one",
        "campaign.activity/one-archived-not-left-out",
        "campaign.activity/summer",
        "campaign.activity/today",
        "campaign.activity/two",
        "campaign.activity_by_period/audience",
        "campaign.activity_by_period/contacted-7-days",
        "campaign.activity_by_period/contacted-one",
        "campaign.activity_by_period/contacted-today",
        "campaign.activity_by_period/contacted-two",
        "campaign.activity_by_period/replied-7-days",
        "campaign.activity_by_period/replied-one",
        "campaign.activity_by_period/replied-one-archived-not-left-out",
        "campaign.activity_by_period/replied-today",
        "campaign.activity_by_period/replied-two",
        "campaign.add_contacts/already-member",
        "campaign.add_contacts/archived-campaign",
        "campaign.add_contacts/move-in",
        "campaign.add_contacts/move-in-rejected",
        "campaign.add_contacts/one-person",
        "campaign.add_contacts/own-list",
        "campaign.add_contacts/own-list-again",
        "campaign.add_contacts/own-list-archived",
        "campaign.add_contacts/re-enrol-excluded",
        "campaign.add_contacts/several",
        "campaign.add_contacts/to-archived",
        "campaign.archive/archive-spring",
        "campaign.archive/archive-spring-again",
        "campaign.archive/archive-unknown",
        "campaign.audience/first-page",
        "campaign.audience/latest-search",
        "campaign.audience/next-page",
        "campaign.audience/none",
        "campaign.audience/three-audiences",
        "campaign.audience/unknown-campaign",
        "campaign.continue_contacts/continue-held",
        "campaign.finish_contacts/finish-one",
        "campaign.finish_contacts/reason-required",
        "campaign.get/archive-spring",
        "campaign.get/archive-spring-archived",
        "campaign.get/archived",
        "campaign.get/card-archived",
        "campaign.get/card-plan-channels",
        "campaign.get/card-plan-draft",
        "campaign.get/card-plan-unrouted",
        "campaign.get/card-status",
        "campaign.get/card-status-draft",
        "campaign.get/card-unknown-campaign",
        "campaign.get/details",
        "campaign.get/gone",
        "campaign.get/gone-here",
        "campaign.get/in-project-with-folder",
        "campaign.get/inbox",
        "campaign.get/inbox-quiet",
        "campaign.get/making",
        "campaign.get/many",
        "campaign.get/new-agent",
        "campaign.get/new-agent-brief",
        "campaign.get/one",
        "campaign.get/own-list",
        "campaign.get/own-list-archived",
        "campaign.get/own-list-automatic",
        "campaign.get/own-list-paused",
        "campaign.get/own-list-running",
        "campaign.get/send-mode-override",
        "campaign.get/started",
        "campaign.get/summer",
        "campaign.get/unknown",
        "campaign.get/unlinked",
        "campaign.list/archive-after",
        "campaign.list/archive-before",
        "campaign.list/by-project",
        "campaign.list/campaigns-for-picker",
        "campaign.list/card-chips",
        "campaign.list/first-page",
        "campaign.list/for-picker",
        "campaign.list/inbox",
        "campaign.list/include-archived",
        "campaign.list/move-targets",
        "campaign.list/new-agent",
        "campaign.list/query",
        "campaign.list/screen",
        "campaign.list/screen-empty",
        "campaign.list/screen-many",
        "campaign.list/screen-many-next",
        "campaign.list/screen-query",
        "campaign.list_contacts/activity-many",
        "campaign.list_contacts/activity-many-next",
        "campaign.list_contacts/activity-people",
        "campaign.list_contacts/activity-people-all",
        "campaign.list_contacts/activity-removed",
        "campaign.list_contacts/activity-replied",
        "campaign.list_contacts/activity-replied-all",
        "campaign.list_contacts/activity-replied-day",
        "campaign.list_contacts/activity-replied-today",
        "campaign.list_contacts/audience",
        "campaign.list_contacts/audience-activity-replied",
        "campaign.list_contacts/audience-summary-waiting",
        "campaign.list_contacts/audience-unknown",
        "campaign.list_contacts/card-archived",
        "campaign.list_contacts/card-people-empty",
        "campaign.list_contacts/card-people-first",
        "campaign.list_contacts/card-people-query",
        "campaign.list_contacts/card-people-waiting",
        "campaign.list_contacts/everyone",
        "campaign.list_contacts/from-a-search",
        "campaign.list_contacts/query",
        "campaign.list_contacts/query-too-long",
        "campaign.list_contacts/summary-failed",
        "campaign.list_contacts/summary-removed",
        "campaign.list_contacts/summary-waiting",
        "campaign.list_contacts/summary-waiting-after",
        "campaign.list_contacts/unlinked",
        "campaign.pause/with-reason",
        "campaign.remove_contacts/exclude-archived",
        "campaign.remove_contacts/exclude-one",
        "campaign.remove_contacts/move-out",
        "campaign.remove_contacts/move-out-archived",
        "campaign.reopen_contacts/by-person",
        "campaign.reopen_contacts/not-human",
        "campaign.review/already-open",
        "campaign.review/not-active",
        "campaign.review/not-human",
        "campaign.review/requested",
        "campaign.set_send_mode/cleared",
        "campaign.set_send_mode/not-human",
        "campaign.set_send_mode/set",
        "campaign.set_send_mode/warm-automatic",
        "campaign.start/after-pause",
        "campaign.summary/all",
        "campaign.summary/all-after",
        "campaign.summary/archive-after",
        "campaign.summary/archive-before",
        "campaign.summary/archive-spring",
        "campaign.summary/archive-spring-archived",
        "campaign.summary/archived",
        "campaign.summary/audience",
        "campaign.summary/audience-nobody-landed",
        "campaign.summary/audience-two-campaigns",
        "campaign.summary/audience-unknown",
        "campaign.summary/audience-without-archived",
        "campaign.summary/card-archived",
        "campaign.summary/card-chips",
        "campaign.summary/card-plan-channels",
        "campaign.summary/card-plan-draft",
        "campaign.summary/card-plan-unrouted",
        "campaign.summary/card-status",
        "campaign.summary/card-status-draft",
        "campaign.summary/card-status-later",
        "campaign.summary/card-unknown-campaign",
        "campaign.summary/everyone",
        "campaign.summary/everyone-without-archived",
        "campaign.summary/everyone-without-archived-empty",
        "campaign.summary/inbox-all",
        "campaign.summary/inbox-one",
        "campaign.summary/inbox-quiet",
        "campaign.summary/many",
        "campaign.summary/many-next",
        "campaign.summary/new-agent",
        "campaign.summary/some",
        "campaign.summary/some-after",
        "campaign.summary/some-without-archived",
        "campaign.summary/summer",
        "campaign.summary/unlinked",
        "campaign.summary/unlinked-archived-not-left-out",
        "campaign.summary/with-archived",
        "campaign.update/new-agent-name-too-long",
        "campaign.update/new-agent-rename",
        "contact.get/archived",
        "contact.get/imported",
        "contact.get/no-campaign",
        "contact.get/no-first-name",
        "contact.get/oli",
        "contact.get/one",
        "contact.get/person-after-exclude",
        "contact.get/person-after-half-move",
        "contact.get/person-after-move",
        "contact.get/person-finished",
        "contact.get/person-panel",
        "contact.get/person-refused-address",
        "contact.get/unrouted",
        "contact.get/with-campaigns",
        "contact.list/archived",
        "contact.list/by-activity",
        "contact.list/by-activity-empty",
        "contact.list/by-activity-query",
        "contact.list/by-activity-query-aguilar",
        "contact.list/by-activity-sent-from-the-account",
        "contact.list/by-activity-several",
        "contact.list/by-activity-summary-new-without-archived",
        "contact.list/by-activity-summary-query",
        "contact.list/by-activity-summary-waiting",
        "contact.list/by-campaign",
        "contact.list/by-campaign-archived",
        "contact.list/by-campaign-query",
        "contact.list/by-campaign-query-archived",
        "contact.list/by-campaign-query-none",
        "contact.list/by-campaign-summary",
        "contact.list/by-campaign-without-archived",
        "contact.list/by-read",
        "contact.list/campaign-picker",
        "contact.list/campaign-picker-zoe",
        "contact.list/card-people-everyone",
        "contact.list/card-people-nobody",
        "contact.list/card-people-query",
        "contact.list/first-page",
        "contact.list/gone-campaign",
        "contact.list/many",
        "contact.list/many-next",
        "contact.list/query-email",
        "contact.list/query-phone",
        "contact.list/query-too-long",
        "contact.list/summary-with-channel",
        "contact.thread/has-more",
        "contact.thread/messages",
        "contact.thread/next",
        "contact.thread/not-this-contact",
        "contact.threads/has-more",
        "contact.threads/inbox-mateo",
        "contact.threads/inbox-paula",
        "contact.threads/next",
        "contact.threads/no-route",
        "contact.threads/not-linked",
        "contact.threads/provider-failed",
        "contact.threads/two-threads",
        "contact.update/person-channels",
        "contact.update/person-cleared",
        "contact.update/person-primaries",
        "contact.update/person-refused",
        "contact.update/person-saved",
        "decision.answer/answered",
        "decision.answer/card-free-text",
        "decision.get/card-needs-question",
        "decision.get/card-question-2",
        "decision.get/card-question-3",
        "decision.get/for-campaign-row",
        "decision.get/needs-inbox-question",
        "decision.get/needs-question",
        "decision.get/pending-with-options",
        "decision.list/archive-pending",
        "decision.list/by-campaign-pending",
        "decision.list/card-archived",
        "decision.list/card-needs-all",
        "decision.list/card-questions-after-answer",
        "decision.list/card-questions-pending",
        "decision.list/card-status-waiting",
        "decision.list/decided",
        "decision.list/empty",
        "decision.list/needs-inbox-questions",
        "decision.list/needs-questions",
        "decision.list/pending",
        "decision.list/search-campaign-none",
        "decision.list/summer-pending",
        "journal.kinds/first-page",
        "journal.list/by-awaiting-item",
        "journal.list/by-campaign",
        "journal.list/by-campaign-changes",
        "journal.list/by-campaign-replies",
        "journal.list/by-campaign-replies-none",
        "journal.list/by-contact",
        "journal.list/by-contact-changes",
        "journal.list/by-contact-decisions",
        "journal.list/by-contact-empty",
        "journal.list/by-contact-failed",
        "journal.list/by-contact-replied-twice",
        "journal.list/by-contact-replies",
        "journal.list/by-contact-work",
        "journal.list/by-expired-item",
        "journal.list/by-failed-item",
        "journal.list/by-succeeded-item",
        "journal.list/by-work-item",
        "journal.list/card-choice-acts",
        "journal.list/card-choice-acts-none",
        "journal.list/desktop-cards-tested",
        "journal.list/desktop-cards-unnamed-tested",
        "journal.list/oli",
        "journal.list/panel-doubted",
        "journal.list/panel-doubted-approved",
        "journal.list/panel-moved",
        "journal.list/panel-moved-edited",
        "journal.list/person-sent-from-the-account",
        "journal.list/plugins-page-tested",
        "journal.list/search-first",
        "journal.list/settings-tested",
        "journal.list/subscriber-tested",
        "journal.list/subscriber-untested",
        "journal.list/summer",
        "launches.lift/already-lifted",
        "launches.lift/from-needs-you",
        "launches.lift/lifted",
        "launches.lift/not-human",
        "launches.list/campaign",
        "launches.list/campaign-not-found",
        "launches.list/lifted",
        "launches.list/limits",
        "notification.disable/plugin",
        "notification.disable/plugins-page-chat",
        "notification.disable/toast",
        "notification.enable/not-configured",
        "notification.enable/not-named",
        "notification.enable/notifications-off",
        "notification.enable/plugins-page-chat",
        "notification.enable/toast",
        "notification.enable/unknown-channel",
        "notification.name/binding-invalid",
        "notification.name/desktop-cards-unnamed-slack",
        "notification.name/no-binding",
        "notification.name/not-declared",
        "notification.name/plugin",
        "notification.name/toast",
        "notification.test/binding-invalid",
        "notification.test/failed",
        "notification.test/not-named",
        "notification.test/notifications-off",
        "notification.test/plugin",
        "notification.test/subscriber-teams",
        "operation.describe/audience-search",
        "operation.describe/campaign-get",
        "operation.describe/on-a-channel",
        "operation.describe/unknown-channel",
        "plugin.grant/plugins-page-chat-host",
        "plugin.grant/shared-chain-host",
        "plugin.grant/subscriber-host",
        "plugin.grant/subscriber-kinds",
        "plugin.grant/subscriber-read",
        "plugin.grant/subscriber-teams-bad-host",
        "plugin.grant/subscriber-teams-host",
        "plugin.list/card-accounts",
        "plugin.list/card-accounts-reply",
        "plugin.list/card-accounts-routes",
        "plugin.list/desktop-cards",
        "plugin.list/desktop-cards-unnamed",
        "plugin.list/none",
        "plugin.list/plugins-page",
        "plugin.list/plugins-page-refused",
        "plugin.list/reply-unavailable",
        "plugin.list/settings",
        "plugin.list/shared-chain",
        "plugin.list/shared-chain-granted",
        "plugin.list/shared-chain-removed",
        "plugin.list/subscriber-before",
        "plugin.list/subscriber-every-kind",
        "plugin.list/subscriber-granted",
        "plugin.reload/plugins-page",
        "plugin.reload/plugins-page-refused",
        "plugin.reload/subscriber-every-kind",
        "plugin.revoke/plugins-page-chat-host",
        "plugin.set_config/desktop-cards-unnamed-forwarder-url",
        "plugin.set_config/settings-choice",
        "plugin.set_config/settings-destination",
        "plugin.set_config/settings-not-allowed",
        "plugin.set_config/settings-switch",
        "plugin.set_config/settings-token",
        "plugin.set_config/settings-undeclared",
        "plugin.set_config/settings-white-space",
        "plugin.set_config/shared-chain-url",
        "plugin.set_config/subscriber-teams-url",
        "plugin.unset_config/settings-token",
        "preference.list/feedback-level-off",
        "preference.list/feedback-level-suggest",
        "preference.list/mode-automatic-voice-unset",
        "preference.list/modes-every-message",
        "preference.list/none",
        "preference.list/set",
        "preference.set/feedback-level-off",
        "preference.set/feedback-level-suggest",
        "preference.set/invalid-value",
        "preference.set/no-actor",
        "preference.set/not-human",
        "preference.set/send-mode-cold",
        "preference.set/send-mode-cold-every-message",
        "preference.set/send-mode-warm",
        "preference.set/sender",
        "preference.set/tone",
        "preference.set/unknown-key",
        "preference.unset/removed",
        "preference.unset/send-mode-cold",
        "profile.list/default-names-no-profile",
        "profile.list/no-default",
        "profile.list/with-default",
        "profile.set_default/profile-not-found",
        "profile.set_default/set",
        "profile.unset_default/unset",
        "project.create/created",
        "project.create/exists",
        "project.create/invalid-slug",
        "project.create/with-slug",
        "project.get/by-id",
        "project.get/by-slug",
        "project.get/unknown",
        "project.link/made",
        "project.link/present",
        "project.link/relinked",
        "project.list/all",
        "project.list/query",
        "project.update/renamed",
        "reply.count/archived-named",
        "reply.count/every-campaign",
        "reply.count/period-none",
        "reply.count/period-spring",
        "reply.count/until-before-since",
        "reply.record/confidence-out-of-range",
        "reply.record/opt-out-without-contact",
        "reply.record/read-not-whole",
        "reply.record/recorded",
        "reply.record/recorded-by-read",
        "reply.record/recorded-with-decision",
        "reply.record/unknown-goal",
        "role.list/all",
        "rolenote.get/client",
        "rolenote.get/client-empty",
        "rolenote.get/project",
        "rolenote.get/unknown-project",
        "rolenote.list/client",
        "rolenote.list/project",
        "rolenote.set/campaign",
        "rolenote.set/client",
        "rolenote.set/project",
        "rolenote.set/two-levels",
        "route.list/card-accounts",
        "route.list/card-accounts-linkedin-route",
        "route.list/card-accounts-reply",
        "route.list/card-plan-global-channels",
        "route.list/channel-routes",
        "route.list/empty",
        "route.list/reply-unavailable",
        "route.resolve/archive-pause",
        "route.resolve/archive-pause-unusable",
        "route.resolve/card-accounts-autumn-email",
        "route.resolve/card-accounts-autumn-linkedin",
        "route.resolve/card-accounts-spring-email",
        "route.resolve/card-accounts-spring-linkedin",
        "route.resolve/card-accounts-winter-email",
        "route.resolve/card-accounts-winter-later-email",
        "route.resolve/card-accounts-winter-later-linkedin",
        "route.resolve/card-accounts-winter-linkedin",
        "route.resolve/card-plan-email",
        "route.resolve/card-plan-linkedin",
        "route.resolve/card-plan-message-send",
        "route.resolve/card-plan-no-route",
        "route.resolve/card-plan-no-route-email",
        "route.resolve/elsewhere",
        "route.resolve/elsewhere-first",
        "route.resolve/global-default",
        "route.resolve/no-route",
        "route.resolve/on-a-channel",
        "route.resolve/own-route",
        "route.resolve/unknown-channel",
        "route.resolve/unrouted-first",
        "route.set/orphans-search",
        "sender.list/card-accounts-reply",
        "sender.list/card-message-sender",
        "sender.list/card-sender-other",
        "sender.list/card-sender-unnamed",
        "sender.list/card-sender-unread",
        "subscription.list/desktop-cards",
        "subscription.list/desktop-cards-unnamed",
        "subscription.list/one-kind",
        "subscription.list/plugins-page",
        "subscription.list/settings",
        "subscription.list/shared-chain",
        "subscription.list/shared-chain-failed",
        "subscription.list/shared-chain-removed",
        "subscription.list/shared-chain-retrying",
        "subscription.list/shared-chain-sent",
        "subscription.list/subscriber-before",
        "subscription.list/subscriber-every-kind",
        "subscription.list/subscriber-failed",
        "subscription.list/subscriber-host",
        "subscription.list/subscriber-kinds",
        "subscription.list/subscriber-read",
        "subscription.list/subscriber-skipped",
        "subscription.list/subscriber-written",
        "subscription.rewind/not-human",
        "subscription.rewind/plugins-page-sent",
        "subscription.rewind/shared-chain",
        "subscription.rewind/since-without-offset",
        "subscription.rewind/to-a-line",
        "subscription.runs/plugins-page-reply",
        "subscription.runs/plugins-page-sent",
        "subscription.runs/plugins-page-sent-latest",
        "subscription.runs/plugins-page-suppression",
        "subscription.runs/shared-chain",
        "subscription.runs/shared-chain-failed",
        "subscription.runs/shared-chain-failed-latest",
        "subscription.runs/shared-chain-removed-earlier",
        "subscription.runs/shared-chain-removed-latest",
        "subscription.runs/shared-chain-retrying",
        "subscription.runs/shared-chain-retrying-latest",
        "subscription.runs/shared-chain-sent",
        "subscription.runs/shared-chain-sent-latest",
        "subscription.runs/subscriber-bounce",
        "subscription.runs/subscriber-every-kind",
        "subscription.runs/subscriber-failed",
        "subscription.runs/subscriber-failed-latest",
        "subscription.runs/subscriber-provider-sent",
        "subscription.runs/subscriber-reply",
        "subscription.runs/subscriber-sent",
        "subscription.runs/subscriber-skipped",
        "subscription.runs/subscriber-skipped-earlier",
        "subscription.runs/subscriber-skipped-latest",
        "subscription.runs/subscriber-suppression",
        "subscription.runs/subscriber-verdict",
        "subscription.runs/subscriber-written",
        "subscription.runs/subscriber-written-latest",
        "subscription.runs/succeeded",
        "suppression.add/by-read",
        "suppression.add/person-email",
        "suppression.add/person-linkedin",
        "suppression.add/person-refused-address",
        "suppression.list/aguilar-email-clear",
        "suppression.list/grace-email-clear",
        "suppression.list/mateo-email-clear",
        "suppression.list/mateo-linkedin-clear",
        "suppression.list/mateo-phone-clear",
        "suppression.list/person-email-clear",
        "suppression.list/person-email-listed",
        "suppression.list/person-linkedin-clear",
        "suppression.list/person-linkedin-listed",
        "suppression.list/person-phone-clear",
        "suppression.list/person-refused-address-clear",
        "suppression.list/person-refused-address-listed",
        "suppression.list/person-second-email-clear",
        "suppression.remove/by-entry",
        "suppression.remove/person-email",
        "suppression.remove/person-linkedin",
        "system.info/desktop-cards",
        "system.info/desktop-cards-unnamed",
        "system.info/plugins-page",
        "system.info/released-plugin-behind",
        "system.info/released-plugin-current",
        "system.info/released-plugin-differs",
        "system.info/released-plugin-not-installed",
        "system.info/send-modes-set",
        "system.info/settings",
        "system.info/shared-chain",
        "system.info/subscriber",
        "system.info/subscriber-every-kind",
        "system.info/subscriber-granted",
        "system.info/with-ui",
        "system.info/without-ui",
        "ui.revoke/never-used",
        "ui.revoke/one",
        "ui.revoke/stale",
        "ui.tokens/aged",
        "ui.tokens/none",
        "ui.tokens/two",
        "workitem.cancel/reason",
        "workitem.count/ada-done",
        "workitem.count/ada-now",
        "workitem.count/ada-planned",
        "workitem.count/done",
        "workitem.count/failed",
        "workitem.count/failed-on-16",
        "workitem.count/failed-on-17",
        "workitem.count/filtered",
        "workitem.count/many-done",
        "workitem.count/many-now",
        "workitem.count/many-planned",
        "workitem.count/now",
        "workitem.count/panel-doubted-approved-done",
        "workitem.count/panel-doubted-approved-now",
        "workitem.count/panel-doubted-approved-planned",
        "workitem.count/panel-doubted-done",
        "workitem.count/panel-doubted-now",
        "workitem.count/panel-doubted-planned",
        "workitem.count/panel-moved-done",
        "workitem.count/panel-moved-edited-done",
        "workitem.count/panel-moved-edited-now",
        "workitem.count/panel-moved-edited-planned",
        "workitem.count/panel-moved-now",
        "workitem.count/panel-moved-planned",
        "workitem.count/planned",
        "workitem.count/planned-on-16",
        "workitem.count/planned-on-17",
        "workitem.count/search-done",
        "workitem.count/search-now",
        "workitem.count/search-planned",
        "workitem.count/smb-done",
        "workitem.count/smb-manager-done",
        "workitem.count/smb-manager-now",
        "workitem.count/smb-now",
        "workitem.count/smb-operations-done",
        "workitem.count/smb-operations-now",
        "workitem.count/smb-operations-planned",
        "workitem.count/smb-planned",
        "workitem.count/smb-roles-done",
        "workitem.count/smb-roles-now",
        "workitem.count/smb-roles-planned",
        "workitem.count/tomas-done",
        "workitem.count/tomas-now",
        "workitem.count/tomas-planned",
        "workitem.count/unknown-campaign-done",
        "workitem.count/unknown-campaign-now",
        "workitem.count/unknown-campaign-planned",
        "workitem.count/zero",
        "workitem.create/provider-archived",
        "workitem.create/provider-contact-update",
        "workitem.create/researcher-archived",
        "workitem.create/researcher-asked",
        "workitem.create/researcher-asked-plain",
        "workitem.get/awaiting",
        "workitem.get/card-follow-letter",
        "workitem.get/card-follow-parked",
        "workitem.get/card-invitation-parked",
        "workitem.get/card-message-approved",
        "workitem.get/card-message-parked",
        "workitem.get/card-message-reparked",
        "workitem.get/card-message-requeued",
        "workitem.get/card-reply-marked-parked",
        "workitem.get/card-reply-marked-reparked",
        "workitem.get/card-reply-marked-requeued",
        "workitem.get/card-reply-parked",
        "workitem.get/expired",
        "workitem.get/failed",
        "workitem.get/inside-a-run",
        "workitem.get/needs-message-cancelled",
        "workitem.get/needs-message-parked",
        "workitem.get/needs-message-requeued",
        "workitem.get/needs-page-two-parked",
        "workitem.get/needs-two-first-parked",
        "workitem.get/open",
        "workitem.get/panel-doubted",
        "workitem.get/panel-doubted-approved",
        "workitem.get/panel-moved",
        "workitem.get/panel-moved-edited",
        "workitem.get/parked-edited-send",
        "workitem.get/parked-send",
        "workitem.get/researcher-finding",
        "workitem.get/researcher-finding-second",
        "workitem.get/search-first",
        "workitem.get/succeeded",
        "workitem.list/ada-now",
        "workitem.list/archive-open",
        "workitem.list/by-block",
        "workitem.list/by-campaign-planned",
        "workitem.list/by-campaign-running",
        "workitem.list/by-contact",
        "workitem.list/by-contact-open",
        "workitem.list/by-contact-open-imported",
        "workitem.list/by-contact-open-none",
        "workitem.list/creating-none",
        "workitem.list/creating-open",
        "workitem.list/done",
        "workitem.list/empty",
        "workitem.list/failed",
        "workitem.list/failed-on-16",
        "workitem.list/failed-on-17",
        "workitem.list/now",
        "workitem.list/oli-open",
        "workitem.list/panel-doubted-approved-now",
        "workitem.list/panel-doubted-now",
        "workitem.list/panel-moved-edited-now",
        "workitem.list/panel-moved-now",
        "workitem.list/planned",
        "workitem.list/planned-many",
        "workitem.list/planned-many-next",
        "workitem.list/researcher-findings",
        "workitem.list/researcher-findings-two",
        "workitem.list/review-latest",
        "workitem.list/review-none",
        "workitem.list/search-now",
        "workitem.list/smb-now",
        "workitem.list/smb-operations-planned",
        "workitem.list/smb-planned",
        "workitem.list/smb-roles-planned",
        "workitem.list/summer-planned",
        "workitem.list/summer-running",
        "workitem.list/tomas-now",
        "workitem.list/unknown-campaign",
        "workitem.update/card-message-edited",
        "workitem.update/card-reply-marked-edited",
        "workitem.update/card-reply-markup-refused",
        "workitem.update/dates",
        "workitem.update/finished-meanwhile",
        "workitem.update/needs-message-edited",
    ];

    public static string Root => Path.Combine(RepositoryTree.Root(), "docs", "api", "fixtures");

    public static string PathOf(string @case) => Path.Combine(Root, @case.Replace('/', Path.DirectorySeparatorChar) + ".json");

    public static bool Updating => Environment.GetEnvironmentVariable(UpdateVariable) == "1";

    // Relaxed escaping so a mark like <data> reads as written; the files are documents, never wire bytes.
    private static readonly JsonSerializerOptions Pretty = new(JasonJson.Options) { WriteIndented = true, IndentSize = 2, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <summary>
    /// The file's text for an exchange: indented, LF, one final newline, so a diff reads as a document. A format character,
    /// which nobody would see in it, is written as its escape.
    /// </summary>
    public static string Text(JsonObject exchange)
    {
        ArgumentNullException.ThrowIfNull(exchange);
        return Unseen().Replace(
            exchange.ToJsonString(Pretty).Replace("\r\n", "\n", StringComparison.Ordinal),
            found => string.Create(CultureInfo.InvariantCulture, $"\\u{(int)found.Value[0]:X4}")) + "\n";
    }

    [GeneratedRegex(@"\p{Cf}")]
    private static partial Regex Unseen();

    /// <summary>Compares, or writes under the variable, and says what to do otherwise.</summary>
    public static void Hold(string @case, JsonObject exchange)
    {
        Assert.True(Cases.Contains(@case, StringComparer.Ordinal), $"'{@case}' is recorded but not catalogued in ApiFixtures.Cases; add it there so the catalog test sees it.");
        var path = PathOf(@case);
        var text = Text(exchange);
        var existing = File.Exists(path) ? File.ReadAllText(path).Replace("\r\n", "\n", StringComparison.Ordinal) : null;
        if (existing == text)
        {
            return;
        }

        if (Updating)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, text);
            return;
        }

        var first = FirstDifference(existing, text);
        Assert.Fail($"The recorded exchange '{@case}' differs from {path}{Environment.NewLine}{first}{Environment.NewLine}"
            + $"If the runtime's answer changed on purpose, rerun this test with {UpdateVariable}=1 and commit the file; the UI's own checks then say what to update on its side.");
    }

    private static string FirstDifference(string? existing, string produced)
    {
        if (existing is null)
        {
            return "The file does not exist yet.";
        }

        var a = existing.Split('\n');
        var b = produced.Split('\n');
        for (var line = 0; line < Math.Max(a.Length, b.Length); line++)
        {
            var left = line < a.Length ? a[line] : "<end>";
            var right = line < b.Length ? b[line] : "<end>";
            if (left != right)
            {
                return string.Create(CultureInfo.InvariantCulture, $"line {line + 1}: committed '{left}', produced '{right}'");
            }
        }

        return "The texts differ only in line endings or a final newline.";
    }
}

/// <summary>A cursor under a scrubbing that numbers cursors is not the base64url of an id: the recording row cannot write it.</summary>
public sealed class CursorNotScrubbableException(string cursor)
    : Exception($"The cursor '{cursor}' is not the base64url of an id, so it cannot be numbered like the ids it holds.");

/// <summary>
/// Replaces what varies between runs with stable words: ids by prefix in order of first appearance, digests in order of
/// first appearance, the data directory by a mark, the home the runtime was given by <c>~</c> — so a folder under the harness root
/// reads as it would on a person's machine, <c>~/Jason/projects/…</c> — and the values the clock does not control by
/// fixed ones. A page's cursor is the base64 of the id of the row it stopped at, so where the ids are the runtime's own
/// and not fixed by the test (<paramref name="cursors"/>) a cursor is decoded, its ids numbered like any other, and
/// written again; a test that fixes its ids leaves it off, and its files keep the cursor as the runtime wrote it. Where
/// handlers ran as real children (<paramref name="durations"/>), what each took is written as <see cref="FixedDuration"/>.
/// </summary>
public sealed partial class FixtureScrubber(string dataDir, string? home = null, bool cursors = false, bool durations = false)
{
    public const string FixedMoment = "2026-10-16T09:00:00.000Z";

    /// <summary>What a measured <c>duration_ms</c> is written as where the recording asks for it (<c>durations</c>).</summary>
    public const int FixedDuration = 250;

    private static readonly string[] MomentKeys = ["started_at", "loaded_at", "activated_at", "checked_at"];

    private readonly Dictionary<string, string> _ids = new(StringComparer.Ordinal);
    private readonly Dictionary<string, int> _countByPrefix = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _digests = new(StringComparer.Ordinal);

    private readonly Dictionary<string, string> _leaves = new(StringComparer.Ordinal);
    private readonly Dictionary<string, int> _ports = new(StringComparer.Ordinal);

    /// <summary>A stand-in's port as a recorded exchange writes it: 61001 for the first one seen, 61002 for the next.</summary>
    private int Port(string port)
    {
        if (!_ports.TryGetValue(port, out var written))
        {
            written = 61001 + _ports.Count;
            _ports[port] = written;
        }

        return written;
    }

    /// <summary>
    /// <see cref="FixedMoment"/> as a campaign folder's leaf writes a moment. Every leaf is written with it: it is fixed,
    /// and is not the recorded campaign's own <c>created_at</c>, which the run's clock decides.
    /// </summary>
    public static readonly string FixedLeafMoment = DateTime
        .Parse(FixedMoment, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind)
        .ToString("yyyy-MM-dd-HHmmss", CultureInfo.InvariantCulture);

    public JsonNode? Scrub(JsonNode? node, string? key = null)
    {
        switch (node)
        {
            case JsonObject obj:
                // An attempt's moments were seeded by the recording test, not read off a running clock; only the
                // runtime's own moments (when it started, when a plugin loaded) are volatile.
                var seeded = obj.ContainsKey("claimed_at");
                var scrubbed = new JsonObject();
                foreach (var (name, child) in obj)
                {
                    scrubbed[name] = seeded && MomentKeys.Contains(name, StringComparer.Ordinal) ? child?.DeepClone() : Scrub(child, name);
                }

                return scrubbed;
            case JsonArray array:
                return new JsonArray([.. array.Select(child => Scrub(child))]);
            case JsonValue value when value.TryGetValue<string>(out var text):
                return JsonValue.Create(cursors && key is "cursor" or "next_cursor" ? Cursor(text) : Leaves(Text(text, key)));
            case JsonValue value when key == "pid" && value.TryGetValue<int>(out _):
                return JsonValue.Create(4242);
            case JsonValue value when key is "port" or "configured_port" && value.TryGetValue<int>(out _):
                return JsonValue.Create(52766);
            case JsonValue value when durations && key == "duration_ms" && value.GetValueKind() == JsonValueKind.Number:
                return JsonValue.Create(FixedDuration);
            default:
                return node?.DeepClone();
        }
    }

    private string Text(string text, string? key)
    {
        if (key is not null && MomentKeys.Contains(key, StringComparer.Ordinal))
        {
            return FixedMoment;
        }

        // The build stamp carries a commit hash, so it would change with every commit.
        if (key == "runtime_version")
        {
            return "0.0.0-recorded";
        }

        if (Ulid().IsMatch(text) && Ulid().Match(text).Length == text.Length)
        {
            return Id(text);
        }

        if (Digest().IsMatch(text))
        {
            // Not hex on purpose: the catalog test holds every file free of real digests. Numbered by first appearance, as
            // ids are, so two equal digests read as one word: a journal key is a digest wherever the runtime makes it one,
            // and the screens tell two lines that say one thing by their equal keys.
            if (!_digests.TryGetValue(text, out var word))
            {
                word = "sha256:recorded-" + (_digests.Count + 1).ToString(CultureInfo.InvariantCulture);
                _digests[text] = word;
            }

            return word;
        }

        // The home first: it is named after the data directory, so the data directory's mark would take its beginning.
        if (home is not null && text.Contains(home, StringComparison.Ordinal))
        {
            text = text.Replace(home, "~", StringComparison.Ordinal).Replace('\\', '/');
        }

        if (text.Contains(dataDir, StringComparison.Ordinal))
        {
            return text.Replace(dataDir, "<data>", StringComparison.Ordinal).Replace('\\', '/');
        }

        // A program the test tree holds, such as the stand-in a provider's package resolves its executable to, is a
        // program on this machine's disk: it is recorded by its name alone, with no folder and no platform's extension.
        var tree = AppContext.BaseDirectory;
        if (text.StartsWith(tree, StringComparison.OrdinalIgnoreCase))
        {
            return "<bin>/" + Path.GetFileNameWithoutExtension(text);
        }

        // A stand-in on the loopback interface listens on a port the run chose, which a package pointed at it names in its
        // host: each port is a fixed number by the order it first appears, so a story with two stand-ins keeps them two.
        text = LoopbackPort().Replace(text, match => "127.0.0.1:" + Port(match.Groups[1].Value));

        // An id inside a longer text, such as a URL or a message, is mapped the same way.
        return Ulid().Replace(text, match => Id(match.Value));
    }

    /// <summary>
    /// A campaign folder's leaf in a path — the segment after <c>campaigns/</c>, when the campaign was made and the end of
    /// its id, which a run's clock and its ids decide — is written as one stable word: the fixed moment
    /// (<see cref="FixedLeafMoment"/>, never the campaign's own), and the end of the campaign id it was scrubbed to
    /// (<c>cmp001</c> for <c>cmp_1</c>), or a number of its own by first appearance where no campaign id seen ends so. A
    /// text of the same shape anywhere else is left as it is.
    /// </summary>
    private string Leaves(string text) => Leaf().Replace(text, match =>
    {
        var tail = match.Groups["tail"].Value;
        if (!_leaves.TryGetValue(tail, out var word))
        {
            var owner = _ids
                .Where(pair => pair.Key.StartsWith("cmp_", StringComparison.Ordinal))
                .FirstOrDefault(pair => pair.Key[^6..].Equals(tail, StringComparison.OrdinalIgnoreCase)).Value;
            word = owner is not null
                ? "cmp" + owner[(owner.IndexOf('_') + 1)..].PadLeft(3, '0')
                : "leaf" + (_leaves.Count + 1).ToString(CultureInfo.InvariantCulture).PadLeft(2, '0');
            _leaves[tail] = word;
        }

        return FixedLeafMoment + "-" + word + match.Groups["n"].Value;
    });

    private string Cursor(string cursor)
    {
        if (!System.Buffers.Text.Base64Url.IsValid(cursor))
        {
            throw new CursorNotScrubbableException(cursor);
        }

        var id = System.Text.Encoding.UTF8.GetString(System.Buffers.Text.Base64Url.DecodeFromChars(cursor));
        return System.Buffers.Text.Base64Url.EncodeToString(System.Text.Encoding.UTF8.GetBytes(Text(id, null)));
    }

    private string Id(string id)
    {
        if (_ids.TryGetValue(id, out var known))
        {
            return known;
        }

        var prefix = id[..id.IndexOf('_')];
        var n = _countByPrefix.GetValueOrDefault(prefix) + 1;
        _countByPrefix[prefix] = n;
        return _ids[id] = $"{prefix}_{n.ToString(CultureInfo.InvariantCulture)}";
    }

    [GeneratedRegex("\\b([a-z]{2,8})_[0-9A-HJKMNP-TV-Z]{26}\\b")]
    private static partial Regex Ulid();

    [GeneratedRegex(@"\b127\.0\.0\.1:(\d+)\b")]
    private static partial Regex LoopbackPort();

    [GeneratedRegex("^sha256:[0-9a-f]{64}$")]
    private static partial Regex Digest();

    [GeneratedRegex(@"(?<=campaigns[/\\])\d{4}-\d{2}-\d{2}-\d{6}-(?<tail>[0-9a-z]{6})(?<n>-\d+)?(?![0-9A-Za-z-])")]
    private static partial Regex Leaf();
}
