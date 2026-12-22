import { act, cleanup, fireEvent, screen, waitFor, within } from '@testing-library/react';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { FakeApi } from '../../test/fake-api';
import { fixtures } from '../../test/fixtures';
import { renderApp } from '../../test/render-app';
import { route } from '../../router';
import { stubDesktop } from '../../test/desktop';
import { routeCounts } from './route-counts';

function systemFake(ui: 'with-ui' | 'without-ui' = 'with-ui', tokens: 'two' | 'aged' = 'two') {
    const fake = new FakeApi()
        .answer('approval.list', 'approval.list/empty')
        .answer('decision.list', 'decision.list/empty')
        .answer('plugin.list', 'plugin.list/none')
        .answer('route.list', 'route.list/empty')
        .answer('ui.tokens', `ui.tokens/${tokens}`);
    const rendered = renderApp(fake);
    fake.answer('system.info', `system.info/${ui}`);
    route.value = { screen: 'system' };
    return { fake, rendered };
}

describe('route counts', () => {
    it('says how many go by channel only when some do', () => {
        const counts = { global_override_count: 1, campaign_route_count: 3 };
        expect(routeCounts(counts)).toBe('1 global · 3 per agent');
        expect(routeCounts({ ...counts, channel_route_count: 0 })).toBe('1 global · 3 per agent');
        expect(routeCounts({ ...counts, channel_route_count: 2 })).toBe(
            '1 global · 3 per agent · 2 of them by channel',
        );
    });
});

describe('System', () => {
    it('shows the recorded route counts without a channel clause when none go by channel', async () => {
        systemFake();
        const routes = fixtures['system.info/with-ui'].response.routes;
        await waitFor(() => expect(screen.getByText('This UI')).toBeTruthy());
        expect(routes.channel_route_count).toBe(0);
        expect(screen.getByText('0 global · 0 per agent')).toBeTruthy();
        expect(screen.queryByText(/by channel/)).toBeNull();
    });

    it('shows the runtime, the port, the dispatcher and this UI', async () => {
        systemFake();
        const info = fixtures['system.info/with-ui'].response;
        await waitFor(() => expect(screen.getByText('This UI')).toBeTruthy());
        expect(screen.getByText(new RegExp(`127\\.0\\.0\\.1:${info.listening!.port}`))).toBeTruthy();
        expect(screen.getByText(info.ui!.version!, { exact: false })).toBeTruthy();
        expect(screen.getByText(/matches the runtime/)).toBeTruthy();
        expect(screen.queryByText(/Autostart/)).toBeNull();
    });

    it('says the runtime is not answering once a read cannot reach it, and running again once one can', async () => {
        const { fake } = systemFake();
        const refresh = () => screen.getByTitle('Refresh') as HTMLButtonElement;
        await waitFor(() => expect(screen.getByText('This UI')).toBeTruthy());
        const badge = () => screen.getByRole('heading', { name: /^Runtime/ }).querySelector<HTMLElement>('.badge')!;
        await waitFor(() => expect(badge().textContent).toBe('running'));
        const back = fake.unreachable('system.info');
        fireEvent.click(refresh());
        await waitFor(() => expect(badge().textContent).toBe('not answering'));
        expect(badge().classList).not.toContain('success');
        back();
        await waitFor(() => expect(refresh().disabled).toBe(false));
        fireEvent.click(refresh());
        await waitFor(() => expect(badge().textContent).toBe('running'));
        await waitFor(() => expect(refresh().disabled).toBe(false));
    });

    it('the refresh button is held until the read answers, however long that takes', async () => {
        const { fake } = systemFake();
        await waitFor(() => expect(screen.getByText('This UI')).toBeTruthy());
        const refresh = screen.getByTitle('Refresh') as HTMLButtonElement;
        // Only timers are faked: the button turns for at least half a second, and this read takes longer.
        vi.useFakeTimers({ toFake: ['setTimeout'] });
        try {
            const release = fake.hold('system.info');
            await act(async () => {
                fireEvent.click(refresh);
                await vi.advanceTimersByTimeAsync(600);
            });
            expect(refresh.disabled).toBe(true);

            await act(async () => {
                release();
                await vi.advanceTimersByTimeAsync(0);
            });
            expect(refresh.disabled).toBe(false);
        } finally {
            vi.useRealTimers();
        }
    });

    it('lists paired browsers, keeps this one, and revokes another with the recorded request', async () => {
        const { fake } = systemFake();
        await waitFor(() => expect(screen.getByText('Paired browsers')).toBeTruthy());
        const rows = screen.getAllByRole('row').filter((r) => within(r).queryByRole('button', { name: 'Revoke' }));
        expect(rows.length).toBe(2);
        const mine = rows.find((r) => r.textContent?.includes('this browser'))!;
        expect((within(mine).getByRole('button', { name: 'Revoke' }) as HTMLButtonElement).disabled).toBe(true);
        const other = rows.find((r) => !r.textContent?.includes('this browser'))!;
        fake.answer('ui.revoke', 'ui.revoke/one');
        fireEvent.click(within(other).getByRole('button', { name: 'Revoke' }));
        await waitFor(() => expect(fake.sent('ui.revoke')).toEqual(fixtures['ui.revoke/one'].request));
        await waitFor(() => expect(fake.calls.filter((c) => c.operation === 'ui.tokens').length).toBe(2));
    });

    it('lists the browsers used most recently first, dims the ones unused for a month, and revokes all but this one', async () => {
        // The recording was made at 09:00 UTC on 16 October; how long ago a browser was used is read off the clock.
        vi.useFakeTimers({ toFake: ['Date'] });
        vi.setSystemTime(new Date('2026-10-16T09:00:00Z'));
        try {
            const { fake } = systemFake('with-ui', 'aged');
            await waitFor(() => expect(screen.getAllByRole('button', { name: 'Revoke' }).length).toBe(3));
            const rows = screen.getAllByRole('row').filter((r) => within(r).queryByRole('button', { name: 'Revoke' }));
            expect(rows.map((r) => r.textContent?.includes('this browser'))).toEqual([true, false, false]);
            expect(rows.map((r) => r.classList.contains('stale'))).toEqual([false, false, true]);
            expect(rows[2]!.textContent).toContain('not used for a month');

            fake.answer('ui.revoke', 'ui.revoke/stale', 'ui.revoke/never-used');
            fireEvent.click(screen.getByRole('button', { name: 'Revoke all other browsers' }));
            await waitFor(() => expect(fake.calls.filter((c) => c.operation === 'ui.revoke')).toHaveLength(2));
            const others = fixtures['ui.tokens/aged'].response.items.map((t) => t.id).filter((id) => id !== 'uit_1');
            expect(fake.calls.filter((c) => c.operation === 'ui.revoke').map((c) => c.body)).toEqual(
                expect.arrayContaining(others.map((id) => ({ token_id: id }))),
            );
            await waitFor(() => expect(fake.calls.filter((c) => c.operation === 'ui.tokens').length).toBe(2));
        } finally {
            vi.useRealTimers();
        }
    });

    it('says when no UI module is reported', async () => {
        systemFake('without-ui');
        await waitFor(() => expect(screen.getByText(/not reported/)).toBeTruthy());
    });
});

