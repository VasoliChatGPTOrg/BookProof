// Issue #567 (owner decision 2026-12-18: print must work in the WebAssembly head): the demo's revision is laid out by the
// print engine inside the tab and Export PDF hands the browser a download whose bytes are a PDF. Without the engine the
// command only says that print needs the desktop, and without the browser save path it wrote nothing.
// Issue #418 (native print dialog, platform adapters): Print hands the same PDF to the browser, which prints it. A print dialog
// cannot be answered by a script, so the browser here says that it shows no PDF inside a page, and the PDF comes in a new tab.
import assert from 'node:assert/strict';
import { join } from 'node:path';
import { writeFile } from 'node:fs/promises';
import { runCommand, waitForSteadyPaint } from './scan-workflow.mjs';

const OPEN_TIMEOUT_MS = 120_000;
// The engine lays out the whole demo book in the interpreted WebAssembly runtime before the download starts.
const EXPORT_TIMEOUT_MS = 300_000;
const DESKTOP = { width: 1440, height: 900 };
const EXPORT_PDF = 'Export PDF';
const PRINT = 'Print';
const PDF_SIGNATURE = '%PDF-';
const MINIMUM_PDF_BYTES = 2_000;

export async function exercisePrint(browser, engine, url, shots) {
    const context = await browser.newContext({ viewport: DESKTOP, colorScheme: 'light', acceptDownloads: true });
    await context.addInitScript(() => {
        // Use Avalonia's standard download fallback so Playwright receives the file.
        delete globalThis.showSaveFilePicker;
        Object.defineProperty(navigator, 'pdfViewerEnabled', { get: () => false });
        globalThis.open = url => {
            globalThis.printedPdf = url;
            return {};
        };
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

        await runCommand(page, PRINT);
        await page.waitForFunction(() => globalThis.printedPdf, null, { timeout: EXPORT_TIMEOUT_MS });
        const printed = await page.evaluate(async () => [...new Uint8Array(await (await fetch(globalThis.printedPdf)).arrayBuffer())]);
        assert.ok(Buffer.from(printed).equals(pdf), 'The browser prints another PDF than Export PDF writes');
        assert.equal(errors.length, 0, `Runtime errors while printing: ${errors.slice(0, 5).join(' | ')}`);
        return { engine, name: download.suggestedFilename(), bytes: pdf.length, seconds: Math.round((Date.now() - started) / 1000) };
    } finally {
        await page.screenshot({ path: join(shots, `${engine}-print.png`) }).catch(() => {});
        await context.close();
    }
}
