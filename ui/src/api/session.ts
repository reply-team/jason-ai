import { computed, signal } from '@preact/signals-react';
import { windowDesktop } from '../platform/window-desktop';
import type { UiSession } from './types';

const key = 'jason.ui.session';

/** The address of a pairing link that names no item, as the runtime writes it: it pairs the page and shows nothing. */
const bareLink = '#/attention';

type Stored = Pick<UiSession, 'token' | 'token_id' | 'actor_id' | 'instance_id'>;

/** The pairing this browser holds: in localStorage for the runtime's origin, read on load, cleared on a 401. */
export class Session {
    readonly token = signal<string | null>(null);
    readonly tokenId = signal<string | null>(null);
    readonly actorId = signal<string | null>(null);
    readonly instanceId = signal<string | null>(null);
    readonly paired = computed(() => this.token.value !== null);
    /** The pairing a link opened in this page began, over once the door answered it. */
    pairing: Promise<void> = Promise.resolve();

    /**
     * Reads the stored pairing; then, when the link carries a ticket, trades it at the door, wipes it from the address
     * bar, and ends the token this browser held before, so a browser opened again is paired once.
     */
    async bootstrap(): Promise<void> {
        this.restore();
        const { ticket, hash } = splitTicket(location.hash);
        if (ticket) {
            history.replaceState(null, '', location.pathname + location.search + hash);
            await this.pair(ticket);
        }
    }

    /**
     * Pairs the page already drawn when a link is opened in it. Such a link differs from the page's address after the #
     * alone, so the page is not loaded again and only its address changes: the desktop's Reload and a runtime restarted
     * on the same port open one so. An address with no ticket is the page's own and is left alone. A link that names no
     * item puts back the address it replaced, so the page stays where it was, with what is typed in it. The router hears of
     * the link too, before this in a browser, and leaves an address that carries a ticket alone; one that names an item is
     * told by `moved`, once the ticket is out of it. Answers the way to stop.
     */
    follow(moved: () => void): () => void {
        const arrived = (event: HashChangeEvent) => {
            const { ticket, hash } = splitTicket(location.hash);
            if (!ticket) return;
            // The runtime may be gone again by now: the page keeps what it has, as when the ticket is refused.
            this.pairing = this.bootstrap().catch(() => undefined);
            if (hash !== bareLink) return moved();
            const before = splitTicket(new URL(event.oldURL).hash).hash;
            history.replaceState(null, '', location.pathname + location.search + before);
        };
        addEventListener('hashchange', arrived);
        return () => removeEventListener('hashchange', arrived);
    }

    async pair(ticket: string): Promise<void> {
        const response = await fetch('/ui/session', {
            method: 'POST',
            headers: { 'content-type': 'application/json' },
            body: JSON.stringify({ ticket }),
        });
        if (!response.ok) return;
        const session = (await response.json()) as UiSession;
        // Read only now: another link may have paired the page while the door answered this one.
        const previous = this.tokenId.value;
        this.store(session);
        tellDesktop(session.token_id);
        if (previous && previous !== session.token_id) await revoke(previous, session.token);
    }

    clear(): void {
        try {
            localStorage.removeItem(key);
        } catch {
            // Storage may be unavailable; the signals are what the page reads.
        }
        this.token.value = null;
        this.tokenId.value = null;
        this.actorId.value = null;
        this.instanceId.value = null;
    }

    private restore(): void {
        try {
            const raw = localStorage.getItem(key);
            if (raw) this.apply(JSON.parse(raw) as Stored);
        } catch {
            // Unreadable storage is "not paired".
        }
    }

    private store(session: UiSession): void {
        const stored: Stored = {
            token: session.token,
            token_id: session.token_id,
            actor_id: session.actor_id,
            instance_id: session.instance_id,
        };
        try {
            localStorage.setItem(key, JSON.stringify(stored));
        } catch {
            // Then the pairing lasts for this page load only.
        }
        this.apply(stored);
    }

    private apply(stored: Stored): void {
        this.token.value = stored.token;
        this.tokenId.value = stored.token_id;
        this.actorId.value = stored.actor_id;
        this.instanceId.value = stored.instance_id;
    }
}

/**
 * In the desktop, the id of the token this page now holds, never the token: the desktop's window keeps its storage in
 * memory, so the desktop ends the token its window held before. A desktop without the member, or one that refuses it,
 * changes nothing here.
 */
function tellDesktop(tokenId: string): void {
    const desktop = windowDesktop();
    try {
        void desktop?.pairing?.paired?.(tokenId)?.catch(() => undefined);
    } catch {
        // An older desktop: the token it held stays listed until it is revoked.
    }
}

/** The old token of a browser paired again, ended with the new one. A refusal leaves a stray row in `jason ui tokens`, nothing more. */
async function revoke(tokenId: string, token: string): Promise<void> {
    try {
        await fetch('/v1/ui.revoke', {
            method: 'POST',
            headers: { 'content-type': 'application/json', authorization: `Bearer ${token}` },
            body: JSON.stringify({ token_id: tokenId }),
        });
    } catch {
        // Unreachable: the old token stays listed until jason ui revoke.
    }
}

/** `#/attention/approvals/apr_1?t=TICKET` → the ticket and the hash without it. */
export function splitTicket(hash: string): { ticket: string | null; hash: string } {
    const at = hash.indexOf('?');
    if (at < 0) return { ticket: null, hash };
    const query = new URLSearchParams(hash.slice(at + 1));
    const ticket = query.get('t');
    // An address of the page's own stays as it is written: read and written again, a space in it changes its spelling.
    if (!ticket) return { ticket: null, hash };
    query.delete('t');
    const rest = query.toString();
    return { ticket, hash: hash.slice(0, at) + (rest ? '?' + rest : '') };
}

export const session = new Session();
