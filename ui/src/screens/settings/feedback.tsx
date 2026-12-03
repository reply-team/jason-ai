import { useEffect, useState } from 'react';
import { ApiError, Unpaired } from '../../api/client';
import { useApi } from '../../api/context';
import { t } from '../../platform/i18n';
import { mode } from '../../platform/mode';
import { readPreferences, valueOf, type PreferenceItem, type PreferenceSetRequest } from './voice-model';

export const feedbackKey = 'feedback.level';

/**
 * What the switch shows of a stored value: on for `suggest` and for none set, which the agent reads as `suggest`; off for
 * `off`; any other word as it is, never as on or off.
 */
type Shown = { on: boolean } | { unknown: string };

function shown(value: unknown): Shown {
    if (value === null || value === undefined) return { on: true };
    const level =
        typeof value === 'object' && !Array.isArray(value) ? (value as Record<string, unknown>)['level'] : undefined;
    if (level === 'suggest') return { on: true };
    if (level === 'off') return { on: false };
    return { unknown: typeof level === 'string' ? level : JSON.stringify(value) };
}

/**
 * "Feedback" in Settings: whether the person's agent may offer to send their feedback on Jason to the team that makes it,
 * the named preference `feedback.level`, as one switch. A press writes the other level at once as the paired person,
 * never an unset, and the switch shows what the runtime answered; while it waits the switch is inert and still shows what
 * the runtime holds, and a refusal is said in the section. A level this page does not know is said as it is, with no
 * switch. Live only: the Demo says where it is set and reads nothing, as "How messages go" does.
 */
export function FeedbackSection() {
    const api = useApi();
    const demo = mode.value === 'demo';
    const [read, setRead] = useState<'reading' | 'ready' | 'unreadable'>('reading');
    const [held, setHeld] = useState<Shown>({ on: true });
    const [busy, setBusy] = useState(false);
    const [refused, setRefused] = useState<string | null>(null);

    useEffect(() => {
        if (demo) return;
        let current = true;
        readPreferences(api).then(
            (items) => {
                if (!current) return;
                setHeld(shown(valueOf(items, feedbackKey)));
                setRead('ready');
            },
            () => current && setRead('unreadable'),
        );
        return () => {
            current = false;
        };
    }, [api, demo]);

    async function flip(level: 'off' | 'suggest') {
        setBusy(true);
        setRefused(null);
        try {
            const answer = await api.call<PreferenceItem>(
                'preference.set',
                { key: feedbackKey, value: { level } } satisfies PreferenceSetRequest,
                'write',
            );
            setHeld(shown(answer.value));
        } catch (error) {
            if (!(error instanceof Unpaired))
                setRefused(error instanceof ApiError ? error.message : t('feedback.refused'));
        } finally {
            setBusy(false);
        }
    }

    return (
        <section data-section="feedback" aria-labelledby="settings-feedback-heading">
            <h2 id="settings-feedback-heading">{t('feedback.heading')}</h2>
            {demo && <p className="muted">{t('feedback.demo')}</p>}
            {!demo && read === 'reading' && <p className="muted">{t('feedback.reading')}</p>}
            {!demo && read === 'unreadable' && <p className="voice-problem">{t('feedback.unreadable')}</p>}
            {!demo && read === 'ready' && 'unknown' in held && (
                <p className="muted">{t('feedback.unknown', { level: held.unknown })}</p>
            )}
            {!demo && read === 'ready' && 'on' in held && (
                <p className="feedback-switch">
                    <span id="settings-feedback-switch">{t('feedback.switch')}</span>{' '}
                    <button
                        type="button"
                        role="switch"
                        aria-checked={held.on}
                        aria-labelledby="settings-feedback-switch"
                        className={`badge switch ${held.on ? 'success' : ''}`}
                        disabled={busy}
                        onClick={() => void flip(held.on ? 'off' : 'suggest')}
                    >
                        {held.on ? t('feedback.on') : t('feedback.off')}
                    </button>
                </p>
            )}
            {refused && (
                <p className="hint failed" role="alert">
                    {refused}
                </p>
            )}
            <p className="hint">{t('feedback.lead')}</p>
        </section>
    );
}
