// The seam the page declares in ui/src/platform/desktop.d.ts, held against what the desktop implements. Everything
// here is checked by the compiler: `npm run check` type-checks this file, so a member, a field or a channel that drifts
// from the declaration on either side is a red build. The one test below only says so when the file runs.

import test from 'node:test';
import assert from 'node:assert/strict';
import type {
    DesktopAccountChange,
    DesktopAccountRef,
    DesktopBoundTeam,
    DesktopChatEvent,
    DesktopChatOptions,
    DesktopConversation,
    DesktopConversationRecord,
    DesktopDefaultFor,
    DesktopKeptEntry,
    DesktopLink,
    DesktopLoginTeam,
    DesktopLoginTeams,
    DesktopOpenInAnswer,
    DesktopOpenInContinue,
    DesktopOpenInIcon,
    DesktopOpenInJason,
    DesktopOpenInPlace,
    DesktopRefusal,
    DesktopReplyCopied,
    DesktopReplyDone,
    DesktopReplyOpened,
    DesktopReplyRefusal,
    DesktopReplySignIn,
    DesktopReplyOrg,
    DesktopReplyTeam,
    DesktopSetup,
    DesktopUpdateItem,
    JasonDesktop,
} from '../../ui/src/platform/desktop.d.ts';
import type { ChatEvent, ChatSendOptions, ConversationOpened, ConversationSummary } from '../src/chat.ts';
import type { KeptEntry } from '../src/chat-conversations.ts';
import type { ChatRefusal } from '../src/chat-ipc.ts';
import type { UpdateItemAnswer } from '../src/update-item.ts';
import type { LinkTarget } from '../src/deep-link.ts';
import type { applyMode, Mode, ModeAnswer } from '../src/mode.ts';
import type { ContinueOffer, OpenInAnswer, OpenInRefusal, Place, PlaceId } from '../src/open-in.ts';
import type { PlaceIcon } from '../src/open-in-icons.ts';
import type { JasonOnPath } from '../src/path-command.ts';
import type { DesktopPreload } from '../src/preload.ts';
import type { LoginTeam, LoginTeams, ReplyCopied, ReplyDone, ReplyOpened, ReplyRefusal, SetupState } from '../src/setup.ts';
import type { eventChannels, InvokeMember } from '../src/ipc.ts';
import type { AccountRef, DefaultFor, ReplyOrg, ReplyTeam } from '../src/accounts.ts';
import type { BoundTeam, Change, SignIn } from '../src/account-notes.ts';

/** True when the two types are the same type, field by field and all the way down. */
type Equal<A, B> = (<T>() => T extends A ? 1 : 2) extends (<T>() => T extends B ? 1 : 2) ? true : false;
type Holds<Check extends true> = Check;

// setup.status() answers exactly what the page reads.
type StatusIsTheSeam = Holds<Equal<SetupState, DesktopSetup>>;

// The preload puts exactly the declared members on the window, and each one fits the member it stands for.
type PreloadIsTheSeam = [
    Holds<Equal<keyof DesktopPreload, keyof JasonDesktop>>,
    Holds<Equal<keyof DesktopPreload['chat'], keyof JasonDesktop['chat']>>,
    Holds<Equal<keyof DesktopPreload['setup'], keyof JasonDesktop['setup']>>,
    Holds<Equal<keyof DesktopPreload['links'], keyof JasonDesktop['links']>>,
    Holds<Equal<keyof DesktopPreload['theme'], keyof JasonDesktop['theme']>>,
    Holds<Equal<keyof DesktopPreload['updates'], keyof JasonDesktop['updates']>>,
    Holds<Equal<keyof DesktopPreload['dailyTrends'], keyof JasonDesktop['dailyTrends']>>,
    Holds<Equal<keyof DesktopPreload['mode'], keyof JasonDesktop['mode']>>,
    Holds<Equal<keyof DesktopPreload['openIn'], keyof JasonDesktop['openIn']>>,
    Holds<Equal<keyof DesktopPreload['pairing'], keyof JasonDesktop['pairing']>>,
    Holds<DesktopPreload extends JasonDesktop ? true : false>,
    // The words of beginning the preload names are exactly the words `chat.create` is declared to take.
    Holds<Equal<DesktopPreload['chat']['begins'][number], NonNullable<Parameters<JasonDesktop['chat']['create']>[1]>>>,
    Holds<Equal<JasonDesktop['chat']['begins'][number], NonNullable<Parameters<JasonDesktop['chat']['create']>[1]>>>,
];

