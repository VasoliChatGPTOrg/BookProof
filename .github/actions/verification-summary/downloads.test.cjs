// #675. The main checks and the separate downloads run must describe exactly the same application.
const {test} = require('node:test');
const assert = require('node:assert/strict');
const {readFileSync} = require('node:fs');
const {version, downloads, targets} = require('./downloads.cjs');

test('Reject mismatched upstream versions and commits before any desktop build', () => {
  const source = {head_sha: 'verified', run_number: 2428};
  const manifest = {commit: 'verified', version: '0.3.0.2428'};
  assert.equal(version(source, manifest), manifest.version);
  assert.throws(() => version({...source, head_sha: 'later'}, manifest), /commit/);
  assert.throws(() => version({...source, run_number: 2429}, manifest), /build/);
  assert.throws(() => version(source, {...manifest, version: 'other.2428'}), /build/);
});

test('Offer only the ten complete application downloads and reject missing or expired packages', () => {
  const files = targets.map((target, id) => ({id, name: 'BookProof-' + target, size_in_bytes: 200}));
  files.push({name: 'module-package-VerifiedBase', size_in_bytes: 1024});
  assert.equal(downloads(files).length, 10);
  assert.throws(() => downloads(files.slice(1)), /win-x64/);
  assert.throws(() => downloads([{...files[0], expired: true}, ...files.slice(1)]), /win-x64/);
  assert.throws(() => downloads([{...files[0], size_in_bytes: 0}, ...files.slice(1)]), /win-x64/);
});

test('Applications accept only verified same-repository main inputs and have no release permissions', () => {
  const workflow = readFileSync('.github/workflows/applications.yml', 'utf8');
  for (const rule of ["workflows: ['BookProof checks']", "workflow_run.conclusion == 'success'",
    "workflow_run.head_branch == 'main'", 'workflow_run.head_repository.id == github.event.repository.id',
    "workflow_run.path == '.github/workflows/build.yml'", "workflow_run.event == 'push'", "'[verify-only]'",
    'uses: ./.github/actions/desktop-package', 'uses: ./.github/actions/restore-module-composition',
    'needs: [prepare, desktop, portable]', 'downloads.cjs', 'BookProof-Full-release-composition']) {
    assert.ok(workflow.includes(rule), rule);
  }
  assert.doesNotMatch(workflow, /: write|secrets\.|github\.sha/);
  assert.equal(workflow.split('run-id: ${{ github.event.workflow_run.id || fromJSON(').length - 1, 3);
  assert.equal(workflow.split('ref: ${{ github.event.workflow_run.head_sha || fromJSON(').length - 1, 3);
});

// #675. A module's CodeQL CLI needs only read access to the feature flags endpoint.
test('All module callers grant the workflow its read-only security permission', () => {
  const workers = readFileSync('.github/workflows/build.yml', 'utf8').split('    uses: ./.github/workflows/module.yml').slice(0, -1);
  assert.ok(workers.length);
  for (const job of workers) assert.match(job, /security-events: read\n    concurrency:/);
  assert.match(readFileSync('.github/workflows/module.yml', 'utf8'), /security-events: read/);
});

// #675. Manual extraction cannot use an overlay base. Keep full extraction and SARIF upload.
test('Manual C# scans explicitly select a full database', () => {
  for (const name of ['build', 'code-quality-review']) {
    const workflow = readFileSync('.github/workflows/' + name + '.yml', 'utf8');
    const init = workflow.split('uses: github/codeql-action/init@v4')[1].split('\n      - ')[0];
    assert.match(init, /CODEQL_OVERLAY_DATABASE_MODE: none/);
    assert.match(init, /build-mode: manual/);
    assert.match(workflow, /codeql-action\/analyze@v4[\s\S]*upload: always/);
  }
});

