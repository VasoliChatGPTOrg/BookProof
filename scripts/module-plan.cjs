'use strict';

// #665, #666. One immutable Git snapshot drives planning, package reuse and cleanup publication.
const {execFileSync} = require('node:child_process');
const {createHash} = require('node:crypto');
const {readFileSync, writeFileSync} = require('node:fs');
const {join, posix} = require('node:path');

const registryPath = 'build/modules.json';
const packageDocuments = ['build/module-package/README.md', 'LICENSE', 'THIRD-PARTY-NOTICES.md'];
const globalInputs = ['global.json', '.editorconfig', 'Directory.Build.*', 'Directory.Packages.props',
  'NuGet.Config', 'nuget.config', 'scripts/module-plan.cjs', 'scripts/semantic-impact.cjs',
  '.github/actions/verification-summary/sarif.cjs', '.github/actions/verification-summary/action.yml',
  'BookProof.slnx.DotSettings', '.github/workflows/module.yml', 'scripts/module-worker.cjs',
  'scripts/cleanup.cjs', 'tools/BookProof.CodeStyle', 'tools/BookProof.ModuleBuild', 'scripts/scoped-quality.cjs',
  'qodana.yaml', '.github/workflows/qodana.yml', ...packageDocuments];
const integration = new Set(['BookProof.Tests', 'BookProof.App.Tests', 'BookProof.SingleView.Tests']
  .map(name => 'tests/' + name + '/' + name + '.csproj'));

function canonical(value) {
  if (Array.isArray(value)) return '[' + value.map(canonical).join(',') + ']';
  if (value !== null && typeof value === 'object') {
    return '{' + Object.keys(value).sort().map(key => canonical(key) + ':' + canonical(value[key])).join(',') + '}';
  }
  return JSON.stringify(value).replace(/[^ -~]/g, ch => '\\u' + ch.charCodeAt(0).toString(16).padStart(4, '0'));
}

const digest = value => createHash('sha256').update(canonical(value)).digest('hex');
const pins = files => Object.keys(files).filter(path => files[path][0] === '160000').sort();

function safe(path) {
  if (typeof path !== 'string' || !path || posix.isAbsolute(path) || path.includes('\\') ||
      path.split('/').includes('..') || /[\x00-\x1f]/.test(path)) {
    throw new Error('Unsafe repository-relative path: ' + path);
  }
  return posix.normalize(path).replace(/\/$/, '');
}