describe('System, the update sentence', () => {
    const update = {
        available: true,
        version: '9.9.9',
        checked_at: '2026-01-01T00:00:00Z',
        release_notes_url: null,
    };
    const recorded = fixtures['system.info/with-ui'].response as { update?: unknown };
    afterEach(() => {
        recorded.update = null;
        delete window.jasonDesktop;
    });

    it('in a browser names the terminal command, as before', async () => {
        recorded.update = update;
        systemFake();
        await waitFor(() => expect(screen.getByText(/Jason 9\.9\.9 is available/)).toBeTruthy());
        expect(screen.getByText(/jason update apply/)).toBeTruthy();
    });

    it("in the desktop names the desktop's own update, by its menu item, and by its key where the desktop says the item can act", async () => {
        for (const key of ['Ctrl+Shift+D', 'Cmd+Shift+D', null]) {
            recorded.update = update;
            window.jasonDesktop = { platform: 'linux', updates: { key: async () => key } } as unknown as NonNullable<
                typeof window.jasonDesktop
            >;
            systemFake();
            await waitFor(() => expect(screen.getByText(/Jason 9\.9\.9 is available/)).toBeTruthy());
            expect(screen.getByText(/Check for Updates…/)).toBeTruthy();
            expect(screen.getByText(/updates itself and the jason it carries/)).toBeTruthy();
            expect(screen.queryByText(/jason update apply/)).toBeNull();
            if (key === null) {
                // Updates Come to an Installed Build, or Through the Package: the key would do nothing, so none is named.
                await act(async () => undefined);
                expect(screen.queryByText(/or press/)).toBeNull();
            } else {
                await waitFor(() =>
                    expect(screen.getByText(new RegExp(`or press ${key.replace(/\+/g, '\\+')}\\.`))).toBeTruthy(),
                );
            }
            cleanup();
        }
        // A desktop from before the key says nothing of it, and the notice names none.
        recorded.update = update;
        window.jasonDesktop = { platform: 'linux' } as NonNullable<typeof window.jasonDesktop>;
        systemFake();
        await waitFor(() => expect(screen.getByText(/Jason 9\.9\.9 is available/)).toBeTruthy());
        await act(async () => undefined);
        expect(screen.queryByText(/or press/)).toBeNull();
    });

    it("in the deb's window names the system's update, which brings it, and never Check for Updates, which the deb has no item for", async () => {
        // The deb's item, as its menu shows it: the package's, or its restart once the system installed a new version.
        for (const label of [
            'Updates Come Through the Package',
            'Restart Jason and Its Runtime to Finish the Update to 9.9.9',
        ]) {
            recorded.update = update;
            const item = async () => ({
                version: '9.9.8',
                item: { label, enabled: label !== 'Updates Come Through the Package' },
                said: null,
            });
            window.jasonDesktop = {
                platform: 'linux',
                updates: { key: async () => null, item },
            } as unknown as NonNullable<typeof window.jasonDesktop>;
            systemFake();
            await waitFor(() =>
                expect(screen.getByText(/Your system updates Jason Desktop and the jason it carries/)).toBeTruthy(),
            );
            expect(screen.getByText(/Software Updater/)).toBeTruthy();
            expect(screen.getByText('sudo apt update && sudo apt upgrade')).toBeTruthy();
            expect(screen.queryByText(/Check for Updates/)).toBeNull();
            expect(screen.queryByText(/updates itself/)).toBeNull();
            cleanup();
        }
        // Until the item answers, neither sentence: drawing the updater's first would name Check for Updates on the deb.
        recorded.update = update;
        const unanswered = () => new Promise(() => undefined);
        window.jasonDesktop = {
            platform: 'linux',
            updates: { key: async () => null, item: unanswered },
        } as unknown as NonNullable<typeof window.jasonDesktop>;
        systemFake();
        await waitFor(() => expect(screen.getByText(/Jason 9\.9\.9 is available/)).toBeTruthy());
        await act(async () => undefined);
        expect(screen.queryByText(/Check for Updates/)).toBeNull();
        expect(screen.queryByText(/Your system updates/)).toBeNull();
        cleanup();
        // A desktop whose item is its own updater's keeps the sentence above.
        recorded.update = update;
        const own = async () => ({
            version: '9.9.8',
            item: { label: 'Check for Updates…', enabled: true },
            said: null,
        });
        window.jasonDesktop = {
            platform: 'linux',
            updates: { key: async () => null, item: own },
        } as unknown as NonNullable<typeof window.jasonDesktop>;
        systemFake();
        await waitFor(() => expect(screen.getByText(/Jason 9\.9\.9 is available/)).toBeTruthy());
        await act(async () => undefined);
        expect(screen.getByText(/Check for Updates…/)).toBeTruthy();
        expect(screen.queryByText(/Software Updater/)).toBeNull();
    });
});

