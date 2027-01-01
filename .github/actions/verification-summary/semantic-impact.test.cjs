'use strict';

const {test} = require('node:test');
const assert = require('node:assert/strict');
const {createHash} = require('node:crypto');
const {mkdirSync, mkdtempSync, readFileSync, rmSync, writeFileSync} = require('node:fs');
const {join} = require('node:path');
const {tmpdir} = require('node:os');
const {affected, compatible, impact, keys, prefix, trusted} = require('../../../scripts/semantic-impact.cjs');
const {digest, plan} = require('../../../scripts/module-plan.cjs');

const consumer = {id: 'BookProof.Module.Consumer', project: 'src/Consumer/Consumer.csproj',
  version: '1.0.0', tests: [{project: 'tests/Consumer/Test.csproj', kind: 'test'}]};
const producer = {...consumer, id: 'BookProof.Module.Shared', project: 'src/Shared/Shared.csproj',
  tests: [{project: 'tests/Shared/Test.csproj', kind: 'test'}]};
const symbol = (id, ...dependencies) => ({id, accessibility: 'Public', implementation: digest(id),
  contract: digest(id), dependencies});
const index = {context: digest('Debug'), symbols: [symbol('Consumer.Run', 'Shared.Use')], fallback: []};
const tool = digest('jetbrains');
const sarif = JSON.stringify({version: '2.1.0', runs: [{tool: {driver: {name: 'InspectCode'}}, results: []}]});

const packageDocuments = ['build/module-package/README.md', 'LICENSE', 'THIRD-PARTY-NOTICES.md'];

function modules(changed, inputs, mode = '100644') {
  const registry = {schema: 1, modules: [producer, {...consumer, ...(inputs ? {inputs} : {}), dependencies: [producer.id]}]};
  const files = [producer.project, consumer.project, producer.tests[0].project, consumer.tests[0].project,
    ...packageDocuments, 'src/Consumer/README.md', 'src/Consumer/C.cs', 'src/Shared/S.cs', 'qodana.yaml', '.editorconfig', 'scripts/semantic-impact.cjs'];
  const batch = plan(registry, Object.fromEntries(files.map(path => [path, path === changed ? [mode, 'b'] : ['100644', 'a']])));
  return batch.modules.map(entry => ({...entry, inspectSource: batch.inspectSources?.[entry.id], qodanaSource: batch.qodanaSources?.[entry.id]}));
}

// #703. Private changes still invalidate local analysis, package versions and all runtime consumers.
test('only isolated static checks preserve their keys on equal reference contracts', () => {
  const [shared, current] = modules();
  const [edited, dependent] = modules('src/Shared/S.cs');
  assert.notEqual(keys(edited, index, tool).inspect, keys(shared, index, tool).inspect);
  const before = keys(current, index, tool);
  const after = keys(dependent, index, tool);
  assert.notEqual(before.package, after.package);
  assert.notEqual(before.tests, after.tests);
  assert.equal(before.inspect, after.inspect);
  for (const changed of ['src/Consumer/C.cs', '.editorconfig', 'scripts/semantic-impact.cjs']) {
    assert.notEqual(before.inspect, keys(modules(changed)[1], index, tool).inspect);
  }
  assert.notEqual(before.inspect, keys(dependent, {...index, context: digest('new overload')}, tool).inspect);
  assert.notEqual(before.inspect, keys(dependent, index, digest('updated tool')).inspect);
});

// #703. Follow removed edges, transitive consumers and cycles across package boundaries.
test('reverse closure covers both old and new symbols', () => {
  const end = {symbols: [symbol('Root.Start', 'Consumer.Run'), symbol('Other')]};
  const before = {symbols: [symbol('Shared.Use', 'Shared.Old'), symbol('Shared.Old', 'Shared.Use')]};
  const after = {symbols: [symbol('Shared.Use', 'Shared.New'), symbol('Shared.New')]};
  assert.deepEqual(affected([before, index, end], [after, index, end]),
    new Set(['Shared.Old', 'Shared.Use', 'Shared.New', 'Consumer.Run', 'Root.Start']));
  assert.equal(affected([after, index], [after, index]).size, 0);
});

function fixture(t, initialParts) {
  const root = mkdtempSync(join(tmpdir(), 'semantic-'));
  t.after(() => rmSync(root, {recursive: true, force: true}));
  const output = join(root, 'source.sarif');
  const jb = join(root, 'jb');
  writeFileSync(jb, 'inspector');
  const env = {BOOKPROOF_IMPACT: 'reuse', GITHUB_SHA: 'a'.repeat(40), GITHUB_REF: 'refs/heads/main',
    GITHUB_EVENT_NAME: 'push', GITHUB_RUN_NUMBER: '11', GITHUB_OUTPUT: join(root, 'output')};
  const directory = join(root, '.bookproof/impact');
  mkdirSync(directory, {recursive: true});
  function read(model = index, entry = modules()[1], parts = initialParts) {
    const step = impact(root, entry, env, jb, () => {
      if (!model) throw new Error('no compiler trace');
      writeFileSync(join(directory, 'index.json'), JSON.stringify(model));
      return JSON.stringify(parts);
    });
    step?.prepare();
    return step;
  }
  const first = read();
  assert.equal(first.restore(output), false);
  writeFileSync(output, sarif);
  first.finish(output, digest('verified'));
  rmSync(output);
  env.IMPACT_MATCH = readFileSync(env.GITHUB_OUTPUT, 'utf8').trim().split('=')[1];
  return {env, read, output, cache: join(root, '.bookproof/semantic-cache/inspection.json')};
}

// #675, #703. Four workspace modules in 2621 reported zero changed symbols despite rerunning.
test('inspection misses distinguish compiler context, local inputs, tool and declarations', t => {
  const {env, read, output} = fixture(t);
  const root = join(output, '..');
  const receipt = join(root, '.bookproof/module-cache', consumer.id + '.impact.json');
  delete env.GITHUB_OUTPUT;
  const reason = step => {
    step.finish(output, digest('archive'));
    const decision = JSON.parse(readFileSync(receipt, 'utf8'));
    assert.equal(decision.inspect, 'run');
    assert.equal(decision.changedReferences, undefined);
    return decision.reason;
  };
  assert.equal(reason(read({...index, context: digest('other compiler')})), 'Changed: compiler context');
  assert.equal(JSON.parse(readFileSync(receipt, 'utf8')).changed, 0);
  assert.equal(reason(read(index, modules('src/Consumer/C.cs')[1])), 'Changed: local inputs');
  assert.equal(reason(read({...index, symbols: [symbol('Consumer.New')]})), 'Changed: declarations');
  writeFileSync(join(root, 'jb'), 'updated inspector');
  assert.equal(reason(read()), 'Changed: InspectCode tool');
});

// #703. Six consumers in 2829 missed despite unchanged declarations. Labels must never decide a hit.
test('compiler context details identify the changed inputs without changing reuse', t => {
  const parts = {options: digest('sdk'), analyzers: digest('tools'), references: digest('api'), sources: digest('source')};
  const {read, env, output} = fixture(t, parts);
  const updated = {...parts, references: digest('new api'), sources: digest('generated')};
  assert.ok(read(index, undefined, updated).restore(output));
  delete env.GITHUB_OUTPUT;
  const changed = {...index, context: digest('other context')};
  for (const [details, label] of [[updated, ' (references, sources)'], [parts, ''], [{references: updated.references}, '']]) {
    const step = read(changed, undefined, details);
    assert.equal(step.restore(output), false);
    step.finish(output, digest('archive'));
    const receipt = join(output, '../.bookproof/module-cache', consumer.id + '.impact.json');
    assert.equal(JSON.parse(readFileSync(receipt)).reason, 'Changed: compiler context' + label);
  }
});

