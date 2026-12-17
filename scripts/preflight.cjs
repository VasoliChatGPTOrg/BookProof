'use strict';

// #582, #667. Run before a build, including in workspaces with no SDK or initialized submodules.
const {spawnSync} = require('node:child_process');
const {existsSync, readFileSync, readdirSync, statSync, mkdtempSync, rmSync, mkdirSync, writeFileSync} = require('node:fs');
const {homedir, tmpdir, release} = require('node:os');
const {dirname, join, resolve} = require('node:path');
const {parseArgs} = require('node:util');

const root = resolve(__dirname, '..');
const read = path => JSON.parse(readFileSync(join(root, path), 'utf8'));
const dotnet = process.env.BOOKPROOF_DOTNET || 'dotnet';
const blocked = status => ['unavailable', 'misconfigured'].includes(status);
const scopes = ['baseline', 'gui', 'android', 'ios', 'browser'];
const working = detail => ({status: 'working', detail});
const unknown = detail => ({status: 'unverified', detail});
const missing = detail => ({status: 'unavailable', detail});
const invalid = detail => ({status: 'misconfigured', detail});

function execute(command, args, timeout = 20000) {
  const {status, error, stdout, stderr} = spawnSync(command, args, {cwd: root, encoding: 'utf8', timeout, maxBuffer: 16 << 20});
  const lines = [stdout, stderr].filter(Boolean).join('\n').split(/\r?\n/).map(line => line.trim()).filter(Boolean);
  const detail = error?.message || lines.find(line => line.includes(' error ')) || lines.at(-1) || 'No output';
  const result = error?.code === 'ENOENT' ? missing(command + ' is unavailable') : status === 0 ? working(detail) : invalid(detail);
  return {...result, lines};
}

function version(runtime) {
  const result = execute(dotnet, [runtime ? '--list-runtimes' : '--list-sdks']);
  if (result.status !== 'working') return result;
  const pin = read('global.json').sdk.version;
  const [major, minor, patch] = pin.split('.').map(Number);
  const versions = result.lines.map(line => line.split(/\s+/))
    .filter(tokens => !runtime || tokens[0] === 'Microsoft.NETCore.App').map(tokens => tokens[runtime ? 1 : 0]).filter(Boolean);
  const suitable = versions.findLast(value => {
    const [a, b, c] = value.split('.').map(Number);
    return runtime ? a === major : a === major && b === minor && c >= patch && Math.floor(c / 100) === Math.floor(patch / 100);
  });
  if (suitable) return working((runtime ? 'Microsoft.NETCore.App ' : 'SDK ') + suitable);
  return invalid('Expected ' + (runtime ? 'Microsoft.NETCore.App ' + major + '.x' : 'SDK ' + pin) + ', installed ' + (versions.join(', ') || 'none'));
}

function submodules() {
  const file = join(root, '.gitmodules');
  const paths = existsSync(file) ? [...readFileSync(file, 'utf8').matchAll(/^\s*path\s*=\s*(.+)$/gm)].map(match => match[1].trim()) : [];
  const empty = paths.filter(path => {
    const folder = join(root, path);
    return !statSync(folder, {throwIfNoEntry: false})?.isDirectory() || !readdirSync(folder).length;
  });
  return empty.length ? invalid('Not initialized: ' + empty.join(', ') + '. Run git submodule update --init --recursive')
    : working(paths.join(', ') || 'No submodules declared');
}

function render() {
  const folder = mkdtempSync(join(tmpdir(), 'bookproof-preflight-'));
  try {
    const result = execute(dotnet, ['run', '--project', 'tests/BookProof.App.Tests', '-c', 'Release', '--no-build', '--', '--capture-ribbon', folder], 900000);
    const images = readdirSync(folder).filter(name => name.endsWith('.png'));
    return result.status === 'working' && images.length && images.every(name => statSync(join(folder, name)).size > 0)
      ? working('Rendered ' + images.length + ' PNG captures') : invalid(result.detail);
  } finally {
    rmSync(folder, {recursive: true, force: true});
  }
}

async function docs(offline) {
  if (!existsSync(join(root, '.mcp.json')) || !read('.mcp.json').mcpServers?.['avalonia-docs']) return invalid('Missing avalonia-docs declaration');
  if (offline) return unknown('Offline mode skips the connection check');
  try {
    const response = await fetch('https://docs-mcp.avaloniaui.net/mcp', {
      method: 'POST', signal: AbortSignal.timeout(20000),
      headers: {'Content-Type': 'application/json', Accept: 'application/json, text/event-stream'},
      body: JSON.stringify({jsonrpc: '2.0', id: 1, method: 'initialize', params: {
        protocolVersion: '2025-03-26', capabilities: {}, clientInfo: {name: 'preflight', version: '1'}
      }})
    });
    if (!response.ok) return missing('HTTP ' + response.status);
    if ((await response.text()).includes('serverInfo')) return unknown('Server answered. Verify tool availability in the client.');
    return invalid('No MCP server information');
  } catch (error) {
    return missing(error.message);
  }
}

