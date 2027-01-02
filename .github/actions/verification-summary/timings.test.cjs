const {test} = require('node:test');
const assert = require('node:assert/strict');
const {mkdirSync, mkdtempSync, rmSync, writeFileSync} = require('node:fs');
const {tmpdir} = require('node:os');
const {join} = require('node:path');
const {complete, measure, events, report} = require('../../../scripts/module-timings.cjs');
const {suffix} = require('./modules.cjs');

const time = seconds => new Date(1700000000000 + seconds * 1000).toISOString();
const owner = id => 'BookProof.Module.M' + id;
const page = (...jobs) => [{total_count: jobs.length, jobs}];
const job = (id, start = 0, end = 20) => ({
  id, name: owner(id) + suffix, run_id: 7, run_attempt: 1, head_sha: 'a'.repeat(40),
  started_at: time(start), completed_at: time(end), conclusion: 'success',
  steps: [{name: 'Clean, inspect, build and test the module', conclusion: 'success'},
    {name: 'Verify cached package and its tested dependencies', conclusion: 'success'},
    {name: 'Publish verified package for dependent modules', conclusion: 'success'}]
});
function reused(id) {
  const result = job(id);
  result.steps[0].conclusion = 'skipped';
  return result;
}

// #703. Checks 2714 retested UI without a source build. Phase logs are optional in the download.
test('a successful worker with a unique matching binary retest receipt is counted without phase logs', () => {
  const pages = page(job(1), job(2), {...job(3), conclusion: 'failure'});
  const receipt = {owner: owner(1), head: 'a'.repeat(40), build: 'skip', inspect: 'skip', qodana: 'skip',
    reason: 'verified binary with fresh tests'};
  pages[0].decisions = [receipt, {...receipt, owner: owner(3)}];
  assert.match(report(pages), /1 built, 1 failure, 1 retested/);
  assert.match(report(pages), /Missing or partial phase data for BookProof.Module.M1/);
  for (const rows of [[receipt, receipt], [{...receipt, head: 'b'.repeat(40)}],
    [{...receipt, build: 'run'}], [{...receipt, reason: 'verified package'}]]) {
    pages[0].decisions = rows;
    assert.doesNotMatch(report(pages), /retested/);
  }
});

// #670. Compare only the attempt and registry that produced the jobs. No skipped or incomplete cache evidence.
test('owner evidence distinguishes historical registry, missing jobs and unpublished packages', () => {
  const registry = {modules: [1, 2, 3, 4].map(id => ({id: owner(id)})),
    functional_owners: {Editor: [owner(1), owner(2)], Reader: [owner(3)], Empty: []}};
  const incomplete = reused(3);
  incomplete.steps.pop();
  const jobs = page(job(1), reused(2), incomplete);
  const summary = report(jobs, {owners: true}, sha => {
    assert.equal(sha, 'a'.repeat(40));
    return registry;
  });
  assert.match(summary, /Verified packages 2\/4 .* green 1\/3/);
  assert.match(summary, /passed for Editor\./);
  assert.match(summary, /No verification job reported for BookProof.Module.M4/);
  assert.match(summary, /1 built, 1 reused, 1 unknown/);
  assert.throws(() => report(page(job(5)), {owners: true}, () => registry), /Unregistered/);
  assert.throws(() => report(page({...job(1), head_sha: 'main'}), {owners: true}), /full commit/);
});

// #670. Overlap contributes once to elapsed activity and twice to runner cost. Ignore enclosing and unrelated timers.
test('phase attribution, failure and incomplete log warnings use only the recorded leaf timers', t => {
  const logs = mkdtempSync(join(tmpdir(), 'bp-times-'));
  t.after(() => rmSync(logs, {recursive: true, force: true}));
  writeFileSync(join(logs, '1.log'), [
    time(12) + ' ' + owner(1) + ': finished source Semantic index and evidence in 2.00s',
    time(10) + ' ' + owner(1) + ': finished source Qodana in 10.00s',
    time(20) + ' ' + owner(1) + ': finished source quality in 20.00s',
    time(20) + ' ' + owner(1) + ': finished test project 1 Run tests in 5.00s'
  ].join('\n'));
  writeFileSync(join(logs, '2.log'), time(15) + ' ' + owner(2) + ': failed tests Qodana after 10.00s');
  const pages = page(job(1), {...job(2, 5, 25), conclusion: 'failure'}, reused(3));
  const summary = report(pages, {logs});
  assert.match(summary, /25.0 seconds and used 1.00 runner minutes/);
  assert.ok(summary.includes('| Qodana | 15.00 | 0.333 | 1 |'));
  assert.ok(summary.includes('| tests Qodana (failed) | 10.00 |'));
  assert.ok(summary.includes('Missing or partial phase data for BookProof.Module.M1.'));
  assert.ok(!summary.includes('source quality'));
  const split = report(pages, {logs, 'split-scopes': true});
  assert.ok(split.includes('| test project 1 Run tests | 5.00 | 0.083 | 0 |'));
  assert.ok(split.includes('| source Qodana | 10.00 | 0.167 | 0 |'));
  assert.ok(split.includes('| source Semantic index and evidence | 2.00 | 0.033 | 0 |'));
  assert.equal(events(time(10) + ' ' + owner(2) + ': finished tests Qodana in 3.00s', owner(1)).length, 0);
  assert.throws(() => report(page(job(1, 4)), {logs}), /outside/);
});

