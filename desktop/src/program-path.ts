/**
 * Pure: finding a program on the PATH the way the operating system would, and how to start what was found without a
 * shell. No `which`, no `where`: both platforms are read the same way, from the PATH itself.
 */

import { posix, win32 } from 'node:path';

const pathsOf = (platform: NodeJS.Platform) => (platform === 'win32' ? win32 : posix);

export interface PathLookup {
    platform: NodeJS.Platform;
    /** The PATH, as the desktop gives it to every program it starts. */
    path: string;
    /** Windows' PATHEXT; the system's default when unset. */
    pathext?: string | undefined;
    /** Whether a file is there and, on macOS and Linux, may be executed. */
    isProgram(file: string): boolean;
}

const defaultPathext = '.COM;.EXE;.BAT;.CMD';

/** The first file the PATH resolves the name to, or null. */
export function findOnPath(name: string, lookup: PathLookup): string | null {
    const windows = lookup.platform === 'win32';
    const separator = windows ? ';' : ':';
    const extensions = windows
        ? (lookup.pathext || defaultPathext).split(';').filter(Boolean).map((extension) => extension.toLowerCase())
        : [''];
    for (const raw of lookup.path.split(separator)) {
        const directory = raw.trim().replace(/^"(.*)"$/, '$1');
        if (directory === '') continue;
        for (const extension of extensions) {
            const candidate = pathsOf(lookup.platform).join(directory, name + extension);
            if (lookup.isProgram(candidate)) return candidate;
        }
    }
    return null;
}

/** How to start a program that was found: a file and the arguments before the program's own. */
export type Launch = { file: string; prefix: string[] } | { refused: string };

/**
 * Starting what the PATH found. An executable is started as it is. On Windows a program installed by npm is a batch
 * file, which Node starts only through the command interpreter; the desktop starts no shell, so the batch file is read
 * instead, and what it starts is started directly, as the batch file itself would: the executable a package ships
 * (`npmImage`), or the script it hands to Node, with Node (`npmScript`). A batch file of any other shape is refused,
 * never run.
 */
export function launchOf(found: string, platform: NodeJS.Platform, readText: (file: string) => string | null, nodeOnPath: string | null, isFile: (file: string) => boolean): Launch {
    const { basename, dirname, extname, join } = pathsOf(platform);
    const extension = extname(found).toLowerCase();
    if (platform !== 'win32' || (extension !== '.cmd' && extension !== '.bat')) return { file: found, prefix: [] };

    const text = readText(found);
    const here = dirname(found);
    const image = text === null ? null : npmImage(text);
    if (image !== null) {
        const file = join(here, image);
        return isFile(file) ? { file, prefix: [] } : { refused: `${basename(found)} starts ${file}, which is not there: install the program again.` };
    }
    const script = text === null ? null : npmScript(text);
    if (script === null) {
        return { refused: `${basename(found)} is a batch file that is not one npm wrote, and Jason starts no batch file through a shell.` };
    }
    const besideIt = join(here, 'node.exe');
    const node = isFile(besideIt) ? besideIt : nodeOnPath;
    if (node === null) return { refused: `${basename(found)} needs Node.js, which is not on the PATH.` };
    return { file: node, prefix: [join(here, script)] };
}

/**
 * The script, relative to the batch file's folder, that a batch file npm wrote hands to Node, read by the line that
 * starts it: either the shape npm writes for every installed package (`"%_prog%"  "%dp0%\node_modules\…\cli.js" %*`,
 * `_prog` being Node) or the one npm itself is installed with (`"%NODE_EXE%" "%NPM_CLI_JS%" %*`, the script set by
 * `SET "NPM_CLI_JS=%~dp0\node_modules\npm\bin\npm-cli.js"`). Null for anything else, and for a script outside the folder.
 */
export function npmScript(text: string): string | null {
    const packaged = /"%_prog%"\s+"%dp0%\\([^"%]+)"\s*%\*/i.exec(text);
    const npm = /"%NODE_EXE%"\s+"%NPM_CLI_JS%"\s*%\*/i.test(text) ? /SET\s+"NPM_CLI_JS=%~dp0\\([^"%]+)"/i.exec(text) : null;
    const shim = packaged ?? npm;
    const relative = shim?.[1];
    if (relative === undefined) return null;
    if (relative.split(/[\\/]/).some((part) => part === '..') || /^[a-z]:/i.test(relative)) return null;
    return relative;
}

/** Every line npm writes above the call where the package's command needs no interpreter; blank lines are not counted. */
const imageShimHead = ['@ECHO off', 'GOTO start', ':find_dp0', 'SET dp0=%~dp0', 'EXIT /b', ':start', 'SETLOCAL', 'CALL :find_dp0'];

/**
 * The executable, relative to the batch file's folder, that a batch file npm wrote starts with no interpreter, as it does
 * for a package whose command is a program of its own (`"%dp0%\node_modules\@anthropic-ai\claude-code\bin\claude.exe" %*`).
 * The file is read as the runtime reads it (`ProgramLookup`): line for line the shape npm writes, and only a target under
 * `node_modules` that ends in `.exe` or `.com`. Null for anything else.
 */
export function npmImage(text: string): string | null {
    const lines = text.split('\n').map((line) => line.trimEnd()).filter((line) => line !== '');
    if (lines.length !== imageShimHead.length + 1 || imageShimHead.some((line, at) => lines[at] !== line)) return null;
    const relative = /^"%dp0%\\(node_modules\\[^"%!]+\.(?:exe|com))" +%\*$/i.exec(lines[imageShimHead.length]!)?.[1];
    if (relative === undefined || relative.split(/[\\/]/).some((part) => part === '..' || part.includes(':'))) return null;
    return relative;
}
