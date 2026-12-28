const {test} = require('node:test');
const assert = require('node:assert/strict');
const report = require('./modules.cjs');

// #666, #670. A skipped matrix produces no named package jobs (run 1848).
const job = (id, conclusion, verification) => ({
  id: 17, name: id + ' / Cleanup, quality, tests and package', conclusion,
  steps: [{name: 'Clean, inspect, build and test the module', conclusion: verification},
    {name: 'Verify cached package and its tested dependencies', conclusion: 'success'},
    {name: 'Publish verified package for dependent modules', conclusion: 'success'}]
});

async function summary(jobs, results, schedule) {
  const record = {};
  const core = {
    setFailed: message => { record.failure = message; },
    summary: {
      addHeading() { return this; },
      addRaw(text) { record.text = (record.text ?? '') + text; return this; },
      addTable(rows) { record.rows = rows.slice(1); (record.tables ??= []).push(record.rows); return this; },
      write() {}
    }
  };
  const github = {rest: {actions: {}}, paginate: async () => jobs};
  const context = {repo: {owner: 'owner', repo: 'repo'}, runId: 1848, serverUrl: 'https://github.com'};
  record.evidence = await report({github, core, context}, ['A', 'B'], results, undefined, schedule);
  return record;
}

test('Fresh verification and a verified cache hit are distinct', async () => {
  const data = await summary([job('A', 'success', 'success'), job('B', 'success', 'skipped')], ['success', 'success']);
  assert.deepEqual(data.rows.map(row => row[1]), ['Passed', 'Verified cache']);
  assert.match(data.rows[0][0], /actions\/runs\/1848\/job\/17/);
  assert.equal(data.failure, undefined);
});

test('Failed dependencies block promotion and missing modules get no credit', async () => {
  const data = await summary([job('A', 'failure', 'failure')], ['success', 'failure', 'skipped']);
  assert.deepEqual(data.rows.map(row => row[1]), ['failure', 'Not scheduled']);
  assert.ok(data.failure);
});

test('Missing, cancelled and skipped dependency results fail closed', async () => {
  for (const results of [[], ['success'], ['success', 'cancelled'], ['success', 'skipped']]) {
    assert.ok((await summary([], results)).failure);
  }
});

// #670. Two overlapping jobs use five runner-minutes in a four-minute window.
test('the longest jobs come first and overlap only counts towards runner time', async () => {
  const data = await summary([
    {...job('A', 'success', 'success'), started_at: '2026-12-17T05:00:00Z', completed_at: '2026-12-17T05:02:00Z'},
    {...job('B', 'failure', 'failure'), started_at: '2026-12-17T05:01:00Z', completed_at: '2026-12-17T05:04:00Z'}
  ], ['success', 'failure']);
  assert.ok(data.failure);
  assert.match(data.text, /Measured 2\/2 module jobs · Window 4m 0s · 5.0 runner-minutes · Longest job B \(3m 0s\)/);
  assert.deepEqual(data.rows.map(row => row[2]), ['3m 0s', '2m 0s']);
});

// #666. Unscheduled owners and malformed timestamps cannot produce invented durations.
test('incomplete job timings report only the measured subset', async () => {
  const invalid = {...job('A', 'success', 'skipped'), started_at: '2026-12-17T05:01:00Z', completed_at: '2026-12-17T05:00:00Z'};
  const missing = await summary([invalid], ['success', 'failure']);
  assert.doesNotMatch(missing.text, /runner-minutes/);
  const partial = await summary([invalid, {...job('B', 'success', 'skipped'),
    started_at: '2026-12-17T05:00:00Z', completed_at: '2026-12-17T05:00:06Z'}], ['success', 'success']);
  assert.match(partial.text, /Measured 1\/2 module jobs · Window 0m 6s · 0.1 runner-minutes/);
  assert.deepEqual(partial.rows.map(row => row[2]), ['0m 6s', '—']);
});

// #670. A skipped empty wave is harmless. A skipped scheduled wave blocks composition.
test('only planned waves can satisfy the composition gate', async () => {
  const schedule = {cached: ['B'], count: 1};
  const jobs = [job('A', 'success', 'success')];
  const ok = await summary(jobs, ['success', 'success', 'skipped'], schedule);
  assert.equal(ok.failure, undefined);
  assert.deepEqual(ok.rows.map(row => row[1]), ['Passed', 'Verified in preparation']);
  assert.ok((await summary([], ['success', 'skipped', 'skipped'], schedule)).failure);
  assert.ok((await summary([], ['success', 'failure', 'skipped'], schedule)).failure);
  const cached = await summary([], ['success', 'skipped', 'skipped'], {cached: ['A', 'B'], count: 0});
  assert.equal(cached.failure, undefined);
});

