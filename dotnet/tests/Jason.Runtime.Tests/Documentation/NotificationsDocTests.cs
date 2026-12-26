using System.Globalization;
using System.Text.RegularExpressions;
using Jason.Contracts.Notifications;
using Jason.Runtime.Journal;
using Jason.Runtime.Notifications;
using Jason.Runtime.Notifications.Desktop;

namespace Jason.Runtime.Tests.Documentation;

/// <summary>
/// The page that says what notifies, when, what it says, where it can appear and what it leaves — and the pages around
/// it that used to say nothing notifies anybody. Every number is read from the code that decides it and every word from
/// the constants a line carries, so a changed default or a new outcome fails here rather than on a page.
/// </summary>
[Pages]
public sealed partial class NotificationsDocTests
{
    private static string Page() => Flat(Source("docs/notifications.md"));

    [Theory]
    [Critical(Family.D3, "a page says what the tree has outgrown")]
    [InlineData("A notification is a pointer: how many approvals and questions are waiting, how many replies came in, how many protective actions failed, how many accounts have events Jason did not read, how many provider blocks hold how many work items, how many items wait on a daily limit of launches, how many emails bounced, and where to look. It decides nothing, and nothing is approved by reacting to it.")]
    [InlineData("Eight things, and only these:")]
    [InlineData("**a reply a person wrote** — a reply a role judged, inside a run, a person's own: a `reply_classified` verdict with the nature `person` that names the run's attempt ([inbound-sync.md](inbound-sync.md)). It wakes a pointer when the run that judged it ends — its `workitem_succeeded`, `workitem_failed` or `workitem_expired` line — so the approval the answer the responder drafted needs, parked at the campaign's next claim, which in a quiet campaign is the next scan, is said in the same pointer; a verdict recorded after its run already ended wakes one by its own line.")]
    [InlineData("The pointer counts each reply once, by the key every verdict on it carries, however many campaigns judged it, and never again once a pointer that reached anybody said it.")]
    [InlineData("an automatic answer, a bounce, an opt-out and a verdict that does not say are no person's reply: none of them is counted, and an opt-out tells nobody.")]
    [InlineData("not a reply no role judged a person's own or an invitation accepted")]
    [InlineData("`counts.replies` is how many replies a role judged a person's own in the same window, counted by reply: by the key every `reply_classified` verdict on one reply carries, in each campaign that judged it")]
    [InlineData("it is 0 while `Notifications:Replies` is `false`, and a line written before 0.50.0 has none.")]
    [InlineData("Of a reply, nothing travels but how many came in: not the person, the address, what they wrote, the thread, the verdict's words, the plugin or a campaign.")]
    [InlineData("A reply has no command of its own either")]
    [InlineData("Nor is there one for replies alone: `Notifications:Replies` is a line of the file too, and it changes what is said, never a channel.")]
    [InlineData("**an email that bounced** — a provider event of the kind `bounce` that a read of an account found and the events store said in a campaign, as a `provider_event_observed` line ([events.md](events.md) §4). It wakes a pointer by that line, and the pointer counts each such event once, however many campaigns it reached. An event the store keeps as history, or one that reaches no campaign, says no line and is not counted: what is not said is not notified.")]
    [InlineData("`counts.bounces` is how many emails bounced in the same window, counted by event: by the key every `provider_event_observed` line of one bounce carries, in each campaign it reached, so one bounce said in three campaigns is one.")]
    [InlineData("A bounce has no command of its own: the journal's list of provider events shows the replies found and the invitations accepted beside the bounces, so a bounce is left to the agent, alone and beside anything else. The commands are named in the order the things are said until the next would not fit the message the delivery contract takes, and the things after it are left to the agent the pointer names first: the things said first keep their commands, and eight things said at once still fit.")]
    [InlineData("It is said once, by block, from the first `provider_blocked` line it writes; a block cleared before the pointer is sent is not said. A protective action a block holds is parked, not failed, so it is said here and never as a protective action that failed.")]
    [InlineData("An account whose reads keep failing is not counted while they fail: a failing read skips nothing, so no span went unread.")]
    [InlineData("and in the runtime's log, read with `jason logs`, as a warning naming the source, the code and the class.")]
    [InlineData("A failure that outlasts the 30 days leaves a gap, which the first read that succeeds says, and which is counted like any other.")]
    [InlineData("`counts.blocks` is how many provider blocks were first said in the same window")]
    [InlineData("`counts.held` is how many items waited on a daily limit when this notification was sent, read as it was sent")]
    [InlineData("**an item held at a daily limit of launches** — a role spent what `Launches:MaxPerDay` allows it for the day, in a campaign, and the claim set the item aside until the installation's next midnight")]
    [InlineData("A hold also says the way out for today, straight after its count: \"To go on today, tell your agent: ignore the limit, or run jason launches lift --actor human:<your name>.\"")]
    [InlineData("It wakes a pointer once, by the `workitem_waiting` line that names `held_by`, and the pointer counts every item that waits on such a limit as it is sent, whichever campaign it is in; a hold let go before the pointer is sent is not said.")]
    [InlineData("Whether a block is the account's or one sending account's, and what lifts it, is read at `jason block list`; the pointer says only how many.")]
    [InlineData("A block is said while it is open, whatever it holds, because it is still the person's to fix and the next item parks on it.")]
    [InlineData("The work items it holds are the work items parked on it, as `block.get`'s `held_count` counts them, so a pointer's count, `jason block get` and `jason workitem list --block` agree.")]
    [InlineData("**a protective action that failed** — work the catalogue runs even in a paused campaign, recording an opt-out, pausing a campaign, taking back a send or stopping a search, that ended failed or expired, in a campaign of any status.")]
    [InlineData("**What never travels:** the campaign's name, a contact's name or address, what an approval is about or its preview, a question's words or its options, the error a failed action ended with, the operation and its arguments, and any id of a work item or attempt. A campaign's public id travels only in the sentence about failed protective actions, at most three of them, to say where to look: an opaque `cmp_…` that names nothing by itself. Of an account whose events were not read, nothing travels but how many such accounts there are. Of a provider block, nothing travels but how many blocks there are and how many work items they hold: not its link, its reason, a sending account's identifier, the plugin or a campaign. Of a hold, nothing travels but how many items wait: not the role, the limit, the item or the campaign. Of an email that bounced, nothing travels but how many bounced: not the address, the person, the message, the provider's word for the bounce, the plugin or a campaign. Of a reply, nothing travels but how many came in: not the person, the address, what they wrote, the thread, the verdict's words, the plugin or a campaign. The pointer is made from eight counts, those ids, and nothing else — and in the toast on Windows and Linux alone, when exactly one approval or one question waits, that item's opaque `apr_…` or `dec_…` id, which a click opens on: on Windows in the toast's `jason:` link (§7), on Linux kept by the runtime beside the notification it showed, which reaches only the command its click starts (§4). That id is never in the words, never in a plugin channel's input, never sent to Linux's notification server, and never in a toast on macOS.")]
    [InlineData("A first start walks no history: a protective failure journaled before the first start that ever wrote a line is not counted by a pointer — the work-item list is where it shows.")]
    [InlineData("A notification that reached nobody carries `delivered_through` forward unchanged, as it carries `last_delivered_at`, so the next one counts those failures again with any new ones. Neither key is sent to a channel: `delivered_through` is a position in the journal, and the count reaches a channel only as words in the message.")]
    [InlineData("Everything here is computed at a dispatcher scan from what the journal records, never from a timer inside the runtime, which ends at every sign-out.")]
    [InlineData("never less than two of the dispatcher's ticks")]
    [InlineData("Windows' Do not disturb is invisible to Jason: the notification goes to the notification center without a banner, and Jason records it delivered.")]
    [InlineData("Switched off in Settings → System → Notifications, the notification is not shown, and Jason records it silenced — not delivered and not failed.")]
    [InlineData("A notification is a pointer. Each channel's outcome is one of `delivered`; `failed`, with its code and class — a server still unreachable after its one retry is failed, and so is a delivery whose input the runtime's own half of the delivery contract refuses before the plugin runs, `input_invalid` (`validation`); or `not_attempted`, with its reason, for a channel that cannot reach anybody: `off`, `no_desktop`, `not_declared`, `unavailable` or `binding_invalid`. The toast has a fourth, `silenced`, for a notification Windows did not show because the person switched Jason off. No outcome is ever a failure of the parked item, the approval or the decision, and a delivery never reads, writes or re-times any of them.")]
    [InlineData("jason journal list --kind notification_sent")]
    [InlineData("`attempts` is written for every outcome but `not_attempted` — `delivered`, `silenced` and `failed` each say how many times the channel was tried.")]
    public void The_page_says_it(string sentence) => Assert.Contains(sentence, Page(), StringComparison.Ordinal);

