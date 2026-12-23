// #543 (zero reached 2026-12-07), #666 and #670. Preserve enforcement and job evidence.
const test = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const os = require('node:os');
const path = require('node:path');
const {spawnSync} = require('node:child_process');
const {analyze, publish} = require('./sarif.cjs');

const run = results => ({tool: {driver: {name: 'Analyzer'}}, results});
const report = (...runs) => ({version: '2.1.0', runs});

function actions() {
  return {
    errors: [], failed: false,
    setFailed() { this.failed = true; },
    error(...args) { this.errors.push(args); },
    summary: {
      addHeading() { return this; },
      addTable(rows) { this.rows = rows.slice(1); return this; },
      async write() {}
    }
  };
}

function directory(t) {
  const dir = fs.mkdtempSync(path.join(os.tmpdir(), 'analysis-'));
  t.after(() => fs.rmSync(dir, {recursive: true, force: true}));
  return dir;
}

test('empty results are clean only after a valid analysis', () => {
  assert.equal(analyze(report(run([]))).results.length, 0);
  for (const invalid of [{}, report(), report({}), report(run(undefined)), report(run([null])),
    report(run([]), {...run([]), invocations: [{executionSuccessful: false}]})])
    assert.throws(() => analyze(invalid));
});

test('the package gate rejects even a single hint, unknown severity or missing evidence', t => {
  const file = path.join(directory(t), 'analysis.sarif');
  const check = () => spawnSync(process.execPath, [require.resolve('./sarif.cjs'), file]).status;
  assert.equal(check(), 1);
  for (const level of ['note', 'warning', 'error', undefined]) {
    fs.writeFileSync(file, JSON.stringify(report(run([{level}]))));
    assert.equal(check(), 1);
  }
  fs.writeFileSync(file, '\uFEFF' + JSON.stringify(report(run([]))));
  assert.equal(check(), 0);
});

test('all runs count while annotations retain rule, repository path and source line', async t => {
  const dir = directory(t);
  const core = actions();
  const result = {ruleId: 'UnusedMember.Local', level: 'warning', message: {text: 'Unused\n  method'},
    locations: [{physicalLocation: {artifactLocation: {uri: '../../src/A.cs'}, region: {startLine: 4}}}]};
  fs.writeFileSync(path.join(dir, 'a.sarif'), JSON.stringify(report(run([result, {level: 'error'}]), run(Array(201).fill({})))));
  fs.writeFileSync(path.join(dir, 'b.sarif'), JSON.stringify(report(run([]))));
  await publish(core, {REPORT: path.join(dir, '*.sarif'), ANALYZER: 'CodeQL'});
  assert.equal(core.failed, true);
  assert.equal(core.errors.length, 200);
  assert.deepEqual(core.errors[0], ['UnusedMember.Local: Unused method', {file: 'src/A.cs', startLine: 4}]);
  assert.deepEqual(core.summary.rows.find(row => row.at(-1) === 'Failed').slice(2), ['1', '1', '201', '203', 'Failed']);
  assert.equal(core.summary.rows.length, 2);
});

test('a missing glob, corrupt JSON and absent module phases cannot pass', async t => {
  const file = path.join(directory(t), 'invalid.sarif');
  fs.writeFileSync(file, '{');
  for (const inputs of [{REPORT: file}, {REPORT: file + '*missing'}, {PACKAGE_ID: 'missing'}]) {
    const core = actions();
    await publish(core, inputs);
    assert.equal(core.failed, true);
    assert.equal(core.summary.rows.length, inputs.PACKAGE_ID ? 6 : 1);
    assert.equal(core.summary.rows[0].at(-1), inputs.REPORT === file ? 'Invalid' : 'No report');
  }
});

// #543. Full-source Qodana must fall by 100 until at most ten findings remain.
const qodana = require('./qodana.cjs');
test('a writer records only an initial count or a sufficient reduction', () => {
  for (const [baseline, count, passed, record] of [
    ['', 33503, true, '33503'], ['1000', 900, true, '900'], ['1000', 901, false, ''],
    ['1000', 1000, false, ''], ['1000', 1200, false, ''], ['1000', 800, true, '800'],
    ['800', 750, false, ''], ['800', 700, true, '700'], ['60', 11, false, ''],
    ['60', 10, true, '10'], ['60', 0, true, '0'], ['0', 0, true, '0'],
    ['0', 11, false, ''], ['2', 4, true, '']
  ]) {
    const result = qodana.policy(count, baseline, true);
    assert.deepEqual([result.passed, result.record], [passed, record]);
  }
  for (const invalid of ['-5', 'many', '9.5']) assert.throws(() => qodana.policy(1, invalid, true));
  assert.equal(qodana.policy(10, ' 120\n', true).limit, 20);
});

test('pull requests and periodic checks only observe the baseline', () => {
  for (const [baseline, count, passed] of [['1000', 1000, true], ['1000', 400, true],
    ['1000', 1001, false], ['3', 11, false], ['3', 10, true], [null, 5, true]]) {
    const result = qodana.policy(count, baseline, false);
    assert.deepEqual([result.passed, result.record], [passed, '']);
  }
});

test('full-source job outputs, warnings and failures reflect the measured count', async t => {
  const file = path.join(directory(t), 'qodana.sarif.json');
  for (const count of [0, 4, 11]) {
    const core = actions();
    const outputs = {};
    const warnings = [];
    core.warning = message => warnings.push(message);
    core.setOutput = (key, value) => { outputs[key] = value; };
    fs.writeFileSync(file, JSON.stringify(report(run(Array(count).fill({})))));
    await qodana.publish(core, {REPORT: file, BASELINE: '2', WRITER: 'true'});
    assert.equal(core.failed, count === 11);
    assert.deepEqual(outputs, {count, record: count === 0 ? '0' : ''});
    assert.equal(warnings.some(message => message.includes('must still be fixed')), count === 4);
  }
});

test('only the serialized main writer can update the repository variable', () => {
  const workflow = fs.readFileSync(path.resolve(__dirname, '../../workflows/qodana.yml'), 'utf8');
  for (const required of ['cancel-in-progress: false', 'vars.QODANA_BASELINE', 'gh variable set QODANA_BASELINE',
    "github.ref == 'refs/heads/main'", "!inputs.periodic", "github.event_name != 'pull_request'", "steps.current.outcome == 'success'"])
    assert.ok(workflow.includes(required));
});

// #670. Reused source evidence never substitutes for a missing test analysis.
test('retested packages distinguish prior source verification from missing reports', async () => {
  const core = actions();
  await publish(core, {PACKAGE_ID: 'Missing', RETESTED_SOURCE: 'b'.repeat(40)});
  assert.equal(core.failed, true);
  assert.deepEqual(core.summary.rows.map(row => row.at(-1)), [
    ...Array(3).fill('Reused bbbbbbbbbbbb'), ...Array(3).fill('No report')
  ]);
});