// #670. The source inspection cannot supply a missing test inspection or stand in for another project.
test('complete phase sets require a build and test for every contiguous host', () => {
  const stages = ['Cleanup and Debug build', 'InspectCode', 'Qodana', 'CodeQL traced build', 'CodeQL analysis'];
  const rows = ['source', 'tests'].flatMap(scope => stages.map(phase => ({scope, phase})));
  rows.push({scope: 'source', phase: 'Release build'}, {scope: 'source', phase: 'Pack and verify'});
  assert.equal(complete(rows), false);
  for (const id of [1, 2]) {
    rows.push({scope: 'test project ' + id, phase: 'Run tests'});
    assert.equal(complete(rows), false);
    rows.push({scope: 'test project ' + id, phase: 'Release build'});
    assert.equal(complete(rows), true);
  }
  assert.equal(complete([...rows, rows[0]]), false);
  // #675. Optional in historical logs, the index timer must succeed exactly once when present.
  const index = {scope: 'source', phase: 'Semantic index and evidence'};
  assert.equal(complete([...rows, index]), true);
  assert.equal(complete([...rows, index, index]), false);
  assert.equal(complete([...rows, {...index, failed: true}]), false);
  assert.equal(complete(rows.slice(1)), false);
  // #670. Test-only runs require explicit source verification and all test phases.
  const tests = rows.filter(row => row.scope !== 'source');
  assert.equal(complete(tests), false);
  const check = {scope: 'source', phase: 'Verify cached binary'};
  assert.equal(complete([check, ...tests]), true);
  assert.equal(complete([check, index, ...tests]), false);
  assert.equal(complete([check, ...tests.slice(1)]), false);
  assert.equal(complete([check, ...rows]), false);
  assert.equal(complete(rows.filter(row => row.scope !== 'test project 1')), false);
});

// #675, #703. A package retest still builds the test host. Count it separately only with complete evidence.
test('the timing summary distinguishes a verified binary retest from a new source build', t => {
  const logs = mkdtempSync(join(tmpdir(), 'bp-retest-'));
  t.after(() => rmSync(logs, {recursive: true, force: true}));
  const phases = ['source Verify cached binary', 'tests Cleanup and Debug build', 'tests InspectCode', 'tests Qodana',
    'tests CodeQL traced build', 'tests CodeQL analysis', 'test project 1 Release build', 'test project 1 Run tests'];
  const lines = phases.map((phase, i) => time(i + 1) + ' ' + owner(1) + ': finished ' + phase + ' in 1.00s');
  writeFileSync(join(logs, '1.log'), lines.join('\n'));
  const summary = report(page(job(1)), {logs});
  assert.match(summary, /1 retested\./);
  assert.doesNotMatch(summary, /partial phase data|1 built/);
  writeFileSync(join(logs, '1.log'), lines.slice(0, -1).join('\n'));
  assert.match(report(page(job(1)), {logs}), /partial phase data/);
  assert.doesNotMatch(report(page(job(1)), {logs}), /1 retested/);
});

// #670. Jobs from other attempts and missing pages must never inflate the verified count.
test('invalid pages and durations fail, while unmeasured jobs have no fabricated runner time', () => {
  assert.throws(() => report(page()), /No module/);
  assert.throws(() => report(page(job(1), job(1))), /exactly once/);
  assert.throws(() => report([{total_count: 2, jobs: [job(1)]}]), /exactly once/);
  assert.throws(() => report(page(job(1), {...job(2), run_attempt: 2})), /single run/);
  assert.throws(() => report(page(job(1, 15, 10))), /interval/);
  assert.throws(() => measure([{start: 2, end: 1}]), /Negative/);
  const summary = report(page({...job(1), conclusion: 'cancelled', started_at: null}, {...job(2), conclusion: null}));
  assert.ok(summary.includes('1 cancelled, 1 unfinished'));
  assert.ok(summary.includes('No job duration for BookProof.Module.M1'));
  assert.ok(!summary.includes('runner minutes'));
  assert.ok(report(page(job(3))).includes('| built | 20.0 | — | — |'));
});

