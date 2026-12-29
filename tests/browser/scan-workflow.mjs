// Issue #572 (restored #402), criteria 1 and 3: the browser build opens a PDF scan, shows its pages and reads its text
// layer with all processing in the tab, and the demo opens with its scan for a three-way comparison. Criterion 4: the
// cost of a larger scan is measured in the tab and recorded in smoke.json for docs/PLATFORMS.md.
import assert from 'node:assert/strict';
import { readFile } from 'node:fs/promises';
import { join } from 'node:path';
import { scanFixture } from './scan-fixture.mjs';

const OPEN_TIMEOUT_MS = 120_000;
const COMMAND_TIMEOUT_MS = 15_000;
const PAINT_POLL_MS = 500;
const STEADY_POLLS = 6;
const PALETTE_PAINT_MS = 800;
const MENU_PAINT_MS = 500;
const DESKTOP = { width: 1440, height: 900 };
const DESKTOP_VIEW = { x: 0, y: 0, ...DESKTOP };
const MIB = 1024 * 1024;
// A rendered page of the sample scan compresses to tens of kilobytes; an empty pane to a few.
const MINIMUM_PAGE_CAPTURE_BYTES = 8_000;
const LARGE_SCAN_PAGES = 120;
const LARGE_SCAN_DPI = 200;
// Positions on the canvas at the fixed desktop viewport, in the three-way Compare layout. #709 (V18) made the ribbon and the
// document tabs lower and the reading toolbar narrower.
const PALETTE_SEARCH = { x: 728, y: 243 };
const PALETTE = { x: 420, y: 215, width: 620, height: 120 };
const ORIGINAL_SOURCE_MENU = { x: 75, y: 47 };
const SCAN_SOURCE_MENU = { x: 200, y: 47 };
const CHOOSE_FILE_OFFSET_Y = 30;
const PDF_PREVIOUS = { x: 285, y: 188 };
const PDF_NEXT = { x: 403, y: 188 };
const PDF_PAGE = { x: 285, y: 216, width: 365, height: 360 };
const PDF_PAGE_COUNT = { x: 368, y: 176, width: 22, height: 24 };
const ORIGINAL_PANE = { x: 680, y: 171, width: 355, height: 410 };
const REPLACE_CONFIRMATION = { x: 470, y: 395, width: 520, height: 130 };
const REPLACE_WITHOUT_SAVING = { x: 722, y: 500 };

// Avalonia focuses an off-screen input that scrolls the document by a few pixels; every canvas position assumes none.
async function unscrolled(page) {
    await page.evaluate(() => { document.scrollingElement.scrollTop = 0; });
}

async function click(page, point) {
    await unscrolled(page);
    await page.mouse.click(point.x, point.y);
}

async function capture(page, clip, path) {
    await unscrolled(page);
    return page.screenshot({ clip, path });
}

async function waitFor(page, condition, message) {
    const deadline = Date.now() + OPEN_TIMEOUT_MS;
    do {
        if (await condition()) return;
        await page.waitForTimeout(PAINT_POLL_MS);
    } while (Date.now() < deadline);
    assert.fail(message);
}

async function waitForChange(page, clip, before, message) {
    await waitFor(page, async () => !(await capture(page, clip)).equals(before), message);
}

/** The demo loads its books and scan after the first paint and then returns to Edit; it is done once nothing repaints. */
export async function waitForSteadyPaint(page) {
    let previous = null;
    let steady = 0;
    await waitFor(page, async () => {
        const current = await capture(page, DESKTOP_VIEW);
        steady = previous?.equals(current) ? steady + 1 : 0;
        previous = current;
        return steady >= STEADY_POLLS;
    }, 'The demo workspace did not finish painting');
}

async function waitForRenderedPage(page, message) {
    await waitFor(page, async () => (await capture(page, PDF_PAGE)).length > MINIMUM_PAGE_CAPTURE_BYTES, message);
}

