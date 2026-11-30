import assert from 'node:assert/strict';
import { replyNoCardForms } from '../src/chat-permission-model.ts';
import { readdirSync, readFileSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { test } from 'node:test';
import { fileURLToPath } from 'node:url';
import { helpNouns, modeFence, readFence, withoutRequestFiles } from '../src/chat-deny.ts';
import type { ChatMode } from '../src/chat-modes.ts';
import { claudeAllowedTools, claudeArguments, claudeLine, claudeRemovedToolsOf, claudeStep, claudeToolWord, codexArguments, codexSearchSettings, codexLine, dataRules, hostEnvironment, knownDataEntries, pinnedEnvironment, knownDesktopEntries, rulePath, type HostLine } from '../src/chat-hosts.ts';
import { codexNamingArguments } from '../src/chat-naming.ts';
import { desktopPaths } from '../src/paths.ts';
import { markersIn, plantedConfiguration, plantedMarkers } from './planted-session.ts';

const here = dirname(fileURLToPath(import.meta.url));
const fence = readFence(join(here, '..'));
const entries = fence.commands;
const fixture = (name: string) => readFileSync(join(here, 'fixtures', name), 'utf8').split(/\r?\n/).filter((line) => line !== '');

const turn = { mcpConfig: '/data/desktop/turn-0123456789abcdef01234567.mcp.json', server: 'jason_desktop_0123456789abcdef', addDirs: [], denied: entries, allowed: fence.allowed, dataRules: [], version: '2.1.300' };

/** The value that follows a flag, once. */
function valueOf(args: readonly string[], flag: string): string | undefined {
    const at = args.indexOf(flag);
    return at < 0 ? undefined : args[at + 1];
}

/** The values that follow a flag taking a list: every element up to the next one that starts with a dash. */
function valuesOf(args: readonly string[], flag: string): string[] {
    const at = args.indexOf(flag);
    if (at < 0) return [];
    const values: string[] = [];
    for (let i = at + 1; i < args.length && !(args[i] ?? '-').startsWith('-'); i++) values.push(args[i] ?? '');
    return values;
}

const listFlags = new Set(['--allowedTools', '--disallowedTools']);

test('a Claude Code turn runs in print mode with the stream-json events, and never with --bare', () => {
    const args = claudeArguments(turn);
    assert.deepEqual(args.slice(0, 4), ['-p', '--output-format', 'stream-json', '--verbose']);
    assert.ok(!args.includes('--bare'));
    assert.ok(args.includes('--strict-mcp-config'));
    assert.equal(valueOf(args, '--setting-sources'), 'project');
    assert.equal(valueOf(args, '--permission-prompt-tool'), 'mcp__jason_desktop_0123456789abcdef__decide');
    assert.equal(valueOf(args, '--mcp-config'), turn.mcpConfig);
});

test('every Claude Code turn blocks reads outside its working folders, so a read-only command on such a path asks', () => {
    for (const args of [claudeArguments(turn), claudeArguments({ ...turn, resume: 'ses-1', addDirs: ['/c'] })]) {
        assert.equal(args.filter((arg) => arg === '--settings').length, 1);
        assert.equal(valueOf(args, '--settings'), '{"permissions":{"blockReadsOutsideWorkingDirectories":true,"ask":["WebFetch(domain:*)"]},"disableClaudeAiConnectors":true,"deniedMcpServers":[{"serverName":"claude-in-chrome"}],"disableSkillShellExecution":true}');
    }
});

test('the person\'s words are never on a host\'s command line: every argument is a flag or a flag\'s value', () => {
    const claude = claudeArguments({ ...turn, model: 'sonnet', resume: 'ses-1', addDirs: ['/c', '/p'] });
    const flagsWithValue = new Set(['--output-format', '--setting-sources', '--settings', '--permission-mode', '--add-dir', '--permission-prompt-tool', '--mcp-config', '--model', '--resume']);
    for (let i = 0; i < claude.length; i++) {
        const arg = claude[i] ?? '';
        assert.ok(arg.startsWith('-'), `${arg} is not a flag`);
        if (listFlags.has(arg)) i += valuesOf(claude.slice(i), arg).length;
        else if (flagsWithValue.has(arg)) i++;
    }
    assert.deepEqual(codexArguments({ platform: 'linux' }), ['exec', '--json', '--sandbox', 'read-only', '--skip-git-repo-check', '--ignore-user-config', '-c', 'web_search=cached', '-c', 'features.web_search_request=false', '-c', 'features.web_search_cached=false', '-c', 'features.apps=false', '-']);
});

test('a Codex turn in Full access acts with no sandbox and reads the person\'s own configuration, on every platform; Ask first, Plan only and Auto-edit are the read-only turn', () => {
    for (const platform of ['linux', 'darwin', 'win32'] as const) {
        assert.deepEqual(codexArguments({ platform, mode: 'full_access' }), [
            'exec', '--json', '--sandbox', 'danger-full-access', '--skip-git-repo-check',
            '-c', 'web_search=cached', '-c', 'features.web_search_request=false', '-c', 'features.web_search_cached=false', '-c', 'features.apps=false', '-',
        ], `${platform}: no --ignore-user-config and no windows.sandbox setting`);
        for (const mode of ['ask_first', 'plan_only', 'auto_edit'] as const) assert.deepEqual(codexArguments({ platform, mode }), codexArguments({ platform }), `${platform} ${mode}`);
    }
    assert.deepEqual(codexArguments({ platform: 'linux', mode: 'full_access', model: 'gpt-5', resume: 'thr-1' }).slice(-5), ['--model', 'gpt-5', 'resume', 'thr-1', '-']);
});

test('the allowed tools are the skills, web search, subagents, the task list, two reply reads, each allowed jason verb and each noun\'s help; with no hook, below the floor of Full access, no verb that reads a request\'s content', () => {
    assert.deepEqual(valuesOf(claudeArguments({ ...turn, settingsFile: '/data/desktop/turns/turn-0123456789abcdef01234567.settings.json' }), '--allowedTools'), [
        ...claudeAllowedTools,
        ...fence.allowed.map((verb) => `Bash(jason ${verb}:*)`),
        ...helpNouns(fence.allowed, []).map((noun) => `Bash(jason ${noun} --help)`),
    ]);
    assert.deepEqual(valuesOf(claudeArguments(turn), '--allowedTools'), [
        ...claudeAllowedTools,
        ...withoutRequestFiles(fence.allowed).map((verb) => `Bash(jason ${verb}:*)`),
        ...helpNouns(fence.allowed, []).map((noun) => `Bash(jason ${noun} --help)`),
    ]);
    assert.deepEqual(claudeAllowedTools.filter((tool) => tool.startsWith('Bash(')), replyNoCardForms.map((form) => `Bash(${form})`));
    assert.ok(!claudeArguments(turn).includes('Bash(jason:*)'));
    for (const tool of ['Skill', 'WebSearch', 'Task', 'TodoWrite']) assert.ok(claudeAllowedTools.includes(tool), tool);
    // A web page is opened by a card: the agent reads text outsiders wrote, and a fetch could carry what it sees out in a URL.
    assert.ok(!valuesOf(claudeArguments(turn), '--allowedTools').some((rule) => rule.startsWith('WebFetch')), 'WebFetch must ask');
    for (const tool of ['Bash', 'Read', 'Write', 'Edit', 'PowerShell', 'WebFetch', 'Bash(reply:*)', 'Bash(reply --version:*)', 'Bash(reply schedule list:*)']) {
        assert.ok(!claudeAllowedTools.includes(tool), `${tool} must ask`);
    }
});

test('no allowed rule begins the spellings that ran with no prompt under one rule for all of jason', () => {
    const prefixes = valuesOf(claudeArguments(turn), '--allowedTools')
        .filter((rule) => rule.startsWith('Bash(jason') && rule.endsWith(':*)'))
        .map((rule) => rule.slice('Bash('.length, -':*)'.length));
    for (const spelling of ['jason  runtime stop', 'jason runtime\tstop', 'jason approval --actor human:x approve apr_A', 'jason @args.txt', 'jason export --stop', 'jason import --replace backup.zip']) {
        assert.ok(!prefixes.some((prefix) => spelling.startsWith(prefix)), spelling);
    }
    assert.ok(prefixes.every((prefix) => prefix.startsWith('jason ') && prefix.length > 'jason '.length), 'a rule for all of jason');
});

test('in Plan only the host\'s argv carries every deny-list entry as a disallowed tool, and a jason command that starts with an option', () => {
    const disallowed = valuesOf(realTurn('plan_only'), '--disallowedTools');
    assert.ok(entries.length > 10);
    for (const entry of entries) assert.ok(disallowed.includes(`Bash(jason ${entry}:*)`), `${entry} is not fenced`);
    assert.ok(disallowed.includes('Bash(jason -*)'));
});

test('in Plan only a Claude turn is denied adding a role and linking a project\'s folder and is not allowed either: the plan list\'s 48 verbs are allowed', () => {
    const args = realTurn('plan_only');
    const disallowed = valuesOf(args, '--disallowedTools');
    assert.ok(disallowed.includes('Bash(jason role add:*)'));
    assert.ok(disallowed.includes('Bash(jason project link:*)'));
    const allowed = valuesOf(args, '--allowedTools').filter((rule) => rule.startsWith('Bash(jason ') && rule.endsWith(':*)'));
    assert.ok(!allowed.includes('Bash(jason role add:*)'));
    assert.ok(!allowed.includes('Bash(jason project link:*)'));
    assert.ok(allowed.includes('Bash(jason role list:*)'));
    assert.ok(allowed.includes('Bash(jason project list:*)'));
    assert.equal(allowed.length, 48);
});

test('each noun with a verb on the allow list or the plan list has its help allowed, exactly and in every mode, and the deny rules are the same as before but where the hook rides', () => {
    const nouns = helpNouns(fence.allowed, fence.reads);
    assert.deepEqual(nouns, ['approval', 'audience', 'block', 'campaign', 'contact', 'decision', 'events', 'journal', 'launches', 'operation', 'plugin', 'preference', 'project', 'reply', 'report', 'role', 'rolenote', 'route', 'sender', 'subscription', 'suppression', 'workitem']);
    const rules = nouns.map((noun) => `Bash(jason ${noun} --help)`);
    const denied = valuesOf(claudeArguments({ ...turn, reads: fence.reads }), '--disallowedTools');
    for (const mode of ['ask_first', 'auto_edit', 'plan_only', 'full_access'] as const) {
        const args = claudeArguments({ ...turn, reads: fence.reads, mode, settingsFile: '/data/desktop/turns/turn-0123456789abcdef01234567.settings.json' });
        const help = valuesOf(args, '--allowedTools').filter((rule) => rule.endsWith(' --help)'));
        assert.deepEqual(help, rules, mode);
        // Every jason that starts with an option stays refused by the host where no hook rides the turn, root help
        // included: Plan only, and Ask first below the floor of Full access. Where the hook rides, the model judges it.
        const refused = valuesOf(args, '--disallowedTools');
        assert.equal(refused.includes('Bash(jason -*)'), mode === 'plan_only', mode);
        // Full access keeps the PowerShell tool, as a terminal's session does (`fullAccessRemovedTools`).
        for (const rule of denied.filter((rule) => (mode !== 'full_access' || rule !== 'PowerShell') && (mode === 'plan_only' || rule !== 'Bash(jason -*)'))) assert.ok(refused.includes(rule), `${mode} keeps ${rule}`);
    }
    assert.ok(denied.includes('Bash(jason -*)'), 'below the floor');
    // Only `--help`, and no rule for all of a noun, the root's help or a noun the deny list takes away whole.
    const allowed = valuesOf(claudeArguments(turn), '--allowedTools');
    for (const rule of ['Bash(jason --help)', 'Bash(jason -h)', 'Bash(jason campaign -h)', 'Bash(jason campaign --help:*)', 'Bash(jason campaign:*)', 'Bash(jason runtime --help)', 'Bash(jason profile --help)', 'Bash(jason update --help)', 'Bash(jason skills --help)', 'Bash(jason ui --help)', 'Bash(jason session --help)', 'Bash(jason status --help)', 'Bash(jason logs --help)']) {
        assert.ok(!allowed.includes(rule), rule);
    }
});

/** A Claude turn's command line in a mode, under the fence a real turn of that mode runs under (`modeFence`). */
function realTurn(mode: ChatMode): string[] {
    const used = modeFence(fence, mode);
    return claudeArguments({ ...turn, denied: used.commands, allowed: used.allowed, reads: used.reads, mode, settingsFile: '/data/desktop/turns/turn-0123456789abcdef01234567.settings.json' });
}

test('a Claude turn is denied starting a campaign in Plan only, and outside it the host runs it on the person\'s word; every mode keeps the acts that stop reaching a person', () => {
    for (const mode of ['ask_first', 'auto_edit', 'plan_only', 'full_access'] as const) {
        const args = realTurn(mode);
        assert.equal(valuesOf(args, '--disallowedTools').includes('Bash(jason campaign start:*)'), mode === 'plan_only', mode);
        assert.equal(valuesOf(args, '--allowedTools').includes('Bash(jason campaign start:*)'), mode !== 'plan_only', mode);
    }
    for (const mode of ['ask_first', 'auto_edit', 'full_access'] as const) {
        const allowed = valuesOf(realTurn(mode), '--allowedTools');
        for (const verb of ['campaign pause', 'suppression add', 'workitem cancel']) assert.ok(allowed.includes(`Bash(jason ${verb}:*)`), `${mode} ${verb}`);
        assert.ok(!allowed.includes('Bash(jason reply record:*)'), `${mode}: a reply's verdict can let sends go, so it is the person's card`);
    }
});

test('a Claude turn is denied archiving a campaign in Plan only, and outside it the host neither runs nor denies it: it is the mode\'s; pausing one runs in every mode but Plan only\'s reads', () => {
    for (const mode of ['ask_first', 'auto_edit', 'plan_only', 'full_access'] as const) {
        const args = realTurn(mode);
        assert.equal(valuesOf(args, '--disallowedTools').includes('Bash(jason campaign archive:*)'), mode === 'plan_only', mode);
        assert.ok(!valuesOf(args, '--allowedTools').includes('Bash(jason campaign archive:*)'), mode);
        assert.equal(valuesOf(args, '--allowedTools').includes('Bash(jason campaign pause:*)'), mode !== 'plan_only', mode);
    }
});

test('the PowerShell and Monitor tools are taken out of every turn by a bare rule, so the one shell is the fenced one', () => {
    for (const args of [claudeArguments(turn), claudeArguments({ ...turn, resume: 'ses-1', addDirs: ['/c'], dataRules: ['Read(//d/config)'] })]) {
        const disallowed = valuesOf(args, '--disallowedTools');
        for (const tool of ['PowerShell', 'Monitor']) {
            assert.equal(disallowed.filter((rule) => rule === tool).length, 1, tool);
            assert.ok(!valuesOf(args, '--allowedTools').some((rule) => rule.startsWith(tool)), tool);
        }
    }
});

test('the data rules join the disallowed tools after the deny list', () => {
    const rules = ['Read(//data/config)', 'Read(//data/config/**)'];
    const disallowed = valuesOf(claudeArguments({ ...turn, dataRules: rules }), '--disallowedTools');
    assert.deepEqual(disallowed.slice(-2), rules);
});

test('each allowed and disallowed rule is an argument of its own, so a comma in a data path never splits a rule', () => {
    const rules = ['Read(//Users/a,b/.jason/config)', 'Read(//Users/a,b/.jason/config/**)'];
    const args = claudeArguments({ ...turn, dataRules: rules });
    assert.equal(args.filter((arg) => arg === '--allowedTools').length, 1);
    assert.equal(args.filter((arg) => arg === '--disallowedTools').length, 1);
    for (const rule of [...claudeAllowedTools, ...withoutRequestFiles(fence.allowed).map((verb) => `Bash(jason ${verb}:*)`), ...rules]) assert.equal(args.filter((arg) => arg === rule).length, 1, rule);
    assert.deepEqual(valuesOf(args, '--disallowedTools').slice(-2), rules);
});

test('the campaign\'s and the project\'s folders are added one --add-dir each; a model and a session are passed when given', () => {
    const args = claudeArguments({ ...turn, addDirs: ['/h/projects/acme/campaigns/winter', '/h/projects/acme'], model: 'opus', resume: 'ses-42' });
    const added = args.flatMap((arg, i) => (arg === '--add-dir' ? [args[i + 1]] : []));
    assert.deepEqual(added, ['/h/projects/acme/campaigns/winter', '/h/projects/acme']);
    assert.equal(valueOf(args, '--model'), 'opus');
    assert.equal(valueOf(args, '--resume'), 'ses-42');
    const first = claudeArguments(turn);
    assert.ok(!first.includes('--add-dir') && !first.includes('--model') && !first.includes('--resume'));
});

test('a resume that forks passes --fork-session right after its session; a fork with no resume, or none asked for, passes nothing', () => {
    const forked = claudeArguments({ ...turn, resume: 'ses-42', fork: true });
    assert.deepEqual(forked.slice(forked.indexOf('--resume'), forked.indexOf('--resume') + 3), ['--resume', 'ses-42', '--fork-session']);
    assert.equal(forked.filter((arg) => arg === '--fork-session').length, 1);
    assert.ok(!claudeArguments({ ...turn, resume: 'ses-42' }).includes('--fork-session'));
    assert.ok(!claudeArguments({ ...turn, resume: 'ses-42', fork: false }).includes('--fork-session'));
    assert.ok(!claudeArguments({ ...turn, fork: true }).includes('--fork-session'));
});

test('a Codex turn runs exec with JSON events in the read-only sandbox, resumed by its thread, the prompt from stdin', () => {
    assert.deepEqual(codexArguments({ platform: 'linux', model: 'gpt-5', resume: 'thr-1' }), [
        'exec', '--json', '--sandbox', 'read-only', '--skip-git-repo-check', '--ignore-user-config', '-c', 'web_search=cached', '-c', 'features.web_search_request=false', '-c', 'features.web_search_cached=false', '-c', 'features.apps=false', '--model', 'gpt-5', 'resume', 'thr-1', '-',
    ]);
});

test('a Codex turn searches the web from OpenAI\'s cached index on every turn, resumed or not, and never live', () => {
    for (const shape of [{}, { model: 'gpt-6.1-sol', effort: 'high' as const }, { resume: 'thr-1' }, { model: 'gpt-5', resume: 'thr-1' }]) {
        const args = codexArguments({ ...shape, platform: 'linux' });
        const settings = args.flatMap((arg, i) => (args[i - 1] === '-c' ? [arg] : []));
        assert.deepEqual(settings.filter((setting) => setting.startsWith('web_search')), ['web_search=cached'], JSON.stringify(shape));
        assert.deepEqual(settings.filter((setting) => setting.includes('web_search')), [...codexSearchSettings], JSON.stringify(shape));
        assert.ok(!args.includes('--search'), 'the flag that sets live search');
        assert.ok(args.indexOf('web_search=cached') < (args.includes('resume') ? args.indexOf('resume') : args.length - 1), 'before the resumed thread');
    }
    // The naming run keeps no tool: its search stays off.
    assert.ok(codexNamingArguments(null).includes('web_search=disabled'));
    assert.ok(!codexNamingArguments(null).includes('web_search=cached'));
});

test('on a Codex that predates the top-level key, the legacy toggles are passed off, so no legacy setting of the person\'s makes a turn search live', () => {
    assert.deepEqual(codexSearchSettings, ['web_search=cached', 'features.web_search_request=false', 'features.web_search_cached=false']);
    for (const shape of [{}, { resume: 'thr-1' }, { model: 'gpt-6.1-sol', effort: 'low' as const, resume: 'thr-1' }]) {
        const args = codexArguments({ ...shape, platform: 'linux' });
        for (const setting of codexSearchSettings) assert.equal(args.filter((arg, i) => args[i - 1] === '-c' && arg === setting).length, 1, setting);
        // The two toggles whose meaning beside the top-level key the reference does not state are left alone.
        assert.ok(!args.some((arg) => arg.startsWith('features.web_search=') || arg.startsWith('tools.web_search')), JSON.stringify(shape));
    }
});

test('every Claude Code turn asks about every fetch, so a page of a host Claude Code preapproves still reaches the permission model', () => {
    const settings = JSON.parse(valueOf(claudeArguments(turn), '--settings') ?? '{}') as { permissions?: { ask?: unknown; allow?: unknown; deny?: unknown } };
    assert.deepEqual(settings.permissions?.ask, ['WebFetch(domain:*)']);
    assert.equal(settings.permissions?.allow, undefined);
    assert.equal(settings.permissions?.deny, undefined);
    // Fetching stays possible: neither form of the rule is denied, which would take the tool away or refuse each page.
    const disallowed = valuesOf(claudeArguments(turn), '--disallowedTools');
    assert.ok(!disallowed.some((rule) => rule.startsWith('WebFetch')));
});

test('an effort reaches each host as its own flag on every turn that names one, resumed or not, and nothing when none is named', () => {
    for (const resume of [undefined, 'ses-1']) {
        const args = claudeArguments({ ...turn, model: 'opus', effort: 'xhigh', resume });
        assert.equal(valueOf(args, '--effort'), 'xhigh');
        assert.equal(args.filter((arg) => arg === '--effort').length, 1);
    }
    assert.ok(!claudeArguments({ ...turn, model: 'opus' }).includes('--effort'));
    assert.deepEqual(codexArguments({ platform: 'linux', model: 'gpt-6.1-sol', effort: 'high', resume: 'thr-1' }), [
        'exec', '--json', '--sandbox', 'read-only', '--skip-git-repo-check', '--ignore-user-config', '-c', 'web_search=cached', '-c', 'features.web_search_request=false', '-c', 'features.web_search_cached=false', '-c', 'features.apps=false', '--model', 'gpt-6.1-sol', '-c', 'model_reasoning_effort=high', 'resume', 'thr-1', '-',
    ]);
    assert.ok(!codexArguments({ platform: 'linux', model: 'gpt-6.1-sol' }).some((arg) => arg.startsWith('model_reasoning_effort')));
});

test('a word outside the five levels never reaches a host, ultracode and ultra among them', () => {
    for (const effort of ['ultracode', 'ultra', 'HIGH', '--yolo', '']) {
        assert.throws(() => claudeArguments({ ...turn, model: 'opus', effort: effort as never }), { message: 'That effort is not one the desktop passes to a host.' }, effort);
        assert.throws(() => codexArguments({ platform: 'linux', model: 'gpt-6.1-sol', effort: effort as never }), { message: 'That effort is not one the desktop passes to a host.' }, effort);
    }
});

test('an inherited CLAUDE_CODE_EFFORT_LEVEL, which overrides --effort, is withheld from a turn that names an effort and kept on one that does not', () => {
    const base = { PATH: '/x', CLAUDE_CODE_EFFORT_LEVEL: 'max', claude_code_effort_level: 'low' };
    for (const program of ['claude', 'codex'] as const) {
        const named = hostEnvironment(base, { platform: 'darwin', bundleVersion: null, bundle: '/b', data: null, program, keyed: false, provider: {}, effortNamed: true });
        assert.ok(!Object.keys(named).some((name) => name.toUpperCase() === 'CLAUDE_CODE_EFFORT_LEVEL'), program);
        const plain = hostEnvironment(base, { platform: 'darwin', bundleVersion: null, bundle: '/b', data: null, program, keyed: false, provider: {} });
        assert.equal(plain.CLAUDE_CODE_EFFORT_LEVEL, 'max', program);
    }
});

test('an absolute path is spelled as Claude Code\'s file rules spell one, on both platforms', () => {
    assert.equal(rulePath('win32', 'C:\\Users\\a b\\.jason\\config'), '//c/Users/a b/.jason/config');
    assert.equal(rulePath('win32', 'd:/x/'), '//d/x');
    assert.equal(rulePath('darwin', '/Users/a/.jason/run'), '//Users/a/.jason/run');
    assert.equal(rulePath('darwin', '/Users/a/[x]*?!#'), '//Users/a/\\[x\\]\\*\\?\\!\\#');
});

/** The folders and files the data rules refuse, one per entry, from the four rules each one gets. */
const targetsOf = (rules: readonly string[]) => [...new Set(rules.map((rule) => rule.replace(/^(?:Read|Edit)\((.*?)(?:\/\*\*)?\)$/, '$1')))];

test('the data rules refuse every entry of the data directory but desktop, and every entry of desktop but the chat folder', () => {
    const rules = dataRules('darwin', '/Users/a/.jason', ['config', 'run', 'jason.db', 'desktop', 'Desktop'], ['settings.json', 'chat', 'provider-keys', 'notes.txt']);
    // On macOS each folder is named under the data volume's prefix too, the same folder by a firmlink.
    const plain = targetsOf(rules).filter((target) => !target.startsWith('//System/Volumes/Data/'));
    assert.deepEqual(targetsOf(rules).filter((target) => target.startsWith('//System/Volumes/Data/')), plain.map((target) => `//System/Volumes/Data${target.slice(1)}`));
    assert.deepEqual(plain, [
        ...['config', 'run', 'state', 'logs', 'plugins', 'ui', 'work', 'skills', 'update', 'doctor', 'autostart', 'setup', 'layout.json', 'claude-code'].map((name) => `//Users/a/.jason/${name}`),
        '//Users/a/.jason/jason.db',
        ...['settings.json', 'provider-keys', 'electron', 'turns', 'rollback', 'bundle', 'conversations', 'conversations-stamped', 'claude-keyed', 'codex-keyed', 'models.json', 'reply-account-notes.json', 'skills-records', 'chats', 'chat-full', 'chat-full-ended', 'chat-full-records', 'full-access.json', 'full-access-taken-back', 'window-pairing.json', 'mode', 'demo-start-over', 'machine-setup.json'].map((name) => `//Users/a/.jason/desktop/${name}`),
        '//Users/a/.jason/desktop/notes.txt',
    ]);
    assert.deepEqual(rules.slice(0, 4), ['Read(//Users/a/.jason/config)', 'Read(//Users/a/.jason/config/**)', 'Edit(//Users/a/.jason/config)', 'Edit(//Users/a/.jason/config/**)']);
    const windows = targetsOf(dataRules('win32', 'C:\\d', ['CONFIG'], ['CHAT', 'Turns']));
    assert.ok(windows.includes('//c/d/CONFIG') && windows.includes('//c/d/config') && windows.includes('//c/d/desktop/Turns'));
    assert.ok(!windows.some((target) => /chat$/i.test(target)));
});

test('the data rules name the known entries even before they exist, so one made during a turn is refused too', () => {
    assert.deepEqual(targetsOf(dataRules('linux', '/home/a/.jason', [], [])), [
        ...['config', 'run', 'state', 'logs', 'plugins', 'ui', 'work', 'skills', 'update', 'doctor', 'autostart', 'setup', 'layout.json', 'claude-code'].map((name) => `//home/a/.jason/${name}`),
        ...['settings.json', 'provider-keys', 'electron', 'turns', 'rollback', 'bundle', 'conversations', 'conversations-stamped', 'claude-keyed', 'codex-keyed', 'models.json', 'reply-account-notes.json', 'skills-records', 'chats', 'chat-full', 'chat-full-ended', 'chat-full-records', 'full-access.json', 'full-access-taken-back', 'window-pairing.json', 'mode', 'demo-start-over', 'machine-setup.json'].map((name) => `//home/a/.jason/desktop/${name}`),
    ]);
});

test('in a demo run the data rules refuse the person\'s data directory and harness root whole, and in the person\'s own installation nothing more', () => {
    const live = dataRules('linux', '/home/a/.jason-demo', ['config'], ['chat']);
    const demo = dataRules('linux', '/home/a/.jason-demo', ['config'], ['chat'], undefined, ['/home/a/.jason', '/home/a/Jason']);
    assert.deepEqual(demo.slice(0, live.length), live);
    assert.deepEqual(demo.slice(live.length), [
        'Read(//home/a/.jason)', 'Read(//home/a/.jason/**)', 'Edit(//home/a/.jason)', 'Edit(//home/a/.jason/**)',
        'Read(//home/a/Jason)', 'Read(//home/a/Jason/**)', 'Edit(//home/a/Jason)', 'Edit(//home/a/Jason/**)',
    ]);
    assert.deepEqual(dataRules('linux', '/home/a/.jason', [], [], undefined, []), dataRules('linux', '/home/a/.jason', [], []));
    const windows = dataRules('win32', 'C:\\Users\\a\\.jason-demo', [], [], { id: 'conv_01JD0000000000000000000000', present: ['conv_01JD0000000000000000000000'] }, ['C:\\Users\\a\\.jason', 'C:\\Users\\a\\Jason']);
    for (const rule of ['Read(//c/Users/a/.jason/**)', 'Edit(//c/Users/a/.jason)', 'Edit(//c/Users/a/Jason/**)']) assert.ok(windows.includes(rule), rule);
});

test('a Claude Code turn neither reads nor edits the record of a conversation: the data rules name the conversations folder whether it exists or not', () => {
    const rules = dataRules('linux', '/home/a/.jason', [], []);
    for (const rule of ['Read', 'Edit']) {
        assert.ok(rules.includes(`${rule}(//home/a/.jason/desktop/conversations)`), rule);
        assert.ok(rules.includes(`${rule}(//home/a/.jason/desktop/conversations/**)`), rule);
    }
});

test('every entry the desktop names in its folder but the chat folder is a known entry, so the data rules cover it before it exists', () => {
    const data = join('/home', 'a', '.jason');
    const paths = desktopPaths(data);
    const named = Object.values(paths)
        .filter((path) => dirname(path) === paths.desktop && path !== paths.chat)
        .map((path) => path.slice(paths.desktop.length + 1));
    assert.ok(named.includes('rollback') && named.includes('bundle'), named.join(' '));
    assert.deepEqual(named.filter((name) => !knownDesktopEntries.includes(name)), []);
});

test('every top-level entry the runtime\'s paths and the command line write in the data directory is a known entry', () => {
    const dotnet = join(here, '..', '..', 'dotnet', 'src');
    const names = new Set<string>();
    const add = (text: string, pattern: RegExp) => {
        for (const match of text.matchAll(pattern)) names.add(match[1] ?? '');
    };
    add(readFileSync(join(dotnet, 'Jason.Contracts', 'Discovery', 'JasonPaths.cs'), 'utf8'), /Path\.Combine\(Root, "([^"]+)"/g);
    add(readFileSync(join(dotnet, 'Jason.Contracts', 'Update', 'UpdateLedger.cs'), 'utf8'), /DirectoryName = "([^"]+)"/g);
    const cli = join(dotnet, 'Jason.Cli');
    for (const file of readdirSync(cli, { recursive: true, encoding: 'utf8' }).filter((name) => name.endsWith('.cs'))) {
        const text = readFileSync(join(cli, file), 'utf8');
        add(text, /DirectoryName = "([^"]+)"/g);
        add(text, /Path\.Combine\((?:dataDirectory|data|paths\.Root|env\.Paths\.Root), "([^"]+)"/g);
    }
    // A repository's .git is only looked for, to refuse removing a data directory under version control; nothing writes it.
    names.delete('.git');
    for (const name of ['autostart', 'update', 'doctor', 'state', 'config']) assert.ok(names.has(name), [...names].join(' '));
    assert.deepEqual([...names].filter((name) => !knownDataEntries.includes(name)), []);
});