// #691, #675. Checks 2704 retained two APKs. Applications must offer only the emulator input.
test('Android downloads select the signed APK tested by Checks', () => {
  const {matchesGlob} = require('node:path');
  const apps = readFileSync('.github/workflows/applications.yml', 'utf8');
  const checks = readFileSync('.github/workflows/build.yml', 'utf8');
  const pattern = apps.split("matrix.target == 'android-apk' && '")[1].split("'")[0];
  const files = ['org.bookproof.app.apk', 'org.bookproof.app-Signed.apk'];
  assert.deepEqual(files.filter(name => matchesGlob('download/' + name, pattern)), [files[1]]);
  assert.ok(checks.includes('scripts/smoke_android.sh ' + pattern.replace('download/', 'artifacts/android/')));
});

// #518, #675. Extra OS versions exercise already verified packages without release privileges.
test('Mobile review only downloads from successful same-repository main checks', () => {
  const review = readFileSync('.github/workflows/code-quality-review.yml', 'utf8');
  const [regular, mobile] = review.split('\n  mobile-runtime:');
  for (const job of ['review', 'dependencies', 'global-qodana', 'global-inspectcode', 'global-codeql']) {
    assert.ok(regular.includes(job + ":\n    if: github.ref == 'refs/heads/main' && !inputs.mobile_run"));
  }
  const [source, checkout] = mobile.split('uses: actions/checkout@v7');
  for (const guard of ["inputs.mobile_run != ''", 'actions: read', 'contents: read',
    'run.head_repository?.id !== context.payload.repository.id', "run.head_branch !== 'main'",
    "run.path !== '.github/workflows/build.yml'", "run.event !== 'push'", "run.conclusion !== 'success'",
    "core.info('Testing ' + run.head_sha + ' with driver ' + context.sha)"]) assert.ok(source.includes(guard), guard);
  assert.doesNotMatch(mobile, /: write|secrets:|dotnet publish|gh release/);
  // #518. The driver needs the emulator fix from main while the APK stays pinned to run 2742.
  assert.ok(checkout.includes('ref: ${{ github.sha }}'));
  assert.ok(checkout.includes('run-id: ${{ inputs.mobile_run }}'));
  assert.ok(checkout.includes('scripts/smoke_android.sh download/*-Signed.apk'));
  assert.ok(checkout.includes('google_apis_ps16k;x86_64'));
  assert.ok(checkout.includes("BOOKPROOF_IOS_RUNTIME: '17.5'"));
  assert.ok(checkout.includes('scripts/ios-simulator.cjs'));
});

// #518. Xcode 27.3 offered no iOS 17.5 download in job 161124010145.
test('An iOS runtime retry leaves both verified Android packages alone', () => {
  const mobile = readFileSync('.github/workflows/code-quality-review.yml', 'utf8').split('\n  mobile-runtime:')[1];
  assert.ok(mobile.includes(`inputs.ios_only && '["ios-17"]' || '["android-36","android-37.0","ios-17"]'`));
  assert.ok(mobile.includes("matrix.system == 'ios-17' && 'macos-15'"));
  assert.ok(mobile.includes('Xcode_16.4.app/Contents/Developer'));
  assert.ok(mobile.includes("matrix.system == 'ios-17' && 'ios-simulator-app' || 'android-apk'"));
});

// #708, run 52107945868. Reproduce the picker failure with the original memory limit and the same signed package.
test('The constrained mobile check runs only Android 16 without changing the regular emulator size', () => {
  const [inputs, mobile] = readFileSync('.github/workflows/code-quality-review.yml', 'utf8').split('\n  mobile-runtime:');
  assert.match(inputs, /android_low_memory:\n +description: [^\n]+\n +type: boolean\n +default: false/);
  assert.ok(mobile.includes(`fromJSON(inputs.android_low_memory && '["android-36"]' || inputs.ios_only`));
  assert.ok(mobile.includes("BOOKPROOF_ANDROID_MEMORY: ${{ inputs.android_low_memory && '2560' || '' }}"));
  assert.ok(!readFileSync('.github/workflows/build.yml', 'utf8').includes('BOOKPROOF_ANDROID_MEMORY'));
});