/** Runs a command through the command palette (Ctrl+Shift+P), which lists every catalog command by its title. */
export async function runCommand(page, title) {
    const closed = await capture(page, PALETTE);
    for (let attempt = 0; attempt < 2; attempt++) {
        await page.keyboard.press('Control+Shift+P');
        await page.waitForTimeout(PALETTE_PAINT_MS);
        if (!(await capture(page, PALETTE)).equals(closed)) break;
        // The shortcut needs keyboard focus inside the workspace; the palette area is the document surface.
        await page.keyboard.press('Escape');
        await click(page, { x: PALETTE.x + PALETTE.width / 2, y: PALETTE.y + PALETTE.height + 200 });
    }
    await click(page, PALETTE_SEARCH);
    await page.keyboard.type(title);
    await page.waitForTimeout(PALETTE_PAINT_MS);
    await page.keyboard.press('Enter');
}

async function chooseSourceFile(page, menu, name, mimeType, buffer) {
    const [picker] = await Promise.all([
        page.waitForEvent('filechooser', { timeout: COMMAND_TIMEOUT_MS }),
        (async () => {
            await click(page, menu);
            await page.waitForTimeout(MENU_PAINT_MS);
            await click(page, { x: menu.x, y: menu.y + CHOOSE_FILE_OFFSET_Y });
        })()
    ]);
    await picker.setFiles({ name, mimeType, buffer });
}

/** The tab's memory: the WebAssembly linear memory, which only grows, and, in Chromium, V8's heap counters (#691: null elsewhere). */
async function memory(page, cdp) {
    const wasm = await page.evaluate(() => globalThis.getDotnetRuntime?.(0)?.Module?.HEAPU8?.length ?? null);
    assert.ok(Number.isFinite(wasm), 'The .NET runtime did not expose its WebAssembly memory');
    if (!cdp) return { wasm: Math.round(wasm / MIB), heap: null, backingStorage: null };
    const { usedSize, backingStorageSize } = await cdp.send('Runtime.getHeapUsage');
    return { wasm: Math.round(wasm / MIB), heap: Math.round(usedSize / MIB), backingStorage: Math.round(backingStorageSize / MIB) };
}

