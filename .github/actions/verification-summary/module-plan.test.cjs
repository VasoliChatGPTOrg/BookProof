'use strict';

const assert = require('node:assert/strict');
const {test} = require('node:test');
const {execFileSync} = require('node:child_process');
const {plan, selector, snapshot, outputs, digest} = require('../../../scripts/module-plan.cjs');

// #665. Exact paths, directories, globs and gitlinks must not pull sibling packages into the version.
test('selection preserves project boundaries and pinned dependencies', () => {
  const paths = ['src/A/X.cs', 'src/A/Parts/Y.cs', 'src/A.Tests/Z.cs', 'Directory.Build.props', 'LICENSE'];
  const files = Object.fromEntries(paths.map(path => [path, ['100644', 'a']]));
  files['external/Engine'] = ['160000', 'b'];
  const select = selector(files);
  const patterns = ['src/A', 'Directory.Build.*', 'external/Engine/src', 'LICENSE'];
  const expected = Object.keys(files).filter(path => path !== 'src/A.Tests/Z.cs').sort();
  assert.deepEqual(Object.keys(select(patterns)), expected);
  assert.deepEqual(Object.keys(select(patterns.reverse())), expected);
  assert.deepEqual(Object.keys(select(['src/A/?.cs'])), ['src/A/X.cs']);
  assert.deepEqual(select(['src/Missing']), {});
  assert.deepEqual(Object.keys(select(['src/A.Tests/'])), ['src/A.Tests/Z.cs']);
});

// #670. Only the formatter runs inside each package job. Metrics and catalog reports run separately.
test('formatter and cleanup policy invalidate packages independently of reporting tools', () => {
  const project = 'src/A/A.csproj';
  const tests = [{project: 'tests/A/T.csproj', kind: 'test'}];
  const modules = [{id: 'BookProof.Module.A', version: '1.0.0', project, tests}];
  const files = {[project]: ['100644', 'a'], [tests[0].project]: ['100644', 'b']};
  const key = () => plan({schema: 1, modules}, files).modules[0].fingerprint;
  const initial = key();
  files['tools/BookProof.CodeMetrics/CommandMatrix.cs'] = ['100644', 'changed'];
  files['tools/BookProof.CodeMetrics/CloneCheck.cs'] = ['100644', 'changed'];
  assert.equal(key(), initial);
  for (const name of ['BookProof.CodeStyle.csproj', 'CodeStyle.cs', 'cleanup.json']) {
    const path = 'tools/BookProof.CodeStyle/' + name;
    files[path] = ['100644', 'first'];
    const before = key();
    files[path] = ['100644', 'second'];
    assert.notEqual(key(), before, name);
  }
});

// #667. The native test matrix carries only the checkout inputs of the package under test.
test('macOS jobs receive their own fixtures and deterministic keys', () => {
  const current = snapshot(process.cwd());
  const native = outputs(current).macos_module_matrix;
  const fixtures = Object.fromEntries(native.map(entry => [entry.module, entry.submodules]));
  assert.deepEqual(fixtures['BookProof.Module.Core'], []);
  assert.deepEqual(fixtures['BookProof.Module.Print'], ['external/PeachPDF']);
  assert.equal(new Set(native.map(entry => entry.key)).size, native.length);
  const empty = outputs(plan({schema: 1, modules: []}, {}));
  assert.equal(empty.has_modules, false);
  assert.equal(empty.solution, 'BookProof.slnx');
});

// #666. The command line and GitHub preparation must produce the same composition.
test('planning the index is deterministic and invalid graphs are rejected', () => {
  const files = {'src/A/A.csproj': ['100644', 'a'], 'tests/A/T.csproj': ['100644', 'b']};
  const entry = {id: 'BookProof.Module.A', version: '1.0.0', project: 'src/A/A.csproj',
    tests: [{project: 'tests/A/T.csproj', kind: 'test'}]};
  const registry = {schema: 1, modules: [entry]};
  const raw = execFileSync(process.execPath, ["scripts/module-plan.cjs"]);
  assert.deepEqual(JSON.parse(raw), snapshot(process.cwd()));
  assert.throws(() => plan({...registry, modules: [{...entry, dependencies: [entry.id]}]}, files), /Cycle/);
  assert.throws(() => plan({...registry, modules: [{...entry, inputs: ['../files']}]}, files), /Unsafe/);
  assert.throws(() => plan({...registry, modules: [{...entry, project: 'tests/A/T.csproj'}]}, files), /Overlapping/);
  assert.equal(digest({z: 0, a: 'č'}), digest({a: 'č', z: 0}));
});

// #667. Reject shared and non-project test hosts before producing a matrix.
test('package tests cannot be borrowed from another package or integration', () => {
  const a = {id: 'BookProof.Module.A', version: '1.0.0', project: 'src/A/A.csproj',
    tests: [{project: 'tests/A/Tests.csproj', kind: 'test'}]};
  const b = {...a, id: 'BookProof.Module.B', project: 'src/B/B.csproj'};
  const files = Object.fromEntries([a.project, b.project, a.tests[0].project, 'tests/B/input.txt',
    'tests/BookProof.App.Tests/BookProof.App.Tests.csproj'].map(path => [path, ['100644', 'a']]));
  assert.throws(() => plan({schema: 1, modules: [a, b]}, files), /Overlapping/);
  for (const project of ['tests/B/input.txt', 'tests/BookProof.App.Tests/BookProof.App.Tests.csproj']) {
    assert.throws(() => plan({schema: 1, modules: [{...b, tests: [{project, kind: 'test'}]}]}, files), /Invalid or shared/);
  }
  assert.throws(() => plan({schema: 1, modules: [{...a, dependencies: [b.id]}]}, files), /unknown module/);
});

