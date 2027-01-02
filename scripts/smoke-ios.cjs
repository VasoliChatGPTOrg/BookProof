'use strict';

// #575. Keep each attempt's diagnostics. Retry only CoreSimulator setup timeouts.
const {execFileSync, spawn} = require('node:child_process');
const {closeSync, copyFileSync, existsSync, globSync, mkdirSync, openSync, readFileSync, renameSync, rmSync, writeFileSync} = require('node:fs');
const {join} = require('node:path');
const {setTimeout: delay} = require('node:timers/promises');
const runtimes = require('./ios-runtime.cjs');

function devices(inventory, family) {
  const candidates = [];
  for (const [runtime, list] of Object.entries(inventory.devices)) {
    const version = /^com\.apple\.CoreSimulator\.SimRuntime\.iOS-(\d+(?:-\d+)*)$/.exec(runtime)?.[1];
    if (!version) continue;
    for (const device of list) {
      if (device.isAvailable && device.name.startsWith(family)) candidates.push({
        name: device.name, identifier: device.udid, runtime: version.split('-').map(Number), booted: device.state === 'Booted'
      });
    }
  }
  if (!candidates.length) throw new Error('No available iOS simulator for ' + family);
  candidates.sort((a, b) => {
    for (let i = 0; i < Math.max(a.runtime.length, b.runtime.length); i++) {
      const delta = (b.runtime[i] ?? -1) - (a.runtime[i] ?? -1);
      if (delta) return delta;
    }
    // #575, run 2387. Prefer compact displays on cold boots, after runtime and an already booted device.
    const compact = device => /^(?:iPhone \d+e|iPad mini)\b/.test(device.name);
    return Number(b.booted) - Number(a.booted) || Number(compact(b)) - Number(compact(a))
      || b.name.localeCompare(a.name) || b.identifier.localeCompare(a.identifier);
  });
  return candidates.filter((device, index) => !index || device.runtime.join('.') !== candidates[index - 1].runtime.join('.')).slice(0, 2);
}

function simctl(...args) {
  const seconds = {bootstatus: 420, install: 180, get_app_container: 120, launch: 300}[args[0]] ?? 45;
  return execFileSync('xcrun', ['simctl', ...args], {encoding: 'utf8', timeout: seconds * 1000,
    killSignal: 'SIGKILL', maxBuffer: 32 * 1024 * 1024});
}

function running(services, bundle, pid) {
  return services.split('\n').some(line => {
    const [processId, , label] = line.trim().split(/\s+/, 3);
    return processId === pid && label?.startsWith('UIKitApplication:' + bundle + '[');
  });
}

const WORKFLOW_MS = 240000;
const REGISTRATION_MS = 15000;
// Includes the time to start XCTest and answer all three pickers.
const FILES_MS = 480000;
const PICKERS_END_MS = 60000;
const STEPS = ['demo', 'edit', 'reason', 'export', 'reopen', 'scan'];
const FILE_STEPS = ['save', 'save again', 'export', 'open', 'leave'];
const RESTART_STEPS = ['preference', 'recovery', 'save', 'reopen'];
const STEPS_OF = {workflow: STEPS, files: FILE_STEPS, restart: RESTART_STEPS};

/** #575, acceptance 3. simctl has no taps, so a small test of Xcode answers the pickers of the system. */
function preparePickers(identifier, output) {
  const args = ['-project', 'tests/ios-pickers/Pickers.xcodeproj', '-scheme', 'Pickers',
    '-destination', 'id=' + identifier, '-derivedDataPath', join(output, 'pickers-build')];
  const log = openSync(join(output, 'pickers-build.log'), 'w');
  try {
    execFileSync('xcodebuild', ['build-for-testing', ...args], {stdio: ['ignore', log, log], timeout: FILES_MS, killSignal: 'SIGKILL'});
  } finally {
    closeSync(log);
  }
  return () => answerPickers(args, output);
}

