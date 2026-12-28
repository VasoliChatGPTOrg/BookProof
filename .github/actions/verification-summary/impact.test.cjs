'use strict';

const {test} = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const {join} = require('node:path');
const {tmpdir} = require('node:os');
const {snapshot, changes, affectedProducts, record, readBaseline} = require('./impact.cjs');

const sha = 'a'.repeat(40);
const entry = (id, dependencies = []) => ({id, version: '1', fingerprint: 'tested', project: 'src/' + id + '/app.csproj',
  tests: [{project: 'tests/' + id + '/test.csproj'}], resolved_dependencies: Object.fromEntries(dependencies.map(d => [d, '1']))});
const plan = {modules: [entry('Domain'), entry('A', ['Domain']), entry('B', ['Domain']), entry('Final', ['A', 'B'])],
  contracts: [{id: 'a', key: 'before', project: 'tests/Contract/Contract.csproj'}]};
const index = file => '100644 ' + sha + ' 0\t' + file + '\0';
const previous = snapshot(plan, sha, index('src/B/Old.cs'));

// #665. Upstream edits and a simultaneous rename can reach the same consumer twice.
test('a shared descendant appears only once across a whole batch', () => {
  const next = {...plan, modules: plan.modules.map(m => ({...m, version: '2'})),
    contracts: [{...plan.contracts[0], key: 'after'}]};
  assert.deepEqual(changes(next, snapshot(next, sha, index('src/B/New.cs')), previous), {
    roots: ['Domain'], retests: [], downstream: ['A', 'B', 'Final'], contracts: ['a'], unchanged: 0, removed: [], integration: true});
});

// #665. The planner supplies the hashes. A contract alone cannot invalidate the product.
test('a deleted leaf and an isolated contract affect different scopes', () => {
  const current = snapshot(plan, sha, '');
  current.versions.B = current.versions.Final = '2';
  const result = changes(plan, current, previous);
  assert.deepEqual(result.roots, ['B']);
  assert.deepEqual(result.downstream, ['Final']);
  assert.deepEqual(result.contracts, []);
  const contract = snapshot(plan, sha, index('tests/Contract/Case.cs'));
  contract.contracts.a = 'after';
  assert.deepEqual(changes(plan, contract, previous).contracts, ['a']);
  assert.equal(changes(plan, contract, previous).integration, false);
});

// #665, #670. Editing Core tests must not report a product change or rebuild consumers.
test('test-only inputs are visible separately from package and contract changes', () => {
  const next = snapshot(plan, sha, index('tests/Domain/New.cs'));
  next.fingerprints.Domain = 'new tests';
  const result = changes(plan, next, previous);
  assert.deepEqual(result.retests, ['Domain']);
  assert.equal(result.unchanged, plan.modules.length);
  assert.equal(result.integration, false);
  assert.deepEqual(result.contracts, []);
  assert.deepEqual(changes(plan, next, {...previous, fingerprints: undefined}).retests, []);
  next.versions.Domain = '2';
  assert.deepEqual(changes(plan, next, previous).retests, []);
});

// #665. Unknown paths affect integration even when package versions are unchanged.
test('only documentation and owned trees are ignored in the host digest', () => {
  for (const file of ['docs/readme.md', 'tests/B/Check.cs', 'src/A/File.cs'])
    assert.equal(snapshot(plan, sha, index(file)).integration, previous.integration);
  for (const file of ['docs/config.json', 'src/AB/File.cs', 'new-input.conf'])
    assert.notEqual(snapshot(plan, sha, index(file)).integration, previous.integration);
  assert.throws(() => snapshot(plan, sha, '100644 abc 1\tconflicted\0'), /unmerged/);
  assert.equal(changes(plan, previous, {}).unchanged, 0);
  assert.deepEqual(changes(plan, previous, {...previous, versions: {...previous.versions, retired: '1'}}).removed, ['retired']);
});

// #665. Cache writes require the complete, same-commit verified set.
test('malformed cache entries cannot replace a verified composition', t => {
  const dir = fs.mkdtempSync(join(tmpdir(), 'bookproof-plan-'));
  t.after(() => fs.rmSync(dir, {recursive: true, force: true}));
  const file = join(dir, 'baseline.json');
  assert.deepEqual(readBaseline(file), {});
  for (const content of ['{', 'null', '{"schema":1}', JSON.stringify({...previous, commit: 'bad'})]) {
    fs.writeFileSync(file, content);
    assert.deepEqual(readBaseline(file), {});
  }
  const lock = {schema: 1, modules: plan.modules};
  record(previous, lock, sha, file);
  assert.throws(() => record(previous, lock, 'b'.repeat(40), file), /stale/);
  assert.throws(() => record(previous, {...lock, modules: lock.modules.slice(1)}, sha, file), /Incomplete/);
  assert.throws(() => record(previous, {...lock, modules: [...lock.modules, lock.modules[0]]}, sha, file), /Incomplete/);
  assert.throws(() => record(previous, {...lock, modules: lock.modules.map(m => ({...m, version: '2'}))}, sha, file), /Incomplete/);
  const stale = lock.modules.map(m => ({...m, fingerprint: 'old tests'}));
  assert.throws(() => record(previous, {...lock, modules: stale}, sha, file), /stale/);
  assert.deepEqual(readBaseline(file), previous);
});

// #665 and #675. Use the same edition membership as the package manifest checks.
test('package changes reach only products that ship the changed module or a changed dependent', () => {
  const registry = require('../../../build/modules.json');
  const impact = (roots, downstream = []) => affectedProducts({roots, downstream, removed: []}, false, registry);
  const desktop = 'BookProof.Module.Zotero.Desktop';
  assert.deepEqual(impact([desktop]), ['Desktop']);
  assert.deepEqual(impact([desktop], ['BookProof.Module.Print']), ['Desktop', 'Browser']);
  assert.deepEqual(impact(['BookProof.Module.Review']), ['Desktop', 'Browser', 'Android', 'iOS']);
  assert.deepEqual(impact(['BookProof.Module.Core']), ['Desktop', 'Browser', 'Android', 'iOS', 'Reading.Contracts']);
  assert.deepEqual(impact([]), []);
});

// #665. Without trustworthy package membership the comparison must conservatively cover all heads.
test('host changes, removals, generators and unknown packages retain full impact', () => {
  const registry = require('../../../build/modules.json');
  const all = ['Desktop', 'Browser', 'Android', 'iOS', 'Reading.Contracts'];
  const unchanged = {roots: [], downstream: [], removed: []};
  assert.deepEqual(affectedProducts(unchanged, true, registry), all);
  assert.deepEqual(affectedProducts({...unchanged, removed: ['old']}, false, registry), all);
  for (const id of ['BookProof.Module.Generators', 'unknown']) {
    assert.deepEqual(affectedProducts({...unchanged, roots: [id]}, false, registry), all);
  }
});

// #703. An upstream edit must not hide local changes in the same batch.
test('mixed edits separate local changes from consumers with unchanged local inputs', () => {
  const base = {...plan, modules: plan.modules.map(m => ({...m, local: 'a'.repeat(64)}))};
  const next = {...base, modules: base.modules.map(m => ({...m, version: '2',
    local: ['Domain', 'A'].includes(m.id) ? 'b'.repeat(64) : m.local}))};
  const current = snapshot(next, sha, '');
  const result = changes(next, current, snapshot(base, sha, ''));
  assert.deepEqual(result.roots, ['A', 'Domain']);
  assert.deepEqual(result.downstream, ['B', 'Final']);
  assert.deepEqual(changes(next, current, previous).downstream, ['A', 'B', 'Final']);
});
