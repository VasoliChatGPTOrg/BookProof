'use strict';

const {test} = require('node:test');
const assert = require('node:assert/strict');
const {existsSync, mkdirSync, mkdtempSync, readFileSync, rmSync, writeFileSync} = require('node:fs');
const {join} = require('node:path');
const {tmpdir} = require('node:os');
const {devices, running, smoke} = require('../../../scripts/smoke-ios.cjs');

const target = {app: 'BookProof.app', bundle: 'dev.bookproof', executable: 'BookProof'};
const make = (name, udid, state = 'Shutdown') => ({name, udid, state, isAvailable: true});
const inventory = {devices: {
  'com.apple.CoreSimulator.SimRuntime.iOS-9-3': [make('iPhone 6', 'old')],
  'com.apple.CoreSimulator.SimRuntime.iOS-27-1': [make('iPad Air', 'tablet')],
  'com.apple.CoreSimulator.SimRuntime.iOS-27-2': [make('iPhone 18', 'new'), make('iPhone 17', 'ready', 'Booted'),
    {...make('iPad Pro', 'missing'), isAvailable: false}],
  'com.apple.CoreSimulator.SimRuntime.tvOS-28': [make('iPhone', 'other')]
}};

// #575. Prefer an already booted device on the latest available runtime per family.
test('simulator selection is numeric, family-specific and restricted to iOS', () => {
  assert.deepEqual(devices(inventory, 'iPhone').map(device => device.identifier), ['ready', 'old']);
  assert.deepEqual(devices(inventory, 'iPad').map(device => device.identifier), ['tablet']);
  assert.throws(() => devices({devices: {}}, 'iPad'), /No available/);
});

// #575, run 2387. Air and Pro 13-inch were selected by descending name on a cold runner.
test('cold boots prefer compact models on the same runtime without displacing a booted device', () => {
  const phones = [make('iPhone Air', 'air'), make('iPhone 17e', 'compact')];
  const list = [...phones, make('iPad Pro 13-inch', 'pro'), make('iPad mini (A20 Pro)', 'mini')];
  const cold = {devices: {'com.apple.CoreSimulator.SimRuntime.iOS-27-2': list}};
  assert.equal(devices(cold, 'iPhone')[0].identifier, 'compact');
  assert.equal(devices(cold, 'iPad')[0].identifier, 'mini');
  list.push(make('iPhone 18', 'running', 'Booted'));
  assert.equal(devices(cold, 'iPhone')[0].identifier, 'running');
});

test('the application must match both PID and exact bundle', () => {
  const services = '78 0 UIKitApplication:dev.bookproof[foo]';
  assert.ok(running(services, target.bundle, '78'));
  assert.ok(!running(services, target.bundle, '7'));
  assert.ok(!running(services, 'dev.book', '78'));
});

// The report of src/BookProof.SingleView/Startup/PackagedWorkflow.cs.
const reportOf = steps => steps.map(step => 'BookProof smoke passed: ' + step + ': done\n').join('') + 'BookProof smoke completed.\n';
const FILES = reportOf(['save', 'save again', 'export', 'open', 'leave']);
const RESTART = reportOf(['preference', 'recovery', 'save', 'reopen']);
const WORKFLOW = ['demo', 'edit', 'reason', 'export', 'reopen', 'scan'].map(step => 'BookProof smoke passed: ' + step + ': done\n').join('')
  + 'BookProof smoke completed.\n';

