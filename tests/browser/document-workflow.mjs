import assert from 'node:assert/strict';
import { join } from 'node:path';
import { createRequire } from 'node:module';

const { zipSync, unzipSync, strToU8, strFromU8 } = createRequire(import.meta.url)('fflate');
const TITLE = 'Browser proof fixture';
const TEXT = 'Proof text stays on this device.';
const DRAFT = 'x';
const EDIT = ' Browser edit persisted.';
const OPEN_TIMEOUT_MS = 120_000;
const COMMAND_TIMEOUT_MS = 15_000;
const WORKSPACE_PAINT_MS = 4_000;
const MENU_PAINT_MS = 300;
const CONTROL_PAINT_MS = 500;
const DESKTOP = { width: 1440, height: 900 };
// These controls are on the canvas. Positions refer to the fixed desktop viewport above.
const APP_MENU = { x: 20, y: 16 };
const OPEN_EPUB = { x: 80, y: 148 };
const EXPORT_EPUB = { x: 80, y: 296 };
const CODE_VIEW = { x: 1066, y: 157 };
const CODE_TEXT = { x: 470, y: 215 };
const SOURCE_SURFACE = { x: 267, y: 174, width: 900, height: 350 };
const HEADER = { x: 0, y: 0, width: DESKTOP.width, height: 32 };
const BOOK_TITLE = { x: 700, y: 8, width: 265, height: 18 };
const MIB = 1024 * 1024;
const LARGE_CHAPTER_COUNT = 40;
const LARGE_CHAPTER_PARAGRAPHS = 256;