describe('System, Full access with no standing choice', () => {
    afterEach(() => {
        delete window.jasonDesktop;
    });

    it('in the desktop shows no Always and no take-back, even from a desktop that still says Always stands', async () => {
        const desktop = stubDesktop();
        // A desktop of an earlier version kept Always on this computer, new chats included, and says so when asked.
        const always = { givenAt: '2026-11-11T09:00:00.000Z', newChats: true };
        const asked: string[] = [];
        Object.assign(desktop, {
            fullAccess: {
                standing: () => (asked.push('standing'), Promise.resolve(always)),
                takeBack: () => (asked.push('takeBack'), Promise.resolve(null)),
                onChanged: () => (asked.push('onChanged'), () => undefined),
            },
        });
        window.jasonDesktop = desktop;
        systemFake();
        await waitFor(() => expect(screen.getByText('This UI')).toBeTruthy());
        await act(() => new Promise((resolve) => setTimeout(resolve, 100)));
        expect(screen.queryByRole('heading', { name: 'Full access' })).toBeNull();
        expect(screen.queryByRole('button', { name: 'Ask each time again' })).toBeNull();
        expect(screen.queryByText(/enter Full access without asking/)).toBeNull();
        expect(screen.queryByText('New chats start in Full access.')).toBeNull();
        expect(screen.queryByText('Full access asks you each time a chat enters it.')).toBeNull();
        expect(asked).toEqual([]);
    });
});

describe('System: the send modes in force', () => {
    it('says the mode each kind of person goes under for the installation, and where it comes from', async () => {
        systemFake();
        const modes = fixtures['system.info/with-ui'].response.send_modes;
        expect(modes.cold).toEqual({ mode: 'every_message', source: 'default' });
        const card = (await screen.findByRole('heading', { name: 'Send modes' })).closest('section')!;
        expect(within(card).getByText('To people who have not replied yet').nextElementSibling?.textContent).toBe(
            'Every message waits for you · the default, since nothing is chosen',
        );
        expect(within(card).getByText('To people who have replied').nextElementSibling?.textContent).toBe(
            'Every message waits for you · the default, since nothing is chosen',
        );
    });
});