function fixture(t, failure, demoAt = 0, probeTimeouts = 0, processStatus = () => '', captureFails = false) {
  const output = mkdtempSync(join(tmpdir(), 'ios-smoke-'));
  const data = mkdtempSync(join(tmpdir(), 'ios-data-'));
  mkdirSync(join(data, 'tmp'));
  // A report of an earlier run must be removed before the launch.
  writeFileSync(join(data, 'tmp/bookproof-smoke.log'), WORKFLOW);
  t.after(() => { for (const path of [output, data]) rmSync(path, {recursive: true, force: true}); });
  const calls = [];
  let now = 0;
  function run(...args) {
    calls.push(args);
    if (args[2] === 'launchctl' && now >= 3000 && probeTimeouts > 0) {
      probeTimeouts--;
      now += 45000;
      throw Object.assign(new Error('launchctl timed out'), {code: 'ETIMEDOUT'});
    }
    if (failure === 'lost-reply' && args[0] === 'terminate') {
      throw Object.assign(new Error('lost reply'), {code: 'ETIMEDOUT'});
    }
    if (failure === 'lost-reply' && args[2] === 'launchctl' && calls.at(-2)?.[0] === 'terminate') return '10 0 unrelated';
    if (args[0] === failure && args.includes('ready')) {
      throw Object.assign(new Error('timed out'), {code: 'ETIMEDOUT', spawnargs: ['simctl', ...args], stdout: 'setup progress'});
    }
    if (args.at(-1) === 'data') return data + '\n';
    if (args[0] === 'get_app_container') return failure === 'missing-bundle' ? '' : '/device/BookProof.app\n';
    if (args[0] === 'launch' && args.at(-1) !== '--app-arg=--smoke') {
      const restart = args.at(-1) === '--app-arg=--smoke-restart';
      const text = !restart ? (failure === 'pickers' ? 'BookProof smoke asks: save\n' : FILES)
        : failure === 'recovery' ? 'BookProof smoke failed: recovery: not offered\n' : RESTART;
      writeFileSync(join(data, 'tmp/bookproof-smoke.log'), text);
      return restart && failure !== 'same-process' ? 'dev.bookproof: 79\n' : 'dev.bookproof: 78\n';
    }
    if (args[0] === 'launch') {
      const log = failure === 'workflow-failed' ? 'BookProof smoke passed: demo: 3 documents\nBookProof smoke failed: edit: no paragraph\n'
        : failure === 'workflow-incomplete' ? WORKFLOW.replace(/.*scan: .*\n/, '') : failure === 'workflow-silent' ? null : WORKFLOW;
      if (log && !demoAt) writeFileSync(join(data, 'tmp/bookproof-smoke.log'), log);
      if (log) writeFileSync(join(data, 'tmp/bookproof-smoke.epub'), failure === 'workflow-book' ? 'text' : 'PK fixture');
      return failure === 'pid' ? 'different: 78' : 'dev.bookproof: 78\n';
    }
    if (args[2] === 'launchctl') return (failure === 'exit' && now > 0) || failure === 'missing' ? '' : '78 0 UIKitApplication:dev.bookproof[foo]\n79 0 UIKitApplication:dev.bookproof[foo]';
    if (args[0] === 'io' && failure === 'partial-capture') {
      assert.ok(!existsSync(args.at(-1)));
      if (calls.filter(call => call[0] === 'io').length === 1) {
        writeFileSync(args.at(-1), 'partial');
        throw Object.assign(new Error('stalled'), {code: 'ETIMEDOUT'});
      }
    }
    if (args[0] === 'io' && captureFails) throw new Error('unavailable');
    if (args[0] === 'io') writeFileSync(args.at(-1), failure === 'invalid' ? 'garbage' : Buffer.from('89504e470d0a1a0a', 'hex'));
    return 'logs';
  }
  return {output, calls, start: () => smoke({...target, processStatus}, 'iPhone', inventory, output, run, () => now, async ms => {
    now += ms;
    if (now === demoAt) writeFileSync(join(data, 'tmp/bookproof-smoke.log'), WORKFLOW);
  }, () => {
    calls.push(['prepare-pickers']);
    if (failure === 'picker-build') throw new Error('XCTest build failed');
    return () => {
      calls.push(['answer-pickers']);
      return {code: failure === 'pickers' ? 1 : null, stop() {}};
    };
  })};
}

// #675, iPad 2970. The Files process died waiting for the first tap while Xcode built the test.
test('build the picker driver before opening Files and start it only once the app is ready', async t => {
  const {start, calls} = fixture(t);
  await start();
  const actions = calls.filter(([command]) => command.endsWith('-pickers') || command === 'launch');
  assert.deepEqual(actions.map(call => call.at(-1)), [
    '--app-arg=--smoke', 'prepare-pickers', '--app-arg=--smoke-files', 'answer-pickers', '--app-arg=--smoke-restart'
  ]);
});

test('a failed picker build never starts the Files process or retries the workflow', async t => {
  const {start, calls} = fixture(t, 'picker-build');
  await assert.rejects(start(), /XCTest build failed/);
  assert.equal(calls.filter(([command]) => command === 'launch').length, 1);
});

// #691, iPad 2718. Only the failed read can repeat. The gap must not count towards ten live seconds.
test('restart liveness observation on the original process after a stalled lookup', async t => {
  const {start, output, calls} = fixture(t, undefined, 0, 1);
  assert.equal((await start()).demoObservedMs, 0);
  assert.equal(calls.filter(call => call[2] === 'launchctl').length, 15);
  assert.deepEqual(calls.filter(call => call[0] === 'launch').map(call => call.at(-1)), ['--app-arg=--smoke', '--app-arg=--smoke-files', '--app-arg=--smoke-restart']);
  assert.match(readFileSync(join(output, 'attempt-1/launchctl-timeout.txt'), 'utf8'), /timed out/);
});