function answerPickers(args, output) {
  // #675, 2733. DerivedData is discarded, so keep XCTest assertions and attachments outside it.
  const log = openSync(join(output, 'pickers.log'), 'w');
  const child = spawn('xcodebuild', ['test-without-building', ...args,
    '-resultBundlePath', join(output, 'pickers.xcresult')], {stdio: ['ignore', log, log]});
  closeSync(log);
  const state = {code: null, stop() { if (state.code === null) child.kill('SIGKILL'); }};
  child.on('exit', code => { state.code = code ?? 1; });
  child.on('error', () => { state.code = 1; });
  return state;
}

/** #575, acceptance 2. The lines are the contract of src/BookProof.SingleView/Startup/PackagedCheck.cs. */
function report(text, steps = STEPS) {
  const lines = text.split(/\r?\n/);
  const failed = lines.find(line => line.startsWith('BookProof smoke failed: '));
  if (failed) throw new Error(failed);
  if (!lines.includes('BookProof smoke completed.')) return false;
  const missing = steps.filter(step => !lines.some(line => line.startsWith('BookProof smoke passed: ' + step + ': ')));
  if (missing.length) throw new Error('The workflow did not report ' + missing.join(', '));
  return true;
}

// #691. A Simulator app is also a macOS process. Use the PID from simctl launch, never a name search.
function hostStatus(pid) {
  try {
    return execFileSync('/bin/ps', ['-ww', '-p', pid, '-o', 'stat=', '-o', 'comm='], {encoding: 'utf8', timeout: 5000});
  } catch {
    return '';
  }
}

