// Loads the published WebAssembly site under a project path, as GitHub Pages serves it, and checks that the real
// workspace starts, stays on its own origin and reacts to input.
//
//   node tests/browser/smoke.mjs <site directory> [<screenshot directory>]
import { createServer } from 'node:http';
import { readFile, mkdir, writeFile } from 'node:fs/promises';
import { extname, join, normalize } from 'node:path';
import { createRequire } from 'node:module';
import { fileURLToPath } from 'node:url';
import { exerciseDocuments } from './document-workflow.mjs';
import { exerciseScan } from './scan-workflow.mjs';
import { exercisePrint } from './print-workflow.mjs';

// CommonJS resolution also finds a globally installed Playwright.
const { chromium, firefox, webkit, devices } = createRequire(import.meta.url)('playwright');

const [site, shots = 'artifacts/browser-smoke'] = process.argv.slice(2);
if (!site) throw new Error('Pass the published site directory.');

const BASE = '/BookProof/app/';
const START_TIMEOUT_MS = 120_000;
const SETTLE_MS = 4_000;
// A blank or crashed canvas compresses to a few kilobytes; the workspace does not.
const MINIMUM_SCREENSHOT_BYTES = 30_000;
const APPLICATION_MENU = { x: 20, y: 16 };
const TYPES = { '.html': 'text/html', '.js': 'text/javascript', '.mjs': 'text/javascript', '.css': 'text/css', '.json': 'application/json',
    '.wasm': 'application/wasm', '.dat': 'application/octet-stream', '.txt': 'text/plain' };

const server = createServer(async (request, response) => {
    const path = decodeURIComponent(new URL(request.url, 'http://localhost').pathname);
    if (!path.startsWith(BASE)) {
        response.writeHead(404).end();
        return;
    }
    const relative = normalize(path.slice(BASE.length) || 'index.html');
    try {
        const body = await readFile(join(site, relative.endsWith('/') ? relative + 'index.html' : relative));
        response.writeHead(200, { 'Content-Type': TYPES[extname(relative)] ?? 'application/octet-stream' }).end(body);
    } catch {
        response.writeHead(404).end();
    }
});
await new Promise(resolve => server.listen(0, resolve));
const origin = `http://localhost:${server.address().port}`;
await mkdir(shots, { recursive: true });

const failures = [];
const check = (condition, message) => { if (!condition) failures.push(message); };

async function visit(name, contextOptions) {
    const browser = await chromium.launch();
    const page = await (await browser.newContext(contextOptions)).newPage();
    const errors = [];
    const origins = new Set();
    const refused = [];
    page.on('pageerror', error => errors.push(String(error)));
    page.on('console', message => { if (message.type() === 'error') errors.push(message.text()); });
    page.on('request', request => origins.add(new URL(request.url()).origin));
    page.on('response', response => { if (response.status() >= 400) refused.push(`${response.status()} ${response.url()}`); });

    await page.goto(`${origin}${BASE}?demo`);
    await page.waitForSelector('canvas', { timeout: START_TIMEOUT_MS });
    await page.waitForTimeout(SETTLE_MS * 3);
    const started = await page.screenshot({ path: join(shots, `${name}-started.png`) });

    // The application menu button is the first control of the header in every layout; opening it must repaint the view.
    const viewport = page.viewportSize();
    if (contextOptions.hasTouch) {
        await page.touchscreen.tap(APPLICATION_MENU.x, APPLICATION_MENU.y);
    } else {
        await page.mouse.click(APPLICATION_MENU.x, APPLICATION_MENU.y);
    }
    await page.waitForTimeout(SETTLE_MS);
    const switched = await page.screenshot({ path: join(shots, `${name}-menu.png`) });

    check(errors.length === 0, `${name}: runtime errors: ${errors.slice(0, 5).join(' | ')}`);
    check(refused.length === 0, `${name}: failed requests: ${refused.slice(0, 5).join(' | ')}`);
    check(origins.size === 1 && origins.has(origin), `${name}: requests left the site: ${[...origins].join(', ')}`);
    check(started.length > MINIMUM_SCREENSHOT_BYTES, `${name}: the canvas looks blank (${started.length} bytes)`);
    check(!started.equals(switched), `${name}: opening the application menu changed nothing`);
    await browser.close();
    return { name, viewport, screenshotBytes: started.length, errors, refused, origins: [...origins] };
}

const results = [
    await visit('desktop', { viewport: { width: 1440, height: 900 } }),
    await visit('tablet-landscape', { ...devices['iPad Pro 11 landscape'] }),
    await visit('tablet-portrait', { ...devices['iPad Pro 11'] }),
    await visit('phone', { ...devices['Pixel 7'] })
];
const requestedEngines = new Set((process.env.BOOKPROOF_BROWSER_ENGINES ?? 'chromium').split(' '));
const documentRuns = [];
for (const [engine, type] of Object.entries({ chromium, firefox, webkit })) {
    if (!requestedEngines.has(engine)) {
        documentRuns.push({ engine, status: 'skipped', reason: 'Playwright engine unavailable or not selected' });
        console.log(`SKIP ${engine}: Playwright engine unavailable or not selected`);
        continue;
    }
    let browser;
    try {
        browser = await type.launch();
        const result = await exerciseDocuments(browser, engine, `${origin}${BASE}`, shots);
        documentRuns.push({ status: 'passed', ...result });
        console.log(`PASS ${engine}: ${JSON.stringify(result)}`);
    } catch (error) {
        failures.push(`${engine}: ${error.stack ?? error}`);
        documentRuns.push({ engine, status: 'failed' });
    } finally {
        await browser?.close();
    }
}
// Issue #572: the scan workflow (three-way comparison, text layer, large-scan memory) is verified in Chromium, whose
// DevTools protocol reports the heap counters; other engines are recorded as not covered rather than as passed.
let scanRun = { engine: 'chromium', status: 'skipped', reason: 'Chromium unavailable or not selected' };
if (requestedEngines.has('chromium')) {
    let browser;
    try {
        browser = await chromium.launch();
        const samples = fileURLToPath(new URL('../../samples/', import.meta.url));
        scanRun = { status: 'passed', ...await exerciseScan(browser, 'chromium', `${origin}${BASE}`, shots, samples) };
        console.log(`PASS chromium scan: ${JSON.stringify(scanRun)}`);
    } catch (error) {
        failures.push(`chromium scan: ${error.stack ?? error}`);
        scanRun = { engine: 'chromium', status: 'failed' };
    } finally {
        await browser?.close();
    }
}
// Issue #567: the browser head prints; Export PDF must download a PDF the engine laid out in the tab (Chromium only, as the scan run).
let printRun = { engine: 'chromium', status: 'skipped', reason: 'Chromium unavailable or not selected' };
if (requestedEngines.has('chromium')) {
    let browser;
    try {
        browser = await chromium.launch();
        printRun = { status: 'passed', ...await exercisePrint(browser, 'chromium', `${origin}${BASE}`, shots) };
        console.log(`PASS chromium print: ${JSON.stringify(printRun)}`);
    } catch (error) {
        failures.push(`chromium print: ${error.stack ?? error}`);
        printRun = { engine: 'chromium', status: 'failed' };
    } finally {
        await browser?.close();
    }
}
server.close();
await writeFile(join(shots, 'smoke.json'), JSON.stringify({ base: BASE, results, documentRuns, scanRun, printRun, failures }, null, 2));
for (const failure of failures) console.error('FAIL ' + failure);
console.log(`${results.length} browser layouts visited; ${failures.length} failures.`);
process.exit(failures.length ? 1 : 0);