test('the known data entries are the names JasonPaths puts in the data directory, as data-layouts.json carries them, with doctor added and desktop taken out', () => {
    const layouts = JSON.parse(readFileSync(join(here, '..', 'data-layouts.json'), 'utf8')) as { own_entries: string[] };
    // `doctor` is where `jason doctor` writes, which a purge does not take; `desktop` is the desktop's own folder, which
    // the rules name entry by entry instead, so that the chat folder in it stays open.
    const expected = [...layouts.own_entries.filter((name) => name !== 'desktop'), 'doctor'];
    assert.deepEqual([...knownDataEntries].sort(), [...expected].sort());
    assert.equal(new Set(knownDataEntries).size, knownDataEntries.length);
    for (const name of ['setup', 'layout.json', 'claude-code']) assert.ok(knownDataEntries.includes(name), name);
});

test('the host\'s own rules refuse Read and Edit of setup/, layout.json and claude-code/, and of everything under them, in every mode, before any exists', () => {
    for (const platform of ['linux', 'darwin', 'win32'] as const) {
        const data = platform === 'win32' ? 'C:\\Users\\a\\.jason' : '/home/a/.jason';
        const rules = dataRules(platform, data, [], []);
        for (const mode of ['ask_first', 'plan_only', 'auto_edit', 'full_access'] as const) {
            const args = claudeArguments({ ...turn, mode, dataRules: rules, ...(mode === 'full_access' ? { settingsFile: '/data/desktop/turns/turn-1.settings.json' } : {}) });
            const refused = args.slice(args.indexOf('--disallowedTools'), args.indexOf('--settings'));
            // claude-code/ holds the file that names the program a press under Claude Code's cards starts: no turn writes it.
            for (const name of ['setup', 'layout.json', 'claude-code']) {
                const rule = rulePath(platform, platform === 'win32' ? `${data}\\${name}` : `${data}/${name}`);
                for (const each of [`Read(${rule})`, `Read(${rule}/**)`, `Edit(${rule})`, `Edit(${rule}/**)`]) assert.ok(refused.includes(each), `${platform} ${mode}: ${each}`);
            }
        }
    }
});

