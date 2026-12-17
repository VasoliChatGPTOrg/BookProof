'use strict';

const assert = require('node:assert/strict');
const {readFileSync} = require('node:fs');
const {test} = require('node:test');
const {jobs, schedule, update} = require('../../../scripts/module-matrix.cjs');
const {modules} = require('../../../build/modules.json');

// MOD-23 (#666). The checked-in workflow must expose each package exactly once with only direct producers as prerequisites.
test('the module matrix matches the registry and the checked-in workflow', () => {
  const workflow = readFileSync('.github/workflows/build.yml', 'utf8');
  assert.equal(update(workflow, modules), workflow, 'Run node scripts/module-matrix.cjs --write');
  const graph = jobs(modules);
  const members = new Map(graph.map(job => [job.name, job.members]));
  assert.deepEqual(graph.flatMap(job => job.members).sort(), modules.map(item => item.id).sort());
  for (const job of graph) {
    const upstream = job.needs.flatMap(name => members.get(name)).sort();
    for (const member of job.members) {
      const entry = modules.find(item => item.id === member);
      assert.deepEqual(upstream, [...(entry.dependencies ?? [])].sort());
    }
  }
});

// #666. A diamond fetches each upstream package once. A producer never waits for a sibling leaf.
test('only matching leaves share a matrix, with transitive artifact filters', () => {
  const entry = (id, ...parents) => ({id: 'BookProof.Module.' + id, dependencies: parents.map(name => 'BookProof.Module.' + name)});
  const graph = jobs([entry('A'), entry('B', 'A'), entry('C', 'A'), entry('D', 'C', 'B'), entry('E', 'B', 'C'), entry('F', 'A')]);
  assert.equal(graph.length, 5);
  assert.deepEqual(graph[3].upstream, ['BookProof.Module.A', 'BookProof.Module.B', 'BookProof.Module.C']);
  assert.deepEqual(graph[3].members, ['BookProof.Module.D', 'BookProof.Module.E']);
  assert.deepEqual(jobs([]), []);
  assert.throws(() => jobs([entry('A', 'B')]), /Unknown/);
  assert.throws(() => jobs([entry('A', 'B'), entry('B', 'A')]), /Cycle/);
  assert.throws(() => jobs([entry('A'), entry('a')]), /duplicate/);
});

// #666. Regeneration must preserve adjacent jobs and avoid replacing an ambiguous section.
test('only the marked section is replaced', () => {
  const old = 'before\r\n  # Generated module jobs (old).\r\n  # End generated module jobs.\r\nafter';
  const next = update(old, modules);
  assert.ok(next.startsWith('before\r\n'));
  assert.ok(next.endsWith('\r\nafter'));
  assert.ok(next.includes('fail-fast: false'));
  assert.equal(update(next, modules), next);
  assert.throws(() => update(old + old, modules), /one generated/);
  assert.throws(() => update('', modules), /one generated/);
});

// #670. A Core-only test change schedules exactly one worker across the full registry.
test('verified archives shrink the real module matrix', () => {
  const ready = Object.fromEntries(modules.map(m => [m.id, 'verified']));
  assert.deepEqual(schedule(modules, ready).waves, []);
  const core = 'BookProof.Module.Core';
  ready[core] = 'retest';
  const one = schedule(modules, ready);
  assert.deepEqual(one.waves, [[{module: core, pattern: 'module-package-VerifiedBase'}]]);
  assert.equal(one.cached.length, modules.length - 1);
  const cold = schedule(modules);
  const seen = new Set();
  for (const wave of cold.waves) {
    for (const {module} of wave) {
      for (const parent of modules.find(m => m.id === module).dependencies ?? []) assert.ok(seen.has(parent));
    }
    for (const {module} of wave) seen.add(module);
  }
  assert.equal(seen.size, modules.length);
});