    /// <summary>Where a pointer about failed protective work sends a person, as the composer writes it.</summary>
    [Fact]
    [Critical(Family.D3, "a page says what the tree has outgrown")]
    public void The_page_shows_where_a_pointer_about_failed_work_sends_a_person() =>
        Assert.Contains($"1 protective action failed in Jason, in cmp_01K…. {Jason.Runtime.Notifications.NotificationComposer.LookAtFailures}", Page(), StringComparison.Ordinal);

    /// <summary>Where a pointer about an account whose events were not read sends a person, as the composer writes it.</summary>
    [Fact]
    [Critical(Family.D3, "a page says what the tree has outgrown")]
    public void The_page_shows_where_a_pointer_about_unread_events_sends_a_person() =>
        Assert.Contains(Jason.Runtime.Notifications.NotificationComposer.Compose(0, 0, eventGaps: 1).Text, Page(), StringComparison.Ordinal);

    /// <summary>Where a pointer about a provider block sends a person, as the composer writes it.</summary>
    [Fact]
    [Critical(Family.D3, "a page says what the tree has outgrown")]
    public void The_page_shows_where_a_pointer_about_a_block_sends_a_person() =>
        Assert.Contains(Jason.Runtime.Notifications.NotificationComposer.Compose(0, 0, blocks: new HeldByBlocks(1, 4)).Text, Page(), StringComparison.Ordinal);