// #703. A hit can travel to another runner and another revision. Unknown models and release runs fail closed.
test('cached reports require the same inputs, supported model and trusted provenance', t => {
  const {env, read, output, cache} = fixture(t);
  env.GITHUB_SHA = 'b'.repeat(40);
  env.BOOKPROOF_IMPACT = 'observe';
  assert.ok(!read().restore(output));
  env.BOOKPROOF_IMPACT = 'reuse';
  assert.ok(read(index, modules('src/Shared/S.cs')[1]).restore(output));
  assert.equal(readFileSync(output, 'utf8'), sarif);
  assert.ok(!read(index, modules('src/Consumer/C.cs')[1]).restore(output));
  assert.ok(!read({...index, context: digest('changed')}).restore(output));
  for (const reason of ['dynamic binding', 'reflection', 'source generators', 'additional files or XAML']) {
    assert.ok(!read({...index, fallback: [reason]}).restore(output));
  }
  assert.ok(!read(null).restore(output));
  env.GITHUB_RUN_NUMBER = '20';
  assert.ok(!read().restore(output));
  env.GITHUB_RUN_NUMBER = '21';
  writeFileSync(cache, '{}');
  assert.ok(!read().restore(output));
  env.GITHUB_REF = 'refs/tags/v1';
  assert.equal(read(), null);
  env.GITHUB_REF = 'refs/heads/main';
  env.BOOKPROOF_IMPACT = 'off';
  assert.equal(read(), null);
});

// #703. Even matching digests cannot authorize failed reports, missing results, foreign writers or mismatched modules.
test('only successful zero-finding evidence is admissible', t => {
  const {cache} = fixture(t);
  const record = JSON.parse(readFileSync(cache));
  for (const change of [{owner: 'another'}, {success: false}, {ref: 'refs/heads/other'}, {report: '{}'},
    {report: sarif.replace('[]', '[{"level":"warning"}]')}, {archive: 'bad'}]) {
    const data = JSON.stringify({...record, ...change});
    const matched = prefix(consumer.id) + createHash('sha256').update(data).digest('hex');
    assert.throws(() => trusted(data, matched, consumer.id));
  }
});

// #703. Compare decisions on the repository's package graph. Equivalent contracts are simulated, never CI evidence.
test('shared implementation changes expose isolated inspections without changing package scheduling', t => {
  const registry = require('../../../build/modules.json');
  const files = Object.fromEntries([...registry.modules.flatMap(m => [m, ...m.tests]), ...registry.contracts]
    .map(item => [item.project, ['100644', 'base']]));
  const baseline = plan(registry, files).modules;
  const producer = baseline.find(m => m.id === 'BookProof.Module.Core');
  const leaf = baseline.find(m => m.id === 'BookProof.Module.Workspaces.Print');
  const key = (entry, model) => keys(entry, model, tool).inspect;
  function measure(name, path, changedContract = false, bypass = false) {
    const start = performance.now();
    const entries = plan(registry, path ? {...files, [path]: ['100644', 'change']} : files).modules;
    let jobs = 0;
    let matches = 0;
    for (const [i, entry] of entries.entries()) {
      if (!bypass && entry.fingerprint === baseline[i].fingerprint) continue;
      jobs++;
      const model = changedContract ? {...index, context: digest('contract change')} : index;
      if (!bypass && key(entry, model) === key(baseline[i], index)) matches++;
    }
    t.diagnostic(name + ': ' + jobs + ' affected, ' + (entries.length - jobs) + ' unchanged, ' +
      matches + ' possible matches, ' + (performance.now() - start).toFixed(1) + ' ms');
    return {jobs, matches};
  }
  assert.deepEqual(measure('no-op'), {jobs: 0, matches: 0});
  assert.deepEqual(measure('leaf', leaf.project), {jobs: 1, matches: 0});
  const shared = measure('shared body', producer.project);
  assert.ok(shared.matches > 0);
  assert.equal(shared.matches, shared.jobs - 1);
  assert.deepEqual(measure('shared contract', producer.project, true), {jobs: shared.jobs, matches: 0});
  const full = {jobs: baseline.length, matches: 0};
  assert.deepEqual(measure('global', '.editorconfig'), full);
  assert.deepEqual(measure('release bypass', null, false, true), full);
});

// #703. Qodana has its own pinned image and scope. An absent digest or a manual run cannot reuse the report.
test('Qodana reuses a clean pinned scan only with the matching configuration', t => {
  const {env, read, output} = fixture(t);
  const policy = output + '.yaml';
  writeFileSync(policy, 'first');
  let runs = 0;
  const scan = () => { runs++; writeFileSync(output, sarif); };
  const step = read();
  step.scanQodana('pinned', policy, output, scan);
  step.finish(output, digest('second'), 12);
  env.IMPACT_MATCH = readFileSync(env.GITHUB_OUTPUT, 'utf8').trim().split('\n').at(-1).split('=')[1];
  rmSync(output);
  read().scanQodana('pinned', policy, output, scan);
  assert.equal(runs, 1);
  assert.equal(readFileSync(output, 'utf8'), sarif);
  read().scanQodana('changed', policy, output, scan);
  read().scanQodana(undefined, policy, output, scan);
  writeFileSync(policy, 'second');
  read().scanQodana('pinned', policy, output, scan);
  assert.equal(runs, 4);
  env.GITHUB_EVENT_NAME = 'workflow_dispatch';
  assert.equal(read(), null);
});

