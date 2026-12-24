import { describe, expect, it } from 'vitest';
import { shown, type Shown } from './feedback-model';

describe('what the Feedback switch shows of a stored level', () => {
    const cases: [string, unknown, Shown][] = [
        ['a level never set, which the agent reads as suggest', null, { on: true }],
        ['suggest', { level: 'suggest' }, { on: true }],
        ['off', { level: 'off' }, { on: false }],
        ['a word this page does not know, named as it is', { level: 'collect' }, { unknown: 'collect' }],
        ['a level that is not a word', { level: 5 }, { unknown: '{"level":5}' }],
        ['a value that is not an object', ['off'], { unknown: '["off"]' }],
    ];

    // Catches a stored level the page does not know drawn as on or off: the switch would show a guess as what is set.
    it.each(cases)('%s', (_, value, expected) => {
        expect(shown(value)).toEqual(expected);
    });
});