    /// <summary>Where a pointer about items held at a daily limit sends a person, as the composer writes it.</summary>
    [Fact]
    [Critical(Family.D3, "a page says what the tree has outgrown")]
    public void The_page_shows_where_a_pointer_about_a_hold_sends_a_person() =>
        Assert.Contains(Jason.Runtime.Notifications.NotificationComposer.Compose(0, 0, held: 2).Text, Page(), StringComparison.Ordinal);

    /// <summary>The way out the page quotes is the one the composer says, word for word.</summary>
    [Fact]
    [Critical(Family.D3, "a page says what the tree has outgrown")]
    public void The_page_quotes_the_hold_s_way_out_as_the_composer_says_it() =>
        Assert.Contains($"\"{Jason.Runtime.Notifications.NotificationComposer.LiftHold}\"", Regex.Replace(Page(), @"\s+", " "), StringComparison.Ordinal);

    /// <summary>Where a pointer about emails that bounced sends a person, as the composer writes it.</summary>
    [Fact]
    [Critical(Family.D3, "a page says what the tree has outgrown")]
    public void The_page_shows_where_a_pointer_about_bounces_sends_a_person() =>
        Assert.Contains(Jason.Runtime.Notifications.NotificationComposer.Compose(0, 0, bounces: 2).Text, Page(), StringComparison.Ordinal);

    /// <summary>Where a pointer about replies sends a person, alone and beside the approval an answer needs, as the composer writes it.</summary>
    [Fact]
    [Critical(Family.D3, "a page says what the tree has outgrown")]
    public void The_page_shows_where_a_pointer_about_replies_sends_a_person()
    {
        Assert.Contains(Jason.Runtime.Notifications.NotificationComposer.Compose(0, 0, replies: 2).Text, Page(), StringComparison.Ordinal);
        Assert.Contains(Jason.Runtime.Notifications.NotificationComposer.Compose(1, 0, replies: 1).Text, Page(), StringComparison.Ordinal);
    }

    /// <summary>How a count past four digits is said, as the composer says it.</summary>
    [Fact]
    [Critical(Family.D3, "a page says what the tree has outgrown")]
    public void The_page_says_how_a_count_past_four_digits_is_said() =>
        Assert.Contains(
            $"A count past {Jason.Runtime.Notifications.NotificationComposer.MaxSaid.ToString(CultureInfo.InvariantCulture)} is said as \"{Jason.Runtime.Notifications.NotificationComposer.PastFourDigits}\", so the longest pointer fits whatever the counts are",
            Page(),
            StringComparison.Ordinal);

    /// <summary>The settings table is the code's own: every name the section binds, with its default.</summary>
    [Fact]
    [Critical(Family.D3, "a page says what the tree has outgrown")]
    public void The_settings_table_prints_the_settings_this_build_has_with_their_defaults()
    {
        var page = Source("docs/notifications.md");
        var defaults = new NotificationsOptions();
        (string Name, string Default)[] rows =
        [
            (nameof(NotificationsOptions.Enabled), "true"),
            (nameof(NotificationsOptions.Toast), "true"),
            (nameof(NotificationsOptions.Replies), "true"),
            (nameof(NotificationsOptions.QuietSeconds), defaults.QuietSeconds.ToString(CultureInfo.InvariantCulture)),
            (nameof(NotificationsOptions.MaxWaitSeconds), defaults.MaxWaitSeconds.ToString(CultureInfo.InvariantCulture)),
            (nameof(NotificationsOptions.MinIntervalMinutes), defaults.MinIntervalMinutes.ToString(CultureInfo.InvariantCulture)),
        ];

        Assert.True(defaults.Enabled && defaults.Toast && defaults.Replies);
        foreach (var (name, value) in rows)
        {
            Assert.Contains($"| `{NotificationsOptions.Section}:{name}` | `{value}` |", page, StringComparison.Ordinal);
        }

        Assert.Contains($"| `{NotificationsOptions.Section}:{nameof(NotificationsOptions.Plugins)}:<id>` |", page, StringComparison.Ordinal);
    }

