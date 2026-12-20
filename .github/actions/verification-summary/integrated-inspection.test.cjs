'use strict';

const assert = require('node:assert/strict');
const {test} = require('node:test');
const {execFileSync} = require('node:child_process');
const {copyFileSync, mkdirSync, mkdtempSync, readFileSync, rmSync, writeFileSync} = require('node:fs');
const {tmpdir} = require('node:os');
const {join, posix} = require('node:path');
const {downstream, fixtures, inputs} = require('../../../scripts/scoped-quality.cjs');
const {scope, settingsFile} = require('../../../scripts/integrated-inspection.cjs');

// #670, runs 2372 and 2376 (the first integrated analyzers after the module split of #649 and #677): 88 findings of
// InspectCode and the same 88 of Qodana were usage rules in shared fixture projects whose consumers are module tests
// outside the integrated solution. No application, tool, module or integration test directory is such a producer.
test('only the shared fixtures that module tests consume are producers without consumers in integration', () => {
  const data = inputs('.');
  const shared = fixtures(data);
  const owned = data.modules.flatMap(item => [item, ...item.tests]).map(item => posix.dirname(item.project));
  assert.ok(shared.includes('tests/BookProof.TestFixtures'));
  for (const path of shared) {
    assert.match(path, /^tests\/[^/]+TestFixtures$/);
    assert.ok(!owned.includes(path));
    assert.ok(data.paths.includes(path + '/' + posix.basename(path) + '.csproj'));
    assert.ok(data.modules.some(item => item.inputs.some(input => input === path || input.startsWith(path + '/'))));
    assert.ok(!data.paths.includes(settingsFile(path)), 'A committed settings file would also hide the rules from the whole-solution review');
  }
});

// #665, #670. The settings writer serves the integrated inspection only; changing it must not invalidate the verified
// module packages. The producer list itself belongs to the scoped analysis policy, which is such an input.
test('the integrated settings writer is not an input of module verification', () => {
  assert.ok(readFileSync('scripts/module-plan.cjs', 'utf8').includes("'scripts/scoped-quality.cjs'"));
  assert.ok(!readFileSync('scripts/module-plan.cjs', 'utf8').includes('integrated-inspection'));
});

// #670, run 2372. InspectCode has no path-scoped exclusion, so the integrated inspection takes exactly the usage rules
// of scripts/scoped-quality.cjs out of these producers through project settings written for that run. An existing
// settings file is never replaced.
test('the integrated inspection scopes the usage rules through generated project settings', t => {
  const root = mkdtempSync(join(tmpdir(), 'producers-'));
  t.after(() => rmSync(root, {recursive: true, force: true}));
  mkdirSync(join(root, 'build'));
  execFileSync('git', ['init', '-q'], {cwd: root});
  for (const file of ['qodana.yaml', 'build/modules.json']) copyFileSync(file, join(root, file));
  const shared = fixtures(inputs('.'));
  for (const path of shared) {
    mkdirSync(join(root, path), {recursive: true});
    writeFileSync(join(root, path, posix.basename(path) + '.csproj'), '<Project />');
  }
  execFileSync('git', ['add', '.'], {cwd: root});
  assert.deepEqual(scope(root), shared);
  for (const path of shared) {
    const settings = readFileSync(join(root, settingsFile(path)), 'utf8');
    assert.equal(settings.match(/InspectionSeverities/g).length, downstream.length);
    for (const rule of downstream) {
      const key = '/Default/CodeInspection/Highlighting/InspectionSeverities/=' + rule.replace('.', '_002E') + '/@EntryIndexedValue';
      assert.ok(settings.includes('x:Key="' + key + '">DO_NOT_SHOW<'), rule);
    }
  }
  const untracked = execFileSync('git', ['ls-files', '--others', '--exclude-standard'], {cwd: root, encoding: 'utf8'});
  assert.deepEqual(untracked.trim().split('\n').sort(), shared.map(settingsFile));
  assert.throws(() => scope(root), /EEXIST/);
});
