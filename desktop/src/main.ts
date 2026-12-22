/**
 * Jason Desktop's main process: a window onto the UI the installation's runtime serves at its loopback address, and the
 * Connect cards' actions behind it. It is one more client of the installation the `jason` command line uses: it finds the
 * data directory as the CLI does, brings the runtime up only through `jason runtime start`, and changes the installation
 * only through CLI verbs and the settings file a person would edit.
 */

import './standard-streams.ts';
import { app, BrowserWindow, clipboard, dialog, ipcMain, nativeImage, nativeTheme, Notification, protocol, safeStorage, session, shell, type MessageBoxOptions, type WebContents } from 'electron';
import { autoUpdater } from 'electron-updater';
import { existsSync, readFileSync, rmSync, watchFile } from 'node:fs';
import { stat } from 'node:fs/promises';
import { homedir, tmpdir, userInfo } from 'node:os';
import { dirname, join } from 'node:path';
import { Chat } from './chat.ts';
import { fenceRefusal, readFence, type ChatFence } from './chat-deny.ts';
import { registerChat } from './chat-ipc.ts';
import { loggedModels, loggedTurns } from './chat-log.ts';
import { carriedOf, isOtherCopy, removeOtherCopies } from './bundle-copy.ts';
import { restoreAtStart } from './carried-restore.ts';
import { cliAt, startJasonAlone, type Cli } from './cli.ts';
import { OpenIn, type PlaceId } from './open-in.ts';
import { IconReader, readRegularFileAtMost } from './open-in-icons.ts';
import { isFolder, systemProbes } from './open-in-probes.ts';
import { editorEnvironment } from './open-in-env.ts';
import { startDetached } from './open-in-start.ts';
import { changeJasonFlags, continueFlags, terminalFlags } from './open-in-terminal.ts';
import { linkIn, LinkPost, linkRegistration, linksTaken, parseLink } from './deep-link.ts';
import { Desk } from './desk.ts';
import { actShown, pressAsks, updateAnswerOf } from './update-item.ts';
import { bringForward, LoginItem, openedAtLogin, RuntimeAutostart, showsOnSecondStart, windowConduct } from './login-item.ts';
import { childEnvironment, keptAsideOf, launcherOf, linuxPackage, mountOf, recordAppImage, updaterOf, withoutMount, type LinuxPackage } from './linux-package.ts';
import { commandFolder, isProgramFile, PathCommand, type PathCommandDeps } from './path-command.ts';
import { wrapperTarget } from './command-line.ts';
import { earlierRuntimeDoor, earlierRuntimeQuestion, newPageSentence, type RestartAnswer } from './update-earlier-runtime.ts';
import { ownRuntimeDeps, stopOwnRuntime, whoseRuntime } from './own-runtime.ts';
import { atFirstPairing, Repairer } from './repair.ts';
import { applicationFolder, failedStartNotice, keptLine, readRollback, rollbackVersions, settleFailedStart, settleStart } from './rollback.ts';
import { refuseStart, sandboxRefusal } from './sandbox.ts';
import { debFile, packageMovedTo, previousRelease, restartOnce, runtimeBehind, updateKeyWords, Updater } from './updates.ts';
import { applyExits, asksForWindow, handedData, openAfterRequest, requestOf, updatingWords, requestSupport, takeRequest, UpdateRequests, updateStart, windowOpenUpdate, type UpdateStart } from './update-request.ts';
import { carriedRuntimeStart, refuseBusy, requestUpdater, runUpdateApply, runUpdateSettle, runUpdateUsage } from './update-start.ts';
import { loopbackOrigin, runtimeOrigin } from './descriptor.ts';
import { sharingVersionReads } from './host-version.ts';
import { DataNewerRefused, LayoutRefused, loggedCli, startInstallation, StartFailed, UpdateBusy } from './installation.ts';
import { beforeRelaunch, commandIsSetup, finishArguments, finishWaitSentence, finishingOf, jasonOnPath, linuxOwedJason, liveWaitMs, MachineSetup, noLimit, payOwedStart, placeLine, readHead, relaunchWaitSentence, runtimeDoor, settingUpSentence, setupOffered, startAfterSetup, startPastUpdate, StillUpdating, updateHolds, updateWaitMs, updateWaitSentence, writable } from './machine-setup.ts';
import { eventChannels, handle, type InvokeMember, type IpcRegistrar } from './ipc.ts';
import { fileLogger, limitsFrom, type Logger } from './log.ts';
import { dataDirectory, dataLayout, desktopPaths, namedDataDirectory, type DesktopPaths } from './paths.ts';
import { applyMode, demoMenu, demoUnshownSentence, keepFirstStart, offersOf, personEnvironmentOf, readMode, relaunchAsPerson, relaunchOptions, startRun, writeMode, type Mode, type ModeAnswer, type PersonEnvironment, type StartRun } from './mode.ts';
// Live still stops a runtime an earlier version's demo left running, before an update or a removal replaces the jason it runs.
import { stopDemoRuntime, stopWithDemo } from './demo-runtime.ts';
import { demoBeforeReady, demoRepository } from './demo-page.ts';
import { openDemo, type DemoViews } from './demo-window.ts';
import { permissionAllowed } from './permissions.ts';
import { pathOf, programsOn, withPath } from './programs.ts';
import { ProviderKeys } from './providers.ts';
import { applyDailyTrends, keptDailyTrends, readSettings, saveSettings, settingsAtStart, writeSettings, type DesktopSettings } from './settings.ts';
import { applyTheme, darkBackground, isNewInstallation, lightBackground, startingTheme } from './theme.ts';
import { replyStartCheck } from './reply-update.ts';
import { Setup } from './setup.ts';
import { runtimeVersionIn } from './setup-model.ts';
import { rolesMoments } from './roles-moments.ts';
import { SkillsGate } from './skills-gate.ts';
import { askBox, boxEnds } from './reply-senders.ts';
import { codexAsker, ModelLists } from './model-lists.ts';
import { accountShell, handedPath, loginPath, shellPath } from './shell-path.ts';
import { placedRemoval, removalOffered } from './remove-placed.ts';
import { harnessRoot, processesRunFrom, stopRuntimeStart, uninstallStart, updaterCache } from './uninstall.ts';
import { uninstallOffered, uninstallOutput } from './uninstall-door.ts';
import { runStopRuntime, runUninstall, runUninstallBusy } from './uninstall-start.ts';
import { earlierPageFound, loadWindow, readWindowPairing, WindowPairing, windowPartition, writeWindowPairing } from './window-pairing.ts';
import { keepWindowTitle, windowTitle } from './window-title.ts';
import { followTheme, frameOf, keepMovable } from './window-frame.ts';

function readText(file: string): string | null {
    try {
        return readFileSync(file, 'utf8');
    } catch {
        return null;
    }
}

/** The chat's fence the application carries, read at every turn; a file of it that cannot be read starts no turn, and says which. */
function chatFence(): ChatFence {
    try {
        return readFence(app.getAppPath());
    } catch (error) {
        throw new Error(fenceRefusal(error));
    }
}

/** The folder the application carries `jason` and the skills package in: beside the app when packaged, else `bundle/`. */
function bundleDirectory(): string {
    return app.isPackaged ? join(process.resourcesPath, 'bundle') : join(app.getAppPath(), 'bundle');
}

/** The Linux package this application runs as (`linux-package.ts`): a development build is a folder; null off Linux. */
function linuxForm(): LinuxPackage | null {
    if (process.platform !== 'linux') return null;
    if (!app.isPackaged) return { form: 'folder' };
    return linuxPackage(process.env, readText(join(process.resourcesPath, 'package-type')));
}

/** The version the bundle was prepared as: a release's or a candidate's, never `dev`. */
function bundleVersion(bundle: string): string | null {
    try {
        const raw = JSON.parse(readFileSync(join(bundle, 'version.json'), 'utf8')) as { version?: unknown };
        return typeof raw.version === 'string' && raw.version !== '' ? raw.version : null;
    } catch {
        return null;
    }
}

/**
 * This account's name as the operating system gives it, the one the carried `jason` writes a person's acts under
 * (`Environment.UserName` reads the same account): the chat's header names the person by it. Null where the system
 * gives none.
 */
function accountName(): string | null {
    try {
        return userInfo().username || null;
    } catch {
        return null;
    }
}

function originOf(url: string): string | null {
    try {
        return loopbackOrigin(new URL(url).origin);
    } catch {
        return null;
    }
}

function isHttps(url: string): boolean {
    try {
        return new URL(url).protocol === 'https:';
    } catch {
        return false;
    }
}

/**
 * The Demo's one way to the system browser: it takes no address and opens the repository's, the constant the page's note
 * names (`demoRepository`). When it is opened is the page's view's to say (`demoLinkOpener`: a navigation of its main
 * frame to exactly that address, within a second of a person's click or Enter there, at most once in two seconds); what
 * is opened is this constant alone.
 */
function openDemoRepository(log: Logger): void {
    shell.openExternal(demoRepository).then(
        () => log.info('demo_link_opened', {}),
        () => log.warn('demo_link_open_failed', {}),
    );
}

/** Shows the desktop's own page while the installation comes up, or why it did not. */
function showStarting(window: BrowserWindow, message: string, failed: boolean): Promise<void> {
    return window.loadFile(join(app.getAppPath(), 'shell', 'starting.html'), { query: { message, state: failed ? 'failed' : 'starting' } });
}

