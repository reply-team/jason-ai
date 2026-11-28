// Pure: the literal reading of one shell command. A word is read only if it is literal for its shell, made of the
// characters a shell passes on as they are, with quotes as the only change it undergoes. Anything else anywhere in the
// command makes the whole command held, with a closed reason; nothing is re-spelled, so what is read is exactly what the
// shell passes on. Auto-edit reads its six file commands this way, the turn's hook reads the places a literal command's
// words name, and "always" never covers a command that follows links; a card shows the text as written.

import { posix, win32 } from 'node:path';
import type { Platform } from './chat-permission-model.ts';

/**
 * Why a command is held rather than read. The grammar's reasons say which character or form is not literal; the others
 * say what a literal command does that the desktop will not run without a person (`heldByWhatRuns`, and the permission
 * model's own: a guarded name, a search variable, a jason of the agent's own, a folder that holds the data directory,
 * reply).
 */
export type HeldReason =
    | 'expansion'
    | 'escape'
    | 'glob'
    | 'brace'
    | 'group'
    | 'history'
    | 'comment'
    | 'tilde'
    | 'non_ascii'
    | 'control_character'
    | 'character'
    | 'operator'
    | 'background'
    | 'assignment'
    | 'here_document'
    | 'process_substitution'
    | 'quote'
    | 'array'
    | 'stop_parsing'
    | 'call_operator'
    | 'syntax'
    | 'unknown_shell'
    | 'command_prompt'
    | 'inline_code'
    | 'runner'
    | 'builtin'
    | 'servers'
    | 'directory_change'
    | 'reply'
    | 'guarded_name'
    | 'search'
    | 'local_jason'
    | 'holds_data'
    | 'link';

/** What a simple command's standard input is: nothing given, a pipe, a here-document's body, or a file. */
export type LiteralInput = 'none' | 'pipe' | 'here_document' | 'file';

/** One simple command of a literal reading. */
export interface LiteralCommand {
    /** Its resolved words, the program first: exactly what the shell passes on. */
    words: string[];
    /** The resolved targets of its redirections, each a path it reads or writes. */
    targets: string[];
    input: LiteralInput;
    /**
     * The folder it runs in when a directory change earlier in the command set one: a literal absolute path, as the
     * command spells it. Null when it runs in the turn's own folder.
     */
    cwd: string | null;
}

export type LiteralReading = { held: false; commands: LiteralCommand[] } | { held: true; reason: HeldReason };

export interface LiteralContext {
    platform: Platform;
    /**
     * What a leading `~` resolves to on POSIX: the home folder of the host's shell. Null when that is not known to be the
     * folder the rest of the judgement takes for the home folder, so a `~` is held.
     */
    home: string | null;
    /**
     * Whether a directory change to a relative literal target sets the folder too, read from the folder before it, rather
     * than leave it unknown. Only a reading for refusals takes it: what a command reaches is then known, and what is
     * held stays held.
     */
    relativeDirectories?: boolean;
    /**
     * Whether a letter outside ASCII, or a mark that joins one, is read in a single-quoted body of the Bash tool's
     * command, which the shell passes on as it is written: a reason or a name in the person's own language. Any other
     * character outside ASCII and any control character stays held there, and so does every character outside ASCII
     * elsewhere. Only the reading of what runs with no card where the hook rides the turn takes it.
     */
    lettersInSingleQuotes?: boolean;
}

const held = (reason: HeldReason): LiteralReading => ({ held: true, reason });

class Held {
    readonly reason: HeldReason;
    constructor(reason: HeldReason) {
        this.reason = reason;
    }
}

/**
 * Reads one tool input's command: the Bash tool's by the POSIX grammar (Git Bash on Windows), the PowerShell tool's by
 * PowerShell's. Any other tool's command is held, since its shell's grammar is not known.
 */
export function readLiteral(tool: string, command: string, context: LiteralContext): LiteralReading {
    try {
        let commands: Parsed[];
        if (tool === 'Bash') commands = readPosix(command, context.home, context.lettersInSingleQuotes === true);
        else if (tool === 'PowerShell') commands = readPowerShell(command);
        else return held('unknown_shell');
        if (commands.length === 0) return held('syntax');
        if (tool === 'Bash' && context.platform === 'win32') for (const each of commands) rewrittenByMsys(each);
        return { held: false, commands: withDirectories(commands, tool === 'PowerShell', context) };
    } catch (error) {
        // Whatever else goes wrong, the command is held: a reading that failed never runs anything.
        return held(error instanceof Held ? error.reason : 'syntax');
    }
}

interface Parsed {
    words: string[];
    targets: string[];
    input: LiteralInput;
    /** What ended it: the operator before the next command, or the end. */
    next: Separator;
}

/**
 * Git Bash's own layer rewrites a word that looks like a POSIX path when it starts a Windows program (`/tmp/x`,
 * `--out=/x`, `/a:/b`, `x:/y`, `-X/y`), so the program receives another word than the one read; a drive's own path
 * (`/c`, `/c/...`) is
 * the one form read as the drive's. A redirection's target is opened by the shell itself, so only `/dev/null` and a
 * drive's own path are read there.
 */
