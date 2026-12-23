// #666. Preserve the history safeguards from test_build_lifecycle when using the runner's Octokit client.
const {test} = require('node:test');
const assert = require('node:assert/strict');
const {activeWorkflows, protectedIds, candidates, oldReleases, clean} = require('./retention.cjs');
const run = (id, changes) => ({id, workflow_id: 22, run_number: id, run_attempt: 1, head_branch: 'main',
  path: '.github/workflows/build.yml', status: 'completed', conclusion: 'success', display_title: 'Build', ...changes});
const release = id => ({id, draft: false, tag_name: 'build-' + id, created_at: '2026-01-0' + id});
const missing = () => { throw Object.assign(Error('Missing'), {status: 404}); };

test('Keep main evidence, separate review results, current run, pins, live runs and failures since success', () => {
  const fail = {conclusion: 'failure'};
  const runs = [run(1), run(2), run(3), run(4, fail), run(5, fail), run(6, {conclusion: 'cancelled'}),
    run(7, {...fail, display_title: '[keep]'}), run(8, fail), run(9, {status: 'queued'}), run(10, {head_branch: 'feature'}),
    run(11, {display_title: '[cleanup-review]'}), run(12, {status: 'in_progress'}),
    run(13, {workflow_id: 30, ...fail}), run(14, {workflow_id: 30, ...fail}), run(15, {workflow_id: 30}),
    run(16, {workflow_id: 40, ...fail}), run(17, {workflow_id: 40, ...fail})];
  assert.deepEqual(candidates(runs, protectedIds(2, '1, 41000\n88'), activeWorkflows()).map(item => item.id),
    [10, 6, 5, 4, 14, 13, 16]);
  assert.throws(() => protectedIds(2, '3, oops'));
  assert.throws(() => protectedIds(2, '0'));
  assert.deepEqual(candidates([], new Set(), activeWorkflows()), []);
});

// #673. A later module-only success must not remove the latest integration evidence.
test('Keep the last rehearsal and a newer failure independently of regular builds', () => {
  const rehearsal = {event: 'workflow_dispatch', display_title: 'BookProof main build [verify-only]'};
  const runs = [run(1, rehearsal), run(2, rehearsal), run(3, {...rehearsal, conclusion: 'failure'}),
    run(4), run(5, {display_title: '[cleanup-review]'})];
  assert.deepEqual(candidates(runs, new Set(), activeWorkflows()).map(item => item.id), [1]);
});

test('Only completed unpinned runs of retired and callable-only workflows expire', () => {
  const active = activeWorkflows();
  assert.ok(active.has('.github/workflows/build.yml'));
  assert.ok(active.has('.github/workflows/clean-builds.yml'));
  for (const name of ['module', 'qodana', 'mobile', 'verify-macos']) {
    const path = '.github/workflows/' + name + '.yml';
    assert.ok(!active.has(path));
    const runs = [run(1, {path}), run(2, {path, status: 'queued'}), run(3, {path, display_title: '[KEEP]'})];
    assert.deepEqual(candidates(runs, new Set(), active).map(item => item.id), [1]);
  }
});

function fixture({runs = [], artifacts = [], releases = []} = {}) {
  const removed = [];
  const record = args => { removed.push(args); return {status: 204}; };
  const actions = {listWorkflowRunsForRepo: runs, listArtifactsForRepo: artifacts, deleteWorkflowRun: record,
    deleteArtifact: record, getWorkflowRun: missing};
  const repos = {listReleases: releases, deleteRelease: record, getRelease: missing};
  const github = {rest: {actions, repos}, paginate: async items => items};
  const summary = {addHeading() {return this;}, addTable(rows) {this.rows = rows; return this;}, write() {}};
  const inputs = {github, context: {repo: {}, runId: 100}, core: {info() {}, summary}};
  return {actions, repos, removed, summary, check: apply => clean(inputs, apply, '99', async () => {})};
}

test('Recheck workflow, attempt, state and pins immediately before deleting each run', async () => {
  const api = fixture({runs: [1, 2, 3, 4, 5, 6, 7].map(id => run(id))});
  api.actions.getWorkflowRun = () => assert.fail('Preview must not recheck runs');
  await api.check(false);
  assert.deepEqual(api.removed, []);
  api.actions.getWorkflowRun = ({run_id: id}) => id === 6 ? missing() : {data: run(id, {
    5: {workflow_id: 23}, 4: {status: 'queued'}, 3: {run_attempt: 2}, 2: {display_title: '[keep]'}
  }[id])};
  await api.check(true);
  assert.deepEqual(api.removed, [{run_id: 1}]);
  assert.deepEqual(api.summary.rows[1], ['Runs', '1', '1']);
});