// #703. Replay one verified pair of reports. A tool-only miss must not evict its peer.
test('isolated tools invalidate independently while shared compiler inputs invalidate both', t => {
  const {env, read, output} = fixture(t);
  const root = join(output, '..');
  const policy = join(root, 'scope.yaml');
  const report = join(root, 'qodana.sarif');
  const receipt = join(root, '.bookproof/module-cache', consumer.id + '.impact.json');
  writeFileSync(policy, 'original scope');
  const first = read();
  assert.equal(first.restore(output), true);
  first.scanQodana('original image', policy, report, () => writeFileSync(report, sarif));
  first.finish(output, digest('verified pair'), 12);
  env.IMPACT_MATCH = readFileSync(env.GITHUB_OUTPUT, 'utf8').trim().split('\n').at(-1).split('=')[1];
  // Keep the same successful baseline throughout the matrix.
  delete env.GITHUB_OUTPUT;

  function verify(inspect, qodana, {entry, model, image = 'original image'} = {}) {
    const step = read(model, entry);
    rmSync(output, {force: true});
    rmSync(report);
    assert.equal(step.restore(output), inspect === 'skip');
    let scanned = false;
    step.scanQodana(image, policy, report, () => {
      scanned = true;
      writeFileSync(report, sarif);
    });
    assert.equal(scanned, qodana === 'run');
    assert.equal(readFileSync(report, 'utf8'), sarif);
    step.finish(output, digest('candidate'), 12);
    const decision = JSON.parse(readFileSync(receipt, 'utf8'));
    assert.deepEqual([decision.inspect, decision.qodana], [inspect, qodana]);
    return decision.qodanaReason;
  }

  // #703, run 2802. Workspaces.Print reused InspectCode but spent 91 seconds scanning without a separate reason.
  env.GITHUB_STEP_SUMMARY = join(root, 'summary');
  assert.equal(verify('skip', 'skip'), 'matching verified scan');
  assert.equal(verify('skip', 'run', {image: 'changed image'}), 'scanner image changed');
  assert.equal(verify('skip', 'run', {image: null}), 'scanner digest unavailable');
  writeFileSync(policy, 'updated scope');
  assert.equal(verify('skip', 'run'), 'scan policy changed');
  assert.match(readFileSync(env.GITHUB_STEP_SUMMARY, 'utf8'), /Scoped Qodana: executed — scan policy changed/);
  // #703. Real policy edits change the Git plan as well as the generated scanner configuration.
  const updated = modules('qodana.yaml')[1];
  assert.notEqual(updated.binary, modules()[1].binary);
  assert.notEqual(updated.fingerprint, modules()[1].fingerprint);
  verify('skip', 'run', {entry: updated});
  verify('run', 'run', {entry: updated, model: {...index, context: digest('changed compiler options')}});
  writeFileSync(policy, 'original scope');
  verify('skip', 'run', {entry: updated});
  writeFileSync(join(root, 'jb'), 'updated inspector');
  verify('run', 'skip');
  writeFileSync(join(root, 'jb'), 'inspector');

  const baseline = modules()[1];
  // #703. Archive text changes still require new packages and tests, even with an identical compiler model.
  for (const path of packageDocuments) {
    const entry = modules(path)[1];
    assert.notEqual(entry.binary, baseline.binary);
    assert.notEqual(entry.fingerprint, baseline.fingerprint);
    verify('skip', 'skip', {entry});
    verify('skip', 'run', {entry: {...entry, qodanaSource: undefined}});
    verify('skip', 'run', {entry, image: 'changed image'});
    verify('run', 'run', {entry: modules(path, [path])[1]});
    verify('run', 'run', {entry, model: {...index, context: digest('new generated inputs')}});
    verify('run', 'run', {entry: modules(path, undefined, '120000')[1]});
    assert.notEqual(modules(path, [path])[1].inspectSource, modules(undefined, [path])[1].inspectSource);
  }
  verify('run', 'run', {entry: modules('src/Consumer/README.md')[1]});
  const retest = modules(consumer.tests[0].project)[1];
  assert.notEqual(retest.fingerprint, baseline.fingerprint);
  assert.equal(retest.binary, baseline.binary);
  verify('skip', 'skip', {entry: retest});
  const dependent = modules('src/Shared/S.cs')[1];
  assert.notEqual(dependent.binary, baseline.binary);
  verify('skip', 'skip', {entry: dependent});
  assert.equal(verify('run', 'run', {entry: dependent, model: {...index, context: digest('new binding')}}), 'compiler inputs changed');
  verify('run', 'run', {entry: modules('src/Consumer/C.cs')[1]});
  verify('run', 'run', {entry: modules('.editorconfig')[1]});
  env.GITHUB_RUN_NUMBER = '20';
  assert.equal(verify('run', 'run'), 'periodic full comparison');
});

// #703. Review both mistakes without making a model's answer a CI verdict.
test('impact review samples both outcomes without replacement and reports disagreements', () => {
  const {sample, compare} = require('../../../scripts/impact-review.cjs');
  const rows = ['run', 'run', 'skip', 'skip'].map((action, owner) => ({owner, inspect: action, qodana: action}));
  const selected = sample(rows, () => 0);
  assert.deepEqual(selected.map(row => row.owner), [2, 0, 1]);
  const reviewed = compare(selected, [rows[0], rows[2], rows[0]]);
  assert.deepEqual(reviewed.map(item => item.verdict), ['Investigate inspect, qodana', 'Investigate inspect, qodana', 'Agrees']);
  assert.equal(compare(selected)[0].verdict, 'Uncertain');
  assert.equal(sample([]).length, 0);
});