// #675. Preparation verifies archived receipts before shrinking the matrix.
// The resulting owner counts must match the GitHub summary even with no workers.
test('verified preparation has no synthetic worker time and never covers blocked consumers', () => {
  const prepare = {...job(9), name: 'prepare', steps: [
    {name: 'Select modules requiring verification', conclusion: 'success'},
    {name: 'Share verified packages and isolated retest candidates', conclusion: 'success'}
  ]};
  const registry = () => ({modules: [1, 2, 3].map(id => ({id: owner(id)})),
    functional_owners: {Editing: [owner(1), owner(2)], Publishing: [owner(3)]}});
  const evidence = (prepared, ...jobs) => [{...page(...jobs)[0], prepared}];
  const show = data => report(data, {owners: true}, registry);
  const partial = show(evidence([owner(1)], prepare, job(2)));
  assert.match(partial, /1 built, 1 verified in preparation/);
  assert.match(partial, /Verified packages 2\/3.*green 1\/2/);
  assert.match(partial, /No verification job reported for BookProof.Module.M3\./);
  assert.match(partial, /0.33 runner minutes/);
  const all = show(evidence([owner(1), owner(2), owner(3)], prepare));
  assert.match(all, /Verified packages 3\/3.*green 2\/2/);
  assert.doesNotMatch(all, /runner minutes|No verification job/);
  assert.throws(() => show(evidence([owner(1)], prepare, job(1))), /Duplicate/);
  assert.throws(() => show(evidence([owner(1)], prepare, {...job(2), run_attempt: 2})), /inconsistent/);
  assert.throws(() => show(evidence([owner(1)], {...prepare, steps: prepare.steps.slice(0, 1)})), /Missing/);
  assert.throws(() => show(evidence([owner(1)], {...prepare, conclusion: 'failure'})), /Missing/);
  assert.throws(() => show(evidence([owner(4)], prepare)), /Unregistered/);
  assert.throws(() => show(evidence([owner(1), owner(1)], prepare)), /self-contained/);
});

