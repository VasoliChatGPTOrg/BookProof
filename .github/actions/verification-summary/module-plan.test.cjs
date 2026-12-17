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

// #666. The remaining worker and GitHub preparation must produce the same composition.
test('planning the same index through stdin is deterministic', () => {
  const files = {'src/A/A.csproj': ['100644', 'a'], 'tests/A/T.csproj': ['100644', 'b']};
  const entry = {id: 'BookProof.Module.A', version: '1.0.0', project: 'src/A/A.csproj',
    tests: [{project: 'tests/A/T.csproj', kind: 'test'}]};
  const registry = {schema: 1, modules: [entry]};
  const raw = execFileSync(process.execPath, ['scripts/module-plan.cjs', '--stdin'], {input: JSON.stringify({registry, files})});
  assert.deepEqual(JSON.parse(raw), plan(registry, files));
  assert.throws(() => plan({...registry, modules: [{...entry, dependencies: [entry.id]}]}, files), /Cycle/);
  assert.throws(() => plan({...registry, modules: [{...entry, inputs: ['../files']}]}, files), /Unsafe/);
  assert.throws(() => plan({...registry, modules: [{...entry, project: 'tests/A/T.csproj'}]}, files), /Overlapping/);
  assert.equal(digest({z: 0, a: 'č'}), digest({a: 'č', z: 0}));
});