test('the host\'s environment puts the bundled jason first on PATH and names the data directory', () => {
    const env = hostEnvironment({ Path: '/usr/bin:/bin', HOME: '/h', JASON_DATA_DIR: '/old' }, { platform: 'darwin', bundleVersion: null, bundle: '/app/bundle', data: '/d', program: 'codex', keyed: false, provider: {} });
    assert.equal(env.PATH, '/app/bundle:/usr/bin:/bin');
    assert.equal(Object.keys(env).filter((name) => name.toUpperCase() === 'PATH').length, 1);
    assert.equal(env.JASON_DATA_DIR, '/d');
    assert.equal(env.HOME, '/h');
    assert.equal(hostEnvironment({ PATH: 'C:\\w' }, { platform: 'win32', bundleVersion: null, bundle: 'C:\\b', data: null, program: 'codex', keyed: false, provider: {} }).PATH, 'C:\\b;C:\\w');
    assert.equal('JASON_DATA_DIR' in hostEnvironment({ PATH: '/x' }, { platform: 'darwin', bundleVersion: null, bundle: '/b', data: null, program: 'codex', keyed: false, provider: {} }), false);
});

test('every host\'s turn carries JASON_CHAT_TURN in every mode, and JASON_CONFINED on every turn that can only read and propose, Plan only on any host and every Codex turn outside Full access, whatever the desktop inherited in any letter case', () => {
    for (const program of ['claude', 'codex'] as const) {
        for (const platform of ['win32', 'darwin', 'linux'] as const) {
            for (const mode of ['ask_first', 'auto_edit', 'full_access', 'plan_only', undefined] as const) {
                for (const inherited of [{}, { JASON_CONFINED: '1', JASON_CHAT_TURN: '' }, { jason_confined: '0', jason_chat_turn: '0' }, { Jason_Confined: '', Jason_Chat_Turn: 'x' }]) {
                    const env = hostEnvironment({ PATH: '/x', ...inherited }, { platform, bundleVersion: null, bundle: '/b', data: null, program, keyed: false, provider: {}, ...(mode === undefined ? {} : { mode }) });
                    const said = `${program} ${platform} ${mode} ${JSON.stringify(inherited)}`;
                    assert.deepEqual(Object.entries(env).filter(([name]) => name.toUpperCase() === 'JASON_CHAT_TURN'), [['JASON_CHAT_TURN', '1']], said);
                    const confined = mode === 'plan_only' || (program === 'codex' && mode !== undefined && mode !== 'full_access');
                    assert.deepEqual(Object.entries(env).filter(([name]) => name.toUpperCase() === 'JASON_CONFINED'), confined ? [['JASON_CONFINED', '1']] : [], said);
                }
            }
        }
    }
});

