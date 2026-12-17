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
