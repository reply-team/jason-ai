import { ApiError, Unpaired, type Api } from '../api/client';
import type { ErrorEnvelope } from '../api/types';
import { fixtures, type FixtureName } from './fixtures';

type Call = { operation: string; body: object; kind: 'read' | 'write' };

/** The same JSON, whatever order its keys were written in; a key set to undefined is no key, as on the wire. */
function canonical(value: unknown): unknown {
    if (Array.isArray(value)) return value.map(canonical);
    if (value === null || typeof value !== 'object') return value;
    return Object.fromEntries(
        Object.entries(value)
            .filter(([, v]) => v !== undefined)
            .sort(([a], [b]) => (a < b ? -1 : a > b ? 1 : 0))
            .map(([k, v]) => [k, canonical(v)]),
    );
}

let watched: FakeApi | null = null;

/** The fake a test renders the app with, so the screen project's afterEach can fail the test on what it left unanswered. */
export function watch(fake: FakeApi): void {
    watched = fake;
}

/** The calls the watched fake could not answer; the fake is forgotten, ready for the next test. */
export function takeUnanswered(): { operation: string; body: object }[] {
    const unanswered = watched?.unanswered ?? [];
    watched = null;
    return unanswered;
}

/** The two reads the console makes once as it starts, for the mode strip (`console/unavailable.ts`). */
const startReads: ReadonlySet<string> = new Set(['route.list', 'plugin.list']);

/**
 * The calls to an operation a screen made beyond the console's own read of it as it starts: the first `route.list` and
 * the first `plugin.list` of a rendered console are the mode strip's, so a test about a card or a page counts the rest.
 */
export function callsBeyondStart(fake: FakeApi, operation: string): Call[] {
    const all = fake.calls.filter((each) => each.operation === operation);
    return startReads.has(operation) ? all.slice(1) : all;
}

/** Whether a request sent is the request a recording was made with. */
export function matches(recorded: object, sent: object): boolean {
    return JSON.stringify(canonical(recorded)) === JSON.stringify(canonical(sent));
}

/**
 * Answers an operation only with a recorded exchange whose request is the one the screen sent, and remembers what it
 * was asked. A screen test states which cases each operation may answer with; a call no case was recorded for fails
 * the test, even when the screen catches the error, so no screen quietly asks more than its test allows.
 */
export class FakeApi implements Api {
    readonly calls: Call[] = [];
    /** The calls nothing queued was recorded for; the screen project's afterEach fails the test on any. */
    readonly unanswered: Call[] = [];
    private readonly answers = new Map<string, FixtureName[]>();
    private readonly held = new Map<string, { when: (body: object) => boolean; until: Promise<void> }>();
    private readonly gone = new Map<string, (body: object) => boolean>();
    private readonly recorded = new Map<string, FixtureName | ((body: object) => FixtureName | undefined)>();
    private readonly fallbacks = new Map<string, (body: object) => FixtureName | undefined>();
    private readonly withheld = new Map<string, string>();

    /**
     * The paired person the client puts on every write, as the recordings were made with. The console reads the routes
     * and the plugins when it starts, for the mode strip (`console/unavailable.ts`); a test that says nothing of them is
     * answered as an installation with no route and no plugin, which says nothing there. It reads the daily limits of
     * launches for Needs you, answered with nothing held.
     */
    constructor(private readonly actorId = 'ada') {
        this.otherwise('route.list', () => 'route.list/empty');
        this.otherwise('plugin.list', () => 'plugin.list/none');
        // Needs you reads the daily limits of launches beside what waits, and draws its line only while items are held;
        // a test that says nothing of them is answered with nothing held.
        this.otherwise('launches.list', () => 'launches.list/lifted');
    }

    /**
     * The cases an operation may answer with. A call takes the first whose recorded request it equals; when several
     * equal it, each call takes the next and the last repeats.
     */
    answer(operation: string, ...cases: FixtureName[]): this {
        this.answers.set(operation, cases);
        return this;
    }

    /**
     * Answers every request to an operation with one recorded exchange's response, whatever the request: for a screen
     * that asks a window of its own, which no recording was made for. The request the screen sent is read with `sent`.
     * A function that names no exchange for a request leaves it to the cases `answer` offers.
     */
    answerAnyRequest(operation: string, name: FixtureName | ((body: object) => FixtureName | undefined)): this {
        this.recorded.set(operation, name);
        return this;
    }