// #703. The model predicts from the diff alone. A disagreement or outage must leave the package gate intact.
test('the advisory reviewer cannot see decisions, mutate receipts or require model availability', async t => {
  const {review} = require('../../../scripts/impact-review.cjs');
  const root = mkdtempSync(join(tmpdir(), 'impact-review-'));
  t.after(() => rmSync(root, {recursive: true, force: true}));
  mkdirSync(join(root, 'build'));
  writeFileSync(join(root, 'build/modules.json'), JSON.stringify({modules: [{...consumer, dependencies: [producer.id]}, producer]}));
  const evidence = join(root, 'module-evidence.json');
  writeFileSync(evidence, JSON.stringify({prepared: [consumer.id]}));
  const summary = {addHeading: () => summary, addRaw() {}, write() {}};
  const context = {repo: {owner: 'test', repo: 'app'}, payload: {repository: {private: false}, before: 'a'.repeat(40)}, eventName: 'push',
    sha: 'b'.repeat(40), ref: 'refs/heads/main'};
  const api = {context, core: {summary, notice() {}}, github: {rest: {repos: {compareCommitsWithBasehead: () =>
    ({data: {files: [{filename: 'src/Shared/S.cs', patch: 'public void Overload()'}]}})}}}};
  let prompt;
  await review(api, async (_, options) => {
    assert.equal(options.headers.Accept, 'application/vnd.github+json');
    assert.equal(options.headers['X-GitHub-Api-Version'], '2022-11-28');
    prompt = JSON.parse(options.body).messages[1].content;
    return Response.json({choices: [{message: {content: '{"predictions":{"BookProof.Module.Consumer":{"inspect":"run","qodana":"unknown"}}}'}}]});
  }, root);
  assert.match(prompt, /Overload/);
  assert.doesNotMatch(prompt, /verified package|"skip"/);
  const result = () => JSON.parse(readFileSync(evidence));
  assert.equal(result().impactReview.checks[0].verdict, 'Investigate inspect');
  // #703, run 2819. A missing worker receipt is unknown even when other modules have verified packages.
  assert.deepEqual(result().cacheRates.tests, {reused: 1, executed: 0, unknown: 1});
  assert.deepEqual(result().decisions.map(row => row.owner), [consumer.id]);
  // #703, run 2697. A partial response must not shift one prediction to a different package.
  writeFileSync(evidence, JSON.stringify({prepared: [consumer.id, producer.id]}));
  const predict = predictions => review(api, async () => Response.json({choices: [{message: {content: JSON.stringify({predictions})}}]}), root);
  await predict({[producer.id]: {inspect: 'skip', qodana: 'skip', extra: 'private response'}});
  const checks = result().impactReview.checks;
  assert.equal(checks.find(row => row.owner === producer.id).verdict, 'Agrees');
  assert.equal(checks.find(row => row.owner === consumer.id).verdict, 'Uncertain');
  assert.equal(result().impactReview.unavailable, 'Incomplete predictions (1/2 valid)');
  await predict({[consumer.id]: {inspect: 'skip', qodana: 'private response'}});
  assert.ok(result().impactReview.checks.every(row => row.verdict === 'Uncertain'));
  assert.doesNotMatch(readFileSync(evidence, 'utf8'), /private response/);
  writeFileSync(evidence, JSON.stringify({prepared: [consumer.id]}));
  // #675. A reused package may predate multiple superseded pushes. Use its own receipt.
  const cache = join(root, '.bookproof/module-cache');
  mkdirSync(cache, {recursive: true});
  const receipt = join(cache, consumer.id + '.1.0.0-ci.h' + '1'.repeat(32) + '.nupkg.json');
  const origin = 'c'.repeat(40);
  writeFileSync(receipt, JSON.stringify({source_commit: origin}));
  let compared;
  api.github.rest.repos.compareCommitsWithBasehead = ({basehead}) => {
    compared = basehead;
    return {data: {files: []}};
  };
  await review(api, async () => ({ok: false, status: 403}), root);
  assert.equal(compared, origin + '...' + context.sha);
  assert.equal(result().impactReview.checks[0].base, origin);
  assert.equal(result().impactReview.unavailable, 'GitHub Models HTTP 403');
  assert.equal(result().impactReview.checks[0].verdict, 'Uncertain');
  // #703, runs 2725–2732. An empty HTTP body is distinct from a model refusal or an invalid payload.
  assert.equal(result().impactReview.checks[0].compareUrl, 'https://github.com/test/app/compare/' + compared);
  let requests = 0;
  await review(api, async () => ++requests === 1 ? new Response('  ') : Response.json({choices: [
    {message: {content: JSON.stringify({predictions: {[consumer.id]: {inspect: 'skip', qodana: 'skip'}}})}}
  ]}), root);
  assert.equal(requests, 2);
  assert.equal(result().impactReview.checks[0].verdict, 'Agrees');
  // #703, run 2770. A failed transfer and a malformed envelope need different diagnostics.
  await review(api, async () => ({ok: true, async text() { throw Error('private response'); }}), root);
  assert.equal(result().impactReview.unavailable, 'Model response read failed');
  assert.doesNotMatch(readFileSync(evidence, 'utf8'), /private response/);
  for (const [payload, reason] of [['private response', 'Invalid response JSON'],
    ['{"private response":', 'Malformed model object'], ['\uFFFDprivate response', 'Invalid model response encoding'],
    [': private response', 'Unexpected model event stream'],
    ['{"error":{"message":"private response"}}', 'Model service error'], ['{}', 'Missing model choices']]) {
    requests = 0;
    await review(api, async () => { requests++; return new Response(payload); }, root);
    assert.equal(requests, 1);
    assert.equal(result().impactReview.unavailable, reason);
    assert.doesNotMatch(readFileSync(evidence, 'utf8'), /private response/);
  }
  // #675. A worker cache hit after preparation uses the same receipt as a prepared package.
  writeFileSync(evidence, JSON.stringify({prepared: []}));
  writeFileSync(join(cache, consumer.id + '.impact.json'), JSON.stringify({
    head: context.sha, owner: consumer.id, build: 'skip', inspect: 'skip', qodana: 'skip'
  }));
  compared = undefined;
  await review(api, async () => ({ok: false, status: 403}), root);
  assert.equal(compared, origin + '...' + context.sha);
  writeFileSync(evidence, JSON.stringify({prepared: [consumer.id]}));
  writeFileSync(receipt, 'invalid');
  await review(api, async () => Response.json({choices: []}), root);
  assert.equal(compared, context.payload.before + '...' + context.sha);
  assert.equal(result().impactReview.unavailable, 'Empty model response after retry');
  // #703, run 2704. A retry is advisory and cannot extend the deadline or override a refusal.
  const signals = [];
  await review(api, async (_, {signal}) => {
    signals.push(signal);
    const content = signals.length === 1 ? ' ' :
      JSON.stringify({predictions: {[consumer.id]: {inspect: 'skip', qodana: 'skip'}}});
    return Response.json({choices: [{message: {content}}]});
  }, root);
  assert.equal(signals.length, 2);
  assert.equal(signals[0], signals[1]);
  assert.equal(result().impactReview.checks[0].verdict, 'Agrees');
  let calls = 0;
  await review(api, async () => {
    calls++;
    return Response.json({choices: [{finish_reason: 'content_filter', message: {content: 'private response'}}]});
  }, root);
  assert.equal(calls, 1);
  assert.equal(result().impactReview.unavailable, 'Model declined sample');
  assert.equal(result().impactReview.checks[0].verdict, 'Uncertain');
  // #703. Keep local source in the bounded sample even after multiple dependency patches.
  api.github.rest.repos.compareCommitsWithBasehead = () => ({data: {files: [
    ...[1, 2, 3].map(id => ({filename: 'src/Shared/' + id + '.cs', patch: 'dependency'})),
    {filename: 'src/Consumer/C.cs', patch: 'local'}
  ]}});
  await review(api, async (_, options) => {
    prompt = JSON.parse(options.body).messages[1].content;
    return Response.json({choices: [{finish_reason: 'length', message: {content: '{'}}]});
  }, root);
  const [input] = JSON.parse(prompt);
  assert.equal(input.truncated, true);
  assert.equal(input.patches.length, 3);
  assert.equal(input.patches[0][1], 'local');
  assert.equal(result().impactReview.unavailable, 'Truncated model response');
  api.github.rest.repos.compareCommitsWithBasehead = () => {
    throw Object.assign(new Error('private response'), {status: 404});
  };
  await review(api, async () => assert.fail('No model call after a comparison failure'), root);
  assert.equal(result().impactReview.unavailable, 'GitHub compare HTTP 404');
  assert.doesNotMatch(readFileSync(evidence, 'utf8'), /private response/);
  assert.deepEqual(result().prepared, [consumer.id]);
  assert.deepEqual(result().cacheRates.tests, {reused: 1, executed: 0, unknown: 1});
  // #703. Even a batch with no usable decisions reports missing evidence without calling the model.
  writeFileSync(evidence, JSON.stringify({prepared: []}));
  rmSync(join(cache, consumer.id + '.impact.json'));
  await review(api, async () => assert.fail('No model call without decisions'), root);
  assert.deepEqual(result().cacheRates.build, {reused: 0, executed: 0, unknown: 2});
});

// #703. A manual comparison needs worker evidence even when the advisory service is disabled.
test('manual impact reports distinguish forced builds, prepared packages and unknown inputs offline', async t => {
  const {review} = require('../../../scripts/impact-review.cjs');
  const {suffix} = require('./modules.cjs');
  const root = mkdtempSync(join(tmpdir(), 'manual-impact-'));
  t.after(() => rmSync(root, {recursive: true, force: true}));
  mkdirSync(join(root, 'build'));
  writeFileSync(join(root, 'build/modules.json'), JSON.stringify({modules: [producer, consumer]}));
  const path = join(root, 'module-evidence.json');
  const sha = 'a'.repeat(40);
  const context = {sha, ref: 'refs/heads/main', eventName: 'workflow_dispatch',
    payload: {repository: {private: false}, inputs: {rebuild_modules: 'true'}}};
  const summary = {addHeading: () => summary, addRaw() {}, write() {}};
  const job = {name: producer.id + suffix, head_sha: sha, conclusion: 'success', steps: [
    {name: "Restore this module's package and receipt", conclusion: 'skipped'},
    {name: 'Clean, inspect, build and test the module', conclusion: 'success'}]};
  async function measure(prepared) {
    writeFileSync(path, JSON.stringify({jobs: [job], prepared}));
    await review({context, core: {summary}}, () => assert.fail('unexpected model call'), root);
    const result = JSON.parse(readFileSync(path));
    assert.equal(result.impactReview, undefined);
    return result;
  }
  const forced = await measure([]);
  assert.deepEqual(forced.cacheRates.tests, {executed: 1, reused: 0, unknown: 1});
  assert.equal(forced.decisions[0].reason, 'forced rebuild');
  job.head_sha = 'b'.repeat(40);
  assert.deepEqual((await measure([])).decisions, []);
  context.payload.inputs.rebuild_modules = 'false';
  job.head_sha = sha;
  const warm = await measure([consumer.id]);
  assert.deepEqual(warm.cacheRates.build, {executed: 0, reused: 1, unknown: 1});
  assert.equal(warm.decisions[0].owner, consumer.id);

  // #703. A manual worker on a warm revision may inherit the earlier push's semantic cache decision.
  const folder = join(root, '.bookproof/module-cache');
  mkdirSync(folder, {recursive: true});
  const receipt = join(folder, producer.id + '.1.0.0-ci.h' + 'a'.repeat(32) + '.nupkg.json');
  const file = join(folder, producer.id + '.impact.json');
  const base = 'b'.repeat(40);
  const previous = {owner: producer.id, head: sha, base, inspect: 'skip', qodana: 'skip', build: 'skip'};
  writeFileSync(file, JSON.stringify({...previous, reason: 'unchanged source and consumed compiler contracts'}));
  job.steps[0].conclusion = 'success';
  job.steps.push({name: 'Restore scoped inspection and symbol index', conclusion: 'skipped'});
  assert.deepEqual((await measure([])).decisions, []);
  writeFileSync(receipt, JSON.stringify({source_commit: sha}));
  const fresh = await measure([]);
  assert.equal(fresh.decisions[0].reason, 'manual source verification');
  assert.equal(fresh.cacheRates.inspect.executed, 1);
  writeFileSync(receipt, JSON.stringify({source_commit: base}));
  assert.deepEqual((await measure([])).decisions, []);
  writeFileSync(file, JSON.stringify({...previous, reason: 'verified binary with fresh tests'}));
  const testsOnly = await measure([]);
  assert.equal(testsOnly.cacheRates.build.reused, 1);
  assert.equal(testsOnly.cacheRates.tests.executed, 1);
  job.steps[1].conclusion = 'skipped';
  assert.deepEqual((await measure([])).decisions, []);
  job.steps.push({name: 'Verify cached package and its tested dependencies', conclusion: 'success'},
    {name: 'Publish verified package for dependent modules', conclusion: 'success'});
  assert.equal((await measure([])).cacheRates.tests.reused, 1);
  job.conclusion = 'failure';
  assert.deepEqual((await measure([])).decisions, []);
});