function skills() {
  if (!existsSync(join(root, '.agents/skills'))) return missing('No repository skills folder');
  const names = readdirSync(join(root, '.agents/skills')).filter(name => existsSync(join(root, '.agents/skills', name, 'SKILL.md')));
  const homes = [join(root, '.claude'), join(homedir(), '.claude'), join(homedir(), '.agents')];
  const installed = names.filter(name => homes.some(home => existsSync(join(home, 'skills', name, 'SKILL.md'))));
  return names.length === installed.length ? working(names.length + ' skills installed')
    : unknown(names.length + ' repository skills. Confirm availability in your client.');
}

function probes({deep, offline}) {
  const cache = new Map();
  function probe(name) {
    if (!cache.has(name)) {
      const [kind, argument] = name.split(':');
      cache.set(name, Object.hasOwn(checks, kind) ? checks[kind](argument) : invalid('Unknown probe ' + name));
    }
    return cache.get(name);
  }
  const checks = {
    git: () => execute('git', ['--version']),
    gh: () => execute('gh', ['--version']),
    'dotnet-sdk': () => version(false),
    'dotnet-runtime': () => version(true),
    submodules, skills,
    build() {
      for (const name of ['dotnet-sdk', 'submodules']) {
        const result = probe(name);
        if (blocked(result.status)) return missing('Requires ' + name + '. ' + result.detail);
      }
      if (!deep) return unknown('Use --deep to compile');
      for (const project of ['BookProof.slnx', 'tests/BookProof.SingleView.Tests']) {
        const result = execute(dotnet, ['build', project, '-c', 'Release', '-m:1', '--nologo', '-v:q'], 900000);
        if (blocked(result.status)) return result;
      }
      return working('Release builds succeeded');
    },
    'headless-rendering'() {
      const build = probe('build');
      if (blocked(build.status)) return missing('Requires a working build. ' + build.detail);
      return deep ? render() : unknown('Use --deep to render');
    },
    'native-desktop': () => ['win32', 'darwin'].includes(process.platform) || process.env.DISPLAY || process.env.WAYLAND_DISPLAY
      ? unknown('Confirm that a window can open') : missing('No display'),
    'avalonia-docs-mcp': () => docs(offline),
    'avalonia-devtools-mcp'() {
      if (execute('avdt', ['--version']).status === 'unavailable') return missing('Paid avdt tool unavailable');
      return process.env.AVALONIA_TOOLS_LICENSE_KEY ? unknown('Verify by attaching to a Debug build') : invalid('Missing licence key');
    },
    playwright() {
      const result = execute(process.execPath, ['-e', "require('playwright').chromium.launch().then(browser => browser.close())"], 60000);
      return result.status === 'working' ? working('Chromium launched') : missing(result.detail);
    },
    workload(name) {
      const result = execute(dotnet, ['workload', 'list'], 60000);
      return result.status === 'working' && result.lines.some(line => line.split(/\s+/)[0] === name)
        ? working('Installed ' + name) : missing('Missing workload ' + name);
    },
    'android-sdk': () => process.env.ANDROID_HOME && execute('java', ['-version']).status === 'working'
      ? unknown('Java and ANDROID_HOME present') : missing('Requires Java and ANDROID_HOME'),
    'ios-toolchain'() {
      if (process.platform !== 'darwin') return missing('iOS builds require macOS and Xcode');
      const result = execute('xcodebuild', ['-version']);
      return result.status === 'working' ? probe('workload:ios') : result;
    }
  };
  return {probe, checks};
}

async function main() {
  const {values} = parseArgs({options: {
    task: {type: 'string', default: 'baseline'}, offline: {type: 'boolean'}, deep: {type: 'boolean', default: false},
    report: {type: 'string', default: join(root, 'artifacts/preflight/report.json')}, help: {type: 'boolean'}
  }});
  const {task, deep, report} = values;
  if (values.help) return console.log('node scripts/preflight.cjs [--task ' + scopes.join('|') + '] [--offline] [--deep] [--report FILE]');
  if (!scopes.includes(task)) throw new Error('Unknown task ' + task);
  const selected = new Set(task === 'baseline' ? [task] : ['baseline', 'gui', task]);
  const {probe} = probes(values);
  const capabilities = [];
  const actions = [];
  const optional = [];
  console.log('BookProof workspace preflight · ' + task);
  for (const item of read('.agents/capabilities.json').capabilities) {
    const {id, scope, required} = item;
    if (!selected.has(scope)) continue;
    const {status, detail} = await probe(item.probe);
    console.log('[' + status + '] ' + id + ' (' + scope + ', ' + (required ? 'required' : 'optional') + ') ' + detail);
    capabilities.push({id, scope, required, status, detail});
    if (blocked(status)) (required ? actions : optional).push(item);
  }
  for (const group of [actions, optional]) {
    if (!group.length) continue;
    console.log(group === actions ? 'USER ACTION REQUIRED' : 'Optional capabilities that are missing');
    for (const item of group) {
      console.log(item.id + ' — ' + item.purpose);
      console.log('Request: ' + item.request);
      if (item.cost) console.log('Cost: ' + item.cost);
    }
  }
  if (!actions.length) console.log('No user action is required for this task.');
  mkdirSync(dirname(report), {recursive: true});
  writeFileSync(report, JSON.stringify({task, deep, platform: process.platform + ' ' + release(),
    userActions: actions.map(item => item.id), capabilities}, null, 2) + '\n');
  process.exitCode = actions.length ? 1 : 0;
}

module.exports = {probes, scopes};
if (require.main === module) main().catch(error => {
  console.error(error.message);
  process.exitCode = 1;
});
