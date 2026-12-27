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
