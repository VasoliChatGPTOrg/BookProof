import assert from 'node:assert/strict';
import { join } from 'node:path';
import { createRequire } from 'node:module';

const { zipSync, unzipSync, strToU8, strFromU8 } = createRequire(import.meta.url)('fflate');
const TITLE = 'Browser proof fixture';
const TEXT = 'Proof text stays on this device.';
const DRAFT = '<!-- Change to undo -->';
const EDIT = '<!-- Browser edit persisted -->';
const OPEN_TIMEOUT_MS = 120_000;
const COMMAND_TIMEOUT_MS = 15_000;
const WORKSPACE_PAINT_MS = 4_000;
const MENU_PAINT_MS = 300;
const SEARCH_PAINT_MS = 500;
const DESKTOP = { width: 1440, height: 900 };
// These controls are on the canvas. Positions refer to the fixed desktop viewport above.
const APP_MENU = { x: 20, y: 16 };
const OPEN_EPUB = { x: 80, y: 148 };
const EXPORT_EPUB = { x: 80, y: 296 };
const SEARCH = { x: 1290, y: 16 };
const MIB = 1024 * 1024;
const LARGE_CHAPTER_COUNT = 40;
const LARGE_CHAPTER_PARAGRAPHS = 256;

function fixture(large = false) {
    const chapters = ['chapter.xhtml'];
    const entries = {
        mimetype: [strToU8('application/epub+zip'), { level: 0 }],
        'META-INF/container.xml': strToU8('<container xmlns="urn:oasis:names:tc:opendocument:xmlns:container" version="1.0"><rootfiles><rootfile full-path="book.opf" media-type="application/oebps-package+xml"/></rootfiles></container>'),
        'chapter.xhtml': strToU8(xhtml(TITLE, `<h1>${TITLE}</h1><p>${TEXT}</p>`))
    };
    if (large) {
        const paragraph = `<p>${TEXT.repeat(32)}</p>`;
        for (let index = 1; index <= LARGE_CHAPTER_COUNT; index++) {
            const path = `appendix-${index}.xhtml`;
            chapters.push(path);
            entries[path] = strToU8(xhtml(`Appendix ${index}`, paragraph.repeat(LARGE_CHAPTER_PARAGRAPHS)));
        }
    }
    const links = chapters.map(path => `<li><a href="${path}">${path}</a></li>`).join('');
    entries['nav.xhtml'] = strToU8(xhtml('Contents', `<nav epub:type="toc"><h1>Contents</h1><ol>${links}</ol></nav>`));
    entries['book.opf'] = strToU8(`<package xmlns="http://www.idpf.org/2007/opf" version="3.0" unique-identifier="id" xml:lang="en">
        <metadata xmlns:dc="http://purl.org/dc/elements/1.1/"><dc:identifier id="id">urn:bookproof:browser-fixture</dc:identifier>
        <dc:title>${TITLE}</dc:title><dc:language>en</dc:language><meta property="dcterms:modified">2026-01-01T00:00:00Z</meta></metadata>
        <manifest><item id="nav" href="nav.xhtml" media-type="application/xhtml+xml" properties="nav"/>
        ${chapters.map((path, index) => `<item id="c${index}" href="${path}" media-type="application/xhtml+xml"/>`).join('')}</manifest>
        <spine>${chapters.map((_, index) => `<itemref idref="c${index}"/>`).join('')}</spine></package>`);
    const uncompressedBytes = Object.values(entries).reduce((bytes, entry) => bytes + (Array.isArray(entry) ? entry[0] : entry).length, 0);
    return { buffer: Buffer.from(zipSync(entries)), uncompressedBytes };
}

function xhtml(title, body) {
    return `<html xmlns="http://www.w3.org/1999/xhtml" xmlns:epub="http://www.idpf.org/2007/ops" xml:lang="en"><head><title>${title}</title></head><body>${body}</body></html>`;
}

async function chooseBookAction(page, action) {
    await page.mouse.click(APP_MENU.x, APP_MENU.y);
    await page.waitForTimeout(MENU_PAINT_MS);
    await page.mouse.click(action.x, action.y);
}

async function command(page, label) {
    await page.mouse.click(SEARCH.x, SEARCH.y);
    await page.waitForTimeout(SEARCH_PAINT_MS);
    await page.keyboard.type(label);
    await page.waitForTimeout(SEARCH_PAINT_MS);
    await page.keyboard.press('Enter');
}