/**
 * Locks the window to the runtime's origin: a navigation elsewhere is refused, and a link or `window.open` that leaves
 * it goes to the system browser only when it is https. Of what the page asks for, only writing to the clipboard is
 * granted, and only at the runtime's origin; no other permission, no webview. Answers the one way to the system
 * browser, `leave`, which the Reply card's links take too: it opens an https URL and refuses any other, logging neither.
 */
function lockNavigation(contents: WebContents, origin: () => string | null, log: Logger): { leave: (url: string) => Promise<void> } {
    const leave = (url: string): Promise<void> => {
        if (!isHttps(url)) {
            log.warn('link_refused', {});
            return Promise.reject(new Error('Only an https link goes to the browser.'));
        }
        return shell.openExternal(url).then(
            () => log.info('link_opened', {}),
            (error: unknown) => {
                log.warn('link_open_failed', {});
                throw error;
            },
        );
    };
    const guard = (event: { preventDefault(): void }, url: string) => {
        const here = origin();
        if (here !== null && originOf(url) === here) return;
        event.preventDefault();
        log.warn('navigation_refused', { Origin: here ?? 'none' });
        leave(url).catch(() => undefined);
    };
    contents.on('will-navigate', guard);
    contents.on('will-redirect', guard);
    contents.on('will-attach-webview', (event) => event.preventDefault());
    contents.setWindowOpenHandler(({ url }) => {
        leave(url).catch(() => undefined);
        return { action: 'deny' };
    });
    contents.session.setPermissionRequestHandler((_contents, permission, callback, details) => callback(permissionAllowed(permission, details.requestingUrl, origin())));
    contents.session.setPermissionCheckHandler((_contents, permission, requestingOrigin) => permissionAllowed(permission, requestingOrigin, origin()));
    return { leave };
}

function registerSetup(seam: IpcRegistrar, setup: Setup, origin: () => string | null, log: Logger, changed: () => void): void {
    const refused = (channel: string) => log.warn('ipc_refused', { Channel: channel, Origin: origin() ?? 'none' });
    const members: [InvokeMember, (...args: unknown[]) => unknown][] = [
        ['setup.status', () => setup.status()],
        ['setup.connectReply', (account) => setup.connectReply(account)],
        ['setup.connectReplyWithKey', (key, account) => setup.connectReplyWithKey(key, account)],
        ['setup.setProviderKey', (id, key) => setup.setProviderKey(id, key)],
        ['setup.installProgram', (id) => setup.installProgram(id)],
        ['setup.useProgram', (id) => setup.useProgram(id)],
        // The Plugins page: a package the release publishes placed, brought up to date or taken off, and the plugin store's
        // catalog read, each one verb of the jason the desktop carries, with the id checked before it runs.
        ['setup.installPlugin', (id) => setup.installPlugin(id)],
        // No id is every package the release publishes; one named is checked as any other.
        ['setup.updatePlugins', (id) => setup.updatePlugins(id)],
        ['setup.removePlugin', (id) => setup.removePlugin(id)],
        ['setup.pluginCatalog', () => setup.pluginCatalog()],
        ['setup.pluginInfo', (id) => setup.pluginInfo(id)],
        // The Reply card's acts, each a verb of the Reply CLI on the person's click as the account the page names; a link
        // goes to the browser, never here.
        ['setup.replyConnect', (channel, options, account) => setup.replyConnect(channel, options, account)],
        ['setup.replyReconnect', (channel, id, options, account) => setup.replyReconnect(channel, id, options, account)],
        ['setup.replyLimits', (id, daily, account) => setup.replyLimits(id, daily, account)],
        ['setup.replyPause', (id, account) => setup.replyPause(id, account)],
        ['setup.replyResume', (id, account) => setup.replyResume(id, account)],
        ['setup.replyUnblock', (id, account) => setup.replyUnblock(id, account)],
        ['setup.replyDelete', (channel, id, options, account) => setup.replyDelete(channel, id, options, account)],
        // Make default: the runtime names the account the global default, only while Jason has none.
        ['setup.makeDefault', (account) => setup.makeDefault(account)],
        // A team pinned on an account's profile in the Reply CLI, where its sign-in belongs to several and the last read
        // offered them.
        ['setup.chooseTeam', (account, teamId) => setup.chooseTeam(account, teamId)],
        // A profile made in the Reply CLI under the name asked; a sign-out and a removal there, each after the person's yes
        // in the main process's box.
        ['setup.addAccount', (name) => setup.addAccount(name)],
        ['setup.signOut', (account) => setup.signOut(account)],
        ['setup.removeAccount', (account) => setup.removeAccount(account)],
        // Keep it: the account as it now is becomes the one the desktop's note keeps.
        ['setup.keepChange', (account) => setup.keepChange(account)],
        // Change team: the login's teams read, or one of them pinned on the profile and noted as the account's.
        ['setup.changeTeam', (account, teamId) => setup.changeTeam(account, teamId)],
        // Cancel: a browser's sign-in running on the account stopped.
        ['setup.cancelSignIn', (account) => setup.cancelSignIn(account)],
    ];
    for (const [member, handler] of members) handle(seam, member, origin, handler, refused);
    setup.onChanged(changed);
}

/** Brings the window forward; the desk's own once it is open. */
let showWindow: () => void = () => bringForward(BrowserWindow.getAllWindows()[0] ?? null);

/**
 * A terminal's update requests, taken by the run whose window is open: in Live by the updater `updater` gives, up to the
 * download, and on, to the install, only where the switch says a window may close (`windowOpenUpdate`); `menu` says
 * whether the window has an install item to wait under. A window that shows the Demo holds no updater and refuses every
 * request as `demo_open` (`takeRequest`).
 */
function serveRequests(log: Logger, data: string, window: { menu: boolean; updater: () => Pick<Updater, 'take'> } | 'demo'): void {
    windowRequests?.serve((request) =>
        takeRequest(request, {
            data,
            from: app.getVersion(),
            ...(window === 'demo' ? { where: 'demo' as const } : { where: { window: { menu: window.menu } }, updater: window.updater }),
            unsupported: requestSupport(app.isPackaged, process.platform, linuxForm()),
            windowOpen: windowOpenUpdate,
            log,
            startRuntime: carriedRuntimeStart(data, log),
        }),
    );
}

/** The desktop's log before run() makes its own, under the data directory this start was given. */
function startLog(): Logger {
    return fileLogger(desktopPaths(dataDirectory(process.env, homedir())).logs);
}

/**
 * A link that reached the application, from a start's arguments, a second start or the system: parsed, and either held
 * for the page (`links`) with the window brought forward, or refused, which opens nothing. The log says the page or the
 * refusal's code, never the address.
 */
function linkArrived(raw: unknown, links: LinkPost, log: Logger): void {
    if (!linksTaken({ packaged: app.isPackaged, platform: process.platform, form: linuxForm() })) {
        log.warn('deep_link_refused', { Code: 'unregistered' });
        showWindow();
        return;
    }
    const target = parseLink(raw);
    if ('refused' in target) {
        log.warn('deep_link_refused', { Code: target.refused });
        showWindow();
        return;
    }
    log.info('deep_link_opened', { Page: target.page });
    links.arrived(target);
    showWindow();
}

/** The link a second start passed in its `additionalData`, or null; it is parsed again here, never trusted. */
function linkOf(data: unknown): unknown {
    return data !== null && typeof data === 'object' && 'link' in data ? (data as { link: unknown }).link : null;
}