test('a Claude turn is denied, by the host itself, any command that names JASON_CHAT_TURN, in every mode', () => {
    for (const mode of ['ask_first', 'plan_only', 'auto_edit', 'full_access'] as const) {
        assert.equal(valuesOf(claudeArguments({ ...turn, mode, settingsFile: '/data/desktop/turns/turn.settings.json' }), '--disallowedTools').filter((rule) => rule === 'Bash(*JASON_CHAT_TURN*)').length, 1, mode);
    }
});

test('every host\'s environment carries the harness\'s label for reply-cli, built from the bundle\'s version, in place of an inherited one in any letter case', () => {
    for (const program of ['claude', 'codex'] as const) {
        for (const keyed of [false, true]) {
            for (const inherited of [{}, { REPLY_CLIENT: 'someone-else/1.0' }, { reply_client: 'someone-else/1.0' }, { Reply_Client: 'other/2', REPLY_CLIENT: 'someone-else/1.0' }]) {
                const env = hostEnvironment({ PATH: '/x', ...inherited }, { platform: 'win32', bundleVersion: '0.35.0-rc.1+4f2a9c1', bundle: '/b', data: null, program, keyed, provider: keyed ? { ANTHROPIC_API_KEY: 'k' } : {} });
                assert.deepEqual(Object.entries(env).filter(([name]) => name.toUpperCase() === 'REPLY_CLIENT'), [['REPLY_CLIENT', 'jason-harness/0.35.0-rc.1']], `${program} ${keyed} ${JSON.stringify(inherited)}`);
            }
        }
    }
});

test('with no bundle version a host\'s environment carries no label for reply-cli, not even an inherited one', () => {
    for (const program of ['claude', 'codex'] as const) {
        const env = hostEnvironment({ PATH: '/x', REPLY_CLIENT: 'someone-else/1.0', reply_client: 'other/2' }, { platform: 'darwin', bundleVersion: null, bundle: '/b', data: null, program, keyed: false, provider: {} });
        assert.deepEqual(Object.keys(env).filter((name) => name.toUpperCase() === 'REPLY_CLIENT'), [], program);
    }
});

test('a Claude turn is denied, by the host itself, any command that names JASON_CONFINED', () => {
    assert.ok(valuesOf(claudeArguments(turn), '--disallowedTools').includes('Bash(*JASON_CONFINED*)'));
});

test('a Claude turn is denied, by the host itself, any command that names JASON_ATTEMPT_ID, in every mode', () => {
    for (const mode of ['ask_first', 'plan_only', 'auto_edit', 'full_access'] as const) {
        assert.equal(valuesOf(claudeArguments({ ...turn, mode, settingsFile: '/data/desktop/turns/turn.settings.json' }), '--disallowedTools').filter((rule) => rule === 'Bash(*JASON_ATTEMPT_ID*)').length, 1, mode);
    }
});

test('no host\'s environment carries an attempt id the desktop inherited, in any letter case: a chat turn is never a run', () => {
    for (const program of ['claude', 'codex'] as const) {
        for (const platform of ['win32', 'darwin', 'linux'] as const) {
            const env = hostEnvironment({ PATH: '/x', JASON_ATTEMPT_ID: 'att_A', jason_attempt_id: 'att_B', Jason_Attempt_Id: 'att_C' }, { platform, bundleVersion: null, bundle: '/b', data: null, program, keyed: false, provider: {} });
            assert.deepEqual(Object.keys(env).filter((name) => name.toUpperCase() === 'JASON_ATTEMPT_ID'), [], `${program} ${platform}`);
        }
    }
});

test('the host\'s environment never carries a plugin\'s configuration nor CLAUDE_AUTO_BACKGROUND_TASKS', () => {
    const env = hostEnvironment(
        { PATH: '/x', JASON_Plugins__slack__Token: 'xoxb-planted', jason_plugins__grants__reply: 'y', CLAUDE_AUTO_BACKGROUND_TASKS: '1', claude_auto_background_tasks: '1', JASON_Harness__Root: '/h/Jason' },
        { platform: 'darwin', bundleVersion: null, bundle: '/b', data: '/d', program: 'codex', keyed: false, provider: {} },
    );
    assert.deepEqual(Object.keys(env).sort(), ['JASON_CHAT_TURN', 'JASON_DATA_DIR', 'JASON_Harness__Root', 'PATH']);
    assert.ok(!JSON.stringify(env).includes('xoxb-planted'));
});