// #703, #670. Include preparation even for an empty worker matrix. Never credit missing jobs,
// failed checks or different inventories as a reduction in verification cost.
test('compare complete module batches using their own preparation and worker times', () => {
  const {compareBatches} = require('../../../scripts/module-timings.cjs');
  const load = () => ({modules: [{id: owner(1)}, {id: owner(2)}]});
  const prepare = {...job(9, 0, 5), name: 'prepare', steps: [
    {name: 'Select modules requiring verification', conclusion: 'success'},
    {name: 'Share verified packages and isolated retest candidates', conclusion: 'success'}
  ]};
  const full = {...page(prepare, job(1, 5, 65), job(2, 10, 70))[0], prepared: []};
  const cached = {...page(prepare)[0], prepared: [owner(1), owner(2)]};
  const compare = (base, current) => compareBatches(base, current, load);
  assert.match(compare(full, cached), /65s less elapsed.*2.00 fewer runner minutes/);
  assert.match(compare(full, {...page(prepare, job(1, 5, 135))[0], prepared: [owner(2)]}),
    /65s more elapsed.*0.17 more runner minutes/);
  assert.throws(() => compare(cached, full), /baseline/);
  // #703. Checks 2714 ran a successful UI worker that reused the production binary.
  const retest = {...full, decisions: [{owner: owner(1), head: prepare.head_sha, build: 'skip',
    inspect: 'skip', qodana: 'skip', reason: 'verified binary with fresh tests'}]};
  assert.throws(() => compare(retest, cached), /baseline/);
  assert.match(compare(full, retest), /Same elapsed time/);
  // #703. A rebind runs tests against new dependencies while retaining the source binary.
  const rebound = {...full, decisions: [{...retest.decisions[0], reason: 'unchanged source and consumed compiler contracts'}]};
  assert.match(report([rebound]), /1 built, 1 retested/);
  assert.throws(() => compare(rebound, cached), /baseline/);

  // #703. Feed parity requires evidence that even the semantic cache was bypassed.
  const retry = batch => ({...batch, jobs: batch.jobs.map(item => ({...item, run_attempt: 2}))});
  const parity = (base, next = retry(cached)) => compareBatches(base, next, load, {feeds: true});
  const bypass = name => ({name, conclusion: 'skipped'});
  const clean = {...full, jobs: full.jobs.map(item => ({...item, steps: [...item.steps,
    ...item.name === 'prepare' ? [bypass('Restore previously inspected archives')] :
      [bypass("Restore this module's package and receipt"), bypass('Restore scoped inspection and symbol index')]]}))};
  assert.match(parity(clean), /65s less elapsed/);
  // #703. A host-only edit preserves the entire module feed but changes integration inputs.
  const other = {...cached, jobs: [{...prepare, head_sha: 'b'.repeat(40), run_id: 8}]};
  assert.match(compare(clean, other), /65s less elapsed/);
  assert.match(parity(clean, other), /verified reuse: 2\/2/);
  for (const check of ['applications', 'sarif', 'trx']) {
    const integrated = next => compareBatches(clean, next, load, {feeds: true, [check]: true});
    assert.throws(() => integrated(other), /same Checks commit/);
    assert.match(integrated(retry(cached)), /65s less elapsed/);
  }
  // #703. A second copy of a clean feed provides no evidence about the reuse path.
  assert.throws(() => parity(clean, clean), /distinct run attempts/);
  assert.throws(() => parity(clean, retry(clean)), /No verified reuse/);
  assert.match(parity(clean, retry(rebound)), /verified reuse: 1\/2/);
  const hit = {owner: owner(1), head: prepare.head_sha, inspect: 'skip', qodana: 'run'};
  const partial = retry(full);
  partial.decisions = [hit];
  assert.throws(() => parity(clean, partial), /No verified reuse/);
  partial.jobs[1].steps = [...partial.jobs[1].steps, {name: 'Restore scoped inspection and symbol index', conclusion: 'success'}];
  assert.match(parity(clean, partial), /verified reuse: 1\/2/);
  for (const decisions of [[hit, hit], [{...hit, head: 'b'.repeat(40)}], [{...hit, qodana: 'unknown'}]])
    assert.throws(() => parity(clean, {...partial, decisions}), /No verified reuse/);
  assert.throws(() => parity(full), /bypass/);
  for (const item of clean.jobs) for (const step of item.steps.filter(s => s.conclusion === 'skipped')) {
    step.conclusion = 'success';
    assert.throws(() => parity(clean), /bypass/);
    step.conclusion = 'skipped';
  }
  assert.throws(() => compare(full, {...cached, prepared: [owner(1)]}), /incomplete/);
  assert.throws(() => compare(full, {...cached, prepared: [owner(1), owner(3)]}), /incomplete/);
  for (const change of [{conclusion: 'failure'}, {completed_at: null}, {run_id: 99}, {steps: []}]) {
    const broken = {...page(prepare, job(1), {...job(2), ...change})[0], prepared: []};
    assert.throws(() => compare(full, broken));
  }
});

// #703. Timing alone cannot establish equivalent module outputs or transitive test inputs.
test('feed comparison checks bytes, plans, producer revisions and indirect dependencies', t => {
  const {composition, compareFeeds} = require('../../../scripts/module-timings.cjs');
  const root = mkdtempSync(join(tmpdir(), 'module-feed-'));
  t.after(() => rmSync(root, {recursive: true, force: true}));
  mkdirSync(join(root, 'feed'));
  const version = '1.0.0';
  const modules = [1, 2, 3].map(i => ({id: owner(i), version, fingerprint: String(i).repeat(64),
    resolved_dependencies: i === 1 ? {} : {[owner(i - 1)]: version}}));
  const hashes = {};
  const rows = modules.map(({id, fingerprint, resolved_dependencies}) => {
    const filename = id + '.' + version + '.nupkg';
    writeFileSync(join(root, 'feed', filename), id);
    const tested = {...hashes};
    hashes[id] = require('node:crypto').createHash('sha256').update(id).digest('hex');
    return {id, fingerprint, version, package: filename, dependencies: resolved_dependencies,
      tested_dependencies: tested, sha256: hashes[id], source_commit: 'a'.repeat(40)};
  });
  function verify(items) {
    writeFileSync(join(root, 'composition.lock.json'), JSON.stringify({schema: 1, modules: items}));
    return composition(root, {modules});
  }
  const full = verify(rows);
  assert.match(compareFeeds(full, verify(rows.toReversed())), /3 byte-identical/);
  const replaceLast = change => [...rows.slice(0, 2), {...rows[2], ...change}];
  assert.throws(() => compareFeeds(full, verify(replaceLast({source_commit: 'b'.repeat(40)}))), /M3/);
  assert.throws(() => verify(replaceLast({tested_dependencies: {[owner(2)]: hashes[owner(2)]}})), /dependency mismatch/);
  assert.throws(() => verify(replaceLast({fingerprint: '0'.repeat(64)})), /plan/);
  assert.throws(() => verify(rows.slice(1)), /inventory/);
  writeFileSync(join(root, 'feed', rows[0].package), 'altered');
  assert.throws(() => verify(rows), /mismatch for BookProof.Module.M1/);
});