// #703. An independent class in the producer is first mentioned five edges later.
// All consumers see the transitive producer, including the four unchanged intermediaries.
test('only the fifth consumer binds the added class', () => {
  const configuration = digest('SDK');
  const base = {configuration, namespaces: {'A.cs': 'Existing'}, files: {'A.cs': digest('class A {}')}, classes: {'A.cs': 'A'}};
  const added = {configuration, namespaces: {...base.namespaces, 'New.cs': 'Existing'}, files: {...base.files, 'New.cs': digest('class New {}')},
    classes: {...base.classes, 'New.cs': 'New'}};
  const producer = surface => ({assembly: 'Producer.dll', contract: digest(surface), surface});
  const before = {Producer: producer(base)}, after = {Producer: producer(added)};
  for (let level = 1; level <= 5; level++) {
    assert.equal(compatible(before, after, level === 5 ? ['New'] : ['A']), level < 5);
    before[level] = after[level] = {assembly: level + '.dll', contract: digest(level)};
  }
  for (const unsafe of [{...added, namespaces: {'New.cs': 'Shadow'}},
    {...added, configuration: digest('new SDK')}, {...added, classes: {}},
    {...added, files: {...added.files, 'A.cs': digest('changed contract')}}]) {
    assert.ok(!compatible(before, {...after, Producer: producer(unsafe)}, []));
  }
  assert.ok(!compatible(after, before, []));
  assert.ok(!compatible(before, {}, []));
});

// #703. Exercise the real cache path before loading Roslyn. A changed upstream archive with equal
// contracts may supply the old DLL, never the old runtime test receipt or an unchecked archive.
function binaryFixture(t, bundle = false) {
  const {env, cache, output} = fixture(t);
  const root = join(cache, '../../..');
  const folder = join(root, '.bookproof');
  for (const name of ['module-upstream', 'modules']) mkdirSync(join(folder, name), {recursive: true});
  const sha = data => createHash('sha256').update(data).digest('hex');
  const source = join(root, 'resharper');
  const image = 'pinned';
  const upstream = (shared, bytes, contract) => {
    const file = join(folder, 'module-upstream', shared.id + '.' + shared.version + '.nupkg');
    writeFileSync(file, bytes);
    writeFileSync(file + '.json', JSON.stringify({sha256: sha(bytes),
      reference: {assembly: 'Shared.dll', implementation: sha(bytes), contract}}));
  };
  const previous = modules(), next = modules('src/Shared/S.cs');
  // #2507. Every real consumer reaches the analyzer-only generator through its graph.
  const generator = {id: 'BookProof.Module.Generators', version: '1.0.0'};
  for (const entries of [previous, next]) {
    entries[0].dependencies = [generator.id];
    if (bundle) entries[1].assets = ['lib/net11.0/Consumer.dll', 'lib/net11.0/Renderer.dll', 'notices/Renderer/LICENSE'];
    entries.push(generator);
  }
  const analyzer = join(folder, 'module-upstream', generator.id + '.' + generator.version + '.nupkg');
  function generatorReceipt(bytes) {
    writeFileSync(analyzer, bytes);
    writeFileSync(analyzer + '.json', JSON.stringify({sha256: sha(bytes), reference: null}));
  }
  generatorReceipt('generator');
  function prepare(entries) {
    return impact(root, entries[1], env, join(root, 'jb'), () => {}, entries);
  }
  upstream(previous[0], 'first', digest('api'));
  const archive = join(folder, 'module-cache', consumer.id + '.' + previous[1].version + '.nupkg');
  writeFileSync(archive, 'binary');
  writeFileSync(archive + '.json', JSON.stringify(bundle ? {reference: null, sha256: sha('binary'), source_commit: env.GITHUB_SHA,
    fingerprint: previous[1].fingerprint, binary: previous[1].binary} : {reference: {assembly: 'Consumer.dll',
    contract: digest('consumer'), implementation: sha('library')}}));
  writeFileSync(join(folder, 'impact/index.json'), JSON.stringify({...index, identifiers: ['Use']}));
  writeFileSync(source, 'config');
  writeFileSync(output, sarif);
  const step = prepare(previous);
  step.prepare();
  step.scanQodana(image, source, output, () => {});
  step.finish(output, sha('binary'));
  env.IMPACT_MATCH = readFileSync(env.GITHUB_OUTPUT, 'utf8').trim().split('\n').at(-1).split('=')[1];
  upstream(next[0], 'second', digest('api'));
  const calls = [];
  const bind = (policy = 'config') => prepare(next).bind((...args) => calls.push(args), () => ({image, policy}));
  return {root, env, cache, output, folder, source, image, previous, next, upstream, prepare, sha, calls, bind, generatorReceipt, analyzer};
}

// #703. A replay can reproduce the exact same package while restoring evidence that was missing from the cache.
test('repair incomplete binary evidence even when both source reports still match', t => {
  for (const damage of ['missing', 'corrupt', 'legacy']) {
    const bundle = damage === 'legacy';
    const {previous, env, cache, folder, source, image, output, prepare, sha, calls, bind} = binaryFixture(t, bundle);
    const binary = join(folder, 'semantic-cache/binary.nupkg');
    if (bundle) {
      const record = JSON.parse(readFileSync(cache));
      delete record.bundle;
      writeFileSync(cache, JSON.stringify(record));
      env.IMPACT_MATCH = prefix(consumer.id, record.local) + sha(readFileSync(cache));
    } else if (damage === 'missing') rmSync(binary);
    else writeFileSync(binary, 'corrupt archive');
    env.GITHUB_SHA = 'd'.repeat(40);
    const step = prepare(previous);
    assert.equal(bind(), undefined);
    assert.deepEqual(calls, []);
    step.prepare();
    assert.equal(step.restore(output), true);
    step.scanQodana(image, source, output, assert.fail);
    const receipt = join(folder, 'module-cache', consumer.id + '.' + previous[1].version + '.nupkg.json');
    writeFileSync(receipt, JSON.stringify({...JSON.parse(readFileSync(receipt)), source_commit: env.GITHUB_SHA}));
    step.finish(output, sha('binary'), 0);
    assert.equal(readFileSync(binary, 'utf8'), 'binary');
    env.IMPACT_MATCH = readFileSync(env.GITHUB_OUTPUT, 'utf8').trim().split('\n').at(-1).split('=')[1];
    const restored = env.GITHUB_SHA;
    env.GITHUB_SHA = 'e'.repeat(40);
    assert.equal(bind(), restored);
  }
});

