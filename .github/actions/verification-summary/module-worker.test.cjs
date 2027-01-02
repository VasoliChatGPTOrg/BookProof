'use strict';

const {test} = require('node:test');
const assert = require('node:assert/strict');
const {execFileSync} = require('node:child_process');
const {mkdirSync, mkdtempSync, writeFileSync, readFileSync, rmSync, copyFileSync} = require('node:fs');
const {join} = require('node:path');
const {tmpdir} = require('node:os');
const {worker} = require('../../../scripts/module-worker.cjs');
const {stage} = require('../../../scripts/scoped-quality.cjs');
const {plan} = require('../../../scripts/module-plan.cjs');

// #666. Only a change to the verification policy invalidates every package.
test('post-build changes preserve module evidence', () => {
  const entry = {id: 'BookProof.Module.A', version: '1.0.0', project: 'src/A/A.csproj',
    tests: [{kind: 'test', project: 'tests/A/T.csproj'}]};
  const version = extra => plan({schema: 1, modules: [entry]}, {
    [entry.project]: ['100644', 'a'], [entry.tests[0].project]: ['100644', 'b'], ...extra
  }).modules[0].version;
  assert.equal(version({}), version({'.github/workflows/build.yml': ['100644', 'post-build']}));
  assert.notEqual(version({}), version({'.github/workflows/module.yml': ['100644', 'policy']}));
});

function fixture(t, defect, docker) {
  const root = mkdtempSync(join(tmpdir(), 'worker-'));
  t.after(() => rmSync(root, {recursive: true, force: true}));
  const owner = 'BookProof.Module.Core';
  const env = {MODULE_ID: owner, RUNNER_TEMP: root, GITHUB_SHA: 'a'.repeat(40),
    CODEQL: 'test-codeql', GITHUB_STEP_SUMMARY: join(root, 'summary')};
  const entry = {id: owner, project: 'src/A/A.csproj', submodules: ['external/Engine'],
    tests: [{project: 'tests/A/T.csproj'}, {project: 'tests/B/T.csproj'}]};
  mkdirSync(join(root, 'build'));
  execFileSync('git', ['init', '-q'], {cwd: root});
  for (const file of ['qodana.yaml', 'build/modules.json']) copyFileSync(file, join(root, file));
  const calls = [];
  function execute(file, args, options) {
    calls.push([file, ...args]);
    if (file === 'git') return env.GITHUB_SHA;
    if (args[0].endsWith('.dll')) {
      if (args[1] === 'retest') return defect === 'retest' ? 'b'.repeat(40) : '';
      if (args[1] === 'status') return String(defect === 'hit');
      return defect === 'semantic' ? 'c'.repeat(64) : 'candidate-hash';
    }
    if (args[0] === 'scripts/cleanup.cjs') {
      assert.equal(options.env.BookProofBuildingModule, owner);
      writeFileSync(args[args.indexOf('--patch') + 1], defect === 'patch' ? 'changes' : '');
    }
    const report = results => JSON.stringify({version: '2.1.0', runs: [{tool: {driver: {name: 'fixture'}}, results}]});
    if (args[0] === 'inspectcode' || args[1] === 'analyze') {
      const output = args.find(arg => arg.startsWith('--output=')).slice(9);
      writeFileSync(output, report(defect === 'hint' ? [{level: 'note'}] : []));
    }
    if (file === 'docker') {
      if (docker && docker(args, options)) return '';
      const directory = args.find(arg => arg.endsWith(':/data/results')).split(':/data/results')[0];
      writeFileSync(join(directory, 'qodana.sarif.json'), report([]));
    }
    if (args[0] === 'test' && defect === 'failure') throw new Error('test failed');
    return '';
  }
  const make = () => worker(root, owner, {modules: [entry]}, env, execute);
  return {job: make(), calls, env, root, make, entry};
}