test('a desktop started from inside a Claude Code session hands the host none of that session\'s markers, and keeps a person\'s configuration', () => {
    const env = hostEnvironment({ PATH: '/x', ...plantedMarkers, claudecode: '1', ...plantedConfiguration }, { platform: 'darwin', bundleVersion: null, bundle: '/b', data: null, program: 'claude', keyed: false, provider: {} });
    assert.deepEqual(markersIn(Object.keys(env)), []);
    assert.deepEqual(Object.keys(env).sort(), ['PATH', 'JASON_CHAT_TURN', 'CLAUDE_CODE_SUBPROCESS_ENV_SCRUB', 'CLAUDE_BASH_MAINTAIN_PROJECT_WORKING_DIR', 'CLAUDE_CODE_DISABLE_BACKGROUND_TASKS', ...Object.keys(plantedConfiguration)].sort());
    for (const [name, value] of Object.entries(plantedConfiguration)) assert.equal(env[name], value, name);
    assert.ok(!JSON.stringify(env).includes('planted-messaging-token'));
});

test('what a hooked turn\'s settings set of its environment is, for each name the desktop decides, the value the turn\'s environment holds or an empty one where it withholds it: never the scrub, a provider\'s variable or a key', () => {
    const inherited = {
        Path: '/usr/bin',
        HOME: '/h',
        JASON_DATA_DIR: '/old',
        JASON_CHAT_TURN: '0',
        JASON_CONFINED: '1',
        JASON_ATTEMPT_ID: 'att_planted',
        CLAUDE_AUTO_BACKGROUND_TASKS: '1',
        CLAUDE_CODE_EFFORT_LEVEL: 'low',
        CLAUDE_CODE_SUBPROCESS_ENV_SCRUB: '1',
        ...plantedMarkers,
        ...plantedConfiguration,
    };
    const shapes = [
        { mode: 'full_access' as const, home: '/turn-home', effortNamed: true, data: '/d' },
        { mode: 'full_access' as const, data: null },
        { mode: 'ask_first' as const, effortNamed: true, data: '/d' },
        { mode: 'auto_edit' as const, data: null },
    ];
    for (const platform of ['win32', 'darwin', 'linux'] as const) {
        for (const { mode, data, ...options } of shapes) {
            for (const keyed of [false, true]) {
                const provider: Record<string, string> = keyed ? { ANTHROPIC_API_KEY: 'sk-planted-pinned', CLAUDE_CONFIG_DIR: '/keyed' } : {};
                const env = hostEnvironment(inherited, { platform, bundleVersion: null, bundle: '/b', data, program: 'claude', keyed, provider, mode, ...options });
                const pins = pinnedEnvironment(env, options);
                const said = `${platform} ${mode} ${JSON.stringify(options)} ${keyed}`;
                const expected = [
                    'PATH',
                    'JASON_DATA_DIR',
                    'JASON_CHAT_TURN',
                    'JASON_CONFINED',
                    'JASON_ATTEMPT_ID',
                    'CLAUDE_BASH_MAINTAIN_PROJECT_WORKING_DIR',
                    'CLAUDE_CODE_DISABLE_BACKGROUND_TASKS',
                    'CLAUDE_AUTO_BACKGROUND_TASKS',
                    ...Object.keys(plantedMarkers),
                    'REPLY_CLIENT',
                    ...('home' in options ? ['HOME'] : []),
                    ...('effortNamed' in options ? ['CLAUDE_CODE_EFFORT_LEVEL'] : []),
                ];
                assert.deepEqual(Object.keys(pins).sort(), expected.sort(), said);
                // Each the value the turn's environment holds, by any spelling of its name, or empty where it holds none.
                for (const [name, value] of Object.entries(pins)) {
                    assert.equal(value, Object.entries(env).find(([each]) => each.toUpperCase() === name)?.[1] ?? '', `${said} ${name}`);
                }
                assert.equal(pins.PATH, `/b${platform === 'win32' ? ';' : ':'}/usr/bin`, said);
                assert.equal(pins.JASON_CHAT_TURN, '1', said);
                assert.equal(pins.JASON_DATA_DIR, data ?? '', said);
                assert.equal(pins.CLAUDE_BASH_MAINTAIN_PROJECT_WORKING_DIR, '1', said);
                assert.equal(pins.CLAUDE_CODE_DISABLE_BACKGROUND_TASKS, '1', said);
                for (const name of ['JASON_CONFINED', 'JASON_ATTEMPT_ID', 'CLAUDE_AUTO_BACKGROUND_TASKS', 'REPLY_CLIENT', ...Object.keys(plantedMarkers)]) assert.equal(pins[name], '', `${said} ${name}`);
                if ('home' in options) assert.equal(pins.HOME, '/turn-home', said);
                if ('effortNamed' in options) assert.equal(pins.CLAUDE_CODE_EFFORT_LEVEL, '', said);
                assert.ok(!('CLAUDE_CODE_SUBPROCESS_ENV_SCRUB' in pins), said);
                assert.ok(!('ANTHROPIC_API_KEY' in pins) && !('CLAUDE_CONFIG_DIR' in pins), said);
                assert.ok(!JSON.stringify(pins).includes('sk-planted-pinned'), said);
            }
        }
    }
});

test('a hooked turn\'s settings pin every name the desktop decides of the turn\'s environment, read from what it does with a planted one, so a name it comes to set or withhold is pinned too: all but the scrub, a provider\'s variables and a plugin\'s configuration', () => {
    // Every name the sources that decide the environment spell, each planted with a value of its own, beside a person's
    // configuration: a name the desktop decides is one whose value the turn's environment does not keep as it came.
    const spelled = new Set<string>(['JASON_Plugins__Config__planted__Key']);
    for (const file of ['chat-hosts.ts', 'chat-permission-model.ts', 'session-markers.ts', 'reply-client.ts']) {
        for (const [, name] of readFileSync(join(here, '..', 'src', file), 'utf8').matchAll(/'([A-Z][A-Z0-9]*(?:_[A-Z0-9]*)*)'/g)) spelled.add(name as string);
    }
    assert.ok(['PATH', 'JASON_DATA_DIR', 'CLAUDE_AUTO_BACKGROUND_TASKS', 'REPLY_CLIENT'].every((name) => spelled.has(name)), 'the sources were read');
    const inherited: Record<string, string> = { ...plantedConfiguration };
    for (const name of spelled) inherited[name] ??= `planted-${name}`;
    const upper = (env: Readonly<Record<string, string>>) => new Map(Object.entries(env).map(([name, value]) => [name.toUpperCase(), value]));
    const before = upper(inherited);
    const shapes = [
        { home: '/turn-home', effortNamed: true },
        { effortNamed: false },
        {},
    ];
    for (const platform of ['win32', 'darwin', 'linux'] as const) {
        for (const mode of ['full_access', 'ask_first', 'auto_edit'] as const) {
            for (const options of shapes) {
                for (const data of ['/d', null]) {
                    for (const bundleVersion of ['0.49.2', null]) {
                        for (const keyed of [false, true]) {
                            const provider: Record<string, string> = keyed ? { ANTHROPIC_API_KEY: 'sk-planted-pinned', CLAUDE_CONFIG_DIR: '/keyed' } : {};
                            const shape = { platform, bundleVersion, bundle: '/b', data, program: 'claude' as const, mode, ...options };
                            const env = hostEnvironment(inherited, { ...shape, keyed, provider });
                            const after = upper(env);
                            const decided = [...new Set([...before.keys(), ...after.keys()])].filter((name) => before.get(name) !== after.get(name));
                            // What the same turn on the person's own sign-in decides: the rest a keyed turn decides is a
                            // provider's, and a keyed turn loads no settings file of the person's (`claudeArguments`).
                            const signedIn = keyed ? upper(hostEnvironment(inherited, { ...shape, keyed: false, provider: {} })) : after;
                            const providers = (name: string) => keyed && before.get(name) === signedIn.get(name);
                            const expected = decided.filter((name) => name !== 'CLAUDE_CODE_SUBPROCESS_ENV_SCRUB' && !name.startsWith('JASON_PLUGINS__') && !providers(name) && !(name in provider));
                            const pins = pinnedEnvironment(env, options);
                            const said = `${platform} ${mode} ${JSON.stringify(options)} ${String(data)} ${String(bundleVersion)} ${keyed}`;
                            assert.deepEqual(Object.keys(pins).sort(), expected.sort(), said);
                            for (const [name, value] of Object.entries(pins)) assert.equal(value, after.get(name) ?? '', `${said} ${name}`);
                        }
                    }
                }
            }
        }
    }
});

test('a key provider\'s variables are added to the host\'s environment over the desktop\'s own', () => {
    const env = hostEnvironment({ PATH: '/x', ANTHROPIC_BASE_URL: 'https://elsewhere' }, { platform: 'darwin', bundleVersion: null, bundle: '/b', data: null, program: 'claude', keyed: true, provider: { ANTHROPIC_AUTH_TOKEN: 'k', ANTHROPIC_BASE_URL: 'https://api.deepseek.com/anthropic' } });
    assert.equal(env.ANTHROPIC_AUTH_TOKEN, 'k');
    assert.equal(env.ANTHROPIC_BASE_URL, 'https://api.deepseek.com/anthropic');
});