/** The window's run; `links` is where a link waits for the page, made by the start before Electron was ready. */
async function run(links: LinkPost, newInstallation: boolean): Promise<void> {
    // Every member the page may ask for is registered on `seam` by `handle`, which checks the window's sender.
    const seam: IpcRegistrar = ipcMain;
    const home = homedir();
    // The login shell's PATH is read before anything is started or registered, so every program is found as a terminal
    // finds it; where it answers nothing, the PATH this start was handed less what an earlier start added to it.
    const handed = handedPath(pathOf(process.env), process.env['APPDIR'], home, process.platform);
    const shellRead = askedShell();
    const pathRead = loginPath(handed, home, shellRead);
    process.env.PATH = await pathRead;
    // What a new terminal has: the login shell's own PATH, before the usual places, never the PATH above. Placing the
    // PATH command writes the PATH lines only where its folder is not on it, and where the shell said none, always.
    const terminalPath = await shellRead;
    const form = linuxForm();
    // Every child gets the person's PATH and libraries: nothing of an AppImage's mount, which the AppRun put on them.
    const env = withoutMount(withPath(process.env, process.env.PATH), mountOf(form, process.env));

    const paths: DesktopPaths = desktopPaths(dataDirectory(process.env, home));
    const log = fileLogger(paths.logs, limitsFrom(readText(dataLayout(paths.data).userSettingsFile)));
    const packaged = bundleDirectory();
    const version = bundleVersion(packaged);
    // What this start carries (`bundle-copy.ts`): an AppImage's copy under <data>/desktop/bundle/<version>/, the bundle
    // where it is installed for anything else; with no copy, nothing that outlasts the run names the mount's jason.
    const carried = carriedOf({ form, packaged, version, bundles: paths.bundle });
    if (carried.failure !== null) log.error('bundle_copy_failed', { Differs: carried.failure.differs });
    // Where an AppImage's file is, for the jason its copy is (`recordAppImage`).
    if (form?.form === 'appimage') {
        try {
            recordAppImage(dirname(paths.bundle), form.file);
        } catch {
            log.error('repoint_failed', { What: 'appimage_record', Exit: -1 });
        }
    }
    const { bundle, uncopied } = carried;
    log.info('desktop_started', { Version: version ?? 'unprepared', Platform: process.platform, DataDirectory: paths.data });

    const conduct = windowConduct(process.platform);
    const atLogin = openedAtLogin(process.argv);
    // The theme the person chose last, before any page is drawn: the window's first paint and the starting page follow it.
    nativeTheme.themeSource = startingTheme(readSettings(paths.settings).theme, newInstallation);
    const window = new BrowserWindow({
        width: 1280,
        height: 860,
        minWidth: 900,
        minHeight: 600,
        title: windowTitle,
        // No title bar: the page leaves the window's buttons their room and marks where it is dragged by; on Windows and
        // Linux the caption buttons are drawn in the theme in force.
        ...frameOf(process.platform, nativeTheme.shouldUseDarkColors),
        // A start the computer made at sign-in stays in the tray until the person opens the window; on Linux, where no
        // tray can be counted on, it opens minimized instead.
        show: !atLogin || conduct.atLogin === 'minimized',
        backgroundColor: nativeTheme.shouldUseDarkColors ? darkBackground : lightBackground,
        webPreferences: {
            preload: join(__dirname, 'preload.js'),
            // A session Electron keeps in memory: nothing of the page's pairing reaches the disk (`window-pairing.ts`).
            partition: windowPartition,
            contextIsolation: true,
            nodeIntegration: false,
            sandbox: true,
            webSecurity: true,
            spellcheck: false,
            // A packaged build opens no DevTools, whatever the page or a key asks.
            devTools: !app.isPackaged,
        },
    });
    let current: BrowserWindow | null = window;
    window.on('closed', () => {
        current = null;
    });
    // The console's own <title> is the browser tab's, and an older console's says "Jason": the window keeps its name.
    keepWindowTitle(window);
    // With no title bar, every page the window shows is given a band to drag the window by.
    keepMovable(window, process.platform);
    // On Windows and Linux the caption buttons follow each change of the theme in force while the window is open.
    followTheme(window, nativeTheme, process.platform);
    if (atLogin && conduct.atLogin === 'minimized') window.minimize();
    window.setMenuBarVisibility(false);
    // The tray keeps the application: closing the window hides it, and Quit in the tray or the menu ends it. On Linux
    // closing the window quits; the runtime keeps running either way.
    let quitting = false;
    app.on('before-quit', () => {
        quitting = true;
    });
    window.on('close', (event) => {
        if (quitting || conduct.closeQuits) return;
        event.preventDefault();
        window.hide();
    });

    // The origin is read from the run file on every check, because the runtime may come back on another port.
    const origin = () => runtimeOrigin(readText(paths.runFile) ?? '');
    // The one way an event reaches the page.
    const toPage = (channel: keyof typeof eventChannels, ...args: unknown[]) => {
        current?.webContents.send(eventChannels[channel], ...args);
    };
    const { leave: toBrowser } = lockNavigation(window.webContents, origin, log);
    // A link waits for the page that takes it: a page that goes, by a load or a reload, takes no more until the next asks.
    handle(seam, 'links.take', origin, () => links.take(), (channel) => log.warn('ipc_refused', { Channel: channel, Origin: origin() ?? 'none' }));
    window.webContents.on('did-start-navigation', (details) => {
        if (details.isMainFrame && !details.isSameDocument) links.away();
    });
    // On Windows the scheme is registered at each start, with "--" before the address (`deep-link.ts`).
    const registration = linkRegistration(process.platform, app.isPackaged, process.execPath);
    if (registration !== null && !app.setAsDefaultProtocolClient(registration.scheme, registration.path, registration.args)) log.warn('deep_link_registration_failed', {});

    // Written when missing (a new installation meets Light there): the Windows check of Codex's sandbox reads it.
    let settings: DesktopSettings = settingsAtStart(paths.settings, newInstallation);
    const executable = join(bundle, process.platform === 'win32' ? 'jason.exe' : 'jason');
    const jason = cliAt(executable, env);
    const cli = loggedCli(jason, log);
    // The count and the re-pair loop begin at the first pairing that succeeds: the start's, or a Reload's after a start
    // that failed.
    const begin = atFirstPairing(() => {
        desk.watch();
        repairer.start();
    });
    const repairer = new Repairer({
        readRunFile: () => readText(paths.runFile),
        cli,
        log,
        load: async (link) => void (await current?.loadURL(link)),
        leave: async () => void (current === null ? undefined : await showStarting(current, newPageSentence, false)),
        paired: () => {
            begin();
            if (restarts) void readRuntimeAgain().catch(() => undefined).then(resumeSetup);
        },
    });
    // On Linux the session starts the launcher: the AppImage file itself, whose mount lasts only while it runs.
    const login = new LoginItem({ platform: process.platform, home, executable: form === null ? process.execPath : launcherOf(form, process.execPath), electron: app, pathRead, log, env: process.env });
    // This run is Live's (a Demo start runs `runDemo`), which offers every act that outlasts it (`offersOf`).
    const offers = offersOf(runOn.mode);
    const autostart = !offers.autostart || version === null || !carried.outlives ? null : new RuntimeAutostart({ cli, log });
    // The updater runs only in an installed build: a development build has no installer to hand an update to.
    const rollback = paths.rollback;
    // What an update keeps aside to go back to: the AppImage file on Linux, nothing for the deb.
    const aside = keptAsideOf(process.platform, form, process.execPath);
    // A demo runtime left running by a kill or a crash holds the carried executable as well: it is stopped too.
    const stopCarriedRuntime = () => stopWithDemo(() => stopOwnRuntime(ownRuntimeDeps(process.platform, executable, paths.runFile, cli)), () => stopDemoRuntime({ platform: process.platform, executable, person: paths.data, env }));
    const updates = app.isPackaged && offers.updates
        ? new Updater({
              updater: updaterOf(form, autoUpdater),
              version: app.getVersion(),
              application: aside,
              rollback,
              log,
              stopRuntime: stopCarriedRuntime,
              refused: (why) => dialog.showErrorBox(windowTitle, why),
              async beforeInstall() {
                  quitting = true;
                  repairer.stop();
                  desk.close();
              },
              async afterRefused() {
                  quitting = false;
                  desk.open();
                  desk.watch();
                  repairer.start();
                  desk.show();
              },
              changed: () => desk.renderMenu(),
          })
        : null;
    // The update item's key, where the item can act: the page and the versions-differ sentence name it only then.
    const updateKey = () => updateKeyWords(updates !== null, updates?.active ?? false, process.platform);
    const commandDeps: PathCommandDeps = {
        platform: process.platform,
        folder: commandFolder(process.platform, process.env, home),
        executable,
        dataDirectory: namedDataDirectory(process.env, home, process.platform),
        path: () => process.env.PATH ?? '',
        pathext: process.env['PATHEXT'],
        isProgram: (file) => isProgramFile(file, process.platform),
        account: { home, shellNamed: accountShell(process.env), terminalPath: () => terminalPath },
        log,
    };
    // The Command Line item is the machine set-up's status (`machine-setup.ts`), which `jason install` places and the
    // desktop's start runs; the PATH command remains only for a system the set-up does not cover.
    const command = offers.command && carried.outlives && !commandIsSetup(process.platform) ? new PathCommand(commandDeps) : null;
    // What the person set up from an earlier version's copy, the PATH command and the start at logon, follows this
    // start's; the copies of other versions are removed only after that, by what then still names them.
    const otherCopy = carried.repoints ? (named: string) => isOtherCopy(named, paths.bundle, executable) : null;
    if (otherCopy !== null && command !== null) {
        try {
            command.repoint(otherCopy);
        } catch {
            log.error('repoint_failed', { What: 'path_command', Exit: -1 });
        }
    }
    const keptCopy = () => keptLine(readRollback(rollback), app.getVersion(), existsSync);
    // Remove What Jason Placed: the uninstall's own steps, over the same items the menu sets, offered on no system now
    // (`removalOffered`). On macOS and Linux, Uninstall Jason…: the one uninstall, the carried jason's, started on its own
    // once the person says so, waiting for this process to quit.
    const removal = offers.removal && removalOffered(process.platform)
        ? placedRemoval({
              platform: process.platform,
              home,
              env: process.env,
              form,
              execPath: process.execPath,
              executable,
              version,
              paths,
              command,
              autostart,
              makeCommand: () => new PathCommand(commandDeps),
              makeAutostart: () => new RuntimeAutostart({ cli, log }),
              login,
              stopAs: (carried) => stopOwnRuntime(ownRuntimeDeps(process.platform, carried, paths.runFile, cli)),
              stopDemo: () => stopDemoRuntime({ platform: process.platform, executable, person: paths.data, env }),
              runsFrom: (folder) => processesRunFrom(folder),
              log,
          })
        : null;
    // Live or Demo: the page reads this run's mode once as it loads. A mode set is written to the record in the person's
    // directory, and the desktop then starts again on what it names; a write that fails starts nothing.
    const modeDeps = modeSwitch(log, form, () => current);
    const uninstall = offers.removal && uninstallOffered(process.platform) && version !== null && carried.outlives
        ? {
              scope: () => ({
                  application: form?.form === 'appimage' ? form.file : form?.form === 'deb' ? packaged.replace(/\/resources\/bundle$/, '') : applicationFolder(process.platform, process.execPath),
                  ...(form?.form === 'deb' || form?.form === 'appimage' ? { form: form.form } : {}),
                  dataDirectory: paths.data,
                  harnessRoot: harnessRoot(process.env, home, dataLayout(paths.data).userSettingsFile),
                  output: uninstallOutput(tmpdir(), new Date()),
              }),
              start: (args: string[], output: string) => startJasonAlone(executable, args, env, output),
              pid: process.pid,
          }
        : null;
    // The deb: apt replaces the package under a running window (Software Updater, `apt upgrade`). Its
    // version.json is looked at once a minute; once it names another version, the update item offers the restart, and one
    // notice says so too, whose click restarts: the old build's runtime stopped, then Jason started again, whose start
    // finishes the update (`machine-setup.ts`). A start that finds this application's runtime of an older build, the system
    // having updated the package while no window was open, offers the same. So does a start on macOS, where a new application
    // was dragged over the old one: its set-up asked first, and is held until the restart (`update-earlier-runtime.ts`).
    // Once its runtime has stopped, the window goes quiet as an update's install makes it (`beforeInstall`): the repairer
    // would otherwise start the old build's runtime again while the relaunch waits for a set-up that is running.
    const packageRestart = {
        stopRuntime: stopCarriedRuntime,
        relaunch: () => {
            quitting = true;
            repairer.stop();
            modeDeps.relaunch();
        },
        refused: (why: string) => dialog.showErrorBox(windowTitle, why),
    };
    const restartPackage = restartOnce(packageRestart);
    // The runtime this start found, and whether this application's jason started it (`whoseRuntime`), once the start knows.
    let runtimeVersion: string | null = null;
    let runtimeIsOurs = false;
    const onMac = process.platform === 'darwin' && app.isPackaged;
    const restarts = form?.form === 'deb' || onMac;
    const packageMoved = (): string | null =>
        form?.form === 'deb' ? packageMovedTo(form, version, bundleVersion(packaged), { version: runtimeVersion, ours: runtimeIsOurs }) : onMac ? runtimeBehind(version, { version: runtimeVersion, ours: runtimeIsOurs }) : null;
    // A set-up held for the earlier runtime runs once that runtime is this version's, restarted in a terminal say; the page
    // it then replaces on disk is the one the window shows, so the window loads it anew (`Repairer.loadAnew`).
    const resumeSetup = () => {
        if (packageMoved() !== null) return;
        void machineSetup?.resume().then((ran) => (ran ? repairer.loadAnew() : undefined));
    };
    // Held for as long as the window runs: a notice nothing refers to is collected, and its click with it.
    let packageNotice: Notification | null = null;
    let packageTold = false;
    // The offer, once: from the watch, and from a start that finds this application's runtime of an older build, the
    // system having updated the package while no window was open. It restarts nothing itself: a restart ends a running
    // turn, so the person chooses when.
    const offerPackageRestart = () => {
        const moved = packageMoved();
        if (moved === null || packageTold) return;
        packageTold = true;
        desk.renderMenu();
        toPage('updates.changed');
        // Asked over the window at this very start: the item says it from here on.
        if (restartAsked) return;
        if (Notification.isSupported()) {
            packageNotice = new Notification({ title: windowTitle, body: onMac ? `Jason’s runtime is still an earlier version. Restart Jason and its runtime to finish the update to ${moved}.` : `Your system updated Jason to ${moved}. Restart Jason and its runtime to finish the update.` });
            packageNotice.on('click', () => void restartIfOwed());
            packageNotice.show();
        }
    };
    if (form?.form === 'deb') watchFile(join(packaged, 'version.json'), { interval: 60_000 }, offerPackageRestart);
    // The runtime read again: after the window re-paired with one started anew (`jason runtime restart` in a terminal, say),
    // and before a press of the restart, which a runtime already on this build does not need: it would end a running turn
    // for nothing. Where the restart is no longer owed the item goes.
    const readRuntimeAgain = async () => {
        // A runtime that does not answer keeps what was known of it: a hung old build is the one the restart is for.
        runtimeVersion = runtimeVersionIn((await cli.run(['runtime', 'status'])).stdout) ?? runtimeVersion;
        desk.renderMenu();
        toPage('updates.changed');
    };
    const restartIfOwed = async () => {
        if (restarts) await readRuntimeAgain().catch(() => undefined);
        if (packageMoved() !== null) await restartPackage();
        else resumeSetup();
    };
    const desk = new Desk({
        window: () => current,
        origin,
        cli: jason,
        log,
        reload: () => void repairer.reload(),
        login,
        updates,
        packageMoved,
        restart: () => void restartIfOwed(),
        kept: keptCopy,
        // On macOS, where the application is and whether its update can write there; it copies itself nowhere.
        place: updates === null ? () => null : () => placeLine(process.platform, applicationFolder(process.platform, process.execPath), writable),
        command,
        setup: offers.command && carried.outlives ? machineSetup : null,
        removal,
        uninstall,
        demo: demoMenu(runOn.mode),
        back: () => backToLive(modeDeps),
        menuChanged: () => toPage('updates.changed'),
    });
    desk.open();
    showWindow = () => desk.show();
    // The logon start is moved from another copy only once the machine set-up has ended, never beside it: the routine may
    // move the same registration when it retires an older command-line install.
    const repointed = (async () => {
        await machineSetup?.settled();
        if (otherCopy !== null) await autostart?.repoint(otherCopy, paths.data).catch(() => log.error('repoint_failed', { What: 'autostart', Exit: -1 }));
    })();
    // An update that installs the AppImage under a new file name moves Open Jason at Login to it.
    autoUpdater.on('appimage-filename-updated', (file) => {
        try {
            recordAppImage(dirname(paths.bundle), file);
            login.relocate(file);
        } catch {
            log.error('repoint_failed', { What: 'login_item', Exit: -1 });
        }
    });
    updates?.start();
    // A terminal's update request, taken by this window's own updater (a build that has none takes none: `requestSupport`).
    serveRequests(log, paths.data, { menu: updates !== null, updater: () => updates ?? requestUpdater({ data: paths.data, log }) });
    const keys = new ProviderKeys(paths.providerKeys, safeStorage, process.platform);
    // One runner for the Connect cards and the chat, so a listing and a turn share one read of Claude Code's version.
    const programs = sharingVersionReads(programsOn(env, version));
    const dataNamed = Boolean(process.env.JASON_DATA_DIR?.trim());
    // The models Codex offers: shown from what is kept, asked again in the background when the hosts are listed.
    const models = new ModelLists({
        file: paths.models,
        ask: codexAsker({ paths, env, bundle, dataNamed, bundleVersion: version, keyFor: (id) => keys.keyFor(id) }),
        // Only the setup's listing asks for the models, so the setup is made by the time they change.
        changed: () => setup.announceChange(),
        ...loggedModels(log),
    });
    const refused = (channel: string) => log.warn('ipc_refused', { Channel: channel, Origin: origin() ?? 'none' });
    const themeDeps = {
        setSource: (choice: 'system' | 'light' | 'dark') => {
            nativeTheme.themeSource = choice;
            window.setBackgroundColor(nativeTheme.shouldUseDarkColors ? darkBackground : lightBackground);
        },
        write: (next: DesktopSettings) => writeSettings(paths.settings, next),
    };
    handle(seam, 'theme.get', origin, () => settings.theme, refused);
    handle(seam, 'theme.set', origin, (choice) => void (settings = applyTheme(choice, settings, themeDeps)), refused);
    handle(seam, 'updates.key', origin, updateKey, refused);
    // The update item at the foot of the page's Settings: the menu's own item, and a press of it as a click in the menu,
    // on the label the page drew and only while the item still says it. The answer carries what the person's last check
    // found, wherever it was asked from; a press from the page raises no notification, since the page says it.
    handle(seam, 'updates.item', origin, () => updateAnswerOf(app.getVersion(), desk.updateItem(), updates?.said ?? null, desk.updateNewer(), desk.updateStep()), refused);
    handle(seam, 'updates.press', origin, (label, options) => {
        const act = actShown(desk.updateItem(), label);
        desk.pressUpdate(act, pressAsks(act, options), 'page');
    }, refused);
    handle(seam, 'dailyTrends.get', origin, () => keptDailyTrends(settings), refused);
    handle(
        seam,
        'dailyTrends.set',
        origin,
        (on) => void (settings = applyDailyTrends(on, settings, (next) => writeSettings(paths.settings, next))),
        refused,
    );
    handle(seam, 'mode.get', origin, (): ModeAnswer => ({ mode: runOn.mode, unopened: runOn.unopened, preparing: false }), refused);
    handle(seam, 'mode.set', origin, (choice) => applyMode(choice, modeDeps), refused);
    // The page reports the id of the UI token it holds, never the token; the one before it is revoked then.
    const windowPairing = new WindowPairing({
        cli,
        log,
        state: () => readWindowPairing(paths.windowPairing),
        save: (next) => writeWindowPairing(paths.windowPairing, next),
    });
    handle(seam, 'pairing.paired', origin, (tokenId) => windowPairing.paired(tokenId), refused);
    // The chat, once made below: the listing of the hosts draws a turn's mode by what it knows of Claude Code's bypass.
    let chatMade: Chat | null = null;
    const setup = new Setup({
        paths,
        cli,
        programs,
        keys,
        log,
        bundleVersion: version ?? 'unprepared',
        runtimeVersion: () => runtimeVersion,
        runtimeIsOurs: () => runtimeIsOurs,
        updateKey,
        deb: form?.form === 'deb',
        restarts,
        packagesHeld: () => (onMac ? packageMoved() : null),
        settings: () => settings,
        // The mark of a profile being made for the agents' roles, kept with the rest of this run's own settings.
        saveSettings: (next) => saveSettings(paths.settings, next, (kept) => (settings = kept)),
        // Where a variable of the runtime's settings may turn the start's update of the Reply CLI off.
        environment: process.env,
        // The person a change of the global default is journaled as, as the chat's header names them.
        person: accountName(),
        models,
        bypass: () => chatMade?.bypassUnavailable() ?? null,
        // Claude Code's and Codex's own files are where this process's environment and home say; only names leave them.
        ownServers: { env: process.env, home },
        // A box is closed, and read as a no, when its window is hidden or closed.
        confirm: (box) => askOver(current, box),
        // A link the Reply CLI made goes from here to the person's browser, the navigation lock's one way out, and is
        // kept nowhere.
        openLink: toBrowser,
        // A link the person asked to hand on goes from here to the clipboard, and is neither kept nor logged.
        copyLink: (link) => clipboard.writeText(link),
    });
    registerSetup(seam, setup, origin, log, () => toPage('setup.changed'));
    // The agents' roles are put on the AI the chat runs on, in Live alone: at a start once the runtime is up, with the host
    // the chat holds, and as each turn starts on its host (`Setup.connectRoles`). Nothing it meets stops the start or the turn.
    const roles = rolesMoments(runOn.mode, {
        connect: (chosen) => setup.connectRoles(chosen),
        chosen: () => chat.chosenHost(),
        failed: () => log.warn('roles_profile', { Outcome: 'failed' }),
    });
    const turns = loggedTurns(log);
    // A start holds it while it deploys skills into the chat folder; a send waits for it (`SkillsGate`).
    const skillsGate = new SkillsGate();
    const chat = new Chat({
        paths,
        env,
        bundle,
        dataNamed,
        bundleVersion: version,
        account: accountName(),
        cli,
        programs,
        models: () => models.lists(),
        keyFor: (id) => keys.keyFor(id),
        fence: chatFence,
        // What the page drew a turn's mode from, and its way to draw it again once a turn finds Claude Code on the other
        // side of the floor of Full access, or its bypass not available here.
        handedClaudeVersion: () => setup.handedClaudeVersion(),
        replyAccounts: () => setup.lookedAccounts(),
        setupChanged: () => setup.announceChange(),
        skillsGate,
        // The Open folder button of the notice that says a Full access grant's folder is kept: the file manager shows the
        // folder where it stands. Nothing is run or opened with a program.
        openFolder: (path) => shell.showItemInFolder(path),
        emit: (chatId, event) => toPage('chat.event', chatId, event),
        ...turns,
        started: (host, resumed, mode) => {
            turns.started(host, resumed, mode);
            roles.atTurn(host);
        },
    });
    chatMade = chat;
    registerChat(seam, chat, origin, (channel) => log.warn('ipc_refused', { Channel: channel, Origin: origin() ?? 'none' }));
    // "Open in": the page names a place and, with a campaign's chat open, the campaign; the folder is read here from the
    // installation's own record, and an editor, the file manager or a terminal is started from here (`open-in.ts`). The
    // place used last is kept in this run's own settings. A chat is continued in a terminal by the session its record keeps,
    // in the folder its turns run in, by this run's CLI. "Change Jason itself" is offered in the person's own installation,
    // which this run is. Each application the menu offers is drawn with its own icon where one can be read: the pixels are
    // read here, by the system on Windows and from the bundle's own files on macOS, and kept for the run in memory only.
    const icons = new IconReader({
        platform: process.platform,
        stat: (path) => stat(path),
        readAtMost: (path, cap) => readRegularFileAtMost(path, cap),
        fileIcon: (path) => app.getFileIcon(path, { size: 'normal' }),
        fromBuffer: (png) => nativeImage.createFromBuffer(png),
    });
    const openIn = new OpenIn({
        probes: systemProbes(env),
        hosts: () => ({ claude: programs.find('claude') !== null, codex: programs.find('codex') !== null }),
        cli,
        harnessRoot: () => harnessRoot(process.env, homedir(), dataLayout(runOn.person).userSettingsFile),
        isDirectory: isFolder,
        remembered: () => settings.openIn ?? null,
        remember: (id: PlaceId) => {
            settings = { ...settings, openIn: id };
            try {
                writeSettings(paths.settings, settings);
            } catch {
                log.warn('open_in_remember_failed', {});
            }
        },
        // An editor or the file manager keeps the environment it is started with for its whole life: the person's. The
        // terminals are started by `jason session open` and keep the run's.
        start: (line) => startDetached(line, editorEnvironment(env, personEnvironment, process.platform)),
        copy: (text) => clipboard.writeText(text),
        terminalFlags,
        log: (event, fields) => log.info(event, fields),
        continuable: (chatId) => chat.continuable(chatId),
        chatFolder: () => paths.chat,
        continueFlags,
        logContinue: (event, fields) => log.info(event, fields),
        // Which `jason` the PATH an editor is started with finds, read from the PATH command's own look on Linux and by
        // the same lookup on macOS and Windows, where the item's one act is put back; none told where this run offers no
        // command (the demo, a start that carries no copy).
        ...(command !== null
            ? { jason: () => command.onPath() }
            : machineSetup !== null && offers.command && carried.outlives
              ? { jason: () => jasonOnPath({ platform: process.platform, path: process.env.PATH ?? '', pathext: process.env['PATHEXT'], executable, dataDirectory: namedDataDirectory(process.env, home, process.platform), isProgram: (file) => isProgramFile(file, process.platform), read: (file) => readHead(file) }) }
              : {}),
        icon: (path) => icons.icon(path),
        changeJason: {
            flags: changeJasonFlags,
            // The program the Models page marks In use, read by its own routine at the click: the host named where the
            // person has stated no preference of their own.
            inUse: () => setup.rolesHost(),
            log: (event: 'open_in_change_jason' | 'open_in_change_jason_refused', fields: { Host: string; Exit: number; Code?: string }) =>
                event === 'open_in_change_jason' ? log.info(event, { Host: fields.Host, Exit: fields.Exit }) : log.info(event, { Host: fields.Host, Exit: fields.Exit, Code: fields.Code ?? 'none' }),
        },
    });
    handle(seam, 'openIn.targets', origin, (campaignId, chatId) => openIn.targets(campaignId, chatId), refused);
    handle(seam, 'openIn.open', origin, (target, campaignId, options) => openIn.open(target, campaignId, options), refused);
    handle(seam, 'openIn.continueChat', origin, (chatId) => openIn.continueChat(chatId), refused);
    handle(seam, 'openIn.changeJason', origin, () => openIn.changeJason(), refused);
    // A turn never outlives the window: closing it stops every host and forgets every "always".
    // Nor does a listing of Codex's models: it is ended the way a turn's host is, and the asks that wait are dropped.
    window.on('closed', () => {
        chat.closeAll();
        models.close();
    });
    app.on('before-quit', () => {
        chat.closeAll();
        models.close();
    });

    // The start's check of the Reply CLI: the page holds the Reply plugin's line until it ends. It is asked once the window
    // has loaded, and every way the start ends without that ask ends it (`replyStartCheck`).
    const replyCheck = replyStartCheck(runOn.mode, {
        setUp: async () => {
            await machineSetup?.settled();
            await machineSetup?.afterLive();
        },
        update: async () => (machineSetup?.held === true ? setup.endStartCheck() : setup.updateReplyAtStart()),
        failed: () => log.warn('reply_start_update', { Outcome: 'failed' }),
        end: () => setup.endStartCheck(),
        waitMs: liveWaitMs,
        sleep: (ms) => new Promise((resolve) => setTimeout(resolve, ms)),
    });
    try {
        await showStarting(window, 'Starting Jason…', false);
        windowUp(window);
        if (uncopied !== null) {
            desk.notStarted();
            await showStarting(window, uncopied, true);
            return;
        }
        if (version === null) {
            desk.notStarted();
            await showStarting(window, 'This build carries no jason executable. Run npm run prepare:bundle in desktop/, then start it again.', true);
            return;
        }

        // The machine set-up this start runs, where it runs one, is waited for at most `liveWaitMs` before the installation is
        // brought up, the window saying meanwhile what is being done. Past it Live goes on and the routine is left to end; a
        // runtime it stops then, of a command-line install it retires, is started again from the carried jason by the set-up
        // itself (`machine-setup.ts`), as one it stops in time is. Where a runtime of an earlier version runs under a Mac's
        // new application, the person is asked first, over this page, and their answer is waited for with no bound.
        await machineSetup?.askedWithin(liveWaitMs);
        // Held, the item offers the restart from here on, whatever becomes of this start; where nobody was asked, a notice does.
        const held = machineSetup?.state;
        if (held?.state === 'held') {
            [runtimeVersion, runtimeIsOurs] = [held.runtime, true];
            offerPackageRestart();
        }
        if (machineSetup?.state.state === 'running') await showStarting(window, settingUpSentence, false);
        await machineSetup?.settledWithin(liveWaitMs);

        try {
            // Brought up once more where it failed while the set-up still ran: a carried update its finishing step finishes
            // refuses a runtime's start until that step has started one (`startAfterSetup`). Where an update still holds the
            // start, the set-up's or a terminal's, it is asked again, bounded, and never settled as a failed start
            // (`startPastUpdate`).
            const started = await startPastUpdate(
                () =>
                    startAfterSetup(
                        () =>
                            startInstallation({
                                cli,
                                paths,
                                log,
                                programs,
                                bundle,
                                bundleVersion: version,
                                gate: skillsGate,
                                held: machineSetup?.held === true,
                                settings,
                                saveSettings: (next) => saveSettings(paths.settings, next, (kept) => (settings = kept)),
                            }),
                        machineSetup,
                        () => showStarting(window, finishWaitSentence, false),
                    ),
                {
                    holds: (error) =>
                        updateHolds(error, machineSetup?.state ?? null, {
                            busy: (failed) => failed instanceof UpdateBusy,
                            refusedData: (failed) => failed instanceof LayoutRefused || failed instanceof DataNewerRefused,
                        }),
                    busy: (failed) => failed instanceof UpdateBusy,
                    waiting: () => showStarting(window, updateWaitSentence, false),
                    sleep: (ms) => new Promise((resolve) => setTimeout(resolve, ms)),
                    now: () => Date.now(),
                },
            );
            runtimeVersion = started.runtimeVersion;
            // A new installation, brought up: the machine set-up once more, which registers the runtime's start at logon where
            // the run at this start found no installation to register it for (`afterLive`).
            void machineSetup?.afterLive();
            // Which way to one version the system screen names: the desktop's own update when the runtime runs from the jason
            // it carries, which `jason update` refuses to change.
            if (started.versionsDiffer) runtimeIsOurs = (await whoseRuntime(ownRuntimeDeps(process.platform, executable, paths.runFile, cli))).whose === 'ours';
            offerPackageRestart();
            // What an earlier version's page kept on disk is unpaired and removed first, once (`window-pairing.ts`).
            const kept = readWindowPairing(paths.windowPairing);
            const { cleared } = await loadWindow(
                { cleared: kept.cleared, found: earlierPageWasFound },
                {
                    cli,
                    clearSession: async () => {
                        await session.defaultSession.clearStorageData();
                        await session.defaultSession.clearCache();
                    },
                    remove: (folder) => rmSync(folder, { recursive: true, force: true }),
                    electron: paths.electron,
                    log,
                },
                () => window.loadURL(started.link),
            );
            if (cleared !== kept.cleared) {
                try {
                    writeWindowPairing(paths.windowPairing, { ...readWindowPairing(paths.windowPairing), cleared });
                } catch (error) {
                    log.warn('page_storage_clear_failed', { Step: 'record', Code: (error as { code?: string }).code ?? 'unknown' });
                }
            }
            log.info('window_loaded', { Origin: started.origin });
            roles.atStart();
            // An installed Reply CLI below the minimum is updated in the background, once the machine set-up's runs have ended.
            replyCheck.ask();
            settleStart(rollback, app.getVersion(), true, log);
            repairer.pairedWith(readText(paths.runFile));
            begin();
            // The runtime a held set-up waited for ended by itself, and the start brought this version's up.
            resumeSetup();
        } catch (error) {
            desk.notStarted();
            const step = error instanceof StartFailed ? error.step : 'load';
            const exit = error instanceof StartFailed ? error.exit : -1;
            log.error('window_load_failed', { Step: step, Exit: exit });
            // An update that still held the start past the bound settles nothing: the version is neither kept nor refused, and
            // the next start decides.
            if (error instanceof StillUpdating) {
                log.warn('start_left_to_update', { Seconds: updateWaitMs / 1000 });
                if (current !== null) await showStarting(current, error.message, true);
            } else {
                // A layout or a database the start refused is the data directory's cause, not this version's: going back is not
                // offered, since an older version knows that directory no better.
                const layoutRefused = error instanceof LayoutRefused || error instanceof DataNewerRefused;
                const kept = settleFailedStart(rollback, app.getVersion(), layoutRefused, log);
                const said = error instanceof Error ? error.message : String(error);
                const notice = failedStartNotice(
                    said,
                    layoutRefused,
                    kept === null ? null : kept.directory === null ? { release: previousRelease(kept.fromVersion), file: debFile, version: kept.fromVersion } : { copy: kept.directory },
                    aside ?? applicationFolder(process.platform, process.execPath),
                    process.platform,
                );
                if (current !== null) await showStarting(current, notice, true);
            }
        }
    } finally {
        replyCheck.over();
    }
    if (otherCopy !== null && version !== null) {
        const named = async (): Promise<readonly string[] | null> => {
            const registration = autostart === null ? { registered: false, executable: null } : await autostart.registration();
            if (registration === null) return null;
            // On Linux the wrapper `jason install` writes for an AppImage names a copy as well.
            const wrapped = process.platform === 'linux' ? wrapperTarget(readText(join(home, '.local', 'bin', 'jason')) ?? '')?.executable : undefined;
            return [...(registration.registered && registration.executable !== null ? [registration.executable] : []), ...(command?.named() ?? []), ...(wrapped === undefined ? [] : [wrapped])];
        };
        void repointed
            .then(() =>
                removeOtherCopies({
                    bundles: paths.bundle,
                    version,
                    keep: rollbackVersions(readRollback(paths.rollback)),
                    named,
                    whose: async (other) => (await whoseRuntime(ownRuntimeDeps(process.platform, other, paths.runFile, cli))).whose,
                    log,
                }),
            )
            .catch(() => log.error('bundle_copy_removal_failed', {}));
    }
}