// #691. Run 2727 lost both simctl probes after the demo completed on the original iPhone PID.
test('observe the installed simulator executable for ten fresh seconds when launchctl stalls', async t => {
  const probes = [];
  const {start, calls} = fixture(t, undefined, 0, 2, pid => {
    probes.push(pid);
    return 'S   /device/BookProof.app/BookProof\n';
  });
  assert.equal((await start()).demoObservedMs, 0);
  assert.deepEqual(probes, Array(11).fill('78'));
  assert.equal(calls.filter(call => call[0] === 'launch').length, 3);
});

// #691. A matching name in another simulator, a zombie or a process that goes away cannot prove startup.
test('reject a stale simulator process even with a complete report', async t => {
  for (const status of ['S /other/BookProof.app/BookProof', 'Z /device/BookProof.app/BookProof', '']) {
    let first = true;
    const {start} = fixture(t, undefined, 0, 2, () => {
      if (!first) return status;
      first = false;
      return 'R /device/BookProof.app/BookProof';
    });
    await assert.rejects(start(), /exited during startup/);
  }
});

// #691. A completed report cannot stand in for a second failed process check.
test('reject repeated launchctl timeouts even with a complete workflow', async t => {
  const {start, output, calls} = fixture(t, undefined, 0, 2);
  await assert.rejects(start(), /launchctl timed out/);
  assert.equal(calls.filter(call => call[0] === 'launch').length, 1);
  assert.equal(readFileSync(join(output, 'attempt-1/workflow.txt'), 'utf8'), WORKFLOW);
  assert.ok(!existsSync(join(output, 'attempt-1/demo.png')));
});

// #691. Sample the demo marker before and after the independent ten-second liveness gate.
for (const demoAt of [0, 3000, 12000]) {
  test('retain the first demo observation at ' + demoAt + ' ms', async t => {
    const {start, output, calls} = fixture(t, undefined, demoAt);
    const device = await start();
    assert.equal(device.demoObservedMs, demoAt);
    assert.equal(JSON.parse(readFileSync(join(output, 'attempt-1/startup.json'))).demoObservedMs, demoAt);
    assert.ok(calls.filter(call => call[2] === 'launchctl').length >= 11);
  });
}

// #575, acceptance 2: "with the same workflow". The smoke start opens the demo as before and then edits, exports and reopens it.
test('launch demo, keep evidence and preserve an already running simulator', async t => {
  const {start, output, calls} = fixture(t);
  await start();
  assert.deepEqual(calls[1], ['install', 'ready', target.app]);
  assert.deepEqual(calls[2], ['get_app_container', 'ready', target.bundle, 'app']);
  assert.deepEqual(calls[3], ['get_app_container', 'ready', target.bundle, 'data']);
  // #691. A bare --smoke left the iPhone running normally without starting the workflow in 2718.
  assert.deepEqual(calls[4], ['launch', '--terminate-running-process', 'ready', target.bundle, '--app-arg=--smoke']);
  assert.equal(calls.filter(call => call[2] === 'launchctl').length, 11);
  assert.ok(!calls.some(call => call[0] === 'shutdown'));
  for (const file of ['device.json', 'demo.png', 'simulator.log', 'launch.log', 'workflow.txt', 'files.txt', 'restart.txt', 'exported.epub']) assert.ok(existsSync(join(output, 'attempt-1', file)));
});

// #575, run 2390. A failed install lookup must not be mistaken for a successful launch.
test('do not launch or retry an unregistered application', async t => {
  const {start, calls} = fixture(t, 'missing-bundle');
  await assert.rejects(start(), /No installed application/);
  assert.ok(!calls.some(call => call[0] === 'launch'));
  assert.equal(calls.filter(call => call[0] === 'install').length, 1);
});

for (const failure of ['install', 'bootstatus', 'get_app_container']) {
  test('retry on a different runtime after timeout at ' + failure, async t => {
    const {start, output, calls} = fixture(t, failure);
    assert.equal((await start()).identifier, 'old');
    // #575, run 2387. A bare xcrun timeout did not identify the failed operation.
    assert.equal(readFileSync(join(output, 'attempt-1/failure.txt'), 'utf8'), failure + ': timed out');
    assert.equal(readFileSync(join(output, 'attempt-1/setup.log'), 'utf8'), 'setup progress');
    assert.equal(existsSync(join(output, 'attempt-1/simulator.log')), failure !== 'bootstatus');
    assert.ok(existsSync(join(output, 'attempt-2/demo.png')));
    assert.deepEqual(calls.at(-1), ['shutdown', 'old']);
  });
}