function fixture(large = false) {
    const chapters = ['chapter.xhtml'];
    const entries = {
        mimetype: [strToU8('application/epub+zip'), { level: 0 }],
        'META-INF/container.xml': strToU8('<container xmlns="urn:oasis:names:tc:opendocument:xmlns:container" version="1.0"><rootfiles><rootfile full-path="book.opf" media-type="application/oebps-package+xml"/></rootfiles></container>'),
        'chapter.xhtml': strToU8(xhtml(TITLE, `<h1>${TITLE}</h1>\n<p>${TEXT}</p>`))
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
    return `<html xmlns="http://www.w3.org/1999/xhtml" xmlns:epub="http://www.idpf.org/2007/ops" xml:lang="en"><head><title>${title}</title></head><body>\n${body}\n</body></html>`;
}

async function chooseBookAction(page, action, menuCapture) {
    await page.mouse.click(APP_MENU.x, APP_MENU.y);
    await page.waitForTimeout(MENU_PAINT_MS);
    if (menuCapture) await page.screenshot({ path: menuCapture });
    await page.mouse.click(action.x, action.y);
}

async function openEpub(page, name, bytes) {
    const [picker] = await Promise.all([
        page.waitForEvent('filechooser', { timeout: COMMAND_TIMEOUT_MS }),
        chooseBookAction(page, OPEN_EPUB)
    ]);
    await picker.setFiles({ name, mimeType: 'application/epub+zip', buffer: bytes });
}

async function exportEpub(page, menuCapture) {
    const [download] = await Promise.all([
        page.waitForEvent('download', { timeout: OPEN_TIMEOUT_MS }),
        chooseBookAction(page, EXPORT_EPUB, menuCapture)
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

async function placeParagraphCaret(page) {
    // The fixture's paragraph is the penultimate line. Move just before its closing tag.
    await page.keyboard.press('Control+End');
    await page.keyboard.press('ArrowUp');
    await page.keyboard.press('End');
    for (const _ of '</p>') await page.keyboard.press('ArrowLeft');
}

async function editChapter(page, engine, shots) {
    const design = await page.screenshot({ clip: SOURCE_SURFACE });
    await page.mouse.click(CODE_VIEW.x, CODE_VIEW.y);
    await page.waitForTimeout(CONTROL_PAINT_MS);
    const code = await page.screenshot({ clip: SOURCE_SURFACE });
    assert.ok(!design.equals(code), 'The Code view did not open');

    await page.mouse.click(CODE_TEXT.x, CODE_TEXT.y);
    await placeParagraphCaret(page);
    await page.keyboard.type(DRAFT);
    const edited = await page.screenshot({ clip: SOURCE_SURFACE, path: join(shots, `${engine}-document-draft.png`) });
    await page.keyboard.press('Control+Z');
    const undone = await page.screenshot({ clip: SOURCE_SURFACE, path: join(shots, `${engine}-document-undo.png`) });
    assert.ok(!edited.equals(undone), 'Undo did not change the rendered editor');
    await placeParagraphCaret(page);
    // Issue #574, restored from #404 (edit text, undo, export and reopen): builds 716 and 719 inserted the edit with
    // keyboard.insertText after </html> and exported the chapter without it. Avalonia's browser host takes text from
    // keydown and compositionend only, so a bare beforeinput/input pair never reaches the editor. This check keeps
    // such lost input apart from an export that loses a committed edit.
    await page.keyboard.type(EDIT);
    const committed = await page.screenshot({ clip: SOURCE_SURFACE, path: join(shots, `${engine}-document-edit.png`) });
    assert.ok(!committed.equals(undone), 'The typed browser edit did not reach the Code editor');
}

async function checkSystemTheme(page, engine, shots) {
    const light = await page.screenshot({ clip: HEADER });
    await page.screenshot({ path: join(shots, `${engine}-document-light.png`) });

    // A fresh workspace uses System appearance and follows the browser's platform color change.
    await page.emulateMedia({ colorScheme: 'dark' });
    await page.waitForTimeout(CONTROL_PAINT_MS);
    const dark = await page.screenshot({ clip: HEADER });
    await page.screenshot({ path: join(shots, `${engine}-document-dark.png`) });
    assert.ok(!light.equals(dark), 'The workspace did not repaint after the system theme changed');
}

export async function exerciseDocuments(browser, engine, url, shots) {
    const context = await browser.newContext({ viewport: DESKTOP, acceptDownloads: true, colorScheme: 'light' });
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
        await editChapter(page, engine, shots);
        const first = await exportEpub(page);
        assert.ok(first.chapter.includes(TEXT + EDIT), 'The exported paragraph is missing the committed browser edit');
        assert.ok(!first.chapter.includes(TEXT + DRAFT), 'The exported paragraph still contains the undone edit');

        await waitForCanvas(page, url);
        await openEpub(page, 'proof.edited.epub', first.bytes);
        await page.waitForTimeout(1_500);
        const reopened = await exportEpub(page);
        assert.equal(reopened.chapter, first.chapter, 'The reopened EPUB changed the chapter');
        await checkSystemTheme(page, engine, shots);

        const large = await exerciseLargeBook(context, page, engine, url, shots);
        assert.deepEqual(errors, [], 'Browser document workflow reported runtime errors');
        assert.deepEqual(uploads, [], 'Browser document workflow made a cross-origin or upload request');
        return { engine, exportedBytes: first.bytes.length, ...large };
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

async function waitForBookTitle(page, title, message) {
    const deadline = Date.now() + OPEN_TIMEOUT_MS;
    let currentTitle;
    do {
        currentTitle = await page.screenshot({ clip: BOOK_TITLE });
        if (currentTitle.equals(title)) return;
        await page.waitForTimeout(CONTROL_PAINT_MS);
    } while (Date.now() < deadline);
    assert.fail(message);
}

// Issue #537, restored from #483 (a large EPUB exports from the browser head in every installed engine): 3600945
// dropped this export after runs 725 and 726 timed out waiting for its download, and 1839e9f6 restored it. The export
// must download intact entries and the copy must open again, so the check also reopens it and records its duration.
async function exerciseLargeBook(context, page, engine, url, shots) {
    // Both EPUB fixtures use the same title. Match the painted title of the already opened fixture.
    const openedTitle = await page.screenshot({ clip: BOOK_TITLE });
    await waitForCanvas(page, url);
    const emptyTitle = await page.screenshot({ clip: BOOK_TITLE });
    assert.ok(!emptyTitle.equals(openedTitle), 'The workspace title did not reset');

    const cdp = engine === 'chromium' ? await context.newCDPSession(page) : null;
    const large = fixture(true);
    let memory = null;
    try {
        const memoryMiB = async () => {
            const { usedSize, backingStorageSize } = await cdp.send('Runtime.getHeapUsage');
            assert.ok(Number.isFinite(usedSize) && Number.isFinite(backingStorageSize), 'Chromium did not report both memory counters');
            return { heap: Math.round(usedSize / MIB), backingStorage: Math.round(backingStorageSize / MIB) };
        };
        const before = cdp ? await memoryMiB() : null;
        await openEpub(page, 'large-proof.epub', large.buffer);
        await waitForBookTitle(page, openedTitle, 'The large EPUB title did not appear');

        if (cdp) {
            memory = {
                uncompressedBytes: large.uncompressedBytes,
                compressedBytes: large.buffer.length,
                before,
                after: await memoryMiB()
            };
        }
    } finally {
        await cdp?.detach();
    }

    await page.screenshot({ path: join(shots, `${engine}-large-document.png`) });
    const exportStarted = Date.now();
    const exported = await exportEpub(page, join(shots, `${engine}-large-export-menu.png`));
    const largeExportMs = Date.now() - exportStarted;
    const originalFiles = unzipSync(large.buffer);
    const exportedFiles = unzipSync(exported.bytes);
    assert.deepEqual(Object.keys(exportedFiles).sort(), Object.keys(originalFiles).sort(), 'Large EPUB entries changed');
    for (const [path, bytes] of Object.entries(originalFiles)) {
        assert.deepEqual(exportedFiles[path], bytes, `The large EPUB changed ${path}`);
    }

    // The downloaded copy is a valid EPUB for the browser head itself: it opens again in a fresh workspace.
    await waitForCanvas(page, url);
    await openEpub(page, 'large-proof.edited.epub', exported.bytes);
    await waitForBookTitle(page, openedTitle, 'The exported large EPUB did not reopen');
    await page.screenshot({ path: join(shots, `${engine}-large-reopened.png`) });
    return { largeExportedBytes: exported.bytes.length, largeExportMs, memory };
}