// #703. Checks 2732 and 2733 report dated Qodana runs and CodeQL rules in extensions.
test('integrated parity needs all three healthy reports and matching analyzer and query identities', t => {
  const {compareSarif} = require('../../../scripts/module-timings.cjs');
  const full = mkdtempSync(join(tmpdir(), 'sarif-'));
  t.after(() => rmSync(full, {recursive: true, force: true}));
  const warm = join(full, 'warm');
  mkdirSync(warm);
  function save(root, file, name, extensions = [], results = []) {
    const tool = {driver: {name, version: '1'}, extensions};
    writeFileSync(join(root, file), JSON.stringify({version: '2.1.0', runs: [{tool, results}]}));
  }
  const pack = {name: 'queries', semanticVersion: '1.2.3', rules: [{id: 'a'}, {id: 'b'}]};
  for (const root of [full, warm]) {
    save(root, 'inspectcode.sarif', 'InspectCode');
    save(root, 'qodana.sarif.json', 'QDNET');
  }
  save(full, 'csharp.sarif', 'CodeQL', [pack]);
  assert.throws(() => compareSarif(full, warm), /ENOENT/);
  save(warm, 'csharp.sarif', 'CodeQL', [{...pack, rules: pack.rules.toReversed()}]);
  assert.match(compareSarif(full, warm), /zero findings/);
  for (const change of [{rules: [{id: 'a'}, {id: 'c'}]}, {semanticVersion: '1.2.4'}]) {
    save(warm, 'csharp.sarif', 'CodeQL', [{...pack, ...change}]);
    assert.throws(() => compareSarif(full, warm), /Different analyzer/);
  }
  save(warm, 'csharp.sarif', 'InspectCode');
  assert.throws(() => compareSarif(full, warm), /Expected CodeQL/);
  save(warm, 'csharp.sarif', 'CodeQL', [pack], [{level: 'note'}]);
  assert.throws(() => compareSarif(full, warm), /Findings/);
});

// #703. Models returned invalid JSON in runs 2765 and 2770. Replay every producer once,
// distinguishing test-only and upstream changes from an unsafe reuse after a local edit.
test('producer replay separates identical plans, changed tests and dependency rebinds', () => {
  const {replay} = require('../../../scripts/module-timings.cjs');
  const sha = 'b'.repeat(40);
  const head = 'c'.repeat(40);
  const modules = [1, 2, 3, 4].map(i => ({id: owner(i), local: 'source', binary: 'binary', fingerprint: 'original'}));
  const packages = new Map(modules.map(m => [m.id, {source_commit: sha}]));
  packages.get(owner(4)).source_commit = head;
  const current = {modules: [modules[3], modules[0], {...modules[1], fingerprint: 'new tests'},
    {...modules[2], binary: 'new reference', fingerprint: 'updated'}]};
  const reads = [];
  const load = revision => {
    reads.push(revision);
    return {modules};
  };
  assert.deepEqual(replay(head, current, packages, load), {current: [owner(4)], identical: [owner(1)], tests: [owner(2)], dependencies: [owner(3)]});
  assert.deepEqual(reads, [sha]);
  assert.throws(() => replay(head, current, packages, () => ({modules: modules.slice(1)})), /Production inputs differ.*M1/);
  current.modules[3].local = 'changed implementation';
  assert.throws(() => replay(head, current, packages, load), /Production inputs differ.*M3/);
  packages.get(owner(1)).source_commit = 'main';
  assert.throws(() => replay(head, current, packages, load), /Missing producer.*M1/);
});

