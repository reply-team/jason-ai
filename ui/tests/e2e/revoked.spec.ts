import { expect, openBySearch, quietDesktop, test } from './fixtures';

test('a revoked token lands on the pair-again screen and the stored pairing is cleared', async ({ page, jason }) => {
    await page.addInitScript(quietDesktop);
    const { url } = await jason.uiPair();
    await page.goto(url);
    await expect(page.locator('.jc-console .side')).toBeVisible();

    await jason.uiRevoke('--all');
    await page.reload();
    await expect(page.getByText(/isn't paired/)).toBeVisible();
    expect(await page.evaluate(() => localStorage.getItem('jason.ui.session'))).toBeNull();
    // Drawn in the console by the stylesheet its screens have: without it the mark is as large as the window.
    const mark = await page.locator('.pair-again .mark').boundingBox();
    expect(mark?.width).toBe(24);
});

test('a link opened in the page already drawn pairs it without loading it again, and what is typed stays', async ({
    page,
    jason,
}) => {
    await page.addInitScript(quietDesktop);
    await page.goto((await jason.uiPair()).url);
    await expect(page.locator('.jc-console .side')).toBeVisible();
    const box = page.locator('.area > .pane:not([hidden]) textarea').first();
    await box.fill('half a thought');
    await page.evaluate(() => ((window as unknown as { drawnOnce: boolean }).drawnOnce = true));

    await jason.uiRevoke('--all');
    // The address differs after its # alone, as the desktop's Reload has it: the browser loads nothing.
    await page.goto((await jason.uiPair()).url);
    await expect.poll(async () => (await jason.uiTokens()).items.length).toBe(1);
    expect(await page.evaluate(() => (window as unknown as { drawnOnce?: boolean }).drawnOnce)).toBe(true);
    expect(page.url()).not.toContain('t=');
    await expect(box).toHaveValue('half a thought');
    await expect(page.getByText(/isn't paired/)).toHaveCount(0);
});

// Only a browser holds this: it calls a window's listeners in the order they were added, capturing ones no sooner, so the
// router hears of a link before the session does. happy-dom calls the capturing ones first.
test('a link opened over a page with an address leaves that page open, before the window says it is unpaired and after', async ({
    page,
    jason,
}) => {
    await page.addInitScript(quietDesktop);
    await page.goto((await jason.uiPair()).url);
    await expect(page.locator('.jc-console .side')).toBeVisible();
    await openBySearch(page, 'People');
    const search = page.locator('.area > .pane:not([hidden])').getByRole('searchbox');
    await search.fill('half a name');
    await expect.poll(() => page.url()).toContain('#/people?q=half');
    const address = page.url();

    await page.goto((await jason.uiPair()).url);
    await expect.poll(() => page.url()).toBe(address);
    await expect.poll(async () => (await jason.uiTokens()).items.length).toBe(1);
    await expect(search).toHaveValue('half a name');

    // The window says it is unpaired by itself once its stream is refused, or at its next call. An address of its own makes
    // that call, and is where the page stands whichever of the two came first.
    await jason.uiRevoke('--all');
    await page.evaluate(() => (location.hash = '#/people?q=half%20a%20name%20more'));
    await expect(page.getByText(/isn't paired/)).toBeVisible();
    await page.goto((await jason.uiPair()).url);
    await expect(search).toHaveValue('half a name more');
    expect(page.url()).toContain('#/people?q=half');
});
