'use strict';

const assert = require('node:assert/strict');
const {test} = require('node:test');
const {execFileSync} = require('node:child_process');
const {copyFileSync, mkdirSync, mkdtempSync, readFileSync, rmSync, writeFileSync} = require('node:fs');
const {tmpdir} = require('node:os');
const {join, posix} = require('node:path');
const {analyze, config, downstream, fixtures, inputs} = require('../../../scripts/scoped-quality.cjs');
const {read} = require('./sarif.cjs');

const source = {owner: 'BookProof.Module.Core', solution: '.bookproof/modules/Inspect.source.slnx', part: 'source'};
const tests = {...source, solution: '.bookproof/modules/Inspect.tests.slnx', part: 'tests'};
const integrated = {owner: 'integration', part: 'all', solution: '.bookproof/modules/BookProof.Integrated.slnx'};

// #667, #670. Usage rules need downstream callers, but only isolated producer scans lack them.
test('each package and its tests have disjoint Qodana scopes, distinct from integration', () => {
  const data = inputs('.');
  const host = config(data, integrated);
  assert.match(host, /BookProof\.Integrated\.slnx/);
  assert.ok(!host.includes('"src/BookProof.App"'));
  for (const entry of data.modules) {
    const code = config(data, {...source, owner: entry.id});
    const checks = config(data, {...tests, owner: entry.id});
    const directory = JSON.stringify(posix.dirname(entry.project));
    assert.ok(host.includes(directory));
    assert.ok(checks.includes(directory));
    assert.ok(!code.split('  - name: All\n').at(-1).includes(directory));
    assert.ok(!code.includes('BookProofModulePackageTest=true'));
    assert.ok(checks.includes('BookProofModulePackageTest=true'));
    for (const item of entry.tests) {
      const root = JSON.stringify(posix.dirname(item.project));
      assert.ok(host.includes(root));
      assert.ok(code.includes(root), root);
      assert.ok(!checks.includes(root));
    }
    for (const rule of downstream) {
      const exclusion = '  - name: ' + rule;
      assert.ok(code.includes(exclusion + '\n    paths:\n      - ' + directory));
      for (const other of [checks, data.policy]) assert.ok(!other.includes(exclusion));
      // Runs 2372 and 2376: integration scopes these rules for its shared fixtures only (the test below).
      assert.ok(!host.includes(exclusion + '\n    paths:\n      - "src/'));
    }
    assert.ok(!code.includes('  - name: LocalizableElement'));
  }
});

// #643, #670. Run 2220 could not see the setters used by DocumentSurfaces in an isolated WorkspaceModel scan.
test('init-only suggestions require consumers and remain enabled in whole-solution Qodana', () => {
  const data = inputs('.');
  const owner = 'BookProof.Module.WorkspaceModel';
  const rule = '  - name: PropertyCanBeMadeInitOnly.Global';
  assert.ok(config(data, {...source, owner}).includes(rule + '\n    paths:\n      - "src/BookProof.WorkspaceModel"'));
  assert.ok(!config(data, {...tests, owner}).includes(rule));
  assert.ok(!config(data, integrated).includes(rule + '\n    paths:\n      - "src/'));
  assert.ok(!data.policy.includes(rule));
});

// #670, runs 2372 and 2376 (the first integrated analyzers after the module split of #649 and #677). The rule above,
// that usage rules need downstream callers, also covers the shared fixture projects: module tests consume them and the
// integrated solution holds only the fixtures, so integrated Qodana reported 88 of their members as unused or
// over-visible. The exclusion lists exactly those producers: the application, its tests and the tools keep the rules.
test('integration drops usage rules only for the shared fixtures that module tests consume', () => {
  const data = inputs('.');
  const shared = fixtures(data);
  assert.ok(shared.length > 0);
  const host = config(data, integrated);
  const paths = shared.map(path => '      - ' + JSON.stringify(path) + '\n').join('');
  for (const rule of downstream) assert.ok(host.includes('\n  - name: ' + rule + '\n    paths:\n' + paths + '\n  - name: '), rule);
});

function fixture(t) {
  const root = mkdtempSync(join(tmpdir(), 'analysis-'));
  t.after(() => rmSync(root, {recursive: true, force: true}));
  mkdirSync(join(root, 'build'));
  execFileSync('git', ['init', '-q'], {cwd: root});
  for (const file of ['qodana.yaml', 'build/modules.json']) copyFileSync(file, join(root, file));
  const env = {GITHUB_ACTIONS: 'true', MODULE_ID: tests.owner, GITHUB_STEP_SUMMARY: join(root, 'summary')};
  const scope = {...tests, output: 'reports', codeql: 'codeql'};
  const calls = [];
  const run = (status, findings = []) => analyze(root, scope, (...args) => {
    calls.push(args);
    if (calls.length === 1 && status) throw Object.assign(new Error('scan failed'), {status});
    const report = results => JSON.stringify({version: '2.1.0', runs: [{tool: {driver: {name: 'scanner'}}, results}]});
    if (args[1] === 'run') writeFileSync(join(root, 'reports/qodana.sarif.json'), report([]));
    if (args[2] === 'analyze') writeFileSync(join(root, 'reports/codeql.sarif'), report(findings));
  }, env);
  return {root, calls, run, summary: () => readFileSync(env.GITHUB_STEP_SUMMARY, 'utf8')};
}

// #666, run 1781. Retry only a Docker startup failure. Keep a fresh, empty baseline and the same scan.
test('Docker startup can retry once without replacing required analysis', t => {
  const {root, calls, run} = fixture(t);
  run(125);
  const [scan, pull, retry, cleanup, build, analysis] = calls;
  assert.deepEqual(scan, retry);
  assert.equal(pull[1], '--config');
  assert.deepEqual(pull.slice(3), ['pull', 'jetbrains/qodana-dotnet:2026.3']);
  assert.ok(scan.includes(pull.at(-1)));
  const baseline = scan[scan.indexOf('--baseline') + 1];
  assert.ok(baseline.startsWith('/data/project/'));
  assert.deepEqual(read(join(root, baseline.slice('/data/project/'.length))).results, []);
  assert.deepEqual(cleanup.slice(0, 2), ['sudo', 'chown']);
  assert.ok(build.includes('--command=dotnet build ' + tests.solution + ' -c Release -m:1 -t:Rebuild'));
  assert.ok(analysis.includes('codeql/csharp-queries'));
});

test('scanner failure blocks publication without a retry', t => {
  const {calls, run, summary} = fixture(t);
  assert.throws(() => run(1), /scan failed/);
  assert.deepEqual(calls.map(call => call[0]), ['docker', 'sudo']);
  assert.match(summary(), /Qodana .*failed/);
});

// #670. The traced compilation succeeded even if the subsequent analysis failed the zero-findings gate.
test('CodeQL reports compilation and analysis outcomes separately', t => {
  const {run, summary} = fixture(t);
  assert.throws(() => run(0, [{ruleId: 'fixture'}]), /Findings/);
  const rows = summary().trim().split('\n').map(row => row.split(' | '));
  assert.deepEqual(rows.map(row => row[1]), ['Qodana', 'CodeQL traced build', 'CodeQL analysis']);
  assert.deepEqual(rows.map(row => row.at(-1)), ['finished |', 'finished |', 'failed |']);
  assert.ok(rows.every(row => row[0] === '| tests'));
});
