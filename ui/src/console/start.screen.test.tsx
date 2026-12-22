import { act as flush, cleanup, fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import { beforeEach, describe, expect, it, onTestFinished } from 'vitest';
import { session } from '../api/session';
import type { DesktopSetup } from '../platform/desktop';
import { activatePlugins } from '../platform/plugin';
import { browserPlugins } from '../plugins';
import { mode } from '../platform/mode';
import { route } from '../router';
import {
    replyAccount,
    setupFound,
    stubDesktop,
    stubStream,
    withReplyAccounts,
    type StubDesktop,
} from '../test/desktop';
import { FakeApi, watch } from '../test/fake-api';
import { nothingWaitsInChats } from '../test/waiting';
import type { FixtureName } from '../test/fixtures';
import * as consoleCampaigns from './campaigns';
import { Console } from './console';
import { heldDialog, replyDismissed } from './connect';
import { chats, conversations, here, lines, setup, setupError } from './state';
import { chosenSection } from '../screens/settings/chosen';
import {
    noteKey,
    notesClosed,
    noteWasClosed,
    startDraft,
    startMaking,
    startMode,
    startPick,
    startWaiting,
    submitStart,
    voiceKnown,
    voiceNoteClosed,
    voiceNoteKey,
    voiceNoteWasClosed,
} from './start';
import { newChat } from './chat-model';

// The window opens on the question who the person wants to reach. What is sent there starts a set-up chat; with no AI
// connected the AI card comes first and the message waits; Reply is asked for when the work needs a way to send.

const noHost: DesktopSetup = { ...setupFound, hosts: setupFound.hosts.map((each) => ({ ...each, found: false })) };
const noReply: DesktopSetup = {
    ...setupFound,
    reply: { ...setupFound.reply, signedIn: false, wired: false, user: null },
};

/** Enrolment goes where the global default sends it, which is Reply: the route a draft campaign's chat reads. */
const toReply: FixtureName = 'route.resolve/global-default';

/** The agents as the header reads them: Spring runs, Autumn is a draft, Summer is paused. */
const agentRead: Record<string, FixtureName> = {
    cmp_1: 'campaign.get/details',
    cmp_2: 'campaign.get/unlinked',
    cmp_3: 'campaign.get/summer',
};

function renderConsole(
    desktop: StubDesktop,
    routed: FixtureName | null = toReply,
    prepare: (fake: FakeApi) => void = () => undefined,
): StubDesktop {
    const fake = nothingWaitsInChats(new FakeApi())
        .answer('approval.list', 'approval.list/pending')
        // Needs you reads each approval it lists whole, for its row's Approve.
        .answer('approval.get', 'approval.get/pending-with-preview', 'approval.get/other-pending')
        .answer('decision.list', 'decision.list/pending')
        .answer('campaign.list', 'campaign.list/screen')
        .answer('campaign.summary', 'campaign.summary/all')
        // A person who stated their preferences is never shown the note about them; a test that wants it says otherwise.
        .answer('preference.list', 'preference.list/set')
        // An agent's chat stands under its header, which reads the agent from the runtime.
        .answerAnyRequest('campaign.get', (body) => agentRead[(body as { campaign_id?: string }).campaign_id ?? '']);
    if (routed) fake.answer('route.resolve', routed);
    prepare(fake);
    watch(fake);
    activatePlugins(browserPlugins);
    localStorage.clear();
    location.hash = '';
    route.value = { screen: 'attention' };
    session.clear();
    localStorage.setItem(
        'jason.ui.session',
        JSON.stringify({ token: 'tok', token_id: 'uit_1', actor_id: 'ada', instance_id: 'rt_1' }),
    );
    fake.answer('system.info', 'system.info/with-ui');
    render(<Console api={fake} desktop={desktop} stream={stubStream().stream} />);
    return desktop;
}

const calls = (desktop: StubDesktop, name: string) => desktop.calls.filter((each) => each.name === name);
const box = () =>
    within(startForm()).getByRole('textbox', { name: 'Who do you want to reach?' }) as HTMLTextAreaElement;
const startForm = () => screen.getByRole('form', { name: 'Start' });
const ready = async () => {
    await waitFor(() => startForm());
    await waitFor(() => expect(setup.value).not.toBeNull());
};
const ask = (text: string) => {
    fireEvent.change(within(startForm()).getByRole('textbox', { name: 'Who do you want to reach?' }), {
        target: { value: text },
    });
    fireEvent.click(within(startForm()).getByRole('button', { name: 'Send' }));
};

/** Opens one of the two menu buttons under the box and returns its menu. */
const openMenu = (name: RegExp) => {
    fireEvent.click(within(startForm()).getByRole('button', { name }));
    return screen.getByRole('menu');
};
const item = (menu: HTMLElement, name: string | RegExp) => within(menu).getByRole('menuitemradio', { name });

beforeEach(() => {
    chats.value = {};
    conversations.value = [];
    lines.value = [];
    setup.value = null;
    consoleCampaigns.campaigns.value = [];
    consoleCampaigns.read.value = false;
    startDraft.value = '';
    startWaiting.value = null;
    startMaking.value = null;
    setupError.value = null;
    replyDismissed.value = [];
    startMode.value = null;
    startPick.value = newChat('', null);
    notesClosed.value = [];
    voiceNoteClosed.value = false;
    voiceKnown.value = 'unread';
    localStorage.removeItem(noteKey('live'));
    localStorage.removeItem(noteKey('demo'));
});

/** Opens the Campaigns panel and the chat of the campaign named, from its row, as a person does. */
async function openCampaignChat(desktop: StubDesktop, name: string): Promise<void> {
    flush(() => desktop.command('navigate.campaigns'));
    // The Agents page's row: the sidebar's row of the agent shows the same name.
    const row = () => screen.getAllByText(name).find((each) => each.closest('tr') !== null);
    await waitFor(() => expect(row()).toBeTruthy());
    fireEvent.click(within(row()!.closest('tr')!).getByRole('button', { name: 'Chat' }));
    await waitFor(() => screen.getByRole('form', { name: 'Message' }));
}

/** A create that answers when the test lets it, so what the window shows while the chat is being made can be read. */
function slowCreate(desktop: StubDesktop, before?: () => void): () => void {
    const real = desktop.chat.create;
    let release: () => void = () => undefined;
    const held = new Promise<void>((resolve) => (release = resolve));
    desktop.chat.create = async (...args: Parameters<typeof real>) => {
        const made = await real(...args);
        await held;
        before?.();
        return made;
    };
    return release;
}

describe('the start screen', () => {
    it('opens on the question who the person wants to reach, with no chat made yet', async () => {
        const desktop = renderConsole(stubDesktop());
        await waitFor(() => screen.getByRole('heading', { name: 'Who do you want to reach?', level: 1 }));
        expect(startForm()).toBeTruthy();
        expect(calls(desktop, 'chat.create')).toHaveLength(0);
    });

    it('says under the box that this interface is optional', async () => {
        renderConsole(stubDesktop());
        await waitFor(() => screen.getByRole('heading', { name: 'Who do you want to reach?', level: 1 }));
        const note = screen.getByRole('note');
        expect(note.querySelector('strong')!.textContent).toBe('This interface is optional.');
        const paragraphs = Array.from(note.querySelectorAll('.start-note-para')).map((each) => each.textContent);
        expect(paragraphs).toEqual([
            'This interface is optional. It showcases the main things Jason Harness can do, but the harness works just as well without it, through Claude Code, Codex, or any other agent.',
            'Jason is open source: get the code at github.com/reply-team/jason-ai and let your coding agent build the pages you need.',
        ]);
        const link = note.querySelector('a')!;
        expect(link.getAttribute('href')).toBe('https://github.com/reply-team/jason-ai');
        expect(link.getAttribute('target')).toBe('_blank');
        expect(link.getAttribute('rel')).toBe('noopener noreferrer');
        expect(startForm().contains(note)).toBe(false);
    });

    it('says in the demo what the demo is, and that Live has the essentials', async () => {
        renderConsole(stubDesktop());
        await waitFor(() => screen.getByRole('note'));
        flush(() => {
            mode.value = 'demo';
        });
        try {
            const note = await waitFor(() => screen.getByRole('note'));
            expect(note.querySelector('strong')!.textContent).toBe('This interface is optional.');
            expect(note.textContent).toContain(
                'This interface is optional. It shows the main things the Jason harness can do, and the harness runs fine without it, from Claude Code, Codex or any other agent. What you see in Demo is an example of what you can build; Live has the essentials. Jason is open source: get the code at github.com/reply-team/jason-ai and have your coding agent build the pages you need.',
            );
        } finally {
            flush(() => {
                mode.value = 'live';
            });
        }
    });

    it('has no subline under the title', async () => {
        renderConsole(stubDesktop());
        await waitFor(() => startForm());
        expect(screen.queryByText(/Say who it is/)).toBeNull();
    });

    it('closes the note with its x, and keeps it closed in this browser, for this mode only', async () => {
        renderConsole(stubDesktop());
        await waitFor(() => screen.getByRole('note'));
        fireEvent.click(screen.getByRole('button', { name: 'Close' }));
        expect(screen.queryByRole('note')).toBeNull();
        // A window opened again in this browser reads the choice back; nothing of it went to the runtime.
        expect(noteWasClosed('live')).toBe(true);
        expect(noteWasClosed('demo')).toBe(false);
    });

    it('keeps the note closed in one mode and shown in the other', async () => {
        renderConsole(stubDesktop());
        await waitFor(() => screen.getByRole('note'));
        fireEvent.click(screen.getByRole('button', { name: 'Close' }));
        expect(screen.queryByRole('note')).toBeNull();
        flush(() => {
            mode.value = 'demo';
        });
        await waitFor(() => screen.getByRole('note'));
        flush(() => {
            mode.value = 'live';
        });
        await waitFor(() => expect(screen.queryByRole('note')).toBeNull());
        mode.value = 'live';
    });

    it("marks the title Alpha, as the sidebar's brand does", async () => {
        renderConsole(stubDesktop());
        const heading = await waitFor(() =>
            screen.getByRole('heading', { name: 'Who do you want to reach?', level: 1 }),
        );
        const mark = heading.parentElement!.querySelector('.alpha');
        expect(mark?.textContent).toBe('Alpha');
    });

    it('asks for what the person sells and who to reach, in two rows', async () => {
        renderConsole(stubDesktop());
        await waitFor(() => startForm());
        expect(box().placeholder).toMatch(/^Tell Jason what you sell and who you want to reach\./);
        expect(box().getAttribute('rows')).toBe('2');
    });

    it('adds that a website link is enough where Claude Code drives the chat', async () => {
        renderConsole(stubDesktop());
        await waitFor(() => startForm());
        await ready();
        expect(box().placeholder).toBe(
            'Tell Jason what you sell and who you want to reach. A website link is enough to start.',
        );
    });

    it('says the first sentence alone where Codex drives the chat, once chosen in the model menu', async () => {
        const both: DesktopSetup = {
            ...setupFound,
            hosts: setupFound.hosts.map((each) =>
                each.id === 'codex' ? { ...each, found: true, version: '1.0.0' } : each,
            ),
        };
        renderConsole(stubDesktop(both));
        await waitFor(() => startForm());
        await ready();
        fireEvent.click(item(openMenu(/Model:/), 'Codex'));
        expect(box().placeholder).toBe('Tell Jason what you sell and who you want to reach.');
    });

    it('says the first sentence alone with no AI host', async () => {
        renderConsole(stubDesktop(noHost));
        await waitFor(() => startForm());
        await ready();
        expect(box().placeholder).toBe('Tell Jason what you sell and who you want to reach.');
    });

    it("has no attach button, as the chat's box has none", async () => {
        renderConsole(stubDesktop());
        await waitFor(() => startForm());
        expect(within(startForm()).queryByRole('button', { name: /attach/i })).toBeNull();
    });

    it('takes the focus into the box when the window opens, and says why Start does nothing for an empty box', async () => {
        renderConsole(stubDesktop());
        await waitFor(() => expect(document.activeElement).toBe(box()));
        expect(within(startForm()).getByRole('button', { name: 'Send' }).getAttribute('title')).toBe(
            'Write who you want to reach first',
        );
    });

    it('puts the path of a file dropped on the box in at the caret, quoted, says one it could not read, and goes nowhere', async () => {
        const desktop = renderConsole(stubDesktop());
        await ready();
        fireEvent.change(box(), { target: { value: 'people like those in  please' } });
        box().setSelectionRange(21, 21);
        const list = new File(['x'], 'leads.csv');
        const path = 'C:\\Users\\Ана Ли\\Desktop\\leads.csv';
        desktop.paths.set(list, path);
        const carrying = (...files: File[]) => ({ dataTransfer: { files, types: ['Files'] } });
        const unread = "A dropped file's path could not be read here; type or paste it instead.";
        // The box takes the drop, so the window never goes to the file.
        expect(fireEvent.dragOver(box(), carrying(list))).toBe(false);
        expect(fireEvent.drop(box(), carrying(list))).toBe(false);
        const put = `people like those in '${path}' please`;
        await waitFor(() => expect(box().value).toBe(put));
        expect(box().selectionStart).toBe(put.length - ' please'.length);
        expect(calls(desktop, 'chat.pathOf').map((each) => each.args)).toEqual([['leads.csv']]);
        expect(screen.queryByText(unread)).toBeNull();
        // A file that is not on this computer puts nothing in, and the box says so, until a word is typed.
        expect(fireEvent.drop(box(), carrying(new File(['z'], 'made.txt')))).toBe(false);
        await waitFor(() => within(startForm()).getByText(unread));
        expect(box().value).toBe(put);
        fireEvent.change(box(), { target: { value: `${put}, in Poland` } });
        await waitFor(() => expect(screen.queryByText(unread)).toBeNull());
        // Nothing is sent by a drop: Start still waits for its button.
        expect(calls(desktop, 'chat.create')).toEqual([]);
    });

    it('starts a set-up chat with what is sent, on the AI that is connected, and shows the chat', async () => {
        const desktop = renderConsole(stubDesktop());
        await waitFor(() => startForm());
        await ready();
        ask('Heads of sales at logistics firms in Poland');
        await waitFor(() => expect(calls(desktop, 'chat.send')).toHaveLength(1));
        // Start's box asks for an agent: the chat is made marked begun there, so the AI sets one up at once.
        expect(calls(desktop, 'chat.create')).toEqual([{ name: 'chat.create', args: [undefined, 'start'] }]);
        expect(calls(desktop, 'chat.send')[0]!.args[1]).toBe('Heads of sales at logistics firms in Poland');
        await waitFor(() => screen.getByRole('form', { name: 'Message' }));
        expect(screen.queryByRole('form', { name: 'Start' })).toBeNull();
    });

    it('draws an access button and a model button under the box, with the arrow last and no plus', async () => {
        renderConsole(stubDesktop());
        await ready();
        const form = startForm();
        expect(within(form).getByRole('button', { name: 'Access mode: Full access' })).toBeTruthy();
        expect(within(form).getByRole('button', { name: 'Model: Claude Code default' })).toBeTruthy();
        const buttons = within(form).getAllByRole('button');
        expect(buttons[buttons.length - 1]!.getAttribute('aria-label')).toBe('Send');
        expect(within(form).queryByRole('combobox')).toBeNull();
    });

    it('lists the four modes under the header for new chats on this computer', async () => {
        renderConsole(stubDesktop());
        await ready();
        const menu = openMenu(/Access mode/);
        expect(within(menu).getByText('What new chats start with on this computer')).toBeTruthy();
        const names = within(menu)
            .getAllByRole('menuitemradio')
            .map((each) => each.getAttribute('aria-label'));
        expect(names).toEqual(['Full access', 'Ask first', 'Auto-edit', 'Plan only']);
    });

    it('sends the model and mode the buttons chose with the chat it makes', async () => {
        const desktop = renderConsole(stubDesktop());
        await ready();
        fireEvent.click(item(openMenu(/Model:/), 'Sonnet'));
        fireEvent.click(item(openMenu(/Access mode/), 'Plan only'));
        ask('Heads of sales at logistics firms in Poland');
        await waitFor(() => expect(calls(desktop, 'chat.send')).toHaveLength(1));
        expect((calls(desktop, 'chat.send')[0]!.args[2] as { model?: string }).model).toBe('sonnet');
        expect(calls(desktop, 'chat.setMode').map((each) => each.args[1])).toContain('plan_only');
    });

    it('names the model button by the model chosen, and the effort goes with it', async () => {
        const desktop = renderConsole(stubDesktop());
        await ready();
        fireEvent.click(item(openMenu(/Model:/), 'Opus'));
        expect(within(startForm()).getByRole('button', { name: 'Model: Opus' })).toBeTruthy();
        fireEvent.click(item(openMenu(/Model:/), 'High'));
        ask('Heads of sales at logistics firms in Poland');
        await waitFor(() => expect(calls(desktop, 'chat.send')).toHaveLength(1));
        expect(calls(desktop, 'chat.send')[0]!.args[2]).toMatchObject({ model: 'opus', effort: 'high' });
    });

    it("shows the access mode as Full access with the chat's line before any chat is made, and the chat starts in it, drawn in the mode the desktop made it in", async () => {
        const desktop = stubDesktop();
        renderConsole(desktop);
        await ready();
        const line = await waitFor(() => within(startForm()).getByRole('status', { name: 'Full access is on' }));
        expect(line.textContent).toBe(
            "Full access · the AI runs commands without asking, except those that name Jason's own settings, data or variables",
        );
        expect(within(startForm()).getByRole('button', { name: 'Access mode: Full access' })).toBeTruthy();
        expect(calls(desktop, 'chat.create')).toHaveLength(0);
        ask('Heads of sales at logistics firms in Poland');
        await waitFor(() => expect(calls(desktop, 'chat.send')).toHaveLength(1));
        // The desktop makes it in Full access: no host is named and no mode asked for.
        // Start's box asks for an agent: the chat is made marked begun there, so the AI sets one up at once.
        expect(calls(desktop, 'chat.create')).toEqual([{ name: 'chat.create', args: [undefined, 'start'] }]);
        expect(calls(desktop, 'chat.setMode')).toEqual([]);
        await waitFor(() => screen.getByRole('status', { name: 'Full access is on' }));
    });

    it('choosing Ask first in the access mode makes that chat start in Ask first', async () => {
        const desktop = stubDesktop();
        renderConsole(desktop);
        await ready();
        await waitFor(() => within(startForm()).getByRole('status', { name: 'Full access is on' }));
        fireEvent.click(item(openMenu(/Access mode/), 'Ask first'));
        expect(within(startForm()).queryByRole('status', { name: 'Full access is on' })).toBeNull();
        ask('Heads of sales at logistics firms in Poland');
        await waitFor(() => expect(calls(desktop, 'chat.send')).toHaveLength(1));
        // Start's box asks for an agent: the chat is made marked begun there, so the AI sets one up at once.
        expect(calls(desktop, 'chat.create')).toEqual([{ name: 'chat.create', args: [undefined, 'start'] }]);
        // Asked of the desktop once the chat is made, before its first message.
        expect(calls(desktop, 'chat.setMode').map((each) => each.args[1])).toEqual(['ask_first']);
        await waitFor(() => screen.getByRole('form', { name: 'Message' }));
        expect(screen.queryByRole('status', { name: 'Full access is on' })).toBeNull();
    });

    it('with Codex picked, draws Full access in Codex’s own line, and Ask first chosen there makes the chat start in Ask first', async () => {
        const both: DesktopSetup = {
            ...setupFound,
            hosts: setupFound.hosts.map((each) =>
                each.id === 'codex' ? { ...each, found: true, version: '1.0.0' } : each,
            ),
        };
        const desktop = stubDesktop(both);
        renderConsole(desktop);
        await ready();
        fireEvent.click(item(openMenu(/Model:/), 'Codex'));
        // Codex runs Full access as itself, with no sandbox, and the line says so in its own words.
        await waitFor(() =>
            expect(within(startForm()).getByRole('status', { name: 'Full access is on' }).textContent).toBe(
                'Full access · Codex runs commands on this computer without asking, with no sandbox',
            ),
        );
        expect(within(startForm()).getByRole('button', { name: 'Access mode: Full access' })).toBeTruthy();
        fireEvent.click(item(openMenu(/Access mode/), 'Ask first'));
        await waitFor(() => within(startForm()).getByRole('button', { name: 'Access mode: Ask first' }));
        ask('Heads of sales at logistics firms in Poland');
        await waitFor(() => expect(calls(desktop, 'chat.send')).toHaveLength(1));
        // Start's box asks for an agent: the chat is made marked begun there, so the AI sets one up at once.
        expect(calls(desktop, 'chat.create')).toEqual([{ name: 'chat.create', args: [undefined, 'start'] }]);
        expect(calls(desktop, 'chat.setMode').map((each) => each.args[1])).toEqual(['ask_first']);
    });

    it('where the host offers no Full access, as in the demo, the access mode refuses it in the own words of the chat', async () => {
        const refusal = 'Full access is not offered here.';
        const demo: DesktopSetup = {
            ...setupFound,
            hosts: setupFound.hosts.map((each) => (each.id === 'claude' ? { ...each, fullAccess: refusal } : each)),
        };
        renderConsole(stubDesktop(demo));
        await ready();
        fireEvent.click(item(openMenu(/Access mode/), 'Ask first'));
        const full = item(openMenu(/Access mode/), /^Full access/) as HTMLButtonElement;
        expect(full.getAttribute('aria-disabled')).toBe('true');
        expect(full.textContent).toContain(refusal);
        // Chosen all the same, it does nothing: the menu stays open on the mode the chat starts in.
        fireEvent.click(full);
        expect(within(startForm()).getByRole('button', { name: 'Access mode: Ask first' })).toBeTruthy();
    });

    it('sends nothing for an empty message', async () => {
        const desktop = renderConsole(stubDesktop());
        await waitFor(() => startForm());
        ask('   ');
        expect(calls(desktop, 'chat.create')).toHaveLength(0);
        expect(startWaiting.value).toBeNull();
    });

    it('sends on Enter and not on Shift+Enter', async () => {
        const desktop = renderConsole(stubDesktop());
        await waitFor(() => startForm());
        await ready();
        fireEvent.change(box(), { target: { value: 'Recruiters in Lisbon' } });
        fireEvent.keyDown(box(), { key: 'Enter', shiftKey: true });
        expect(calls(desktop, 'chat.create')).toHaveLength(0);
        fireEvent.keyDown(box(), { key: 'Enter' });
        await waitFor(() => expect(calls(desktop, 'chat.send')).toHaveLength(1));
    });

    it('gives the words back to the box when the desktop refuses to make the chat', async () => {
        const desktop = renderConsole(stubDesktop());
        await waitFor(() => startForm());
        await ready();
        desktop.refuse.set('chat.create', 'No chat could be made.');
        ask('Founders of seed-stage fintechs');
        await waitFor(() => expect(box().value).toBe('Founders of seed-stage fintechs'));
        expect(calls(desktop, 'chat.send')).toHaveLength(0);
        expect(startMaking.value).toBeNull();
    });

    it('shows the AI card before anything is typed when no AI drives the chat, and not when one does', async () => {
        const desktop = renderConsole(stubDesktop(noHost));
        await waitFor(() => startForm());
        await waitFor(() => screen.getByRole('region', { name: 'Connect an AI' }));
        expect(box().disabled).toBe(false);
        expect(calls(desktop, 'chat.create')).toHaveLength(0);
    });

    it('says in the AI card how to get npm when nothing can be installed for want of it, and offers Install once it is there', async () => {
        const without: DesktopSetup = { ...noHost, hosts: noHost.hosts.map((each) => ({ ...each, install: null })) };
        const desktop = renderConsole(stubDesktop(without));
        const card = () => screen.getByRole('region', { name: 'Connect an AI' });
        await waitFor(() => card());
        const said = (card().querySelector('.no-npm')?.textContent ?? '').replace(/\s+/g, ' ').trim();
        expect(said).toMatch(
            /^Claude Code and Codex are installed from here with npm, .+ Install Node\.js from nodejs\.org/,
        );
        expect(within(card()).queryByRole('button', { name: 'Install' })).toBeNull();

        desktop.status = noHost;
        flush(() => desktop.changed());
        await waitFor(() => expect(within(card()).getByRole('button', { name: 'Install' })).toBeTruthy());
        expect(card().querySelector('.no-npm')).toBeNull();
    });

    it('does not show the AI card when an AI drives the chat', async () => {
        renderConsole(stubDesktop());
        await waitFor(() => startForm());
        await ready();
        expect(screen.queryByRole('region', { name: 'Connect an AI' })).toBeNull();
    });

    it('keeps the message waiting with the AI card, and sends nothing', async () => {
        const desktop = renderConsole(stubDesktop(noHost));
        await waitFor(() => startForm());
        await ready();
        ask('Founders of seed-stage fintechs');
        const card = await waitFor(() => screen.getByRole('region', { name: 'Connect an AI' }));
        expect(within(card).getByText('Claude Code')).toBeTruthy();
        const note = within(startForm().parentElement!).getByRole('status', { name: 'Waiting message' });
        expect(note.textContent).toContain('Founders of seed-stage fintechs');
        expect(note.textContent).toContain('while the window is open');
        expect(calls(desktop, 'chat.create')).toHaveLength(0);
        expect(calls(desktop, 'chat.send')).toHaveLength(0);
    });

    it('sends the waiting message once an AI is connected, and only once', async () => {
        const desktop = renderConsole(stubDesktop(noHost));
        await waitFor(() => startForm());
        await ready();
        ask('Founders of seed-stage fintechs');
        await waitFor(() => screen.getByRole('status', { name: 'Waiting message' }));
        desktop.status = setupFound;
        flush(() => desktop.changed());
        await waitFor(() => expect(calls(desktop, 'chat.send')).toHaveLength(1));
        expect(calls(desktop, 'chat.send')[0]!.args[1]).toBe('Founders of seed-stage fintechs');
        flush(() => desktop.changed());
        await waitFor(() => screen.getByRole('form', { name: 'Message' }));
        expect(calls(desktop, 'chat.create')).toHaveLength(1);
        expect(calls(desktop, 'chat.send')).toHaveLength(1);
    });

    it('gives the waiting message back to the box with Take back, and sends nothing when an AI comes', async () => {
        const desktop = renderConsole(stubDesktop(noHost));
        await waitFor(() => startForm());
        await ready();
        ask('Founders of seed-stage fintechs');
        const note = await waitFor(() => screen.getByRole('status', { name: 'Waiting message' }));
        fireEvent.click(within(note).getByRole('button', { name: 'Take back' }));
        expect(box().value).toBe('Founders of seed-stage fintechs');
        expect(screen.queryByRole('status', { name: 'Waiting message' })).toBeNull();
        desktop.status = setupFound;
        flush(() => desktop.changed());
        await waitFor(() => expect(setup.value?.hosts.some((each) => each.found && each.id === 'claude')).toBe(true));
        expect(calls(desktop, 'chat.create')).toHaveLength(0);
        expect(calls(desktop, 'chat.send')).toHaveLength(0);
    });

    it('keeps a message that waits while another page is chosen, and shows it again when Start is shown', async () => {
        const desktop = renderConsole(stubDesktop(noHost));
        await waitFor(() => startForm());
        await ready();
        ask('Founders of seed-stage fintechs');
        await waitFor(() => screen.getByRole('status', { name: 'Waiting message' }));
        const side = within(document.querySelector<HTMLElement>('.side')!);
        fireEvent.click(side.getByRole('button', { name: /^Needs you/ }));
        await waitFor(() => expect(screen.queryByRole('form', { name: 'Start' })).toBeNull());
        expect(startWaiting.value).toBe('Founders of seed-stage fintechs');
        // Start is shown as the window shows it when it opens: New GTM agent makes an agent and brings no page.
        flush(() => here().dock.show('start'));
        await waitFor(() => screen.getByRole('status', { name: 'Waiting message' }));
        fireEvent.click(screen.getByRole('button', { name: 'Take back' }));
        expect(box().value).toBe('Founders of seed-stage fintechs');
        expect(calls(desktop, 'chat.send')).toHaveLength(0);
    });

    it('says why a waiting message is not sent when the setup cannot be read, and gives the words back on Take back', async () => {
        const desktop = renderConsole(stubDesktop());
        desktop.refuse.set('setup.status', 'The desktop could not read what is set up.');
        await waitFor(() => startForm());
        await waitFor(() => expect(setupError.value).not.toBeNull());
        ask('Heads of sales in Poland');
        const note = await waitFor(() => screen.getByRole('status', { name: 'Waiting message' }));
        expect(note.textContent).toContain('could not be read');
        expect(note.textContent).not.toContain('Starting the chat');
        expect(screen.getByRole('region', { name: 'Connect an AI' }).textContent).toContain(
            'The desktop could not read what is set up.',
        );
        fireEvent.click(within(note).getByRole('button', { name: 'Take back' }));
        expect(box().value).toBe('Heads of sales in Poland');
        expect(calls(desktop, 'chat.create')).toHaveLength(0);
    });

    it('takes no second message while the chat is being made, and a second chat is never started', async () => {
        const desktop = renderConsole(stubDesktop());
        await waitFor(() => startForm());
        await ready();
        const release = slowCreate(desktop);
        ask('Heads of sales in Poland');
        const note = await waitFor(() => screen.getByRole('status', { name: 'Waiting message' }));
        expect(note.textContent).toContain('Starting the chat');
        expect(box().disabled).toBe(true);
        expect(within(startForm()).getByRole('button', { name: 'Send' }).hasAttribute('disabled')).toBe(true);
        flush(() => submitStart('A second message'));
        expect(startWaiting.value).toBeNull();
        release();
        await waitFor(() => expect(calls(desktop, 'chat.send')).toHaveLength(1));
        expect(calls(desktop, 'chat.create')).toHaveLength(1);
        expect(calls(desktop, 'chat.send')[0]!.args[1]).toBe('Heads of sales in Poland');
    });

    it('gives the words back, with the reason, when the AI goes while the chat is being made', async () => {
        const desktop = renderConsole(stubDesktop());
        await waitFor(() => startForm());
        await ready();
        const release = slowCreate(desktop, () => {
            setup.value = { ...setupFound, hosts: setupFound.hosts.map((each) => ({ ...each, found: false })) };
        });
        ask('Heads of sales in Poland');
        await waitFor(() => screen.getByRole('status', { name: 'Waiting message' }));
        release();
        const message = await waitFor(() => screen.getByRole('textbox', { name: 'Your message' }));
        await waitFor(() => expect((message as HTMLTextAreaElement).value).toBe('Heads of sales in Poland'));
        expect(screen.getAllByText(/No AI host that drives the chat was found/).length).toBeGreaterThan(0);
        expect(document.querySelector('.composer')?.textContent).toContain(
            'Connect lists the hosts and says how to get one.',
        );
        expect(calls(desktop, 'chat.send')).toHaveLength(0);
    });
});

const words = (element: Element) => (element.textContent ?? '').replace(/\s+/g, ' ').trim();

describe('Reply in a chat', () => {
    it('is not asked for at the start, even with no Reply sign-in', async () => {
        const desktop = renderConsole(stubDesktop(noReply));
        await waitFor(() => startForm());
        await ready();
        ask('Recruiters in Lisbon');
        await waitFor(() => expect(calls(desktop, 'chat.send')).toHaveLength(1));
        await waitFor(() => screen.getByRole('form', { name: 'Message' }));
        expect(screen.queryByRole('region', { name: 'Connect Reply' })).toBeNull();
    });

    it('is asked for in the chat of a draft campaign when Reply is not connected, and can be dismissed for that chat', async () => {
        const desktop = renderConsole(stubDesktop(noReply));
        await waitFor(() => startForm());
        await ready();
        await openCampaignChat(desktop, 'Autumn');
        const card = await waitFor(() => screen.getByRole('region', { name: 'Connect Reply' }));
        expect(within(card).getByRole('button', { name: 'Sign in with Reply' })).toBeTruthy();
        fireEvent.click(screen.getByRole('button', { name: 'Not now' }));
        expect(screen.queryByRole('region', { name: 'Connect Reply' })).toBeNull();
    });

    it('drops a dialog its chat card showed when the card is dismissed, and when Reply is wired', async () => {
        const unwired: DesktopSetup = { ...setupFound, reply: { ...setupFound.reply, wired: false, accounts: [] } };
        for (const end of ['dismissed', 'wired'] as const) {
            replyDismissed.value = [];
            const desktop = renderConsole(stubDesktop(unwired));
            await waitFor(() => startForm());
            await ready();
            await openCampaignChat(desktop, 'Autumn');
            const card = () => screen.getByRole('region', { name: 'Connect Reply' });
            fireEvent.click(within(await waitFor(card)).getByRole('button', { name: 'Connect a mailbox or LinkedIn' }));
            fireEvent.click(await waitFor(() => within(card()).getByRole('button', { name: 'Gmail' })));
            await waitFor(() => expect(heldDialog()).not.toBeNull());
            expect(calls(desktop, 'setup.replyConnect')).toHaveLength(1);
            if (end === 'dismissed') {
                fireEvent.click(screen.getByRole('button', { name: 'Not now' }));
            } else {
                desktop.status = { ...unwired, reply: { ...unwired.reply, wired: true } };
                flush(() => desktop.changed());
            }
            await waitFor(() => expect(screen.queryByRole('region', { name: 'Connect Reply' })).toBeNull());
            expect(heldDialog(), end).toBeNull();
            expect(screen.queryByRole('dialog'), end).toBeNull();
            cleanup();
        }
    });

    it('appears in the set-up chat once its campaign is attached and is a draft', async () => {
        const desktop = renderConsole(stubDesktop(noReply));
        await waitFor(() => startForm());
        await ready();
        ask('Recruiters in Lisbon');
        await waitFor(() => screen.getByRole('form', { name: 'Message' }));
        await waitFor(() => expect(consoleCampaigns.read.value).toBe(true));
        expect(screen.queryByRole('region', { name: 'Connect Reply' })).toBeNull();
        const id = Object.keys(chats.value)[0]!;
        flush(() => desktop.emit(id, { kind: 'attached', campaignId: 'cmp_2', title: 'Autumn' }));
        await waitFor(() => screen.getByRole('region', { name: 'Connect Reply' }));
    });

    it('with a desktop of this version, is asked for while no Reply account is the default or the default is not signed in, as the default account’s card, and not once it is signed in', async () => {
        const accounts = (defaulted: boolean, signedIn: boolean) =>
            withReplyAccounts(
                setupFound,
                [
                    replyAccount('default', {
                        default: defaulted,
                        signedIn,
                        user: signedIn ? 'ada@example.test' : null,
                        team: signedIn ? { id: '3', name: 'Made-up Three' } : null,
                    }),
                    replyAccount('outbound', { signedIn: true, user: 'bea@example.test' }),
                ],
                { noDefault: !defaulted },
            );
        for (const [defaulted, signedIn, head] of [
            [false, true, 'Reply account “default” Ready'],
            [true, false, 'Reply account “default” Used for campaigns Not signed in'],
        ] as const) {
            const desktop = renderConsole(stubDesktop(accounts(defaulted, signedIn)));
            await waitFor(() => startForm());
            await ready();
            await openCampaignChat(desktop, 'Autumn');
            const card = await waitFor(() => screen.getByRole('region', { name: 'Connect Reply' }));
            const drawn = card.querySelector('.acct-head')!.cloneNode(true) as Element;
            drawn.querySelectorAll('.acct-mark-hint').forEach((hint) => hint.remove());
            expect(words(drawn)).toBe(head);
            cleanup();
        }
        const desktop = renderConsole(stubDesktop(accounts(true, true)));
        await waitFor(() => startForm());
        await ready();
        await openCampaignChat(desktop, 'Autumn');
        expect(screen.queryByRole('region', { name: 'Connect Reply' })).toBeNull();
    });

    it('is not asked for when Reply is connected', async () => {
        const desktop = renderConsole(stubDesktop());
        await waitFor(() => startForm());
        await ready();
        await openCampaignChat(desktop, 'Autumn');
        expect(screen.queryByRole('region', { name: 'Connect Reply' })).toBeNull();
    });

    it('is not asked for in the chat of a campaign that runs or is paused', async () => {
        // The header asks whether a provider campaign is being made for the paused agent, which has none pinned.
        const desktop = renderConsole(stubDesktop(noReply), toReply, (fake) =>
            fake.answerAnyRequest('workitem.list', 'workitem.list/creating-none'),
        );
        await waitFor(() => startForm());
        await ready();
        await openCampaignChat(desktop, 'Spring');
        expect(screen.queryByRole('region', { name: 'Connect Reply' })).toBeNull();
        await openCampaignChat(desktop, 'Summer referrals');
        expect(screen.queryByRole('region', { name: 'Connect Reply' })).toBeNull();
    });
});

describe('Reply in a chat, by the route of enrolment', () => {
    const card = () => screen.queryByRole('region', { name: 'Connect Reply' });

    it('is asked for where enrolment is routed to Reply, and the question names the campaign and the operation', async () => {
        const fake: { value: FakeApi | null } = { value: null };
        const desktop = renderConsole(stubDesktop(noReply), toReply, (each) => (fake.value = each));
        await waitFor(() => startForm());
        await ready();
        await openCampaignChat(desktop, 'Autumn');
        await waitFor(() => expect(card()).not.toBeNull());
        expect(fake.value!.sent('route.resolve')).toEqual({ campaign_id: 'cmp_2', operation: 'campaign.enroll' });
    });

    it('is not asked for where enrolment is routed to another plugin', async () => {
        const fake: { value: FakeApi | null } = { value: null };
        const desktop = renderConsole(stubDesktop(noReply), 'route.resolve/elsewhere', (each) => (fake.value = each));
        await waitFor(() => startForm());
        await ready();
        await openCampaignChat(desktop, 'Autumn');
        await waitFor(() => expect(fake.value!.sent('route.resolve')).toBeDefined());
        await flush(() => Promise.resolve());
        expect(card()).toBeNull();
    });

    it('is asked for where no route sends enrolment anywhere yet: the sign-in is what writes the first one', async () => {
        const fake: { value: FakeApi | null } = { value: null };
        const desktop = renderConsole(stubDesktop(noReply), 'route.resolve/no-route', (each) => (fake.value = each));
        await waitFor(() => startForm());
        await ready();
        await openCampaignChat(desktop, 'Autumn');
        await waitFor(() => expect(card()).not.toBeNull());
    });

    it('is asked for when the route cannot be read, and the chat works on', async () => {
        const fake: { value: FakeApi | null } = { value: null };
        const desktop = renderConsole(stubDesktop(noReply), toReply, (each) => {
            fake.value = each;
            each.unreachable('route.resolve');
        });
        await waitFor(() => startForm());
        await ready();
        await openCampaignChat(desktop, 'Autumn');
        await waitFor(() => expect(fake.value!.sent('route.resolve')).toBeDefined());
        await waitFor(() => expect(card()).not.toBeNull());
        expect(screen.getByRole('form', { name: 'Message' })).toBeTruthy();
    });

    it('waits for the route: nothing shows until the read answers', async () => {
        let release: () => void = () => undefined;
        const desktop = renderConsole(stubDesktop(noReply), toReply, (each) => {
            release = each.hold('route.resolve');
        });
        await waitFor(() => startForm());
        await ready();
        await openCampaignChat(desktop, 'Autumn');
        expect(card()).toBeNull();
        release();
        await waitFor(() => expect(card()).not.toBeNull());
    });

    it('stays drawn at the first send while the made chat reads the route again, and goes only on an answer that says so', async () => {
        const fake: { value: FakeApi | null } = { value: null };
        const desktop = renderConsole(stubDesktop(noReply), toReply, (each) => (fake.value = each));
        await waitFor(() => startForm());
        await ready();
        await openCampaignChat(desktop, 'Autumn');
        await waitFor(() => expect(card()).not.toBeNull());
        const reads = () => fake.value!.calls.filter((each) => each.operation === 'route.resolve').length;
        const before = reads();

        // The conversation is made at this send and shown in a panel of its own, which reads the route again.
        const release = fake.value!.hold('route.resolve');
        const message = screen.getByRole('textbox', { name: 'Your message' });
        fireEvent.change(message, { target: { value: 'Find me ten founders' } });
        fireEvent.keyDown(message, { key: 'Enter' });
        await waitFor(() => expect(calls(desktop, 'chat.send')).toHaveLength(1));
        await waitFor(() => expect(reads()).toBe(before + 1));
        expect(card(), 'the card stays while the route is read again').not.toBeNull();

        // The read answers that enrolment now goes to another plugin: that changes what the card shows, and it goes.
        fake.value!.answer('route.resolve', 'route.resolve/elsewhere');
        release();
        await waitFor(() => expect(card()).toBeNull());
    });

    it('does not ask the runtime where a campaign that runs is routed', async () => {
        const fake: { value: FakeApi | null } = { value: null };
        const desktop = renderConsole(stubDesktop(noReply), null, (each) => (fake.value = each));
        await waitFor(() => startForm());
        await ready();
        await openCampaignChat(desktop, 'Spring');
        expect(fake.value!.calls.filter((each) => each.operation === 'route.resolve')).toHaveLength(0);
        expect(card()).toBeNull();
    });
});

describe('the note about name and tone', () => {
    const sent = (): void => {
        flush(() => {
            chats.value = {
                c1: { ...newChat('c1', null), entries: [{ kind: 'user', text: 'We sell payroll software' }] },
            };
        });
    };
    const voiceNote = () => screen.queryByRole('note', { name: 'Name and tone' });
    const asked = (fake: FakeApi) => fake.calls.some((each) => each.operation === 'preference.list');
    let fake: FakeApi;
    const open = (list: FixtureName | null = 'preference.list/none') =>
        renderConsole(stubDesktop(), toReply, (each) => {
            fake = each;
            if (list) each.answer('preference.list', list);
        });

    beforeEach(() => {
        voiceKnown.value = 'unread';
        voiceNoteClosed.value = false;
        mode.value = 'live';
    });

    it('is not there before a first message was sent, and the runtime is not asked', async () => {
        open();
        await ready();
        expect(voiceNote()).toBeNull();
        expect(asked(fake)).toBe(false);
    });

    it('comes when the window opens with a chat the desktop lists and none opened', async () => {
        open();
        await ready();
        flush(() => {
            conversations.value = [
                {
                    id: 'conv_1',
                    campaignId: null,
                    title: 'Payroll',
                    updatedAt: '2026-11-13T10:00:00.000Z',
                    running: false,
                    mode: 'ask_first',
                },
            ];
        });
        await waitFor(() => expect(voiceNote()).not.toBeNull());
        expect(Object.keys(chats.value)).toEqual([]);
    });

    it('is not there for the Feed alone, which is no first message', async () => {
        open();
        await ready();
        flush(() => {
            conversations.value = [
                {
                    id: 'conv_f',
                    campaignId: null,
                    main: true,
                    title: 'Feed',
                    updatedAt: '2026-11-13T10:00:00.000Z',
                    running: false,
                    mode: 'ask_first',
                },
            ];
        });
        expect(voiceNote()).toBeNull();
        expect(asked(fake)).toBe(false);
    });

    it('goes when the preferences are saved elsewhere in the session', async () => {
        open();
        await ready();
        sent();
        await waitFor(() => expect(voiceNote()).not.toBeNull());
        flush(() => {
            voiceKnown.value = 'some';
        });
        expect(voiceNote()).toBeNull();
    });

    it('comes once a message was sent and neither preference is set, in these words', async () => {
        open();
        await ready();
        sent();
        await waitFor(() => expect(voiceNote()).not.toBeNull());
        const note = voiceNote()!;
        expect(note.querySelector('strong')!.textContent).toBe('Jason writes in your name.');
        expect(note.textContent).toContain('Tell it who you are and how you write. It is optional and it can wait.');
        within(note).getByRole('button', { name: 'Set preferences now' });
        within(note).getByRole('button', { name: 'Not now' });
        // The note about the interface is still its own note.
        expect(screen.getAllByRole('note')).toHaveLength(2);
    });

    it('is not there when either preference is set', async () => {
        open('preference.list/set');
        await ready();
        sent();
        await waitFor(() => expect(asked(fake)).toBe(true));
        await waitFor(() => expect(voiceKnown.value).toBe('some'));
        expect(voiceNote()).toBeNull();
    });

    it('is not there when the read failed, and the failure shows nothing', async () => {
        open(null);
        fake.unreachable('preference.list');
        await ready();
        sent();
        await waitFor(() => expect(voiceKnown.value).toBe('failed'));
        expect(voiceNote()).toBeNull();
    });

    it('is not there in the demo, and the runtime is not asked', async () => {
        open();
        await ready();
        flush(() => {
            mode.value = 'demo';
        });
        sent();
        expect(voiceNote()).toBeNull();
        expect(asked(fake)).toBe(false);
    });

    it('closes for good with Not now, under a key of its own, and nothing is told to the runtime', async () => {
        open();
        await ready();
        sent();
        await waitFor(() => expect(voiceNote()).not.toBeNull());
        fireEvent.click(within(voiceNote()!).getByRole('button', { name: 'Not now' }));
        expect(voiceNote()).toBeNull();
        expect(voiceNoteWasClosed()).toBe(true);
        expect(localStorage.getItem(voiceNoteKey)).toBe('1');
        expect(noteWasClosed('live')).toBe(false);
        expect(fake.calls.some((each) => each.kind === 'write')).toBe(false);
    });

    it('opens Settings with Set preferences now', async () => {
        open();
        await ready();
        sent();
        await waitFor(() => expect(voiceNote()).not.toBeNull());
        fireEvent.click(within(voiceNote()!).getByRole('button', { name: 'Set preferences now' }));
        await waitFor(() => expect(route.value.screen).toBe('settings'));
    });

    it('opens Settings on the card for name and tone, whichever section was chosen before', async () => {
        chosenSection.value = 'models';
        onTestFinished(() => {
            chosenSection.value = 'appearance';
        });
        open();
        await ready();
        sent();
        await waitFor(() => expect(voiceNote()).not.toBeNull());
        fireEvent.click(within(voiceNote()!).getByRole('button', { name: 'Set preferences now' }));
        const list = await screen.findByRole('navigation', { name: 'Settings' });
        expect(within(list).getByRole('button', { name: 'Your name and tone' }).getAttribute('aria-current')).toBe(
            'true',
        );
        expect(document.querySelector('.settings')!.getAttribute('data-chosen')).toBe('voice');
    });
});