// #703. In 2802 Print bundled PeachPDF. No single reference DLL describes the whole package.
test('reuse a verified multi-assembly leaf only as a unit with identical contracts and fresh tests', t => {
  const {env, cache, folder, next, upstream, sha, calls, bind} = binaryFixture(t, true);
  const revision = env.GITHUB_SHA;
  env.GITHUB_SHA = 'e'.repeat(40);
  assert.equal(bind(), revision);
  assert.deepEqual(calls, [['bind', revision, sha('binary')]]);
  assert.equal(JSON.parse(readFileSync(cache)).reference, null);
  assert.equal(JSON.parse(readFileSync(join(folder, 'module-cache', consumer.id + '.impact.json'))).head, env.GITHUB_SHA);
  assert.throws(() => readFileSync(join(folder, 'modules/rebound.json')), {code: 'ENOENT'});
  assert.equal(bind('changed policy'), undefined);
  next.push({id: 'App', dependencies: [consumer.id]});
  assert.equal(bind(), undefined);
  next.pop();
  const local = next[1].local;
  next[1].local = digest('new submodule revision');
  assert.equal(bind(), undefined);
  next[1].local = local;
  upstream(next[0], 'third', digest('changed API'));
  assert.equal(bind(), undefined);
  upstream(next[0], 'fourth', digest('api'));
  writeFileSync(join(folder, 'semantic-cache/binary.nupkg'), 'changed renderer');
  assert.equal(bind(), undefined);
  assert.equal(calls.length, 1);
});

// #703. A changed unused contract still needs a compiler replay. Its verified replacement must serve the next edit.
test('refresh the verified binary after a compiler replay restores both inspection reports', t => {
  const {env, cache, output, folder, source, image, next, upstream, prepare, sha, calls, bind} = binaryFixture(t);
  const contract = digest('unused declaration changed');
  upstream(next[0], 'third', contract);
  env.GITHUB_SHA = 'd'.repeat(40);
  const step = prepare(next);
  assert.equal(step.bind(assert.fail, assert.fail), undefined);
  step.prepare();
  assert.equal(step.restore(output), true);
  step.scanQodana(image, source, output, assert.fail);
  const archive = join(folder, 'module-cache', consumer.id + '.' + next[1].version + '.nupkg');
  writeFileSync(archive, 'new package');
  writeFileSync(archive + '.json', JSON.stringify({reference: {assembly: 'Consumer.dll',
    contract: digest('consumer'), implementation: sha('updated library')}}));
  const key = () => readFileSync(env.GITHUB_OUTPUT, 'utf8').trim().split('\n').at(-1).split('=')[1];
  step.finish(output, sha('new package'));
  assert.notEqual(key(), env.IMPACT_MATCH);
  env.IMPACT_MATCH = key();
  assert.equal(JSON.parse(readFileSync(cache)).references[producer.id].contract, contract);
  upstream(next[0], 'fourth', contract);
  const revision = env.GITHUB_SHA;
  env.GITHUB_SHA = 'e'.repeat(40);
  assert.equal(bind(), revision);
  assert.deepEqual(calls, [['bind', revision, sha('new package')]]);
  upstream(next[0], 'fifth', digest('different contract'));
  assert.equal(bind(), undefined);
});

// #703. A reuse decision must retain the archive, reference proofs and tool policy.
test('binary reuse requires current tool policy, verified bytes and a matching upstream surface', t => {
  const {root, env, output, folder, next, upstream, prepare, sha, calls, bind, generatorReceipt, analyzer} = binaryFixture(t);
  assert.equal(bind('other'), undefined);
  generatorReceipt('updated generator');
  assert.equal(bind(), undefined);
  writeFileSync(analyzer, 'tampered');
  assert.equal(bind(), undefined);
  generatorReceipt('generator');
  assert.equal(bind(), env.GITHUB_SHA);
  assert.deepEqual(calls, [['bind', env.GITHUB_SHA, sha('binary')]]);
  const decision = () => JSON.parse(readFileSync(join(folder, 'module-cache', consumer.id + '.impact.json'), 'utf8'));
  assert.deepEqual(decision().changedReferences, []);
  upstream(next[0], 'third', digest('overload'));
  const miss = prepare(next);
  assert.equal(miss.bind(() => assert.fail('reused a changed contract')), undefined);
  env.GITHUB_STEP_SUMMARY = join(root, 'summary');
  delete env.GITHUB_OUTPUT;
  writeFileSync(join(folder, 'impact/index.json'), JSON.stringify({...index, context: digest('overload')}));
  miss.prepare();
  miss.finish(output, sha('candidate'));
  assert.equal(decision().changed, 0);
  assert.equal(decision().inspect, 'run');
  assert.deepEqual(decision().changedReferences, [producer.id]);
  assert.ok(readFileSync(env.GITHUB_STEP_SUMMARY, 'utf8').includes('Changed upstream contracts: ' + producer.id));
  upstream(next[0], 'fourth', digest('api'));
  writeFileSync(join(folder, 'semantic-cache/binary.nupkg'), 'changed');
  assert.equal(bind(), undefined);
  assert.equal(calls.length, 1);
});

// #703. A binary hit reuses source checks but must not receive credit for fresh tests.
// A missing worker or a partial decision must not silently improve the reported rate.
test('module cache rates distinguish whole packages, retests, analysis hits and missing evidence', t => {
  const {cacheRates} = require('../../../scripts/impact-review.cjs');
  const rows = [
    {inspect: 'skip', qodana: 'skip', build: 'skip', reason: 'verified package'},
    {inspect: 'skip', qodana: 'skip', build: 'skip', reason: 'verified binary with fresh tests'},
    {inspect: 'skip', qodana: 'run', reason: 'identical source and compiler reference contracts'},
    {inspect: 'run', qodana: 'run', reason: 'cold cache'}
  ];
  const rates = cacheRates(rows, 5);
  assert.deepEqual(rates.inspect, {reused: 3, executed: 1, unknown: 1});
  assert.deepEqual(rates.qodana, {reused: 2, executed: 2, unknown: 1});
  assert.deepEqual(rates.build, rates.qodana);
  assert.deepEqual(rates.cleanup, rates.build);
  assert.deepEqual(rates.codeql, rates.build);
  assert.deepEqual(rates.packaging, rates.build);
  assert.deepEqual(rates.tests, {reused: 1, executed: 3, unknown: 1});
  // #703. A dependency-only rebind saves compilation, but still creates a new archive and tests it.
  const {folder, bind, env} = binaryFixture(t);
  assert.equal(bind(), env.GITHUB_SHA);
  const decision = JSON.parse(readFileSync(join(folder, 'module-cache', consumer.id + '.impact.json')));
  const rebound = cacheRates([decision], 1);
  assert.equal(rebound.packaging.executed, 1);
  assert.equal(rebound.tests.executed, 1);
  assert.equal(rebound.build.reused, 1);
  assert.equal(rebound.codeql.reused, 1);
  const incomplete = cacheRates([{build: 'skip'}], 1);
  assert.equal(incomplete.packaging.unknown, 1);
  assert.equal(incomplete.tests.unknown, 1);
  assert.deepEqual(cacheRates([], 0).tests, {reused: 0, executed: 0, unknown: 0});
});

