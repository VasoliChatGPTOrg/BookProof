'use strict';

const {test} = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const {join} = require('node:path');
const {tmpdir} = require('node:os');
const {snapshot, changes, record, readBaseline} = require('./impact.cjs');

const sha = 'a'.repeat(40);
const entry = (id, dependencies = []) => ({id, version: '1', project: 'src/' + id + '/app.csproj',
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
    roots: ['Domain'], downstream: ['A', 'B', 'Final'], contracts: ['a'], unchanged: 0, removed: [], integration: true});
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
  assert.deepEqual(readBaseline(file), previous);
});
