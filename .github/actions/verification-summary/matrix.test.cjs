'use strict';

const assert = require('node:assert/strict');
const {readFileSync} = require('node:fs');
const {test} = require('node:test');
const {jobs, schedule, update, availableWorkers, recover} = require('../../../scripts/module-matrix.cjs');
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

// #666. A failed sibling must not suppress an independent consumer in the next matrix.
test('partial waves retain every independent consumer and require all upstream receipts', () => {
  const cold = schedule(modules);
  for (const failed of modules) {
    const published = [];
    const blocked = new Set([failed.id]);
    for (const wave of cold.waves) {
      const ready = availableWorkers(wave, published);
      for (const worker of wave) {
        const entry = modules.find(item => item.id === worker.module);
        const missing = entry.dependencies?.some(id => blocked.has(id)) ?? false;
        assert.equal(ready.includes(worker), !missing, failed.id + ' -> ' + entry.id);
        if (missing) blocked.add(entry.id);
        if (!blocked.has(entry.id)) published.push({name: 'module-package-' + entry.id});
      }
    }
    assert.equal(published.length + blocked.size, modules.length);
  }
});

// #670. Cached dependencies and retest candidates travel in the verified base artifact.
test('recovery ignores expired or similarly named packages and checks the shared base', () => {
  const worker = {module: 'C', pattern: '{module-package-A,module-package-VerifiedBase}'};
  const artifacts = [{name: 'module-package-AA'}, {name: 'module-package-A', expired: true}];
  assert.deepEqual(availableWorkers([worker], artifacts), []);
  artifacts.push({name: 'module-package-VerifiedBase'});
  assert.deepEqual(availableWorkers([worker], artifacts), []);
  artifacts.push({name: 'module-package-A'});
  assert.deepEqual(availableWorkers([worker], artifacts), [worker]);
});

// #666. Recovery uses this run only and leaves a wholly blocked matrix without a job output.
test('Actions recovery reports blocked workers without producing an empty matrix', async () => {
  const outputs = [], notices = [];
  const api = {github: {rest: {actions: {listWorkflowRunArtifacts: 'list'}}, paginate: async (method, args) => {
    assert.equal(method, 'list');
    assert.deepEqual(args, {owner: 'o', repo: 'r', run_id: 123, per_page: 100});
    return [{name: 'module-package-A'}];
  }}, context: {repo: {owner: 'o', repo: 'r'}, runId: 123},
  core: {notice: text => notices.push(text), setOutput: (...args) => outputs.push(args)}};
  const blocked = {module: 'D', pattern: 'module-package-B'};
  const ready = {module: 'C', pattern: 'module-package-A'};
  await recover(api, {workers: [blocked], leaves: []});
  assert.deepEqual(outputs, []);
  await recover(api, {workers: [blocked, ready], leaves: []});
  assert.deepEqual(outputs, [['workers', [ready]]]);
  // #703. A blocked producer must not suppress another ready terminal job.
  outputs.length = 0;
  await recover(api, {workers: [blocked], leaves: [ready]});
  assert.deepEqual(outputs, [['leaves', [ready]]]);
  assert.ok(notices.every(message => message.endsWith('block: D')));
});

// #666. Verification and push can overlap on main. Only matching package inputs share a worker queue.
test('module queues follow the verified input fingerprint through normal and recovery waves', () => {
  const parent = 'BookProof.Module.Parent';
  const child = 'BookProof.Module.Child';
  const plan = fingerprint => [
    {id: parent, fingerprint: '1'.repeat(64)},
    {id: child, fingerprint, dependencies: [parent]}
  ];
  const first = plan('2'.repeat(64));
  const cold = schedule(first).waves;
  const warm = schedule(first, {[parent]: 'verified'}).waves;
  assert.equal(cold[1][0].fingerprint, first[1].fingerprint);
  assert.equal(warm[0][0].fingerprint, cold[1][0].fingerprint);
  assert.deepEqual(availableWorkers(cold[1], [{name: 'module-package-' + parent}]), cold[1]);
  const changed = schedule(plan('3'.repeat(64))).waves;
  assert.deepEqual(changed[0], cold[0]);
  assert.notEqual(changed[1][0].fingerprint, cold[1][0].fingerprint);
  const workflow = readFileSync('.github/workflows/build.yml', 'utf8');
  const queues = workflow.split('    uses: ./.github/workflows/module.yml').slice(0, -1);
  assert.ok(queues.length > 0);
  for (const queue of queues) {
    assert.ok(queue.endsWith("    concurrency:\n      group: module-${{ matrix.module }}-${{ github.ref == 'refs/heads/main' && matrix.fingerprint || github.run_id }}\n      cancel-in-progress: false\n"));
  }
});

// #703. Print ran alone for 19 minutes in wave 5 of 2829. Formatting did not consume its output.
test('terminal packages run beside producers and do not delay the next wave', () => {
  const graph = [
    {id: 'Base'}, {id: 'Print', dependencies: ['Base']}, {id: 'Editor', dependencies: ['Base']},
    {id: 'Formatting', dependencies: ['Editor']}
  ];
  const qualified = graph.map(({id, dependencies = []}) => ({
    id: 'BookProof.Module.' + id, dependencies: dependencies.map(name => 'BookProof.Module.' + name)
  }));
  const plan = schedule(qualified);
  const ids = workers => workers.map(worker => worker.module.split('.').at(-1));
  assert.deepEqual(plan.lanes.map(lane => ids(lane.workers)), [['Base'], ['Editor'], ['Formatting']]);
  assert.deepEqual(ids(plan.lanes[1].leaves), ['Print']);
  const workflow = update('  # Generated module jobs (old).\n  # End generated module jobs.', qualified);
  assert.match(workflow, /module-wave-3:\n    name: .*\n    needs: \[prepare, module-wave-2, independent-3\]/);
  assert.match(workflow, /module-builds:\n    name: .*\n    needs: .*module-leaves-2/);
  const warm = schedule(qualified, {'BookProof.Module.Base': 'verified', 'BookProof.Module.Editor': 'verified'});
  assert.equal(warm.lanes.length, 1);
  assert.equal(warm.lanes[0].workers.length, 2);
  assert.deepEqual(warm.lanes[0].leaves, []);
});

// #703. Every pending upstream package must be on a producer path even when the intermediate is cached.
test('each pending job appears once and no later job requires a terminal artifact', () => {
  for (const cached of [null, ...modules.map(m => m.id)]) {
    const plan = schedule(modules, cached ? {[cached]: 'verified'} : {});
    const leaves = new Set();
    for (const [i, {workers, leaves: terminal}] of plan.lanes.entries()) {
      assert.ok(workers.length);
      assert.deepEqual([...workers, ...terminal].sort((a, b) => a.module.localeCompare(b.module)),
        [...plan.waves[i]].sort((a, b) => a.module.localeCompare(b.module)));
      for (const worker of plan.waves[i]) {
        for (const id of leaves) assert.ok(!worker.pattern.replace(/^\{|\}$/g, '').split(',').includes('module-package-' + id));
      }
      for (const item of terminal) leaves.add(item.module);
    }
  }
});