    /// <summary>The ranges the table prints are the validator's own, read from the constants it checks against.</summary>
    [Fact]
    [Critical(Family.D3, "a page says what the tree has outgrown")]
    public void The_settings_table_prints_the_ranges_the_validator_holds()
    {
        var page = Page();
        static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);
        Assert.Contains($"how long the newest line of a burst must be quiet, {Number(NotificationsOptions.QuietSecondsMin)} to {Number(NotificationsOptions.QuietSecondsMax)} |", page, StringComparison.Ordinal);
        Assert.Contains($"may wait, from `QuietSeconds` to {Number(NotificationsOptions.MaxWaitSecondsMax)} |", page, StringComparison.Ordinal);
        Assert.Contains($"reached anybody, {Number(NotificationsOptions.MinIntervalMinutesMin)} to {Number(NotificationsOptions.MinIntervalMinutesMax)}; 0 is no floor |", page, StringComparison.Ordinal);
    }

    /// <summary>"At most so many a day" is the floor's arithmetic at the defaults, said from the code.</summary>
    [Fact]
    [Critical(Family.D3, "a page says what the tree has outgrown")]
    public void The_page_says_how_many_a_day_the_floor_allows_at_the_defaults()
    {
        var perDay = 24 * 60 / new NotificationsOptions().MinIntervalMinutes;
        Assert.Contains($"at most {perDay.ToString(CultureInfo.InvariantCulture)} a day at the defaults", Page(), StringComparison.Ordinal);
    }

    /// <summary>The words a line can carry, each printed on the page, from the constants the line is written with.</summary>
    [Fact]
    [Critical(Family.D3, "a page says what the tree has outgrown")]
    public void The_page_prints_every_word_a_line_can_carry()
    {
        var page = Page();
        foreach (var word in ChannelResults.All.Concat(NotAttemptedReasons.All).Concat(SilencedReasons.All))
        {
            Assert.Contains($"`{word}`", page, StringComparison.Ordinal);
        }
    }

    /// <summary>The pages that used to say nothing notifies anybody, or that notification plugins are only reserved, say what is true now.</summary>
    [Theory]
    [Critical(Family.D3, "a page says what the tree has outgrown")]
    [InlineData("docs/plugins.md", "`kind: notification` plugins are invoked for the delivery contract, never for a canonical operation: §14")]
    [InlineData("docs/plugins.md", "a `notification` plugin was asked for a canonical operation, or a provider for a delivery")]
    [InlineData("docs/plugins.md", "**Notification plugins are not routed**: a route to one is refused at activation with `route_plugin_kind_not_invocable`; they are reached through the `Notifications` settings instead (§14).")]
    [InlineData("docs/plugins.md", "## 14. Writing a notification plugin")]
    [InlineData("docs/plugins.md", "**Testing it.** A loopback server stands in for the service. Grant `127.0.0.1:<port>` and put that host in a copy of the manifest, or grant it alone where the manifest says `any_granted_host`, then invoke the package through the plugin host the way §12 describes, with an input like the one above. The ntfy package's own tests do the latter, end to end.")]
    [InlineData("docs/routing.md", "the plugin is a notification plugin, which performs no canonical operation; it is reached through the `Notifications` settings instead")]
    [InlineData("docs/routing.md", "rather than with what it is; it is reached through the `Notifications` settings instead.")]
    [InlineData("docs/work-execution.md", "A parked approval and a raised question are notified as a pointer ([notifications.md](notifications.md)); pull is still the floor: a person finds out what is waiting, and decides, by asking (`jason approval list`).")]
    [InlineData("docs/contracts/README.md", "## The delivery contract")]
    [InlineData("plugins/README.md", "| [`ntfy/`](ntfy/README.md) |")]
    [InlineData("docs/INSTALL.md", "**Three things are this account's rather than this installation's**: the logon registration, the notification registration on Windows, and the agent harnesses.")]
    [InlineData("docs/INSTALL.md", "takes the registrations and the harness skills the first one made as well. The `jason:` link goes only where its command names this executable.")]
    [InlineData("docs/INSTALL.md", "the two entries Windows made for it at the first toast, and the `jason:` link where its command names this executable — after the runtime")]
    [InlineData("docs/release-and-update.md", "and the `jason:` link where its command names this executable — one whose command is other than this installation's is kept, since it may be another installation's or a spelling of this one, and another program's never touched.")]
    [InlineData("docs/ui.md", "On Windows and Linux a toast's click opens Jason Desktop through a `jason:` link")]
    [InlineData("docs/release-and-update.md", "A toast comes only from a runtime in the person's own session")]
    [InlineData("docs/release-and-update.md", "a runtime that 0.1.0's logon task started in session 0 shows none")]
    [InlineData("docs/release-and-update.md", "| on Windows, the notification registration | after the runtime, so its next toast cannot write it back")]
    [InlineData("CLAUDE.md", "Notifications: a parked approval, a raised question, failed protective work, an account whose events were not read, an open provider block, an item held at a daily limit of launches, an email that bounced and a person's reply a role judged their own are notified as a pointer — counts and where to look — by a scan step after the dispatch, delivered off the scan and recorded in a reserved `notification_sent` line.")]
    [InlineData("CLAUDE.md", "One channel, the toast or a named plugin, is turned on or off by `notification.enable` and `notification.disable`, written through the runtime's one writer of the settings file and journaled as `notification_channel_updated`; a plugin is named as one, with the binding that says where it delivers, by `notification.name` through the same writer, journaled as `notification_channel_named` by the property names its schema declares, the rest counted, and never its values; and one channel is sent a test by `notification.test`, tried once inside the request, journaled as its own `notification_tested` line and counted toward nothing; notifications as a whole stay a line of that file. `docs/notifications.md` is the contract.")]
    [InlineData("docs/notifications.md", "A test reaches nobody's count: it is journaled as `notification_tested` (§5), never as a notification.")]
    [InlineData("docs/notifications.md", "No reader of `notification_sent` sees it, so a test moves no watermark, counts toward no floor between notifications and changes nothing `jason runtime status` says of a channel's last notification.")]
    [InlineData("docs/notifications.md", "A change of the binding in force is journaled as `notification_channel_named`, with the setting's path and, before and after, the names of the binding's properties that the plugin's schema declares and a count of the others, never their values")]
    [InlineData("CLAUDE.md", "The delivery contract, `notification.send`, is a family of its own under `docs/contracts/notifications/`, embedded the same way and never in the operation catalog.")]
    [InlineData("docs/contracts/notifications/notification.send.md", "sends **one pointer**: how many approvals and questions are waiting, how many replies came in, whether protective actions failed, accounts have events Jason did not read or provider blocks are open, how many items wait on a daily limit of launches, how many emails bounced, and where to look.")]
    [InlineData("docs/contracts/notifications/notification.send.md", "What the plugin receives is `title`, `message` and the two counts, `approvals` and `decisions`. The message may also count the replies a role judged a person's own, say that protective actions failed, and name up to three campaigns by public id — an opaque `cmp_…` that names nothing by itself — and count the accounts whose events Jason did not read, the open provider blocks, with the work items they hold, how many items wait on a daily limit of launches, and how many emails bounced. Nothing else about the work travels: no campaign's name, no contact, no subject, no question's words, no reply's words, no error.")]
    [InlineData("docs/contracts/notifications/notification.send.json", "\"intent\": \"Put a pointer in front of a person: how many approvals and questions are waiting in Jason, how many replies came in, whether protective actions failed, accounts have events Jason did not read, provider blocks are open, work waits on a daily limit of launches or emails bounced, and where to look. Nothing else about the work travels.\"")]
    [InlineData("plugins/ntfy/README.md", "**Nothing else about the work travels**: the runtime makes the pointer from counts and, when protective actions failed, at most three campaign ids, and the delivery contract, [`notification.send`](../../docs/contracts/notifications/notification.send.md), says exactly what a pointer may carry.")]
    [InlineData("plugins/README.md", "the delivery contract `notification.send`: Jason's pointer — the counts the runtime composes, and where to look — published to an ntfy topic.")]
    [InlineData("plugins/ntfy/plugin.yaml", "description: Delivers Jason's notifications to an ntfy topic - the pointer the runtime composes, and nothing else.")]
    [InlineData("plugins/README.md", "the delivery contract `notification.send`: Jason's pointer — the counts the runtime composes, and where to look — posted to a Slack channel.")]
    [InlineData("plugins/README.md", "the delivery contract `notification.send`: Jason's pointer — the counts the runtime composes, and where to look — sent to a Telegram chat by a bot you make.")]
    [InlineData("plugins/README.md", "the delivery contract `notification.send`: Jason's pointer — the counts the runtime composes, and where to look — posted to a Discord channel by a webhook you make.")]
    [InlineData("plugins/README.md", "the delivery contract `notification.send`: Jason's pointer — the counts the runtime composes, and where to look — posted to a Microsoft Teams channel or chat by a Workflows flow you make.")]
    [InlineData("plugins/README.md", "the delivery contract `notification.send`: Jason's pointer — the counts the runtime composes, and where to look — sent to a Pushover user or group by an application you register.")]
    [InlineData("plugins/README.md", "the delivery contract `notification.send`: Jason's pointer — the counts the runtime composes, and where to look — sent as an email through Resend.")]
    [InlineData("plugins/README.md", "the delivery contract `notification.send`: Jason's pointer — the counts the runtime composes, and where to look — posted to an unencrypted Matrix room.")]
    [InlineData("docs/events.md", "A bounce's line is counted by each notification until one reaches anybody, once by that key however many campaigns the bounce reached ([notifications](notifications.md)).")]
    [InlineData("docs/inbound-sync.md", "A person hears of a reply once a role, inside a run, judges it a person's own, when that run ends ([notifications](notifications.md) §1); a reply no responder was made for and no role judged is not said.")]
    [InlineData("docs/campaign-manager.md", "A person is told one came only once a role, inside a run, has judged it a person's own, by a pointer at the end of that run ([notifications](notifications.md) §1).")]
    [InlineData("docs/notifications.md", "A notification plugin reaches wherever its service does — a phone following an ntfy topic, a Slack channel, a Telegram chat, a Discord channel, a Pushover device, a Microsoft Teams channel, an inbox that Resend sends to, a Matrix room — whatever session the runtime runs in.")]
    [InlineData("docs/notifications.md", "Three are published with every release from 0.32.0 on, each placed by `jason plugin install <id>`: [ntfy](../plugins/ntfy/README.md), the reference plugin, [Slack](../plugins/slack/README.md) and [Telegram](../plugins/telegram/README.md).")]
    [InlineData("docs/notifications.md", "A fourth, a fifth, a sixth and a seventh are published with every release from 0.52.5 on, placed the same way: [Discord](../plugins/discord/README.md), [Pushover](../plugins/pushover/README.md), [Microsoft Teams](../plugins/teams/README.md) and [Resend email](../plugins/resend-email/README.md).")]
    [InlineData("docs/notifications.md", "An eighth is published with every release from 0.54.0 on, placed the same way: [Matrix](../plugins/matrix/README.md), for unencrypted rooms.")]
    [InlineData("docs/plugins.md", "A notification plugin carries Jason's pointer — how many approvals and questions are waiting, how many replies came in, whether protective actions failed, accounts have events Jason did not read, provider blocks are open, items wait on a daily limit of launches or emails bounced, and where to look — to a service a person reads.")]
    [InlineData("docs/contracts/README.md", "put a pointer in front of a person: how many approvals and questions wait, how many replies came in, whether protective actions failed, accounts have events Jason did not read, provider blocks are open, items wait on a daily limit of launches or emails bounced, and where to look.")]
    public void The_pages_around_it_say_what_is_true_now(string page, string sentence) =>
        Assert.Contains(sentence, Flat(Source(page)), StringComparison.Ordinal);

    /// <summary>
    /// The architecture's register of accepted decisions records what a notification is. The journal kind the row
    /// names is the one the sender writes, and it is reserved: only the runtime writes it.
    /// </summary>
    [Fact]
    [Critical(Family.D3, "a page says what the tree has outgrown")]
    public void The_decision_register_records_what_a_notification_is()
    {
        var architecture = Source("docs/architecture.md");
        var start = architecture.IndexOf("\n## 18. Accepted decision register", StringComparison.Ordinal);
        var end = architecture.IndexOf("\n## 19. ", StringComparison.Ordinal);
        Assert.True(start >= 0 && end > start, "docs/architecture.md no longer has §18 followed by §19.");

        Assert.Contains(
            $"| DEC-NOTIFY-001 | A notification is a pointer (counts and where to look), never a decision surface; made by a deterministic scan step with no work item and no AI in the path; recorded as the reserved journal line `{JournalKinds.NotificationSent}` with no campaign; a channel that cannot reach anybody is recorded and skipped, never a failure of the parked item. |",
            architecture[start..end],
            StringComparison.Ordinal);
        Assert.Contains(JournalKinds.NotificationSent, JournalKinds.Reserved);
    }

    /// <summary>What a page claims has to be as narrow as what the code does.</summary>
    [Theory]
    [Critical(Family.D3, "a page says what the tree has outgrown")]
    [InlineData("docs/notifications.md", "the next sign-in sends what is still waiting and was not said yet — once, after the start grace")]
    [InlineData("docs/notifications.md", "A pointer already sent is not sent again at the next sign-in: there are no reminders.")]
    [InlineData("docs/notifications.md", "The floor allows at most 48 a day at the defaults that reach somebody")]
    [InlineData("docs/notifications.md", "A Linux runtime with `notify-send` and a session bus but no notification daemon and no `gdbus` cannot ask whether a daemon is there, so its toast is recorded `failed`, `toast_failed`; `jason notification disable toast --actor human:<Name>` turns it off.")]
    [InlineData("docs/notifications.md", "a Linux runtime with no session bus, or with no notification daemon running and none the bus can start on demand, record the toast as `not_attempted`, `no_desktop`.")]
    [InlineData("plugins/ntfy/plugin.yaml", "canonical operation: the `operations` list names versions of the delivery contract.")]
    [InlineData("docs/notifications.md", "At every toast the toast host ensures the key")]
    [InlineData("docs/notifications.md", "with `DisplayName` `Jason` — written the first time, only read after that — from an ordinary prompt.")]
    [InlineData("docs/notifications.md", "opens Jason on Windows and Linux: on the one approval or question when exactly one waits, on the list of what waits otherwise.")]
    [InlineData("docs/notifications.md", "With no desktop registered, or its program gone, the click opens nothing; a hand-on that fails is said on stderr by its code")]
    [InlineData("docs/notifications.md", "and nothing else opens, never a browser. On macOS a click opens nothing of Jason's; `jason ui open` opens Jason Desktop on the same list or item.")]
    [InlineData("docs/notifications.md", "**On Linux** the toast is shown by notify-send, which stays on the session bus with its notification until it is clicked or dismissed, since GNOME and KDE hand a click only to a sender still there")]
    [InlineData("docs/notifications.md", "With no Jason Desktop that takes its links, or with its links going elsewhere, nothing opens, never a browser, and a notification says why, in the words `jason ui open` would print.")]
    [InlineData("docs/notifications.md", "The handler runs in the runtime's environment with the session's laid over it, as the user manager holds it at the click (`systemctl --user show-environment`), and without what systemd sets for the processes of the runtime's own unit, as a launcher starts an application; so a runtime the logon unit started before the desktop said its display still hands the handler one.")]
    [InlineData("docs/notifications.md", "(`systemd-run --user --scope`, described in fixed words, so the item's id reaches no journal)")]
    [InlineData("docs/notifications.md", "A stop, or the handler's own bound, ends the handler alone, never a Jason Desktop it started.")]
    [InlineData("docs/notifications.md", "A toast the notification server would not show is ended at once and recorded `failed`, `toast_failed`, with what notify-send said last.")]
    [InlineData("docs/notifications.md", "said on stderr by its code (`opener_not_started`, `opener_failed`, `opener_timed_out`), and nothing else opens")]
    [InlineData("docs/notifications.md", "after your browser's own confirmation, and it can do nothing a click cannot")]
    [InlineData("docs/notifications.md", "or Jason's own prompt for such an item replaces what was on your clipboard")]
    [InlineData("docs/notifications.md", "A toast for one item also has a **Copy prompt** button. It shows no page of Jason's: it puts on the clipboard the text `jason approval get <approval-id> --prompt` or `jason decision get <decision-id> --prompt` prints, for you to paste into your agent host.")]
    [InlineData("docs/notifications.md", "At the same moment the host ensures `HKCU\\" + LinkRegistration.Key + "`")]
    [InlineData("docs/notifications.md", "the value `" + LinkRegistration.MarkerValue + "` `" + LinkRegistration.Marker + "` that says the key is Jason's")]
    [InlineData("docs/notifications.md", "a development runtime that shows one re-points it to its own executable until the installed one shows the next")]
    [InlineData("docs/notifications.md", "The check reads the class key, the merged view Windows resolves a class through, and the program this account chose for `jason:` links (`HKCU\\" + LinkRegistration.UserChoiceKey + "`, `" + LinkRegistration.ProgIdValue + "`), which Windows sends a link to whatever the class key says: a choice other than Jason's own class is another program's too, even where the key is Jason's.")]
    [InlineData("docs/notifications.md", "A machine-wide `jason` another program installs after Jason's per-user key is shadowed by it, which is Windows' own rule for a class both hold.")]
    [InlineData("docs/notifications.md", "on Windows 11 24H2 and later a click should open no window, and on earlier Windows a console window should show while the link is handled")]
    [InlineData("docs/notifications.md", "and the `jason:` link where its command names that installation's executable; one whose command is other than that installation's is named and kept, since it may be another installation's or a spelling of that one, and another program's is never touched.")]
    [InlineData("plugins/ntfy/README.md", "`http_scheme_not_allowed`")]
    [InlineData("plugins/ntfy/README.md", "a server other than on the loopback interface is reached over `https`")]
    [InlineData("plugins/README.md", "**A provider plugin here is reached because a route sends work to it.**")]
    [InlineData("plugins/README.md", "A notification plugin is reached because the `Notifications` settings name it")]
    public void The_pages_claim_no_more_than_the_code_does(string page, string sentence) =>
        Assert.Contains(sentence, Flat(Source(page)), StringComparison.Ordinal);

    /// <summary>
    /// The log file is compact JSON: a failed channel's line carries the message template under <c>"@mt"</c> and the
    /// values as properties, so that is what the page shows — the template the sender logs with, not a rendering of it.
    /// </summary>
    [Fact]
    [Critical(Family.D3, "a page says what the tree has outgrown")]
    public void The_page_shows_a_failed_channel_s_log_line_as_the_file_holds_it()
    {
        var page = Page();
        Assert.Contains($"\"@mt\":\"{NotificationSender.ChannelFailedTemplate}\"", page, StringComparison.Ordinal);
        Assert.DoesNotContain("Notification channel <name> failed", page, StringComparison.Ordinal);

        // And the rest of the line as the file holds it: the event's id and name, and the logger it came from.
        var @event = NotificationSender.ChannelFailedEvent;
        Assert.Contains($"\"EventId\":{{\"Id\":{@event.Id},\"Name\":\"{@event.Name}\"}}", page, StringComparison.Ordinal);
        Assert.Contains($"\"SourceContext\":\"{typeof(NotificationSender).FullName}\"", page, StringComparison.Ordinal);
    }

    /// <summary>
    /// A Linux toast's worst case, as the page states it: a probe that cannot answer decides nothing, so one toast can
    /// take three launches, each at the channel's own bound, and none of them is on the scan.
    /// </summary>
    [Fact]
    [Critical(Family.D3, "a page says what the tree has outgrown")]
    public void The_page_states_a_linux_toast_s_worst_case_at_the_channel_s_bound()
    {
        Assert.Equal(TimeSpan.FromSeconds(5), ToastChannel.Bound);
        var page = Page();
        Assert.Contains("A probe that cannot answer — it fails, or outlives its bound — decides nothing, and the notification is sent; so one Linux toast can take three launches, and the first of a runtime's run four, notify-send's help among them, each answered within five seconds, twenty in all, none of them on the scan.", page, StringComparison.Ordinal);
    }

    /// <summary>How many Linux toasts wait for their click at once, as the page states it, from the channel's own number.</summary>
    [Fact]
    public void The_page_states_how_many_linux_toasts_wait_for_their_click()
    {
        Assert.Equal(10, ToastChannel.MaxWaiting);
        Assert.Contains("At most ten toasts wait for their click at once; another that waits ends the oldest one's wait first.", Page(), StringComparison.Ordinal);
    }

    /// <summary>Every plugin in the marketplace's index is a row of one table: a blank line ends a Markdown table.</summary>
    [Fact]
    [Critical(Family.D3, "a page says what the tree has outgrown")]
    public void The_marketplace_index_is_one_table()
    {
        var lines = Source("plugins/README.md").Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
        var ntfy = Array.FindIndex(lines, line => line.StartsWith("| [`ntfy/`]", StringComparison.Ordinal));
        Assert.True(ntfy > 0, "the index has no ntfy row");
        Assert.StartsWith("|", lines[ntfy - 1], StringComparison.Ordinal);
    }

    [Theory]
    [Critical(Family.D3, "a page says what the tree has outgrown")]
    [InlineData("docs/plugins.md", "invoking `kind: notification` plugins")]
    [InlineData("docs/plugins.md", "`kind: notification` is reserved")]
    [InlineData("docs/plugins.md", "its operation contract is not written yet")]
    [InlineData("docs/work-execution.md", "nothing notifies anybody")]
    [InlineData("plugins/README.md", "A reference notification plugin will land beside it.")]
    [InlineData("plugins/README.md", "and, later, deliver notifications")]
    [InlineData("plugins/ntfy/plugin.yaml", "under `operations` below")]
    [InlineData("docs/notifications.md", "Before its first toast the runtime writes")]
    [InlineData("docs/notifications.md", "Seven things, and only these:")]
    [InlineData("docs/notifications.md", "made from seven counts")]
    [InlineData("docs/notifications.md", "not a reply the provider detected")]
    [InlineData("docs/inbound-sync.md", "A reply is not notified")]
    [InlineData("docs/campaign-manager.md", "nothing tells a person one came")]
    public void The_pages_no_longer_say_what_stopped_being_true(string page, string retired) =>
        Assert.DoesNotContain(retired, Flat(Source(page)), StringComparison.Ordinal);

    /// <summary>
    /// What the walk on a standard account proved, and only that: the record names the platform and the build, says
    /// each outcome in the words the code writes, and ends with what was not checked. The section's claims about the
    /// toast host say no more than the walk saw.
    /// </summary>
    [Fact]
    [Critical(Family.D3, "a page says what the tree has outgrown")]
    public void The_page_records_what_the_walk_proved_and_what_it_did_not()
    {
        var page = Page();
        var from = page.IndexOf("Checked by hand so far:", StringComparison.Ordinal);
        var to = page.IndexOf("**Not checked:**", from + 1, StringComparison.Ordinal);
        Assert.True(from >= 0 && to > from, "The page has no hand-check block.");
        var record = page[from..to].Replace("> ", string.Empty, StringComparison.Ordinal);

        Assert.Contains("Windows, on 2026-10-01, on a standard account", record, StringComparison.Ordinal);
        Assert.Contains("Windows 11 24H2 (build 26100)", record, StringComparison.Ordinal);

        // The build walked was a development build of the change, not a release: the record says so.
        Assert.Contains("with a development build of 0.2.0 (`0.2.0-dev`), the change as it stood when walked, installed", record, StringComparison.Ordinal);
        Assert.DoesNotContain("this version", record, StringComparison.Ordinal);
        Assert.Contains("over 0.1.0, which came from 0.1.0's own release assets", record, StringComparison.Ordinal);
        Assert.Contains("installing 0.1.0 over the network was not measured while the repository is private", record, StringComparison.Ordinal);
        Assert.Contains("one toast and one ntfy message per burst", record, StringComparison.Ordinal);
        Assert.Contains($"\"{NotificationComposer.Compose(5, 0).Summary}\"", record, StringComparison.Ordinal);
        Assert.Contains("no window came from Jason's process tree", record, StringComparison.Ordinal);
        Assert.Contains("A raised question was notified", record, StringComparison.Ordinal);
        Assert.Contains("A sign-out inside the quiet window sent nothing", record, StringComparison.Ordinal);
        Assert.Contains($"`{ChannelResults.Failed}`, `http_host_not_allowed`, `permanent`", record, StringComparison.Ordinal);
        Assert.Contains($"recorded `{ChannelResults.Silenced}` (`{SilencedReasons.DisabledForApplication}`)", record, StringComparison.Ordinal);
        Assert.Contains("the check stayed ok, with the Settings sentence, because ntfy still reached the person", record, StringComparison.Ordinal);
        Assert.Contains($"left none of the {(ToastRegistration.Keys.Count == 3 ? "three" : "?")} keys", record, StringComparison.Ordinal);
        Assert.Contains("under WSL (Ubuntu 26.04, kernel 6.6)", record, StringComparison.Ordinal);
        Assert.Contains($"`{ChannelResults.NotAttempted}`, `{NotAttemptedReasons.NoDesktop}`, \"no notification daemon\"", record, StringComparison.Ordinal);
        Assert.Contains(
            "**Not checked:** macOS, which is composed and asserted only; Windows before 24H2; a runtime in session 0, and the "
                + "remedy for one that 0.1.0's logon task started; a toast actually shown on Linux, where the walk's machine had no "
                + "notification daemon; and Do not disturb.",
            page.Replace("> ", string.Empty, StringComparison.Ordinal),
            StringComparison.Ordinal);

        // The toast host's own section claims no more than the walk saw: no lifetime it did not measure.
        Assert.DoesNotContain("lives about 140 ms", page, StringComparison.Ordinal);
    }

    private static string Flat(string text) => Whitespace().Replace(text, " ");

    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();

    private static string Source(string relative)
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "global.json")))
        {
            directory = directory.Parent;
        }

        Assert.NotNull(directory);
        return File.ReadAllText(Path.Combine(directory.FullName, relative.Replace('/', Path.DirectorySeparatorChar)));
    }
}