function rewrittenByMsys(command: Parsed): void {
    const drive = /^\/[A-Za-z](\/|$)/;
    if (command.words.some((word) => (word.startsWith('/') && !drive.test(word)) || word.includes('=/') || pathList(word) || (word.startsWith('-') && word.includes('/')))) {
        throw new Held('character');
    }
    // Git Bash quotes for a Windows program only a word holding whitespace or a quote, and a program's start-up code may
    // expand a `*`, `?` or `[` in any other word to the names of files, so a quoted pattern is not the word it receives.
    if (command.words.some((word) => /[*?[]/.test(word) && !/\s/.test(word))) throw new Held('character');
    if (command.targets.some((target) => target.startsWith('/') && !drive.test(target) && target !== '/dev/null')) throw new Held('character');
}

/**
 * True when a word holds `:/` other than a URL's `://` and other than a drive's `X:/` at its start: a path list such as
 * `x:/y` that Git Bash may rewrite as a list of Windows paths.
 */
function pathList(word: string): boolean {
    for (let at = word.indexOf(':/'); at >= 0; at = word.indexOf(':/', at + 1)) {
        if (word.startsWith('://', at)) continue;
        if (at === 1 && /^[A-Za-z]$/.test(word[0] as string)) continue;
        return true;
    }
    return false;
}

type Separator = 'and' | 'or' | 'semicolon' | 'pipe' | 'newline' | 'end';

/** The command being read: its words so far, the word in progress and what the next word is. */
class Builder {
    readonly commands: Parsed[] = [];
    words: string[] = [];
    targets: string[] = [];
    input: LiteralInput = 'none';
    /** The word in progress, or null between words. */
    word: string | null = null;
    /** The word in progress as written, to tell an assignment and a bare `2` apart. */
    raw = '';
    quoted = false;
    /** A redirection waiting for its target. */
    redirect = false;
    /** The operator that ended the last command, if it needs a command after it. */
    pending: Separator | null = null;

    readonly finish: (builder: Builder, word: string) => void;

    constructor(finish: (builder: Builder, word: string) => void) {
        this.finish = finish;
    }

    append(text: string, raw: string, quoted: boolean): void {
        this.word = (this.word ?? '') + text;
        this.raw += raw;
        this.quoted ||= quoted;
    }

    endWord(): void {
        if (this.word === null) return;
        const word = this.word;
        this.finish(this, word);
        if (this.redirect) {
            // A device the shell emulates (`/dev/tcp/...`, `/dev/fd/...`) is not a file; only `/dev/null` is read as one.
            if (word.startsWith('/dev/') && word !== '/dev/null') throw new Held('operator');
            this.targets.push(word);
            this.redirect = false;
        } else {
            this.words.push(word);
        }
        this.word = null;
        this.raw = '';
        this.quoted = false;
    }

    endCommand(separator: Separator): void {
        this.endWord();
        if (this.redirect) throw new Held('syntax');
        const empty = this.words.length === 0;
        if (empty && this.targets.length > 0) throw new Held('syntax');
        if (empty) {
            // A blank line, or the end after a `;`, is no command; an operator with nothing on one side is not literal.
            if (separator === 'newline') return;
            if (separator === 'end' && (this.pending === null || this.pending === 'semicolon' || this.pending === 'newline')) return;
            throw new Held('syntax');
        }
        this.commands.push({ words: this.words, targets: this.targets, input: this.input, next: separator });
        this.words = [];
        this.targets = [];
        this.input = separator === 'pipe' ? 'pipe' : 'none';
        this.pending = separator === 'end' ? null : separator;
    }
}

const posixBare = /[A-Za-z0-9_./:@+,%=-]/;
const posixDelimiter = /[\s;|&<>]/;
const assignment = /^[A-Za-z_][A-Za-z0-9_]*\+?=/;

/**
 * The words that are not a program in first position: bash's reserved words, and zsh's reserved words and precommand
 * modifiers, since the Bash tool's shell may be zsh. `builtin` and `command` are runners (`runners`). A literal reading
 * holds a bare `!` as history before it reaches this list. Each word says where a program stands after it, for a
 * reading that looks for one there: at the next word (`then reply`), after one word of its own (`repeat 3 reply`), after
 * its own options (`time -p reply`), or nowhere in that command, where a name, words or nothing follow (`for reply in`,
 * `fi`).
 */
export const reservedWords: ReadonlyMap<string, 'next' | 'after_one' | 'after_options' | 'none'> = new Map([
    ...'if then elif else do while until ! coproc - noglob nocorrect'.split(' ').map((word) => [word, 'next'] as const),
    ['repeat', 'after_one'],
    ['time', 'after_options'],
    ...'fi done case esac for select function in foreach'.split(' ').map((word) => [word, 'none'] as const),
]);

function asciiOnly(text: string): void {
    for (const character of text) {
        const code = character.codePointAt(0) ?? 0;
        if (code > 0x7e) throw new Held('non_ascii');
        if (code < 0x20 && character !== '\n' && character !== '\t') throw new Held('control_character');
    }
}

/**
 * As `asciiOnly`, but a letter outside ASCII, or a mark that joins one, is read as it is written; a letter whose
 * compatibility form, upper case or lower case holds an ASCII character stays held, since a file system that folds case
 * or forms may open it as that character.
 */
function lettersOnly(text: string): void {
    for (const character of text) {
        const code = character.codePointAt(0) ?? 0;
        if (code > 0x7e && !/^[\p{L}\p{M}]$/u.test(character)) throw new Held('non_ascii');
        if (code > 0x7e && /[\x00-\x7f]/.test(character.normalize('NFKC') + character.toUpperCase() + character.toLowerCase())) throw new Held('non_ascii');
        if (code < 0x20 && character !== '\n' && character !== '\t') throw new Held('control_character');
    }
}

/** The POSIX grammar: the Bash tool's shell. */
function readPosix(text: string, home: string | null, letters = false): Parsed[] {
    const builder = new Builder((b, word) => {
        // zsh rewrites an unquoted word that starts with `=` to the path of the program it names.
        if (b.raw.startsWith('=')) throw new Held('expansion');
        if (b.redirect || b.words.length > 0) return;
        // An unquoted name and `=` as the first word is an assignment, not a program.
        if (assignment.test(b.raw)) throw new Held('assignment');
        // A reserved word, bash's or zsh's, is not the program: the program that runs is a later word.
        if (reservedWords.has(word)) throw new Held('syntax');
    });
    const documents: string[] = [];
    let at = 0;
    const startOfWord = () => builder.word === null;
    while (at < text.length) {
        const c = text[at] as string;
        const code = c.codePointAt(0) ?? 0;
        // A here-document's body is data and is never read here; everywhere else, quoted bodies included, a character
        // outside ASCII or a control character is held.
        if (code > 0x7e) throw new Held('non_ascii');
        if (code < 0x20 && c !== '\n' && c !== '\t') throw new Held('control_character');
        if (c === ' ' || c === '\t') {
            builder.endWord();
            at++;
            continue;
        }
        if (c === '\n') {
            builder.endWord();
            const continues = builder.words.length === 0 && builder.targets.length === 0 && (builder.pending === 'and' || builder.pending === 'or' || builder.pending === 'pipe');
            if (!continues) builder.endCommand('newline');
            at++;
            at = readDocuments(text, at, documents);
            continue;
        }
        if (c === '\'') {
            const end = text.indexOf('\'', at + 1);
            if (end < 0) throw new Held('quote');
            const body = text.slice(at + 1, end);
            if (body.includes('\n')) throw new Held('quote');
            if (letters) lettersOnly(body);
            else asciiOnly(body);
            builder.append(body, text.slice(at, end + 1), true);
            at = end + 1;
            continue;
        }
        if (c === '"') {
            const end = text.indexOf('"', at + 1);
            if (end < 0) throw new Held('quote');
            const body = text.slice(at + 1, end);
            if (/[$`]/.test(body)) throw new Held('expansion');
            if (body.includes('\\')) throw new Held('escape');
            if (body.includes('!')) throw new Held('history');
            if (body.includes('\n')) throw new Held('quote');
            asciiOnly(body);
            builder.append(body, text.slice(at, end + 1), true);
            at = end + 1;
            continue;
        }
        if (c === '~') {
            const next = text[at + 1];
            if (home !== null && startOfWord() && (next === undefined || next === '/' || posixDelimiter.test(next))) {
                builder.append(home, '~', false);
                at++;
                continue;
            }
            throw new Held('tilde');
        }
        if (c === '&') {
            if (text[at + 1] === '&') {
                builder.endCommand('and');
                at += 2;
                continue;
            }
            throw new Held('background');
        }
        if (c === '|') {
            if (text[at + 1] === '|') {
                builder.endCommand('or');
                at += 2;
                continue;
            }
            if (text[at + 1] === '&') throw new Held('operator');
            builder.endCommand('pipe');
            at++;
            continue;
        }
        if (c === ';') {
            if (text[at + 1] === ';' || text[at + 1] === '&') throw new Held('syntax');
            builder.endCommand('semicolon');
            at++;
            continue;
        }
        if (c === '>') {
            if (builder.redirect) throw new Held('syntax');
            const fd = builder.word !== null && !builder.quoted ? builder.raw : null;
            if (fd !== null && /^[0-9]+$/.test(fd)) {
                if (fd !== '2') throw new Held('operator');
                // `2>` and `2>&1`.
                builder.word = null;
                builder.raw = '';
                if (text.startsWith('>&1', at) && (text[at + 3] === undefined || posixDelimiter.test(text[at + 3] as string))) {
                    at += 3;
                    continue;
                }
                if (text[at + 1] === '>' || text[at + 1] === '&' || text[at + 1] === '|' || text[at + 1] === '(') throw new Held('operator');
                builder.redirect = true;
                at++;
                continue;
            }
            builder.endWord();
            const next = text[at + 1];
            if (next === '(') throw new Held('process_substitution');
            if (next === '&' || next === '|') throw new Held('operator');
            if (next === '>') {
                if (text[at + 2] === '>' || text[at + 2] === '&' || text[at + 2] === '|' || text[at + 2] === '(') throw new Held('operator');
                at += 2;
            } else {
                at++;
            }
            builder.redirect = true;
            continue;
        }
        if (c === '<') {
            if (builder.redirect) throw new Held('syntax');
            if (builder.word !== null && !builder.quoted && /^[0-9]+$/.test(builder.raw)) throw new Held('operator');
            builder.endWord();
            const next = text[at + 1];
            if (next === '(') throw new Held('process_substitution');
            if (next === '>' || next === '&') throw new Held('operator');
            if (next === '<') {
                const after = text[at + 2];
                if (after === '<') throw new Held('operator');
                if (after === '-') throw new Held('here_document');
                at += 2;
                while (text[at] === ' ' || text[at] === '\t') at++;
                const quote = text[at];
                if (quote !== '\'' && quote !== '"') throw new Held('here_document');
                const end = text.indexOf(quote, at + 1);
                if (end < 0) throw new Held('here_document');
                const tag = text.slice(at + 1, end);
                if (!/^[A-Za-z0-9_.-]+$/.test(tag)) throw new Held('here_document');
                const after2 = text[end + 1];
                if (after2 !== undefined && !posixDelimiter.test(after2)) throw new Held('here_document');
                documents.push(tag);
                builder.input = 'here_document';
                at = end + 1;
                continue;
            }
            if (builder.input === 'none') builder.input = 'file';
            builder.redirect = true;
            at++;
            continue;
        }
        if (c === '$' || c === '`') throw new Held('expansion');
        if (c === '\\') throw new Held('escape');
        if ('*?[]'.includes(c)) throw new Held('glob');
        if (c === '{' || c === '}') throw new Held('brace');
        if (c === '(' || c === ')') throw new Held('group');
        if (c === '!') throw new Held('history');
        if (c === '#') throw new Held('comment');
        if (posixBare.test(c)) {
            builder.append(c, c, false);
            at++;
            continue;
        }
        throw new Held('character');
    }
    if (documents.length > 0) throw new Held('here_document');
    builder.endCommand('end');
    return builder.commands;
}

/**
 * Reads the bodies of the here-documents a line opened, in order, from the start of the next line: each ends at a line
 * that is its tag exactly. A body is data and is not read as words. A tag that never comes is held.
 */
function readDocuments(text: string, from: number, documents: string[]): number {
    let at = from;
    while (documents.length > 0) {
        const tag = documents.shift() as string;
        for (;;) {
            if (at > text.length) throw new Held('here_document');
            const end = text.indexOf('\n', at);
            const line = end < 0 ? text.slice(at) : text.slice(at, end);
            const next = end < 0 ? text.length + 1 : end + 1;
            if (line === tag) {
                at = Math.min(next, text.length);
                break;
            }
            if (end < 0) throw new Held('here_document');
            at = next;
        }
    }
    return at;
}

const powerShellBare = /[A-Za-z0-9_./\\:+=%-]/;

/** PowerShell's grammar: the PowerShell tool's shell. */
function readPowerShell(text: string): Parsed[] {
    asciiOnly(text);
    const builder = new Builder((b, word) => {
        if (b.raw === '--%') throw new Held('stop_parsing');
        if (word.includes('"')) throw new Held('quote');
        // Windows PowerShell passes no empty word to a program, so every later word shifts; a word holding whitespace
        // and a backslash is wrapped so that the program's own parser may join or split the words after it.
        if (b.quoted && (word === '' || (/\s/.test(word) && word.includes('\\')))) throw new Held('quote');
        // A provider-qualified path (`...\Function::name`, `Environment::path`) reaches a function, an alias or a variable.
        if (word.includes('::')) throw new Held('builtin');
        if (!b.quoted) {
            // In argument mode a number literal is passed as its value, not its text; Windows PowerShell splits a dashed
            // word that holds a dot in two.
            if (powerShellNumber.test(word) && !/^(0|[1-9][0-9]*)$/.test(word)) throw new Held('character');
            if (word.startsWith('-') && word.includes('.')) throw new Held('character');
        }
        if (!b.redirect && b.words.length === 0) {
            if (b.raw === '.') throw new Held('call_operator');
            // A quoted first word is a value, not a program: PowerShell runs one only after `&`.
            if (b.quoted) throw new Held('call_operator');
        }
    });
    let at = 0;
    while (at < text.length) {
        const c = text[at] as string;
        if (c === ' ' || c === '\t') {
            builder.endWord();
            at++;
            continue;
        }
        if (c === '\n') throw new Held('operator');
        if (c === '\'') {
            let body = '';
            let end = at + 1;
            for (;;) {
                if (end >= text.length) throw new Held('quote');
                const d = text[end] as string;
                if (d === '\n') throw new Held('quote');
                if (d === '\'') {
                    if (text[end + 1] === '\'') {
                        body += '\'';
                        end += 2;
                        continue;
                    }
                    break;
                }
                body += d;
                end++;
            }
            builder.append(body, text.slice(at, end + 1), true);
            at = end + 1;
            continue;
        }
        if (c === '"') {
            let body = '';
            let end = at + 1;
            for (;;) {
                if (end >= text.length) throw new Held('quote');
                const d = text[end] as string;
                if (d === '$' || d === '`') throw new Held('expansion');
                if (d === '\n') throw new Held('quote');
                if (d === '"') {
                    if (text[end + 1] === '"') {
                        body += '"';
                        end += 2;
                        continue;
                    }
                    break;
                }
                body += d;
                end++;
            }
            builder.append(body, text.slice(at, end + 1), true);
            at = end + 1;
            continue;
        }
        if (c === '&') {
            if (text[at + 1] === '&') {
                builder.endCommand('and');
                at += 2;
                continue;
            }
            if (builder.word === null && builder.words.length === 0) throw new Held('call_operator');
            throw new Held('background');
        }
        if (c === '|') {
            if (text[at + 1] === '|') {
                builder.endCommand('or');
                at += 2;
                continue;
            }
            builder.endCommand('pipe');
            at++;
            continue;
        }
        if (c === ';') {
            builder.endCommand('semicolon');
            at++;
            continue;
        }
        if (c === '>') {
            if (builder.redirect) throw new Held('syntax');
            // A stream's number before `>` (`2>`, `3>`) is not in the literal set.
            if (builder.word !== null && !builder.quoted && /^[0-9]+$/.test(builder.raw)) throw new Held('operator');
            builder.endWord();
            const next = text[at + 1];
            if (next === '&') throw new Held('operator');
            if (next === '>') {
                if (text[at + 2] === '>' || text[at + 2] === '&') throw new Held('operator');
                at += 2;
            } else {
                at++;
            }
            builder.redirect = true;
            continue;
        }
        if (c === '<') throw new Held('operator');
        if (c === '$' || c === '`') throw new Held('expansion');
        if (c === '(' || c === ')') throw new Held('group');
        if (c === '{' || c === '}') throw new Held('brace');
        if (c === '@' || c === ',') throw new Held('array');
        if (c === '~') throw new Held('tilde');
        if ('*?[]'.includes(c)) throw new Held('glob');
        if (c === '#') throw new Held('comment');
        if (powerShellBare.test(c)) {
            builder.append(c, c, false);
            at++;
            continue;
        }
        throw new Held('character');
    }
    builder.endCommand('end');
    for (const command of builder.commands) {
        // A name with no extension may reach a batch file by PATHEXT, whose arguments pass through cmd's `%VAR%`.
        if (!/\.(exe|com)$/i.test(command.words[0] ?? '') && command.words.slice(1).some((word) => word.includes('%'))) throw new Held('command_prompt');
    }
    return builder.commands;
}

/** A word PowerShell's argument mode reads as a number: hexadecimal, decimal or exponent, a type suffix, a multiplier. */
const powerShellNumber = /^[+-]?(0x[0-9a-f]+|[0-9]+\.?[0-9]*(e[+-]?[0-9]+)?|\.[0-9]+(e[+-]?[0-9]+)?)(u?l|u?s|u?y|d|n|u)?(kb|mb|gb|tb|pb)?$/i;

/** A program's name as recognised: its last path part, in lower case, without an executable's extension. */
export function programName(word: string): string {
    // Windows drops the trailing dots and spaces of a name when it opens the file.
    const name = (word.split(/[\\/]/).pop() ?? '').replace(/(?<=[^. ])[. ]+$/, '');
    return name.toLowerCase().replace(/\.(exe|com|ps1)$/, '');
}

const posixDirectoryChanges = new Set(['cd', 'chdir', 'pushd', 'popd']);
const powerShellDirectoryChanges = new Set(['cd', 'chdir', 'sl', 'set-location', 'pushd', 'push-location', 'popd', 'pop-location']);

/** The folder a directory change goes to, as the command spells it; null when it is not one literal path. */
function directoryTarget(words: readonly string[], powerShell: boolean, home: string | null): string | null {
    const program = programName(words[0] ?? '');
    if (program === 'popd' || program === 'pop-location') return null;
    const rest = words.slice(1);
    if (rest.length === 0) return powerShell ? null : home;
    if (powerShell && rest.length === 2 && /^-(path|literalpath|lp|pspath)$/i.test(rest[0] as string)) return rest[1] as string;
    if (rest.length === 1 && !(rest[0] as string).startsWith('-') && rest[0] !== '') return rest[0] as string;
    return null;
}

function isAbsolute(path: string, powerShell: boolean, platform: Platform): boolean {
    if (platform === 'win32') return /^[A-Za-z]:[\\/]/.test(path) || (powerShell ? win32.isAbsolute(path) : path.startsWith('/'));
    return posix.isAbsolute(path);
}

/**
 * Settles the folder each command runs in. A directory change to a literal absolute path, joined to the next command by
 * `&&`, sets it for the commands after it while each is joined by `&&` or a pipe; a change to any other target, or one
 * joined otherwise, leaves the folder unknown, and a command after it is held, since its relative words could not be
 * read plainly.
 */
function withDirectories(parsed: readonly Parsed[], powerShell: boolean, context: LiteralContext): LiteralCommand[] {
    const changes = powerShell ? powerShellDirectoryChanges : posixDirectoryChanges;
    let cwd: string | null = null;
    let unknown = false;
    return parsed.map(({ words, targets, input, next }) => {
        if (unknown) throw new Held('directory_change');
        const read: LiteralCommand = { words, targets, input, cwd };
        // PowerShell's built-in functions `cd..`, `cd\` and a drive's `D:` change the folder too, to a target not read.
        if (powerShell && /^(cd[^A-Za-z].*|[A-Za-z]:)$/i.test(words[0] ?? '')) {
            unknown = true;
        } else if (changes.has(programName(words[0] ?? ''))) {
            // A change in a pipeline runs in a subshell of its own; one that is not joined to the next command by `&&`
            // may fail while the next runs all the same, in the folder it started in.
            const target = directoryTarget(words, powerShell, context.home);
            const absolute = target !== null && isAbsolute(target, powerShell, context.platform);
            if (target !== null && (absolute || context.relativeDirectories === true) && next === 'and' && input !== 'pipe') cwd = absolute || cwd === null ? target : `${cwd}/${target}`;
            else unknown = true;
        } else if (cwd !== null && next !== 'and' && next !== 'pipe' && next !== 'end') {
            // After `||`, `;` or a newline the next command runs whether or not the change took place.
            unknown = true;
        }
        return read;
    });
}

// Names to recognise, never to run: written as one string each, as the process guard expects of every module but the
// login-shell lookup.
const shellPrograms = new Set('sh bash zsh dash ksh mksh ash fish csh tcsh'.split(' '));
/** The shell whose -C and --init-command run their text before anything else. */
const initCommandShell = /^fish$/;
const [windowsPowerShell, powerShellCore, commandPrompt] = 'powershell pwsh cmd'.split(' ') as [string, string, string];
const powerShellPrograms = new Set([windowsPowerShell, powerShellCore]);
const pythonStem = /^(python|pythonw|py)[0-9.]*$/;
const nodeStem = /^(node|nodejs|bun)[0-9.]*$/;
const awkPrograms = new Set(['awk', 'gawk', 'mawk', 'nawk']);
const eInterpreters = /^(ruby|lua|luajit|julia|rscript|osascript|groovy)[0-9.]*$/;

/**
 * The programs that start a later or another command they are given, the package runners that fetch and run a
 * registry's code among them. A closed list: a program it misses runs.
 */
const runners = new Set(
    ('. source eval exec xargs env ssh invoke-expression iex invoke-command icm start-job sajb start-threadjob timeout nice '
        + 'ionice stdbuf time command builtin watch flock script caffeinate chroot taskset strace ltrace unbuffer parallel '
        + 'busybox chronic fc r let mapfile readarray compgen complete add-type % foreach-object foreach npx pnpx bunx uvx '
        + 'hyperfine valgrind').split(' '),
);

/**
 * The programs that hand a file, an address or a command to the system's own opener, launcher, session, service manager,
 * scheduler, another user's or system's environment, or a process already running (a terminal's or an editor's server,
 * a remote control, a window that is typed into): what they start runs outside this process's environment, so outside
 * the fence the chat's host is given, the data directory it names included. Windows', macOS' and Linux's. This is a
 * list, not a rule: a program it does not name is not recognised as one. A literal reading holds them as runners
 * (`heldByWhatRuns`), and the permission model never lets "always" cover one (`runsAnotherProgram`). A few programs do it
 * only with an option and are held by it in `handsToRunning`.
 */
export const systemLaunchers: ReadonlySet<string> = new Set(
    ('start start-process saps invoke-item ii explorer pcalua scriptrunner msiexec cmstp control hh infdefaultinstall wt '
        + 'presentationhost msdt syncappvpublishingserver odbcconf rundll32 regsvr32 wscript cscript mshta forfiles conhost '
        + 'runas psexec winrs wmic invoke-wmimethod iwmi invoke-cimmethod sc schtasks at batch crontab register-scheduledtask '
        + 'start-scheduledtask new-scheduledtask register-scheduledjob start-service new-service set-service new-pssession '
        + 'enter-pssession wsl sudo doas su pkexec runuser nohup setsid systemd-run '
        + 'open launchctl osascript automator shortcuts screen tmux byobu dtach '
        + 'abduco xdg-open gio gvfs-open kde-open kde-open5 kde-open6 kioclient kioclient5 kioclient6 gnome-open exo-open '
        + 'gtk-launch mimeopen see run-mailcap sensible-browser x-www-browser www-browser xdg-terminal-exec x-terminal-emulator '
        + 'gnome-terminal konsole kstart kstart5 systemctl dbus-send gdbus busctl qdbus flatpak-spawn wslview daemonize '
        + 'start-stop-daemon bitsadmin nircmd nircmdc psexec64 paexec gsudo mavinject pcwrun autohotkey autohotkey64 '
        + 'autohotkeyu64 autohotkeyu32 kitty kitten wezterm wezterm-gui xfce4-terminal tilix terminator guake yakuake '
        + 'footclient urxvtc ptyxis kgx emacsclient gnuclient xdotool ydotool wtype dotool xte cliclick zellij mosh nsenter '
        + 'run0 machinectl qdbus6 qdbus-qt5 qdbus-qt6').split(' '),
);

/**
 * True when a program that otherwise runs in this process's environment is told to hand a command to one already
 * running: an editor's `--remote` or `--server`, alacritty's `msg`, a debugger attached to a running process.
 */
export function handsToRunning(program: string, args: readonly string[]): boolean {
    if (editors.has(program)) return args.some((word) => /^--(remote|server)/i.test(word));
    if (program === 'alacritty') return args.includes('msg');
    if (program === 'gdb') return args.some((word) => word === '-p' || longOption(word, ['pid']) || word === 'attach');
    if (program === 'lldb') return args.some((word) => word === '-p' || longOption(word, ['attach-pid', 'attach-name']) || word === '-n');
    return false;
}

/**
 * The programs that give a place another name: a symbolic or hard link, a junction, a substituted or mapped drive, a
 * mounted folder. A list, not a rule.
 */
const linkPrograms = new Set(['ln', 'gln', 'link', 'mklink', 'junction', 'junction64', 'linkd', 'subst', 'new-psdrive', 'ndr', 'mount', 'mount_nullfs', 'bindfs']);

/** True when a command, its program first, gives a place another name (`linkPrograms`, and the options that make `cp`, `fsutil`, `New-Item`, `rsync` and `net` do it). */
function makesLink(program: string, args: readonly string[]): boolean {
    if (linkPrograms.has(program)) return true;
    if (program === 'cp' || program === 'gcp') return args.some((word) => shortOption(word, 'sl', 'tS') || longOption(word, ['symbolic-link', 'link']));
    if (program === 'fsutil') return args.some((word) => /^(hardlink|reparsepoint)$/i.test(word));
    if (program === 'new-item' || program === 'ni') return args.some((word) => /^(-[a-z]+:)?['"]?(sym|junc|hardl)/i.test(word));
    if (program === 'rsync') return args.some((word) => longOption(word, ['link-dest']));
    if (program === 'net') return args.some((word) => /^use$/i.test(word));
    return false;
}

/**
 * The words of a command that gives a place another name (`makesLink`), searched from each word of it, so that a link
 * made under a wrapper (`cmd /c mklink`) is found too: every word after the program that is no option, and the value
 * of an option joined to it by `=` or `:` (`--target-directory=a`, `-Target:a`). Null when no word starts such a
 * command.
 */
export function linkOperands(words: readonly string[]): string[] | null {
    for (let at = 0; at < words.length; at++) {
        const args = words.slice(at + 1);
        if (!makesLink(programName(words[at] ?? ''), args)) continue;
        return args.flatMap((word) => {
            const joined = /^--?[A-Za-z][A-Za-z-]*[=:](.+)$/.exec(word);
            if (joined !== null) return [joined[1] as string];
            return word === '' || word.startsWith('-') || /^\/[A-Za-z]{1,2}$/.test(word) ? [] : [word];
        });
    }
    return null;
}

/**
 * True when a command, its program first, walks a folder tree following the links in it (`followsLinks`): never
 * covered by "always".
 */
export function followsLinksIn(words: readonly string[]): boolean {
    return followsLinks(programName(words[0] ?? ''), words.slice(1));
}

/**
 * True when a command walks a folder tree following the links in it, so it reads where a link leads without the path
 * being named, or copies what a link leads to: a closed list of programs and options.
 */
function followsLinks(program: string, args: readonly string[]): boolean {
    const any = (test: (word: string) => boolean) => args.some(test);
    if (program === 'grep' || program === 'egrep' || program === 'fgrep' || program === 'ggrep') return any((word) => shortOption(word, 'R', 'efABCmdD') || longOption(word, ['dereference-recursive']));
    if (program === 'rg') return any((word) => shortOption(word, 'L', 'efgjmMtTABCE') || longOption(word, ['follow']));
    if (program === 'find' || program === 'gfind') return any((word) => word === '-L' || word === '-follow');
    if (program === 'fd' || program === 'fdfind') return any((word) => shortOption(word, 'L', 'etdEcjxXSo') || longOption(word, ['follow']));
    if (program === 'ag') return any((word) => shortOption(word, 'f', 'ABCGgmp') || longOption(word, ['follow']));
    if (program === 'ack') return any((word) => longOption(word, ['follow']));
    if (tarPrograms.has(program)) {
        const old = args[0] !== undefined && /^[A-Za-z]+$/.test(args[0]) && args[0].includes('h');
        // `-L` is bsdtar's, and so the tar of macOS and Windows: it follows every link it meets.
        return old || any((word) => shortOption(word, 'hL', 'fCbHKNTVXIF') || longOption(word, ['dereference']));
    }
    if (program === 'cp' || program === 'gcp') return any((word) => shortOption(word, 'L', 'tS') || longOption(word, ['dereference']));
    if (program === 'rsync') return any((word) => shortOption(word, 'LkK', 'eBfTM') || longOption(word, ['copy-links', 'copy-dirlinks', 'keep-dirlinks', 'copy-unsafe-links']));
    if (program === 'du' || program === 'gdu') return any((word) => shortOption(word, 'L', 'BdtX') || longOption(word, ['dereference']));
    if (program === 'ls' || program === 'gls') return any((word) => shortOption(word, 'L', 'ITw') || longOption(word, ['dereference']));
    if (program === 'tree') return any((word) => shortOption(word, 'l', 'LPIoH'));
    if (program === 'zip') return any((word) => shortOption(word, 'rR', 'bntxiPZ')) && !any((word) => shortOption(word, 'y', 'bntxiPZ') || longOption(word, ['symlinks']));
    if (program === 'diff' || program === 'gdiff') return any((word) => shortOption(word, 'r', 'CDFILSUWxX') || longOption(word, ['recursive'])) && !any((word) => longOption(word, ['no-dereference']));
    if (program === 'robocopy') return any((word) => /^\/{1,2}(e|s|mir)$/i.test(word)) && !any((word) => /^\/{1,2}(xj|xjd|sl)$/i.test(word));
    if (program === 'xcopy') return any((word) => /^\/{1,2}[se]$/i.test(word));
    if (program === 'findstr') return any((word) => /^\/{1,2}s$/i.test(word));
    if (program === 'where') return any((word) => /^\/{1,2}r$/i.test(word));
    // 7-Zip follows a link while it adds, unless told to store it (`-snl`).
    if (/^7z[arz]?$/.test(program)) return (args[0] === 'a' || args[0] === 'u') && !any((word) => /^-snl$/i.test(word));
    if (program === 'cpio' || program === 'bsdcpio') return any((word) => shortOption(word, 'L', 'EFHIMORWC') || longOption(word, ['dereference']));
    // scp follows every link it meets in a recursive copy.
    if (program === 'scp') return any((word) => shortOption(word, 'r', 'cFiJlopPSDX'));
    if (program === 'pax') return any((word) => shortOption(word, 'L', 'fopsx'));
    if (program === 'copy-item' || program === 'cpi' || program === 'copy') return any((word) => /^-r/i.test(word));
    if (program === 'compress-archive') return true;
    if (program === 'get-childitem' || program === 'gci' || program === 'dir') return any((word) => /^-fo/i.test(word));
    return false;
}

/** The builtins that change how a later word or program is read, bash's and zsh's. */
const builtins = new Set(
    ('alias unalias set shopt enable export unset trap declare typeset readonly local hash set-alias sal new-alias nal '
        + 'remove-alias set-variable sv new-variable nv remove-variable rv import-module ipmo setopt unsetopt emulate '
        + 'zmodload disable').split(' '),
);

/**
 * True when a single-dash option word's letters and digits, read up to the first other character, hold one of the code
 * letters before any letter that takes the rest of the word as its value: `-c`, `-lc`, `-c'...'` glued, `-Bc"..."`,
 * `-0ne`.
 */
function shortOption(word: string, letters: string, valued = ''): boolean {
    const cluster = /^-([A-Za-z0-9]+)/.exec(word)?.[1];
    if (cluster === undefined) return false;
    for (const letter of cluster) {
        if (letters.includes(letter)) return true;
        if (valued.includes(letter)) return false;
    }
    return false;
}

/**
 * True when a `--` word names one of the long options by any prefix of three or more of its characters, as git's, GNU's
 * getopt_long and npm's parsers accept one: `--upload-p=...` is `--upload-pack`.
 */
function longOption(word: string, names: readonly string[]): boolean {
    const name = /^--([A-Za-z0-9-]+)(=|$)/.exec(word)?.[1]?.toLowerCase();
    return name !== undefined && name.length >= 3 && names.some((each) => each.startsWith(name));
}

function prefixOf(word: string, names: readonly string[]): boolean {
    if (!/^[-/][A-Za-z]+$/.test(word)) return false;
    const name = word.slice(1).toLowerCase();
    return names.some((each) => each.startsWith(name)) || ['ec', 'enc', 'cwa'].includes(name);
}

const editors = new Set(['vi', 'vim', 'nvim', 'gvim', 'view', 'vimdiff', 'ex', 'ed']);
const packageManagers = new Set(['npm', 'pnpm', 'yarn']);

/** True when a package runner is given shell code to run (`npx -c`, `npm exec -c`, `pnpm exec -c`). */
function packageCode(program: string, args: readonly string[]): boolean {
    const call = (word: string) => word === '-c' || longOption(word, ['call', 'shell-mode']);
    if (program === 'npx' || program === 'pnpx') return args.some(call);
    return packageManagers.has(program) && args.some((word) => word === 'exec' || word === 'x' || word === 'dlx') && args.some(call);
}

/** A sed script that only prints, deletes or quits, at lines and ranges: `1,5p`, `$d`, `10q`, `1!d`. */
const plainSed = /^[0-9,$!]*[pdq]$/;

/**
 * True when sed is given a script that is not a plain print, delete or quit: GNU sed's `e` command and flag run text as a
 * shell command and its `w` writes a file, so any other script is held, and so is a script file.
 */
function sedCode(args: readonly string[]): boolean {
    const scripts: string[] = [];
    let named = false;
    for (let at = 0; at < args.length; at++) {
        const word = args[at] as string;
        if (word === '--') break;
        if (longOption(word, ['file'])) return true;
        if (longOption(word, ['expression'])) {
            named = true;
            const glued = word.indexOf('=');
            scripts.push(glued >= 0 ? word.slice(glued + 1) : (args[++at] ?? ''));
            continue;
        }
        if (/^-[A-Za-z]+/.test(word)) {
            const cluster = /^-([A-Za-z]+)/.exec(word)?.[1] ?? '';
            if (cluster.includes('f')) return true;
            const e = cluster.indexOf('e');
            if (e >= 0) {
                named = true;
                const rest = word.slice(2 + e);
                scripts.push(rest !== '' ? rest : (args[++at] ?? ''));
            } else if (cluster.endsWith('l')) {
                at++;
            }
            continue;
        }
        if (word.startsWith('-')) continue;
        if (!named) {
            scripts.push(word);
            named = true;
        }
    }
    return scripts.some((script) => !plainSed.test(script));
}

/** True when the command is a shell or an interpreter handed code as text, or code through its standard input. */
function takesCode(command: LiteralCommand): boolean {
    const program = programName(command.words[0] ?? '');
    const args = command.words.slice(1);
    const fed = command.input === 'pipe' || command.input === 'here_document';
    if (packageCode(program, args)) return true;
    if (program === 'sed' || program === 'gsed') return sedCode(args);
    // An editor or a debugger runs the commands it is fed, and an editor's `!` runs a shell command.
    if (editors.has(program)) return fed || args.some((word) => word === '-c' || word === '--cmd' || word.startsWith('+'));
    if (program === 'gdb') return fed || args.some((word) => /^-(ex|iex)$/.test(word) || longOption(word, ['eval-command', 'init-eval-command']));
    const interpreter = shellPrograms.has(program) || powerShellPrograms.has(program) || pythonStem.test(program) || nodeStem.test(program)
        || program === 'deno' || program === 'perl' || program === 'php' || awkPrograms.has(program) || eInterpreters.test(program);
    if (!interpreter) return false;
    if (fed) return true;
    if (shellPrograms.has(program)) {
        const init = initCommandShell.test(program);
        return args.some((word) => shortOption(word, init ? 'cC' : 'c') || longOption(word, init ? ['command', 'init-command'] : ['command']));
    }
    if (powerShellPrograms.has(program)) {
        if (args.some((word) => prefixOf(word, ['command', 'encodedcommand', 'commandwithargs']))) return true;
        // Windows PowerShell reads a word with no option before it as a command, pwsh as a file.
        return program === windowsPowerShell && args.length > 0 && !args.some((word) => /^[-/]f(i(le?)?)?$/i.test(word));
    }
    if (pythonStem.test(program)) return args.some((word) => shortOption(word, 'c', 'mWXQ') || word === '-');
    // A `data:` URL is code carried in the word itself.
    const carried = args.some((word) => /^data:|=data:/i.test(word));
    if (nodeStem.test(program)) return carried || args.some((word) => shortOption(word, 'ep', 'r') || longOption(word, ['eval', 'print']) || word === '-');
    if (program === 'deno') return carried || args[0] === 'eval' || args[0] === 'repl';
    // perl's -M and -m take a module's name and an import list; anything else there is evaluated as code.
    if (program === 'perl') return args.some((word) => shortOption(word, 'eE', 'MmIx') || (/^-[Mm]/.test(word) && /[^A-Za-z0-9_:=,]/.test(word.slice(2).replace(/^-/, ''))));
    if (program === 'php') return args.some((word) => shortOption(word, 'rRBEa', 'cdfzt'));
    // awk's program is its first word unless a file names it; gawk's -e and --source add program text beside a file.
    if (awkPrograms.has(program)) return args.some((word) => shortOption(word, 'e', 'fvF') || longOption(word, ['source'])) || !args.some((word) => word.startsWith('-f') || longOption(word, ['file']));
    return args.some((word) => shortOption(word, 'eE'));
}

/** git's options that name a program it runs, wherever the verb takes them, by any prefix git accepts. */
const gitExecuting = ['upload-pack', 'receive-pack', 'exec', 'open-files-in-pager', 'config', 'sendmail-cmd', 'to-cmd', 'cc-cmd', 'header-cmd', 'smtp-server'];

/** True when git is given configuration before its verb, or a verb or an option that runs a command it is given. */
function gitRuns(args: readonly string[]): boolean {
    let at = 0;
    while (at < args.length && (args[at] as string).startsWith('-')) {
        const word = args[at] as string;
        if (word.startsWith('-c') || word.startsWith('--config-env') || word.startsWith('--exec-path')) return true;
        at += word === '-C' || word === '--git-dir' || word === '--work-tree' || word === '--namespace' ? 2 : 1;
    }
    const verb = args[at];
    const rest = args.slice(at + 1);
    if (rest.some((word) => longOption(word, gitExecuting) || /^--[a-z-]*-cmd(=|$)/.test(word))) return true;
    if (verb === 'clone') return rest.some((word) => shortOption(word, 'uc', 'bo'));
    if (verb === 'grep') return rest.some((word) => shortOption(word, 'O', 'efABCm'));
    if (verb === 'config') return !rest.some((word) => /^--(get|get-all|get-regexp|list)$|^-l$/.test(word));
    if (verb === 'rebase') return rest.some((word) => word === '-x' || word.startsWith('--exec'));
    if (verb === 'bisect') return rest[0] === 'run';
    if (verb === 'submodule') return rest.includes('foreach');
    if (verb === 'filter-branch') return true;
    if (verb === 'difftool' || verb === 'mergetool') return rest.some((word) => word === '-x' || word.startsWith('--extcmd') || word.startsWith('--tool'));
    return false;
}

const containerPrograms = new Set(['docker', 'podman', 'nerdctl']);
const clusterPrograms = new Set(['kubectl', 'oc']);
const tarPrograms = new Set(['tar', 'bsdtar', 'gtar']);
const tarExecuting = ['to-command', 'use-compress-program', 'checkpoint-action', 'info-script', 'new-volume-script', 'rsh-command'];
const secureCopies = new Set(['scp', 'sftp']);

/** True when a program is given a command, or a program of the agent's choosing, that it starts. */
function startsGiven(program: string, args: readonly string[]): boolean {
    if (containerPrograms.has(program)) return args.some((word) => word === 'run' || word === 'exec' || word === 'create');
    if (clusterPrograms.has(program)) return args.some((word) => word === 'exec' || word === 'run' || word === 'debug');
    if ((program === 'pnpm' || program === 'yarn') && args[0] === 'dlx') return true;
    if (program === 'pipx' && args[0] === 'run') return true;
    if (program === 'rsync') return args.some((word) => shortOption(word, 'e') || longOption(word, ['rsh']));
    if (tarPrograms.has(program)) {
        // tar's old form: a first word with no dash is a cluster of options, each value taken from the words after it.
        const old = args[0] !== undefined && !args[0].startsWith('-') && /[IF]/.test(args[0]);
        return old || args.some((word) => longOption(word, tarExecuting) || shortOption(word, 'IF', 'fCbHKLNTVX'));
    }
    if (program === 'sort') return args.some((word) => longOption(word, ['compress-program']));
    if (program === 'make' || program === 'gmake') return args.some((word) => shortOption(word, 'E', 'CfIjlLoW') || longOption(word, ['eval']));
    if (secureCopies.has(program)) return args.some((word) => shortOption(word, 'S', 'cFiJlopP') || /proxycommand|localcommand/i.test(word));
    if (program === 'zip') return args.some((word) => word === '-TT' || longOption(word, ['unzip-command']));
    if (program === 'nodemon') return args.some((word) => word === '-x' || longOption(word, ['exec']));
    return false;
}

/** The builtins that evaluate an array subscript they are handed, which runs a command substitution inside it. */
const evaluatesSubscript = new Set(['printf', 'read', 'test', '[', 'getopts', 'wait']);

/**
 * What a literal command does that is held all the same, by what runs (the order of 1.3's held list): cmd and its batch
 * files, code given as text, a runner, a builtin that changes how later words are read; then a command that changes the
 * MCP servers or plugins an agent host loads. Null when none.
 */
export function heldByWhatRuns(commands: readonly LiteralCommand[]): HeldReason | null {
    for (const command of commands) {
        const first = command.words[0] ?? '';
        const program = programName(first);
        const args = command.words.slice(1);
        if (program === commandPrompt || (/\.(bat|cmd)[. ]*$/i.test(first) && command.words.length > 1)) return 'command_prompt';
        if (takesCode(command)) return 'inline_code';
        if (runners.has(program) || systemLaunchers.has(program) || handsToRunning(program, args)) return 'runner';
        if (program === 'git' && gitRuns(args)) return 'runner';
        if (program === 'find' && command.words.some((word) => /^-(exec|execdir|ok|okdir)$/.test(word))) return 'runner';
        if (startsGiven(program, args)) return 'runner';
        if (program === 'new-object' && args.some((word) => /^-com/i.test(word))) return 'runner';
        if (builtins.has(program)) return 'builtin';
        if (command.words.some((word) => /^(alias|function|variable|env):/i.test(word))) return 'builtin';
        if (evaluatesSubscript.has(program) && args.some((word) => /[[$`]/.test(word))) return 'expansion';
        if (changesServers(command.words)) return 'servers';
        // A link the command makes leads where its folder's path does not say, and a walk that follows links reads there
        // unlocated: held, wherever the link points.
        if (linkOperands(command.words) !== null || followsLinks(program, args)) return 'link';
    }
    return null;
}

const serverVerbs = new Set(['remove', 'login']);
const pluginVerbs = new Set(['install', 'enable', 'update', 'marketplace']);

/**
 * True when a command's words hold `mcp` with a verb after it that starts with `add`, or is `remove` or `login`, or hold
 * `plugin` or `plugins` with a verb after it that starts with `add` or is `install`, `enable`, `update` or
 * `marketplace`, whatever the program and whatever stands between: the shape of an agent host's command that changes
 * the MCP servers or the plugins it loads, or signs a server in. Any program counts, since a host can be started by a
 * name or a path the desktop does not know.
 */
function changesServers(words: readonly string[]): boolean {
    const folded = words.map((word) => word.toLowerCase());
    const after = (names: readonly string[]) => {
        const at = folded.findIndex((word) => names.includes(word));
        return at < 0 ? [] : folded.slice(at + 1);
    };
    if (after(['mcp']).some((word) => word.startsWith('add') || serverVerbs.has(word))) return true;
    // Claude Code's and Codex's own `mcp` command, any verb, by any folder or package name: Ask first cards it each time.
    const host = words.findIndex((word) => serverHosts.has(programName(word)));
    if (host >= 0 && folded.slice(host + 1).includes('mcp')) return true;
    return after(['plugin', 'plugins']).some((word) => word.startsWith('add') || pluginVerbs.has(word));
}

/** The agent hosts whose `mcp` command adds, removes, lists or signs in the MCP servers they load. */
const serverHosts: ReadonlySet<string> = new Set(['claude', 'claude-code', 'codex']);
