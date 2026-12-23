import { act as flush, cleanup, fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { session } from '../api/session';
import { activatePlugins } from '../platform/plugin';
import { browserPlugins } from '../plugins';
import { parseRoute, route } from '../router';
import { PairAgain } from '../shell/pair-again';
import { setupFound, stubDesktop, stubStream } from '../test/desktop';
import { FakeApi, watch } from '../test/fake-api';
import { newChat } from './chat-model';
import { Console } from './console';
import { attention } from './needs';
import { startDraft, startMaking, startMode, startPick, startWaiting } from './start';
import { activePanel, chats, conversations, here, lines, setup, setupError } from './state';

// A pairing link opened in the page already drawn: Reload, and a runtime restarted on the same port, load an address that
// differs after its # alone, so the page is not loaded again and only hears its address change. It pairs from that, draws
// nothing afresh, and what is typed in it stays.

/** What the door answers the ticket of a new link. Made-up values. */
const door = {
    token: 'planted-second-token',
    token_id: 'uit_2',
    actor_id: 'ada',
    api_version: 'v1',
    instance_id: 'rt_1',
};

/** The tickets the door was asked with; it takes the one made for the test, and refuses any other. */
let asked: string[] = [];

/** The tokens the page ended. */
let ended: string[] = [];

async function renderIn(address = '#/chat', paired = true) {
    const desktop = stubDesktop({ ...setupFound });
    desktop.keep({ id: 'conv_1', title: 'Spring outreach' });
    // The page reads its window's object to say how it is paired again.
    window.jasonDesktop = desktop;
    const fake = new FakeApi()
        .answerAnyRequest('approval.list', 'approval.list/empty')
        .answerAnyRequest('approval.get', 'approval.get/email-message')
        .answerAnyRequest('sender.list', 'sender.list/card-message-sender')
        .answerAnyRequest('decision.list', 'decision.list/empty')
        .answerAnyRequest('preference.list', 'preference.list/set')
        .answerAnyRequest('campaign.list', 'campaign.list/screen')
        .answerAnyRequest('campaign.summary', 'campaign.summary/all')
        .answerAnyRequest('plugin.list', 'plugin.list/none')
        .answerAnyRequest('route.list', 'route.list/empty')
        .answerAnyRequest('contact.list', 'contact.list/first-page')
        .answerAnyRequest('ui.tokens', 'ui.tokens/two')
        .answerAnyRequest('system.info', 'system.info/with-ui');
    watch(fake);
    activatePlugins(browserPlugins);
    localStorage.clear();
    location.hash = address;
    route.value = parseRoute(address);
    session.clear();
    if (paired)
        localStorage.setItem(
            'jason.ui.session',
            JSON.stringify({ token: 'tok', token_id: 'uit_1', actor_id: 'ada', instance_id: 'rt_1' }),
        );
    render(<Console api={fake} desktop={desktop} stream={stubStream().stream} />);
    if (paired) await waitFor(() => expect(document.querySelector('[data-pane]')).not.toBeNull());
    else await waitFor(() => expect(screen.getByRole('heading', { name: /isn't paired/ })).toBeTruthy());
    return desktop;
}

/** The link's address reaches the page as the browser gives it: the bar changes, then the page hears of it. */
const open = (hash: string) =>
    flush(() => {
        location.hash = hash;
    });

const chatBox = () =>
    within(document.querySelector<HTMLElement>('[data-pane="chat:conv_1"]')!).getByRole<HTMLTextAreaElement>(
        'textbox',
        { name: 'Your message' },
    );

async function typeInChat(text: string): Promise<HTMLTextAreaElement> {
    await waitFor(() => expect(conversations.value.map((each) => each.id)).toContain('conv_1'));
    const list = within(document.querySelector<HTMLElement>('.side')!);
    fireEvent.click(await waitFor(() => list.getByText('Spring outreach').closest('button')!));
    await waitFor(() => expect(activePanel.value).toBe('chat:conv_1'));
    const box = await waitFor(chatBox);
    fireEvent.change(box, { target: { value: text } });
    return box;
}

beforeEach(() => {
    asked = [];
    ended = [];
    vi.stubGlobal(
        'fetch',
        vi.fn(async (url: string, init: { body: string }) => {
            if (url === '/ui/session') {
                const { ticket } = JSON.parse(init.body) as { ticket: string };
                asked.push(ticket);
                return ticket === 'new-ticket'
                    ? new Response(JSON.stringify(door), { status: 200 })
                    : new Response('{}', { status: 401 });
            }
            if (url === '/v1/ui.revoke') ended.push((JSON.parse(init.body) as { token_id: string }).token_id);
            return new Response('{}', { status: 200 });
        }),
    );
    setup.value = null;
    setupError.value = null;
    chats.value = {};
    conversations.value = [];
    lines.value = [];
    attention.loaded.value = false;
    attention.detail.value = null;
    attention.approvals.value = [];
    attention.questions.value = [];
    startDraft.value = '';
    startWaiting.value = null;
    startMaking.value = null;
    startMode.value = null;
    startPick.value = newChat('', null);
});

afterEach(() => {
    cleanup();
    vi.unstubAllGlobals();
    delete window.jasonDesktop;
});

describe('A pairing link opened in the page already drawn', () => {
    it('pairs a window that says it is not paired, and the ticket leaves the address', async () => {
        await renderIn('#/attention', false);
        open('#/attention?t=new-ticket');
        await waitFor(() => expect(document.querySelector('[data-pane="start"]')).not.toBeNull());
        expect(session.token.value).toBe(door.token);
        expect(asked).toEqual(['new-ticket']);
        expect(location.href).not.toContain('new-ticket');
        expect(screen.queryByText(/isn't paired/)).toBeNull();
    });

    it('keeps what is typed in a chat, the chat shown and the box itself, and ends the token held before', async () => {
        await renderIn();
        const box = await typeInChat('half a thought');
        open('#/attention?t=new-ticket');
        await waitFor(() => expect(session.token.value).toBe(door.token));
        await waitFor(() => expect(ended).toEqual(['uit_1']));
        expect(activePanel.value).toBe('chat:conv_1');
        expect(chatBox()).toBe(box);
        expect(box.value).toBe('half a thought');
        expect(location.hash).toBe('#/chat');
    });

    it('keeps the words typed in a chat when the window had said it is not paired, and the chat opens again from the sidebar', async () => {
        await renderIn();
        await typeInChat('half a thought');
        flush(() => session.clear());
        await waitFor(() => expect(screen.getByRole('heading', { name: /isn't paired/ })).toBeTruthy());
        open('#/attention?t=new-ticket');
        await waitFor(() => expect(activePanel.value).toBe('start'));
        await waitFor(() => expect(document.querySelector('[data-pane="start"]')).not.toBeNull());
        const list = within(document.querySelector<HTMLElement>('.side')!);
        fireEvent.click(await waitFor(() => list.getByText('Spring outreach').closest('button')!));
        await waitFor(() => expect(chatBox().value).toBe('half a thought'));
    });

    it('keeps the page shown, with what is typed on it: a link that names no item moves nothing', async () => {
        await renderIn();
        flush(() => here().dock.page({ screen: 'people', tab: 'timeline', filters: {} }));
        const search = await waitFor(() => screen.getByRole<HTMLInputElement>('searchbox'));
        fireEvent.change(search, { target: { value: 'half a na' } });
        open('#/attention?t=new-ticket');
        await waitFor(() => expect(session.token.value).toBe(door.token));
        expect(activePanel.value).toBe('page');
        expect(route.value.screen).toBe('people');
        expect(screen.getByRole('searchbox')).toBe(search);
        expect(search.value).toBe('half a na');
        expect(location.hash).toMatch(/^#\/people/);
    });

    it('goes to the item a link names, as at a load', async () => {
        await renderIn();
        open('#/attention/approvals/apr_1?t=new-ticket');
        await waitFor(() => expect(session.token.value).toBe(door.token));
        expect(location.hash).toBe('#/attention/approvals/apr_1');
        await waitFor(() => expect(activePanel.value).toBe('needs'));
    });

    it('keeps the pairing it has when the ticket is spent, which leaves the address all the same', async () => {
        await renderIn();
        open('#/attention?t=spent-ticket');
        await waitFor(() => expect(asked).toEqual(['spent-ticket']));
        expect(location.href).not.toContain('spent-ticket');
        await flush(async () => undefined);
        expect(session.token.value).toBe('tok');
        expect(ended).toEqual([]);
    });

    it.each(['#/plugins', '#/people?q=t', '#/plugins?t=', '#/chat?t='])(
        'reads no ticket in an address of its own, %s, and leaves it as it is',
        async (address) => {
            await renderIn();
            open(address);
            await waitFor(() => expect(route.value).toEqual(parseRoute(address)));
            expect(location.hash).toBe(address);
            expect(asked).toEqual([]);
            expect(session.token.value).toBe('tok');
        },
    );

    // A browser calls the router's listener first, since it was added first, and happy-dom the session's, since it
    // captures; so the router is asked here with no session listening. The order itself is the browser smoke's to hold.
    it('is never read by the router, which hears of the link before the session does', async () => {
        await renderIn('#/people?q=ada');
        const before = route.value;
        cleanup();
        const heard = new Promise((resolve) => addEventListener('hashchange', resolve, { once: true }));
        open('#/attention/approvals/apr_1?t=new-ticket');
        await heard;
        expect(route.value).toBe(before);
    });

    it('listens no more once the console is gone', async () => {
        await renderIn();
        cleanup();
        open('#/attention?t=new-ticket');
        await flush(async () => undefined);
        expect(asked).toEqual([]);
    });
});

describe('What a window that is not paired says', () => {
    it('names the key of Reload, which pairs it, and no command whose link would open elsewhere', async () => {
        await renderIn('#/attention', false);
        expect(screen.getByRole('heading', { name: "This window isn't paired" })).toBeTruthy();
        expect(screen.getByText('Press Ctrl+R, and Jason pairs it again.')).toBeTruthy();
        expect(screen.queryByText(/jason ui pair/)).toBeNull();
        // The window shows no menu bar here, so no menu is named.
        expect(screen.queryByText(/menu/)).toBeNull();
    });

    it('names the View menu on a Mac, which has one', () => {
        window.jasonDesktop = { ...stubDesktop({ ...setupFound }), platform: 'darwin' };
        render(<PairAgain />);
        expect(screen.getByText('Reload').closest('p')!.textContent).toBe(
            'Choose Reload in the View menu, or press Cmd+R, and Jason pairs it again.',
        );
    });
});