// #670. Cache hits must not manufacture phase durations. A different owner must not write to this job.
test('verified reuse is reported only for an accepted receipt', async t => {
  const messages = [];
  const core = {setOutput: (_, value) => messages.push(value), summary: {
    addHeading() {return this;}, addRaw(value) {messages.push(value); return this;}, write() {}
  }};
  await fixture(t).job.status(core);
  assert.deepEqual(messages, ['false']);
  const {root, env, job} = fixture(t, 'hit');
  await job.status(core);
  const decision = JSON.parse(readFileSync(join(root, '.bookproof/module-cache', env.MODULE_ID + '.impact.json')));
  assert.equal(decision.head, env.GITHUB_SHA);
  assert.equal(decision.build, 'skip');
  assert.equal(decision.reason, 'verified package');
  assert.equal(messages[1], 'true');
  assert.match(messages[2], /Reused a verified package/);
});

// #670, run 938. InspectCode must reuse the Debug model without excluding local hints.
test('inspect every scope and run both binary test projects before promotion', t => {
  const {job, calls, env} = fixture(t);
  job.build();
  const inspectors = calls.filter(call => call[1] === 'inspectcode');
  assert.equal(inspectors.length, 2);
  for (const flags of inspectors) {
    for (const flag of ['--no-build', '--no-swea', '--severity=HINT']) assert.ok(flags.includes(flag));
  }
  assert.ok(inspectors[1].includes('--properties=BookProofBuildingModule=BookProof.Module.Core;BookProofModulePackageTest=true'));
  assert.deepEqual(calls.find(call => call[1] === 'submodule').slice(-2), ['--', 'external/Engine']);
  const tests = calls.filter(call => call[1] === 'test');
  assert.equal(tests.length, 2);
  assert.ok(tests.every(call => call.includes('--no-build') && call.includes('-p:BookProofModulePackageTest=true')));
  assert.equal(calls.at(-1)[2], 'promote');
  assert.equal(calls.at(-1).at(-1), 'candidate-hash');
  stage({owner: 'Other', part: 'source'}, 'InspectCode', () => {}, env);
  const rows = readFileSync(env.GITHUB_STEP_SUMMARY, 'utf8').split('\n').filter(row => row.endsWith('| finished |'));
  assert.equal(rows.length, 16);
  assert.match(rows.at(-1), /^\| test project 2 \| Run tests/);
});

for (const defect of ['patch', 'hint', 'failure']) {
  test('no receipt after ' + defect, t => {
    const {job, calls, root, env} = fixture(t, defect);
    assert.throws(() => job.build(), /cleanup patch|Findings|test failed/);
    assert.ok(!calls.some(call => call[2] === 'promote'));
    if (defect !== 'failure') assert.ok(!calls.some(call => call[1] === 'pack'));
    if (defect === 'patch') {
      assert.equal(readFileSync(join(root, '.bookproof/module-reports', env.MODULE_ID, 'source.ready'), 'utf8'), 'verified\n');
    }
    assert.match(readFileSync(env.GITHUB_STEP_SUMMARY, 'utf8'), /failed \|/);
  });
}

// #670. Source reuse must leave the full test pipeline intact.
test('a verified binary is retested without changing its origin', t => {
  const {job, calls, env, root} = fixture(t, 'retest');
  // #675. Run 2651 published the old Core decision even though it only reran the tests.
  const cache = join(root, '.bookproof/module-cache');
  mkdirSync(cache, {recursive: true});
  const file = join(cache, env.MODULE_ID + '.impact.json');
  writeFileSync(file, JSON.stringify({head: 'b'.repeat(40), inspect: 'run', qodana: 'run'}));
  env.GITHUB_OUTPUT = join(root, 'output');
  job.build();
  assert.deepEqual(JSON.parse(readFileSync(file)), {owner: env.MODULE_ID, head: env.GITHUB_SHA,
    base: 'b'.repeat(40), inspect: 'skip', qodana: 'skip', build: 'skip', reason: 'verified binary with fresh tests'});
  assert.equal(readFileSync(env.GITHUB_OUTPUT, 'utf8').trim(), 'retested_source=' + 'b'.repeat(40));
  assert.equal(calls.filter(call => call[1] === 'inspectcode').length, 1);
  assert.equal(calls.filter(call => call[1] === 'test').length, 2);
  assert.ok(!calls.some(call => call[1] === 'pack'));
  assert.deepEqual(calls.at(-1).slice(-2), ['b'.repeat(40), 'candidate-hash']);
});

