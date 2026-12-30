// #666, #670. Use Actions conclusions for the gate and step evidence for the breakdown.
const suffix = ' / Cleanup, quality, tests and package';
const verification = 'Clean, inspect, build and test the module';
const receipt = 'Verify cached package and its tested dependencies';
const elapsed = seconds => `${Math.floor(seconds / 60)}m ${seconds % 60}s`;

// #670. Parallel job time adds up across runners. The elapsed window includes scheduling gaps.
function timing(job) {
  const start = Date.parse(job?.started_at), end = Date.parse(job?.completed_at);
  return Number.isFinite(start) && end >= start ? {start, end, seconds: (end - start) / 1000} : null;
}

// #703. These are runner seconds for cache actions, including misses and failed transfers.
// The composition job is still running when it reports the completed batch save.
const caches = {
  packages: {
    restore: ['Restore previously inspected archives', "Restore this module's package and receipt"],
    save: ['Cache the tested package for later runs', 'Retain independently verified archives even after a partial run']
  },
  semantic: {restore: ['Restore scoped inspection and symbol index'], save: ['Cache verified scoped analysis']}
};

function cacheCosts(jobs, groups = Object.values(caches)) {
  let untimed = 0;
  function duration(action) {
    const names = new Set(groups.flatMap(group => group[action]));
    let seconds;
    for (const job of jobs) {
      for (const step of job.steps ?? []) {
        if (!names.has(step.name) || step.conclusion === 'skipped') continue;
        const time = timing(step);
        if (time) seconds = (seconds ?? 0) + time.seconds;
        else untimed++;
      }
    }
    return seconds === undefined ? '—' : seconds + 's';
  }
  return 'Cache restore ' + duration('restore') + ' · save ' + duration('save') +
    ' · runner time' + (untimed ? ' · ' + untimed + ' untimed' : '');
}

function outcome(job) {
  if (!job) return 'Not scheduled';
  if (job.conclusion !== 'success') return job.conclusion || job.status || 'Unknown';
  const step = name => job.steps?.find(item => item.name === name)?.conclusion;
  if (step(verification) === 'success') return 'Passed';
  if (step(verification) === 'skipped' && step(receipt) === 'success' &&
      step('Publish verified package for dependent modules') === 'success') return 'Verified cache';
  return 'No fresh evidence';
}

function verifiedOwners(registry, jobs, cached = new Set()) {
  const verified = new Set(registry.modules.map(m => m.id)
    .filter(id => cached.has(id) || ['Passed', 'Verified cache'].includes(outcome(jobs.get(id)))));
  const areas = Object.entries(registry.functional_owners);
  const covered = areas.filter(([, ids]) => ids.length && ids.every(id => verified.has(id))).map(([area]) => area);
  return {
    covered,
    summary: `Verified packages ${verified.size}/${registry.modules.length} · Functional areas with all package checks green ${covered.length}/${areas.length}. Scope and integration require separate evidence.`
  };
}

// #703. A late start can make a shorter job finish last. Only measure the tail while that worker was running.
function reportWaves(summary, waves, entries) {
  if (!waves?.length) return;
  const byId = new Map(entries.map(entry => [entry.id, entry]));
  const rows = waves.map((wave, index) => {
    const timed = wave.map(worker => byId.get(worker.module)).filter(entry => entry?.time)
      .sort((a, b) => b.time.end - a.time.end);
    const counts = [String(index + 1), timed.length + '/' + wave.length];
    if (!timed.length || timed.length !== wave.length) return [...counts, '—', '—', '—'];
    const [last, previous] = timed;
    const start = Math.min(...timed.map(entry => entry.time.start));
    const alone = previous ? Math.max(last.time.start, previous.time.end) : last.time.start;
    const tied = timed.filter(entry => entry.time.end === last.time.end);
    return [...counts, elapsed((last.time.end - start) / 1000), tied.map(entry => entry.row[0]).join(', '),
      elapsed((last.time.end - alone) / 1000)];
  });
  summary.addHeading('Time by module wave', 3);
  summary.addRaw('From first start to last finish within each wave. Waves can overlap. Time alone excludes queue gaps and does not predict savings. ' +
    'Incomplete waves show only the measured count.', true);
  summary.addTable([['Wave', 'Measured / planned', 'Window', 'Finished last', 'Time alone at end']
    .map(data => ({data, header: true})), ...rows]);
}