async function openEpub(page, name, bytes) {
    const [picker] = await Promise.all([
        page.waitForEvent('filechooser', { timeout: COMMAND_TIMEOUT_MS }),
        chooseBookAction(page, OPEN_EPUB)
    ]);
    await picker.setFiles({ name, mimeType: 'application/epub+zip', buffer: bytes });
}

async function exportEpub(page) {
    const [download] = await Promise.all([
        page.waitForEvent('download', { timeout: OPEN_TIMEOUT_MS }),
        chooseBookAction(page, EXPORT_EPUB)
    ]);
    assert.equal(await download.failure(), null);
    const stream = await download.createReadStream();
    const chunks = [];
    for await (const chunk of stream) chunks.push(chunk);
    const bytes = Buffer.concat(chunks);
    const files = unzipSync(bytes);
    assert.ok(files['chapter.xhtml'], 'The exported EPUB is missing the fixture chapter');
    return { bytes, chapter: strFromU8(files['chapter.xhtml']) };
}

async function waitForCanvas(page, url) {
    await page.goto(url);
    await page.waitForSelector('canvas', { timeout: OPEN_TIMEOUT_MS });
    // The browser mounts the canvas before the native workspace's first paint.
    await page.waitForTimeout(WORKSPACE_PAINT_MS);
}

export async function exerciseDocuments(browser, engine, url, shots) {
    const context = await browser.newContext({ viewport: DESKTOP, acceptDownloads: true });
    await context.addInitScript(() => {
        // Use Avalonia's standard file-input/download fallback so Playwright can drive the chooser.
        delete globalThis.showOpenFilePicker;
        delete globalThis.showSaveFilePicker;
    });
    const page = await context.newPage();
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
        await waitForCanvas(page, url);
        const original = fixture();
        await openEpub(page, 'proof.epub', original.buffer);
        await page.waitForTimeout(1_500);
        await command(page, 'Code view: HTML XML CSS');
        await page.waitForTimeout(500);
        await page.keyboard.press('Control+End');
        await page.keyboard.insertText(DRAFT);
        const edited = await page.screenshot();
        await page.keyboard.press('Control+Z');
        const undone = await page.screenshot();
        assert.ok(!edited.equals(undone), 'Undo did not change the rendered editor');
        await page.keyboard.insertText(EDIT);
        const first = await exportEpub(page);
        assert.ok(first.chapter.includes(TEXT));
        assert.ok(first.chapter.includes(EDIT), 'The exported chapter is missing the committed browser edit');
        assert.ok(!first.chapter.includes(DRAFT), 'The exported chapter still contains the undone edit');

        await waitForCanvas(page, url);
        await openEpub(page, 'proof.edited.epub', first.bytes);
        await page.waitForTimeout(1_500);
        const reopened = await exportEpub(page);
        assert.equal(reopened.chapter, first.chapter, 'The reopened EPUB changed the chapter');
        await command(page, 'Light theme');
        const light = await page.screenshot({ path: join(shots, `${engine}-document-light.png`) });
        await command(page, 'Dark theme');
        const dark = await page.screenshot({ path: join(shots, `${engine}-document-dark.png`) });
        assert.ok(!light.equals(dark), 'Switching the theme did not repaint the document');

        const memory = engine === 'chromium' ? await measureLargeBook(context, page, url) : null;
        assert.deepEqual(errors, [], 'Browser document workflow reported runtime errors');
        assert.deepEqual(uploads, [], 'Browser document workflow made a cross-origin or upload request');
        return { engine, exportedBytes: first.bytes.length, memory };
    } catch (error) {
        await page.screenshot({ path: join(shots, `${engine}-document-failure.png`) });
        if (errors.length) {
            throw new Error(`Browser runtime reported: ${errors.join(' | ')}`, { cause: error });
        }
        throw error;
    } finally {
        await context.close();
    }
}

async function measureLargeBook(context, page, url) {
    await waitForCanvas(page, url);
    const cdp = await context.newCDPSession(page);
    const memoryMiB = async () => {
        const { usedSize, backingStorageSize } = await cdp.send('Runtime.getHeapUsage');
        return { heap: Math.round(usedSize / MIB), backingStorage: Math.round(backingStorageSize / MIB) };
    };
    const before = await memoryMiB();
    const large = fixture(true);
    await openEpub(page, 'large-proof.epub', large.buffer);
    await page.waitForTimeout(5_000);
    const exported = await exportEpub(page);
    assert.ok(exported.chapter.includes(TEXT));
    return { uncompressedBytes: large.uncompressedBytes, compressedBytes: large.buffer.length, before, after: await memoryMiB() };
}
