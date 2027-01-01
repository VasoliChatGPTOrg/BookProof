'use strict';

const {test} = require('node:test');
const assert = require('node:assert/strict');

// #675, #691. Bound concurrent browsers and retain the original engine order even on failure.
test('browser workers isolate failures, preserve diagnostics and close before taking another engine', async () => {
  const {runEngines} = await import('../../../tests/browser/engines.mjs');
  const closed = [];
  const type = name => ({launch: async () => ({close: async () => { closed.push(name); }})});
  const engines = {chromium: type('chromium'), firefox: type('firefox'), webkit: type('webkit')};
  const started = [];
  let release;
  const paused = new Promise(resolve => { release = resolve; });
  const pending = runEngines(engines, new Set(Object.keys(engines)), async (_, engine) => {
    started.push(engine);
    if (engine === 'chromium') await paused;
    if (engine === 'firefox') throw new Error('assertion failed');
    if (engine === 'webkit') assert.deepEqual(closed, ['firefox']);
    return {artifact: engine + '.png'};
  }, 2);
  await new Promise(resolve => setImmediate(resolve));
  release();
  const runs = await pending;
  assert.deepEqual(started, Object.keys(engines));
  assert.deepEqual(closed, ['firefox', 'webkit', 'chromium']);
  assert.deepEqual(runs.map(run => run.engine), Object.keys(engines));
  assert.deepEqual(runs.map(run => run.status), ['passed', 'failed', 'passed']);
  assert.match(runs[1].error, /assertion failed/);
  assert.equal(runs[2].artifact, 'webkit.png');
});

// #691. An installed browser that fails to start must not be reported as missing.
test('serial browser checks distinguish missing, failed launch and failed teardown', async () => {
  const {runEngines} = await import('../../../tests/browser/engines.mjs');
  const engines = {
    chromium: {launch: async () => { throw new Error('launch'); }},
    firefox: {launch: async () => ({close: async () => { throw new Error('close'); }})},
    webkit: {launch: assert.fail}
  };
  const runs = await runEngines(engines, new Set(['chromium', 'firefox']), async () => ({}), 1);
  assert.deepEqual(runs.map(run => run.status), ['failed', 'failed', 'unavailable']);
  assert.match(runs[0].error, /launch/);
  assert.match(runs[1].error, /close/);
  assert.match(runs[2].reason, /not installed/);
});

// #675, Checks 2742. Force both branches to meet before either can finish, without starting a real build.
test('browser setup and publishing overlap and both results gate the smoke tests', {skip: process.platform !== 'linux'}, t => {
  const {spawnSync} = require('node:child_process');
  const {mkdtempSync, readFileSync, rmSync, writeFileSync} = require('node:fs');
  const {tmpdir} = require('node:os');
  const {join} = require('node:path');
  const workflow = readFileSync('.github/workflows/build.yml', 'utf8');
  const command = workflow.split('id: browser-package')[1].split('run: |')[1].split('- name:')[0];
  const root = mkdtempSync(join(tmpdir(), 'browser-publish-'));
  t.after(() => rmSync(root, {recursive: true, force: true}));
  const mocks = `
    meet() {
      touch "$SYNC/$1"
      until test -f "$SYNC/$2"; do sleep 0.01; done
      test "$FAIL" != "$1"
    }
    dotnet() {
      if test "$1" = publish; then meet publish install; else test "$FAIL" != msbuild; fi
    }
    npm() { meet install publish; }
    timeout() { test "$1 $2 $3" = "240s docker pull" && test "$FAIL" = image; }
    npx() { test "$FAIL" != image && test "$FAIL" != "$4"; }
  `;
  for (const failure of ['', 'image', 'publish', 'msbuild', 'install', 'chromium', 'firefox', 'webkit']) {
    const sync = mkdtempSync(join(root, 'run-'));
    const output = join(sync, 'output'), engines = join(sync, 'engines');
    writeFileSync(output, '');
    writeFileSync(engines, '');
    const result = spawnSync('bash', ['-e', '-c', mocks + command], {timeout: 5000, encoding: 'utf8',
      env: {...process.env, SYNC: sync, FAIL: failure, GITHUB_OUTPUT: output, GITHUB_ENV: engines}});
    assert.ifError(result.error);
    const packaged = !['publish', 'msbuild'].includes(failure);
    const installed = !['install', 'chromium'].includes(failure);
    assert.equal(result.status, packaged && installed ? 0 : 1, failure + result.stderr);
    assert.equal(readFileSync(output, 'utf8').trim(), packaged ? 'packaged=true' : '');
    const list = ['chromium', 'firefox', 'webkit'].filter(engine => engine !== failure);
    // #675. Keep the container in step with the package lock and exercise the host fallback above.
    if (failure === 'image') {
      const version = require('../../../tests/browser/package-lock.json').packages['node_modules/playwright'].version;
      const [image, selected] = readFileSync(engines, 'utf8').trim().split('\n');
      assert.equal(image.split('@')[0], 'BOOKPROOF_PLAYWRIGHT_IMAGE=mcr.microsoft.com/playwright:v' + version + '-noble');
      assert.match(image, /@sha256:[a-f0-9]{64}$/);
      assert.equal(selected, 'BOOKPROOF_BROWSER_ENGINES=chromium firefox webkit');
      continue;
    }
    assert.equal(readFileSync(engines, 'utf8').trim(), installed ? 'BOOKPROOF_BROWSER_ENGINES=' + list.join(' ') : '');
  }
});

// #675. A smoke failure must propagate without retrying on a different set of browsers.
test('browser smoke runs once and preserves failures on the host and in the pinned image', {skip: process.platform !== 'linux'}, t => {
  const {spawnSync} = require('node:child_process');
  const {mkdtempSync, readFileSync, rmSync} = require('node:fs');
  const {tmpdir} = require('node:os');
  const {join} = require('node:path');
  const root = mkdtempSync(join(tmpdir(), 'browser-launch-'));
  t.after(() => rmSync(root, {recursive: true, force: true}));
  const workflow = readFileSync('.github/workflows/build.yml', 'utf8');
  const command = workflow.split('Open, edit, undo and export in the browser')[1].split('run: |')[1].split('- uses:')[0];
  for (const image of ['', 'pinned']) {
    const result = spawnSync('bash', ['-e', '-c', 'node() { echo host "$@"; return 21; }; docker() { echo container "$@"; return 22; };' + command],
      {cwd: root, encoding: 'utf8', env: {...process.env, BOOKPROOF_PLAYWRIGHT_IMAGE: image}});
    assert.equal(result.status, image ? 22 : 21, result.stderr);
    assert.equal(result.stdout.trim().split('\n').length, 1);
    assert.ok(result.stdout.includes((image ? 'pinned node' : 'host') + ' tests/browser/smoke.mjs artifacts/browser/site artifacts/browser-smoke'));
    if (image) assert.match(result.stdout, /--network none .* -e BOOKPROOF_BROWSER_ENGINES /);
  }
});

// #675, WebKit run 2922 showed the edited EPUB while the captured reference never matched.
test('a transient title or a return to the demo cannot become the opened book reference', async () => {
  const {stableBookTitle} = await import('../../../tests/browser/book-title.mjs');
  const ready = stableBookTitle(Buffer.from('demo'));
  for (const frame of ['demo', 'demo', 'transition', 'book', 'demo', 'book']) {
    assert.equal(ready(Buffer.from(frame)), false);
  }
  assert.equal(ready(Buffer.from('book')), true);
});