/**
 * The Demo's run: the window, its tray and menu, and the page the application carries with our Demo | Live switch over
 * it (`demo-window.ts`, sealed by `demo-page.ts`). It has nothing to do with any installation: it makes no jason, starts
 * and stops no runtime, reads no shell, asks no program anything and writes nothing but the desktop's own log, and the
 * window's own contents have no preload and load nothing but the starting page when the page cannot be shown. A link
 * that arrives waits, as it waits for any page, and only brings the window forward.
 */
async function runDemo(_links: LinkPost): Promise<void> {
    const paths: DesktopPaths = desktopPaths(runOn.person);
    const log = fileLogger(paths.logs);
    const form = linuxForm();
    log.info('desktop_started', { Version: bundleVersion(bundleDirectory()) ?? 'unprepared', Platform: process.platform, DataDirectory: paths.data });
    // The page is drawn light, as it was built; the person's choice of theme is neither read nor written here.
    nativeTheme.themeSource = 'light';
    const conduct = windowConduct(process.platform);
    const atLogin = openedAtLogin(process.argv);
    const window = new BrowserWindow({
        width: 1280,
        height: 860,
        minWidth: 900,
        minHeight: 600,
        title: windowTitle,
        // The window's own frame: on macOS no title bar, its buttons over the page's sidebar (`demo-window.ts`); on
        // Windows and Linux none either, the caption buttons over the strip's right end, drawn light as the page is.
        ...frameOf(process.platform, nativeTheme.shouldUseDarkColors),
        show: !atLogin || conduct.atLogin === 'minimized',
        backgroundColor: lightBackground,
        webPreferences: {
            // Nothing is put into the window's pages: nothing in the Demo's window reaches the main process.
            partition: windowPartition,
            contextIsolation: true,
            nodeIntegration: false,
            sandbox: true,
            webSecurity: true,
            spellcheck: false,
            devTools: !app.isPackaged,
        },
    });
    let current: BrowserWindow | null = window;
    window.on('closed', () => {
        current = null;
    });
    keepWindowTitle(window);
    if (atLogin && conduct.atLogin === 'minimized') window.minimize();
    window.setMenuBarVisibility(false);
    // The tray keeps the application, as in Live: closing the window hides it; on Linux closing it quits.
    let quitting = false;
    app.on('before-quit', () => {
        quitting = true;
    });
    window.on('close', (event) => {
        if (quitting || conduct.closeQuits) return;
        event.preventDefault();
        window.hide();
    });
    // The window's own contents, under the two views, go nowhere, open nothing and are granted nothing.
    window.webContents.on('will-navigate', (event) => event.preventDefault());
    window.webContents.on('will-attach-webview', (event) => event.preventDefault());
    window.webContents.setWindowOpenHandler(() => ({ action: 'deny' }));
    window.webContents.session.setPermissionRequestHandler((_contents, _permission, callback) => callback(false));
    window.webContents.session.setPermissionCheckHandler(() => false);

    const modeDeps = modeSwitch(log, form, () => current);
    // The Demo runs no jason: the tray's count is never read here, and anything that asked would be refused.
    const noJason: Cli = { run: () => Promise.reject(new Error('The demo runs no jason.')) };
    let views: DemoViews | null = null;
    const login = new LoginItem({ platform: process.platform, home: homedir(), executable: form === null ? process.execPath : launcherOf(form, process.execPath), electron: app, pathRead: Promise.resolve(), log, env: process.env });
    const desk = new Desk({ window: () => current, origin: () => null, cli: noJason, log, reload: () => views?.reload(), login, updates: null, kept: () => null, command: null, setup: null, removal: null, demo: demoMenu('demo'), back: () => backToLive(modeDeps) });
    desk.open();
    showWindow = () => desk.show();
    // A terminal's update request: the Demo resolves no host name and holds no updater, so it refuses the request as the
    // Demo (`demo_open`), and nothing is checked, stopped or kept.
    serveRequests(log, runOn.person, 'demo');

    const unshown = demoUnshownSentence(process.platform);
    try {
        views = await openDemo(window, {
            appPath: app.getAppPath(),
            platform: process.platform,
            refused: (view, kind) => log.warn('demo_refused', { View: view, Kind: kind }),
            live: () => backToLive(modeDeps),
            open: () => openDemoRepository(log),
            unshown: () => {
                log.error('demo_unshown', {});
                if (current !== null) void showStarting(current, unshown, true);
            },
        });
        log.info('demo_shown', {});
    } catch {
        log.error('demo_unshown', {});
        if (current !== null) await showStarting(current, unshown, true);
    }
    windowUp(window);
}

