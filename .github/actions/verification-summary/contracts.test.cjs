'use strict';

const {test} = require('node:test');
const assert = require('node:assert/strict');
const {evidenceKey, nativeKey, checkoutFixtures} = require('./contracts.cjs');

// #667. The old contract receipt covered all tested packages, including indirect dependencies.
test('contract cache follows source and direct and indirect package bytes only', () => {
  const contract = {dependencies: ['a'], key: 'source'};
  const modules = [
    {id: 'A', sha256: 'first', tested_dependencies: {B: 'second', C: 'third'}},
    {id: 'D', sha256: 'other', tested_dependencies: {}}
  ];
  const key = () => evidenceKey(contract, modules);
  const initial = key();
  modules[1].sha256 = 'unrelated';
  modules[0].tested_dependencies = {C: 'third', B: 'second'};
  assert.equal(key(), initial);
  modules[0].tested_dependencies.B = 'updated';
  assert.notEqual(key(), initial);
  modules[0].tested_dependencies.B = 'second';
  modules[0].sha256 = 'updated';
  assert.notEqual(key(), initial);
  modules[0].sha256 = 'first';
  contract.key = 'updated';
  assert.notEqual(key(), initial);
  assert.throws(() => evidenceKey(contract, []), /Missing contract package/);
});

// #667. A contract without external fixtures must never fetch all submodules.
test('only the declared fixture paths are passed to git', async () => {
  const calls = [];
  const exec = {exec: (...args) => calls.push(args)};
  await checkoutFixtures(exec, []);
  await checkoutFixtures(exec, ['external/Fixtures']);
  assert.deepEqual(calls, [['git', ['submodule', 'update', '--init', '--recursive', '--', 'external/Fixtures']]]);
});

// #667. Native tests can reuse the previous canonical package-set keys after the runner migration.
test('native keys match the sorted package map and follow indirect changes', () => {
  const modules = [{id: 'B', sha256: 'second', tested_dependencies: {C: 'third', A: 'first'}}];
  const expected = require('node:crypto').createHash('sha256').update('{"A":"first","B":"second","C":"third"}').digest('hex');
  assert.equal(nativeKey('b', modules), expected);
  modules[0].tested_dependencies.C = 'new';
  assert.notEqual(nativeKey('B', modules), expected);
  assert.throws(() => nativeKey('missing', modules), /Missing contract package/);
});

// #665, #675. A prior native job writes an empty pass marker only after dotnet test succeeds.
test('native planning requires the exact main marker for the runner image, project and tested package closure', async () => {
  const {nativePlan, nativeReceipt} = require('./contracts.cjs');
  const modules = [{id: 'A', sha256: 'a', tested_dependencies: {B: 'b'}}, {id: 'B', sha256: 'b', tested_dependencies: {}}];
  const matrix = [{module: 'A', key: 'test-a'}, {module: 'B', key: 'test-b'}];
  const image = 'macOS-ARM64-123';
  const key = nativeReceipt(image, matrix[0], modules);
  assert.equal(key, 'module-native-tests-v2-' + image + '-' + nativeKey('A', modules) + '-test-a');
  const marker = {key, ref: 'refs/heads/main', size_in_bytes: 190};
  const run = (entry = marker, host = image, tests = matrix) =>
    nativePlan(tests, modules, host, async () => [entry]);
  assert.deepEqual(await run(), [matrix[1]]);
  for (const change of [{ref: 'refs/pull/2/merge'}, {size_in_bytes: 0}, {key: key + '-other'}]) {
    assert.deepEqual(await run({...marker, ...change}), matrix);
  }
  assert.deepEqual(await run(marker, 'macOS-ARM64-124'), matrix);
  const changed = [{...matrix[0], key: 'edited'}];
  assert.deepEqual(await run(marker, image, changed), changed);
  modules[0].tested_dependencies.B = 'new';
  assert.deepEqual(await run(), matrix);
  modules[0].sha256 = 'other';
  modules[0].tested_dependencies.B = 'b';
  assert.deepEqual(await run(), matrix);
});

// #665, run 2450. Missing cache access is a cold run. A broken lock cannot authorize a skipped test.
test('native planning keeps every miss, supports full rebuild and fails closed on invalid module inputs', async () => {
  const {nativePlan, nativeReceipt} = require('./contracts.cjs');
  const matrix = [{module: 'A', key: 'a'}];
  const modules = [{id: 'A', sha256: 'a', tested_dependencies: {}}];
  const list = async () => [{key: nativeReceipt('image', matrix[0], modules), ref: 'refs/heads/main', size_in_bytes: 1}];
  assert.deepEqual(await nativePlan(matrix, modules, 'image', list), []);
  assert.deepEqual(await nativePlan(matrix, modules, 'image', null), matrix);
  assert.deepEqual(await nativePlan(matrix, modules, 'image', async () => { throw Error('offline'); }), matrix);
  await assert.rejects(nativePlan(matrix, [], 'image', list), /Missing contract package/);
  await assert.rejects(nativePlan([], modules, 'image', list), /empty/i);
});

// #675. Only Reading needs to replace older TRX-only cache entries.
test('Reading composition evidence has a separate cache key from legacy contract results', () => {
  const contract = {key: 'unchanged', dependencies: []};
  const original = evidenceKey(contract, []);
  assert.equal(evidenceKey({...contract, id: 'document-design'}, []), original);
  assert.notEqual(evidenceKey({...contract, id: 'reading-edition'}, []), original);
});

// #675. A cold run previously requested 44 hosted runners. A partial rerun must never lose a suite.
test('macOS batches preserve every miss, individual inputs and up to three parallel lanes', () => {
  const {nativeBatches} = require('./contracts.cjs');
  for (const [size, expected] of [[0, 0], [1, 1], [2, 2], [3, 3], [4, 3], [7, 3], [12, 3], [13, 4], [44, 11], [45, 12]]) {
    const pending = Array.from({length: size}, (_, i) => ({module: 'BookProof.Module.M' + i, key: 'k' + i}));
    const batches = nativeBatches(pending);
    assert.equal(batches.length, expected);
    const scheduled = batches.flatMap(batch => batch.suites);
    assert.equal(scheduled.length, size);
    for (const suite of pending) assert.ok(scheduled.includes(suite));
    for (const {label, suites} of batches) {
      assert.ok(suites.length >= 1 && suites.length <= 4);
      assert.equal(label, suites.map(s => s.module.split('.').at(-1)).join(', '));
    }
  }
});
