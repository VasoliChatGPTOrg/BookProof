'use strict';

// #703. Collect one side of the module-timings comparison from successful manual checks.
// Shared artifact names require proof of origin on retries.
const {isDeepStrictEqual} = require('node:util');
const {execFileSync} = require('node:child_process');
const {mkdirSync, readFileSync, renameSync, writeFileSync} = require('node:fs');
const {join, resolve} = require('node:path');
const {snapshot} = require('./module-plan.cjs');
const {testArtifacts} = require('./module-timings.cjs');
const repo = 'VasoliChatGPTOrg/BookProof';
const composition = 'BookProof-Full-release-composition';

// #703, Checks 2914. A failed GUI upload can be retried after all modules were verified.
// The only replacement comparison inputs allowed are newly uploaded TRX files for those shards.
function verifyChecksRetry(checks, run) {
  const base = 'repos/' + repo + '/actions/runs/' + checks.id;
  const list = (path, key) => JSON.parse(run('gh', ['api', base + path, '--paginate', '--slurp'],
    {maxBuffer: 32 * 1024 * 1024})).flatMap(page => page[key]);
  const jobs = list('/jobs?filter=all&per_page=100', 'jobs');
  const artifacts = list('/artifacts?per_page=100', 'artifacts');
  const downstream = new Set(['test', 'test-macos', 'Integrated tests gate', 'browser', 'android', 'ios',
    'ios-smoke (iPad)', 'ios-smoke (iPhone)', 'Required pre-packaging checks', 'Quality Gate',
    'prepare-release', 'desktop (win-x64, windows-latest)', 'publish-pages', 'release']);
  // GitHub assigns new IDs to carried jobs. Compare the execution before the retry began.
  function carried(job) {
    return job.run_attempt > 1 && job.conclusion === 'success' &&
      Date.parse(job.started_at) <= Date.parse(job.completed_at) &&
      Date.parse(job.completed_at) < Date.parse(checks.run_started_at) && job.steps?.length > 0 &&
      jobs.some(first => first.run_attempt < job.run_attempt && first.name === job.name && first.conclusion === 'success' &&
        first.started_at === job.started_at && first.completed_at === job.completed_at && isDeepStrictEqual(first.steps, job.steps));
  }
  // Hosted capacity failures have no output. Each extra attempt must account for a missed allocation.
  const unassigned = jobs.filter(job => ['ios', 'ios-smoke (iPad)', 'ios-smoke (iPhone)'].includes(job.name) &&
    job.conclusion === 'cancelled' && job.runner_id === 0 && job.runner_name === '' && job.steps?.length === 0);
  const missed = new Set(unassigned.map(job => job.run_attempt));
  if (missed.size !== checks.run_attempt - 2 || missed.has(1) || missed.has(checks.run_attempt))
    throw new Error('Expected one iOS execution after runner allocation failed');
  for (const job of unassigned) {
    const executed = jobs.filter(next => next.name === job.name && next.conclusion === 'success' && !carried(next));
    if (executed.length !== 1 || executed[0].run_attempt <= job.run_attempt || !executed[0].steps?.length)
      throw new Error('Missing unique execution after runner allocation failed');
  }
  const shards = new Set();
  const simulators = new Set();
  const step = (item, name) => item.steps.find(entry => entry.name === name);
  for (const job of jobs) {
    if (job.run_id !== checks.id || job.head_sha !== checks.head_sha || !Number.isInteger(job.run_attempt) || job.run_attempt < 1 || job.run_attempt > checks.run_attempt)
      throw new Error('Unexpected job provenance');
    if (job.run_attempt === 1 || job.conclusion === 'skipped' || carried(job)) continue;
    if (missed.has(job.run_attempt) && (unassigned.includes(job) ||
        (job.conclusion === 'failure' && ['Required pre-packaging checks', 'Quality Gate'].includes(job.name) &&
          jobs.some(next => next.name === job.name && next.run_attempt === checks.run_attempt && next.conclusion === 'success')))) continue;
    if (job.conclusion !== 'success') throw new Error('Unsuccessful retry');
    // #2915. A simulator retry reads the original app and does not write any comparison input.
    // A first launch after a blocked GUI gate belongs to the ordinary downstream path.
    const family = /^ios-smoke \((iPad|iPhone)\)$/.exec(job.name)?.[1];
    const original = jobs.filter(item => item.run_attempt === 1 && item.name === job.name);
    if (family && original.some(item => item.conclusion !== 'skipped')) {
      const launch = 'Launch the demo on ' + family;
      if (original.length !== 1 || original[0].conclusion !== 'failure' || step(original[0], launch)?.conclusion !== 'failure' ||
          simulators.has(family) || step(job, 'Restore the verified simulator build')?.conclusion !== 'success' ||
          step(job, launch)?.conclusion !== 'success')
        throw new Error('Invalid simulator retry');
      simulators.add(family);
      continue;
    }
    if (downstream.has(job.name)) continue;
    const match = /^GUI tests \((Linux|macOS) ([123])\)$/.exec(job.name);
    if (!match || shards.has(job.name)) throw new Error('Unexpected retried producer: ' + job.name);
    const upload = 'Retain the GUI test results';
    const passed = item => step(item, 'Run GUI tests')?.conclusion === 'success';
    if (original.length !== 1 || original[0].conclusion !== 'failure' || !passed(original[0]) ||
        step(original[0], upload)?.conclusion !== 'failure' || !passed(job) || step(job, upload)?.conclusion !== 'success')
      throw new Error('Expected only a failed GUI upload');
    const files = artifacts.filter(file => file.name === 'gui-tests-' + match[1].toLowerCase() + '-' + match[2]);
    const fresh = step(job, upload);
    if (files.length !== 1 || files[0].expired || !(Date.parse(files[0].created_at) >= Date.parse(fresh.started_at) &&
        Date.parse(files[0].created_at) <= Date.parse(fresh.completed_at)))
      throw new Error('Missing unique fresh GUI report');
    shards.add(job.name);
  }
  if (simulators.size) {
    const builds = jobs.filter(item => item.name === 'ios' && item.conclusion !== 'skipped' && !carried(item));
    if (builds.length !== 1 || builds[0].run_attempt !== 1 || builds[0].conclusion !== 'success')
      throw new Error('Expected the original iOS build');
  }
  if (!shards.size && !simulators.size) throw new Error('No verified GUI or simulator retry');
}