// Electron's own files follow the data directory, before anything opens: its profile, the page's storage and its own
// logs are under <data>/desktop/electron, never the account's application data, so a second installation (one
// JASON_DATA_DIR names) is a second desktop with its own lock, and a purge of the data directory takes all of it. Every
// start sets them before Electron is ready, a refused one too.
function keepElectronUnderData(): void {
    const early = desktopPaths(dataDirectory(process.env, homedir()));
    app.setPath('userData', early.electron);
    app.setPath('sessionData', early.electron);
    app.setAppLogsPath(early.electronLogs);
}

// Never without Chromium's sandbox: the first thing the main process decides, on every platform. A start that carries
// --no-sandbox, which an AppImage's launcher adds where the system refuses the sandbox, says why once Electron is ready
// and quits, with no lock taken, no copy made, no jason started and no window made (`sandbox.ts`).
const unsandboxed = sandboxRefusal(app.commandLine.hasSwitch('no-sandbox'), process.argv, linuxForm());

// Which installation this run is on, what the person's environment said, whether the installation is new and whether an
// earlier page left its storage: decided once by `chooseInstallation`, after the sandbox and the link, before anything
// else of a start resolves a path, and read only by what runs after it.
let runOn!: StartRun;
let personEnvironment!: PersonEnvironment;
let installationWasNew!: boolean;
let earlierPageWasFound!: boolean;
// Where a terminal's update request waits for the window's run that takes it (`update-request.ts`), made by the start that
// holds the lock: one at a time, and one that comes while another is taken is refused as busy, in its own file.
let windowRequests: UpdateRequests | null = null;
// The machine set-up of a windowed start on macOS and Windows (`machine-setup.ts`): made once the single-instance lock is
// held, run once Electron is ready, before the Demo's or Live's run goes on; null on Linux and for every other start.
let machineSetup: MachineSetup | null = null;
// The window a start shows, once its run has something on it: what the set-up's question is asked over (`askRestart`).
let windowUp!: (window: BrowserWindow) => void;
const startWindow = new Promise<BrowserWindow>((resolve) => {
    windowUp = resolve;
});
// Whether this start asked the person to restart the earlier version's runtime, over its window.
let restartAsked = false;