test('Confirm orphaned parents with a 404 and never delete protected artifacts or mask permission errors', async () => {
  const artifacts = [1, 2, 99, 100, 4, 5].map(id => ({id, workflow_run: {id}}));
  const api = fixture({runs: [run(1), run(2, {status: 'queued'})], artifacts});
  api.actions.getWorkflowRun = ({run_id}) => run_id === 4 ? {data: run(4)} : missing();
  await api.check(true);
  assert.deepEqual(api.removed, [{artifact_id: 5}]);
  api.actions.getWorkflowRun = () => { throw Object.assign(Error('Forbidden'), {status: 403}); };
  await assert.rejects(api.check(true), /Forbidden/);
});

test('Keep three automated releases, drafts, versions and any release changed since listing', async () => {
  const releases = [release(1), {...release(2), tag_name: 'v1'}, {...release(3), tag_name: 'windows-test-3'},
    release(4), release(5), release(6), {...release(7), draft: true}];
  assert.deepEqual(oldReleases(releases).map(item => item.id), [3, 1]);
  const api = fixture({releases});
  await api.check(false);
  assert.deepEqual(api.removed, []);
  api.repos.getRelease = ({release_id: id}) => ({data: {...releases[id - 1], draft: id === 3}});
  await api.check(true);
  assert.deepEqual(api.removed, [{release_id: 1}]);
});

// #666. A push can preview policy changes without modifying remote history.
test('Retention uses the runner token, previews pushes and honors manual selection', () => {
  const workflow = require('node:fs').readFileSync('.github/workflows/clean-builds.yml', 'utf8');
  for (const setting of ['actions: write', 'contents: write', 'workflow_run:', 'default: true',
    "github.event_name != 'push' && (github.event_name != 'workflow_dispatch' || inputs.apply)",
    'await clean({github, context, core}', 'process.env.BOOKPROOF_KEEP_RUNS']) {
    assert.ok(workflow.includes(setting), setting);
  }
});

// #675. Before the first package run GitHub must retain one entry for the downloads workflow.
test('Keep one skipped application run until a real result exists', () => {
  const app = (id, conclusion) => run(id, {workflow_id: 33, path: '.github/workflows/applications.yml', conclusion});
  const skipped = [app(1, 'skipped'), app(2, 'skipped')];
  const expire = runs => candidates(runs, new Set(), activeWorkflows()).map(item => item.id);
  assert.deepEqual(expire(skipped), [1]);
  for (const conclusion of ['success', 'failure']) {
    assert.deepEqual(expire([...skipped, app(3, conclusion), app(4, 'skipped')]), [4, 2, 1]);
  }
  const cleanup = require('node:fs').readFileSync('.github/workflows/clean-builds.yml', 'utf8');
  assert.ok(cleanup.includes("'BookProof applications'"));
  assert.ok(!cleanup.includes("'BookProof checks'"));
});

// #675. A newer partial build must never evict the last usable application or an in-flight input.
test('Keep complete downloads and the exact checks consumed by active and retained applications', () => {
  const {protectDownloads} = require('./retention.cjs');
  const app = (id, source, changes) => run(id, {path: '.github/workflows/applications.yml',
    workflow_id: 33, display_title: 'BookProof applications · main ' + source, ...changes});
  const runs = [run(1), run(2), run(3), run(4), app(10, 1), app(11, 2), app(12, 3, {status: 'in_progress'})];
  const artifacts = [10, 11].flatMap(id => [...require('../../../build/desktop-runtimes.json'), 'android-apk',
    'ios-simulator-app', 'browser', 'Full-release-composition'].map(name => ({
    name: 'BookProof-' + name, size_in_bytes: 1024, workflow_run: {id}, expired: id === 11 && name === 'linux-x64'
  })));
  const keep = new Set();
  protectDownloads(runs, artifacts, keep);
  assert.deepEqual([...keep].sort((a,b) => a-b), [1, 3, 10]);
  artifacts.forEach(file => { file.expired = false; });
  keep.clear();
  protectDownloads(runs, artifacts, keep);
  assert.deepEqual([...keep].sort((a,b) => a-b), [2, 3, 11]);
});