function collect(checksId, appsId, output, run = execFileSync) {
  function metadata(id, workflow, event) {
    if (!/^[1-9]\d*$/.test(id) || !Number.isSafeInteger(Number(id))) throw new Error('Invalid run ID');
    const info = JSON.parse(run('gh', ['api', 'repos/' + repo + '/actions/runs/' + id]));
    if (info.id !== Number(id) || info.path !== '.github/workflows/' + workflow + '.yml' ||
        info.event !== event || info.head_repository?.full_name !== repo || info.head_branch !== 'main' ||
        (info.run_attempt !== 1 && !(workflow === 'build' && Number.isSafeInteger(info.run_attempt) && info.run_attempt > 1)) || info.conclusion !== 'success' || !/^[a-f0-9]{40}$/.test(info.head_sha))
      throw new Error('Expected a successful supported main attempt of ' + workflow + ' for ' + id);
    return info;
  }
  const checks = metadata(checksId, 'build', 'workflow_dispatch');
  const apps = metadata(appsId, 'applications', 'workflow_run');
  if (checks.display_title !== 'BookProof checks main build ' + checks.run_number + ' [verify-only] [keep]' ||
      apps.display_title !== 'BookProof applications · main ' + checks.run_number + ' [keep]')
    throw new Error('Expected linked verification-only runs with retained artifacts');
  if (checks.run_attempt > 1) verifyChecksRetry(checks, run);
  const root = resolve(output);
  const plan = snapshot(process.cwd(), checks.head_sha);
  const reports = testArtifacts(plan.contracts.map(({id}) => 'contract-results-' + id));
  mkdirSync(root);
  function download(id, names, destination) {
    try {
      run('gh', ['run', 'download', id, '--repo', repo, '--dir', destination,
        ...names.flatMap(name => ['--name', name])], {stdio: 'pipe'});
    } catch {
      // Signed download URLs can occur in CLI errors.
      throw new Error('Download failed for run ' + id + '. Check artifact retention and network access.');
    }
  }
  download(appsId, [composition], join(root, composition));
  const read = (...parts) => JSON.parse(readFileSync(join(root, ...parts)));
  const origin = read(composition, 'checks-origin.json');
  if (['id', 'run_number', 'run_attempt', 'head_sha'].some(key => origin[key] !== checks[key]))
    throw new Error('Application origin differs from Checks');
  const evidence = 'module-evidence-1';
  const feed = 'bookproof-module-composition';
  download(checksId, [evidence, feed, 'inspectcode-sarif', 'codeql-sarif', 'qodana-report', ...reports], root);
  const prepare = read(evidence, 'module-evidence.json').jobs.find(job => job.name === 'prepare');
  if (prepare?.run_id !== checks.id || prepare.run_attempt !== 1 || prepare.head_sha !== checks.head_sha)
    throw new Error('Module evidence differs from Checks');
  for (const [folder, file] of [[feed, 'feed'], [feed, 'composition.lock.json'],
    ['inspectcode-sarif', 'inspectcode.sarif'], ['codeql-sarif', 'csharp.sarif']])
    renameSync(join(root, folder, file), join(root, file));
  const sarif = run('unzip', ['-p', join(root, 'qodana-report', 'qodana-report.zip'), 'qodana.sarif.json'],
    {maxBuffer: 128 * 1024 * 1024});
  writeFileSync(join(root, 'qodana.sarif.json'), sarif);
  // A rerun may have replaced unversioned artifacts during download.
  if (metadata(checksId, 'build', 'workflow_dispatch').run_attempt !== checks.run_attempt)
    throw new Error('Checks attempt changed during collection');
  metadata(appsId, 'applications', 'workflow_run');
  // Expose the comparison entry point only after the complete download.
  renameSync(join(root, evidence, 'module-evidence.json'), join(root, 'module-evidence.json'));
}

if (require.main === module) collect(...process.argv.slice(2, 5));
module.exports = {collect};
