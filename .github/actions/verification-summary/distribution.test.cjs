const {test} = require('node:test');
const assert = require('node:assert/strict');
const {mkdtempSync, readFileSync, rmSync, writeFileSync} = require('node:fs');
const {join} = require('node:path');
const {tmpdir} = require('node:os');
const {createHash} = require('node:crypto');
const {distribute, names} = require('./distribution.cjs');

const version = '0.3.0.123';
const tag = 'build-' + version;
const win = 'BookProof-0.3.0.123-win-x64.exe';
const workflow = readFileSync('.github/workflows/build.yml', 'utf8');
const failure = status => Object.assign(new Error('Resource not accessible by integration'), {status});

function fixture(t) {
  const directory = mkdtempSync(join(tmpdir(), 'bookproof-release-'));
  t.after(() => rmSync(directory, {recursive: true, force: true}));
  const env = {BUILD_VERSION: version, RELEASE_ID: '31', RUNTIME: 'win-x64', DEFAULT_BRANCH: 'main', PACKAGES_RESULT: 'success'};
  const context = {sha: 'source', runId: 123, repo: {owner: 'o', repo: 'r'}, ref: 'refs/heads/main'};
  const release = {id: 31, tag_name: tag, target_commitish: context.sha, draft: true, assets: []};
  const calls = [];
  const api = {
    getReleaseByTag: async () => { throw failure(404); },
    getRelease: async () => ({data: release}),
    getCommit: async () => ({data: {sha: context.sha}}),
    compareCommits: async () => ({data: {files: []}}),
    createRelease: async args => { calls.push(args); return {data: {...release, ...args}}; },
    updateRelease: async args => { calls.push(args); return {data: {html_url: 'url'}}; },
    deleteRelease: async args => calls.push(args),
    deleteReleaseAsset: async args => calls.push(args),
    uploadReleaseAsset: async args => {
      calls.push(args);
      return {data: {state: 'uploaded', size: args.data.length, browser_download_url: 'download'}};
    }
  };
  const review = {head_sha: context.sha, head_branch: 'main', id: 44, run_attempt: 2, conclusion: 'success', event: 'workflow_dispatch'};
  const evidence = {name: 'release-evidence', conclusion: 'success', head_sha: context.sha};
  const actions = {
    async listWorkflowRuns(args) {
      assert.deepEqual(args, {...context.repo, workflow_id: 'code-quality-review.yml', branch: 'main', head_sha: context.sha, per_page: 1});
      return {data: {workflow_runs: [review]}};
    },
    async listJobsForWorkflowRunAttempt(args) {
      assert.deepEqual(args, {...context.repo, run_id: 44, attempt_number: 2, per_page: 100});
      return {data: {jobs: [evidence]}};
    }
  };
  const github = {rest: {repos: api, actions}, paginate: {async *iterator() { yield {data: []}; }}};
  const core = {setOutput: (key, value) => calls.push([key, value]), summary: {
    addLink(label, url) { calls.push([label, url]); return this; }, async write() {}
  }};
  return {run: action => distribute(action, {github, context, core}, env, directory), env, context, github, api, release, directory, calls, review, evidence};
}

// #675. Stale, skipped or unavailable analysis must never create or reuse a draft.
test('release requires exact successful main review and zero findings in that attempt', async t => {
  const {run, github, review, evidence, calls} = fixture(t);
  for (const [target, field, value] of [
    [review, 'head_sha', 'old'], [review, 'head_branch', 'feature'], [review, 'event', 'pull_request'],
    [review, 'conclusion', 'failure'], [review, 'conclusion', null], [evidence, 'conclusion', 'skipped'],
    [evidence, 'head_sha', 'old'], [evidence, 'name', 'global-inspectcode']
  ]) {
    const original = target[field];
    target[field] = value;
    await assert.rejects(run('prepare'), /review on main|release evidence/);
    target[field] = original;
  }
  github.rest.actions.listWorkflowRuns = async () => ({data: {workflow_runs: []}});
  await assert.rejects(run('prepare'), /review on main/);
  github.rest.actions.listWorkflowRuns = async () => { throw failure(403); };
  await assert.rejects(run('prepare'), {status: 403});
  assert.deepEqual(calls, []);
});