async function attempt({app, bundle, executable, processStatus = hostStatus}, device, output, run, now, sleep, prepare) {
  const {identifier, name, booted} = device;
  const screenshot = join(output, 'demo.png');
  const candidate = join(output, 'demo-partial.png');
  mkdirSync(output, {recursive: true});
  for (const file of [screenshot, candidate, join(output, 'startup.json'), join(output, 'picker-failure.png'), join(output, 'picker-capture-error.txt')]) rmSync(file, {force: true});
  rmSync(join(output, 'pickers.xcresult'), {recursive: true, force: true});
  const save = (file, value) => writeFileSync(join(output, file), value);
  save('device.json', JSON.stringify(device, null, 2));
  let bootedSuccessfully = false;
  let workflow;
  try {
    try {
      run('bootstatus', identifier, '-b');
      bootedSuccessfully = true;
      run('install', identifier, app);
      // #575, run 2390. Verify the installed bundle is visible to CoreSimulator before the single launch.
      const installed = run('get_app_container', identifier, bundle, 'app').trim();
      if (!installed.endsWith('.app')) throw new Error('No installed application for ' + bundle);
      save('installed.txt', installed);
      // The application writes its report and the exported book here. An earlier run must not stand in for this one.
      const data = join(run('get_app_container', identifier, bundle, 'data').trim(), 'tmp');
      workflow = {log: join(data, 'bookproof-smoke.log'), book: join(data, 'bookproof-smoke.epub'), program: join(installed, executable)};
      for (const file of [workflow.log, workflow.book]) rmSync(file, {force: true});
    } catch (error) {
      if (error.code === 'ETIMEDOUT') {
        error.setupTimeout = true;
        if (error.stdout) save('setup.log', error.stdout);
      }
      throw error;
    }
    // #691. First observation includes simctl launch and polling latency, not installation or boot.
    let demoObservedMs;
    function observe() {
      const text = existsSync(workflow.log) ? readFileSync(workflow.log, 'utf8') : '';
      if (demoObservedMs === undefined && /^BookProof smoke passed: demo: /m.test(text)) {
        demoObservedMs = Math.ceil(now() - started);
        save('startup.json', JSON.stringify({demoObservedMs}));
      }
      return text;
    }
    const started = now();
    // #691, 2718. The iOS runtime forwards only app-arg values into managed Main (macios runtime/monotouch-main.m).
    const launch = run('launch', '--terminate-running-process', identifier, bundle, '--app-arg=--smoke');
    save('launch.log', launch);
    const prefix = bundle + ':';
    const processOf = text => {
      const found = text.split(/\r?\n/).find(line => line.startsWith(prefix))?.slice(prefix.length).trim();
      if (!/^[1-9]\d*$/.test(found)) throw new Error('Missing process ID for ' + bundle);
      return found;
    };
    let pid = processOf(launch), check = 'workflow', registered = 0;
    const deadline = now() + REGISTRATION_MS;
    let since, retried = false, useHost = false;
    function hostRunning() {
      const status = processStatus(pid).trim();
      save(check + '-process.txt', pid + ' ' + status);
      return /^[RSIU]\S*\s+/.test(status) && status.replace(/^\S+\s+/, '') === workflow.program;
    }
    // #691, 2718. A cold simulator can stall launchctl after returning a valid app PID.
    // Repeat only the read, once per launch. Time spent without observations cannot prove liveness.
    function alive() {
      if (useHost) return hostRunning();
      const probe = () => running(run('spawn', identifier, 'launchctl', 'list'), bundle, pid);
      try {
        return probe();
      } catch (error) {
        if (error.code !== 'ETIMEDOUT' || retried) throw error;
        retried = true;
        save('launchctl-timeout.txt', error.message);
        const text = observe();
        save(check + '.txt', text);
        report(text, STEPS_OF[check]);
        // #691, 2727. A second simctl call can block on the same service. Start a new
        // observation interval only with positive evidence for this installed executable.
        useHost = hostRunning();
        const present = useHost || probe();
        if (present) since = undefined;
        return present;
      }
    }
    for (;;) {
      const present = alive();
      const time = now();
      if (present) {
        if (demoObservedMs === undefined) observe();
        since ??= time;
        if (time - since >= 10000) break;
      } else if (since !== undefined) throw new Error(bundle + ' exited during startup on ' + name);
      else if (time >= deadline) throw new Error(bundle + ' did not register on ' + name);
      await sleep(1000);
    }
    const finish = async (limit = WORKFLOW_MS, stopped = () => false) => {
      const deadline = now() + limit;
      for (;;) {
        const text = observe();
        save(check + '.txt', text);
        if (report(text, STEPS_OF[check])) return;
        if (stopped()) throw new Error('Picker test stopped on ' + name + ' at ' +
          (text.trim().split(/\r?\n/).at(-1) || 'empty report') + '. See pickers.log');
        // A new process can take a moment to appear in the list, as in the first launch above.
        if (!alive() && now() >= registered) throw new Error(bundle + ' exited during the document ' + check + ' on ' + name);
        if (now() >= deadline) throw new Error('The document ' + check + ' did not finish on ' + name + ': ' + (text.trim().split(/\r?\n/).at(-1) || 'empty report'));
        await sleep(1000);
      }
    };
    const start = (name, argument) => {
      rmSync(workflow.log, {force: true});
      check = name;
      retried = false;
      useHost = false;
      const text = run('launch', '--terminate-running-process', identifier, bundle, '--app-arg=' + argument);
      save(name + '-launch.log', text);
      pid = processOf(text);
      registered = now() + REGISTRATION_MS;
    };
    await finish();
    copyFileSync(workflow.book, join(output, 'exported.epub'));
    if (readFileSync(workflow.book).subarray(0, 2).toString() !== 'PK') throw new Error('The exported EPUB is no archive on ' + name);

    // #575, acceptance 3. The first check leaves an edit without a save, and the next process has to offer it.
    // #675, iPad 2970. Do not leave the save sheet waiting during a cold XCTest build.
    let pickers;
    try {
      const answer = prepare(identifier, output);
      start('files', '--smoke-files');
      pickers = answer();
      await finish(FILES_MS, () => pickers.code !== null);
      try {
        run('terminate', identifier, bundle);
      } catch (error) {
        // #675, iPad 2922. simctl can lose the reply after terminating the Files process.
        // Require an independent exit observation before proceeding to recovery.
        if (error.code !== 'ETIMEDOUT') throw error;
        save('terminate-timeout.txt', error.message);
        const services = run('spawn', identifier, 'launchctl', 'list');
        if (!services.trim() || running(services, bundle, pid)) throw error;
      }
      for (const end = now() + PICKERS_END_MS; pickers.code === null && now() < end;) await sleep(1000);
    } catch (error) {
      try {
        run('io', identifier, 'screenshot', join(output, 'picker-failure.png'));
      } catch (capture) {
        save('picker-capture-error.txt', capture.message);
      }
      throw error;
    } finally {
      pickers?.stop();
      rmSync(join(output, 'pickers-build'), {recursive: true, force: true});
    }
    const filesPid = pid;
    start('restart', '--smoke-restart');
    if (pid === filesPid) throw new Error('The Files process did not restart on ' + name);
    await finish();
    const capture = () => run('io', identifier, 'screenshot', candidate);
    try {
      capture();
    } catch (error) {
      // #675, iPhone 2922. Retry only the final read after a timeout, never the edit or recovery.
      if (error.code !== 'ETIMEDOUT') throw error;
      save('screenshot-timeout.txt', error.message);
      rmSync(candidate, {force: true});
      if (!alive()) throw error;
      capture();
    }
    if (!readFileSync(candidate).subarray(0, 8).equals(Buffer.from('89504e470d0a1a0a', 'hex'))) {
      throw new Error('Invalid PNG screenshot on ' + name);
    }
    renameSync(candidate, screenshot);
    return demoObservedMs;
  } catch (error) {
    if (error.stderr) save('simctl-stderr.log', error.stderr);
    throw error;
  } finally {
    if (bootedSuccessfully) {
      try {
        save('simulator.log', run('spawn', identifier, 'log', 'show', '--last', '5m', '--style', 'compact',
          '--predicate', 'process == ' + JSON.stringify(executable)));
      } catch (error) { save('log-error.txt', error.message); }
    }
    if (!booted) {
      try { run('shutdown', identifier); }
      catch (error) { save('shutdown-error.txt', error.message); }
    }
  }
}