module.exports = async ({github, context, core}, ids, results, registry, schedule) => {
  // Only empty waves may be skipped. The final composition still checks every receipt.
  const cached = new Set(schedule?.cached);
  const terminalJobs = schedule?.lanes?.filter(lane => lane.leaves.length).length ?? 0;
  const complete = schedule
    ? results.filter(result => result === 'success').length === schedule.count + terminalJobs + 1 &&
      results.every(result => result === 'success' || result === 'skipped')
    : results.length >= 2 && results.every(result => result === 'success');
  if (!complete) {
    core.setFailed('Module verification is incomplete. The package composition cannot be promoted.');
  }
  const jobs = await github.paginate(github.rest.actions.listJobsForWorkflowRunAttempt, {
    ...context.repo, run_id: context.runId, attempt_number: Number(process.env.GITHUB_RUN_ATTEMPT), per_page: 100
  });
  const workers = jobs.filter(job => job.name.endsWith(suffix));
  const byId = new Map(workers
    .map(job => [job.name.slice(0, -suffix.length), job]));
  const entries = ids.map(id => {
    const job = byId.get(id);
    const state = cached.has(id) ? 'Verified in preparation' : outcome(job);
    const link = job ? `${context.serverUrl}/${context.repo.owner}/${context.repo.repo}/actions/runs/${context.runId}/job/${job.id}` : '';
    const time = timing(job);
    const label = id.replace(/^BookProof\.Module\./, '');
    return {id, time, label, row: [link ? `<a href="${link}">${label}</a>` : label, state, time ? elapsed(time.seconds) : '—']};
  });
  entries.sort((a, b) => (b.time?.seconds ?? -1) - (a.time?.seconds ?? -1));
  const rows = entries.map(entry => entry.row);
  const states = Map.groupBy(rows, row => row[1]);
  const totals = Array.from(states, ([state, entries]) => `${state} · ${entries.length}`);
  const summary = core.summary.addHeading('Module verification', 2).addRaw(totals.join(' | '), true);
  if (registry) summary.addRaw('\n' + verifiedOwners(registry, byId, cached).summary, true);
  const cacheJobs = jobs.filter(job => job.name === 'prepare' || job.name === 'Verified module composition' ||
    job.name.endsWith(suffix));
  const avoided = ids.filter(id => cached.has(id) && !byId.has(id)).length;
  summary.addRaw('\nAvoided module jobs ' + avoided + '/' + ids.length + ' · ' + cacheCosts(cacheJobs), true);
  const times = entries.map(entry => entry.time).filter(Boolean);
  if (times.length) {
    const first = Math.min(...times.map(time => time.start));
    const last = Math.max(...times.map(time => time.end));
    const minutes = times.reduce((total, time) => total + time.seconds, 0) / 60;
    summary.addRaw(`\nMeasured ${times.length}/${ids.length - cached.size} module jobs · Window ${elapsed((last - first) / 1000)} · ` +
      `${minutes.toFixed(1)} runner-minutes · Longest job ${entries[0].label} (${elapsed(times[0].seconds)})`, true);
  }
  reportWaves(summary, schedule?.lanes?.map(({workers, leaves}) => [...workers, ...leaves]) ?? schedule?.waves, entries);
  await summary.addTable([['Module', 'Outcome', 'Elapsed'].map(data => ({data, header: true})), ...rows]).write();
  // #675. Preserve preparation evidence even if a later worker failed. A
  // package verified here has no individual job, duration or analysis log.
  const evidence = [...jobs.filter(job => job.name === 'prepare'), ...workers];
  return {total_count: evidence.length, jobs: evidence, prepared: [...cached]};

};

Object.assign(module.exports, {cacheCosts, caches, outcome, suffix, timing, verifiedOwners});