// #667. Normalize explicit shared input roots for both kinds of host, including nested submodule inputs.
test('contract fixtures invalidate only their own contract, package fixtures propagate to consumers', () => {
  const module = {id: 'BookProof.Module.A', project: 'src/A/Source.csproj', version: '1.0.0',
    tests: [{project: 'tests/A/Checks.csproj', kind: 'test'}], inputs: ['./shared/A', 'external/Renderer/src']};
  const contract = {id: 'contract', project: 'tests/C/C.csproj', dependencies: [module.id], kind: 'test', inputs: ['./shared/C']};
  const files = Object.fromEntries([module.project, module.tests[0].project, contract.project].map(path => [path, ['100644', 'a']]));
  const build = extra => plan({schema: 1, modules: [module], contracts: [contract]}, {...files, ...extra});
  const initial = build({});
  const edit = build({'shared/C/input': ['100644', 'c']});
  assert.equal(edit.key, initial.key);
  assert.notEqual(edit.contracts[0].key, initial.contracts[0].key);
  assert.notEqual(build({'shared/A/input': ['100644', 'a']}).key, initial.key);
  assert.deepEqual(build({'external/Renderer': ['160000', 'r']}).modules[0].submodules, ['external/Renderer']);
  contract.inputs = ['../secrets'];
  assert.throws(() => build({}), /Unsafe/);
});

// #670. Editing private tests invalidates their receipt without changing dependent package versions.
test('private test edits preserve the binary dependency graph', () => {
  const modules = ['A', 'B'].map(name => ({id: 'BookProof.Module.' + name, version: '1.0.0',
    project: 'src/' + name + '/Library.csproj', tests: [{project: 'tests/' + name + '/Test.csproj', kind: 'test'}]}));
  modules[1].dependencies = [modules[0].id];
  const files = Object.fromEntries(modules.flatMap(m => [m.project, m.tests[0].project]).map(file => [file, ['100644', 'a']]));
  const snapshot = () => plan({schema: 1, modules}, files).modules;
  const [original, downstream] = snapshot();
  files['tests/A/Case.cs'] = ['100644', 'changed'];
  const [edited, consumer] = snapshot();
  assert.notEqual(edited.fingerprint, original.fingerprint);
  assert.equal(edited.version, original.version);
  assert.deepEqual(consumer, downstream);
  files['src/A/Impl.cs'] = ['100644', 'changed'];
  assert.notEqual(snapshot()[1].version, downstream.version);
});

// #643 and #671. Editing and review engines must not invalidate the read-only edition.
test('reader packages and the reading contract survive style and review engine changes', () => {
  const registry = require('../../../build/modules.json');
  const projects = registry.modules.flatMap(entry => [entry, ...entry.tests]).concat(registry.contracts);
  const files = Object.fromEntries(projects.map(entry => [entry.project, ['100644', 'original']]));
  const initial = plan(registry, files);
  const reader = result => result.contracts.find(entry => entry.id === 'reading-edition').key;
  const fingerprint = (result, name) => result.modules.find(entry => entry.id === 'BookProof.Module.' + name).fingerprint;
  for (const engine of ['StyleEngine', 'ReviewEngine']) {
    const project = registry.modules.find(entry => entry.id === 'BookProof.Module.' + engine).project;
    const changed = plan(registry, {...files, [project]: ['100644', 'edited']});
    assert.notEqual(fingerprint(changed, engine), fingerprint(initial, engine));
    for (const name of ['DocumentSurfaces', 'EditorSurfaces', 'Reading', 'Workspaces.Reading']) {
      assert.equal(fingerprint(changed, name), fingerprint(initial, name), engine + ' invalidated ' + name);
    }
    assert.equal(reader(changed), reader(initial), engine);
  }
});

// #703, run 2498. The indexer refactor is compatible only for the reviewed files.
// Never transfer a cache hit to a changed verifier or substitute application inputs.
test('indexer compatibility is bounded to exact tool inputs', () => {
  const {policyInputs} = require('../../../scripts/module-plan.cjs');
  const policy = require('../../../build/indexer-compatibility.json');
  const files = Object.fromEntries(Object.entries(policy).map(([path, entry]) => [path, ['100644', entry.blob]]));
  const source = 'src/BookProof.Core/Book.cs';
  files[source] = ['100644', 'a'.repeat(40)];
  const mapped = policyInputs(files, policy);
  assert.deepEqual(mapped[source], files[source]);
  for (const [path, entry] of Object.entries(policy)) {
    assert.equal(mapped[path.replace('ModuleBuild/', 'ModuleBuild/Analysis/')][1], entry.previous);
    const edit = {...files, [path]: ['100644', 'changed']};
    assert.deepEqual(policyInputs(edit, policy), edit);
  }
  assert.deepEqual(policyInputs(files, {...policy, [source]: {blob: files[source][1], previous: 'b'.repeat(40)}}), files);
});