// #703. Observation runs both inspectors. A future hit must still run security checks and test the packed binary.
test('semantic evidence applies only to scoped source InspectCode after mandatory cleanup', t => {
  const {calls, env, root, make, entry} = fixture(t, 'semantic');
  Object.assign(env, {BOOKPROOF_IMPACT: 'observe', GITHUB_REF: 'refs/heads/main',
    GITHUB_EVENT_NAME: 'push', GITHUB_RUN_NUMBER: '17', GITHUB_OUTPUT: join(root, 'outputs')});
  entry.local = '1'.repeat(64);
  entry.binary = '2'.repeat(64);
  entry.fingerprint = '3'.repeat(64);
  mkdirSync(join(root, 'resharper'));
  writeFileSync(join(root, 'resharper/jb'), 'tool');
  mkdirSync(join(root, '.bookproof/impact'), {recursive: true});
  writeFileSync(join(root, '.bookproof/impact/index.json'), JSON.stringify({
    context: 'a'.repeat(64), fallback: [], symbols: [{id: 'Sample', accessibility: 'Public', contract: 'value', dependencies: []}]}));
  make().build();
  env.IMPACT_MATCH = readFileSync(env.GITHUB_OUTPUT, 'utf8').trim().split('=')[1];
  for (const mode of ['observe', 'reuse']) {
    calls.length = 0;
    env.BOOKPROOF_IMPACT = mode;
    make().build();
    const cleanup = calls.findIndex(call => call[1] === 'scripts/cleanup.cjs');
    const index = calls.findIndex(call => call[2] === 'index');
    assert.ok(cleanup >= 0 && index > cleanup);
    assert.equal(calls.filter(call => call[1] === 'inspectcode').length, mode === 'observe' ? 2 : 1);
    assert.equal(calls.filter(call => call[1] === 'test').length, 2);
    assert.equal(calls.filter(call => call[2] === 'analyze').length, 2);
    assert.equal(calls.filter(call => call[0] === 'docker').length, 2);
    assert.equal(calls.at(-1)[2], 'promote');
  }
});

// #675, 3047. Bound a stalled container without masking findings or reusing incomplete results.
for (const outcome of ['recover', 'stall', 'findings', 'partial']) {
  test('Qodana container lifetime and package promotion on ' + outcome, t => {
    const failure = Object.assign(new Error(outcome), outcome === 'findings' ? {status: 1} : {code: 'ETIMEDOUT'});
    let first;
    const {job, env, calls} = fixture(t, undefined, (args, options) => {
      if (args[0] === 'rm') {
        assert.deepEqual(args, ['rm', '--force', first[2]]);
        return true;
      }
      assert.equal(options.timeout, 900000);
      assert.equal(options.killSignal, 'SIGKILL');
      assert.equal(args[1], '--name');
      if (!first) first = args;
      else if (outcome === 'recover') return false;
      if (outcome === 'partial') {
        const out = args.find(arg => arg.endsWith(':/data/results')).split(':/data/results')[0];
        writeFileSync(join(out, 'qodana.sarif.json'), 'unfinished');
      }
      throw failure;
    });
    env.GITHUB_ACTIONS = 'true';
    if (outcome === 'recover') job.build();
    else assert.throws(() => job.build(), error => error === failure);
    const containers = calls.filter(call => call[0] === 'docker');
    assert.deepEqual(containers.map(call => call[1]), {
      recover: ['run', 'rm', 'run', 'run'], stall: ['run', 'rm', 'run', 'rm'],
      findings: ['run'], partial: ['run', 'rm']
    }[outcome]);
    if (containers.length > 2) assert.deepEqual(containers[0], containers[2]);
    assert.equal(calls.some(call => call[2] === 'promote'), outcome === 'recover');
  });
}
