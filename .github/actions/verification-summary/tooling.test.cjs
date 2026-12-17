'use strict';

const {test} = require('node:test');
const assert = require('node:assert/strict');
const {existsSync, readFileSync} = require('node:fs');
const {join} = require('node:path');

const root = join(__dirname, '../../..');

// #667. A fresh workspace must find both the tool probes and the native capture command.
test('workspace instructions require preflight and a GUI review loop', () => {
  const instructions = readFileSync(join(root, 'AGENTS.md'), 'utf8');
  assert.ok(instructions.includes('node scripts/preflight.cjs'));
  assert.ok(instructions.includes('USER ACTION REQUIRED'));
  assert.ok(instructions.includes('dotnet run --project tests/BookProof.App.Tests -c Release -- --capture-gui'));
  assert.ok(existsSync(join(root, '.agents/skills/bookproof-gui-workflow/SKILL.md')));
  assert.ok(existsSync(join(root, 'docs/downloads/coding-skills/bookproof-gui-workflow.zip')));
});

const {copyFileSync, mkdirSync, mkdtempSync, rmSync, writeFileSync} = require('node:fs');
const {tmpdir} = require('node:os');
const {spawnSync} = require('node:child_process');
const {probes, scopes} = require('../../../scripts/preflight.cjs');
const {capabilities} = require('../../../.agents/capabilities.json');
const {sdk} = require('../../../global.json');

// #582. Exercise the real CLI with a private PATH and no access to the host's SDK or Git.
function workspace(t, {installed = true, version = sdk.version, runtime = '11.0.0'} = {}) {
  const folder = mkdtempSync(join(tmpdir(), 'bookproof-probe-'));
  t.after(() => rmSync(folder, {recursive: true, force: true}));
  for (const dir of ['scripts', '.agents', 'bin']) mkdirSync(join(folder, dir));
  for (const file of ['scripts/preflight.cjs', '.agents/capabilities.json', 'global.json', '.mcp.json']) {
    copyFileSync(join(root, file), join(folder, file));
  }
  function tool(name, script) {
    writeFileSync(join(folder, 'bin', name), '#!/bin/sh\n' + script + '\n', {mode: 0o755});
  }
  if (installed) {
    tool('git', '[ "$1" = --version ] || echo "$@" >> git-calls\necho git version 2.43.0');
    tool('dotnet', `case "$1" in
--list-sdks) echo "${version} [/opt/dotnet/sdk]";;
--list-runtimes) echo "Microsoft.NETCore.App ${runtime} [/opt/dotnet/shared]";;
build) echo "$2" >> builds;;
run) for last do :; done; echo "fixture" > "$last/surface.png";;
*) exit 1;;
esac`);
  }
  function run(task = 'baseline', ...flags) {
    const result = spawnSync(process.execPath, ['scripts/preflight.cjs', '--offline', '--report', 'report.json', '--task', task, ...flags], {
      cwd: folder, encoding: 'utf8', env: {PATH: join(folder, 'bin'), HOME: folder}, timeout: 15000
    });
    assert.ifError(result.error);
    assert.ok(existsSync(join(folder, 'report.json')), result.stderr);
    assert.ok([0, 1].includes(result.status), result.stderr);
    const report = JSON.parse(readFileSync(join(folder, 'report.json'), 'utf8'));
    assert.equal(result.status, Number(report.userActions.length > 0), result.stderr);
    return {output: result.stdout, actions: report.userActions, items: Object.fromEntries(report.capabilities.map(item => [item.id, item]))};
  }
  return {run, folder};
}

test('fresh GUI workspace requests each blocking capability', t => {
  const {output, actions} = workspace(t, {installed: false}).run('gui');
  assert.match(output, /USER ACTION REQUIRED/);
  assert.deepEqual(actions, ['git', 'dotnet-sdk', 'dotnet-runtime', 'build', 'headless-rendering']);
  for (const item of capabilities.filter(item => actions.includes(item.id))) assert.ok(output.includes('Request: ' + item.request));
});