/**
 * Asks to restart a runtime of an earlier version (`update-earlier-runtime.ts`) over the window this start shows. A box closed or
 * hidden with its window is Later; a window out of view, as at a start the computer made at sign-in, is asked over never.
 */
async function askRestart(runtime: string, version: string): Promise<RestartAnswer> {
    const window = await startWindow;
    if (window.isDestroyed() || !window.isVisible()) return 'unshown';
    restartAsked = true;
    return (await askOver(window, earlierRuntimeQuestion(runtime, version))) ? 'restart' : 'later';
}

/** A box over the window, yes only for its first button: closed, and read as a no, with that window (`boxEnds`). */
function askOver<Box extends Omit<MessageBoxOptions, 'buttons'> & { buttons: readonly string[] }>(over: BrowserWindow | null, box: Box): Promise<boolean> {
    return askBox(over, (window, options, signal) => dialog.showMessageBox(window, { ...options, buttons: [...options.buttons], signal }), box, boxEnds(process.platform));
}

// The login shell's own PATH, asked once a start: the window's run and the machine set-up read the same answer.
let shellAsked: Promise<string | null> | null = null;
function askedShell(): Promise<string | null> {
    shellAsked ??= shellPath();
    return shellAsked;
}

/**
 * A Linux Demo start's payment of the note that a start is owed (`payOwedStart`), from the jason that outlasts the run, with
 * the person's environment and nothing of an AppImage's mount.
 */