// #703. Comparing two retained runs must not open a review, dispatch a build or authorize a release.
test('Parity review reads four numeric run IDs and checks all evidence with read-only permissions', () => {
  const {spawnSync} = require('node:child_process');
  const review = readFileSync('.github/workflows/code-quality-review.yml', 'utf8');
  const [regular, rest] = review.split('\n  parity:');
  const [job, mobile] = rest.split('\n  mobile-runtime:');
  assert.equal(regular.match(/!inputs.mobile_run && !inputs.parity_runs/g).length, 5);
  assert.match(mobile, /!inputs.parity_runs/);
  assert.match(job, /actions: read\n +contents: read/);
  assert.doesNotMatch(job, /: write|gh workflow|gh release|secrets:/);
  assert.match(job, /module-timings.cjs --feeds --trx --sarif --applications/);
  assert.match(job, /fetch-depth: 0/);
  const collect = job.split('run: |\n')[1].split('      - name:')[0];
  const run = RUN_IDS => spawnSync('bash', ['-ec', 'node() { echo "$@"; }\n' + collect],
    {encoding: 'utf8', env: {RUN_IDS, RUNNER_TEMP: '/test data'}});
  for (const ids of ['1 2 3', '1 2 3 0', '1 2 3 4 5', '1 2 3 4\n5', '1 2 3 $VAR'])
    assert.equal(run(ids).status, 1, ids);
  const result = run('12 13 14 15');
  assert.equal(result.status, 0);
  assert.equal(result.stdout, 'scripts/collect-verification.cjs 12 13 /test data/full\n' +
    'scripts/collect-verification.cjs 14 15 /test data/warm\n');
});
// #675. Checks 2946 had a complete composition but no downstream workflow_run event.
// Recovery has the same trust boundary as automatic packaging and cannot replace newer downloads.
test('Recover only the last verified main composition with no active or successful delivery', async () => {
  const {recover} = require('./application-source.cjs');
  const source = {id: 12, head_sha: 'a'.repeat(40), run_number: 2946, run_attempt: 2, html_url: 'checks',
    head_branch: 'main', path: '.github/workflows/build.yml', event: 'workflow_dispatch',
    created_at: '2027-01-01T17:41:25Z', display_title: 'BookProof checks main build 2946 [verify-only] [keep]',
    status: 'completed', conclusion: 'success', head_repository: {id: 3}};
  const context = {repo: {owner: 'org', repo: 'book'}, payload: {repository: {id: 3}}, runId: 21};
  const child = {id: 20, display_title: 'BookProof applications · main 2946 [keep]', status: 'completed', conclusion: 'success'};
  function attempt(change, children = []) {
    const listWorkflowRuns = async query => {
      assert.equal(query.branch, 'main');
      assert.equal(query.workflow_id, 'build.yml');
      assert.equal(query.status, 'success');
      assert.equal(query.per_page, 1);
      return {data: {workflow_runs: [{...source, ...change}]}};
    };
    return recover({rest: {actions: {listWorkflowRuns}}, paginate: async (_, query) => {
      assert.equal(query.workflow_id, 'applications.yml');
      return children;
    }}, context, 2946);
  }
  const expected = {id: 12, head_sha: source.head_sha, run_number: 2946, run_attempt: 2, html_url: 'checks'};
  assert.deepEqual(await attempt({}, [{...child, id: 21}, {...child, conclusion: 'failure'}]), expected);
  assert.deepEqual(await attempt({event: 'push', display_title: 'BookProof checks main build 2946'}), expected);
  for (const change of [{run_number: 2947}, {head_branch: 'draft'}, {head_repository: {id: 7}}, {path: 'other'},
    {event: 'pull_request'}, {status: 'in_progress'}, {conclusion: 'failure'}, {display_title: 'BookProof checks main build 2946'}]) {
    await assert.rejects(attempt(change), /latest successful/);
  }
  for (const run of [child, {...child, display_title: 'BookProof applications · main 2946', status: 'queued', conclusion: null}]) {
    await assert.rejects(attempt({}, [run]), /already running or delivered/);
  }
});