export async function exerciseScan(browser, engine, url, shots, samples) {
    const context = await browser.newContext({ viewport: DESKTOP, colorScheme: 'light' });
    await context.addInitScript(() => {
        // Use Avalonia's standard file-input fallback so Playwright can drive the chooser.
        delete globalThis.showOpenFilePicker;
        delete globalThis.showSaveFilePicker;
    });
    const page = await context.newPage();
    // Only Chromium speaks the DevTools protocol (#691).
    const cdp = engine === 'chromium' ? await context.newCDPSession(page) : null;
    const errors = [];
    const uploads = [];
    const baseOrigin = new URL(url).origin;
    page.on('pageerror', error => errors.push(String(error)));
    page.on('request', request => {
        const target = new URL(request.url());
        if (target.protocol === 'blob:' && target.origin === baseOrigin) return;
        if (target.origin !== baseOrigin || (request.method() !== 'GET' && request.method() !== 'HEAD') || request.postDataBuffer()) {
            uploads.push(`${request.method()} ${target.origin}${target.pathname}`);
        }
    });
    try {
        const started = Date.now();
        await page.goto(`${url}?demo`);
        await page.waitForSelector('canvas', { timeout: OPEN_TIMEOUT_MS });
        await waitForSteadyPaint(page);

        // The demo loads its scan; three-way Compare shows its current page beside the original and the revision.
        await page.mouse.move(DESKTOP.width / 2, DESKTOP.height / 2);
        await runCommand(page, 'Three-way PDF comparison');
        await waitForRenderedPage(page, 'Three-way Compare did not show a rendered page of the demo scan');
        const demoOpenMs = Date.now() - started;
        const demoMemory = await memory(page, cdp);
        await page.screenshot({ path: join(shots, `${engine}-scan-three-way.png`) });

        // Another page renders on demand.
        const shown = await capture(page, PDF_PAGE);
        await click(page, PDF_NEXT);
        await waitForChange(page, PDF_PAGE, shown, 'The next scan page did not render');
        const next = await capture(page, PDF_PAGE);
        await click(page, PDF_PREVIOUS);
        await waitForChange(page, PDF_PAGE, next, 'The previous scan page did not render again');

        // Issue #224 in the browser: without printed page markers the original can follow the scan only by the scan's
        // text layer, so the original moving with the next scan page shows that the tab read that layer.
        const markerless = (await readFile(join(samples, 'original.html'), 'utf8')).replace(/<a role="doc-pagebreak"[^>]*><\/a>/g, '');
        assert.notEqual(markerless, await readFile(join(samples, 'original.html'), 'utf8'), 'The sample original lost its page markers');
        const beforeOriginal = await capture(page, ORIGINAL_PANE);
        await chooseSourceFile(page, ORIGINAL_SOURCE_MENU, 'original.html', 'text/html', Buffer.from(markerless));
        await waitForChange(page, ORIGINAL_PANE, beforeOriginal, 'The markerless original did not open');
        await runCommand(page, 'Sync group: PDF + Original');
        await runCommand(page, 'Locked synchronization');
        await page.waitForTimeout(PALETTE_PAINT_MS);
        const unsynchronized = await capture(page, ORIGINAL_PANE, join(shots, `${engine}-scan-markerless.png`));
        await click(page, PDF_NEXT);
        await waitForChange(page, ORIGINAL_PANE, unsynchronized, 'The markerless original did not follow the scan by its text layer');
        await page.screenshot({ path: join(shots, `${engine}-scan-text-sync.png`) });

        // A larger synthetic scan: what opening it costs the tab.
        const large = scanFixture({ pages: LARGE_SCAN_PAGES, dpi: LARGE_SCAN_DPI });
        const beforeLarge = await memory(page, cdp);
        const count = await capture(page, PDF_PAGE_COUNT);
        const opening = Date.now();
        const unconfirmed = await capture(page, REPLACE_CONFIRMATION);
        await chooseSourceFile(page, SCAN_SOURCE_MENU, 'large-scan.pdf', 'application/pdf', large);
        // The markerless original left unsaved changes, so replacing the scan asks first (the single-view dialog fix of #572).
        await waitForChange(page, REPLACE_CONFIRMATION, unconfirmed, 'Replacing the scan with unsaved changes did not ask for confirmation');
        await page.screenshot({ path: join(shots, `${engine}-scan-replace.png`) });
        await click(page, REPLACE_WITHOUT_SAVING);
        await waitForChange(page, PDF_PAGE_COUNT, count, 'The large scan did not open');
        await waitForRenderedPage(page, 'The large scan did not show a rendered page');
        const largeOpenMs = Date.now() - opening;
        const afterLarge = await memory(page, cdp);
        await page.screenshot({ path: join(shots, `${engine}-scan-large.png`) });

        assert.deepEqual(errors, [], 'The browser scan workflow reported runtime errors');
        assert.deepEqual(uploads, [], 'The browser scan workflow made a cross-origin or upload request');
        return {
            engine,
            demoOpenMs,
            demoMemoryMiB: demoMemory,
            largeScan: { pages: LARGE_SCAN_PAGES, dpi: LARGE_SCAN_DPI, bytes: large.length, openMs: largeOpenMs, beforeMiB: beforeLarge, afterMiB: afterLarge }
        };
    } catch (error) {
        await page.screenshot({ path: join(shots, `${engine}-scan-failure.png`) });
        if (errors.length) {
            throw new Error(`Browser runtime reported: ${errors.join(' | ')}`, { cause: error });
        }
        throw error;
    } finally {
        await cdp?.detach();
        await context.close();
    }
}
