'use strict';

const {execFileSync} = require('node:child_process');
const {appendFileSync, mkdirSync, mkdtempSync, readFileSync, rmSync, writeFileSync} = require('node:fs');
const {tmpdir} = require('node:os');
const {join, posix, resolve} = require('node:path');
const {parseArgs} = require('node:util');
const sarif = require('../.github/actions/verification-summary/sarif.cjs');

// #670. In isolated source scans the downstream consumers are absent (runs 939, 940 and 961).
const downstream = [
  'AutoPropertyCanBeMadeGetOnly.Global', 'ClassNeverInstantiated.Global', 'CollectionNeverQueried.Global',
  'CollectionNeverUpdated.Global', 'EventNeverSubscribedTo.Global', 'MemberCanBePrivate.Global',
  'MemberCanBeProtected.Global', 'NotAccessedPositionalProperty.Global', 'PropertyCanBeMadeInitOnly.Global',
  'UnusedAutoPropertyAccessor.Global', 'UnusedMember.Global', 'UnusedMemberInSuper.Global', 'UnusedMethodReturnValue.Global',
  'UnusedParameter.Global', 'UnusedType.Global'
];
const configPath = '.bookproof/modules/qodana-scope.yaml';
const baselinePath = '.bookproof/modules/qodana-empty-baseline.sarif.json';

function inputs(root) {
  const policy = readFileSync(join(root, 'qodana.yaml'), 'utf8');
  const image = /^linter: (jetbrains\/qodana-dotnet:[\w.-]+)$/m.exec(policy)?.[1];
  if (!image) throw new Error('Expected the pinned .NET Qodana image');
  const {modules} = JSON.parse(readFileSync(join(root, 'build/modules.json'), 'utf8'));
  const paths = execFileSync('git', ['ls-files', '-z', '--', 'src', 'tests', 'tools'],
    {cwd: root, encoding: 'utf8', maxBuffer: 16777216}).split('\0').filter(Boolean);
  return {policy, image, modules, paths};
}

const directory = item => posix.dirname(item.project);

// #670, runs 2372 and 2376. Module tests consume the shared fixture projects, but the integrated solution holds only
// the fixtures: for these directories its scans lack the downstream consumers too (88 usage findings from Qodana and
// the same 88 from InspectCode). These are the integration-owned projects that module packages declare as test inputs.
function fixtures({modules, paths}) {
  const owned = new Set(modules.flatMap(item => [item, ...item.tests]).map(directory));
  const shared = modules.flatMap(item => item.inputs ?? [])
    .filter(path => path.startsWith('tests/'))
    .map(path => path.split('/').slice(0, 2).join('/'))
    .filter(path => !owned.has(path) && paths.includes(path + '/' + posix.basename(path) + '.csproj'));
  return [...new Set(shared)].sort();
}

function config(data, {solution, owner, part}) {
  const {policy, modules, paths} = data;
  const integrated = owner === 'integration';
  const entry = modules.find(item => item.id === owner);
  if (integrated ? part !== 'all' : !entry || !['source', 'tests'].includes(part)) throw new Error('Invalid analysis scope');
  if (!/^\.bookproof\/modules\/[A-Za-z0-9_.-]+\.slnx$/.test(solution)) throw new Error('Invalid analysis solution');
  const projects = integrated ? modules.flatMap(item => [item, ...item.tests]) : part === 'source' ? [entry] : entry.tests;
  const roots = projects.map(item => directory(item) + '/');
  // Only collapse a directory if every tracked file underneath is outside this scope.
  const retained = new Set();
  const excluded = [];
  for (const path of paths) {
    if (roots.some(root => path.startsWith(root)) === integrated) excluded.push(path);
    else for (let dir = posix.dirname(path); dir !== '.'; dir = posix.dirname(dir)) retained.add(dir);
  }
  const omit = new Set();
  for (const path of excluded) {
    let item = path;
    for (let dir = posix.dirname(path); dir !== '.' && !retained.has(dir); dir = posix.dirname(dir)) {
      if (dir.includes('/')) item = dir;
    }
    omit.add(item);
  }
  let source = policy.replaceAll('BookProof.slnx', solution);
  if (!integrated) {
    for (const path of ['.github', 'build', 'docs', 'scripts', 'samples']) omit.add(path);
    const flag = '-p:ShouldUnsetParentConfigurationAndPlatform=false';
    if (!source.includes(flag)) throw new Error('Missing Qodana build properties');
    source = source.replace(flag, flag + ' -p:BookProofBuildingModule=' + owner +
      (part === 'tests' ? ' -p:BookProofModulePackageTest=true' : ''));
  }
  function exclude(rule, paths) {
    source += '\n  - name: ' + rule + '\n    paths:\n' + paths.map(path => '      - ' + JSON.stringify(path) + '\n').join('');
  }
  const producers = integrated ? fixtures(data) : part === 'source' ? [directory(entry)] : [];
  if (producers.length) for (const rule of downstream) exclude(rule, producers);
  if (omit.size) exclude('All', [...omit].sort());
  return source;
}