// #703. The changed type can be several projects below its caller. A move out of the caller also changes its inputs.
test('impact samples follow indirect dependencies, prefer local moves and bound diff excerpts', () => {
  const {reviewDiff} = require('../../../scripts/impact-review.cjs');
  const middle = {...producer, id: 'Middle', project: 'src/Middle/M.csproj', dependencies: [producer.id]};
  const graph = [producer, middle, {...consumer, dependencies: [middle.id]}];
  const files = Array.from({length: 299}, (_, i) => ({filename: 'src/Shared/' + i + '.cs', patch: 'x'.repeat(1000)}));
  files.push({filename: 'src/Other/File.cs', previous_filename: 'src/Consumer/File.cs'});
  const {scope, sample} = reviewDiff(graph, consumer.id, files);
  assert.deepEqual(scope, {local: 1, tests: 0, upstream: 299, modules: [consumer.id, producer.id], limited: true});
  assert.equal(sample.patches[0][2], 'src/Consumer/File.cs');
  assert.equal(sample.patches[1][1].length, 950);
  assert.equal(sample.patches.length, 3);
  assert.equal(sample.files.length, 14);
  assert.equal(sample.truncated, true);
});

// #703. The Print engine is pinned outside src. Shared fixtures invalidate tests, not source inspections.
test('impact review recognizes shared inputs, renamed pins and test-only changes', () => {
  const {reviewDiff} = require('../../../scripts/impact-review.cjs');
  const graph = [{...producer, inputs: ['samples', 'external/PeachPDF', 'tests/ProducerFixtures']},
    {...consumer, dependencies: [producer.id], inputs: ['samples/revision.epub', 'tests/Fixtures', 'build/test-host']}];
  const files = ['samples/revision.epub', 'external/PeachPDF-copy', 'tests/Fixtures/Book.cs',
    'tests/Consumer/Case.cs', 'tests/ProducerFixtures/Case.cs', 'build/test-host/Props.targets'].map(filename => ({filename}));
  files.push({filename: 'external/new', previous_filename: 'external/PeachPDF'});
  const {scope, sample} = reviewDiff(graph, consumer.id, files);
  assert.deepEqual(scope, {local: 1, tests: 3, upstream: 1, modules: [consumer.id, producer.id], limited: false});
  assert.equal(sample.testOnlyFiles, 3);
  assert.deepEqual(sample.patches.map(([name]) => name), ['samples/revision.epub', 'external/new']);
  assert.equal(reviewDiff(graph, producer.id, files).scope.local, 2);
});

// #703, run 2742. Preserve the independent evidence when GitHub Models supplies an invalid envelope.
test('a local edit in a fully restored package still triggers a notice without a model', async t => {
  const {review} = require('../../../scripts/impact-review.cjs');
  const root = mkdtempSync(join(tmpdir(), 'impact-offline-'));
  t.after(() => rmSync(root, {recursive: true, force: true}));
  mkdirSync(join(root, 'build'));
  writeFileSync(join(root, 'build/modules.json'), JSON.stringify({modules: [consumer, producer]}));
  const file = join(root, 'module-evidence.json');
  writeFileSync(file, JSON.stringify({prepared: [consumer.id, producer.id]}));
  const context = {repo: {owner: 'test', repo: 'app'}, eventName: 'push', ref: 'refs/heads/main',
    sha: 'b'.repeat(40), payload: {repository: {private: false}, before: 'a'.repeat(40)}};
  const notices = [];
  const summary = {addHeading: () => summary, addRaw() {}, write() {}};
  let requests = 0;
  const repos = {compareCommitsWithBasehead() {
    requests++;
    return {data: {files: [{filename: 'src/Consumer/New.cs', patch: 'private text'}, {filename: 'tests/Shared/Test.csproj'}]}};
  }};
  await review({context, core: {summary, notice: text => notices.push(text)}, github: {rest: {repos}}},
    async () => new Response('not JSON'), root);
  assert.equal(requests, 1);
  const evidence = readFileSync(file, 'utf8');
  assert.doesNotMatch(evidence, /private text/);
  const {impactReview, cacheRates} = JSON.parse(evidence);
  assert.equal(impactReview.checks.find(row => row.owner === consumer.id).scope.local, 1);
  assert.ok(notices.some(text => text.includes('Investigate local changes')));
  assert.ok(notices.some(text => text.includes('Investigate test changes')));
  assert.equal(impactReview.checks.find(row => row.owner === producer.id).scope.tests, 1);
  assert.equal(cacheRates.build.reused, 2);
});

// #703. A deleted producer commit must not discard a slower, successful comparison for another package.
test('the advisory reviewer isolates failed comparisons and ignores unsolicited predictions for them', async t => {
  const {review} = require('../../../scripts/impact-review.cjs');
  const root = mkdtempSync(join(tmpdir(), 'impact-partial-'));
  t.after(() => rmSync(root, {recursive: true, force: true}));
  const cache = join(root, '.bookproof/module-cache');
  mkdirSync(cache, {recursive: true});
  mkdirSync(join(root, 'build'));
  writeFileSync(join(root, 'build/modules.json'), JSON.stringify({modules: [consumer, producer]}));
  const file = join(root, 'module-evidence.json');
  writeFileSync(file, JSON.stringify({prepared: [producer.id, consumer.id]}));
  const origin = 'c'.repeat(40);
  writeFileSync(join(cache, producer.id + '.1.0.0-ci.h' + '1'.repeat(32) + '.nupkg.json'), JSON.stringify({source_commit: origin}));
  const context = {repo: {owner: 'test', repo: 'app'}, eventName: 'push', ref: 'refs/heads/main',
    sha: 'b'.repeat(40), payload: {repository: {private: false}, before: 'a'.repeat(40)}};
  const repos = {async compareCommitsWithBasehead({basehead}) {
    if (basehead.startsWith(origin)) throw Object.assign(Error('private error'), {status: 404});
    await new Promise(resolve => setImmediate(resolve));
    return {data: {files: [{filename: 'src/Consumer/Changed.cs'}]}};
  }};
  const summary = {addHeading: () => summary, addRaw() {}, write() {}};
  const notices = [];
  let sent;
  await review({context, core: {summary, notice: text => notices.push(text)}, github: {rest: {repos}}},
    async (_, options) => {
      sent = JSON.parse(JSON.parse(options.body).messages[1].content).map(row => row.owner);
      const skip = {inspect: 'skip', qodana: 'skip'};
      const content = JSON.stringify({predictions: {[consumer.id]: skip, [producer.id]: skip}});
      return Response.json({choices: [{message: {content}}]});
    }, root);
  assert.deepEqual(sent, [consumer.id]);
  const evidence = readFileSync(file, 'utf8');
  const {checks} = JSON.parse(evidence).impactReview;
  const missing = checks.find(row => row.owner === producer.id);
  assert.equal(missing.verdict, 'Uncertain');
  assert.equal(missing.alert, 'GitHub compare HTTP 404');
  assert.ok(notices.some(text => text.includes(producer.id) && text.includes(missing.alert)));
  const verified = checks.find(row => row.owner === consumer.id);
  assert.equal(verified.scope.local, 1);
  assert.equal(verified.verdict, 'Agrees');
  assert.match(verified.alert, /local changes/);
  assert.doesNotMatch(evidence + notices.join(), /private error/);
});

// #703. A newer edit must not hide an older matching inspection after a revert.
test('the worker prefers local input matches but still verifies legacy and restored records', t => {
  const {worker} = require('../../../scripts/module-worker.cjs');
  const {cache, env, output, read} = fixture(t);
  const lookup = entries => {
    const outputs = {};
    worker(join(output, '..'), consumer.id, {modules: entries}, {RUNNER_TEMP: tmpdir()}, () => '{}')
      .key({setOutput: (name, value) => outputs[name] = value});
    return outputs.inspection;
  };
  const original = lookup(modules());
  const edited = lookup(modules('src/Consumer/C.cs'));
  const bytes = readFileSync(cache);
  const hash = createHash('sha256').update(bytes).digest('hex');
  assert.equal(env.IMPACT_MATCH, original + hash);
  assert.notEqual(original, edited);
  assert.equal(lookup(modules('src/Shared/S.cs')), original);
  assert.throws(() => trusted(bytes, edited + hash, consumer.id), /integrity/);
  assert.throws(() => trusted(bytes, original + digest('tampered'), consumer.id), /integrity/);
  env.IMPACT_MATCH = prefix(consumer.id) + hash;
  assert.ok(read().restore(output));
  assert.ok(!read({...index, context: digest('other references')}).restore(output));
});

