// Issue #567 (owner decision 2026-12-18: print must work in the WebAssembly head): the demo's revision is laid out by the
// print engine inside the tab and Export PDF hands the browser a download whose bytes are a PDF. Without the engine the
// command only says that print needs the desktop, and without the browser save path it wrote nothing.
import assert from 'node:assert/strict';
import { join } from 'node:path';
import { writeFile } from 'node:fs/promises';
import { runCommand, waitForSteadyPaint } from './scan-workflow.mjs';

const OPEN_TIMEOUT_MS = 120_000;
// The engine lays out the whole demo book in the interpreted WebAssembly runtime before the download starts.
const EXPORT_TIMEOUT_MS = 300_000;
const DESKTOP = { width: 1440, height: 900 };
const EXPORT_PDF = 'Export PDF';
const PDF_SIGNATURE = '%PDF-';
const MINIMUM_PDF_BYTES = 2_000;

export async function exercisePrint(browser, engine, url, shots) {
    const context = await browser.newContext({ viewport: DESKTOP, colorScheme: 'light', acceptDownloads: true });
    await context.addInitScript(() => {
        // Use Avalonia's standard download fallback so Playwright receives the file.
        delete globalThis.showSaveFilePicker;
    });
    const page = await context.newPage();
    const errors = [];
    page.on('pageerror', error => errors.push(String(error)));
    try {
        await page.goto(`${url}?demo`);
        await page.waitForSelector('canvas', { timeout: OPEN_TIMEOUT_MS });
        await waitForSteadyPaint(page);
        const started = Date.now();
        const [download] = await Promise.all([
            page.waitForEvent('download', { timeout: EXPORT_TIMEOUT_MS }),
            runCommand(page, EXPORT_PDF)
        ]);
        assert.equal(await download.failure(), null);
        const chunks = [];
        for await (const chunk of await download.createReadStream()) chunks.push(chunk);
        const pdf = Buffer.concat(chunks);
        await writeFile(join(shots, `${engine}-print.pdf`), pdf);
        assert.equal(pdf.subarray(0, PDF_SIGNATURE.length).toString('latin1'), PDF_SIGNATURE, 'The exported print is not a PDF');
        assert.ok(pdf.length > MINIMUM_PDF_BYTES, `The exported PDF is too small to hold pages (${pdf.length} bytes)`);
        assert.equal(errors.length, 0, `Runtime errors while printing: ${errors.slice(0, 5).join(' | ')}`);
        return { engine, name: download.suggestedFilename(), bytes: pdf.length, seconds: Math.round((Date.now() - started) / 1000) };
    } finally {
        await page.screenshot({ path: join(shots, `${engine}-print.png`) }).catch(() => {});
        await context.close();
    }
}
