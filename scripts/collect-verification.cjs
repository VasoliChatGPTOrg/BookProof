'use strict';

// #703. Collect one side of the module-timings comparison from successful manual checks.
// Shared artifact names require proof of origin on retries.
const {verifyChecksRetry} = require('./verification-retry.cjs');
const {execFileSync} = require('node:child_process');
const {mkdirSync, readFileSync, renameSync, writeFileSync} = require('node:fs');
const {join, resolve} = require('node:path');
const {snapshot} = require('./module-plan.cjs');
const {testArtifacts} = require('./module-timings.cjs');
const repo = 'VasoliChatGPTOrg/BookProof';
const composition = 'BookProof-Full-release-composition';

// #703, Checks 2914. A failed GUI upload can be retried after all modules were verified.
// The only replacement comparison inputs allowed are newly uploaded TRX files for those shards.
function collectRetry(checks, run) {
  const base = 'repos/' + repo + '/actions/runs/' + checks.id;
  const list = (path, key) => JSON.parse(run('gh', ['api', base + path, '--paginate', '--slurp'],
    {maxBuffer: 32 * 1024 * 1024})).flatMap(page => page[key]);
  const jobs = list('/jobs?filter=all&per_page=100', 'jobs');
  const artifacts = list('/artifacts?per_page=100', 'artifacts');
  const proof = {jobs, artifacts, run_started_at: checks.run_started_at};
  verifyChecksRetry(checks, proof);
  return proof;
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
  const retry = checks.run_attempt > 1 && collectRetry(checks, run);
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
  if (retry) writeFileSync(join(root, 'checks-retry.json'), JSON.stringify(retry));
  // Expose the comparison entry point only after the complete download.
  renameSync(join(root, evidence, 'module-evidence.json'), join(root, 'module-evidence.json'));
}

if (require.main === module) collect(...process.argv.slice(2, 5));
module.exports = {collect};