// #703, run 2753. The single Android commit hid the UI changes of the superseded push.
test('fresh samples use the latest earlier main composition without overriding producer evidence', async t => {
  const {review} = require('../../../scripts/impact-review.cjs');
  const root = mkdtempSync(join(tmpdir(), 'impact-superseded-'));
  t.after(() => rmSync(root, {recursive: true, force: true}));
  const folder = join(root, '.bookproof/module-cache');
  mkdirSync(folder, {recursive: true});
  mkdirSync(join(root, 'build'));
  writeFileSync(join(root, 'build/modules.json'), JSON.stringify({modules: [consumer, producer]}));
  const file = join(root, 'module-evidence.json');
  writeFileSync(file, JSON.stringify({prepared: [producer.id]}));
  const sha = 'a'.repeat(40), before = 'b'.repeat(40), earlier = 'c'.repeat(40), source = 'd'.repeat(40);
  const context = {ref: 'refs/heads/main', eventName: 'push', runId: 8, sha,
    repo: {owner: 'test', repo: 'app'}, payload: {repository: {id: 1, private: false}, before}};
  writeFileSync(join(folder, consumer.id + '.impact.json'), JSON.stringify({
    owner: consumer.id, head: sha, inspect: 'run', qodana: 'run'}));
  writeFileSync(join(folder, producer.id + '.1.0.0-ci.h' + '1'.repeat(32) + '.nupkg.json'), JSON.stringify({source_commit: source}));
  const run = {id: 4, head_sha: earlier, repository_id: 1, head_repository_id: 1, head_branch: 'main'};
  const actions = {listArtifactsForRepo({name}) {
    assert.equal(name, 'bookproof-module-composition');
    const other = {...run, head_sha: before};
    const runs = [null, {...other, id: 3}, {...other, id: 9}, {...other, id: 8}, {...other, id: 7, head_branch: 'feature'},
      {...other, id: 6, head_repository_id: 2}, run];
    return {data: {artifacts: runs.map(workflow_run => ({workflow_run}))}};
  }};
  const summary = {addHeading: () => summary, addRaw() {}, write() {}};
  const repos = {compareCommitsWithBasehead: () => ({data: {files: []}})};
  const api = {context, core: {summary, notice() {}}, github: {rest: {actions, repos}}};
  const result = () => JSON.parse(readFileSync(file)).impactReview;
  await review(api, async () => new Response('data: private body'), root);
  assert.equal(result().unavailable, 'Unexpected model event stream');
  assert.equal(result().previous, earlier);
  for (const row of result().checks) {
    assert.ok(row.compareUrl.endsWith((row.owner === producer.id ? source : earlier) + '...' + sha));
  }
  actions.listArtifactsForRepo = () => { throw Error('offline'); };
  await review(api, async () => new Response('<html>private body</html>'), root);
  assert.equal(result().unavailable, 'Unexpected model markup');
  assert.ok(result().checks.find(row => row.owner === consumer.id).compareUrl.endsWith(before + '...' + sha));
  assert.doesNotMatch(readFileSync(file, 'utf8'), /private body/);
});

// #703, run 2819. Failed composition keeps its partial report without allowing promotion.
test('only the advisory report and evidence upload survive a failed module gate', () => {
  const workflow = readFileSync(join(__dirname, '../../workflows/build.yml'), 'utf8');
  const steps = workflow.split('\n      - ');
  const gate = steps.findIndex(step => step.startsWith('name: Summarize this attempt'));
  assert.ok(gate >= 0);
  assert.match(steps[gate], /writeFileSync\('module-evidence.json'.*\n\s+core.setOutput\('written', 'true'\)/);
  const review = steps[gate + 1];
  assert.match(review, /github\.ref == 'refs\/heads\/main'/);
  assert.match(review, /github\.event_name == 'push' && github\.event\.repository\.private == false/);
  for (const step of [review, steps[gate + 2]]) {
    assert.match(step, /!cancelled\(\) && steps\.evidence\.outputs\.written == 'true'/);
  }
  const lock = steps.find(step => step.startsWith('name: Verify receipts and lock'));
  assert.ok(lock);
  assert.doesNotMatch(lock, /always\(|!cancelled\(|failure\(/);
});

// #703. The sampler prefers a hit then a miss. Neither that order nor response fields should prime a second reviewer.
test('blind impact review retains only the sampled owners and their own comparison ranges', () => {
  const {blindReview} = require('../../../scripts/impact-review.cjs');
  const head = 'a'.repeat(40), base = 'b'.repeat(40), previous = 'c'.repeat(40);
  const prefix = 'https://github.com/VasoliChatGPTOrg/BookProof/compare/';
  const first = {owner: producer.id, compareUrl: prefix + base + '...' + head, inspect: 'skip', reason: 'verified package'};
  const second = {owner: consumer.id, compareUrl: prefix + previous + '...' + head, verdict: 'Agrees', expected: {qodana: 'run'}};
  const review = (...checks) => blindReview({impactReview: {head, checks, unavailable: 'private response'}});
  const expected = [{owner: consumer.id, range: previous + '...' + head}, {owner: producer.id, range: base + '...' + head}];
  assert.deepEqual(review(first, second), expected);
  assert.deepEqual(review(second, first), expected);
  assert.throws(() => review(), /sample/);
  assert.throws(() => review(first, first), /sample/);
  for (const change of [{owner: 'invalid'}, {owner: [producer.id]}, {compareUrl: [first.compareUrl]},
    {compareUrl: undefined}, {compareUrl: first.compareUrl + '/extra'},
    {compareUrl: prefix + base + '...' + previous}, {compareUrl: 'https://example.com/' + base + '...' + head}])
    assert.throws(() => review({...first, ...change}), /sample/);
});

// #703, clean 2914. Prepare a future hit without trusting even a supplied cache key on a manual rebuild.
test('manual clean verification only writes evidence for later main pushes', t => {
  const {env, read, output, cache} = fixture(t);
  env.GITHUB_EVENT_NAME = 'workflow_dispatch';
  env.BOOKPROOF_IMPACT = 'observe';
  env.GITHUB_SHA = 'b'.repeat(40);
  const fresh = read();
  assert.equal(fresh.restore(output), false);
  const policy = output + '.yaml';
  writeFileSync(policy, 'policy');
  fresh.scanQodana('pinned', policy, output, () => writeFileSync(output, sarif));
  fresh.finish(output, digest('manual'));
  assert.equal(JSON.parse(readFileSync(cache)).commit, env.GITHUB_SHA);
  env.IMPACT_MATCH = readFileSync(env.GITHUB_OUTPUT, 'utf8').trim().split('\n').at(-1).split('=')[1];
  env.BOOKPROOF_IMPACT = 'reuse';
  assert.equal(read(), null);
  env.GITHUB_EVENT_NAME = 'push';
  env.GITHUB_SHA = 'c'.repeat(40);
  const next = read();
  assert.equal(next.restore(output), true);
  next.scanQodana('pinned', policy, output, () => assert.fail('Repeated the verified scan'));
  env.GITHUB_EVENT_NAME = 'workflow_dispatch';
  env.BOOKPROOF_IMPACT = 'observe';
  env.GITHUB_REF = 'refs/heads/other';
  assert.equal(read(), null);
});