// #575, acceptance 2. A failed step names its reason, and a silent, partial or earlier report is no success.
for (const [failure, message] of [
  ['workflow-failed', /failed: edit: no paragraph/], ['workflow-incomplete', /did not report scan/],
  // #675, 2733. Preserve the last request and a separate failure capture, never a successful demo image.
  // #575, acceptance 3: a picker that nobody answers and an edit that a restart loses.
  ['pickers', /Picker test stopped .*BookProof smoke asks: save/], ['recovery', /failed: recovery: not offered/],
  ['workflow-silent', /did not finish/], ['workflow-book', /no archive/]
]) {
  test('reject the document workflow after ' + failure, async t => {
    const {start, output, calls} = fixture(t, failure);
    await assert.rejects(start(), message);
    assert.match(readFileSync(join(output, 'failure.txt'), 'utf8'), message);
    assert.ok(existsSync(join(output, 'attempt-1/workflow.txt')));
    assert.ok(!existsSync(join(output, 'attempt-1/demo.png')));
    assert.equal(existsSync(join(output, 'attempt-1/picker-failure.png')), failure === 'pickers');
    assert.equal(calls.filter(call => call[0] === 'launch').length, {pickers: 2, recovery: 3}[failure] ?? 1);
  });
}

for (const failure of ['launch', 'exit', 'missing', 'invalid', 'pid']) {
  test('retain diagnostic evidence and reject stale captures after ' + failure, async t => {
    const {start, output, calls} = fixture(t, failure);
    const first = join(output, 'attempt-1');
    mkdirSync(first);
    writeFileSync(join(first, 'demo.png'), 'old');
    await assert.rejects(start());
    assert.equal(calls.filter(call => call[0] === 'bootstatus').length, 1);
    assert.ok(!existsSync(join(first, 'demo.png')));
    assert.ok(existsSync(join(first, 'simulator.log')));
    assert.ok(existsSync(join(output, 'failure.txt')));
  });
}

// #675. The failed request from 2733 must survive a second failure in CoreSimulator diagnostics.
test('report the picker request even when the simulator cannot capture its screen', async t => {
  const {start, output} = fixture(t, 'pickers', 0, 0, undefined, true);
  const attempt = join(output, 'attempt-1');
  mkdirSync(join(attempt, 'pickers.xcresult'), {recursive: true});
  writeFileSync(join(attempt, 'picker-failure.png'), 'old');
  await assert.rejects(start(), /Picker test stopped .*BookProof smoke asks: save/);
  assert.equal(readFileSync(join(attempt, 'picker-capture-error.txt'), 'utf8'), 'unavailable');
  assert.ok(!existsSync(join(attempt, 'picker-failure.png')));
  assert.ok(!existsSync(join(attempt, 'pickers.xcresult')));
});

// #675, iPad 2922. A missed simctl reply is recoverable only with proof of exit and a new launch.
test('recover a lost terminate reply only after the Files process disappears', async t => {
  const {start, output} = fixture(t, 'lost-reply');
  assert.equal((await start()).identifier, 'ready');
  assert.equal(readFileSync(join(output, 'attempt-1/terminate-timeout.txt'), 'utf8'), 'lost reply');
  await assert.rejects(fixture(t, 'terminate').start(), /timed out/);
  await assert.rejects(fixture(t, 'same-process').start(), /did not restart/);
});

// #675, iPhone 2922. Partial output must be gone on retry and a second timeout must fail.
test('repeat only the stalled screenshot while the restarted process is alive', async t => {
  const {start, output, calls} = fixture(t, 'partial-capture');
  assert.equal((await start()).identifier, 'ready');
  assert.equal(readFileSync(join(output, 'attempt-1/screenshot-timeout.txt'), 'utf8'), 'stalled');
  assert.equal(calls.filter(call => call[0] === 'io').length, 2);
  assert.equal(calls.filter(call => call[0] === 'launch').length, 3);
  const stalled = fixture(t, 'io');
  await assert.rejects(stalled.start(), /timed out/);
  assert.equal(stalled.calls.filter(call => call[0] === 'io').length, 2);
  assert.ok(!existsSync(join(stalled.output, 'attempt-1/demo.png')));
});