/** What a person's shell may already say about which provider and credentials Claude Code and Codex use. */
const inheritedClaudeProvider: Readonly<Record<string, string>> = {
    ANTHROPIC_API_KEY: 'sk-inherited-anthropic',
    ANTHROPIC_AUTH_TOKEN: 'inherited-auth-token',
    ANTHROPIC_BASE_URL: 'https://inherited.example',
    ANTHROPIC_MODEL: 'inherited-model',
    ANTHROPIC_DEFAULT_OPUS_MODEL: 'inherited-opus',
    ANTHROPIC_DEFAULT_SONNET_MODEL: 'inherited-sonnet',
    ANTHROPIC_DEFAULT_HAIKU_MODEL: 'inherited-haiku',
    ANTHROPIC_SMALL_FAST_MODEL: 'inherited-small',
    CLAUDE_CODE_USE_BEDROCK: '1',
    CLAUDE_CODE_USE_VERTEX: '1',
    CLAUDE_CODE_USE_FOUNDRY: '1',
    CLAUDE_CODE_OAUTH_TOKEN: 'inherited-oauth',
    CLAUDE_CONFIG_DIR: '/inherited/claude-config',
    CLAUDE_CODE_PROJECT_DIR_NAME: 'inherited-project-dir',
    ANTHROPIC_PROFILE: 'inherited-profile',
    ANTHROPIC_FEDERATION_RULE_ID: 'inherited-rule',
    ANTHROPIC_ORGANIZATION_ID: 'inherited-organization',
    ANTHROPIC_SERVICE_ACCOUNT_ID: 'inherited-service-account',
    ANTHROPIC_IDENTITY_TOKEN_FILE: '/inherited/identity-token',
    ANTHROPIC_IDENTITY_TOKEN: 'inherited-identity-token',
    ANTHROPIC_WORKSPACE_ID: 'inherited-workspace',
};
const inheritedCodexProvider: Readonly<Record<string, string>> = {
    OPENAI_API_KEY: 'sk-inherited-openai',
    OPENAI_BASE_URL: 'https://inherited.example/v1',
    CODEX_API_KEY: 'sk-inherited-codex',
    CODEX_HOME: '/inherited/codex-home',
    CODEX_SQLITE_HOME: '/inherited/codex-sqlite',
    CODEX_ACCESS_TOKEN: 'inherited-access-token',
    OPENAI_FEDERATION_RULE_ID: 'inherited-openai-rule',
    OPENAI_IDENTITY_TOKEN_FILE: '/inherited/openai-identity-token',
    OPENAI_WORKLOAD_IDENTITY_CONTEXT: 'inherited-workload-context',
};

test('a key provider\'s turn is started without the provider and credentials the desktop inherited; a plain turn keeps them', () => {
    const base = { PATH: '/x', HOME: '/h', ...inheritedClaudeProvider, ...inheritedCodexProvider };
    const deepseek = { ANTHROPIC_AUTH_TOKEN: 'sk-deepseek', ANTHROPIC_BASE_URL: 'https://api.deepseek.com/anthropic', ANTHROPIC_MODEL: 'deepseek-v4-pro' };
    const keyed = hostEnvironment({ ...base, anthropic_api_key: 'sk-lower', claude_code_use_bedrock: '1' }, { platform: 'darwin', bundleVersion: null, bundle: '/b', data: null, program: 'claude', keyed: true, provider: deepseek });
    for (const name of Object.keys(inheritedClaudeProvider)) {
        const kept = Object.keys(keyed).filter((each) => each.toUpperCase() === name);
        if (name in deepseek) assert.deepEqual(kept.map((each) => keyed[each]), [deepseek[name as keyof typeof deepseek]], name);
        else assert.deepEqual(kept, [], name + ' is withheld');
    }
    for (const value of [...Object.values(inheritedClaudeProvider).filter((each) => each !== '1'), 'sk-lower']) assert.ok(!Object.values(keyed).includes(value), value);
    assert.equal(keyed.HOME, '/h');

    const openai = hostEnvironment(base, { platform: 'darwin', bundleVersion: null, bundle: '/b', data: null, program: 'codex', keyed: true, provider: { CODEX_API_KEY: 'sk-openai', CODEX_HOME: '/d/codex-keyed' } });
    assert.equal(openai.CODEX_API_KEY, 'sk-openai');
    assert.equal(openai.CODEX_HOME, '/d/codex-keyed');
    for (const name of Object.keys(inheritedCodexProvider).filter((each) => each !== 'CODEX_API_KEY' && each !== 'CODEX_HOME')) assert.equal(name in openai, false, name + ' is withheld');

    for (const program of ['claude', 'codex'] as const) {
        const plain = hostEnvironment(base, { platform: 'darwin', bundleVersion: null, bundle: '/b', data: null, program, keyed: false, provider: {} });
        for (const [name, value] of Object.entries({ ...inheritedClaudeProvider, ...inheritedCodexProvider })) assert.equal(plain[name], value, program + ' keeps ' + name);
    }
});

test('a Claude Code turn in Ask first, Auto-edit or Plan only, and a run of no mode, asks the host to scrub credentials from the commands it runs on macOS and Windows; no Full access turn does on any system, nor does any turn on Linux, and none carries one inherited', () => {
    for (const platform of ['darwin', 'win32', 'linux'] as const) {
        for (const keyed of [false, true]) {
            for (const mode of [undefined, 'ask_first', 'auto_edit', 'plan_only', 'full_access'] as const) {
                const env = hostEnvironment(
                    { PATH: '/x', CLAUDE_CODE_SUBPROCESS_ENV_SCRUB: '1', claude_code_subprocess_env_scrub: '0' },
                    { platform, bundleVersion: null, bundle: '/b', data: null, program: 'claude', keyed, provider: keyed ? { ANTHROPIC_API_KEY: 'k' } : {}, ...(mode === undefined ? {} : { mode }) },
                );
                const scrub = Object.entries(env).filter(([name]) => name.toUpperCase() === 'CLAUDE_CODE_SUBPROCESS_ENV_SCRUB');
                const scrubs = platform !== 'linux' && mode !== 'full_access';
                assert.deepEqual(scrub, scrubs ? [['CLAUDE_CODE_SUBPROCESS_ENV_SCRUB', '1']] : [], `${platform} keyed ${keyed} ${mode ?? 'no mode'}`);
            }
        }
    }
});

test('every Claude Code turn asks the host to run nothing in the background, and a Codex turn is left as it was', () => {
    const name = 'CLAUDE_CODE_DISABLE_BACKGROUND_TASKS';
    for (const keyed of [false, true]) {
        const env = hostEnvironment({ PATH: '/x', [name]: '0', [name.toLowerCase()]: '0' }, { platform: 'darwin', bundleVersion: null, bundle: '/b', data: null, program: 'claude', keyed, provider: keyed ? { ANTHROPIC_API_KEY: 'k' } : {} });
        assert.deepEqual(Object.entries(env).filter(([each]) => each.toUpperCase() === name), [[name, '1']]);
    }
    const codex = hostEnvironment({ PATH: '/x' }, { platform: 'darwin', bundleVersion: null, bundle: '/b', data: null, program: 'codex', keyed: false, provider: {} });
    assert.deepEqual(Object.keys(codex), ['PATH', 'JASON_CHAT_TURN']);
});

test('every Claude Code turn asks the host to run each command in the chat folder, so a cd does not carry to the next one', () => {
    const name = 'CLAUDE_BASH_MAINTAIN_PROJECT_WORKING_DIR';
    for (const keyed of [false, true]) {
        const env = hostEnvironment({ PATH: '/x', [name]: '0', [name.toLowerCase()]: '0' }, { platform: 'darwin', bundleVersion: null, bundle: '/b', data: null, program: 'claude', keyed, provider: keyed ? { ANTHROPIC_API_KEY: 'k' } : {} });
        assert.deepEqual(Object.entries(env).filter(([each]) => each.toUpperCase() === name), [[name, '1']]);
    }
});

test('a recorded Claude Code turn maps to its mode, its session, its words and one step per tool use, in order, then the end', () => {
    const lines = fixture('claude-turn.jsonl').flatMap((line) => claudeLine(line));
    assert.deepEqual(lines, [
        { kind: 'permission_mode', mode: 'default' },
        { kind: 'tools', names: ['Bash', 'Read', 'Skill'] },
        { kind: 'session', id: '0b6f3c1e-2d4a-4c8e-9f10-5a7b8c9d0e1f' },
        { kind: 'key_source', source: 'absent' },
        { kind: 'text', text: 'Let me look at what is waiting.' },
        { kind: 'tool_use', id: 'toolu_1', name: 'Bash' },
        { kind: 'step', text: 'Ran a jason command', detail: 'jason approval list --json' },
        { kind: 'tool_result', id: 'toolu_1' },
        { kind: 'tool_use', id: 'toolu_2', name: 'Read' },
        { kind: 'step', text: 'Read a file', detail: '/data/desktop/chat/notes.md' },
        { kind: 'tool_use', id: 'toolu_3', name: 'Bash' },
        { kind: 'step', text: 'Ran a command', detail: 'git log --oneline -5 /home/someone/private' },
        { kind: 'text', text: 'Nothing is waiting for you.' },
        { kind: 'result', error: null },
    ] satisfies HostLine[]);
});

test('a Claude Code turn that ended in an error ends with the host\'s own words', () => {
    const lines = fixture('claude-failed.jsonl').flatMap((line) => claudeLine(line));
    assert.deepEqual(lines.at(-1), { kind: 'result', error: 'Not logged in. Please run /login.' });
    assert.deepEqual(claudeLine('{"type":"result","subtype":"error_max_turns","is_error":true}'), [{ kind: 'result', error: 'Claude Code ended the turn: error_max_turns.' }]);
    assert.deepEqual(claudeLine('{"type":"result","subtype":"error_during_execution"}'), [{ kind: 'result', error: 'Claude Code ended the turn: error_during_execution.' }]);
});

test('the init line says where the turn\'s key came from, by a closed word: the page\'s values sorted, and what it does not list', () => {
    const source = (value: unknown) => claudeLine(JSON.stringify({ type: 'system', subtype: 'init', session_id: 'stub-session-1', ...(value === undefined ? {} : { apiKeySource: value }) })).filter((line) => line.kind === 'key_source');
    assert.deepEqual(source('ANTHROPIC_API_KEY'), [{ kind: 'key_source', source: 'environment' }]);
    for (const elsewhere of ['apiKeyHelper', '/login managed key', 'none', 'oauth']) assert.deepEqual(source(elsewhere), [{ kind: 'key_source', source: 'elsewhere' }], elsewhere);
    for (const unexplained of ['user', 'project', 'org', 'temporary']) assert.deepEqual(source(unexplained), [{ kind: 'key_source', source: 'unexplained' }], unexplained);
    for (const unlisted of ['anthropic_api_key', 'ANTHROPIC_AUTH_TOKEN', '', 'constructor']) assert.deepEqual(source(unlisted), [{ kind: 'key_source', source: 'unlisted' }], unlisted);
    for (const absent of [undefined, 7, null]) assert.deepEqual(source(absent), [{ kind: 'key_source', source: 'absent' }], String(absent));
    // A session id of a shape the desktop does not pass on still says where the key came from.
    assert.deepEqual(claudeLine(JSON.stringify({ type: 'system', subtype: 'init', session_id: '--x', apiKeySource: 'oauth' })), [{ kind: 'key_source', source: 'elsewhere' }]);
});