// #673. Only a missing release permits creation. Preserve the GitHub refusal and the original target of every draft.
test('prepare binds tags and existing drafts to the exact source', async t => {
  const {run, calls, context, api, github, release} = fixture(t);
  await run('prepare');
  assert.equal(calls[0].tag_name, tag);
  assert.equal(calls[0].draft, true);
  assert.deepEqual(calls[1], ['release_id', 31]);
  context.ref = 'refs/tags/v0.3.0';
  await run('prepare');
  assert.equal(calls[2].tag_name, 'v0.3.0');
  github.paginate.iterator = async function* () { yield {data: []}; yield {data: [{...release, tag_name: 'v0.3.0', target_commitish: 'other'}]}; };
  await assert.rejects(run('prepare'), /another commit/);
  api.getReleaseByTag = async () => { throw failure(403); };
  await assert.rejects(run('prepare'), {status: 403, message: 'Resource not accessible by integration'});
  assert.equal(calls.length, 4);
});

// #673. Preserve verified uploads and never replace published assets.
test('upload repairs incomplete drafts and validates bytes received', async t => {
  const {run, release, directory, calls, api} = fixture(t);
  writeFileSync(join(directory, win), 'data');
  const asset = {name: win, state: 'starter', id: 55, size: 4};
  release.assets.push(asset);
  await run('upload');
  assert.equal(calls[0].asset_id, 55);
  assert.equal(calls[1].name, win);
  assert.equal(calls[1].data.toString(), 'data');
  asset.state = 'uploaded';
  asset.digest = 'sha256:' + createHash('sha256').update('data').digest('hex');
  await run('upload');
  assert.equal(calls.length, 2);
  writeFileSync(join(directory, win), 'changed');
  api.uploadReleaseAsset = async () => ({data: {state: 'uploaded', size: 1}});
  await assert.rejects(run('upload'), /Incomplete/);
  release.draft = false;
  await run('upload');
  assert.equal(calls.length, 3);
  release.assets = [];
  await assert.rejects(run('upload'), /Published release/);
});

// #628. A preview may publish only Windows x64 and must leave the latest stable release intact.
test('manual preview checks workflow drift before touching releases', async t => {
  const {run, calls, directory, api} = fixture(t);
  writeFileSync(join(directory, win), 'exe');
  await run('preview');
  assert.equal(calls[0].tag_name, 'windows-test-' + version);
  assert.equal(calls[1].name, win);
  assert.equal(calls[2].prerelease, true);
  assert.equal(calls[2].make_latest, 'false');
  assert.equal(calls[3][1], 'download');
  api.compareCommits = async () => ({data: {files: [{filename: '.github/workflows/build.yml'}]}});
  await assert.rejects(run('preview'), /Workflow files changed/);
  assert.equal(calls.length, 4);
});

// #673. The complete, verified runtime set is required. Only failed drafts belonging to the build may be discarded.
test('final gate checks all executable, archive and checksum assets', async t => {
  const {run, calls, env, release} = fixture(t);
  const assets = require('../../../build/desktop-runtimes.json').flatMap(runtime => names(version, runtime));
  assert.equal(assets.length, 11);
  assert.ok(assets.includes('BookProof-' + version + '-linux-arm64.tar.gz.sha256'));
  assert.ok(assets.includes('BookProof-' + version + '-osx-x64.zip.sha256'));
  release.assets = assets.map(name => ({name, state: 'uploaded', size: 1}));
  release.assets[0].state = 'starter';
  await assert.rejects(run('publish'), /Missing verified/);
  release.assets[0].state = 'uploaded';
  await run('publish');
  assert.equal(calls[0].draft, false);
  env.PACKAGES_RESULT = 'failure';
  release.draft = false;
  await assert.rejects(run('publish'), /public release/);
  release.draft = true;
  release.tag_name = 'other';
  await assert.rejects(run('publish'), /Release ID/);
  release.tag_name = tag;
  await assert.rejects(run('publish'), /Discarded/);
  assert.equal(calls.length, 3);
  assert.equal(calls[2].release_id, 31);
});