async function linuxOwedStart(log: Logger): Promise<void> {
    const form = linuxForm();
    if (form === null) return;
    const bundle = bundleDirectory();
    const jason = linuxOwedJason(form, bundle, desktopPaths(runOn.person).bundle, bundleVersion(bundle), existsSync);
    if (jason === null) return;
    const cli = cliAt(jason, childEnvironment(form, process.env));
    await payOwedStart({ note: desktopPaths(runOn.person).startOwed, exists: existsSync, runtime: runtimeDoor(cli, desktopPaths(runOn.person).runFile), log });
}

/**
 * The machine set-up a windowed start runs: the carried `jason install`, with the person's own environment, its record in
 * the person's directory. An AppImage runs it from its copy under the person's data directory (`bundle-copy.ts`), made
 * here if this start has not made it yet, and runs none where there is no copy: its mount's jason ends with the run.
 */
function makeMachineSetup(log: Logger): MachineSetup | null {
    if (!commandIsSetup(process.platform)) return null;
    const packaged = bundleDirectory();
    const carried = process.platform === 'linux' ? carriedOf({ form: linuxForm(), packaged, version: bundleVersion(packaged), bundles: desktopPaths(runOn.person).bundle }) : null;
    if (carried !== null && !carried.outlives) return null;
    const bundle = carried?.bundle ?? packaged;
    const executable = join(bundle, process.platform === 'win32' ? 'jason.exe' : 'jason');
    const cli = cliAt(executable, childEnvironment(linuxForm(), process.env));
    return new MachineSetup({
        cli,
        executable,
        version: bundleVersion(bundle),
        platform: process.platform,
        offered: setupOffered(process.platform, app.isPackaged),
        record: desktopPaths(runOn.person).machineSetup,
        terminalPath: () => askedShell(),
        // The runtime on the person's data directory, read before and after each run and started again from the carried
        // jason where the run left none that had answered, or the note says a start is owed: in Demo as in Live, the
        // person's installation's, not the Demo's.
        runtime: runtimeDoor(cli, desktopPaths(runOn.person).runFile),
        log,
        // The command line's finishing step after the routine, with no time limit: with a carried update in flight and the
        // application at its version it finishes that update, the runtime's start included (`docs/release-and-update.md` §7).
        finishingStep: async () => finishingOf(await cli.run(finishArguments, { timeoutMs: noLimit })),
        // The note that a start is owed, read at every start of a window, Demo or Live; the desktop writes none.
        startOwed: desktopPaths(runOn.person).startOwed,
        // On macOS alone a new application can be dragged over the old one while the old one's runtime runs: asked about
        // before anything is placed. Every other system's installer stops the runtime first, or is the deb's offer.
        ...(process.platform === 'darwin' ? { earlier: earlierRuntimeDoor(ownRuntimeDeps(process.platform, executable, desktopPaths(runOn.person).runFile, cli), bundleVersion(bundle), { ask: askRestart, refused: (why) => dialog.showErrorBox(windowTitle, why) }) } : {}),
    });
}
if (unsandboxed !== null) {
    keepElectronUnderData();
    void refuseStart(unsandboxed, {
        whenReady: () => app.whenReady(),
        logger: () => fileLogger(desktopPaths(dataDirectory(process.env, homedir())).logs),
        showErrorBox: (title, text) => dialog.showErrorBox(title, text),
        exit: (code) => app.exit(code),
    });
} else {
    startDesktop();
}

/**
 * The switch between Live and Demo, the page's and the menu's: the record written in the person's directory, then the
 * desktop started again with the person's environment, which a run no longer changes (`relaunchAsPerson`).
 */
function modeSwitch(log: Logger, form: LinuxPackage | null, window: () => BrowserWindow | null): { write(mode: Mode): void; relaunch(): void } {
    return {
        write: (mode: Mode) => {
            try {
                writeMode(desktopPaths(runOn.person).mode, mode);
            } catch (error) {
                log.warn('mode_write_failed', { Mode: mode });
                throw error;
            }
            log.info('mode_set', { Mode: mode });
        },
        // Held for the machine set-up's run up to its bound, the page saying so (`beforeRelaunch`); a person's Quit is not.
        relaunch: () =>
            void beforeRelaunch(machineSetup, () => sayBeforeRelaunch(window())).then(() =>
                relaunchAsPerson({
                    env: process.env,
                    person: personEnvironment,
                    relaunch: () => app.relaunch(relaunchOptions(process.argv, app.isPackaged, form === null ? process.execPath : launcherOf(form, process.execPath))),
                    quit: () => app.quit(),
                }),
            ),
    };
}

/** The page the mode switch shows while its relaunch waits: the window's own, the Demo's views taken off it first. */
async function sayBeforeRelaunch(window: BrowserWindow | null): Promise<void> {
    if (window === null || window.isDestroyed()) return;
    for (const child of [...window.contentView.children]) window.contentView.removeChildView(child);
    await showStarting(window, relaunchWaitSentence, false);
}