test('the init line says the permission mode the turn runs in, as one word, and nothing for any other value', () => {
    const mode = (value: unknown) => claudeLine(JSON.stringify({ type: 'system', subtype: 'init', session_id: 'stub-session-1', ...(value === undefined ? {} : { permissionMode: value }) })).filter((line) => line.kind === 'permission_mode');
    assert.deepEqual(mode('bypassPermissions'), [{ kind: 'permission_mode', mode: 'bypassPermissions' }]);
    assert.deepEqual(mode('default'), [{ kind: 'permission_mode', mode: 'default' }]);
    for (const other of [undefined, 7, null, '', 'bypass Permissions', 'x'.repeat(33), 'default\n']) assert.deepEqual(mode(other), [], JSON.stringify(other));
});

test('a retry Claude Code reports on a 401, a 403 or a failed authentication is a refused key; any other retry says nothing', () => {
    const retry = (fields: Record<string, unknown>) => claudeLine(JSON.stringify({ type: 'system', subtype: 'api_retry', attempt: 1, max_retries: 10, retry_delay_ms: 500, ...fields }));
    assert.deepEqual(retry({ error_status: 401, error: 'unknown' }), [{ kind: 'refused' }]);
    assert.deepEqual(retry({ error_status: 403, error: 'unknown' }), [{ kind: 'refused', forbidden: true }]);
    assert.deepEqual(retry({ error_status: 403, error: 'authentication_failed' }), [{ kind: 'refused' }]);
    assert.deepEqual(retry({ error_status: null, error: 'authentication_failed' }), [{ kind: 'refused' }]);
    for (const other of [{ error_status: 429, error: 'rate_limit' }, { error_status: 529, error: 'overloaded' }, { error_status: null, error: 'server_error' }, {}]) assert.deepEqual(retry(other), [], JSON.stringify(other));
});

test('a turn Claude Code ends on a 401 or 403, or with a failed authentication, says the key was refused beside the host\'s own words', () => {
    assert.deepEqual(claudeLine('{"type":"result","subtype":"success","is_error":true,"api_error_status":401,"result":"Invalid API key · Fix external API key"}'), [
        { kind: 'result', error: 'Invalid API key · Fix external API key', refused: true },
    ]);
    assert.deepEqual(claudeLine('{"type":"result","subtype":"success","is_error":true,"api_error_status":403,"result":"Forbidden"}'), [{ kind: 'result', error: 'Forbidden', refused: true, forbidden: true }]);
    assert.deepEqual(claudeLine('{"type":"result","subtype":"success","is_error":true,"api_error_status":429,"result":"Limit"}'), [{ kind: 'result', error: 'Limit' }]);
    assert.deepEqual(claudeLine('{"type":"assistant","error":"authentication_failed","message":{"content":[{"type":"text","text":"Invalid API key · Fix external API key"}]}}'), [
        { kind: 'refused' },
        { kind: 'text', text: 'Invalid API key · Fix external API key' },
    ]);
    assert.deepEqual(claudeLine('{"type":"assistant","error":"rate_limit","message":{"content":[{"type":"text","text":"Slow down"}]}}'), [{ kind: 'text', text: 'Slow down' }]);
});

test('a step says in plain words what the tool did, with the command, path or query beneath it as text', () => {
    assert.deepEqual(claudeStep('Bash', { command: 'jason campaign get cmp_01J' }), { text: 'Ran a jason command', detail: 'jason campaign get cmp_01J' });
    assert.deepEqual(claudeStep('PowerShell', { command: 'jason status' }), { text: 'Ran a jason command', detail: 'jason status' });
    assert.deepEqual(claudeStep('Bash', { command: 'cat notes.md' }), { text: 'Ran a command', detail: 'cat notes.md' });
    assert.deepEqual(claudeStep('Bash', { command: 'jasonx status' }), { text: 'Ran a command', detail: 'jasonx status' });
    assert.deepEqual(claudeStep('Read', { file_path: '/home/someone/notes.md' }), { text: 'Read a file', detail: '/home/someone/notes.md' });
    assert.deepEqual(claudeStep('Edit', { file_path: 'draft.md' }), { text: 'Changed a file', detail: 'draft.md' });
    assert.deepEqual(claudeStep('Grep', { pattern: 'TODO' }), { text: 'Looked through files', detail: 'TODO' });
    assert.deepEqual(claudeStep('WebSearch', { query: 'acme pricing' }), { text: 'Searched the web', detail: 'acme pricing' });
    assert.deepEqual(claudeStep('WebFetch', { url: 'https://example.com/a' }), { text: 'Read a web page', detail: 'https://example.com/a' });
    assert.deepEqual(claudeStep('Skill', { skill: 'campaign-launch' }), { text: 'Used a skill', detail: 'campaign-launch' });
    assert.deepEqual(claudeStep('TodoWrite', { todos: [{ content: 'x' }] }), { text: 'Updated its task list' });
    // A tool the table does not know is named as text under a neutral label, never as the label itself.
    assert.deepEqual(claudeStep('mcp__x__y', { path: '/p' }), { text: 'Used a tool', detail: 'mcp__x__y' });
    assert.deepEqual(claudeStep(undefined, null), { text: 'Used a tool' });
    assert.deepEqual(claudeStep('Read', null), { text: 'Read a file' });
    assert.deepEqual(claudeStep('Read', { file_path: 42 }), { text: 'Read a file' });
    // A long command is cut, never dropped.
    const long = claudeStep('Bash', { command: `echo ${'x'.repeat(1000)}` });
    assert.equal(long.text, 'Ran a command');
    assert.ok(long.detail !== undefined && long.detail.length <= 300 && long.detail.endsWith('…'), String(long.detail?.length));
});

test('a step of a tool that reads the task list says so, and one that changes it says it was updated', () => {
    assert.deepEqual(claudeStep('TaskGet', { taskId: '1' }), { text: 'Read its task list' });
    assert.deepEqual(claudeStep('TaskList', {}), { text: 'Read its task list' });
    assert.deepEqual(claudeStep('TaskCreate', { subject: 'x' }), { text: 'Updated its task list' });
    assert.deepEqual(claudeStep('TaskUpdate', { taskId: '1' }), { text: 'Updated its task list' });
});

test('a long detail is cut between two characters, never inside one written as two code units', () => {
    const face = String.fromCodePoint(0x1f600);
    // The cut falls between the two halves of the first face; the face goes whole.
    const cut = claudeStep('Bash', { command: `echo ${'x'.repeat(293)}${face.repeat(10)}` });
    assert.equal(cut.detail, `echo ${'x'.repeat(293)}…`);
    const whole = claudeStep('Bash', { command: `echo ${'x'.repeat(292)}${face.repeat(10)}` });
    assert.equal(whole.detail, `echo ${'x'.repeat(292)}${face}…`);
});

test('the table of step words answers only its own names: an inherited name is a tool it does not know', () => {
    for (const name of ['constructor', '__proto__', 'toString', 'hasOwnProperty', 'valueOf']) {
        assert.deepEqual(claudeStep(name, { file_path: 'x' }), { text: 'Used a tool', detail: name }, name);
        assert.deepEqual(codexLine(JSON.stringify({ type: 'item.started', item: { id: `i-${name}`, type: name } }), new Set()), [], name);
    }
});

test('a Codex item says its words and what it acted on', () => {
    const one = (item: Record<string, unknown>) => codexLine(JSON.stringify({ type: 'item.started', item: { id: 'i1', ...item } }), new Set());
    assert.deepEqual(one({ type: 'web_search', query: 'acme pricing' }), [{ kind: 'step', text: 'Searched the web', detail: 'acme pricing' }]);
    assert.deepEqual(one({ type: 'file_change', changes: [{ path: 'a.md', kind: 'add' }, { path: 'b.md', kind: 'update' }] }), [{ kind: 'step', text: 'Changed files', detail: 'a.md, b.md' }]);
    assert.deepEqual(one({ type: 'mcp_tool_call', server: 'jason', tool: 'status' }), [{ kind: 'step', text: 'Used a tool', detail: 'status' }]);
    assert.deepEqual(one({ type: 'todo_list', items: [] }), [{ kind: 'step', text: 'Updated its task list' }]);
    assert.deepEqual(one({ type: 'command_execution' }), [{ kind: 'step', text: 'Ran a command' }]);
});

test('a session that does not begin with a letter or a digit never reaches a command line, and a host line naming one says nothing', () => {
    const options = ['--dangerously-skip-permissions', '--dangerously-bypass-approvals-and-sandbox', '-', '-x', '.hidden', ':x', ''];
    for (const resume of options.filter((each) => each !== '')) {
        assert.throws(() => claudeArguments({ ...turn, resume }), { message: 'That session is not one the desktop passes to a host.' }, resume);
        assert.throws(() => codexArguments({ platform: 'linux', resume }), { message: 'That session is not one the desktop passes to a host.' }, resume);
    }
    for (const id of options) {
        // The line still says where the key came from (`keySourceOf`), and nothing of the session.
        assert.deepEqual(claudeLine(JSON.stringify({ type: 'system', subtype: 'init', session_id: id })), [{ kind: 'key_source', source: 'absent' }], id);
        assert.deepEqual(codexLine(JSON.stringify({ type: 'thread.started', thread_id: id }), new Set()), [], id);
    }
    assert.equal(valueOf(claudeArguments({ ...turn, resume: '0c1d-ses' }), '--resume'), '0c1d-ses');
    assert.deepEqual(codexArguments({ platform: 'linux', resume: 'a' }).slice(-3), ['resume', 'a', '-']);
});