// #703. Checks 2742 published six GUI shards, five optional-module runs and five contract reports.
// Comparing the intersection of two downloads can silently drop a whole suite from both sides.
test('integrated parity requires all TRX suites even when both downloads omit the same report', t => {
  const {compareTests} = require('../../../scripts/module-timings.cjs');
  const registry = require('../../../scripts/module-plan.cjs').snapshot(process.cwd());
  const root = mkdtempSync(join(tmpdir(), 'integrated parity '));
  t.after(() => rmSync(root, {recursive: true, force: true}));
  const before = join(root, 'clean');
  const after = join(root, 'incremental');
  const suites = ['gui-tests-windows-1', 'module-boundaries', 'build-policy-tests', 'document-design-macos',
    'BookProof.Build.Tests-linux-checks', 'BookProof.SingleView.Tests-linux-checks',
    ...['Lexicon', 'Publishing', 'PrintWorkspace', 'Zotero', 'References'].map(id =>
      'BookProof.SingleView.Tests-linux-checks-without-' + id),
    ...['linux', 'macos'].flatMap(os => ['BookProof.Tests-' + os + '-checks',
      ...[1, 2, 3].map(i => 'gui-tests-' + os + '-' + i)]),
    ...registry.contracts.map(test => 'contract-results-' + test.id)];
  const add = (dir, suite) => {
    mkdirSync(join(dir, suite), {recursive: true});
    writeFileSync(join(dir, suite, 'report.trx'), 'mock');
  };
  const compare = (next = registry, run = assert.fail) => compareTests(before, after, registry, next, run);
  const missing = 'BookProof.SingleView.Tests-linux-checks-without-PrintWorkspace';
  for (const dir of [before, after]) for (const suite of suites) if (suite !== missing) add(dir, suite);
  assert.throws(() => compare(), /without-PrintWorkspace/);
  add(before, missing);
  assert.throws(() => compare(), /without-PrintWorkspace/);
  add(after, missing);
  assert.throws(() => compare({contracts: registry.contracts.slice(1)}), /contract suites/);
  assert.throws(() => compare({contracts: [{id: '../bad'}]}), /contract/);
  const changed = structuredClone(registry);
  changed.contracts[0].key = 'e'.repeat(64);
  assert.throws(() => compare(changed), /contract suites/);
  let calls = 0;
  compare(registry, (program, args) => {
    calls++;
    assert.equal(program, 'dotnet');
    assert.deepEqual(args.slice(0, 9), ['run', '--project', 'tools/BookProof.CodeMetrics', '-c', 'Release',
      '--', 'compare-trx', before, after]);
    assert.deepEqual(args.slice(9).sort(), suites.sort());
  });
  assert.equal(calls, 1);
  assert.throws(() => compare(registry, () => { throw new Error('result mismatch'); }), /result mismatch/);
  add(after, 'gui-tests-linux-4');
  assert.throws(() => compare(), /gui-tests-linux-4/);
});