/** Back to Your Own Installation, in a demo run's tray and menu: what Live on the switch does. */
function backToLive(deps: { write(mode: Mode): void; relaunch(): void }): void {
    const refusal = applyMode('live', deps);
    if (refusal !== null) dialog.showErrorBox(windowTitle, refusal.refused);
}

/**
 * Which installation this run is on (`mode.ts`): the record in the person's directory says Live or Demo, and both run on
 * the person's directory, where the desktop keeps its own records (the mode, Electron's profile, its log). Demo is the
 * page the application carries and starts, makes or touches nothing else: no runtime, no folder of the earlier demo. The
 * installer's and the uninstaller's starts ignore the record.
 */
function chooseInstallation(installerStart: boolean): void {
    const personDirectory = dataDirectory(process.env, homedir());
    // Whether this installation is new is read first, of the person's directory: before this start writes anything there,
    // before Electron makes its profile, before the single-instance lock. A new installation's first start opens on the
    // demo (`keepFirstStart`), the record being the one thing written in the person's directory before they choose Live.
    installationWasNew = isNewInstallation(personDirectory);
    keepFirstStart(desktopPaths(personDirectory).mode, installationWasNew, installerStart);
    runOn = startRun(personDirectory, readMode(desktopPaths(personDirectory).mode), installerStart);
    // What the person's environment said, put back before the desktop starts itself again (`relaunchAsPerson`).
    personEnvironment = personEnvironmentOf(process.env);
    // Whether an earlier version's page left its storage on disk, read before Electron is ready (`window-pairing.ts`).
    earlierPageWasFound = earlierPageFound(desktopPaths(personDirectory).electron);
}

function startDesktop(): void {
    // A start that carries a link carries it alone (`linkIn`): one with anything beside it, a flag of the desktop's own
    // or a switch a crafted address put there, does nothing and quits, before any other branch of a start is decided,
    // the choice of installation included.
    const fromArgs = linkIn(process.argv.slice(1), process.platform);
    if (fromArgs.kind === 'refused') {
        keepElectronUnderData();
        startLog().warn('deep_link_refused', { Code: fromArgs.reason });
        app.exit(1);
        return;
    }

    const uninstalling = uninstallStart(process.argv, { packaged: app.isPackaged, platform: process.platform });
    const stoppingRuntime = uninstalling === null && stopRuntimeStart(process.argv, { packaged: app.isPackaged, platform: process.platform });
    const updating = uninstalling === null && !stoppingRuntime ? updateStart(process.argv) : null;
    chooseInstallation(uninstalling !== null || stoppingRuntime || updating !== null);
    keepElectronUnderData();
    if (uninstalling !== null) {
        // The nsis uninstaller's start: it takes off what the desktop placed and quits, and opens no window.
        // Its exit code tells the uninstaller whether to go on and remove the files (`uninstallExit`). It holds the
        // single-instance lock while it runs, so an update asked for meanwhile is handed to a start that never answers it
        // rather than racing the removal; where another start holds the lock, a window or an update, it takes nothing off
        // and exits 1, which the uninstaller reads as go no further (`uninstallBusyExit`).
        const held = app.requestSingleInstanceLock();
        void app
            .whenReady()
            .then(() => (held ? runUninstall(uninstalling.quiet) : runUninstallBusy(uninstalling.quiet)))
            .then((code) => app.exit(code), () => app.exit(2));
    } else if (stoppingRuntime) {
        // The nsis installer's and uninstaller's start when a runtime runs from the carried jason.exe: it stops that
        // runtime through jason runtime stop and exits, and opens no window; the installer looks again rather than read
        // the code.
        void app.whenReady().then(runStopRuntime).then((code) => app.exit(code), () => app.exit(2));
    } else if (updating !== null) {
        // A terminal's update request, or its settling start: no window, no runtime started (`update-start.ts`).
        startUpdate(updating);
    } else if (!app.requestSingleInstanceLock(fromArgs.kind === 'link' ? { link: fromArgs.raw } : undefined)) {
        app.quit();
    } else {
        const early = startLog();
        windowRequests = new UpdateRequests((request) => refuseBusy(request, true));
        // The machine set-up, where the routine has not run for this version yet: in a Demo start as in Live, before the
        // person chooses, and writing nothing under the data directory but its own record (`machine-setup.ts`).
        // On Windows, a carried jason.exe an update moved out of the folder and the installer never replaced is put back from
        // the updater's store where the folder is still the version the stored image came from (`carried-restore.ts`).
        if (process.platform === 'win32' && app.isPackaged) {
            restoreAtStart({ executable: join(bundleDirectory(), 'jason.exe'), version: bundleVersion(bundleDirectory()), updaterCache: updaterCache(process.env, homedir(), process.platform), log: early });
        }
        machineSetup = makeMachineSetup(early);
        // Starting Jason again while it runs, or clicking it in the Dock, brings the window out of the tray. A second
        // start's link comes in its additionalData, which Electron passes as it was given; its argv may be reordered or
        // carry what Chromium added (electron.d.ts, `second-instance`).
        // Where a link waits for the page (`deep-link.ts`): sent to the window's page once that page has taken its links.
        const links = new LinkPost((target) => BrowserWindow.getAllWindows()[0]?.webContents.send(eventChannels['links.open'], target));
        app.on('second-instance', (_event, argv, _directory, data) => {
            const link = linkOf(data);
            if (link !== null) return linkArrived(link, links, early);
            // A terminal's update request, handed over by its start: taken by the window's run, and it brings nothing forward.
            const request = requestOf(data);
            if (request !== null) return windowRequests?.arrived(request);
            // A terminal's settling start, or a request that could not be read: it brings nothing forward.
            if (updateStart(argv) !== null) return;
            if (showsOnSecondStart(argv)) showWindow();
        });
        // macOS hands a link by open-url, at a cold start before ready as at a running one, so it is listened for now.
        app.on('open-url', (event, url) => {
            event.preventDefault();
            linkArrived(url, links, early);
        });
        if (fromArgs.kind === 'link') linkArrived(fromArgs.raw, links, early);
        app.on('activate', () => showWindow());
        app.on('window-all-closed', () => app.quit());
        // A Demo start, before Electron is ready: its two schemes, its page's and our switch's, are known, and no host name
        // is resolved for the rest of the run (`demo-page.ts`). A Live start is a start of its own and sets neither.
        if (runOn.mode === 'demo') demoBeforeReady(app.commandLine, protocol);
        // Where no set-up runs (an AppImage whose copy was not made), a Demo start pays the note that a start is owed itself,
        // and a Live start brings a runtime up.
        void app.whenReady().then(() => (machineSetup !== null ? machineSetup.atStart() : runOn.mode === 'demo' ? linuxOwedStart(early) : undefined));
        void app.whenReady().then(() => (runOn.mode === 'demo' ? runDemo(links) : run(links, installationWasNew)));
    }
}

/**
 * The starts a terminal's `jason update apply` makes (`update-request.ts`): no window, and on macOS no Dock icon, the
 * activation policy being set to `accessory` before Electron is ready and once more when it is. `--update-apply` takes the
 * single-instance lock of its data directory, or hands its request to the Jason Desktop that holds it and exits 3; while
 * it holds the lock, a second start's request is refused as busy and anything else a second start asks is let go.
 * `--update-settle` takes the same lock, so it never writes the rollback record while a window settles its own start;
 * where another Jason Desktop holds it, this one exits 0 having written nothing, and the next Live window's start settles
 * it (a Demo window does not).
 */
function startUpdate(updating: UpdateStart): void {
    const headless = (): void => {
        if (process.platform === 'darwin') app.setActivationPolicy('accessory');
    };
    headless();
    if (updating.kind === 'usage') {
        app.exit(runUpdateUsage(updating.id, updating.why));
        return;
    }
    const ready = app.whenReady().then(headless);
    if (updating.kind === 'settle') {
        if (!app.requestSingleInstanceLock()) {
            startLog().info('update_settle_left', {});
            app.exit(0);
            return;
        }
        void ready.then(runUpdateSettle).then((code) => app.exit(code), () => app.exit(1));
        return;
    }
    const { request } = updating;
    if (!app.requestSingleInstanceLock(handedData(request))) {
        startLog().info('update_request_handed', { To: request.to });
        app.exit(applyExits.handedOver);
        return;
    }
    const requests = new UpdateRequests((other) => refuseBusy(other, false));
    // A person who opens Jason Desktop while this start holds the lock gets nothing meanwhile: the start is remembered,
    // and the application opened as this one exits, where it installed nothing (`asksForWindow`, `openAfterRequest`).
    let windowAsked = false;
    app.on('second-instance', (_event, argv, _directory, data) => {
        const other = requestOf(data);
        if (other !== null) return requests.arrived(other);
        if (!asksForWindow(argv, data, openedAtLogin)) return;
        // Said once, with no window of its own to stand on and nothing waited for: the update goes on meanwhile.
        if (!windowAsked) void dialog.showMessageBox({ type: 'info', title: windowTitle, ...updatingWords, buttons: ['OK'] }).catch(() => undefined);
        windowAsked = true;
    });
    const exit = (code: number): void => {
        if (openAfterRequest(windowAsked, code)) {
            startLog().info('update_window_opened', { Exit: code });
            const form = linuxForm();
            app.relaunch(relaunchOptions(process.argv, app.isPackaged, form === null ? process.execPath : launcherOf(form, process.execPath)));
        }
        app.exit(code);
    };
    void ready.then(() => runUpdateApply(request, requests)).then(exit, () => exit(applyExits.failed));
}