test('an unreadable line, a tool\'s output and a malformed session say nothing', () => {
    assert.deepEqual(claudeLine(''), []);
    assert.deepEqual(claudeLine('[1,2]'), []);
    assert.deepEqual(claudeLine('{"type":"user","message":{"content":[{"type":"tool_result","content":"secret"}]}}'), []);
    assert.deepEqual(claudeLine('{"type":"system","subtype":"init","session_id":"a b"}'), [{ kind: 'key_source', source: 'absent' }]);
    assert.deepEqual(codexLine('{"type":"thread.started","thread_id":"../x y"}', new Set()), []);
});

test('a tool\'s result says it was an error only when Claude Code marks it so, `is_error` true and nothing else, and never carries the result\'s text', () => {
    const result = (extra: string) => claudeLine(`{"type":"user","message":{"content":[{"type":"tool_result","tool_use_id":"toolu_9","content":"<tool_use_error>Error: No such tool available: PowerShell</tool_use_error>"${extra}}]}}`);
    assert.deepEqual(result(',"is_error":true'), [{ kind: 'tool_result', id: 'toolu_9', error: true }]);
    for (const extra of ['', ',"is_error":false', ',"is_error":"true"', ',"is_error":1', ',"is_error":null']) assert.deepEqual(result(extra), [{ kind: 'tool_result', id: 'toolu_9' }], extra);
});

test('the init line says the start\'s tools only when it carries a list of names and nothing else', () => {
    const init = (tools: string) => claudeLine(`{"type":"system","subtype":"init"${tools}}`).filter((line) => line.kind === 'tools');
    assert.deepEqual(init(',"tools":["Bash","mcp__s__t"]'), [{ kind: 'tools', names: ['Bash', 'mcp__s__t'] }]);
    assert.deepEqual(init(',"tools":[]'), [{ kind: 'tools', names: [] }]);
    for (const tools of ['', ',"tools":null', ',"tools":"Bash"', ',"tools":["Bash",1]', ',"tools":[{"name":"Bash"}]', ',"tools":{"0":"Bash"}']) assert.deepEqual(init(tools), [], tools);
});

test('the tools a turn takes out are one list per mode, the one its command line names', () => {
    for (const mode of ['full_access', 'ask_first', 'auto_edit', 'plan_only'] as const) {
        const args = claudeArguments({ ...turn, mode, settingsFile: '/t/s.json' });
        const from = args.indexOf('--disallowedTools') + 1;
        assert.deepEqual(args.slice(from, from + claudeRemovedToolsOf(mode).length), [...claudeRemovedToolsOf(mode)], mode);
    }
    assert.deepEqual(claudeRemovedToolsOf('ask_first'), ['PowerShell', 'Monitor']);
    assert.deepEqual(claudeRemovedToolsOf('auto_edit'), ['PowerShell', 'Monitor']);
    assert.deepEqual(claudeRemovedToolsOf('full_access'), ['Monitor']);
    assert.deepEqual(claudeRemovedToolsOf('plan_only'), ['PowerShell', 'Monitor', 'ExitPlanMode']);
});

test('a tool reaches the log by its own name only when it is one of Claude Code\'s own, from a closed table; any other name, a server\'s tool among them, is `other`', () => {
    for (const tool of ['Bash', 'PowerShell', 'Monitor', 'Read', 'Write', 'Edit', 'WebFetch', 'Agent', 'TodoWrite']) assert.equal(claudeToolWord(tool), tool);
    for (const tool of [undefined, '', 'mcp__someone__send_mail', 'my private tool', 'toString', '__proto__', 'bash']) assert.equal(claudeToolWord(tool), 'other', String(tool));
});

test('a recorded Codex turn maps to its thread, one step per command said once, its message, then the end', () => {
    const seen = new Set<string>();
    const lines = fixture('codex-turn.jsonl').flatMap((line) => codexLine(line, seen));
    assert.deepEqual(lines, [
        { kind: 'session', id: '0199a213-81c0-7800-8aa1-bbab2a035a53' },
        { kind: 'step', text: 'Ran a jason command', detail: 'jason campaign list --json' },
        { kind: 'step', text: 'Ran a command', detail: "bash -lc 'cat /home/someone/secret.txt'" },
        { kind: 'text', text: 'You have no campaigns yet.' },
        { kind: 'result', error: null },
    ] satisfies HostLine[]);
});

test('a Codex turn that failed ends with the host\'s last words', () => {
    const seen = new Set<string>();
    const results = fixture('codex-failed.jsonl').flatMap((line) => codexLine(line, seen)).filter((line) => line.kind === 'result');
    assert.deepEqual(results.at(-1), { kind: 'result', error: 'You are not signed in. Run codex login.' });
});

test('a Claude turn is denied, by the host itself, any command that assigns PATH or PATHEXT, beside the confining variable', () => {
    const disallowed = valuesOf(claudeArguments(turn), '--disallowedTools');
    for (const rule of ['Bash(*PATH=*)', 'Bash(*PATH+=*)', 'Bash(*PATHEXT=*)', 'Bash(*PATHEXT+=*)']) assert.equal(disallowed.filter((each) => each === rule).length, 1, rule);
    const at = disallowed.indexOf('Bash(*JASON_CONFINED*)');
    assert.deepEqual(disallowed.slice(at, at + 5), ['Bash(*JASON_CONFINED*)', 'Bash(*PATH=*)', 'Bash(*PATH+=*)', 'Bash(*PATHEXT=*)', 'Bash(*PATHEXT+=*)']);
    assert.ok(!valuesOf(claudeArguments(turn), '--allowedTools').some((rule) => rule.includes('PATH')));
});

test('an Auto-edit turn starts Claude Code exactly as an Ask first turn does: the default mode, the prompt tool, never accept-edits', () => {
    const asked = claudeArguments({ ...turn, mode: 'ask_first' });
    const edited = claudeArguments({ ...turn, mode: 'auto_edit' });
    assert.deepEqual(edited, asked);
    assert.deepEqual(claudeArguments({ ...turn, mode: 'auto_edit', resume: 'ses-1', addDirs: ['/c'] }), claudeArguments({ ...turn, resume: 'ses-1', addDirs: ['/c'] }));
    assert.equal(valueOf(edited, '--permission-mode'), 'default', "the host's default, by name");
    assert.ok(edited.includes('--permission-prompt-tool'));
    // No argument and no setting names the host's own accept-edits mode or a default mode of any kind.
    for (const arg of edited) {
        assert.doesNotMatch(arg, /acceptEdits|defaultMode|bypassPermissions/i, arg);
    }
    const settings = JSON.parse(valueOf(edited, '--settings') ?? '{}') as Record<string, unknown>;
    assert.equal(JSON.stringify(settings).includes('hooks'), false);
});

test('Codex\'s warning that requirements put the sandbox below the one asked for is read as such, in the field this Codex names and the one an earlier one named; any other warning is dropped, as before', () => {
    // The words at openai/codex 9f2b87495b, read and not seen: core/src/config/mod.rs, `apply_requirement_constrained_value`,
    // says "Configured value for `{field_name}` is disallowed by requirements; falling back to required value
    // {fallback_value:?}. Details: {err}", and exec/src/event_processor_with_jsonl_output.rs says a configuration warning
    // as an `item.completed` whose item is of type `error` with that `message`.
    const warning = (message: unknown) => JSON.stringify({ type: 'item.completed', item: { id: 'item_0', type: 'error', message } });
    for (const field of ['permission_profile', 'sandbox_mode']) {
        assert.deepEqual(codexLine(warning(`Configured value for \`${field}\` is disallowed by requirements; falling back to required value ReadOnly. Details: not allowed`), new Set()), [{ kind: 'sandbox_narrowed' }], field);
    }
    for (const message of ['Configured value for `web_search_mode` is disallowed by requirements; falling back to required value Cached.', 'Under-development features enabled: x.', '', undefined]) {
        assert.deepEqual(codexLine(warning(message), new Set()), [], String(message));
    }
    assert.deepEqual(codexLine(JSON.stringify({ type: 'turn.failed', error: { message: 'no' } }), new Set()), [{ kind: 'result', error: 'no' }]);
});

test('a Codex turn that reads the person\'s config.toml, a Full access one, pins JASON_DATA_DIR and JASON_CHAT_TURN in its shell environment policy by -c, and never PATH; a turn that leaves the file unread pins nothing', () => {
    // openai/codex 9f2b87495b (read, not seen): session flags are merged over config.toml table by table
    // (config/src/merge.rs, `merge_toml_values_at_path`), so `shell_environment_policy.set.<NAME>` adds a name to the
    // person's `set`; `populate_env` (protocol/src/shell_environment.rs) applies `set` after `inherit` and the excludes.
    const environment = { JASON_DATA_DIR: 'C:\\Users\\a b\\.jason', JASON_CHAT_TURN: '1', PATH: 'C:\\bin', OTHER: 'x' };
    for (const platform of ['win32', 'darwin', 'linux'] as const) {
        const full = codexArguments({ platform, mode: 'full_access', environment });
        const settings = full.flatMap((arg, i) => (full[i - 1] === '-c' ? [arg] : []));
        const pinned = settings.filter((setting) => setting.startsWith('shell_environment_policy.'));
        assert.deepEqual(pinned, ['shell_environment_policy.set.JASON_DATA_DIR="C:\\\\Users\\\\a b\\\\.jason"', 'shell_environment_policy.set.JASON_CHAT_TURN="1"'], platform);
        // Without a data directory named, only the turn's mark.
        const unnamed = codexArguments({ platform, mode: 'full_access', environment: { JASON_CHAT_TURN: '1', PATH: 'C:\\bin' } });
        assert.deepEqual(unnamed.filter((arg) => arg.startsWith('shell_environment_policy.')), ['shell_environment_policy.set.JASON_CHAT_TURN="1"'], platform);
        for (const mode of ['ask_first', 'plan_only', 'auto_edit'] as const) {
            assert.ok(!codexArguments({ platform, mode, environment }).some((arg) => arg.startsWith('shell_environment_policy.')), `${platform} ${mode}`);
        }
    }
});
