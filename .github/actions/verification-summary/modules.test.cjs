const {test} = require('node:test');
const assert = require('node:assert/strict');
const report = require('./modules.cjs');

// #666, #670. A skipped matrix produces no named package jobs (run 1848).
const job = (id, conclusion, verification) => ({
  id: 17, name: id + ' / Cleanup, quality, tests and package', conclusion,
  steps: [{name: 'Clean, inspect, build and test the module', conclusion: verification},
    {name: 'Verify cached package and its tested dependencies', conclusion: 'success'}]
});

async function summary(jobs, results) {
  const record = {};
  const core = {
    setFailed: message => { record.failure = message; },
    summary: {
      addHeading() { return this; },
      addRaw() { return this; },
      addTable(rows) { record.rows = rows.slice(1); return this; },
      write() {}
    }
  };
  const github = {rest: {actions: {}}, paginate: async () => jobs};
  const context = {repo: {owner: 'owner', repo: 'repo'}, runId: 1848, serverUrl: 'https://github.com'};
  await report({github, core, context}, ['A', 'B'], results);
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