/** The members of one part of the seam that the page calls and the desktop answers: each returns a promise. */
type Calls<Part, Prefix extends string> = {
    [Name in keyof Part & string]: Part[Name] extends (...args: never[]) => Promise<unknown> ? `${Prefix}.${Name}` : never;
}[keyof Part & string];

/** The members that subscribe to what the desktop sends: each returns the function that stops it. */
type Subscriptions<Part, Prefix extends string> = {
    [Name in keyof Part & string]: Part[Name] extends (handler: never) => () => void ? `${Prefix}${Name}` : never;
}[keyof Part & string];

type DeclaredCalls =
    | Calls<JasonDesktop['chat'], 'chat'>
    | Calls<JasonDesktop['setup'], 'setup'>
    | Calls<JasonDesktop['links'], 'links'>
    | Calls<JasonDesktop['theme'], 'theme'>
    | Calls<JasonDesktop['updates'], 'updates'>
    | Calls<JasonDesktop['dailyTrends'], 'dailyTrends'>
    | Calls<JasonDesktop['mode'], 'mode'>
    | Calls<JasonDesktop['openIn'], 'openIn'>
    | Calls<JasonDesktop['pairing'], 'pairing'>;
type DeclaredSubscriptions =
    | Subscriptions<JasonDesktop, ''>
    | Subscriptions<JasonDesktop['chat'], 'chat.'>
    | Subscriptions<JasonDesktop['setup'], 'setup.'>
    | Subscriptions<JasonDesktop['links'], 'links.'>
    | Subscriptions<JasonDesktop['mode'], 'mode.'>
    | Subscriptions<JasonDesktop['updates'], 'updates.'>;

// ipc.ts registers a channel for every call the page declares, and for nothing else.
type InvokeChannelsAreTheSeam = Holds<Equal<InvokeMember, DeclaredCalls>>;

// Each subscription the page declares listens on one event channel ipc.ts names, and every event channel has one.
const eventChannelOf = {
    onCommand: 'command',
    'chat.onEvent': 'chat.event',
    'setup.onChanged': 'setup.changed',
    'links.onOpen': 'links.open',
    'mode.onPreparing': 'mode.preparing',
    'updates.onChanged': 'updates.changed',
} as const satisfies Record<DeclaredSubscriptions, keyof typeof eventChannels>;
type EventChannelsAreTheSeam = [
    Holds<Equal<keyof typeof eventChannelOf, DeclaredSubscriptions>>,
    Holds<Equal<(typeof eventChannelOf)[keyof typeof eventChannelOf], keyof typeof eventChannels>>,
];

// A conversation, its kept entries and the events of the conversations reach the page exactly as the desktop makes them.
type Conversational = 'attached' | 'fresh' | 'pick' | 'renamed' | 'mode' | 'line' | 'gap' | 'notice';
type ConversationsAreTheSeam = [
    Holds<Equal<ConversationSummary, DesktopConversation>>,
    Holds<Equal<ConversationOpened, DesktopConversationRecord>>,
    Holds<Equal<KeptEntry, DesktopKeptEntry>>,
    Holds<Equal<Extract<ChatEvent, { kind: Conversational }>, Extract<DesktopChatEvent, { kind: Conversational }>>>,
];

// A turn names the conversation and the host, the model, the effort and the mode it was approved for, and whether its
// words were typed in the message box, the only ones an /export is taken from; never a campaign, which the
// conversation's record decides. The mark of a send a browser tab made was the tab's bridge's own, never the page's;
// unreachable since 0.49.3, which removed the tab and its bridge.
type SendIsTheSeam = [
    Holds<Equal<Omit<ChatSendOptions, 'fromTab'>, DesktopChatOptions>>,
    Holds<Equal<keyof DesktopChatOptions, 'host' | 'model' | 'effort' | 'mode' | 'typed'>>,
    Holds<Equal<ChatSendOptions['fromTab'], boolean | undefined>>,
];

// A turn's end reaches the page as the desktop says it, with the mark of a plan.
type DoneIsTheSeam = Holds<Equal<Extract<ChatEvent, { kind: 'done' }>, Extract<DesktopChatEvent, { kind: 'done' }>>>;

// A refusal reaches the page as the value the desktop answers it with.
type RefusalIsTheSeam = Holds<Equal<ChatRefusal, DesktopRefusal>>;