// #703. A successful retry may retain reports from a failed attempt. Checks and Applications
// have independent IDs, and two manual dispatches can verify the same commit.
test('collect only the matching successful manual Checks and Applications reports', t => {
  const {collect} = require('../../../scripts/collect-verification.cjs');
  const {execFileSync} = require('node:child_process');
  const {existsSync, readFileSync} = require('node:fs');
  const root = mkdtempSync(join(tmpdir(), 'verification collection '));
  t.after(() => rmSync(root, {recursive: true, force: true}));
  const checks = {head_repository: {full_name: 'VasoliChatGPTOrg/BookProof'}, id: 45, run_number: 20,
    head_sha: execFileSync('git', ['rev-parse', 'HEAD'], {encoding: 'utf8'}).trim(),
    head_branch: 'main', run_attempt: 1, conclusion: 'success', event: 'workflow_dispatch',
    path: '.github/workflows/build.yml', display_title: 'BookProof checks main build 20 [verify-only] [keep]'};
  const apps = {...checks, id: 46, event: 'workflow_run', path: '.github/workflows/applications.yml',
    display_title: 'BookProof applications · main 20 [keep]'};
  function gather(dir, {source, downstream, origin, job, fail, jobs = [], artifacts = []} = {}) {
    collect('45', '46', join(root, dir), (tool, args) => {
      if (tool === 'unzip') {
        assert.equal(args.at(-1), 'qodana.sarif.json');
        return 'report';
      }
      assert.equal(tool, 'gh');
      if (args.includes('--slurp')) return JSON.stringify(args[1].includes('/jobs?') ? [{jobs}] : [{artifacts}]);
      if (args[0] === 'api') return JSON.stringify(args[1].endsWith('/45') ? {...checks, ...source} : {...apps, ...downstream});
      if (fail) throw new Error('private signed URL');
      const target = args[args.indexOf('--dir') + 1];
      const add = (name, data = {}) => writeFileSync(join(target, name), JSON.stringify(data));
      if (args[2] === '46') {
        mkdirSync(target);
        return add('checks-origin.json', {...checks, ...origin});
      }
      const names = args.filter((_, i) => args[i - 1] === '--name');
      assert.ok(names.includes('gui-tests-windows-1') && names.includes('contract-results-core-print') && names.includes('gui-tests-macos-3'));
      for (const name of names) mkdirSync(join(target, name));
      mkdirSync(join(target, 'bookproof-module-composition/feed'));
      add('bookproof-module-composition/composition.lock.json');
      add('inspectcode-sarif/inspectcode.sarif');
      add('codeql-sarif/csharp.sarif');
      add('module-evidence-1/module-evidence.json', {jobs: [{name: 'prepare', run_id: 45,
        run_attempt: 1, head_sha: checks.head_sha, ...job}]});
    });
  }
  // #703, 2914. A lost GUI upload may be replaced, but no earlier TRX or rebuilt producer is eligible.
  const step = (name, conclusion) => ({name, conclusion, started_at: '2027-01-01T08:00:00Z', completed_at: '2027-01-01T08:00:15Z'});
  const shard = {name: 'GUI tests (macOS 3)', run_id: checks.id, head_sha: checks.head_sha};
  const testStep = step('Run GUI tests', 'success');
  const upload = 'Retain the GUI test results';
  const original = {...shard, run_attempt: 1, conclusion: 'failure', steps: [testStep, step(upload, 'failure')]};
  const retry = {...shard, run_attempt: 2, conclusion: 'success', steps: [testStep, step(upload, 'success')]};
  const file = {name: 'gui-tests-macos-3', created_at: '2027-01-01T08:00:09Z', expired: false};
  const repeated = {source: {run_attempt: 2}, origin: {run_attempt: 2}, jobs: [original, retry], artifacts: [file]};
  gather('recovered', repeated);
  // #764. Only the registered Windows shard can recover a failed report upload.
  const windows = shard => ({...repeated,
    jobs: repeated.jobs.map(item => ({...item, name: 'GUI tests (Windows ' + shard + ')'})),
    artifacts: [{...file, name: 'gui-tests-windows-' + shard}]});
  gather('windows', windows(1));
  assert.throws(() => gather('unknown-shard', windows(2)), /Unexpected retried producer/);
  const proof = JSON.parse(readFileSync(join(root, 'recovered', 'checks-retry.json')));
  assert.deepEqual(proof.jobs, repeated.jobs);
  assert.deepEqual(proof.artifacts, repeated.artifacts);
  // #703, 2915. A successful second simulator launch must use the unchanged application.
  const ios = {...original, name: 'ios', conclusion: 'success'};
  const launch = 'Launch the demo on iPad';
  const failed = {...original, name: 'ios-smoke (iPad)', steps: [step(launch, 'failure')]};
  const simulator = {...retry, name: failed.name, steps: [step('Restore the verified simulator build', 'success'), step(launch, 'success')]};
  gather('simulator', {...repeated, jobs: [ios, failed, simulator]});
  // #2914. Carried jobs get a new ID but keep their original times and step evidence.
  const producer = {...ios, id: 1, name: 'prepare', started_at: '2027-01-01T06:00:00Z',
    completed_at: '2027-01-01T06:00:15Z', steps: [step('Prepare', 'success')]};
  const carry = {...producer, id: 2, run_attempt: 2};
  function copied(name, change) {
    gather(name, {...repeated, source: {run_attempt: 2, run_started_at: '2027-01-01T09:00:00Z'},
      jobs: [producer, {...carry, ...change}, original, retry]});
  }
  copied('carried', {});
  // #2914. The hosted runner never acquired iOS in the second attempt.
  const queued = {...ios, run_attempt: 2, runner_id: 0, runner_name: '', steps: [], conclusion: 'cancelled'};
  const launched = {...ios, run_attempt: 3, steps: [step('Build', 'success')]};
  const afterQueue = {source: {run_attempt: 3, run_started_at: '2027-01-01T10:00:00Z'}, origin: {run_attempt: 3},
    artifacts: [file], jobs: [original, retry, queued, launched]};
  gather('allocated', afterQueue);
  // #2915. No runner acquired the retry of a simulator using the unchanged app.
  const missed = {...queued, name: failed.name};
  const later = {...simulator, run_attempt: 3};
  gather('delayed', {...afterQueue, jobs: [ios, failed, missed, later]});
  assert.throws(() => gather('never-ran', {...afterQueue, jobs: [ios, failed, missed]}), /Missing unique execution/);
  assert.throws(() => gather('duplicate', {...afterQueue, jobs: [ios, failed, missed, later, later]}), /Missing unique execution/);
  assert.throws(() => gather('already-ran', {...afterQueue, jobs: [original, retry, {...queued, runner_id: 42}, launched]}), /one iOS execution/);
  assert.throws(() => gather('partial', {...afterQueue, jobs: [original, retry, {...queued, steps: launched.steps}, launched]}), /one iOS execution/);
  assert.throws(() => copied('new-time', {completed_at: '2027-01-01T09:01:00Z'}), /retried producer/);
  assert.throws(() => copied('new-step', {steps: []}), /retried producer/);
  assert.throws(() => gather('recompiled', {...repeated, jobs: [ios, failed, simulator, {...ios, run_attempt: 2}]}), /original iOS/);
  assert.throws(() => gather('missing-restore', {...repeated, jobs: [ios, failed, {...simulator, steps: []}]}), /simulator retry/);
  assert.throws(() => gather('stale', {...repeated, artifacts: [{...file, created_at: '2026-12-31T23:59:59Z'}]}), /unique fresh/);
  assert.throws(() => gather('two', {...repeated, artifacts: [file, file]}), /unique fresh/);
  assert.throws(() => gather('rebuilt', {...repeated, jobs: [original, retry, {...retry, name: 'prepare'}]}), /retried producer/);
  assert.throws(() => gather('failed-test', {...repeated, jobs: [{...original, steps: []}, retry]}), /failed GUI upload/);
  assert.throws(() => gather('other-attempt', {...repeated, origin: {run_attempt: 1}}), /origin differs/);
  assert.throws(() => gather('retry', {source: {run_attempt: 2}}), /No verified GUI/);
  assert.throws(() => gather('apps-retry', {downstream: {run_attempt: 2}}), /supported main attempt/);
  assert.throws(() => gather('failed', {downstream: {conclusion: 'failure'}}), /supported main attempt/);
  assert.throws(() => gather('wrong', {source: {display_title: 'BookProof checks main build 20'}}), /verification-only/);
  assert.throws(() => gather('other', {origin: {id: 47}}), /origin differs/);
  assert.throws(() => gather('mixed', {job: {run_attempt: 2}}), /evidence differs/);
  assert.throws(() => gather('network', {fail: true}), /^Error: Download failed for run 46\. Check artifact retention and network access\.$/);
  assert.ok(!existsSync(join(root, 'mixed', 'module-evidence.json')));
  gather('complete');
  assert.ok(existsSync(join(root, 'complete', 'module-evidence.json')));
  assert.equal(readFileSync(join(root, 'complete', 'qodana.sarif.json'), 'utf8'), 'report');
  assert.throws(() => gather('complete'), {code: 'EEXIST'});
});

