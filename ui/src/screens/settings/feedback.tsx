import { useEffect, useState } from 'react';
import { ApiError, Unpaired } from '../../api/client';
import { useApi } from '../../api/context';
import { t } from '../../platform/i18n';
import { mode } from '../../platform/mode';
import { feedbackKey, shown, type Shown } from './feedback-model';
import { readPreferences, valueOf, type PreferenceItem, type PreferenceSetRequest } from './voice-model';

/**
 * "Feedback" in Settings: whether the person's agent may offer to send their feedback on Jason to the team that makes it,
 * the named preference `feedback.level`, as one switch drawn as Notifications draws its switches. A press writes the
 * other level at once as the paired person, never an unset, and the switch shows what the runtime answered; while it
 * waits the switch is inert and still shows what the runtime holds. A refusal is said in the section in the runtime's
 * words; a write that gets no answer is said in a plain sentence, where the models show the error's own text, which
 * tells a person nothing. A level this page does not know is said as it is with no switch, where "How messages go" still
 * offers its choices: a switch shows only on or off, so it would present a guess as what is set. Live only: the Demo
 * says where it is set and reads nothing, as "How messages go" does.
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
                setRefused(error instanceof ApiError ? error.message : t('feedback.settings.refused'));
        } finally {
            setBusy(false);
        }
    }

    return (
        <section data-section="feedback" aria-labelledby="settings-feedback-heading">
            <h2 id="settings-feedback-heading">{t('feedback.settings.heading')}</h2>
            {demo && <p className="muted">{t('feedback.settings.demo')}</p>}
            {!demo && read === 'reading' && <p className="muted">{t('feedback.settings.reading')}</p>}
            {!demo && read === 'unreadable' && <p className="voice-problem">{t('feedback.settings.unreadable')}</p>}
            {!demo && read === 'ready' && 'unknown' in held && (
                <p className="muted">{t('feedback.settings.unknown', { level: held.unknown })}</p>
            )}
            {!demo && read === 'ready' && 'on' in held && (
                <p>
                    <span id="settings-feedback-switch">{t('feedback.settings.switch')}</span>{' '}
                    <button
                        type="button"
                        role="switch"
                        aria-checked={held.on}
                        aria-labelledby="settings-feedback-switch"
                        className={`badge switch ${held.on ? 'success' : ''}`}
                        disabled={busy}
                        onClick={() => void flip(held.on ? 'off' : 'suggest')}
                    >
                        {held.on ? t('feedback.settings.on') : t('feedback.settings.off')}
                    </button>
                </p>
            )}
            {refused && (
                <p className="hint failed" role="alert">
                    {refused}
                </p>
            )}
            <p className="hint">{t('feedback.settings.lead')}</p>
        </section>
    );
}