// A Reply act's answer reaches the page as the desktop answers it: that a link was opened, never the link; and a done
// with at most one sentence of the desktop's own, which a Sign out that Reply did not confirm carries.
type ReplyLinkIsTheSeam = [
    Holds<Equal<ReplyOpened, DesktopReplyOpened>>,
    Holds<Equal<ReplyRefusal, DesktopReplyRefusal>>,
    Holds<Equal<ReplyDone, DesktopReplyDone>>,
    Holds<Equal<keyof DesktopReplyDone, 'done' | 'warning'>>,
    Holds<Equal<DesktopReplyDone['warning'], string | undefined>>,
    Holds<Equal<ReplyCopied, DesktopReplyCopied>>,
    Holds<Equal<keyof DesktopReplyCopied, 'copied' | 'channel' | 'kind' | 'linkKind' | 'expiresAt' | 'pendingId'>>,
    Holds<Equal<keyof DesktopReplyOpened, 'opened' | 'channel' | 'kind' | 'linkKind' | 'expiresAt' | 'pendingId'>>,
];

// The update item reaches the page as the desktop's version and the menu's label and whether it is enabled, never the act
// it names, which a press reads again; a press sends the label the page drew, and nothing else.
type UpdateIsTheSeam = [
    Holds<Equal<UpdateItemAnswer, DesktopUpdateItem>>,
    Holds<Equal<Awaited<ReturnType<JasonDesktop['updates']['item']>>, DesktopUpdateItem>>,
    Holds<Equal<Parameters<JasonDesktop['updates']['press']>, [label: string, options?: { ask?: boolean }]>>,
];

// A link reaches the page as the page the desktop parsed it to, never as the address.
type LinkIsTheSeam = Holds<Equal<LinkTarget, DesktopLink>>;

// The mode reaches the page as the desktop keeps it, one of two words, with the sentence of a demo that could not be
// opened and whether the demo's sample is still being made, and setting it answers as the desktop does: null once written and the desktop starting again, or the desktop's refusal when the record could not be written.
type ModeIsTheSeam = [
    Holds<Equal<ModeAnswer, Awaited<ReturnType<JasonDesktop['mode']['get']>>>>,
    Holds<Equal<Mode, Parameters<JasonDesktop['mode']['set']>[0]>>,
    Holds<Equal<ReturnType<typeof applyMode>, Awaited<ReturnType<JasonDesktop['mode']['set']>>>>,
];

// Open in: the places, the default and the folder's name reach the page as the desktop makes them, a place is named by
// the one list of words both sides hold, and the page sends a name and a campaign's id, nothing else. A chat to continue in
// a terminal reaches the page as its host's name and whether a turn runs, and the page sends the chat's id alone. Change
// Jason itself reaches the page as a mark that names no host, and the page sends nothing with it. An application's own
// icon reaches the page as its size and its pixels alone, never a path.
type OpenInIsTheSeam = [
    Holds<Equal<PlaceId, DesktopOpenInPlace>>,
    Holds<Equal<OpenInAnswer, DesktopOpenInAnswer>>,
    Holds<Equal<JasonOnPath, DesktopOpenInJason>>,
    Holds<Equal<OpenInRefusal, DesktopRefusal>>,
    Holds<
        Equal<
            Parameters<JasonDesktop['openIn']['open']>,
            [target: DesktopOpenInPlace, campaignId?: string, options?: { keep?: boolean }]
        >
    >,
    Holds<Equal<Parameters<JasonDesktop['openIn']['targets']>, [campaignId?: string, chatId?: string]>>,
    Holds<Equal<Parameters<JasonDesktop['openIn']['continueChat']>, [chatId: string]>>,
    Holds<Equal<Parameters<JasonDesktop['openIn']['changeJason']>, []>>,
    Holds<Equal<ContinueOffer, DesktopOpenInContinue>>,
    Holds<Equal<keyof DesktopOpenInContinue, 'host' | 'label' | 'running'>>,
    Holds<Equal<PlaceIcon, DesktopOpenInIcon>>,
    Holds<Equal<keyof DesktopOpenInIcon, 'width' | 'height' | 'rgba'>>,
    Holds<Equal<Place, DesktopOpenInAnswer['places'][number]>>,
];