    /**
     * Answers every request to an operation with one recorded exchange's response less one member, wherever it stands in
     * it: the answer of a runtime from before that member, which a stranger's installation may still run. A member is
     * only ever taken away, so the answer stays one the runtime gave, as an older one gave it.
     */
    answerWithout(operation: string, name: FixtureName, member: string): this {
        this.recorded.set(operation, name);
        this.withheld.set(operation, member);
        return this;
    }

    /**
     * Answers a request to an operation that nothing else the test said answers: no recorded exchange named for every
     * request, and no case offered that fits it. For reads a screen makes beside the ones a test is about.
     */
    otherwise(operation: string, name: (body: object) => FixtureName | undefined): this {
        this.fallbacks.set(operation, name);
        return this;
    }

    /** Whether the test has said which cases an operation may answer with. */
    offers(operation: string): boolean {
        return this.answers.has(operation);
    }

    /**
     * Holds the answers to an operation — those whose request matches, when a test says which — until the release it
     * returns is called: what a screen shows while it waits. A call not held takes its case first.
     */
    hold(operation: string, when: (body: object) => boolean = () => true): () => void {
        let release = () => {};
        this.held.set(operation, { when, until: new Promise<void>((resolve) => (release = resolve)) });
        return () => {
            this.held.delete(operation);
            release();
        };
    }

    /**
     * Makes an operation unreachable — for the calls whose request matches, when a test says which — until the returned
     * function is called: the runtime does not answer at all, and the call fails as the browser's fetch does when
     * nothing is listening. There is no exchange to record for it.
     */
    unreachable(operation: string, when: (body: object) => boolean = () => true): () => void {
        this.gone.set(operation, when);
        return () => this.gone.delete(operation);
    }

    async call<T>(operation: string, given: object = {}, kind: 'read' | 'write' = 'read'): Promise<T> {
        const call = { operation, body: given, kind };
        this.calls.push(call);
        if (this.gone.get(operation)?.(given)) throw new TypeError('Failed to fetch');
        const body = kind === 'write' ? { ...given, actor: { type: 'human', id: this.actorId } } : given;
        const held = this.held.get(operation);
        if (held?.when(given)) await held.until;
        const queue = this.answers.get(operation) ?? [];
        const chosen = this.recorded.get(operation);
        const name =
            (typeof chosen === 'function' ? chosen(given) : chosen) ??
            this.take(queue, body) ??
            this.fallbacks.get(operation)?.(given);
        if (!name) {
            this.unanswered.push(call);
            throw new Error(
                `FakeApi: nothing recorded for ${operation} ${JSON.stringify(body)}; on offer: ${queue.join(', ') || 'none'}`,
            );
        }
        const exchange = fixtures[name];
        if (exchange.status === 401) throw new Unpaired();
        if (exchange.status >= 400) {
            const { error } = exchange.response as ErrorEnvelope;
            throw new ApiError(error.code, error.message, error.retryable, exchange.status, error.details);
        }
        const member = this.withheld.get(operation);
        return (member === undefined ? exchange.response : without(structuredClone(exchange.response), member)) as T;
    }

    /** The request a screen sent to an operation, as the screen gave it: without the actor the client adds. */
    sent(operation: string): object | undefined {
        return this.calls.filter((c) => c.operation === operation).at(-1)?.body;
    }

    /** The first queued case recorded with this request; taken from the queue unless it is the last such case. */
    private take(queue: FixtureName[], body: object): FixtureName | undefined {
        const fitting = queue.filter((name) => matches(fixtures[name].request as object, body));
        const name = fitting[0];
        if (name && fitting.length > 1) queue.splice(queue.indexOf(name), 1);
        return name;
    }
}

/** A copy's every object, at any depth, without `member`. */
function without(value: unknown, member: string): unknown {
    if (Array.isArray(value)) return value.map((each) => without(each, member));
    if (value === null || typeof value !== 'object') return value;
    return Object.fromEntries(
        Object.entries(value)
            .filter(([key]) => key !== member)
            .map(([key, each]) => [key, without(each, member)]),
    );
}