function selector(files) {
  const paths = Object.keys(files);
  const links = pins(files);
  const cache = new Map();
  return patterns => {
    const selected = new Set();
    for (const pattern of patterns) {
      if (!cache.has(pattern)) {
        const prefix = pattern.replace(/\/$/, '') + '/';
        const glob = /[*?[]/.test(pattern);
        const matches = paths.filter(path => path === pattern || path.startsWith(prefix) ||
          (glob && posix.matchesGlob(path, pattern)));
        cache.set(pattern, matches.concat(links.filter(link => pattern.startsWith(link + '/'))));
      }
      for (const path of cache.get(pattern)) selected.add(path);
    }
    return Object.fromEntries([...selected].sort().map(path => [path, files[path]]));
  };
}

// #675. Keep the original binary key when a fixture moves from linked source to a test library.
// Only the production key uses these historical names. Test receipts always use the current paths and bytes.
function binaryEntry(entry) {
  const documents = 'tests/BookProof.Document.TestFixtures';
  if (!entry.inputs) return entry;
  const previousLinks = new Map([
    ['tests/BookProof.ReviewEngine.TestFixtures', ['ReviewEngine', 'ComparisonFixtures.cs']],
    ['tests/BookProof.SourceEditing.TestFixtures', ['SourceEditing', 'DesignSelectionHost.cs']]
  ]);
  const fixtures = 'tests/BookProof.TestFixtures';
  const linked = entry.id === 'BookProof.Module.PrintModel' ? ['DocumentFixtures.cs', 'PortableBookFixtures.cs'] : ['DocumentFixtures.cs'];
  const previous = entry.inputs.includes(fixtures) ? [] : linked.map(file => fixtures + '/' + file);
  return {...entry, inputs: entry.inputs.flatMap(path => {
    if (path === documents) return previous;
    if (!previousLinks.has(path)) return [path];
    const [owner, file] = previousLinks.get(path);
    return entry.id === 'BookProof.Module.' + owner ? [] : ['tests/BookProof.' + owner + '.Tests/' + file];
  })};
}

function plan(registry, files) {
  if (registry.schema !== 1 || !Array.isArray(registry.modules)) throw new Error('Unsupported module registry schema');
  const select = selector(files);
  const roots = [];
  const modules = new Map();
  const inspectSources = {}, qodanaSources = {};
  const visiting = new Set();
  const result = new Map();
  function claim(project, message) {
    const path = safe(project);
    if (path !== project || !path.endsWith('.csproj') || !Object.hasOwn(files, path) || integration.has(path)) {
      throw new Error(message + ': ' + project);
    }
    const root = posix.dirname(path) + '/';
    if (roots.some(other => root.startsWith(other) || other.startsWith(root))) {
      throw new Error('Overlapping project ownership: ' + root);
    }
    roots.push(root);
  }

  for (const entry of registry.modules) {
    const {id, version, project, assets = [], tests} = entry;
    if (typeof id !== 'string' || !/^BookProof\.Module\.[A-Za-z0-9][A-Za-z0-9_.-]*$/.test(id) ||
        modules.has(id.toLowerCase()) || !/^\d+\.\d+\.\d+$/.test(version)) throw new Error('Invalid or duplicate module: ' + id);
    claim(project, 'Invalid module project');
    if (!Array.isArray(assets) || assets.some(asset => asset === '.' || safe(asset) !== asset) ||
        new Set(assets).size !== assets.length) throw new Error('Invalid package assets for module ' + id);
    if (!Array.isArray(tests) || !tests.length) throw new Error('Missing package-level tests for ' + id);
    for (const test of tests) {
      if (test.kind !== 'test' || ('macos' in test && typeof test.macos !== 'boolean')) {
        throw new Error('Invalid or shared test project for ' + id);
      }
      claim(test.project, 'Invalid or shared test project for ' + id);
    }
    modules.set(id.toLowerCase(), entry);
  }

  function dependencies(entry) {
    const keys = (entry.dependencies ?? []).map(name => name.toLowerCase());
    if (new Set(keys).size !== keys.length) throw new Error('Duplicate dependencies of ' + entry.id);
    return Object.fromEntries(keys.map(key => {
      const dependency = visit(key);
      return [dependency.id, dependency.version];
    }));
  }

  function visit(key) {
    if (result.has(key)) return result.get(key);
    if (visiting.has(key) || !modules.has(key)) throw new Error('Cycle or unknown module dependency: ' + key);
    visiting.add(key);
    const entry = modules.get(key);
    const resolved = dependencies(entry);
    const inputs = (entry.inputs ?? []).map(safe);
    const shared = [posix.dirname(entry.project), ...globalInputs];
    const source = select([...shared, ...inputs, ...entry.tests.map(test => posix.dirname(test.project))]);
    const fingerprint = digest({module: entry, files: source, dependencies: resolved});
    // #670. Fixtures and the test host are consumed only by test projects.
    const production = inputs.filter(path => path !== 'build/test-host' && !path.startsWith('tests/'));
    const localInputs = {module: binaryEntry(entry), files: select([...shared, ...production])};
    // #703. Both scoped scans exclude archive text. Qodana still includes the repository scanner policy.
    // Keep explicit production inputs, missing files and unexpected file modes distinct.
    const inspectFiles = {...localInputs.files};
    const declared = select(production);
    for (const path of packageDocuments) {
      if (inspectFiles[path]?.[0] === '100644' && !Object.hasOwn(declared, path)) inspectFiles[path] = ['100644', 'archive'];
    }
    qodanaSources[entry.id] = digest({...localInputs, files: inspectFiles});
    delete inspectFiles['qodana.yaml'];
    inspectSources[entry.id] = digest({...localInputs, files: inspectFiles});
    const binary = digest({...localInputs, dependencies: resolved});
    const configuration = digest({module: localInputs.module, files: Object.fromEntries(Object.entries(localInputs.files)
      .filter(([path]) => !path.startsWith(posix.dirname(entry.project) + '/') || !path.endsWith('.cs')))});
    const item = {...entry, fingerprint, binary, configuration, local: digest(localInputs), version: entry.version + '-ci.h' + binary.slice(0, 32),
      resolved_dependencies: resolved, submodules: pins(source)};
    result.set(key, item);
    visiting.delete(key);
    return item;
  }

  for (const key of [...modules.keys()].sort()) visit(key);
  const entries = [...result.values()];
  const ids = new Set();
  const contracts = (registry.contracts ?? []).map(test => {
    if (typeof test.id !== 'string' || !/^[A-Za-z0-9_-]+$/.test(test.id) || ids.has(test.id) ||
        test.kind !== 'test' || !test.dependencies?.length) throw new Error('Invalid inter-module contract: ' + test.id);
    claim(test.project, 'Invalid contract project');
    ids.add(test.id);
    const source = select([posix.dirname(test.project), ...(test.inputs ?? []).map(safe), ...globalInputs]);
    return {...test, key: digest({test, source, dependencies: dependencies(test)}), submodules: pins(source)};
  });
  return {schema: 1, key: digest(entries), modules: entries, contracts, inspectSources, qodanaSources,
    has_prebuilt_print: entries.some(entry => entry.project === 'src/BookProof.Print/BookProof.Print.csproj')};
}

// #703, #675. Advisory impact records, indexer evidence and integration-only Qodana cache settings. This does
// not change any completed package, mandatory check or source fingerprint. An old receipt
// without the reference set still falls back to fresh work. Match the reviewed files only.
function policyInputs(files, policy) {
  const paths = ['scripts/module-plan.cjs', 'scripts/semantic-impact.cjs', 'tools/BookProof.ModuleBuild/CompilerIndex.cs',
    'tools/BookProof.ModuleBuild/BindingSurface.cs', '.github/workflows/qodana.yml', 'scripts/module-worker.cjs',
    'tools/BookProof.ModuleBuild/PackageStore.Worker.cs'];
  // Replay earlier plans whose lookup used only the module name.
  if (policy?.['.github/workflows/module.yml']) paths.push('.github/workflows/module.yml');
  if (!policy || Object.keys(policy).length !== paths.length || paths.some(path =>
    !policy[path] || files[path]?.[0] !== '100644' || files[path][1] !== policy[path].blob ||
    !/^[a-f0-9]{40}$/.test(policy[path].previous))) return files;
  return {...files, ...Object.fromEntries(paths.map(path => [path, ['100644', policy[path].previous]]))};
}

function snapshot(root, revision) {
  const git = (...args) => execFileSync('git', args, {cwd: root, encoding: 'utf8', maxBuffer: 64 * 1024 * 1024});
  const records = revision ? git('ls-tree', '-rz', '--full-tree', revision) : git('ls-files', '-s', '-z');
  const files = Object.create(null);
  for (const record of records.split('\0')) {
    if (!record) continue;
    const tab = record.indexOf('\t');
    const [mode, second, third] = record.slice(0, tab).split(' ');
    if (tab < 0 || (!revision && third !== '0')) throw new Error('Invalid or unmerged Git entry: ' + record);
    files[record.slice(tab + 1)] = [mode, revision ? third : second];
  }
  const registry = JSON.parse(revision ? git('show', revision + ':' + registryPath) : readFileSync(join(root, registryPath), 'utf8'));
  const compatibility = 'build/indexer-compatibility.json';
  const policy = files[compatibility] && JSON.parse(revision ? git('show', revision + ':' + compatibility) :
    readFileSync(join(root, compatibility), 'utf8'));
  return plan(registry, policyInputs(files, policy));
}

function outputs(composition) {
  const {modules, contracts, key, has_prebuilt_print} = composition;
  const native = modules.flatMap(entry => entry.tests.filter(test => test.macos).map(({project}) =>
    ({module: entry.id, project, submodules: entry.submodules, key: digest({module: entry.fingerprint, project})})));
  return {key, has_prebuilt_print, has_modules: modules.length > 0, has_macos_module_tests: native.length > 0,
    macos_module_matrix: native, has_contract_tests: contracts.length > 0, contract_matrix: contracts,
    solution: modules.length ? '.bookproof/modules/BookProof.Integrated.slnx' : 'BookProof.slnx'};
}

function prepare(core) {
  const composition = snapshot(process.cwd());
  writeFileSync(join(process.env.RUNNER_TEMP, 'module-plan.json'), JSON.stringify(composition));
  for (const [name, value] of Object.entries(outputs(composition))) core.setOutput(name, value);
}

module.exports = {policyInputs, plan, snapshot, outputs, prepare, selector, digest};
if (require.main === module) console.log(JSON.stringify(snapshot(process.cwd())));
