import { windowDesktop } from '../platform/window-desktop';
import { Brand } from './brand';

/**
 * What a page with no pairing says, and the way to pair it that works where it is drawn: the desktop's window pairs at
 * its own Reload, named by its key alone on Windows and Linux, whose windows show no menu bar, and a link `jason ui pair`
 * prints would open in a browser instead; a browser is paired by that link.
 */
export function PairAgain() {
    const desktop = windowDesktop();
    return (
        <main className="pair-again">
            <Brand />
            {desktop ? (
                <>
                    <h1>This window isn't paired</h1>
                    {desktop.platform === 'darwin' ? (
                        <p>
                            Choose <strong>Reload</strong> in the View menu, or press Cmd+R, and Jason pairs it again.
                        </p>
                    ) : (
                        <p>Press Ctrl+R, and Jason pairs it again.</p>
                    )}
                </>
            ) : (
                <>
                    <h1>This browser isn't paired</h1>
                    <p>
                        In a terminal, run <code>jason ui pair</code> and open the link it prints. The link works once,
                        within a minute; after that, a bookmark of this page keeps working.
                    </p>
                </>
            )}
        </main>
    );
}
