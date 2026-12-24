namespace Jason.Contracts.Api;

/// <summary>
/// Runtime API operation names, shared by the runtime, the CLI and the skills. One vocabulary at three
/// levels: <c>campaign.list</c> ↔ <c>POST /v1/campaign.list</c> ↔ <c>jason campaign list</c>.
/// </summary>
/// <remarks>
/// <para>
/// These are not the <em>canonical operations</em> of <c>docs/contracts/</c>. That phrase is taken there and
/// means something else: one unit of SDR work a plugin implements, published as a JSON document and enforced
/// against it. Spending the phrase on both is how a reader concludes that an operation named here has a
/// contract document, and goes looking for one that was never meant to exist.
/// </para>
/// <para>
/// And not every name here is a command of its own spelling. <c>system.info</c> is reached through
/// <c>jason runtime status</c>; there is no <c>system</c> noun in the CLI, so nothing types <c>jason system info</c>.
/// </para>
/// </remarks>
public static class Operations
{
    public const string SystemInfo = "system.info";
    public const string SystemShutdown = "system.shutdown";
    public const string SystemDrain = "system.drain";
    public const string SystemResume = "system.resume";

    public const string CampaignCreate = "campaign.create";
    public const string CampaignGet = "campaign.get";
    public const string CampaignList = "campaign.list";
    public const string CampaignUpdate = "campaign.update";
    public const string CampaignStart = "campaign.start";
    public const string CampaignPause = "campaign.pause";
    public const string CampaignArchive = "campaign.archive";
    public const string CampaignReview = "campaign.review";
    public const string CampaignUpdateContext = "campaign.update_context";
    public const string CampaignSetSendMode = "campaign.set_send_mode";
    public const string CampaignAddContacts = "campaign.add_contacts";
    public const string CampaignRemoveContacts = "campaign.remove_contacts";
    public const string CampaignFinishContacts = "campaign.finish_contacts";
    public const string CampaignContinueContacts = "campaign.continue_contacts";
    public const string CampaignReopenContacts = "campaign.reopen_contacts";
    public const string CampaignListContacts = "campaign.list_contacts";
    public const string CampaignSummary = "campaign.summary";
    public const string CampaignActivity = "campaign.activity";
    public const string CampaignActivityByPeriod = "campaign.activity_by_period";
    public const string CampaignAudience = "campaign.audience";

    public const string ProjectCreate = "project.create";
    public const string ProjectGet = "project.get";
    public const string ProjectList = "project.list";
    public const string ProjectUpdate = "project.update";
    public const string ProjectLink = "project.link";

    public const string PreferenceSet = "preference.set";
    public const string PreferenceUnset = "preference.unset";
    public const string PreferenceList = "preference.list";

    public const string ContactCreate = "contact.create";
    public const string ContactGet = "contact.get";
    public const string ContactList = "contact.list";
    public const string ContactUpdate = "contact.update";
    public const string ContactArchive = "contact.archive";
    public const string ContactThreads = "contact.threads";
    public const string ContactThread = "contact.thread";

    public const string WorkItemCreate = "workitem.create";
    public const string WorkItemGet = "workitem.get";
    public const string WorkItemList = "workitem.list";
    public const string WorkItemCount = "workitem.count";
    public const string WorkItemUpdate = "workitem.update";
    public const string WorkItemCancel = "workitem.cancel";
    public const string WorkItemHeartbeat = "workitem.heartbeat";
    public const string WorkItemSetResult = "workitem.set_result";
    public const string WorkItemComplete = "workitem.complete";
    public const string WorkItemWait = "workitem.wait";
    public const string WorkItemResume = "workitem.resume";
    public const string WorkItemReview = "workitem.review";

    public const string ApprovalList = "approval.list";
    public const string ApprovalGet = "approval.get";
    public const string ApprovalApprove = "approval.approve";
    public const string ApprovalReject = "approval.reject";
    public const string ApprovalSetStanding = "approval.set_standing";
    public const string ApprovalUnsetStanding = "approval.unset_standing";
    public const string ApprovalListStanding = "approval.list_standing";

    public const string BlockList = "block.list";
    public const string BlockGet = "block.get";
    public const string BlockClear = "block.clear";

    public const string LaunchesList = "launches.list";
    public const string LaunchesLift = "launches.lift";

    public const string DecisionRaise = "decision.raise";
    public const string DecisionAnswer = "decision.answer";
    public const string DecisionGet = "decision.get";
    public const string DecisionList = "decision.list";

    public const string ReportSubmit = "report.submit";
    public const string ReportGet = "report.get";
    public const string ReportList = "report.list";

    public const string ReplyRecord = "reply.record";
    public const string ReplyCount = "reply.count";

    public const string RoleList = "role.list";
    public const string RoleAdd = "role.add";
    public const string RoleSetProfile = "role.set_profile";

    public const string RoleNoteGet = "rolenote.get";
    public const string RoleNoteSet = "rolenote.set";
    public const string RoleNoteList = "rolenote.list";

    public const string ProfileCreate = "profile.create";
    public const string ProfileUpdate = "profile.update";
    public const string ProfileGet = "profile.get";
    public const string ProfileList = "profile.list";
    public const string ProfileDisable = "profile.disable";
    public const string ProfileEnable = "profile.enable";
    public const string ProfileSetDefault = "profile.set_default";
    public const string ProfileUnsetDefault = "profile.unset_default";

    public const string NotificationEnable = "notification.enable";
    public const string NotificationDisable = "notification.disable";
    public const string NotificationName = "notification.name";
    public const string NotificationTest = "notification.test";

    public const string JournalAppend = "journal.append";
    public const string JournalList = "journal.list";
    public const string JournalKinds = "journal.kinds";

    public const string PluginList = "plugin.list";
    public const string PluginReload = "plugin.reload";
    public const string PluginGrant = "plugin.grant";
    public const string PluginRevoke = "plugin.revoke";
    public const string PluginSetConfig = "plugin.set_config";
    public const string PluginUnsetConfig = "plugin.unset_config";
    public const string PluginValidate = "plugin.validate";

    public const string UiOpen = "ui.open";
    public const string UiTokens = "ui.tokens";
    public const string UiRevoke = "ui.revoke";

    public const string AudiencePreview = "audience.preview";
    public const string AudienceFilterValues = "audience.filter_values";
    public const string AudienceAvailability = "audience.availability";

    public const string SenderList = "sender.list";

    public const string OperationDescribe = "operation.describe";

    public const string RouteResolve = "route.resolve";
    public const string RouteList = "route.list";
    public const string RouteSet = "route.set";
    public const string RouteUnset = "route.unset";

    public const string SuppressionAdd = "suppression.add";
    public const string SuppressionRemove = "suppression.remove";
    public const string SuppressionList = "suppression.list";

    public const string EventsSources = "events.sources";
    public const string EventsBackfill = "events.backfill";
    public const string EventsSignal = "events.signal";

    public const string SubscriptionList = "subscription.list";
    public const string SubscriptionRuns = "subscription.runs";
    public const string SubscriptionRewind = "subscription.rewind";

    public const string FeedbackPreview = "feedback.preview";
    public const string FeedbackSend = "feedback.send";

    public static string Route(string operation) => $"/{ApiVersion.Current}/{operation}";
}
