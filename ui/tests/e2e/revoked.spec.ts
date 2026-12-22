import { expect, quietDesktop, test } from './fixtures';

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