// An account reaches the desktop as the page names it, its type and its name and nothing else; Make default, Sign out and
// Remove name one, a team's choice names one and a team the desktop offered it, and every sign-in and every act on a sender
// takes one after its own arguments, where the page names one. Add Reply account names a profile not listed yet, by name.
type AccountIsTheSeam = [
    Holds<Equal<AccountRef, DesktopAccountRef>>,
    Holds<Equal<keyof DesktopAccountRef, 'type' | 'name'>>,
    Holds<Equal<ReplyTeam, DesktopReplyTeam>>,
    Holds<Equal<Parameters<JasonDesktop['setup']['chooseTeam']>, [account: DesktopAccountRef, teamId: string]>>,
    Holds<Equal<Awaited<ReturnType<JasonDesktop['setup']['chooseTeam']>>, DesktopReplyDone | DesktopReplyRefusal>>,
    Holds<Equal<Parameters<JasonDesktop['setup']['makeDefault']>, [account: DesktopAccountRef]>>,
    Holds<Equal<Parameters<JasonDesktop['setup']['addAccount']>, [name: string]>>,
    Holds<Equal<Parameters<JasonDesktop['setup']['signOut']>, [account: DesktopAccountRef]>>,
    Holds<Equal<Parameters<JasonDesktop['setup']['removeAccount']>, [account: DesktopAccountRef]>>,
    Holds<Equal<Parameters<JasonDesktop['setup']['keepChange']>, [account: DesktopAccountRef]>>,
    Holds<Equal<Parameters<JasonDesktop['setup']['changeTeam']>, [account: DesktopAccountRef, teamId?: string]>>,
    Holds<Equal<Awaited<ReturnType<JasonDesktop['setup']['changeTeam']>>, DesktopLoginTeams | DesktopReplyDone | DesktopReplyRefusal>>,
    Holds<Equal<LoginTeam, DesktopLoginTeam>>,
    Holds<Equal<LoginTeams, DesktopLoginTeams>>,
    Holds<Equal<Parameters<JasonDesktop['setup']['cancelSignIn']>, [account: DesktopAccountRef]>>,
    Holds<Equal<Awaited<ReturnType<JasonDesktop['setup']['cancelSignIn']>>, DesktopReplyDone | DesktopReplyRefusal>>,
    Holds<Equal<Awaited<ReturnType<JasonDesktop['setup']['addAccount' | 'signOut' | 'removeAccount' | 'keepChange']>>, DesktopReplyDone | DesktopReplyRefusal>>,
    Holds<Equal<SignIn, DesktopReplySignIn>>,
    Holds<Equal<BoundTeam, DesktopBoundTeam>>,
    Holds<Equal<ReplyOrg, DesktopReplyOrg>>,
    Holds<Equal<Change, DesktopAccountChange>>,
    Holds<Equal<DefaultFor, DesktopDefaultFor>>,
    Holds<Equal<Parameters<JasonDesktop['setup']['connectReply']>, [account?: DesktopAccountRef]>>,
    Holds<Equal<Parameters<JasonDesktop['setup']['connectReplyWithKey']>, [key: string, account?: DesktopAccountRef]>>,
    Holds<Equal<Parameters<JasonDesktop['setup']['replyConnect']>[2], DesktopAccountRef | undefined>>,
    Holds<Equal<Parameters<JasonDesktop['setup']['replyReconnect']>[3], DesktopAccountRef | undefined>>,
    Holds<Equal<Parameters<JasonDesktop['setup']['replyLimits']>, [senderId: string, daily?: number, account?: DesktopAccountRef]>>,
    Holds<Equal<Parameters<JasonDesktop['setup']['replyPause']>, [senderId: string, account?: DesktopAccountRef]>>,
    Holds<Equal<Parameters<JasonDesktop['setup']['replyResume']>, [senderId: string, account?: DesktopAccountRef]>>,
    Holds<Equal<Parameters<JasonDesktop['setup']['replyUnblock']>, [senderId: string, account?: DesktopAccountRef]>>,
    Holds<Equal<Parameters<JasonDesktop['setup']['replyDelete']>[3], DesktopAccountRef | undefined>>,
];

export type SeamHeld = [
    AccountIsTheSeam,
    OpenInIsTheSeam,
    ModeIsTheSeam,
    RefusalIsTheSeam,
    ReplyLinkIsTheSeam,
    StatusIsTheSeam,
    PreloadIsTheSeam,
    InvokeChannelsAreTheSeam,
    EventChannelsAreTheSeam,
    ConversationsAreTheSeam,
    SendIsTheSeam,
    DoneIsTheSeam,
    LinkIsTheSeam,
    UpdateIsTheSeam,
];

test('the desktop implements the seam ui/src/platform/desktop.d.ts declares (checked by npm run check)', () => {
    assert.deepEqual(Object.keys(eventChannelOf), ['onCommand', 'chat.onEvent', 'setup.onChanged', 'links.onOpen', 'mode.onPreparing', 'updates.onChanged']);
});