test('only deep mode builds both hosts and verifies a real output file', t => {
  const {run, folder} = workspace(t);
  const {actions, items, output} = run('gui');
  assert.deepEqual(actions, []);
  assert.doesNotMatch(output, /USER ACTION REQUIRED/);
  assert.match(output, /Optional capabilities that are missing/);
  assert.equal(items['avalonia-devtools-mcp'].status, 'unavailable');
  assert.equal(items['dotnet-sdk'].status, 'working');
  assert.equal(items['dotnet-runtime'].status, 'working');
  assert.equal(items.build.status, 'unverified');
  assert.equal(items['headless-rendering'].status, 'unverified');
  assert.ok(!existsSync(join(folder, 'builds')));
  const deep = run('gui', '--deep');
  assert.equal(deep.items['headless-rendering'].status, 'working');
  assert.equal(readFileSync(join(folder, 'builds'), 'utf8'), 'BookProof.slnx\ntests/BookProof.SingleView.Tests\n');
});

test('an incompatible toolchain is distinct from missing commands', t => {
  const {items, output} = workspace(t, {version: '9.0.100', runtime: '9.0.0'}).run();
  assert.equal(items['dotnet-sdk'].status, 'misconfigured');
  assert.equal(items['dotnet-runtime'].status, 'misconfigured');
  assert.ok(output.includes(sdk.version));
});

test('optional and unrelated platform dependencies stay outside the requested scope', t => {
  const {run} = workspace(t);
  const baseline = run();
  assert.deepEqual(baseline.actions, []);
  assert.ok(Object.values(baseline.items).every(item => item.scope === 'baseline'));
  const android = run('android');
  assert.deepEqual(android.actions, ['android-workload', 'android-sdk']);
  assert.ok(!android.items['ios-toolchain']);
});

for (const state of ['absent', 'empty', 'initialized']) {
  test('submodule probe never fetches sources when ' + state, t => {
    const {folder, run} = workspace(t);
    const path = join(folder, 'external/Library');
    writeFileSync(join(folder, '.gitmodules'), '[submodule "library"]\n path = external/Library\n');
    if (state !== 'absent') mkdirSync(path, {recursive: true});
    if (state === 'initialized') writeFileSync(join(path, 'source'), 'content');
    const {actions, items, output} = run();
    assert.ok(!existsSync(join(folder, 'git-calls')));
    if (state === 'initialized') {
      assert.deepEqual(actions, []);
      assert.equal(items.submodules.status, 'working');
      assert.equal(items.build.status, 'unverified');
    } else {
      assert.deepEqual(actions, ['submodules', 'build']);
      assert.equal(items.submodules.status, 'misconfigured');
      assert.equal(items.build.status, 'unavailable');
      assert.ok(items.build.detail.includes('external/Library'));
      assert.ok(items.submodules.detail.includes('git submodule update --init --recursive'));
      assert.ok(output.includes('Request: Run `git submodule update --init --recursive`'));
    }
  });
}

test('the manifest documents known capabilities and keeps paid tools opt-in', () => {
  const {checks} = probes({offline: true});
  assert.equal(new Set(capabilities.map(item => item.id)).size, capabilities.length);
  for (const item of capabilities) {
    assert.ok(scopes.includes(item.scope));
    assert.equal(typeof item.required, 'boolean');
    assert.ok(item.purpose.trim() && item.request.trim());
    assert.ok(Object.hasOwn(checks, item.probe.split(':')[0]));
  }
  const devtools = capabilities.find(item => item.id === 'avalonia-devtools-mcp');
  assert.equal(devtools.required, false);
  assert.match(devtools.cost, /Paid/);
  assert.match(devtools.request, /approval/);
  const {mcpServers} = require('../../../.mcp.json');
  assert.deepEqual(Object.keys(mcpServers), ['avalonia-docs']);
  assert.ok(!('env' in mcpServers['avalonia-docs']));
  assert.equal(mcpServers['avalonia-docs'].url, 'https://docs-mcp.avaloniaui.net/mcp');
});