// #675. The first split build can fail before the new download shelf exists.
test('Keep legacy downloads and a verified fallback across a newer checks-only success', () => {
  const files = [...require('./downloads.cjs').targets, 'Full-release-composition'].map(name => ({
    workflow_run: {id: 1}, size_in_bytes: 200, name: 'BookProof-' + (name === 'browser' ? '0.3.0.1-browser' : name)
  }));
  files.push({workflow_run: {id: 2}, size_in_bytes: 300, name: 'BookProof-win-x64-verified'});
  const keep = new Set();
  require('./retention.cjs').protectDownloads([run(1), run(2, {conclusion: 'failure'}), run(3)], files, keep);
  assert.deepEqual([...keep], [1, 2]);
});

// #675. Source packages must survive queue delays, failed packaging, reruns and an explicit child pin.
test('only a successful application from the current checks attempt releases its inputs', () => {
  const {protectDownloads} = require('./retention.cjs');
  const source = run(4, {event: 'push', display_title: 'BookProof checks main build 4',
    updated_at: '2026-01-02T00:00:00Z'});
  const child = run(5, {path: '.github/workflows/applications.yml', workflow_id: 33,
    display_title: 'BookProof applications · main 4', created_at: '2026-01-04T00:00:00Z'});
  function retained(...apps) {
    const keep = new Set();
    protectDownloads([source, ...apps], [], keep);
    return keep.has(source.id);
  }
  assert.ok(retained());
  assert.ok(retained({...child, conclusion: 'failure'}));
  assert.ok(retained({...child, created_at: '2026-01-01T00:00:00Z'}));
  assert.ok(retained({...child, display_title: child.display_title + ' [keep]'}));
  assert.ok(retained(child, {...child, id: 6, status: 'queued'}));
  assert.ok(retained(child, {...child, id: 6, status: 'in_progress', display_title: 'Unknown'}));
  assert.ok(!retained(child));
});

// #675. A complete composition supersedes its individual packages. Only newer verified partial
// results can supplement it, and applications, reports and untrusted PRs are never copied.
test('copy only the latest module packages actually at risk of deletion', () => {
  const {moduleCopies} = require('./retention.cjs');
  const runs = new Map([1, 2, 3, 4, 5, 6].map(id => [id, run(id, {event: 'push'})]));
  runs.get(4).event = 'pull_request';
  runs.get(5).path = '.github/workflows/clean-builds.yml';
  runs.get(6).path = '.github/workflows/applications.yml';
  const file = (id, name) => ({id, workflow_run: {id}, size_in_bytes: 20, name});
  const core = 'module-package-BookProof.Module.Core';
  const files = [file(1, core), file(2, 'bookproof-module-composition'), file(3, core), file(4, core),
    file(5, 'verified-1-composition.zip'), file(3, 'BookProof-win-x64'), file(3, 'module-package-VerifiedBase'),
    file(3, 'module-package-BookProof.Module.Retired'), file(6, 'BookProof-linux-x64')];
  const names = ids => moduleCopies(runs, files, new Set(ids), 99).map(item => item.name).sort();
  assert.deepEqual(names([1, 2, 3, 4, 5, 6]), ['verified-2-composition.zip', 'verified-3-BookProof.Module.Core.zip']);
  assert.deepEqual(names([1, 4, 5, 6]), []);
  files[1].expired = true;
  runs.get(5).conclusion = 'failure'; // A later release cleanup failure does not invalidate an uploaded module.
  assert.deepEqual(names([5]), ['verified-1-composition.zip']);
});

// #675. A failed transfer or a changed inventory must not delete any source runs.
test('confirm the cleanup artifact digest before deleting a source build', async () => {
  const digest = 'sha256:' + 'a'.repeat(64);
  const source = run(1, {event: 'push', conclusion: 'failure'});
  const file = {id: 1, name: 'bookproof-module-composition', workflow_run: {id: 1}, size_in_bytes: 1, digest};
  const api = fixture({runs: [source, run(2)], artifacts: [file]});
  api.actions.getWorkflowRun = () => ({data: source});
  const copy = {...file, name: 'verified-1-composition.zip', digest: 'wrong'};
  api.actions.listWorkflowRunArtifacts = [copy];
  await assert.rejects(api.check(true), /Missing verified copy/);
  assert.deepEqual(api.removed, []);
  copy.digest = digest;
  await api.check(true);
  assert.deepEqual(api.removed, [{run_id: 1}]);
});