async function smoke(target, family, inventory, output, run = simctl, now = () => performance.now(), sleep = delay, prepare = preparePickers) {
  mkdirSync(output, {recursive: true});
  try {
    const candidates = devices(inventory, family);
    for (const [index, device] of candidates.entries()) {
      const directory = join(output, 'attempt-' + (index + 1));
      try {
        const demoObservedMs = await attempt(target, device, directory, run, now, sleep, prepare);
        return {...device, demoObservedMs};
      } catch (error) {
        const command = error.spawnargs?.[1];
        writeFileSync(join(directory, 'failure.txt'), command ? command + ': ' + error.message : error.message);
        if (!error.setupTimeout || index + 1 === candidates.length) throw error;
      }
    }
  } catch (error) {
    writeFileSync(join(output, 'failure.txt'), error.message);
    throw error;
  }
}

/** Without a version the newest installed runtimes are used; with one, only that iOS (#518). */
function setup(output, version, families) {
  const apps = globSync('src/BookProof.iOS/bin/Release/net11.0-ios/iossimulator-arm64/*.app');
  if (apps.length !== 1) throw new Error('Expected one iOS simulator app');
  const app = apps[0];
  const value = key => execFileSync('plutil', ['-extract', key, 'raw', '-o', '-', join(app, 'Info.plist')], {encoding: 'utf8'}).trim();
  mkdirSync(output, {recursive: true});
  const inventory = version ? runtimes.inventory(version, families, simctl) : JSON.parse(simctl('list', 'devices', 'available', '-j'));
  writeFileSync(join(output, 'devices.json'), JSON.stringify(inventory, null, 2));
  return {inventory, target: {app, bundle: value('CFBundleIdentifier'), executable: value('CFBundleExecutable')}};
}

module.exports = {setup, smoke, devices, running, report};