// #675. Keep partial evidence for post-mortems without including unrelated jobs.
test('the archived summary includes only the preparation job and the package checks', async () => {
  const prepare = {name: 'prepare', conclusion: 'success'};
  const failed = job('A', 'failure', 'failure');
  const record = await summary([prepare, failed, {name: 'unrelated'}], ['success', 'failure'], {cached: ['B'], count: 1});
  assert.ok(record.failure);
  assert.deepEqual(record.evidence, {jobs: [prepare, failed], total_count: 2, prepared: ['B']});
});

// #703. Cache time must remain visible when no worker starts. Missing step data cannot prove zero cost.
test('a fully reused batch reports skipped workers and preparation cache time', async () => {
  const prepare = {name: 'prepare', steps: [
    {name: 'Restore previously inspected archives', conclusion: 'success',
      started_at: '2026-12-24T07:30:00Z', completed_at: '2026-12-24T07:30:08Z'}
  ]};
  const data = await summary([prepare], ['success', 'skipped'], {cached: ['A', 'B'], count: 0});
  assert.match(data.text, /Avoided module jobs 2\/2/);
  assert.match(data.text, /Cache restore 8s .* save —/);
  assert.doesNotMatch(data.text, /Longest job/);
});

// #703. Parallel transfers consume runner time independently. Count failed attempts but never skipped ones.
test('cache costs exclude unrelated steps and flag incomplete timing data', async () => {
  const step = {name: 'Restore scoped inspection and symbol index', conclusion: 'success',
    started_at: '2026-12-24T07:30:00Z', completed_at: '2026-12-24T07:30:05Z'};
  const first = job('A', 'success', 'success');
  first.steps.push(step, {...step, name: 'Cache verified scoped analysis', conclusion: 'skipped'});
  const second = job('B', 'failure', 'failure');
  second.steps.push({...step, conclusion: 'failure'}, {...step, name: 'Cache the tested package for later runs'},
    {...step, name: 'Cache verified scoped analysis', completed_at: null});
  const data = await summary([first, second, {name: 'unrelated', steps: [step]}], ['success', 'failure']);
  assert.match(data.text, /Cache restore 10s .* save 5s .*1 untimed/);
  assert.ok(data.failure);
});

// #703. Waiting for a runner is not execution. A failed worker can still set the end of a wave.
test('wave timings distinguish a late finisher from the longest job and preserve the gate', async () => {
  const first = {...job('A', 'success', 'success'), started_at: '2026-12-28T08:00:00Z', completed_at: '2026-12-28T08:05:00Z'};
  const last = {...job('B', 'failure', 'failure'), started_at: '2026-12-28T08:06:00Z', completed_at: '2026-12-28T08:07:00Z'};
  const schedule = {count: 1, waves: [[{module: 'A'}, {module: 'B'}]]};
  const measure = async jobs => summary(jobs, ['success', 'failure'], schedule);
  const data = await measure([first, last]);
  assert.ok(data.failure);
  assert.match(data.text, /Longest job A/);
  const [wave] = data.tables[0];
  assert.deepEqual(wave, ['1', '2/2', '7m 0s', data.rows[1][0], '1m 0s']);
  const overlap = await measure([first, {...last, started_at: '2026-12-28T08:03:00Z'}]);
  assert.equal(overlap.tables[0][0][4], '2m 0s');
  const tie = await measure([first, {...last, started_at: first.started_at, completed_at: first.completed_at}]);
  assert.equal(tie.tables[0][0][3], tie.rows.map(row => row[0]).join(', '));
  assert.equal(tie.tables[0][0][4], '0m 0s');
  const partial = await measure([first]);
  assert.deepEqual(partial.tables[0][0], ['1', '1/2', '—', '—', '—']);
  const single = await summary([first], ['success', 'success'], {count: 1, cached: ['B'], waves: [[{module: 'A'}]]});
  assert.deepEqual(single.tables[0][0], ['1', '1/1', '5m 0s', single.rows[0][0], '5m 0s']);
});

// #703. The terminal lane can finish late or fail without blocking other work. It must still block promotion.
test('the final gate requires each planned terminal matrix', async () => {
  const plan = {count: 2, lanes: [{workers: [{module: 'A'}], leaves: [{module: 'Print'}]}, {workers: [{module: 'B'}], leaves: []}]};
  const passed = ['success', 'success', 'success'];
  assert.ok((await summary([], [...passed, 'skipped'], plan)).failure);
  assert.ok((await summary([], [...passed, 'failure'], plan)).failure);
  assert.ok(!(await summary([], [...passed, 'success'], plan)).failure);
});