// #703. Checks 2881 spent 2s restoring Print analysis and 1s saving it.
// Neither transfer proves reuse. Only fresh builds with matching decisions can measure independent hits.
test('worker cache costs separate package and semantic actions from verified scan reuse', () => {
  const pages = page(job(1), job(2), job(3), job(4), {...job(5), conclusion: 'failure'}, reused(6));
  const step = (name, duration) => ({name, conclusion: 'success', started_at: time(0), completed_at: time(duration)});
  const restore = step('Restore scoped inspection and symbol index', 2);
  pages[0].jobs[0].steps.push(restore, step('Cache verified scoped analysis', 1),
    step("Restore this module's package and receipt", 0), step('Cache the tested package for later runs', 1));
  const summary = report(pages);
  assert.match(summary, /Worker packages · Cache restore 0s · save 1s/);
  assert.match(summary, /Worker semantic evidence · Cache restore 2s · save 1s/);
  assert.doesNotMatch(summary, /Independent source scan reuse/);

  for (const worker of pages[0].jobs.slice(1)) worker.steps.push(restore);
  const hit = {head: 'a'.repeat(40), inspect: 'skip', qodana: 'run'};
  pages[0].decisions = [1, 2, 3, 4, 5, 6].map(id => ({...hit, owner: owner(id)}));
  pages[0].decisions[1].inspect = 'run';
  pages[0].decisions[2].head = 'b'.repeat(40);
  pages[0].decisions[3].build = 'skip';
  assert.match(report(pages), /InspectCode 1\/2 · Qodana 0\/2/);
  pages[0].decisions.push({...hit, owner: owner(1)});
  pages[0].decisions[1].qodana = 'skip';
  assert.match(report(pages), /InspectCode 0\/1 · Qodana 1\/1/);
});
