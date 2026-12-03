export const feedbackKey = 'feedback.level';

/**
 * What the switch shows of a stored value: on for `suggest` and for none set, which the agent reads as `suggest`; off for
 * `off`; any other word as it is, never as on or off.
 */
export type Shown = { on: boolean } | { unknown: string };

export function shown(value: unknown): Shown {
    if (value === null || value === undefined) return { on: true };
    const level =
        typeof value === 'object' && !Array.isArray(value) ? (value as Record<string, unknown>)['level'] : undefined;
    if (level === 'suggest') return { on: true };
    if (level === 'off') return { on: false };
    return { unknown: typeof level === 'string' ? level : JSON.stringify(value) };
}