// #674 and build 759. Time one isolated launch and retain x64 despite a release API or another runtime failure.
test('Windows verification measures one launch and preserves independent downloads', () => {
  const step = name => workflow.split('- name: ' + name)[1].split('- name:')[0];
  const desktop = readFileSync('.github/actions/desktop-package/action.yml', 'utf8');
  const verify = desktop.split('- name: Verify the standalone Windows executable')[1].split('- name:')[0];
  assert.ok(verify.includes('id: verify-windows'));
  assert.equal(verify.split('Start-Process').length, 2);
  let last = -1;
  for (const stage of ['Stopwatch]::StartNew()', 'Start-Process', '$verification.Stop()', 'The executable needs adjacent files',
    '$exe.Length', '$verification.ElapsedMilliseconds']) {
    const position = verify.indexOf(stage);
    assert.ok(position > last, stage);
    last = position;
  }
  const backup = step('Retain verified Windows x64 for manual testing if another package fails');
  assert.ok(backup.includes("matrix.rid == 'win-x64' && steps.verify-windows.outcome == 'success'"));
  assert.ok(backup.includes('path: artifacts/downloads/BookProof-*-win-x64.exe'));
  assert.ok(backup.includes('continue-on-error: true'));
  const fallback = step('Publish Windows x64 download for manual testing').split('- uses: actions/upload-artifact')[1];
  assert.ok(fallback.includes("needs.checks.result == 'failure' && steps.verify-windows.outcome == 'success'"));
  assert.ok(fallback.includes("steps.preview.outcome != 'success'"));
  assert.ok(fallback.includes('path: artifacts/downloads/*'));
});

// #675, #673. Verify the archive that users download and launch it outside the publish directory.
test('Linux distribution checks the downloaded tarball through its own launcher', {skip: process.platform !== 'linux'}, t => {
  const desktop = readFileSync('.github/actions/desktop-package/action.yml', 'utf8');
  const verify = desktop.split('- name: Verify Linux distribution dependencies')[1].split('- name:')[0];
  assert.ok(verify.includes("inputs.rid == 'linux-x64'"));
  assert.ok(!verify.includes('artifacts/publish/'));
  const {execFileSync} = require('node:child_process');
  const {mkdirSync} = require('node:fs');
  const {directory} = fixture(t);
  const downloads = join(directory, 'artifacts/downloads');
  const [archive, checksum] = names(version, 'linux-x64');
  const name = archive.slice(0, -'.tar.gz'.length);
  mkdirSync(downloads, {recursive: true});
  mkdirSync(join(directory, name));
  const launcher = join(directory, name, 'BookProof.sh');
  writeFileSync(launcher, [
    '#!/bin/sh', 'set -eu', 'test "$1" = --verify-distribution',
    'jq -n --arg Version "$ACTUAL" --arg Executable "$(dirname "$0")/BookProof" \'{$Version, $Executable}\' > "$2"'
  ].join('\n'), {mode: 0o755});
  execFileSync('tar', ['-czf', join(downloads, archive), name], {cwd: directory});
  const hash = createHash('sha256').update(readFileSync(join(downloads, archive))).digest('hex');
  writeFileSync(join(downloads, checksum), hash + '  ' + archive + '\n');
  const check = actual => execFileSync('bash', ['-eo', 'pipefail', '-c', verify.split('run: |')[1]], {
    cwd: directory, stdio: 'pipe', env: {...process.env, RUNNER_TEMP: directory, EXPECTED_VERSION: version, ACTUAL: actual}
  });
  check(version);
  assert.throws(() => check('0.0.0.0'));
  writeFileSync(join(downloads, checksum), '0'.repeat(64) + '  ' + archive + '\n');
  assert.throws(() => check(version));
});