function configure(root, scope) {
  const data = inputs(root);
  mkdirSync(join(root, '.bookproof/modules'), {recursive: true});
  writeFileSync(join(root, configPath), config(data, scope));
  return data.image;
}

function temporary(prefix, action) {
  const directory = mkdtempSync(join(tmpdir(), prefix));
  try { return action(directory); }
  finally { rmSync(directory, {recursive: true, force: true}); }
}

function stage({owner, part}, name, action, env = process.env) {
  const label = owner + ': ';
  const start = performance.now();
  console.log(label + 'start ' + part + ' ' + name);
  let status = 'failed';
  try {
    action();
    status = 'finished';
  } finally {
    const seconds = (performance.now() - start) / 1000;
    const time = seconds.toFixed(2);
    console.log(label + status + ' ' + part + ' ' + name + (status === 'finished' ? ' in ' : ' after ') + time + 's');
    if (env.MODULE_ID === owner && env.GITHUB_STEP_SUMMARY) {
      const row = [part, name, time, (seconds / 60).toFixed(3), status];
      try { appendFileSync(env.GITHUB_STEP_SUMMARY, '| ' + row.join(' | ') + ' |\n'); }
      catch (error) { console.warn('Could not append module timings: ' + error.message); }
    }
  }
}

function gate(path) {
  const count = sarif.read(path).results.length;
  console.log('SARIF findings: ' + count);
  if (count) throw new Error('Findings in ' + path);
}

function pinnedImage(image) {
  try {
    const manifest = execFileSync('docker', ['buildx', 'imagetools', 'inspect', image],
      {encoding: 'utf8', timeout: 15000, stdio: ['ignore', 'pipe', 'pipe']});
    const digest = /^Digest:\s+(sha256:[a-f0-9]{64})\s*$/m.exec(manifest)?.[1];
    return digest && image + '@' + digest;
  } catch {
    return undefined;
  }
}

function analyze(root, scope, run, env = process.env, evidence) {
  const {solution, codeql} = scope;
  const out = resolve(root, scope.output);
  const image = configure(root, scope);
  mkdirSync(out, {recursive: true});
  const pinned = evidence && env.GITHUB_ACTIONS === 'true' ? pinnedImage(image) : undefined;
  const file = join(out, 'qodana.sarif.json');
  function scanSource() {
    // Test analysis can overwrite the shared config before a post-build audit.
    configure(root, scope);
    rmSync(file, {force: true});
    // An explicit empty baseline prevents a cloud baseline from hiding findings.
    writeFileSync(join(root, baselinePath), JSON.stringify({version: '2.1.0',
      runs: [{tool: {driver: {name: 'QDNET'}}, results: []}]}));
    const scan = ['docker', 'run', '--rm', '-v', root + ':/data/project', '-v', out + ':/data/results',
      '-e', 'QODANA_TOKEN', pinned || image, '--config', configPath, '--baseline', '/data/project/' + baselinePath,
      '--results-dir', '/data/results'];
    try {
      try { run(...scan); }
      catch (error) {
        if (error.status !== 125 || env.GITHUB_ACTIONS !== 'true') throw error;
        temporary('qodana-pull-', dir => run('docker', '--config', dir, 'pull', pinned || image));
        run(...scan);
      }
    } finally {
      if (env.GITHUB_ACTIONS === 'true') run('sudo', 'chown', '-R', process.getuid() + ':' + process.getgid(), root, out);
    }
    gate(file);
  }
  stage(scope, 'Qodana', () => {
    if (!evidence) return scanSource();
    evidence.scanQodana(pinned, join(root, configPath), file, scanSource);
    gate(file);
  }, env);
  temporary('bookproof-codeql-', dir => {
    const database = join(dir, 'db');
    stage(scope, 'CodeQL traced build', () => run(codeql, 'database', 'create', database,
      '--language=csharp', '--source-root=' + root, '--command=dotnet build ' + solution + ' -c Release -m:1 -t:Rebuild'), env);
    stage(scope, 'CodeQL analysis', () => {
      const file = join(out, 'codeql.sarif');
      run(codeql, 'database', 'analyze', database, 'codeql/csharp-queries', '--format=sarif-latest', '--output=' + file, '--threads=2');
      gate(file);
    }, env);
  });
}

module.exports = {inputs, config, configure, pinnedImage, downstream, fixtures, analyze, stage, gate};
if (require.main === module) {
  const options = Object.fromEntries(['solution', 'owner', 'part', 'output', 'codeql'].map(key => [key, {type: 'string'}]));
  const {values} = parseArgs({options});
  analyze(process.cwd(), values, (tool, ...args) => execFileSync(tool, args, {stdio: 'inherit'}));
}
