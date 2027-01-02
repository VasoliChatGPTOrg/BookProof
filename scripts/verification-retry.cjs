'use strict';

const {isDeepStrictEqual} = require('node:util');

// #703. Replay the job and artifact evidence before linking applications to earlier module results.
function verifyChecksRetry(checks, {jobs, artifacts}) {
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
    const match = /^GUI tests \((Linux|macOS|Windows) ([123])\)$/.exec(job.name);
    if (!match || (match[1] === 'Windows' && match[2] !== '1') || shards.has(job.name)) throw new Error('Unexpected retried producer: ' + job.name);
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

module.exports = {verifyChecksRetry};
