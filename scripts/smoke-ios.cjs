'use strict';

// #575. Keep each attempt's diagnostics. Retry only CoreSimulator setup timeouts.
const {execFileSync, spawn} = require('node:child_process');
const {copyFileSync, existsSync, globSync, mkdirSync, openSync, readFileSync, renameSync, rmSync, writeFileSync} = require('node:fs');
const {join} = require('node:path');
const {setTimeout: delay} = require('node:timers/promises');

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
const STEPS = ['demo', 'edit', 'reason', 'export', 'reopen', 'scan'];
const FILE_STEPS = ['save', 'save again', 'export', 'open', 'leave'];
const RESTART_STEPS = ['preference', 'recovery', 'save', 'reopen'];

/** #575, acceptance 3. simctl has no taps, so a small test of Xcode answers the pickers of the system. */
function answerPickers(identifier, output) {
  const log = openSync(join(output, 'pickers.log'), 'w');
  const child = spawn('xcodebuild', ['test', '-project', 'tests/ios-pickers/Pickers.xcodeproj', '-scheme', 'Pickers',
    '-destination', 'id=' + identifier, '-derivedDataPath', join(output, 'pickers-build'), '-quiet'], {stdio: ['ignore', log, log]});
  const state = {code: null};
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

async function attempt({app, bundle, executable}, device, output, run, now, sleep, answer) {
  const {identifier, name, booted} = device;
  const screenshot = join(output, 'demo.png');
  const candidate = join(output, 'demo-partial.png');
  mkdirSync(output, {recursive: true});
  for (const file of [screenshot, candidate]) rmSync(file, {force: true});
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
      workflow = {log: join(data, 'bookproof-smoke.log'), book: join(data, 'bookproof-smoke.epub')};
      for (const file of Object.values(workflow)) rmSync(file, {force: true});
    } catch (error) {
      if (error.code === 'ETIMEDOUT') {
        error.setupTimeout = true;
        if (error.stdout) save('setup.log', error.stdout);
      }
      throw error;
    }
    const launch = run('launch', '--terminate-running-process', identifier, bundle, '--smoke');
    save('launch.log', launch);
    const prefix = bundle + ':';
    const pid = launch.split(/\r?\n/).find(line => line.startsWith(prefix))?.slice(prefix.length).trim();
    if (!/^[1-9]\d*$/.test(pid)) throw new Error('Missing process ID for ' + bundle);
    const deadline = now() + 15000;
    let since;
    for (;;) {
      const services = run('spawn', identifier, 'launchctl', 'list');
      const time = now();
      if (running(services, bundle, pid)) {
        since ??= time;
        if (time - since >= 10000) break;
      } else if (since !== undefined) throw new Error(bundle + ' exited during startup on ' + name);
      else if (time >= deadline) throw new Error(bundle + ' did not register on ' + name);
      await sleep(1000);
    }
    const processOf = text => text.split(/\r?\n/).find(line => line.startsWith(prefix))?.slice(prefix.length).trim();
    const finish = async (check, steps, process, stopped = () => false) => {
      const deadline = now() + WORKFLOW_MS;
      for (;;) {
        const text = existsSync(workflow.log) ? readFileSync(workflow.log, 'utf8') : '';
        save(check + '.txt', text);
        if (report(text, steps)) return;
        if (stopped()) throw new Error('No one answered the pickers on ' + name + '. See pickers.log');
        if (!running(run('spawn', identifier, 'launchctl', 'list'), bundle, process)) throw new Error(bundle + ' exited during the document ' + check + ' on ' + name);
        if (now() >= deadline) throw new Error('The document ' + check + ' did not finish on ' + name);
        await sleep(1000);
      }
    };
    await finish('workflow', STEPS, pid);
    copyFileSync(workflow.book, join(output, 'exported.epub'));
    if (readFileSync(workflow.book).subarray(0, 2).toString() !== 'PK') throw new Error('The exported EPUB is no archive on ' + name);

    // #575, acceptance 3. The first check leaves an edit without a save, and the next process has to offer it.
    rmSync(workflow.log, {force: true});
    const files = processOf(run('launch', '--terminate-running-process', identifier, bundle, '--smoke-files'));
    const pickers = answer(identifier, output);
    await finish('files', FILE_STEPS, files, () => pickers.code !== null);
    run('terminate', identifier, bundle);
    rmSync(workflow.log, {force: true});
    for (const end = now() + WORKFLOW_MS; pickers.code === null && now() < end;) await sleep(1000);
    rmSync(join(output, 'pickers-build'), {recursive: true, force: true});
    await finish('restart', RESTART_STEPS, processOf(run('launch', '--terminate-running-process', identifier, bundle, '--smoke-restart')));
    run('io', identifier, 'screenshot', candidate);
    if (!readFileSync(candidate).subarray(0, 8).equals(Buffer.from('89504e470d0a1a0a', 'hex'))) {
      throw new Error('Invalid PNG screenshot on ' + name);
    }
    renameSync(candidate, screenshot);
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

async function smoke(target, family, inventory, output, run = simctl, now = () => performance.now(), sleep = delay, answer = answerPickers) {
  mkdirSync(output, {recursive: true});
  try {
    const candidates = devices(inventory, family);
    for (const [index, device] of candidates.entries()) {
      const directory = join(output, 'attempt-' + (index + 1));
      try {
        await attempt(target, device, directory, run, now, sleep, answer);
        return device;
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

function setup(output) {
  const apps = globSync('src/BookProof.iOS/bin/Release/net11.0-ios/iossimulator-arm64/*.app');
  if (apps.length !== 1) throw new Error('Expected one iOS simulator app');
  const app = apps[0];
  const value = key => execFileSync('plutil', ['-extract', key, 'raw', '-o', '-', join(app, 'Info.plist')], {encoding: 'utf8'}).trim();
  mkdirSync(output, {recursive: true});
  const json = simctl('list', 'devices', 'available', '-j');
  writeFileSync(join(output, 'devices.json'), json);
  return {inventory: JSON.parse(json), target: {app, bundle: value('CFBundleIdentifier'), executable: value('CFBundleExecutable')}};
}

module.exports = {setup, smoke, devices, running, report};
