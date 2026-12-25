import { cleanup, fireEvent, screen, waitFor, within } from '@testing-library/react';
import { afterEach, describe, expect, it } from 'vitest';
import { en } from '../../locale/en';
import { mode } from '../../platform/mode';
import { route } from '../../router';
import { FakeApi } from '../../test/fake-api';
import type { FixtureName } from '../../test/fixtures';
import { renderApp } from '../../test/render-app';

// The Feedback section of Settings: one switch for the named preference feedback.level, read with preference.list and
// written with preference.set as the paired person. The recordings that set it were made by Marta. Its words are read
// from the locale table, so changing them is one edit there.

// The page is taken down before the mode goes back to Live, or it would read the preferences again as Live.
afterEach(() => {
    cleanup();
    mode.value = 'live';
});

async function settings(fake: FakeApi) {
    renderApp(fake);
    route.value = { screen: 'settings' };
    await screen.findByRole('heading', { name: 'Feedback', level: 2 });
}

const section = () => screen.getByRole('heading', { name: 'Feedback', level: 2 }).closest<HTMLElement>('section')!;
const toggle = () => within(section()).getByRole('switch', { name: 'Suggest feedback' }) as HTMLButtonElement;
const words = (element: Element) => (element.textContent ?? '').replace(/\s+/g, ' ').trim();
const writes = (fake: FakeApi) => fake.calls.filter((call) => call.kind === 'write');

describe('Feedback in Settings', () => {
    // Catches a level read the wrong way round, an unset level shown as off when the agent reads it as suggest, and a
    // section that writes on its own.
    it.each<[FixtureName, string, string]>([
        ['preference.list/none', 'true', 'on'],
        ['preference.list/feedback-level-suggest', 'true', 'on'],
        ['preference.list/feedback-level-off', 'false', 'off'],
    ])('reads %s and shows the switch as aria-checked %s, %s', async (list, checked, shown) => {
        const fake = new FakeApi('Marta').answer('preference.list', list);
        await settings(fake);
        await waitFor(() => expect(toggle().getAttribute('aria-checked')).toBe(checked));
        expect(words(toggle())).toBe(shown);
        expect(toggle().disabled).toBe(false);
        expect(words(section())).toContain(en['feedback.settings.lead']);
        expect(writes(fake)).toEqual([]);
    });

    // Catches a press that writes the wrong level, an unset, a reason or a second write, a switch drawn as moved before
    // the runtime answered, and one that does not follow the answer.
    it('turns suggestions off and back on as the paired person, one write a press, inert while it saves', async () => {
        const fake = new FakeApi('Marta')
            .answer('preference.list', 'preference.list/none')
            .answer('preference.set', 'preference.set/feedback-level-off', 'preference.set/feedback-level-suggest');
        await settings(fake);
        await waitFor(() => expect(toggle().getAttribute('aria-checked')).toBe('true'));

        const release = fake.hold('preference.set');
        fireEvent.click(toggle());
        await waitFor(() => expect(writes(fake)).toHaveLength(1));
        expect(fake.sent('preference.set')).toEqual({ key: 'feedback.level', value: { level: 'off' } });
        expect(toggle().getAttribute('aria-checked')).toBe('true');
        expect(toggle().disabled).toBe(true);
        fireEvent.click(toggle());
        expect(writes(fake)).toHaveLength(1);
        release();
        await waitFor(() => expect(toggle().getAttribute('aria-checked')).toBe('false'));
        expect(words(toggle())).toBe('off');
        expect(toggle().disabled).toBe(false);

        fireEvent.click(toggle());
        await waitFor(() => expect(toggle().getAttribute('aria-checked')).toBe('true'));
        expect(fake.sent('preference.set')).toEqual({ key: 'feedback.level', value: { level: 'suggest' } });
        expect(writes(fake).map((call) => call.operation)).toEqual(['preference.set', 'preference.set']);
        expect(fake.calls.some((call) => call.operation === 'preference.unset')).toBe(false);
    });

    // Catches a failed write the section never mentions, or a switch left showing the level that was not saved. The
    // stand-in is a runtime that does not answer: the real one accepts every write this page can send, so no refusal of
    // one can be recorded.
    it('says a change that did not go through, and the switch stays at what the runtime holds', async () => {
        const fake = new FakeApi('Marta').answer('preference.list', 'preference.list/feedback-level-off');
        await settings(fake);
        await waitFor(() => expect(toggle().getAttribute('aria-checked')).toBe('false'));

        fake.unreachable('preference.set');
        fireEvent.click(toggle());

        const alert = await within(section()).findByRole('alert');
        expect(words(alert)).toBe(en['feedback.settings.refused']);
        expect(fake.sent('preference.set')).toEqual({ key: 'feedback.level', value: { level: 'suggest' } });
        expect(toggle().getAttribute('aria-checked')).toBe('false');
        expect(toggle().disabled).toBe(false);
    });

    // Catches a guess drawn as the level when it could not be read.
    it('says so when the level cannot be read, and draws no switch', async () => {
        const fake = new FakeApi('Marta');
        fake.unreachable('preference.list');
        await settings(fake);
        await within(section()).findByText(en['feedback.settings.unreadable']);
        expect(within(section()).queryByRole('switch')).toBeNull();
    });

    // Catches a Feedback section in the Demo, which has no installation's preferences to show or set, and a read of them.
    it('is not in the Demo, whose Settings ask the runtime nothing for it', async () => {
        mode.value = 'demo';
        const fake = new FakeApi();
        renderApp(fake);
        route.value = { screen: 'settings' };
        await screen.findByRole('heading', { name: 'Settings', level: 1 });
        expect(screen.queryByRole('heading', { name: 'Feedback', level: 2 })).toBeNull();
        expect(document.querySelector('[data-section="feedback"]')).toBeNull();
        expect(fake.calls.map((call) => call.operation)).toEqual(['system.info']);
    });
});
